using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Trace.Entities;
using Santechture.Modules.Trace.Services;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;
using Santechture.Shared.Text;

namespace Santechture.Modules.Trace.Seeding;

public sealed class TraceSeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public static readonly Guid RouteId = Guid.Parse("71000000-0000-0000-0000-000000000001");
    public static readonly Guid DemoCartonId = Guid.Parse("71200000-0000-0000-0000-000000000001");
    public static readonly Guid DemoDevice1Id = Guid.Parse("71200000-0000-0000-0000-000000000002");
    public static readonly Guid DemoDevice2Id = Guid.Parse("71200000-0000-0000-0000-000000000003");

    private static readonly (int Sequence, string Code, string Name, bool RequiresInspection)[] DefaultStages =
    [
        (1, "RECEIVING", "Receiving & goods-in", false),
        (2, "KITTING", "Kitting", false),
        (3, "DISPATCH", "Dispatch", false),
        (4, "INSTALL", "Site installation", false),
        (5, "TESTING", "Integration testing", true),
        (6, "ACCEPTANCE", "Site acceptance", false),
        (7, "HANDOVER", "Handover", false),
        (8, "DECOMMISSION", "Decommission", false)
    ];

    private static readonly (string UnitType, string Prefix, string TypeCode, int Next)[] DefaultPatterns =
    [
        ("device", "DV", "D", 1),
        ("carton", "CTN", "C", 1),
        ("kit", "KIT", "K", 1),
        ("crate", "CRT", "R", 1),
        ("pallet_out", "PLT", "P", 1),
        ("pallet_in", "PLI", "I", 1),
        ("asset", "AST", "A", 1)
    ];

    private static readonly string[] RouteProductCodes = ["ITM-2000", "ITM-3000", "ITM-7000"];

    public int Order => 90;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (!await db.Set<TraceRoute>().AnyAsync(route => route.Id == RouteId, cancellationToken))
        {
            db.Set<TraceRoute>().Add(new TraceRoute
            {
                Id = RouteId,
                Code = TraceService.DefaultRouteCode,
                Name = "Equipment integration route",
                Description = "Receiving to decommission route for serialised equipment.",
                IsActive = true,
                Stages = DefaultStages.Select(stage => new TraceRouteStage
                {
                    Id = Guid.Parse($"71000000-0000-0000-0000-0000000000{stage.Sequence + 10:D2}"),
                    RouteId = RouteId,
                    Sequence = stage.Sequence,
                    Code = stage.Code,
                    Name = stage.Name,
                    RequiresInspection = stage.RequiresInspection
                }).ToList()
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        var existingPatterns = await db.Set<SerialPattern>().ToDictionaryAsync(pattern => pattern.UnitType, cancellationToken);
        for (var index = 0; index < DefaultPatterns.Length; index++)
        {
            var pattern = DefaultPatterns[index];
            if (!existingPatterns.ContainsKey(pattern.UnitType))
            {
                db.Set<SerialPattern>().Add(new SerialPattern
                {
                    Id = Guid.Parse($"71100000-0000-0000-0000-00000000000{index + 1}"),
                    UnitType = pattern.UnitType,
                    Prefix = pattern.Prefix,
                    TypeCode = pattern.TypeCode,
                    NextSequence = pattern.Next,
                    IsActive = true
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        var products = await db.Set<Item>().AsNoTracking()
            .Where(item => RouteProductCodes.Contains(item.Code))
            .ToDictionaryAsync(item => item.Code, cancellationToken);
        var existingProductRoutes = await db.Set<ProductRoute>().Select(link => link.ProductItemId).ToListAsync(cancellationToken);
        var productIndex = 0;
        foreach (var code in RouteProductCodes)
        {
            productIndex++;
            if (!products.TryGetValue(code, out var item) || existingProductRoutes.Contains(item.Id))
            {
                continue;
            }

            db.Set<ProductRoute>().Add(new ProductRoute
            {
                Id = Guid.Parse($"71400000-0000-0000-0000-00000000000{productIndex}"),
                ProductItemId = item.Id,
                RouteId = RouteId
            });
        }

        var reconciliationExisting = (await db.Set<StageReconciliation>().Select(row => row.StageCode).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        foreach (var stage in DefaultStages)
        {
            if (!reconciliationExisting.Contains(stage.Code))
            {
                db.Set<StageReconciliation>().Add(new StageReconciliation
                {
                    Id = Guid.Parse($"71300000-0000-0000-0000-0000000000{stage.Sequence:D2}"),
                    RouteId = RouteId,
                    StageCode = stage.Code,
                    InCount = 0,
                    OutCount = 0
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        if (!await db.Set<TraceUnit>().AnyAsync(unit => unit.UnitType == "carton", cancellationToken)
            && products.TryGetValue("ITM-2000", out var demoProduct))
        {
            var now = DateTimeOffset.UtcNow;
            var year = now.Year;
            var patterns = await db.Set<SerialPattern>().Where(pattern => pattern.UnitType == "carton" || pattern.UnitType == "device").ToListAsync(cancellationToken);
            var cartonPattern = patterns.Single(pattern => pattern.UnitType == "carton");
            var devicePattern = patterns.Single(pattern => pattern.UnitType == "device");
            var cartonSequence = cartonPattern.NextSequence;
            cartonPattern.NextSequence++;
            var cartonSerial = TraceSerial.Format(cartonPattern.Prefix, year, cartonSequence);
            var carton = new TraceUnit
            {
                Id = DemoCartonId,
                UnitType = "carton",
                Serial = cartonSerial,
                SerialYear = year,
                SequenceNumber = cartonSequence,
                ProductItemId = demoProduct.Id,
                RouteId = RouteId,
                StageCode = "RECEIVING",
                Status = "packed",
                Quantity = 2m,
                Uom = demoProduct.Uom,
                DeclaredQuantity = 2,
                CountedQuantity = 2,
                StageEnteredAt = now
            };
            db.Set<TraceUnit>().Add(carton);
            db.Set<ScanEvent>().Add(new ScanEvent
            {
                OccurredAt = now,
                UnitId = carton.Id,
                UnitSerial = carton.Serial,
                StageCode = "RECEIVING",
                ScanType = "in",
                Qty = 2m,
                DeviceId = "seed",
                Status = "ok",
                IdempotencyKey = $"seed:{carton.Id}:in",
                Payload = JsonSerializer.Serialize(new { serial = carton.Serial, product = demoProduct.Code, declared = 2, counted = 2, source = "seed" })
            });

            for (var index = 0; index < 2; index++)
            {
                var sequence = devicePattern.NextSequence;
                devicePattern.NextSequence++;
                var device = new TraceUnit
                {
                    Id = index == 0 ? DemoDevice1Id : DemoDevice2Id,
                    UnitType = "device",
                    Serial = TraceSerial.Format(devicePattern.Prefix, year, sequence),
                    SerialYear = year,
                    SequenceNumber = sequence,
                    ProductItemId = demoProduct.Id,
                    ParentId = carton.Id,
                    RouteId = RouteId,
                    StageCode = "RECEIVING",
                    Status = "active",
                    Quantity = 1m,
                    Uom = "EA",
                    StageEnteredAt = now
                };
                db.Set<TraceUnit>().Add(device);
                db.Set<ScanEvent>().Add(new ScanEvent
                {
                    OccurredAt = now,
                    UnitId = device.Id,
                    UnitSerial = device.Serial,
                    StageCode = "RECEIVING",
                    ScanType = "in",
                    Qty = 1m,
                    DeviceId = "seed",
                    Status = "ok",
                    IdempotencyKey = $"seed:{device.Id}:in",
                    Payload = JsonSerializer.Serialize(new { serial = device.Serial, product = demoProduct.Code, carton = carton.Serial, source = "seed" })
                });
            }

            var receiving = await db.Set<StageReconciliation>().SingleAsync(row => row.RouteId == RouteId && row.StageCode == "RECEIVING", cancellationToken);
            receiving.InCount += 3;
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
