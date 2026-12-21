using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using StackExchange.Redis;

namespace Santechture.Modules.Iam.Security;

public sealed class MfaChallengeStore(IConnectionMultiplexer redis)
{
    public const int ChallengeTtlSeconds = 300;
    public const int StepUpTtlSeconds = 300;
    public const int MaxChallengeAttempts = 5;

    private const string ChallengePrefix = "iam:mfa:challenge:";
    private const string AttemptsPrefix = "iam:mfa:challenge:attempts:";
    private const string StepUpPrefix = "iam:mfa:stepup:";

    public async Task<string> CreateChallengeAsync(Guid userId)
    {
        var token = NewToken();
        await redis.GetDatabase().StringSetAsync(ChallengePrefix + token, userId.ToString(), TimeSpan.FromSeconds(ChallengeTtlSeconds));
        return token;
    }

    public async Task<Guid?> GetChallengeUserIdAsync(string token)
    {
        var value = await redis.GetDatabase().StringGetAsync(ChallengePrefix + token);
        return Guid.TryParse(value.ToString(), out var userId) ? userId : null;
    }

    public async Task<long> IncrementChallengeAttemptsAsync(string token)
    {
        var database = redis.GetDatabase();
        var key = AttemptsPrefix + token;
        var count = await database.StringIncrementAsync(key);
        if (count == 1)
        {
            await database.KeyExpireAsync(key, TimeSpan.FromSeconds(ChallengeTtlSeconds));
        }

        return count;
    }

    public Task DeleteChallengeAsync(string token) =>
        redis.GetDatabase().KeyDeleteAsync(new RedisKey[] { ChallengePrefix + token, AttemptsPrefix + token });

    public async Task<string> CreateStepUpAsync(Guid userId)
    {
        var token = NewToken();
        await redis.GetDatabase().StringSetAsync(StepUpPrefix + token, userId.ToString(), TimeSpan.FromSeconds(StepUpTtlSeconds));
        return token;
    }

    public async Task<bool> ValidateStepUpAsync(string? token, Guid userId)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var value = await redis.GetDatabase().StringGetAsync(StepUpPrefix + token);
        return value.HasValue && string.Equals(value.ToString(), userId.ToString(), StringComparison.Ordinal);
    }

    private static string NewToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
}
