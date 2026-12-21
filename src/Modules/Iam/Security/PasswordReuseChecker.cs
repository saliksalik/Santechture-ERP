using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Santechture.Modules.Iam.Entities;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Security;

public sealed class PasswordReuseChecker(
    SantechtureDbContext db,
    IPasswordHasher hasher,
    IOptions<PasswordPolicyOptions> options)
{
    public async Task<bool> WasUsedBeforeAsync(Guid userId, string password, CancellationToken cancellationToken = default)
    {
        var recentHashes = await db.Set<PasswordHistory>()
            .AsNoTracking()
            .Where(h => h.UserId == userId)
            .OrderByDescending(h => h.CreatedAt)
            .Take(options.Value.HistoryCount)
            .Select(h => h.PasswordHash)
            .ToListAsync(cancellationToken);

        return recentHashes.Any(hash => hasher.Verify(hash, password));
    }
}
