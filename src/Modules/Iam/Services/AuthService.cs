using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Santechture.Modules.Audit;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using IConnectionMultiplexer = StackExchange.Redis.IConnectionMultiplexer;

namespace Santechture.Modules.Iam.Services;

public sealed class AuthService(
    SantechtureDbContext db,
    IPasswordHasher hasher,
    LoginLockout lockout,
    SessionService sessions,
    AccessTokenIssuer tokens,
    DummyPasswordHash dummyHash,
    MfaService mfa,
    MfaChallengeStore challenges,
    PasswordPolicy passwordPolicy,
    PasswordReuseChecker reuseChecker,
    AuditService audit,
    IConnectionMultiplexer redis,
    IOptions<PasswordPolicyOptions> policyOptions,
    IOptions<IamSessionOptions> sessionOptions)
{
    public async Task<AuthResult> LoginAsync(
        string email,
        string password,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            throw AppException.Validation("Email and password are required.");
        }

        var normalized = User.NormalizeEmail(email);
        if (await lockout.IsLockedAsync(normalized))
        {
            throw new AppException(
                ErrorCodes.RateLimited,
                429,
                "Too many failed attempts",
                "Too many failed sign-in attempts. Try again later.",
                policyOptions.Value.LockoutMinutes * 60);
        }

        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Email == normalized, cancellationToken);
        if (user is null)
        {
            hasher.Verify(dummyHash.Value, password);
            await lockout.RegisterFailureAsync(normalized);
            throw InvalidCredentials();
        }

        if (!hasher.Verify(user.PasswordHash, password) || !user.IsActive)
        {
            await lockout.RegisterFailureAsync(normalized);
            await audit.RecordAsync("auth.login_failed", "user", user.Id.ToString(), actorUserId: user.Id, cancellationToken: cancellationToken);
            throw InvalidCredentials();
        }

        await lockout.ResetAsync(normalized);
        var (roles, permissions) = await LoadAuthorizationAsync(user.Id, cancellationToken);
        if (await mfa.IsEnabledAsync(user.Id, cancellationToken))
        {
            var challengeToken = await challenges.CreateChallengeAsync(user.Id);
            throw new AppException(
                ErrorCodes.MfaRequired,
                401,
                "Multi-factor authentication required",
                "Enter the 6-digit code from your authenticator app.",
                extensions: new Dictionary<string, object?>
                {
                    ["challengeToken"] = challengeToken,
                    ["expiresInSeconds"] = MfaChallengeStore.ChallengeTtlSeconds
                });
        }

        return await IssueSessionAsync(user, roles, permissions, password, mfaVerified: false, ipAddress, userAgent, cancellationToken);
    }

    public async Task<AuthResult> VerifyMfaAsync(
        string? challengeToken,
        string? code,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(challengeToken) || string.IsNullOrWhiteSpace(code))
        {
            throw AppException.Validation("Challenge token and code are required.");
        }

        var userId = await challenges.GetChallengeUserIdAsync(challengeToken);
        if (userId is null)
        {
            throw new AppException(ErrorCodes.MfaInvalid, 401, "MFA expired", "The sign-in challenge has expired. Sign in again.");
        }

        var attempts = await challenges.IncrementChallengeAttemptsAsync(challengeToken);
        if (attempts > MfaChallengeStore.MaxChallengeAttempts)
        {
            await challenges.DeleteChallengeAsync(challengeToken);
            throw new AppException(ErrorCodes.RateLimited, 429, "Too many attempts", "Too many invalid codes. Sign in again.", MfaChallengeStore.ChallengeTtlSeconds);
        }

        if (!await mfa.VerifyAsync(userId.Value, code, allowRecovery: true, cancellationToken))
        {
            throw new AppException(
                ErrorCodes.MfaInvalid,
                401,
                "Invalid code",
                "The verification code is not valid.",
                extensions: new Dictionary<string, object?> { ["attemptsRemaining"] = MfaChallengeStore.MaxChallengeAttempts - (int)attempts });
        }

        await challenges.DeleteChallengeAsync(challengeToken);
        var user = await db.Set<User>().SingleAsync(u => u.Id == userId.Value, cancellationToken);
        if (!user.IsActive)
        {
            throw InvalidCredentials();
        }

        await lockout.ResetAsync(user.Email);
        var (roles, permissions) = await LoadAuthorizationAsync(user.Id, cancellationToken);
        return await IssueSessionAsync(user, roles, permissions, rehashPassword: null, mfaVerified: true, ipAddress, userAgent, cancellationToken);
    }

    public async Task<AuthResult> RefreshAsync(string? rawRefreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            throw SessionInvalid();
        }

        var tokenHash = HashToken(rawRefreshToken);
        var row = await (
            from refresh in db.Set<RefreshToken>()
            join sessionRecord in db.Set<Session>() on refresh.SessionId equals sessionRecord.Id
            join userRecord in db.Set<User>() on sessionRecord.UserId equals userRecord.Id
            where refresh.TokenHash == tokenHash
            select new { Token = refresh, Session = sessionRecord, User = userRecord }
        ).SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            throw SessionInvalid();
        }

        var (token, session, user) = (row.Token, row.Session, row.User);
        var now = DateTimeOffset.UtcNow;

        if (token.ConsumedAt is not null)
        {
            await sessions.RevokeAsync(session, "refresh_token_reuse", cancellationToken);
            throw SessionInvalid();
        }

        var idleExpired = now - session.LastActiveAt > TimeSpan.FromMinutes(sessionOptions.Value.IdleMinutes);
        if (token.ExpiresAt <= now || session.RevokedAt is not null || session.ExpiresAt <= now || idleExpired || !user.IsActive)
        {
            await sessions.RevokeAsync(session, "refresh_rejected", cancellationToken);
            throw SessionInvalid();
        }

        var (roles, permissions) = await LoadAuthorizationAsync(user.Id, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var consumed = await db.Set<RefreshToken>()
            .Where(t => t.Id == token.Id && t.ConsumedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.ConsumedAt, now), cancellationToken);
        if (consumed == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            await sessions.RevokeAsync(session, "refresh_token_reuse", cancellationToken);
            throw SessionInvalid();
        }

        session.LastActiveAt = now;
        var rotated = IssueRefreshToken(session);
        db.Set<RefreshToken>().Add(rotated.Token);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var hasMfa = await mfa.IsEnabledAsync(user.Id, cancellationToken);
        var (accessToken, expiresAt) = tokens.Issue(user, session, permissions, roles);
        return new AuthResult(
            accessToken,
            expiresAt,
            user.MustChangePassword,
            !hasMfa && MfaPolicy.RequiresMfa(roles, permissions),
            rotated.Raw,
            rotated.Token.ExpiresAt);
    }

    public async Task ChangePasswordAsync(Guid userId, string? currentPassword, string? newPassword, Guid? currentSessionId = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
        {
            throw AppException.Validation("Current password and new password are required.");
        }

        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            throw SessionInvalid();
        }

        if (!hasher.Verify(user.PasswordHash, currentPassword))
        {
            throw new AppException(ErrorCodes.InvalidCredentials, 400, "Invalid credentials", "Current password is incorrect.");
        }

        passwordPolicy.EnsureValid(newPassword);

        if (hasher.Verify(user.PasswordHash, newPassword) || await reuseChecker.WasUsedBeforeAsync(userId, newPassword, cancellationToken))
        {
            throw AppException.Validation("The new password was used recently.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        db.Set<PasswordHistory>().Add(new PasswordHistory { UserId = userId, PasswordHash = user.PasswordHash, CreatedAt = now });
        user.PasswordHash = hasher.Hash(newPassword);
        user.PasswordChangedAt = now;
        user.MustChangePassword = false;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await UserSecurityGateCache.InvalidateAsync(redis, userId);
        await sessions.RevokeOthersAsync(userId, currentSessionId, "password_changed", cancellationToken);
    }

    private async Task<AuthResult> IssueSessionAsync(
        User user,
        List<string> roles,
        List<string> permissions,
        string? rehashPassword,
        bool mfaVerified,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (rehashPassword is not null && hasher.NeedsRehash(user.PasswordHash))
        {
            user.PasswordHash = hasher.Hash(rehashPassword);
        }

        var session = await sessions.CreateAsync(user.Id, ipAddress, userAgent, cancellationToken);
        var refresh = IssueRefreshToken(session);
        db.Set<RefreshToken>().Add(refresh.Token);
        await db.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            "auth.login_succeeded",
            "session",
            session.Id.ToString(),
            after: new { userId = user.Id, method = mfaVerified ? "password+mfa" : "password" },
            actorUserId: user.Id,
            actorRole: roles.FirstOrDefault(),
            cancellationToken: cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var (accessToken, expiresAt) = tokens.Issue(user, session, permissions, roles);
        return new AuthResult(
            accessToken,
            expiresAt,
            user.MustChangePassword,
            !mfaVerified && MfaPolicy.RequiresMfa(roles, permissions),
            refresh.Raw,
            refresh.Token.ExpiresAt);
    }

    private async Task<(List<string> Roles, List<string> Permissions)> LoadAuthorizationAsync(Guid userId, CancellationToken cancellationToken)
    {
        var roles = await (
            from userRole in db.Set<UserRole>()
            join role in db.Set<Role>() on userRole.RoleId equals role.Id
            where userRole.UserId == userId
            select role.Name
        ).ToListAsync(cancellationToken);

        var rolePermissions = await (
            from userRole in db.Set<UserRole>()
            join rolePermission in db.Set<RolePermission>() on userRole.RoleId equals rolePermission.RoleId
            join permission in db.Set<Permission>() on rolePermission.PermissionId equals permission.Id
            where userRole.UserId == userId
            select permission.Key
        ).ToListAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var grantedPermissions = await (
            from grant in db.Set<AccessGrant>()
            join permission in db.Set<Permission>() on grant.PermissionId equals permission.Id
            where grant.UserId == userId && grant.ValidFrom <= now && grant.ValidTo > now
            select permission.Key
        ).ToListAsync(cancellationToken);

        var permissions = rolePermissions.Concat(grantedPermissions).Distinct(StringComparer.Ordinal).ToList();
        return (roles, permissions);
    }

    private (RefreshToken Token, string Raw) IssueRefreshToken(Session session)
    {
        var raw = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddDays(sessionOptions.Value.RefreshTokenDays);
        if (expiresAt > session.ExpiresAt)
        {
            expiresAt = session.ExpiresAt;
        }

        var token = new RefreshToken
        {
            SessionId = session.Id,
            TokenHash = HashToken(raw),
            CreatedAt = now,
            ExpiresAt = expiresAt
        };
        return (token, raw);
    }

    private static string HashToken(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    private static AppException InvalidCredentials() =>
        new(ErrorCodes.InvalidCredentials, 401, "Invalid credentials", "Invalid email or password.");

    private static AppException SessionInvalid() =>
        new(ErrorCodes.SessionRevoked, 401, "Session expired", "The session is expired or has been revoked.");
}
