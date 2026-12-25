using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Audit;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Quality.Services;
using Santechture.Modules.Trace.Contracts;
using Santechture.Modules.Trace.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Trace.Services;

/// <summary>Track &amp; Trace: routes, serials, receipts, labels, scans, holds, overrides, decommission and control tower.</summary>
public sealed partial class TraceService
{
    public const string DefaultRouteCode = "equipment-integration";
    public const string TerminalStageCode = "DECOMMISSION";
    public const string AcceptanceStageCode = "ACCEPTANCE";

    private static readonly HashSet<string> UnitTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "device", "kit", "carton", "crate", "pallet_in", "pallet_out"
    };

    private static readonly HashSet<string> ScanTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "in", "out", "consume", "pack", "unpack", "qc", "decommission"
    };

    private static readonly HashSet<string> HoldTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "installation", "documentation", "quality"
    };

    private static readonly HashSet<string> Dispositions = new(StringComparer.OrdinalIgnoreCase)
    {
        "scrap", "refurbish", "return", "disposal"
    };

    private readonly SantechtureDbContext db;
    private readonly DocumentNumberService numbers;
    private readonly QualityService quality;
    private readonly AuditService audit;

    public TraceService(SantechtureDbContext db, DocumentNumberService numbers, QualityService quality, AuditService audit)
    {
        this.db = db;
        this.numbers = numbers;
        this.quality = quality;
        this.audit = audit;
    }

    public async Task<List<TraceRouteResponse>> ListRoutesAsync(CancellationToken cancellationToken = default)
    {
        var routes = await db.Set<TraceRoute>().AsNoTracking()
            .Include(route => route.Stages)
            .OrderBy(route => route.Code)
            .Take(200)
            .ToListAsync(cancellationToken);
        return routes.Select(MapRoute).ToList();
    }

    public async Task<TraceRouteResponse> CreateRouteAsync(CreateRouteRequest request, CancellationToken cancellationToken = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToLowerInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation("Route code is required and must be 40 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation("Route name is required and must be 150 characters or fewer.");
        }

        if (await db.Set<TraceRoute>().AnyAsync(route => route.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Route '{code}' already exists.");
        }

        var inputs = request.Stages ?? [];
        if (inputs.Count == 0)
        {
            throw AppException.Validation("A route requires at least one stage.");
        }

        var stages = new List<TraceRouteStage>();
        var seenCodes = new HashSet<string>(StringComparer.Ordinal);
        var seenSequences = new HashSet<int>();
        foreach (var input in inputs)
        {
            var stageCode = (input.Code ?? string.Empty).Trim().ToUpperInvariant();
            var stageName = (input.Name ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(stageCode) || stageCode.Length > 40)
            {
                throw AppException.Validation("Every stage requires a code of at most 40 characters.");
            }

            if (string.IsNullOrWhiteSpace(stageName) || stageName.Length > 150)
            {
                throw AppException.Validation("Every stage requires a name of at most 150 characters.");
            }

            if (!seenCodes.Add(stageCode))
            {
                throw AppException.Validation($"Stage code '{stageCode}' is duplicated.");
            }

            if (!seenSequences.Add(input.Sequence))
            {
                throw AppException.Validation($"Stage sequence {input.Sequence} is duplicated.");
            }

            stages.Add(new TraceRouteStage
            {
                Sequence = input.Sequence,
                Code = stageCode,
                Name = stageName,
                RequiresInspection = input.RequiresInspection ?? false
            });
        }

        var route = new TraceRoute
        {
            Code = code,
            Name = name,
            Description = request.Description?.Trim().Truncate(500),
            IsActive = true,
            Stages = stages
        };
        db.Set<TraceRoute>().Add(route);
        await db.SaveChangesAsync(cancellationToken);
        return MapRoute(route);
    }

    public async Task<List<ProductRouteResponse>> ListProductRoutesAsync(CancellationToken cancellationToken = default)
    {
        var productRoutes = await db.Set<ProductRoute>().AsNoTracking().OrderBy(link => link.Id).Take(500).ToListAsync(cancellationToken);
        var itemIds = productRoutes.Select(link => link.ProductItemId).Distinct().ToList();
        var routeIds = productRoutes.Select(link => link.RouteId).Distinct().ToList();
        var items = itemIds.Count == 0
            ? new Dictionary<Guid, Item>()
            : await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var routes = routeIds.Count == 0
            ? new Dictionary<Guid, TraceRoute>()
            : await db.Set<TraceRoute>().AsNoTracking().Where(route => routeIds.Contains(route.Id)).ToDictionaryAsync(route => route.Id, cancellationToken);
        return productRoutes
            .Where(link => items.ContainsKey(link.ProductItemId) && routes.ContainsKey(link.RouteId))
            .Select(link =>
            {
                var item = items[link.ProductItemId];
                var route = routes[link.RouteId];
                return new ProductRouteResponse(link.Id, item.Id, item.Code, item.Name, route.Id, route.Code, route.Name);
            })
            .OrderBy(row => row.ProductCode, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<ProductRouteResponse> SetProductRouteAsync(SetProductRouteRequest request, CancellationToken cancellationToken = default)
    {
        var productCode = (request.ProductCode ?? string.Empty).Trim().ToUpperInvariant();
        var routeCode = (request.RouteCode ?? string.Empty).Trim().ToLowerInvariant();
        var item = await db.Set<Item>().SingleOrDefaultAsync(entry => entry.Code == productCode, cancellationToken)
            ?? throw AppException.Validation($"Product '{productCode}' not found.");
        var route = await db.Set<TraceRoute>().SingleOrDefaultAsync(entry => entry.Code == routeCode, cancellationToken)
            ?? throw AppException.Validation($"Route '{routeCode}' not found.");
        var link = await db.Set<ProductRoute>().SingleOrDefaultAsync(entry => entry.ProductItemId == item.Id, cancellationToken);
        if (link is null)
        {
            link = new ProductRoute { ProductItemId = item.Id, RouteId = route.Id };
            db.Set<ProductRoute>().Add(link);
        }
        else
        {
            link.RouteId = route.Id;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new ProductRouteResponse(link.Id, item.Id, item.Code, item.Name, route.Id, route.Code, route.Name);
    }

    public async Task<List<SerialPatternResponse>> ListSerialPatternsAsync(CancellationToken cancellationToken = default)
    {
        var patterns = await db.Set<SerialPattern>().AsNoTracking().OrderBy(pattern => pattern.UnitType).Take(200).ToListAsync(cancellationToken);
        return patterns.Select(pattern => new SerialPatternResponse(
            pattern.Id, pattern.UnitType, pattern.Prefix, pattern.TypeCode, pattern.NextSequence, pattern.IsActive)).ToList();
    }

    public async Task<List<TraceUnitSummary>> ListUnitsAsync(
        string? query,
        string? unitType,
        string? stageCode,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var units = db.Set<TraceUnit>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToUpperInvariant();
            units = units.Where(unit => unit.Serial.Contains(term) || (unit.AssetTag != null && unit.AssetTag.Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(unitType))
        {
            var type = unitType.Trim().ToLowerInvariant();
            units = units.Where(unit => unit.UnitType == type);
        }

        if (!string.IsNullOrWhiteSpace(stageCode))
        {
            var stage = stageCode.Trim().ToUpperInvariant();
            units = units.Where(unit => unit.StageCode == stage);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var state = status.Trim().ToLowerInvariant();
            units = units.Where(unit => unit.Status == state);
        }

        var list = await units.OrderByDescending(unit => unit.CreatedAt).Take(300).ToListAsync(cancellationToken);
        return await MapUnitsAsync(list, cancellationToken);
    }

    public async Task<TraceUnitDetailResponse> GetUnitAsync(string serial, int? year, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeSerial(serial);
        var query = db.Set<TraceUnit>().AsNoTracking().Where(unit => unit.Serial == normalized);
        if (year is { } serialYear)
        {
            query = query.Where(unit => unit.SerialYear == serialYear);
        }

        var unit = await query.OrderByDescending(unit => unit.SerialYear).FirstOrDefaultAsync(cancellationToken)
            ?? throw AppException.NotFound($"Unit '{normalized}' was not found.");
        var events = await db.Set<ScanEvent>().AsNoTracking()
            .Where(item => item.UnitId == unit.Id)
            .OrderBy(item => item.OccurredAt).ThenBy(item => item.Id)
            .Take(2000)
            .ToListAsync(cancellationToken);

        var ancestors = new List<TraceUnit>();
        var parentId = unit.ParentId;
        for (var depth = 0; parentId is { } id && depth < 20; depth++)
        {
            var parent = await db.Set<TraceUnit>().AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
            if (parent is null)
            {
                break;
            }

            ancestors.Add(parent);
            parentId = parent.ParentId;
        }

        ancestors.Reverse();
        var children = await db.Set<TraceUnit>().AsNoTracking()
            .Where(item => item.ParentId == unit.Id)
            .OrderBy(item => item.Serial)
            .Take(500)
            .ToListAsync(cancellationToken);

        var allUnits = new List<TraceUnit>(1 + ancestors.Count + children.Count) { unit };
        allUnits.AddRange(ancestors);
        allUnits.AddRange(children);
        var summaries = await MapUnitsAsync(allUnits, cancellationToken);
        var unitSummary = summaries[0];
        var ancestorSummaries = summaries.GetRange(1, ancestors.Count);
        var childrenSummaries = summaries.GetRange(1 + ancestors.Count, children.Count);

        SerialRangeResponse? range = null;
        if (!string.IsNullOrWhiteSpace(unit.AssetTag) && TraceSerial.TryParse(unit.AssetTag, out var prefix, out var tagYear, out var sequence))
        {
            var serialRange = await db.Set<SerialRange>().AsNoTracking()
                .Where(item => item.Prefix == prefix && item.Year == tagYear && item.FromSequence <= sequence && item.ToSequence >= sequence)
                .OrderByDescending(item => item.UpdatedAt)
                .FirstOrDefaultAsync(cancellationToken);
            if (serialRange is not null)
            {
                string? productCode = null;
                if (serialRange.ProductItemId is { } itemId)
                {
                    productCode = await db.Set<Item>().AsNoTracking()
                        .Where(item => item.Id == itemId)
                        .Select(item => item.Code)
                        .FirstOrDefaultAsync(cancellationToken);
                }

                range = new SerialRangeResponse(
                    serialRange.Id,
                    serialRange.Prefix,
                    serialRange.Year,
                    serialRange.FromSerial,
                    serialRange.ToSerial,
                    serialRange.FromSequence,
                    serialRange.ToSequence,
                    serialRange.Count,
                    productCode);
            }
        }

        return new TraceUnitDetailResponse(unitSummary, ancestorSummaries, childrenSummaries, events.Select(MapScanEvent).ToList(), range);
    }

    public async Task<TraceUnitSummary> CreateUnitAsync(CreateUnitRequest request, Guid? actorUserId, CancellationToken cancellationToken = default)
    {
        var unitType = (request.UnitType ?? string.Empty).Trim().ToLowerInvariant();
        if (!UnitTypes.Contains(unitType))
        {
            throw AppException.Validation("Unit type must be one of: device, kit, carton, crate, pallet_in, pallet_out.");
        }

        var now = DateTimeOffset.UtcNow;
        Item? item = null;
        TraceRoute? route;
        if (!string.IsNullOrWhiteSpace(request.ProductCode))
        {
            var productCode = request.ProductCode.Trim().ToUpperInvariant();
            item = await db.Set<Item>().AsNoTracking().SingleOrDefaultAsync(entry => entry.Code == productCode, cancellationToken)
                ?? throw AppException.Validation($"Product '{productCode}' not found.");
            var link = await db.Set<ProductRoute>().AsNoTracking().SingleOrDefaultAsync(entry => entry.ProductItemId == item.Id, cancellationToken)
                ?? throw AppException.Validation($"No trace route is configured for product {productCode}.");
            route = await db.Set<TraceRoute>().Include(entry => entry.Stages).SingleAsync(entry => entry.Id == link.RouteId, cancellationToken);
        }
        else
        {
            route = await db.Set<TraceRoute>().Include(entry => entry.Stages)
                .OrderBy(entry => entry.Code == DefaultRouteCode ? 0 : 1).ThenBy(entry => entry.Code)
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw AppException.Validation("No trace route is configured.");
        }

        var stages = route.Stages.OrderBy(stage => stage.Sequence).ToList();
        if (stages.Count == 0)
        {
            throw AppException.Validation($"Route '{route.Code}' has no stages.");
        }

        var firstStage = stages[0];
        var pattern = await db.Set<SerialPattern>().SingleOrDefaultAsync(entry => entry.UnitType == unitType, cancellationToken)
            ?? throw AppException.Validation($"No serial pattern is configured for unit type '{unitType}'.");
        string serial;
        int serialYear;
        int sequence;
        var year = request.Year ?? now.Year;
        if (!string.IsNullOrWhiteSpace(request.Serial))
        {
            serial = NormalizeSerial(request.Serial);
            if (!TraceSerial.TryParse(serial, out _, out serialYear, out sequence))
            {
                throw AppException.Validation("Serial must follow the format PREFIX-YYYY-NNNNNN (for example DV-2026-000001).");
            }

            if (await db.Set<TraceUnit>().AnyAsync(unit => unit.Serial == serial && unit.SerialYear == serialYear, cancellationToken))
            {
                throw AppException.Validation($"Serial '{serial}' already exists.");
            }

            if (sequence >= pattern.NextSequence)
            {
                pattern.NextSequence = sequence + 1;
            }
        }
        else
        {
            sequence = pattern.NextSequence;
            pattern.NextSequence++;
            serialYear = year;
            serial = TraceSerial.Format(pattern.Prefix, serialYear, sequence);
        }

        var unit = new TraceUnit
        {
            UnitType = unitType,
            Serial = serial,
            SerialYear = serialYear,
            SequenceNumber = sequence,
            ProductItemId = item?.Id,
            RouteId = route.Id,
            StageCode = firstStage.Code,
            Status = "active",
            Quantity = 1m,
            Uom = "EA",
            StageEnteredAt = now
        };
        db.Set<TraceUnit>().Add(unit);
        db.Set<ScanEvent>().Add(new ScanEvent
        {
            OccurredAt = now,
            UnitId = unit.Id,
            UnitSerial = unit.Serial,
            StageCode = firstStage.Code,
            ScanType = "in",
            Qty = 1m,
            DeviceId = "provisioning",
            OperatorId = actorUserId,
            Status = "ok",
            IdempotencyKey = $"provision:{unit.Id}:in",
            Payload = JsonSerializer.Serialize(new { serial = unit.Serial, unitType, stage = firstStage.Code, source = "create" })
        });
        var reconciliation = await GetOrCreateReconciliationAsync(route.Id, firstStage.Code, cancellationToken);
        reconciliation.InCount++;
        await db.SaveChangesAsync(cancellationToken);

        var childSerials = (request.ChildSerials ?? []).Select(NormalizeSerial).Where(value => value.Length > 0).Distinct().ToList();
        if (childSerials.Count > 0)
        {
            await ScanAsync(
                new ScanRequest(unit.Serial, firstStage.Code, "pack", unit.SerialYear, null, null, childSerials),
                $"provision:{unit.Id}:pack",
                "provisioning",
                actorUserId,
                deviceIdFromApiKey: false,
                cancellationToken);
        }

        return (await MapUnitsAsync([unit], cancellationToken))[0];
    }

    public async Task<ReceiptResponse> ReceiveSupplierCartonAsync(ReceiveSupplierCartonRequest request, CancellationToken cancellationToken = default)
    {
        var productCode = (request.ProductCode ?? string.Empty).Trim().ToUpperInvariant();
        var product = await db.Set<Item>().AsNoTracking().SingleOrDefaultAsync(item => item.Code == productCode, cancellationToken)
            ?? throw AppException.Validation($"Product '{productCode}' not found.");
        if (request.DeclaredQuantity < 1)
        {
            throw AppException.Validation("Declared quantity must be at least 1.");
        }

        if (request.CountedQuantity < 0 || request.CountedQuantity > 1000)
        {
            throw AppException.Validation("Counted quantity must be between 0 and 1000.");
        }

        var link = await db.Set<ProductRoute>().AsNoTracking().SingleOrDefaultAsync(entry => entry.ProductItemId == product.Id, cancellationToken)
            ?? throw AppException.Validation($"No trace route is configured for product {productCode}.");
        var route = await db.Set<TraceRoute>().Include(entry => entry.Stages).SingleAsync(entry => entry.Id == link.RouteId, cancellationToken);
        var firstStage = route.Stages.OrderBy(stage => stage.Sequence).FirstOrDefault()
            ?? throw AppException.Validation($"Route '{route.Code}' has no stages.");

        var now = DateTimeOffset.UtcNow;
        var patterns = await db.Set<SerialPattern>()
            .Where(pattern => pattern.UnitType == "carton" || pattern.UnitType == "device")
            .ToListAsync(cancellationToken);
        var cartonPattern = patterns.FirstOrDefault(pattern => pattern.UnitType == "carton")
            ?? throw AppException.Validation("No serial pattern is configured for unit type 'carton'.");
        var devicePattern = patterns.FirstOrDefault(pattern => pattern.UnitType == "device")
            ?? throw AppException.Validation("No serial pattern is configured for unit type 'device'.");

        string cartonSerial;
        int cartonYear;
        int cartonSequence;
        if (!string.IsNullOrWhiteSpace(request.CartonSerial))
        {
            cartonSerial = NormalizeSerial(request.CartonSerial);
            if (!TraceSerial.TryParse(cartonSerial, out _, out cartonYear, out cartonSequence))
            {
                throw AppException.Validation("Carton serial must follow the format PREFIX-YYYY-NNNNNN (for example CTN-2026-000001).");
            }

            if (await db.Set<TraceUnit>().AnyAsync(unit => unit.Serial == cartonSerial && unit.SerialYear == cartonYear, cancellationToken))
            {
                throw AppException.Validation($"Serial '{cartonSerial}' already exists.");
            }

            if (cartonSequence >= cartonPattern.NextSequence)
            {
                cartonPattern.NextSequence = cartonSequence + 1;
            }
        }
        else
        {
            cartonYear = request.Year ?? now.Year;
            cartonSequence = cartonPattern.NextSequence;
            cartonPattern.NextSequence++;
            cartonSerial = TraceSerial.Format(cartonPattern.Prefix, cartonYear, cartonSequence);
        }

        var carton = new TraceUnit
        {
            UnitType = "carton",
            Serial = cartonSerial,
            SerialYear = cartonYear,
            SequenceNumber = cartonSequence,
            ProductItemId = product.Id,
            RouteId = route.Id,
            StageCode = firstStage.Code,
            Status = request.CountedQuantity > 0 ? "packed" : "active",
            Quantity = request.CountedQuantity,
            Uom = product.Uom,
            DeclaredQuantity = request.DeclaredQuantity,
            CountedQuantity = request.CountedQuantity,
            StageEnteredAt = now
        };
        db.Set<TraceUnit>().Add(carton);
        db.Set<ScanEvent>().Add(new ScanEvent
        {
            OccurredAt = now,
            UnitId = carton.Id,
            UnitSerial = carton.Serial,
            StageCode = firstStage.Code,
            ScanType = "in",
            Qty = request.CountedQuantity,
            DeviceId = "receipt",
            Location = request.Location?.Trim().Truncate(120),
            Status = "ok",
            IdempotencyKey = $"receipt:{carton.Id}:carton:in",
            Payload = JsonSerializer.Serialize(new
            {
                serial = carton.Serial,
                product = product.Code,
                declared = request.DeclaredQuantity,
                counted = request.CountedQuantity,
                supplier = request.SupplierName
            })
        });

        var children = new List<TraceUnit>(request.CountedQuantity);
        var deviceYear = request.Year ?? now.Year;
        for (var index = 0; index < request.CountedQuantity; index++)
        {
            var sequence = devicePattern.NextSequence;
            devicePattern.NextSequence++;
            var device = new TraceUnit
            {
                UnitType = "device",
                Serial = TraceSerial.Format(devicePattern.Prefix, deviceYear, sequence),
                SerialYear = deviceYear,
                SequenceNumber = sequence,
                ProductItemId = product.Id,
                ParentId = carton.Id,
                RouteId = route.Id,
                StageCode = firstStage.Code,
                Status = "active",
                Quantity = 1m,
                Uom = "EA",
                StageEnteredAt = now
            };
            children.Add(device);
            db.Set<TraceUnit>().Add(device);
            db.Set<ScanEvent>().Add(new ScanEvent
            {
                OccurredAt = now,
                UnitId = device.Id,
                UnitSerial = device.Serial,
                StageCode = firstStage.Code,
                ScanType = "in",
                Qty = 1m,
                DeviceId = "receipt",
                Location = request.Location?.Trim().Truncate(120),
                Status = "ok",
                IdempotencyKey = $"receipt:{device.Id}:in",
                Payload = JsonSerializer.Serialize(new { serial = device.Serial, product = product.Code, carton = carton.Serial })
            });
        }

        var reconciliation = await GetOrCreateReconciliationAsync(route.Id, firstStage.Code, cancellationToken);
        reconciliation.InCount += 1 + children.Count;

        string? exceptionNo = null;
        if (request.DeclaredQuantity != request.CountedQuantity)
        {
            exceptionNo = await numbers.NextAsync("TEX", cancellationToken);
            db.Set<TraceException>().Add(new TraceException
            {
                ExceptionNo = exceptionNo,
                UnitSerial = carton.Serial,
                StageCode = firstStage.Code,
                ExceptionType = "quantity_mismatch",
                Message = $"Supplier carton {carton.Serial}: declared {request.DeclaredQuantity}, counted {request.CountedQuantity} for {product.Code}.",
                DeviceId = "receipt",
                Status = "open"
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        var childSummaries = await MapUnitsAsync(children, cancellationToken);
        return new ReceiptResponse(
            carton.Id,
            carton.Serial,
            TraceSerial.Payload(carton.UnitType, carton.SerialYear, carton.SequenceNumber),
            product.Code,
            product.Name,
            request.DeclaredQuantity,
            request.CountedQuantity,
            request.DeclaredQuantity != request.CountedQuantity,
            exceptionNo,
            firstStage.Code,
            request.SupplierName?.Trim().Truncate(120),
            now,
            childSummaries);
    }

    public async Task<List<LabelResponse>> PrintLabelsAsync(
        PrintLabelsRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var serials = (request.Serials ?? [])
            .Select(NormalizeSerial)
            .Where(serial => serial.Length > 0)
            .Distinct()
            .ToList();
        if (serials.Count == 0)
        {
            throw AppException.Validation("At least one serial is required.");
        }

        if (serials.Count > 100)
        {
            throw AppException.Validation("At most 100 labels can be printed per request.");
        }

        var units = await db.Set<TraceUnit>().Where(unit => serials.Contains(unit.Serial)).OrderBy(unit => unit.Serial).ToListAsync(cancellationToken);
        if (units.Count != serials.Count)
        {
            var missing = serials.Where(serial => units.All(unit => unit.Serial != serial)).ToList();
            throw AppException.NotFound($"Unknown serial(s): {string.Join(", ", missing)}.");
        }

        var reason = request.Reason?.Trim().Truncate(200);
        if (units.Any(unit => unit.LabelPrintCount > 0) && string.IsNullOrWhiteSpace(reason))
        {
            throw AppException.Validation("A reprint reason is required for labels that have already been printed.");
        }

        var now = DateTimeOffset.UtcNow;
        var itemIds = units.Where(unit => unit.ProductItemId != null).Select(unit => unit.ProductItemId!.Value).Distinct().ToList();
        var items = itemIds.Count == 0
            ? new Dictionary<Guid, Item>()
            : await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var responses = new List<LabelResponse>(units.Count);
        foreach (var unit in units)
        {
            var isReprint = unit.LabelPrintCount > 0;
            unit.LabelPrintCount++;
            unit.LabelPrintedAt = now;
            var unitName = unit.ProductItemId is { } itemId && items.TryGetValue(itemId, out var item)
                ? item.Name
                : unit.UnitType.Replace('_', ' ');
            var payload = TraceSerial.Payload(unit.UnitType, unit.SerialYear, unit.SequenceNumber);
            responses.Add(new LabelResponse(unit.Serial, unit.UnitType, unitName, unit.LabelPrintCount, isReprint, payload, payload, now));
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var unit in units)
        {
            var label = responses.First(response => response.Serial == unit.Serial);
            await audit.RecordAsync(
                "trace.label.print",
                "trace_unit",
                unit.Id.ToString(),
                after: new { unit.Serial, unit.LabelPrintCount, label.IsReprint, reason },
                actorUserId: actorUserId,
                cancellationToken: cancellationToken);
        }

        return responses;
    }

    private async Task<List<TraceUnitSummary>> MapUnitsAsync(IReadOnlyList<TraceUnit> units, CancellationToken cancellationToken)
    {
        if (units.Count == 0)
        {
            return [];
        }

        var itemIds = units.Where(unit => unit.ProductItemId != null).Select(unit => unit.ProductItemId!.Value).Distinct().ToList();
        var items = itemIds.Count == 0
            ? new Dictionary<Guid, Item>()
            : await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var routeIds = units.Where(unit => unit.RouteId != null).Select(unit => unit.RouteId!.Value).Distinct().ToList();
        var routes = routeIds.Count == 0
            ? new Dictionary<Guid, TraceRoute>()
            : await db.Set<TraceRoute>().AsNoTracking().Where(route => routeIds.Contains(route.Id)).ToDictionaryAsync(route => route.Id, cancellationToken);
        var parentIds = units.Where(unit => unit.ParentId != null).Select(unit => unit.ParentId!.Value).Distinct().ToList();
        var parentSerials = parentIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<TraceUnit>().AsNoTracking().Where(unit => parentIds.Contains(unit.Id)).ToDictionaryAsync(unit => unit.Id, unit => unit.Serial, cancellationToken);

        return units.Select(unit =>
        {
            Item? item = null;
            if (unit.ProductItemId is { } itemId)
            {
                items.TryGetValue(itemId, out item);
            }

            TraceRoute? route = null;
            if (unit.RouteId is { } routeId)
            {
                routes.TryGetValue(routeId, out route);
            }

            string? parentSerial = null;
            if (unit.ParentId is { } parentId)
            {
                parentSerials.TryGetValue(parentId, out parentSerial);
            }

            return new TraceUnitSummary(
                unit.Id,
                unit.UnitType,
                unit.Serial,
                unit.SerialYear,
                TraceSerial.Payload(unit.UnitType, unit.SerialYear, unit.SequenceNumber),
                unit.Status,
                unit.StageCode,
                unit.ParentId,
                parentSerial,
                unit.ProductItemId,
                item?.Code,
                item?.Name,
                unit.RouteId,
                route?.Code,
                unit.Quantity,
                unit.Uom,
                unit.AssetTag,
                unit.LabelPrintCount,
                unit.LabelPrintedAt,
                unit.StageEnteredAt);
        }).ToList();
    }

    private static TraceRouteResponse MapRoute(TraceRoute route) =>
        new(
            route.Id,
            route.Code,
            route.Name,
            route.Description,
            route.IsActive,
            route.Stages.OrderBy(stage => stage.Sequence)
                .Select(stage => new RouteStageResponse(stage.Id, stage.Sequence, stage.Code, stage.Name, stage.RequiresInspection))
                .ToList());

    private static ScanEventResponse MapScanEvent(ScanEvent item) =>
        new(
            item.Id,
            item.OccurredAt,
            item.UnitId,
            item.UnitSerial,
            item.StageCode,
            item.ScanType,
            item.Qty,
            item.DeviceId,
            item.Location,
            item.OperatorId,
            item.Status,
            item.OverrideReason,
            item.OverrideId,
            item.Payload);

    private static string NormalizeSerial(string? serial) => (serial ?? string.Empty).Trim().ToUpperInvariant();

    private async Task<StageReconciliation> GetOrCreateReconciliationAsync(Guid routeId, string stageCode, CancellationToken cancellationToken)
    {
        var row = db.Set<StageReconciliation>().Local.FirstOrDefault(entry => entry.RouteId == routeId && entry.StageCode == stageCode)
                  ?? await db.Set<StageReconciliation>().FirstOrDefaultAsync(entry => entry.RouteId == routeId && entry.StageCode == stageCode, cancellationToken);
        if (row is null)
        {
            row = new StageReconciliation { RouteId = routeId, StageCode = stageCode };
            db.Set<StageReconciliation>().Add(row);
        }

        return row;
    }

    private async Task RecordStageTransitionAsync(Guid routeId, string fromStage, string toStage, int count, CancellationToken cancellationToken)
    {
        if (count <= 0)
        {
            return;
        }

        var outRow = await GetOrCreateReconciliationAsync(routeId, fromStage, cancellationToken);
        outRow.OutCount += count;
        var inRow = await GetOrCreateReconciliationAsync(routeId, toStage, cancellationToken);
        inRow.InCount += count;
    }
}
