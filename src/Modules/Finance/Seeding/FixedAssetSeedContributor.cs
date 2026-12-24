using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Entities;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Finance.Seeding;

public sealed class FixedAssetSeedContributor(SantechtureDbContext db, DocumentNumberService numbers) : ISeedContributor
{
    public int Order => 110;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (await db.Set<FixedAsset>().AnyAsync(cancellationToken))
        {
            return;
        }

        var year = DateTimeOffset.UtcNow.Year;
        var acquisitionDate = new DateOnly(year, 1, 15);
        var assetNo = await numbers.NextAsync("FA", cancellationToken);
        const decimal cost = 18_000m;
        var payload = $"FA|{assetNo}|{acquisitionDate:yyyyMMdd}|{cost:0.00}";
        db.Set<FixedAsset>().Add(new FixedAsset
        {
            AssetNo = assetNo,
            Name = "5G Test Bench Spectrum Analyser",
            Category = "equipment",
            PurchaseCost = cost,
            UsefulLifeMonths = 60,
            SalvageValue = 3_000m,
            AcquisitionDate = acquisitionDate,
            Custodian = "Lab Team",
            Location = "Lab A",
            QrTag = payload,
            Status = "active"
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
