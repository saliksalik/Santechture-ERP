using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Inventory.Seeding;
using Santechture.Modules.Production.Entities;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Production.Seeding;

public sealed class ProductionSeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public const string OpeningStockSourceNo = "OPENING-P3-PROD";
    public static readonly Guid WorkCentreAssemblyId = Guid.Parse("65000000-0000-0000-0000-000000000001");
    public static readonly Guid WorkCentreTestId = Guid.Parse("65000000-0000-0000-0000-000000000002");
    public static readonly Guid WorkCentreSiteId = Guid.Parse("65000000-0000-0000-0000-000000000003");
    public static readonly Guid SiteKitBomId = Guid.Parse("66000000-0000-0000-0000-000000000001");
    public static readonly Guid BracketKitBomId = Guid.Parse("66000000-0000-0000-0000-000000000002");
    public static readonly Guid SiteKitItemId = Guid.Parse("60000000-0000-0000-0000-000000000007");
    public static readonly Guid BracketKitItemId = Guid.Parse("60000000-0000-0000-0000-000000000008");
    public static readonly Guid BracketPlateItemId = Guid.Parse("60000000-0000-0000-0000-000000000009");
    public static readonly Guid BoltPackItemId = Guid.Parse("60000000-0000-0000-0000-00000000000A");
    public static readonly Guid PowerCableItemId = Guid.Parse("60000000-0000-0000-0000-00000000000C");

    private const decimal BracketKitStandardTotal = 83.44m;
    private const decimal SiteKitStandardMaterial = 896.0088m;
    private const decimal SiteKitStandardLabour = 67.5m;
    private const decimal SiteKitStandardOverhead = 25m;

    public int Order => 60;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (!await db.Set<WorkCentre>().AnyAsync(item => item.Id == WorkCentreAssemblyId, cancellationToken))
        {
            db.Set<WorkCentre>().AddRange(
                new WorkCentre { Id = WorkCentreAssemblyId, Code = "WC-ASSY", Name = "Assembly Line", HourlyRate = 40m, OverheadRatePerHour = 15m },
                new WorkCentre { Id = WorkCentreTestId, Code = "WC-TEST", Name = "Integration & Test Bench", HourlyRate = 55m, OverheadRatePerHour = 20m },
                new WorkCentre { Id = WorkCentreSiteId, Code = "WC-SITE", Name = "Site Commissioning Crew", HourlyRate = 65m, OverheadRatePerHour = 25m });
        }

        var existingItemCodes = (await db.Set<Item>().Select(item => item.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        if (!existingItemCodes.Contains("ITM-7000"))
        {
            db.Set<Item>().Add(new Item
            {
                Id = SiteKitItemId,
                Code = "ITM-7000",
                Name = "5G Site Kit",
                Category = "finished",
                Uom = "EA",
                PurchaseUom = "EA",
                UomConversion = 1m,
                StandardCost = decimal.Round(SiteKitStandardMaterial + SiteKitStandardLabour + SiteKitStandardOverhead, 4),
                PriceTolerancePercent = 2m,
                MinStock = 0m,
                MaxStock = 100m,
                SafetyStock = 0m
            });
        }

        if (!existingItemCodes.Contains("ITM-8000"))
        {
            db.Set<Item>().Add(new Item
            {
                Id = BracketKitItemId,
                Code = "ITM-8000",
                Name = "Mounting Bracket Kit",
                Category = "assembly",
                Uom = "EA",
                PurchaseUom = "EA",
                UomConversion = 1m,
                StandardCost = BracketKitStandardTotal,
                PriceTolerancePercent = 2m,
                MinStock = 0m,
                MaxStock = 100m,
                SafetyStock = 0m
            });
        }

        if (!existingItemCodes.Contains("ITM-8001"))
        {
            db.Set<Item>().Add(new Item
            {
                Id = BracketPlateItemId,
                Code = "ITM-8001",
                Name = "Bracket Plate",
                Category = "materials",
                Uom = "EA",
                PurchaseUom = "EA",
                UomConversion = 1m,
                StandardCost = 45m,
                PriceTolerancePercent = 2m,
                MinStock = 20m,
                MaxStock = 300m,
                SafetyStock = 10m
            });
        }

        if (!existingItemCodes.Contains("ITM-8002"))
        {
            db.Set<Item>().Add(new Item
            {
                Id = BoltPackItemId,
                Code = "ITM-8002",
                Name = "Bolt Pack M12",
                Category = "materials",
                Uom = "EA",
                PurchaseUom = "EA",
                UomConversion = 1m,
                StandardCost = 6m,
                PriceTolerancePercent = 2m,
                MinStock = 50m,
                MaxStock = 1000m,
                SafetyStock = 40m
            });
        }

        if (!existingItemCodes.Contains("ITM-8003"))
        {
            db.Set<Item>().Add(new Item
            {
                Id = PowerCableItemId,
                Code = "ITM-8003",
                Name = "DC Power Cable Kit",
                Category = "materials",
                Uom = "EA",
                PurchaseUom = "EA",
                UomConversion = 1m,
                StandardCost = 12.5m,
                PriceTolerancePercent = 2m,
                MinStock = 20m,
                MaxStock = 400m,
                SafetyStock = 10m
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        var existingBoms = (await db.Set<Bom>().Select(bom => bom.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        if (!existingBoms.Contains("BOM-SUB"))
        {
            db.Set<Bom>().Add(new Bom
            {
                Id = BracketKitBomId,
                Code = "BOM-SUB",
                Name = "Mounting Bracket Kit BOM",
                ProductItemId = BracketKitItemId,
                Route = "equipment-integration",
                ProjectType = "equipment-integration",
                ScrapPercent = 1m,
                IsActive = true,
                StandardMaterialCost = 69.69m,
                StandardLabourCost = 10m,
                StandardOverheadCost = 3.75m,
                StandardTotalCost = BracketKitStandardTotal,
                RolledUpAt = DateTimeOffset.UtcNow,
                Lines =
                [
                    new BomLine { ItemId = BracketPlateItemId, Quantity = 1m },
                    new BomLine { ItemId = BoltPackItemId, Quantity = 4m }
                ],
                Operations =
                [
                    new BomOperation { Sequence = 1, Name = "Cut & drill brackets", WorkCentreId = WorkCentreAssemblyId, StandardMinutes = 15m }
                ]
            });
        }

        if (!existingBoms.Contains("BOM-FG"))
        {
            db.Set<Bom>().Add(new Bom
            {
                Id = SiteKitBomId,
                Code = "BOM-FG",
                Name = "5G Site Kit BOM",
                ProductItemId = SiteKitItemId,
                Route = "cell-site-build",
                ProjectType = "cell-site",
                ScrapPercent = 2m,
                IsActive = true,
                StandardMaterialCost = SiteKitStandardMaterial,
                StandardLabourCost = SiteKitStandardLabour,
                StandardOverheadCost = SiteKitStandardOverhead,
                StandardTotalCost = decimal.Round(SiteKitStandardMaterial + SiteKitStandardLabour + SiteKitStandardOverhead, 4),
                RolledUpAt = DateTimeOffset.UtcNow,
                Lines =
                [
                    new BomLine { ItemId = BracketKitItemId, Quantity = 1m },
                    new BomLine { ItemId = Guid.Parse("60000000-0000-0000-0000-000000000002"), Quantity = 1m },
                    new BomLine { ItemId = Guid.Parse("60000000-0000-0000-0000-000000000003"), Quantity = 1m },
                    new BomLine { ItemId = PowerCableItemId, Quantity = 2m }
                ],
                Operations =
                [
                    new BomOperation { Sequence = 1, Name = "Assemble site kit", WorkCentreId = WorkCentreAssemblyId, StandardMinutes = 60m },
                    new BomOperation { Sequence = 2, Name = "Integration & test", WorkCentreId = WorkCentreTestId, StandardMinutes = 30m }
                ]
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        if (!await db.Set<StockLedgerEntry>().AnyAsync(entry => entry.SourceType == "opening" && entry.SourceNo == OpeningStockSourceNo, cancellationToken))
        {
            var now = DateTimeOffset.UtcNow;
            (Guid ItemId, decimal Quantity, decimal UnitCost)[] openingStock =
            [
                (BracketPlateItemId, 60m, 45m),
                (BoltPackItemId, 240m, 6m),
                (BracketKitItemId, 40m, 88m),
                (Guid.Parse("60000000-0000-0000-0000-000000000002"), 25m, 468m),
                (Guid.Parse("60000000-0000-0000-0000-000000000003"), 15m, 325m),
                (PowerCableItemId, 200m, 12.5m)
            ];
            foreach (var (itemId, quantity, unitCost) in openingStock)
            {
                db.Set<StockLedgerEntry>().Add(new StockLedgerEntry
                {
                    OccurredAt = now,
                    ItemId = itemId,
                    StoreId = InventorySeedContributor.CentralStoreId,
                    BinId = InventorySeedContributor.CentralBinA1Id,
                    Quantity = quantity,
                    UnitCost = unitCost,
                    Status = "unrestricted",
                    SourceType = "opening",
                    SourceNo = OpeningStockSourceNo,
                    Notes = "Phase 3 production opening stock"
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
