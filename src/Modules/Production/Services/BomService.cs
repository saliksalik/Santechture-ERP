using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Modules.Procurement.Services;
using Santechture.Modules.Production.Contracts;
using Santechture.Modules.Production.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Production.Services;

public sealed record BomOrderMaterial(Guid ItemId, decimal QuantityPerUnit, decimal StandardUnitCost);

public sealed record BomOrderOperation(
    int Sequence,
    string Name,
    Guid WorkCentreId,
    string WorkCentreCode,
    decimal StandardMinutes,
    decimal LabourRate,
    decimal OverheadRate);

public sealed record BomOrderSnapshot(
    Bom Bom,
    decimal MaterialCost,
    decimal LabourCost,
    decimal OverheadCost,
    decimal TotalCost,
    IReadOnlyList<BomOrderMaterial> Materials,
    IReadOnlyList<BomOrderOperation> Operations);

/// <summary>Bills of material, routings, cost roll-up and MRP-lite for the production module.</summary>
public sealed class BomService(SantechtureDbContext db, RequisitionService requisitions)
{
    public async Task<List<WorkCentreResponse>> ListWorkCentresAsync(CancellationToken cancellationToken = default) =>
        await db.Set<WorkCentre>().AsNoTracking()
            .OrderBy(item => item.Code)
            .Take(500)
            .Select(item => new WorkCentreResponse(item.Id, item.Code, item.Name, item.HourlyRate, item.OverheadRatePerHour, item.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<WorkCentreResponse> CreateWorkCentreAsync(CreateWorkCentreRequest request, CancellationToken cancellationToken = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation("Work centre code is required and must be 40 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation("Work centre name is required and must be 150 characters or fewer.");
        }

        if (request.HourlyRate < 0 || request.OverheadRatePerHour < 0)
        {
            throw AppException.Validation("Work centre rates cannot be negative.");
        }

        if (await db.Set<WorkCentre>().AnyAsync(item => item.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Work centre '{code}' already exists.");
        }

        var centre = new WorkCentre
        {
            Code = code,
            Name = name,
            HourlyRate = decimal.Round(request.HourlyRate, 4),
            OverheadRatePerHour = decimal.Round(request.OverheadRatePerHour, 4),
            IsActive = true
        };
        db.Set<WorkCentre>().Add(centre);
        await db.SaveChangesAsync(cancellationToken);
        return new WorkCentreResponse(centre.Id, centre.Code, centre.Name, centre.HourlyRate, centre.OverheadRatePerHour, centre.IsActive);
    }

    public async Task<List<BomResponse>> ListBomsAsync(CancellationToken cancellationToken = default)
    {
        var boms = await db.Set<Bom>().AsNoTracking()
            .Include(bom => bom.Lines)
            .Include(bom => bom.Operations)
            .AsSplitQuery()
            .OrderBy(bom => bom.Code)
            .Take(500)
            .ToListAsync(cancellationToken);
        return await MapBomsAsync(boms, cancellationToken);
    }

    public async Task<BomResponse> CreateBomAsync(CreateBomRequest request, CancellationToken cancellationToken = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation("BOM code is required and must be 40 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            throw AppException.Validation("BOM name is required and must be 200 characters or fewer.");
        }

        if (await db.Set<Bom>().AnyAsync(bom => bom.Code == code, cancellationToken))
        {
            throw AppException.Validation($"BOM '{code}' already exists.");
        }

        var product = await db.Set<Item>().SingleOrDefaultAsync(item => item.Id == request.ProductItemId, cancellationToken)
            ?? throw AppException.Validation("Product item not found.");
        if (!product.IsActive)
        {
            throw AppException.Validation("Product item is inactive.");
        }

        var scrapPercent = decimal.Round(request.ScrapPercent ?? 0m, 2);
        if (scrapPercent < 0 || scrapPercent > 100)
        {
            throw AppException.Validation("Scrap allowance must be between 0 and 100 percent.");
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw AppException.Validation("A BOM requires at least one component line.");
        }

        var itemIds = request.Lines.Select(line => line.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var lines = new List<BomLine>();
        foreach (var input in request.Lines)
        {
            if (!items.TryGetValue(input.ItemId, out var component) || !component.IsActive)
            {
                throw AppException.Validation("BOM contains an unknown or inactive component item.");
            }

            if (input.Quantity <= 0)
            {
                throw AppException.Validation($"Quantity for {component.Code} must be greater than zero.");
            }

            if (input.ItemId == request.ProductItemId)
            {
                throw AppException.Validation("A BOM cannot contain its own product as a component.");
            }

            lines.Add(new BomLine { ItemId = input.ItemId, Quantity = decimal.Round(input.Quantity, 4) });
        }

        var operations = new List<BomOperation>();
        if (request.Operations is { Count: > 0 })
        {
            var centreIds = request.Operations.Select(operation => operation.WorkCentreId).Distinct().ToList();
            var centres = await db.Set<WorkCentre>().AsNoTracking().Where(centre => centreIds.Contains(centre.Id)).ToDictionaryAsync(centre => centre.Id, cancellationToken);
            var sequence = 0;
            foreach (var input in request.Operations)
            {
                sequence++;
                if (!centres.ContainsKey(input.WorkCentreId))
                {
                    throw AppException.Validation("Routing references an unknown work centre.");
                }

                if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 150)
                {
                    throw AppException.Validation("Operation name is required and must be 150 characters or fewer.");
                }

                if (input.StandardMinutes <= 0)
                {
                    throw AppException.Validation($"Standard minutes for '{input.Name}' must be greater than zero.");
                }

                operations.Add(new BomOperation
                {
                    Sequence = input.Sequence > 0 ? input.Sequence : sequence,
                    Name = input.Name.Trim(),
                    WorkCentreId = input.WorkCentreId,
                    StandardMinutes = decimal.Round(input.StandardMinutes, 2)
                });
            }
        }

        var bom = new Bom
        {
            Code = code,
            Name = name,
            ProductItemId = product.Id,
            Route = string.IsNullOrWhiteSpace(request.Route) ? "standard" : request.Route.Trim().ToLowerInvariant().Replace(' ', '-').Truncate(40)!,
            ProjectType = string.IsNullOrWhiteSpace(request.ProjectType) ? "standard" : request.ProjectType.Trim().ToLowerInvariant().Replace(' ', '-').Truncate(40)!,
            ScrapPercent = scrapPercent,
            IsActive = true,
            Lines = lines,
            Operations = operations
        };
        db.Set<Bom>().Add(bom);
        await db.SaveChangesAsync(cancellationToken);
        await RollUpAsync(bom.Id, cancellationToken);
        return (await MapBomsAsync([bom], cancellationToken)).Single();
    }

    public async Task<CostRollupResponse> RollUpAsync(Guid bomId, CancellationToken cancellationToken = default)
    {
        var catalog = await LoadCatalogAsync(track: true, cancellationToken);
        var bom = catalog.Boms.SingleOrDefault(item => item.Id == bomId) ?? throw AppException.NotFound("BOM not found.");
        var results = new Dictionary<Guid, CostResult>();
        var target = Compute(bom, catalog, results, []);
        var now = DateTimeOffset.UtcNow;
        foreach (var (computedBomId, result) in results)
        {
            var entity = catalog.Boms.Single(item => item.Id == computedBomId);
            entity.StandardMaterialCost = result.Material;
            entity.StandardLabourCost = result.Labour;
            entity.StandardOverheadCost = result.Overhead;
            entity.StandardTotalCost = result.Total;
            entity.RolledUpAt = now;
            if (catalog.Items.TryGetValue(entity.ProductItemId, out var product))
            {
                product.StandardCost = result.Total;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return new CostRollupResponse(
            bom.Id,
            bom.Code,
            catalog.Items[bom.ProductItemId].Code,
            catalog.Items[bom.ProductItemId].Name,
            bom.ScrapPercent,
            target.Material,
            target.Labour,
            target.Overhead,
            target.Total,
            now,
            target.Lines,
            MapOperations(bom.Operations, catalog.WorkCentres));
    }

    public async Task<BomOrderSnapshot> GetOrderSnapshotAsync(Guid bomId, CancellationToken cancellationToken = default)
    {
        var catalog = await LoadCatalogAsync(track: false, cancellationToken);
        var bom = catalog.Boms.SingleOrDefault(item => item.Id == bomId) ?? throw AppException.NotFound("BOM not found.");
        if (!bom.IsActive)
        {
            throw AppException.Validation("BOM is inactive.");
        }

        var result = Compute(bom, catalog, new Dictionary<Guid, CostResult>(), []);
        var materials = result.Lines
            .Select(line => new BomOrderMaterial(line.ItemId, decimal.Round(line.Quantity * line.ScrapMultiplier, 4), line.UnitCost))
            .ToList();
        var operations = bom.Operations
            .OrderBy(operation => operation.Sequence)
            .Select(operation =>
            {
                var centre = catalog.WorkCentres[operation.WorkCentreId];
                return new BomOrderOperation(
                    operation.Sequence,
                    operation.Name,
                    operation.WorkCentreId,
                    centre.Code,
                    operation.StandardMinutes,
                    centre.HourlyRate,
                    centre.OverheadRatePerHour);
            })
            .ToList();
        return new BomOrderSnapshot(bom, result.Material, result.Labour, result.Overhead, result.Total, materials, operations);
    }

    public async Task<MrpResponse> GetMrpAsync(Guid bomId, decimal quantity, int horizonDays, CancellationToken cancellationToken = default)
    {
        if (quantity <= 0 || quantity > 100000)
        {
            throw AppException.Validation("MRP quantity must be between 0 and 100000.");
        }

        var horizon = horizonDays is > 0 and <= 365 ? horizonDays : 30;
        var catalog = await LoadCatalogAsync(track: false, cancellationToken);
        var bom = catalog.Boms.SingleOrDefault(item => item.Id == bomId) ?? throw AppException.NotFound("BOM not found.");
        var perUnit = new Dictionary<Guid, decimal>();
        CollectLeafRequirements(bom, 1m, catalog, perUnit, []);
        var itemIds = perUnit.Keys.ToList();

        var onHandRows = await db.Set<StockLedgerEntry>().AsNoTracking()
            .Where(entry => entry.Status == "unrestricted" && itemIds.Contains(entry.ItemId))
            .GroupBy(entry => entry.ItemId)
            .Select(group => new { ItemId = group.Key, Quantity = group.Sum(entry => entry.Quantity) })
            .ToListAsync(cancellationToken);
        var onHand = onHandRows.ToDictionary(row => row.ItemId, row => Math.Max(0m, row.Quantity));

        var cutoff = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(horizon));
        var openPoLines = await (
            from order in db.Set<PurchaseOrder>().AsNoTracking()
            join line in db.Set<PurchaseOrderLine>() on order.Id equals line.OrderId
            where itemIds.Contains(line.ItemId)
                  && order.Status != "draft"
                  && order.Status != "cancelled"
                  && order.Status != "closed"
                  && line.Quantity > line.ReceivedQuantity
                  && (order.ExpectedDate == null || order.ExpectedDate <= cutoff)
            select new { line.ItemId, line.Quantity, line.ReceivedQuantity }
        ).ToListAsync(cancellationToken);
        var openPo = openPoLines
            .GroupBy(line => line.ItemId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity - line.ReceivedQuantity));

        var lines = new List<MrpLine>();
        foreach (var (itemId, qtyPerUnit) in perUnit)
        {
            if (!catalog.Items.TryGetValue(itemId, out var item))
            {
                throw AppException.Validation($"Item {itemId} in BOM {bom.Code} no longer exists.");
            }

            var required = decimal.Round(qtyPerUnit * quantity, 4);
            var available = onHand.GetValueOrDefault(itemId) + openPo.GetValueOrDefault(itemId);
            var shortage = decimal.Round(Math.Max(0m, required - available), 4);
            lines.Add(new MrpLine(
                item.Id,
                item.Code,
                item.Name,
                item.Uom,
                decimal.Round(qtyPerUnit, 4),
                required,
                decimal.Round(onHand.GetValueOrDefault(itemId), 4),
                decimal.Round(openPo.GetValueOrDefault(itemId), 4),
                shortage,
                item.StandardCost,
                decimal.Round(shortage * item.StandardCost, 2)));
        }

        var ordered = lines.OrderBy(line => line.ItemCode).ToList();
        return new MrpResponse(
            bom.Id,
            bom.Code,
            catalog.Items[bom.ProductItemId].Code,
            catalog.Items[bom.ProductItemId].Name,
            quantity,
            horizon,
            decimal.Round(ordered.Sum(line => line.EstimatedPurchaseCost), 2),
            ordered);
    }

    public async Task<PurchaseRequestResponse> CreateMrpDraftPrAsync(CreateMrpDraftPrRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var mrp = await GetMrpAsync(request.BomId, request.Quantity, 30, cancellationToken);
        var shortages = mrp.Lines.Where(line => line.ShortageQuantity > 0).ToList();
        if (shortages.Count == 0)
        {
            throw AppException.Validation("No material shortages found — a draft requisition is not required.");
        }

        var lines = shortages
            .Select(line => new PurchaseRequestLineInput(line.ItemId, decimal.Round(line.ShortageQuantity, 2), line.StandardCost))
            .ToList();
        var pr = await requisitions.CreateAsync(
            new CreatePurchaseRequestRequest(
                $"MRP draft — {mrp.ProductItemCode} × {request.Quantity:0.##} ({mrp.BomCode})",
                string.IsNullOrWhiteSpace(request.CostCentre) ? "CC-OPS" : request.CostCentre.Trim().ToUpperInvariant(),
                string.IsNullOrWhiteSpace(request.AccountCode) ? "6100" : request.AccountCode.Trim(),
                $"Auto-generated from MRP shortages for {mrp.BomCode}",
                null,
                lines),
            actorUserId,
            cancellationToken);
        return pr;
    }

    private sealed class Catalog
    {
        public List<Bom> Boms { get; init; } = [];

        public Dictionary<Guid, List<Bom>> ActiveBomsByProduct { get; init; } = [];

        public Dictionary<Guid, Item> Items { get; init; } = [];

        public Dictionary<Guid, WorkCentre> WorkCentres { get; init; } = [];
    }

    private sealed class CostResult
    {
        public decimal Material { get; init; }

        public decimal Labour { get; init; }

        public decimal Overhead { get; init; }

        public decimal Total => decimal.Round(Material + Labour + Overhead, 4);

        public List<CostRollupLine> Lines { get; init; } = [];
    }

    private async Task<Catalog> LoadCatalogAsync(bool track, CancellationToken cancellationToken)
    {
        var bomQuery = db.Set<Bom>().Include(bom => bom.Lines).Include(bom => bom.Operations).AsSplitQuery().OrderBy(bom => bom.Code).AsQueryable();
        var itemQuery = db.Set<Item>().AsQueryable();
        var centreQuery = db.Set<WorkCentre>().AsQueryable();
        if (!track)
        {
            bomQuery = bomQuery.AsNoTracking();
            itemQuery = itemQuery.AsNoTracking();
            centreQuery = centreQuery.AsNoTracking();
        }

        var boms = await bomQuery.ToListAsync(cancellationToken);
        return new Catalog
        {
            Boms = boms,
            ActiveBomsByProduct = boms
                .Where(bom => bom.IsActive)
                .GroupBy(bom => bom.ProductItemId)
                .ToDictionary(group => group.Key, group => group.OrderBy(bom => bom.Code).ToList()),
            Items = await itemQuery.ToDictionaryAsync(item => item.Id, cancellationToken),
            WorkCentres = await centreQuery.ToDictionaryAsync(centre => centre.Id, cancellationToken)
        };
    }

    private CostResult Compute(Bom bom, Catalog catalog, Dictionary<Guid, CostResult> results, HashSet<Guid> visiting)
    {
        if (results.TryGetValue(bom.Id, out var cached))
        {
            return cached;
        }

        if (!visiting.Add(bom.Id))
        {
            throw AppException.Validation($"BOM cycle detected at {bom.Code}.");
        }

        try
        {
            var material = 0m;
            var labour = 0m;
            var overhead = 0m;
            var lines = new List<CostRollupLine>();
            foreach (var line in bom.Lines.OrderBy(line => line.ItemId))
            {
                if (!catalog.Items.TryGetValue(line.ItemId, out var component))
                {
                    throw AppException.Validation($"Component item {line.ItemId} on BOM {bom.Code} was not found.");
                }

                var subBom = ActiveSubBom(catalog, line.ItemId, bom.Id);
                decimal unitCost;
                var fromSubAssembly = false;
                if (subBom is not null)
                {
                    unitCost = Compute(subBom, catalog, results, visiting).Total;
                    fromSubAssembly = true;
                }
                else
                {
                    unitCost = component.StandardCost;
                }

                var multiplier = 1m + bom.ScrapPercent / 100m;
                var extended = decimal.Round(line.Quantity * multiplier * unitCost, 4);
                material += extended;
                lines.Add(new CostRollupLine(line.ItemId, component.Code, component.Name, line.Quantity, multiplier, decimal.Round(unitCost, 4), extended, fromSubAssembly));
            }

            foreach (var operation in bom.Operations.OrderBy(operation => operation.Sequence))
            {
                if (!catalog.WorkCentres.TryGetValue(operation.WorkCentreId, out var centre))
                {
                    throw AppException.Validation($"Work centre {operation.WorkCentreId} on BOM {bom.Code} was not found.");
                }

                var hours = operation.StandardMinutes / 60m;
                labour += hours * centre.HourlyRate;
                overhead += hours * centre.OverheadRatePerHour;
            }

            var result = new CostResult
            {
                Material = decimal.Round(material, 4),
                Labour = decimal.Round(labour, 4),
                Overhead = decimal.Round(overhead, 4),
                Lines = lines
            };
            results[bom.Id] = result;
            return result;
        }
        finally
        {
            visiting.Remove(bom.Id);
        }
    }

    private static Bom? ActiveSubBom(Catalog catalog, Guid productItemId, Guid excludeBomId) =>
        catalog.ActiveBomsByProduct.TryGetValue(productItemId, out var candidates)
            ? candidates.FirstOrDefault(bom => bom.Id != excludeBomId)
            : null;

    private void CollectLeafRequirements(Bom bom, decimal multiplier, Catalog catalog, Dictionary<Guid, decimal> perUnit, HashSet<Guid> visiting)
    {
        if (!visiting.Add(bom.Id))
        {
            throw AppException.Validation($"BOM cycle detected at {bom.Code}.");
        }

        try
        {
            var factor = 1m + bom.ScrapPercent / 100m;
            foreach (var line in bom.Lines)
            {
                var quantity = multiplier * line.Quantity * factor;
                var subBom = ActiveSubBom(catalog, line.ItemId, bom.Id);
                if (subBom is not null)
                {
                    CollectLeafRequirements(subBom, quantity, catalog, perUnit, visiting);
                }
                else
                {
                    perUnit[line.ItemId] = perUnit.GetValueOrDefault(line.ItemId) + quantity;
                }
            }
        }
        finally
        {
            visiting.Remove(bom.Id);
        }
    }

    private async Task<List<BomResponse>> MapBomsAsync(IReadOnlyList<Bom> boms, CancellationToken cancellationToken)
    {
        if (boms.Count == 0)
        {
            return [];
        }

        var itemIds = boms.Select(bom => bom.ProductItemId)
            .Concat(boms.SelectMany(bom => bom.Lines).Select(line => line.ItemId))
            .Distinct()
            .ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var centreIds = boms.SelectMany(bom => bom.Operations).Select(operation => operation.WorkCentreId).Distinct().ToList();
        var centres = centreIds.Count == 0
            ? new Dictionary<Guid, WorkCentre>()
            : await db.Set<WorkCentre>().AsNoTracking().Where(centre => centreIds.Contains(centre.Id)).ToDictionaryAsync(centre => centre.Id, cancellationToken);
        var activeSubBoms = await db.Set<Bom>().AsNoTracking()
            .Where(bom => bom.IsActive && itemIds.Contains(bom.ProductItemId))
            .Select(bom => new { bom.Id, bom.ProductItemId, bom.Code, bom.StandardTotalCost })
            .ToListAsync(cancellationToken);
        var subBomsByProduct = activeSubBoms
            .GroupBy(bom => bom.ProductItemId)
            .ToDictionary(group => group.Key, group => group.OrderBy(bom => bom.Code).ToList());

        return boms.Select(bom =>
        {
            items.TryGetValue(bom.ProductItemId, out var product);
            var multiplier = 1m + bom.ScrapPercent / 100m;
            var lines = bom.Lines
                .Select(line =>
                {
                    items.TryGetValue(line.ItemId, out var component);
                    var subBom = subBomsByProduct.TryGetValue(line.ItemId, out var candidates)
                        ? candidates.FirstOrDefault(candidate => candidate.Id != bom.Id)
                        : null;
                    var unitCost = subBom?.StandardTotalCost ?? component?.StandardCost ?? 0m;
                    return new BomLineResponse(
                        line.Id,
                        line.ItemId,
                        component?.Code ?? "?",
                        component?.Name ?? "?",
                        component?.Uom ?? "EA",
                        line.Quantity,
                        multiplier,
                        decimal.Round(unitCost, 4),
                        decimal.Round(line.Quantity * multiplier * unitCost, 4));
                })
                .OrderBy(line => line.ItemCode)
                .ToList();
            return new BomResponse(
                bom.Id,
                bom.Code,
                bom.Name,
                bom.ProductItemId,
                product?.Code ?? "?",
                product?.Name ?? "?",
                bom.Route,
                bom.ProjectType,
                bom.ScrapPercent,
                bom.IsActive,
                bom.StandardMaterialCost,
                bom.StandardLabourCost,
                bom.StandardOverheadCost,
                bom.StandardTotalCost,
                bom.RolledUpAt,
                bom.CreatedAt,
                lines,
                MapOperations(bom.Operations, centres));
        }).ToList();
    }

    private static List<BomOperationResponse> MapOperations(IEnumerable<BomOperation> operations, IReadOnlyDictionary<Guid, WorkCentre> centres) =>
        operations.OrderBy(operation => operation.Sequence)
            .Select(operation =>
            {
                centres.TryGetValue(operation.WorkCentreId, out var centre);
                var hours = operation.StandardMinutes / 60m;
                var rate = centre?.HourlyRate ?? 0m;
                var overheadRate = centre?.OverheadRatePerHour ?? 0m;
                return new BomOperationResponse(
                    operation.Id,
                    operation.Sequence,
                    operation.Name,
                    operation.WorkCentreId,
                    centre?.Code ?? "?",
                    operation.StandardMinutes,
                    rate,
                    overheadRate,
                    decimal.Round(hours * rate, 4),
                    decimal.Round(hours * overheadRate, 4));
            })
            .ToList();
}
