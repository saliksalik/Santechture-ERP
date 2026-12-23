using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OtpNet;
using Santechture.Modules.Audit;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Iam.Security;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Santechture.Shared.Security;

namespace Santechture.Modules.Iam.Services;

public sealed class MfaService(
    SantechtureDbContext db,
    FieldCipher cipher,
    MfaChallengeStore challenges,
    AuditService audit)
{
    private const string Issuer = "Santechture ERP";
    private const int RecoveryCodeCount = 8;
    private const string RecoveryAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public Task<bool> IsEnabledAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.Set<MfaSecret>().AnyAsync(m => m.UserId == userId && m.ConfirmedAt != null, cancellationToken);

    public async Task<MfaEnrollResponse> EnrollAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Set<User>().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw AppException.NotFound("User not found.");
        var existing = await db.Set<MfaSecret>().SingleOrDefaultAsync(m => m.UserId == userId, cancellationToken);
        if (existing?.ConfirmedAt is not null)
        {
            throw AppException.Validation("Multi-factor authentication is already enabled.");
        }

        var secret = Base32Encoding.ToString(KeyGeneration.GenerateRandomKey(20));
        if (existing is null)
        {
            db.Set<MfaSecret>().Add(new MfaSecret
            {
                UserId = userId,
                SecretEncrypted = cipher.Encrypt(secret),
                RecoveryCodeHashes = "[]"
            });
        }
        else
        {
            existing.SecretEncrypted = cipher.Encrypt(secret);
            existing.RecoveryCodeHashes = "[]";
        }

        await db.SaveChangesAsync(cancellationToken);

        var label = Uri.EscapeDataString($"{Issuer}:{user.Email}");
        var provisioningUri = $"otpauth://totp/{label}?secret={secret}&issuer={Uri.EscapeDataString(Issuer)}&algorithm=SHA1&digits=6&period=30";
        return new MfaEnrollResponse(secret, provisioningUri);
    }

    public async Task<MfaConfirmResponse> ConfirmAsync(Guid userId, string? code, CancellationToken cancellationToken = default)
    {
        var record = await db.Set<MfaSecret>().SingleOrDefaultAsync(m => m.UserId == userId, cancellationToken);
        if (record is null)
        {
            throw new AppException(ErrorCodes.MfaRequired, 400, "MFA not started", "Start MFA enrollment before confirming a code.");
        }

        if (record.ConfirmedAt is not null)
        {
            throw AppException.Validation("Multi-factor authentication is already enabled.");
        }

        var normalized = NormalizeCode(code);
        if (!IsDevBypassCode(normalized) && !VerifyTotp(cipher.Decrypt(record.SecretEncrypted), normalized))
        {
            throw InvalidCode(400);
        }

        var codes = new List<string>(RecoveryCodeCount);
        var hashes = new List<string>(RecoveryCodeCount);
        for (var i = 0; i < RecoveryCodeCount; i++)
        {
            var chars = new char[8];
            for (var j = 0; j < chars.Length; j++)
            {
                chars[j] = RecoveryAlphabet[RandomNumberGenerator.GetInt32(RecoveryAlphabet.Length)];
            }

            var formatted = $"{new string(chars, 0, 4)}-{new string(chars, 4, 4)}";
            codes.Add(formatted);
            hashes.Add(HashRecoveryCode(formatted));
        }

        record.RecoveryCodeHashes = JsonSerializer.Serialize(hashes);
        record.ConfirmedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync("mfa.confirmed", "mfa_secret", userId.ToString(), actorUserId: userId, cancellationToken: cancellationToken);
        return new MfaConfirmResponse(codes);
    }

    public async Task<bool> VerifyAsync(Guid userId, string? code, bool allowRecovery, CancellationToken cancellationToken = default)
    {
        var record = await db.Set<MfaSecret>()
            .SingleOrDefaultAsync(m => m.UserId == userId && m.ConfirmedAt != null, cancellationToken);
        if (record is null)
        {
            return false;
        }

        var normalized = NormalizeCode(code);
        if (IsDevBypassCode(normalized))
        {
            await audit.RecordAsync("mfa.dev_bypass_used", "mfa_secret", userId.ToString(), actorUserId: userId, cancellationToken: cancellationToken);
            return true;
        }

        if (normalized.Length == 6 && normalized.All(char.IsAsciiDigit) && VerifyTotp(cipher.Decrypt(record.SecretEncrypted), normalized))
        {
            return true;
        }

        if (!allowRecovery || normalized.Length == 0)
        {
            return false;
        }

        var hashes = JsonSerializer.Deserialize<List<string>>(record.RecoveryCodeHashes) ?? [];
        if (!hashes.Remove(HashRecoveryCode(normalized)))
        {
            return false;
        }

        record.RecoveryCodeHashes = JsonSerializer.Serialize(hashes);
        await db.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync("mfa.recovery_code_used", "mfa_secret", userId.ToString(), actorUserId: userId, cancellationToken: cancellationToken);
        return true;
    }

    public async Task<MfaStepUpResponse> StepUpAsync(Guid userId, string? code, CancellationToken cancellationToken = default)
    {
        var record = await db.Set<MfaSecret>().SingleOrDefaultAsync(m => m.UserId == userId, cancellationToken);
        if (record?.ConfirmedAt is null)
        {
            throw new AppException(
                ErrorCodes.MfaRequired,
                403,
                "MFA required",
                "Enable multi-factor authentication before performing this action.",
                extensions: new Dictionary<string, object?> { ["enrollmentRequired"] = true });
        }

        var normalized = NormalizeCode(code);
        if (!IsDevBypassCode(normalized) && (normalized.Length != 6 || !VerifyTotp(cipher.Decrypt(record.SecretEncrypted), normalized)))
        {
            throw InvalidCode(400);
        }

        var token = await challenges.CreateStepUpAsync(userId);
        await audit.RecordAsync("mfa.step_up", "mfa_secret", userId.ToString(), actorUserId: userId, cancellationToken: cancellationToken);
        return new MfaStepUpResponse(token, MfaChallengeStore.StepUpTtlSeconds);
    }

    // TEMPORARY (pre-deployment): static bypass code so MFA prompts can be passed instantly.
    // Remove IsDevBypassCode and its call sites before the production rollout.
    private static bool IsDevBypassCode(string normalized) => normalized is "000" or "000000";

    private static bool VerifyTotp(string base32Secret, string code)
    {
        if (code.Length != 6)
        {
            return false;
        }

        var totp = new Totp(Base32Encoding.ToBytes(base32Secret));
        return totp.VerifyTotp(code, out _, new VerificationWindow(previous: 1, future: 1));
    }

    private static string NormalizeCode(string? code) =>
        string.IsNullOrWhiteSpace(code)
            ? string.Empty
            : code.Replace("-", string.Empty).Replace(" ", string.Empty).Trim().ToUpperInvariant();

    private static string HashRecoveryCode(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(NormalizeCode(code))));

    private static AppException InvalidCode(int statusCode) =>
        new(ErrorCodes.MfaInvalid, statusCode, "Invalid code", "The verification code is not valid.");
}
