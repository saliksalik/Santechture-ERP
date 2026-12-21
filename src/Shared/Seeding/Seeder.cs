using Microsoft.Extensions.Logging;
using Santechture.Shared.Persistence;

namespace Santechture.Shared.Seeding;

public sealed class Seeder(
    SantechtureDbContext db,
    IEnumerable<ISeedContributor> contributors,
    ILogger<Seeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var contributor in contributors.OrderBy(c => c.Order))
        {
            logger.LogInformation("Seeding {Contributor}", contributor.GetType().Name);
            await contributor.SeedAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
