using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Inventory.Entities;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Inventory.Seeding;

public sealed class InventorySeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public static readonly Guid MainWarehouseId = Guid.Parse("61000000-0000-0000-0000-000000000001");
    public static readonly Guid CentralStoreId = Guid.Parse("62000000-0000-0000-0000-000000000001");
    public static readonly Guid FieldStoreId = Guid.Parse("62000000-0000-0000-0000-000000000002");
    public static readonly Guid CentralBinA1Id = Guid.Parse("63000000-0000-0000-0000-000000000001");
    public static readonly Guid CentralBinA2Id = Guid.Parse("63000000-0000-0000-0000-000000000002");
    public static readonly Guid FieldBinF1Id = Guid.Parse("63000000-0000-0000-0000-000000000003");

    public int Order => 40;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (!await db.Set<Warehouse>().AnyAsync(item => item.Id == MainWarehouseId, cancellationToken))
        {
            db.Set<Warehouse>().Add(new Warehouse { Id = MainWarehouseId, Code = "WH-MAIN", Name = "Head Office Warehouse" });
        }

        if (!await db.Set<Store>().AnyAsync(item => item.Id == CentralStoreId, cancellationToken))
        {
            db.Set<Store>().Add(new Store { Id = CentralStoreId, WarehouseId = MainWarehouseId, Code = "ST-CENTRAL", Name = "Central Store" });
        }

        if (!await db.Set<Store>().AnyAsync(item => item.Id == FieldStoreId, cancellationToken))
        {
            db.Set<Store>().Add(new Store { Id = FieldStoreId, WarehouseId = MainWarehouseId, Code = "ST-FIELD", Name = "Field Store" });
        }

        if (!await db.Set<Bin>().AnyAsync(item => item.Id == CentralBinA1Id, cancellationToken))
        {
            db.Set<Bin>().Add(new Bin { Id = CentralBinA1Id, StoreId = CentralStoreId, Code = "BIN-A1", Name = "Rack A1" });
        }

        if (!await db.Set<Bin>().AnyAsync(item => item.Id == CentralBinA2Id, cancellationToken))
        {
            db.Set<Bin>().Add(new Bin { Id = CentralBinA2Id, StoreId = CentralStoreId, Code = "BIN-A2", Name = "Rack A2" });
        }

        if (!await db.Set<Bin>().AnyAsync(item => item.Id == FieldBinF1Id, cancellationToken))
        {
            db.Set<Bin>().Add(new Bin { Id = FieldBinF1Id, StoreId = FieldStoreId, Code = "BIN-F1", Name = "Field Cage F1" });
        }

        Item[] demoItems =
        [
            new() { Id = Guid.Parse("60000000-0000-0000-0000-000000000001"), Code = "ITM-1000", Name = "Fiber Optic Patch Cord SC/APC", Category = "materials", Uom = "EA", PurchaseUom = "BOX", UomConversion = 10, StandardCost = 12.5m, PriceTolerancePercent = 2m, QuantityTolerancePercent = 0m, MinStock = 20m, MaxStock = 200m, SafetyStock = 10m },
            new() { Id = Guid.Parse("60000000-0000-0000-0000-000000000002"), Code = "ITM-2000", Name = "5G Antenna Unit", Category = "equipment", Uom = "EA", PurchaseUom = "EA", UomConversion = 1m, StandardCost = 450m, PriceTolerancePercent = 1.5m, QuantityTolerancePercent = 0m, MinStock = 5m, MaxStock = 40m, SafetyStock = 2m },
            new() { Id = Guid.Parse("60000000-0000-0000-0000-000000000003"), Code = "ITM-3000", Name = "Network Switch 24-port", Category = "equipment", Uom = "EA", PurchaseUom = "EA", UomConversion = 1m, StandardCost = 320m, PriceTolerancePercent = 2m, QuantityTolerancePercent = 0m, MinStock = 3m, MaxStock = 25m, SafetyStock = 1m },
            new() { Id = Guid.Parse("60000000-0000-0000-0000-000000000004"), Code = "ITM-4000", Name = "Site Tool Kit", Category = "tools", Uom = "EA", PurchaseUom = "EA", UomConversion = 1m, StandardCost = 150m, PriceTolerancePercent = 2m, QuantityTolerancePercent = 0m, MinStock = 2m, MaxStock = 10m, SafetyStock = 1m },
            new() { Id = Guid.Parse("60000000-0000-0000-0000-000000000005"), Code = "ITM-5000", Name = "Laptop Dock", Category = "it", Uom = "EA", PurchaseUom = "EA", UomConversion = 1m, StandardCost = 180m, PriceTolerancePercent = 2m, QuantityTolerancePercent = 0m, MinStock = 4m, MaxStock = 20m, SafetyStock = 2m },
            new() { Id = Guid.Parse("60000000-0000-0000-0000-000000000006"), Code = "ITM-6000", Name = "Office Chair", Category = "facilities", Uom = "EA", PurchaseUom = "EA", UomConversion = 1m, StandardCost = 85m, PriceTolerancePercent = 3m, QuantityTolerancePercent = 0m, MinStock = 2m, MaxStock = 15m, SafetyStock = 1m }
        ];
        var existingCodes = (await db.Set<Item>().Select(item => item.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        foreach (var item in demoItems.Where(item => !existingCodes.Contains(item.Code)))
        {
            db.Set<Item>().Add(item);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
