using StackExchange.Redis;

namespace Santechture.Modules.Iam.Security;

/// <summary>
/// Redis cache for the per-request user security gate (active / must-change-password / MFA-enrolled).
/// State is cached under a versioned key; any write that changes one of the three facts must bump the
/// version via <see cref="InvalidateAsync"/> so the next request re-reads from the database immediately.
/// A short TTL is the safety net for missed invalidations, and cache misses always fall back to the DB.
/// </summary>
public static class UserSecurityGateCache
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    public static string VersionKey(Guid userId) => $"iam:gatev:{userId:N}";

    public static string StateKey(Guid userId, string version) => $"iam:gate:{userId:N}:{version}";

    public static Task InvalidateAsync(IConnectionMultiplexer redis, Guid userId) =>
        redis.GetDatabase().StringIncrementAsync(VersionKey(userId));

    public static async Task<(bool Active, bool MustChangePassword, bool MfaEnrolled)?> TryGetAsync(
        IConnectionMultiplexer redis,
        Guid userId,
        string version)
    {
        var value = await redis.GetDatabase().StringGetAsync(StateKey(userId, version));
        if (!value.HasValue)
        {
            return null;
        }

        var parts = value.ToString().Split('|');
        return parts.Length == 3
            && bool.TryParse(parts[0], out var active)
            && bool.TryParse(parts[1], out var mustChange)
            && bool.TryParse(parts[2], out var mfa)
                ? (active, mustChange, mfa)
                : null;
    }

    public static Task SetAsync(
        IConnectionMultiplexer redis,
        Guid userId,
        string version,
        bool active,
        bool mustChangePassword,
        bool mfaEnrolled) =>
        redis.GetDatabase().StringSetAsync(
            StateKey(userId, version),
            $"{(active ? 1 : 0)}|{(mustChangePassword ? 1 : 0)}|{(mfaEnrolled ? 1 : 0)}",
            Ttl);
}
