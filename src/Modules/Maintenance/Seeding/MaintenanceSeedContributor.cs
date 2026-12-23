using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Inventory.Seeding;
using Santechture.Modules.Maintenance.Entities;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Maintenance.Seeding;

public sealed class MaintenanceSeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public const string OpeningStockSourceNo = "OPENING-P3-MAINT";
    public static readonly Guid SpareFanItemId = Guid.Parse("60000000-0000-0000-0000-00000000000B");
    public static readonly Guid RegionId = Guid.Parse("67000000-0000-0000-0000-000000000001");
    public static readonly Guid SiteId = Guid.Parse("67000000-0000-0000-0000-000000000002");
    public static readonly Guid TowerId = Guid.Parse("67000000-0000-0000-0000-000000000003");
    public static readonly Guid ShelterId = Guid.Parse("67000000-0000-0000-0000-000000000004");
    public static readonly Guid RadioUnitId = Guid.Parse("67000000-0000-0000-0000-000000000005");
    public static readonly Guid CoolingFanId = Guid.Parse("67000000-0000-0000-0000-000000000006");
    public static readonly Guid GeneratorId = Guid.Parse("67000000-0000-0000-0000-000000000007");
    public static readonly Guid RadioScheduleId = Guid.Parse("68000000-0000-0000-0000-000000000001");
    public static readonly Guid GeneratorScheduleId = Guid.Parse("68000000-0000-0000-0000-000000000002");

    public int Order => 70;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existingCodes = (await db.Set<Item>().Select(item => item.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        if (!existingCodes.Contains("ITM-9000"))
        {
            db.Set<Item>().Add(new Item
            {
                Id = SpareFanItemId,
                Code = "ITM-9000",
                Name = "Cooling Fan Spare",
                Category = "spares",
                Uom = "EA",
                PurchaseUom = "EA",
                UomConversion = 1m,
                StandardCost = 35m,
                PriceTolerancePercent = 2m,
                MinStock = 2m,
                MaxStock = 40m,
                SafetyStock = 1m
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        if (!await db.Set<StockLedgerEntry>().AnyAsync(entry => entry.SourceType == "opening" && entry.SourceNo == OpeningStockSourceNo, cancellationToken))
        {
            db.Set<StockLedgerEntry>().Add(new StockLedgerEntry
            {
                OccurredAt = DateTimeOffset.UtcNow,
                ItemId = SpareFanItemId,
                StoreId = InventorySeedContributor.CentralStoreId,
                BinId = InventorySeedContributor.CentralBinA1Id,
                Quantity = 10m,
                UnitCost = 35m,
                Status = "unrestricted",
                SourceType = "opening",
                SourceNo = OpeningStockSourceNo,
                Notes = "Phase 3 maintenance spare opening stock"
            });
        }

        var existingAssetCodes = (await db.Set<Asset>().Select(asset => asset.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var installed = new DateOnly(2025, 1, 15);
        (Guid Id, string Code, string Name, string Type, Guid? ParentId, string Criticality, string Status, string? Manufacturer, string? Model, string? SerialNo, decimal OperatingHours, string? Metric, decimal? Threshold, string? Direction)[] assets =
        [
            (RegionId, "RG-NORTH", "Northern Region", "region", null, "medium", "operational", null, null, null, 0m, null, null, null),
            (SiteId, "SITE-42", "Site 42 — Riyadh North", "site", RegionId, "high", "operational", null, null, null, 0m, null, null, null),
            (TowerId, "TWR-42", "Tower T-42", "tower", SiteId, "high", "operational", null, null, null, 0m, null, null, null),
            (ShelterId, "SHL-42", "Shelter S-42", "shelter", TowerId, "high", "operational", null, null, null, 0m, null, null, null),
            (RadioUnitId, "EQ-GNB-42", "5G gNodeB Radio Unit", "equipment", ShelterId, "high", "operational", "Nokia", "AirScale ABIA", "SN-GNB-0042", 2160m, "temperature", 75m, "above"),
            (CoolingFanId, "CMP-FAN-42", "Cooling Fan Unit", "component", RadioUnitId, "medium", "operational", "Delta", "EFB0812", "SN-FAN-0042", 2160m, "fan_rpm", 500m, "below"),
            (GeneratorId, "EQ-GEN-42", "Backup Power Generator", "equipment", ShelterId, "high", "operational", "Cummins", "C150D5", "SN-GEN-0042", 1440m, "fuel_level", 20m, "below")
        ];
        foreach (var asset in assets.Where(entry => !existingAssetCodes.Contains(entry.Code)))
        {
            db.Set<Asset>().Add(new Asset
            {
                Id = asset.Id,
                Code = asset.Code,
                Name = asset.Name,
                Type = asset.Type,
                ParentId = asset.ParentId,
                Criticality = asset.Criticality,
                Status = asset.Status,
                Manufacturer = asset.Manufacturer,
                Model = asset.Model,
                SerialNo = asset.SerialNo,
                InstalledAt = asset.OperatingHours > 0 ? installed : null,
                OperatingHours = asset.OperatingHours,
                MonitoredMetric = asset.Metric,
                AlertThreshold = asset.Threshold,
                ThresholdDirection = asset.Direction
            });
        }

        if (!await db.Set<PreventiveSchedule>().AnyAsync(schedule => schedule.Id == RadioScheduleId, cancellationToken))
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            db.Set<PreventiveSchedule>().AddRange(
                new PreventiveSchedule
                {
                    Id = RadioScheduleId,
                    AssetId = RadioUnitId,
                    Name = "Quarterly radio inspection",
                    TaskDescription = "Inspect antenna feeders, connectors and grounding; verify VSWR and cabinet filters.",
                    FrequencyDays = 90,
                    Priority = "high",
                    NextDueAt = today,
                    IsActive = true
                },
                new PreventiveSchedule
                {
                    Id = GeneratorScheduleId,
                    AssetId = GeneratorId,
                    Name = "Monthly generator load test",
                    TaskDescription = "Run a 15-minute load bank test and check fuel, oil and coolant levels.",
                    FrequencyDays = 30,
                    Priority = "medium",
                    NextDueAt = today.AddDays(15),
                    IsActive = true
                });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
