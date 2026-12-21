using Microsoft.Extensions.Options;
using Santechture.Modules.Iam.Entities;
using StackExchange.Redis;

namespace Santechture.Modules.Iam.Security;

public sealed class LoginLockout(IConnectionMultiplexer redis, IOptions<PasswordPolicyOptions> options)
{
    private const string KeyPrefix = "iam:lockout:";

    public async Task<bool> IsLockedAsync(string email)
    {
        var value = await redis.GetDatabase().StringGetAsync(Key(email));
        return value.HasValue && (long)value >= options.Value.MaxFailedAttempts;
    }

    public async Task<long> RegisterFailureAsync(string email)
    {
        var key = Key(email);
        var database = redis.GetDatabase();
        var count = await database.StringIncrementAsync(key);
        if (count == 1 || count == options.Value.MaxFailedAttempts)
        {
            await database.KeyExpireAsync(key, TimeSpan.FromMinutes(options.Value.LockoutMinutes));
        }

        return count;
    }

    public Task ResetAsync(string email) => redis.GetDatabase().KeyDeleteAsync(Key(email));

    private static string Key(string email) => KeyPrefix + User.NormalizeEmail(email);
}
