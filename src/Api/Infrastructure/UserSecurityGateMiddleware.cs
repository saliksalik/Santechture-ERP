using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Iam.Security;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Santechture.Shared.Security;
using StackExchange.Redis;

namespace Santechture.Api.Infrastructure;

/// <summary>
/// Enforces mandatory password change and MFA enrolment for privileged users before any other API access.
/// State is cached in Redis under a versioned key (see <see cref="UserSecurityGateCache"/>) to avoid a database
/// roundtrip per request; write paths that change the three facts invalidate the cache version immediately.
/// On any cache failure the gate falls back to the database, so it never fails open.
/// </summary>
public sealed class UserSecurityGateMiddleware(RequestDelegate next)
{
    private static readonly PathString[] SetupPaths =
    [
        new("/api/v1/auth/change-password"),
        new("/api/v1/auth/mfa/enroll"),
        new("/api/v1/auth/mfa/confirm"),
        new("/api/v1/auth/logout"),
        new("/api/v1/auth/refresh")
    ];

    public async Task InvokeAsync(HttpContext context, SantechtureDbContext db) 
    {
        if (context.User.Identity?.IsAuthenticated != true || IsSetupPath(context.Request.Path))
        {
            await next(context);
            return;
        }

        if (!Guid.TryParse(context.User.FindFirst(AppClaimTypes.Subject)?.Value, out var userId))
        {
            throw new AppException(ErrorCodes.SessionRevoked, StatusCodes.Status401Unauthorized, "Unauthorized", "Authentication is required or the session is no longer valid.");
        }

        var redis = context.RequestServices.GetRequiredService<IConnectionMultiplexer>();
        string version;
        try
        {
            version = (await redis.GetDatabase().StringGetAsync(UserSecurityGateCache.VersionKey(userId))).ToString();
            if (string.IsNullOrEmpty(version))
            {
                version = "0";
            }

            var cached = await UserSecurityGateCache.TryGetAsync(redis, userId, version);
            if (cached is { } state)
            {
                Enforce(context, state.Active, state.MustChangePassword, state.MfaEnrolled);
                await next(context);
                return;
            }
        }
        catch (RedisException)
        {
            // Cache unavailable - fall through to the database check (fail secure, never fail open).
            version = "0";
        }

        var fromDatabase = await LoadFromDatabaseAsync(db, userId, context.RequestAborted);
        try
        {
            await UserSecurityGateCache.SetAsync(redis, userId, version, fromDatabase.IsActive, fromDatabase.MustChangePassword, fromDatabase.MfaEnrolled);
        }
        catch (RedisException)
        {
            // Best-effort cache write; the database result is authoritative for this request.
        }

        Enforce(context, fromDatabase.IsActive, fromDatabase.MustChangePassword, fromDatabase.MfaEnrolled);
        await next(context);
    }

    private static async Task<(bool IsActive, bool MustChangePassword, bool MfaEnrolled)> LoadFromDatabaseAsync(
        SantechtureDbContext db,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT u.is_active, u.must_change_password,
                   EXISTS (SELECT 1 FROM iam.mfa_secrets m WHERE m.user_id = u.id AND m.confirmed_at IS NOT NULL)
            FROM iam.users u
            WHERE u.id = @id
            """;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@id";
        parameter.Value = userId;
        command.Parameters.Add(parameter);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new AppException(ErrorCodes.SessionRevoked, StatusCodes.Status401Unauthorized, "Unauthorized", "Authentication is required or the session is no longer valid.");
        }

        return (reader.GetBoolean(0), reader.GetBoolean(1), reader.GetBoolean(2));
    }

    private static void Enforce(
        HttpContext context,
        bool isActive,
        bool mustChangePassword,
        bool mfaEnrolled)
    {
        if (!isActive)
        {
            throw new AppException(ErrorCodes.SessionRevoked, StatusCodes.Status401Unauthorized, "Unauthorized", "The account is inactive.");
        }

        if (mustChangePassword)
        {
            throw new AppException(
                ErrorCodes.PasswordChangeRequired,
                StatusCodes.Status403Forbidden,
                "Password change required",
                "Change your password before continuing.",
                extensions: new Dictionary<string, object?> { ["mustChangePassword"] = true });
        }

        var requiresMfa = MfaPolicy.RequiresMfa(
            context.User.FindAll(AppClaimTypes.Role).Select(claim => claim.Value),
            context.User.FindAll(AppClaimTypes.Permission).Select(claim => claim.Value));
        if (requiresMfa && !mfaEnrolled)
        {
            throw new AppException(
                ErrorCodes.MfaRequired,
                StatusCodes.Status403Forbidden,
                "MFA required",
                "Set up multi-factor authentication before continuing.",        
                extensions: new Dictionary<string, object?> { ["enrollmentRequired"] = true });
        }
    }

    private static bool IsSetupPath(PathString path) =>
        SetupPaths.Any(allowed => path.StartsWithSegments(allowed, StringComparison.OrdinalIgnoreCase));
}
