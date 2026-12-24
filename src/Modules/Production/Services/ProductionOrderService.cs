using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Services;
using Santechture.Modules.Iam.Services;
using Santechture.Modules.Inventory.Contracts;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Inventory.Services;
using Santechture.Modules.Production.Contracts;
using Santechture.Modules.Production.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Production.Services;

/// <summary>Production order lifecycle, material issue, operation confirmations, yield/scrap capture, variance and MES-lite telemetry.</summary>
public sealed class ProductionOrderService(
    SantechtureDbContext db,
    DocumentNumberService numbers,
    StockService stock,
    LedgerService ledger,
    BomService boms,
    ApiKeyService apiKeys)
{
    public async Task<List<ProductionOrderResponse>> ListOrdersAsync(CancellationToken cancellationToken = default)
    {
        var orders = await db.Set<ProductionOrder>().AsNoTracking()
            .Include(order => order.Materials)
            .Include(order => order.Operations)
            .AsSplitQuery()
            .OrderByDescending(order => order.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapOrdersAsync(orders, cancellationToken);
    }

    public async Task<ProductionOrderResponse> GetOrderAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await MapOrdersAsync([await LoadOrderAsync(id, tracking: false, cancellationToken)], cancellationToken)).Single();

    public async Task<ProductionOrderResponse> CreateAsync(CreateProductionOrderRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (request.QuantityPlanned <= 0 || request.QuantityPlanned > 100000)
        {
            throw AppException.Validation("Planned quantity must be greater than zero and at most 100000.");
        }

        var snapshot = await boms.GetOrderSnapshotAsync(request.BomId, cancellationToken);
        var store = await db.Set<Store>().SingleOrDefaultAsync(item => item.Id == request.StoreId, cancellationToken)
            ?? throw AppException.Validation("Store not found.");
        var bin = await db.Set<Bin>().SingleOrDefaultAsync(item => item.Id == request.BinId, cancellationToken)
            ?? throw AppException.Validation("Bin not found.");
        if (bin.StoreId != store.Id)
        {
            throw AppException.Validation("Selected bin does not belong to the store.");
        }

        var costCentre = string.IsNullOrWhiteSpace(request.CostCentre) ? "CC-OPS" : request.CostCentre.Trim().ToUpperInvariant().Truncate(64)!;
        var quantity = decimal.Round(request.QuantityPlanned, 2);
        var order = new ProductionOrder
        {
            OrderNo = await numbers.NextAsync("PRO", cancellationToken),
            BomId = snapshot.Bom.Id,
            ItemId = snapshot.Bom.ProductItemId,
            Route = snapshot.Bom.Route,
            ProjectType = snapshot.Bom.ProjectType,
            QuantityPlanned = quantity,
            Status = "planned",
            StoreId = request.StoreId,
            BinId = request.BinId,
            CostCentre = costCentre,
            DueDate = request.DueDate,
            Notes = request.Notes?.Trim().Truncate(500),
            RequestedBy = actorUserId,
            ScrapAllowancePercent = snapshot.Bom.ScrapPercent,
            StandardMaterialCost = snapshot.MaterialCost,
            StandardLabourCost = snapshot.LabourCost,
            StandardOverheadCost = snapshot.OverheadCost,
            StandardTotalCost = snapshot.TotalCost
        };
        order.Materials = snapshot.Materials
            .Select(material => new ProductionOrderMaterial
            {
                ItemId = material.ItemId,
                QuantityPerUnit = material.QuantityPerUnit,
                RequiredQuantity = decimal.Round(material.QuantityPerUnit * quantity, 4),
                StandardUnitCost = material.StandardUnitCost
            })
            .ToList();
        order.Operations = snapshot.Operations
            .Select(operation => new ProductionOrderOperation
            {
                Sequence = operation.Sequence,
                Name = operation.Name,
                WorkCentreId = operation.WorkCentreId,
                WorkCentreCode = operation.WorkCentreCode,
                StandardMinutes = operation.StandardMinutes,
                LabourRate = operation.LabourRate,
                OverheadRate = operation.OverheadRate
            })
            .ToList();
        db.Set<ProductionOrder>().Add(order);
        await db.SaveChangesAsync(cancellationToken);
        return (await MapOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<ProductionOrderResponse> ReleaseAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.ProductionOrderKey(id), cancellationToken);
        var order = await LoadOrderAsync(id, tracking: true, cancellationToken);
        if (order.Status != "planned")
        {
            throw AppException.Validation($"Only planned production orders can be released (current status: {order.Status}).");
        }

        order.Status = "released";
        order.ReleasedBy = actorUserId;
        order.ReleasedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<ProductionOrderResponse> IssueMaterialsAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.ProductionOrderKey(id), cancellationToken);
        var order = await LoadOrderAsync(id, tracking: true, cancellationToken);
        if (order.Status is not ("released" or "in_progress"))
        {
            throw AppException.Validation($"Materials can only be issued for released orders (current status: {order.Status}).");
        }

        var pendingMaterials = order.Materials
            .Select(material => (Material: material, Remaining: decimal.Round(material.RequiredQuantity - material.IssuedQuantity, 4)))
            .Where(item => item.Remaining > 0)
            .OrderBy(item => item.Material.ItemId)
            .ToList();
        foreach (var itemId in pendingMaterials.Select(item => item.Material.ItemId).Distinct().OrderBy(id => id))
        {
            await DbLocks.AcquireAsync(db, DbLocks.StockKey(itemId), cancellationToken);
        }

        var issuedAny = false;
        foreach (var (material, remaining) in pendingMaterials)
        {
            var issue = await stock.IssueToProductionAsync(
                order.Id,
                order.OrderNo,
                material.ItemId,
                order.StoreId,
                remaining,
                order.CostCentre,
                $"Production issue {order.OrderNo}",
                actorUserId,
                cancellationToken);
            material.IssuedQuantity = decimal.Round(material.IssuedQuantity + remaining, 4);
            material.IssuedCost = decimal.Round(material.IssuedCost + issue.TotalCost, 2);
            order.ActualMaterialCost = decimal.Round(order.ActualMaterialCost + issue.TotalCost, 2);
            issuedAny = true;
        }

        if (!issuedAny)
        {
            throw AppException.Validation("All required materials have already been issued.");
        }

        if (order.Status == "released")
        {
            order.Status = "in_progress";
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<ProductionOrderResponse> ConfirmOperationAsync(
        Guid id,
        Guid operationId,
        ConfirmOperationRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.ProductionOrderKey(id), cancellationToken);
        var order = await LoadOrderAsync(id, tracking: true, cancellationToken);
        if (order.Status is "planned" or "received" or "closed")
        {
            throw AppException.Validation($"Operations can only be confirmed for released or in-progress orders (current status: {order.Status}).");
        }

        var operation = order.Operations.SingleOrDefault(item => item.Id == operationId)
            ?? throw AppException.NotFound("Production operation not found.");
        if (operation.Status == "done")
        {
            throw AppException.Validation("Operation is already confirmed.");
        }

        var minutes = request.ActualMinutes is { } actual ? actual : operation.StandardMinutes;
        if (minutes <= 0 || minutes > 1440)
        {
            throw AppException.Validation("Actual minutes must be greater than zero and at most 1440.");
        }

        var hours = minutes / 60m;
        var labour = decimal.Round(hours * operation.LabourRate, 2);
        var overhead = decimal.Round(hours * operation.OverheadRate, 2);
        operation.ActualMinutes = decimal.Round(minutes, 2);
        operation.LabourCost = labour;
        operation.OverheadCost = overhead;
        operation.Status = "done";
        operation.ConfirmedAt = DateTimeOffset.UtcNow;
        operation.ConfirmedBy = actorUserId;
        order.ActualLabourCost = decimal.Round(order.ActualLabourCost + labour, 2);
        order.ActualOverheadCost = decimal.Round(order.ActualOverheadCost + overhead, 2);
        if (order.Status == "released")
        {
            order.Status = "in_progress";
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<ProductionOrderResponse> ReceiveAsync(
        Guid id,
        ReceiveProductionOrderRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.ProductionOrderKey(id), cancellationToken);
        var order = await LoadOrderAsync(id, tracking: true, cancellationToken);
        if (order.Status is not ("released" or "in_progress"))
        {
            throw AppException.Validation($"Output can only be received for released or in-progress orders (current status: {order.Status}).");
        }

        var good = decimal.Round(request.GoodQuantity, 2);
        var scrap = decimal.Round(request.ScrapQuantity, 2);
        if (good <= 0)
        {
            throw AppException.Validation("Good output quantity must be greater than zero.");
        }

        if (scrap < 0)
        {
            throw AppException.Validation("Scrap quantity cannot be negative.");
        }

        if (good > order.QuantityPlanned)
        {
            throw AppException.Validation($"Good quantity ({good:0.##}) cannot exceed the planned quantity ({order.QuantityPlanned:0.##}).");
        }

        if (order.Materials.Any(material => material.IssuedQuantity + 0.0001m < material.RequiredQuantity))
        {
            throw AppException.Validation("Issue all required materials before receiving output.");
        }

        if (order.Operations.Any(operation => operation.Status != "done"))
        {
            throw AppException.Validation("Confirm all operations before receiving output.");
        }

        var actualTotal = decimal.Round(order.ActualMaterialCost + order.ActualLabourCost + order.ActualOverheadCost, 2);
        var unitCost = decimal.Round(actualTotal / good, 4);
        var now = DateTimeOffset.UtcNow;
        var batchNo = string.IsNullOrWhiteSpace(request.BatchNo) ? $"PRO-{order.OrderNo}" : request.BatchNo.Trim().Truncate(80);

        await stock.ReceiveAsync(
            new StockReceiptRequest(
                order.ItemId,
                order.StoreId,
                order.BinId,
                batchNo,
                null,
                good,
                unitCost,
                "unrestricted",
                "production_output",
                order.Id,
                order.OrderNo,
                string.IsNullOrWhiteSpace(request.Notes) ? $"Production output {order.OrderNo}" : request.Notes.Trim(),
                actorUserId),
            cancellationToken);

        if (actualTotal > 0)
        {
            var applied = decimal.Round(order.ActualLabourCost + order.ActualOverheadCost, 2);
            var lines = new List<JournalPostingLine>();
            var creditTotal = decimal.Round(order.ActualMaterialCost + applied, 2);
            lines.Add(new JournalPostingLine("1310", order.CostCentre, $"Finished goods {order.OrderNo}", creditTotal, 0));
            if (order.ActualMaterialCost > 0)
            {
                lines.Add(new JournalPostingLine("1410", order.CostCentre, $"Clear WIP {order.OrderNo}", 0, order.ActualMaterialCost));
            }

            if (applied > 0)
            {
                lines.Add(new JournalPostingLine("2190", order.CostCentre, $"Labour & overhead absorbed {order.OrderNo}", 0, applied));
            }

            await ledger.PostAsync(
                new JournalPostingRequest(now, "production_output", order.Id, order.OrderNo, $"Production output {order.OrderNo}", lines),
                cancellationToken);
        }

        order.QuantityGood = good;
        order.QuantityScrap = scrap;
        order.ActualTotalCost = actualTotal;
        order.Status = "received";
        order.ReceivedAt = now;
        if (!string.IsNullOrWhiteSpace(request.Notes))
        {
            order.Notes = request.Notes.Trim().Truncate(500);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<ProductionOrderResponse> CloseAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.ProductionOrderKey(id), cancellationToken);
        var order = await LoadOrderAsync(id, tracking: true, cancellationToken);
        if (order.Status != "received")
        {
            throw AppException.Validation($"Only received production orders can be closed (current status: {order.Status}).");
        }

        order.Status = "closed";
        order.ClosedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<ProductionVarianceResponse> GetVarianceAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<ProductionOrder>().AsNoTracking()
            .Include(item => item.Materials)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Production order not found.");
        var itemIds = order.Materials.Select(material => material.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var lines = new List<ProductionVarianceLineResponse>();
        var priceTotal = 0m;
        var usageTotal = 0m;
        foreach (var material in order.Materials.OrderBy(material => material.ItemId))
        {
            items.TryGetValue(material.ItemId, out var item);
            var standardQtyForOutput = decimal.Round(material.QuantityPerUnit * order.QuantityGood, 4);
            var actualQty = material.IssuedQuantity;
            var actualUnitCost = ActualUnitCost(material.IssuedCost, actualQty, material.StandardUnitCost);
            var standardCostForOutput = decimal.Round(standardQtyForOutput * material.StandardUnitCost, 2);
            var actualCost = decimal.Round(material.IssuedCost, 2);
            var priceVariance = decimal.Round((material.StandardUnitCost - actualUnitCost) * actualQty, 2);
            var usageVariance = decimal.Round(material.StandardUnitCost * (standardQtyForOutput - actualQty), 2);
            priceTotal += priceVariance;
            usageTotal += usageVariance;
            lines.Add(new ProductionVarianceLineResponse(
                material.ItemId,
                item?.Code ?? "?",
                item?.Name ?? "?",
                material.QuantityPerUnit,
                actualQty,
                standardQtyForOutput,
                material.StandardUnitCost,
                actualUnitCost,
                standardCostForOutput,
                actualCost,
                priceVariance,
                usageVariance,
                decimal.Round(priceVariance + usageVariance, 2)));
        }

        var price = decimal.Round(priceTotal, 2);
        var usage = decimal.Round(usageTotal, 2);
        var materialVariance = decimal.Round(price + usage, 2);
        var standardMaterialForOutput = decimal.Round(order.StandardMaterialCost * order.QuantityGood, 2);
        var standardLabourForOutput = decimal.Round(order.StandardLabourCost * order.QuantityGood, 2);
        var standardOverheadForOutput = decimal.Round(order.StandardOverheadCost * order.QuantityGood, 2);
        var standardTotalForOutput = decimal.Round(order.StandardTotalCost * order.QuantityGood, 2);
        var labourVariance = decimal.Round(standardLabourForOutput - order.ActualLabourCost, 2);
        var overheadVariance = decimal.Round(standardOverheadForOutput - order.ActualOverheadCost, 2);
        var rateVariance = decimal.Round(labourVariance + overheadVariance, 2);
        var totalVariance = decimal.Round(materialVariance + rateVariance, 2);
        var rawMaterialPerUnit = order.StandardMaterialCost / (1m + order.ScrapAllowancePercent / 100m);
        var yieldVariance = decimal.Round(order.StandardMaterialCost * order.QuantityGood - rawMaterialPerUnit * (order.QuantityGood + order.QuantityScrap), 2);
        return new ProductionVarianceResponse(
            order.Id,
            order.OrderNo,
            order.Status,
            order.QuantityPlanned,
            order.QuantityGood,
            order.QuantityScrap,
            order.ScrapAllowancePercent,
            order.StandardMaterialCost,
            order.StandardLabourCost,
            order.StandardOverheadCost,
            order.StandardTotalCost,
            order.ActualMaterialCost,
            order.ActualLabourCost,
            order.ActualOverheadCost,
            order.ActualTotalCost,
            standardMaterialForOutput,
            standardLabourForOutput,
            standardOverheadForOutput,
            standardTotalForOutput,
            materialVariance,
            price,
            usage,
            yieldVariance,
            labourVariance,
            overheadVariance,
            rateVariance,
            totalVariance,
            lines);
    }

    public async Task<MesPostbackResponse> RecordMesPostbackAsync(MesPostbackRequest request, string? rawApiKey, CancellationToken cancellationToken = default)
    {
        await apiKeys.RequireScopeAsync(rawApiKey, "mes.postback", cancellationToken);
        var crew = request.Crew?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(crew) || crew.Length > 80)
        {
            throw AppException.Validation("Crew is required and must be 80 characters or fewer.");
        }

        if (request.GoodCount < 0 || request.RejectCount < 0)
        {
            throw AppException.Validation("Good and reject counts cannot be negative.");
        }

        if (request.GoodCount + request.RejectCount == 0)
        {
            throw AppException.Validation("At least one good or reject count is required.");
        }

        if (request.DowntimeMinutes < 0 || request.DowntimeMinutes > 1440)
        {
            throw AppException.Validation("Downtime minutes must be between 0 and 1440.");
        }

        ProductionOrder? order;
        if (request.ProductionOrderId is { } orderId)
        {
            order = await db.Set<ProductionOrder>().SingleOrDefaultAsync(item => item.Id == orderId, cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(request.OrderNo))
        {
            var orderNo = request.OrderNo.Trim().ToUpperInvariant();
            order = await db.Set<ProductionOrder>().SingleOrDefaultAsync(item => item.OrderNo == orderNo, cancellationToken);
        }
        else
        {
            throw AppException.Validation("Provide productionOrderId or orderNo.");
        }

        if (order is null)
        {
            throw AppException.NotFound("Production order not found.");
        }

        var now = DateTimeOffset.UtcNow;
        var recordedAt = request.RecordedAt ?? now;
        if (recordedAt > now.AddMinutes(5) || recordedAt < now.AddDays(-30))
        {
            throw AppException.Validation("RecordedAt must be within the last 30 days and not more than 5 minutes in the future.");
        }

        var workCentre = request.WorkCentre?.Trim().Truncate(80);
        var downtime = decimal.Round(request.DowntimeMinutes, 2);
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, $"mes:{order.Id:N}", cancellationToken);
        var existing = await db.Set<MesPostback>().AsNoTracking()
            .FirstOrDefaultAsync(postback => postback.ProductionOrderId == order.Id
                && postback.Crew == crew
                && postback.WorkCentre == workCentre
                && postback.GoodCount == request.GoodCount
                && postback.RejectCount == request.RejectCount
                && postback.DowntimeMinutes == downtime
                && postback.RecordedAt == recordedAt, cancellationToken);
        if (existing is not null)
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync(cancellationToken);
            }

            return MapPostback(existing);
        }

        var postback = new MesPostback
        {
            ProductionOrderId = order.Id,
            OrderNo = order.OrderNo,
            Crew = crew,
            WorkCentre = workCentre,
            GoodCount = request.GoodCount,
            RejectCount = request.RejectCount,
            DowntimeMinutes = downtime,
            RecordedAt = recordedAt
        };
        db.Set<MesPostback>().Add(postback);
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return MapPostback(postback);
    }

    public async Task<List<MesPostbackResponse>> ListMesPostbacksAsync(CancellationToken cancellationToken = default)
    {
        var postbacks = await db.Set<MesPostback>().AsNoTracking()
            .OrderByDescending(postback => postback.RecordedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return postbacks.Select(MapPostback).ToList();
    }

    public async Task<List<OeeRowResponse>> GetOeeAsync(CancellationToken cancellationToken = default)
    {
        var aggregates = await db.Set<MesPostback>().AsNoTracking()
            .GroupBy(postback => new { postback.ProductionOrderId, postback.Crew })
            .Select(group => new
            {
                group.Key.ProductionOrderId,
                group.Key.Crew,
                OrderNo = group.Max(postback => postback.OrderNo),
                Good = group.Sum(postback => postback.GoodCount),
                Reject = group.Sum(postback => postback.RejectCount),
                Downtime = group.Sum(postback => postback.DowntimeMinutes)
            })
            .OrderBy(row => row.OrderNo)
            .Take(1000)
            .ToListAsync(cancellationToken);
        if (aggregates.Count == 0)
        {
            return [];
        }

        var orderIds = aggregates.Select(row => row.ProductionOrderId).Distinct().ToList();
        var orders = await db.Set<ProductionOrder>().AsNoTracking()
            .Include(order => order.Operations)
            .Where(order => orderIds.Contains(order.Id))
            .ToListAsync(cancellationToken);
        var orderLookup = orders.ToDictionary(order => order.Id);
        return aggregates
            .Select(row =>
            {
                orderLookup.TryGetValue(row.ProductionOrderId, out var order);
                var plannedMinutes = order is null ? 0m : decimal.Round(order.Operations.Sum(operation => operation.StandardMinutes) * order.QuantityPlanned, 2);
                var downtime = decimal.Round(row.Downtime, 2);
                var totalUnits = row.Good + row.Reject;
                var quality = totalUnits > 0 ? decimal.Round((decimal)row.Good / totalUnits * 100m, 1) : 0m;
                var availability = plannedMinutes + downtime > 0
                    ? decimal.Round(plannedMinutes / (plannedMinutes + downtime) * 100m, 1)
                    : 100m;
                var oee = decimal.Round(quality * availability / 100m, 1);
                return new OeeRowResponse(
                    row.ProductionOrderId,
                    order?.OrderNo ?? row.OrderNo ?? "?",
                    row.Crew,
                    row.Good,
                    row.Reject,
                    downtime,
                    plannedMinutes,
                    quality,
                    availability,
                    oee);
            })
            .OrderBy(row => row.OrderNo)
            .ThenBy(row => row.Crew)
            .ToList();
    }

    private async Task<ProductionOrder> LoadOrderAsync(Guid id, bool tracking, CancellationToken cancellationToken)
    {
        var query = db.Set<ProductionOrder>().Include(order => order.Materials).Include(order => order.Operations).AsSplitQuery().AsQueryable();
        if (!tracking)
        {
            query = query.AsNoTracking();
        }

        return await query.SingleOrDefaultAsync(order => order.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Production order not found.");
    }

    private async Task<List<ProductionOrderResponse>> MapOrdersAsync(IReadOnlyList<ProductionOrder> orders, CancellationToken cancellationToken)
    {
        if (orders.Count == 0)
        {
            return [];
        }

        var bomIds = orders.Select(order => order.BomId).Distinct().ToList();
        var itemIds = orders.Select(order => order.ItemId)
            .Concat(orders.SelectMany(order => order.Materials).Select(material => material.ItemId))
            .Distinct()
            .ToList();
        var storeIds = orders.Select(order => order.StoreId).Distinct().ToList();
        var binIds = orders.Select(order => order.BinId).Distinct().ToList();
        var bomLookup = await db.Set<Bom>().AsNoTracking().Where(bom => bomIds.Contains(bom.Id)).ToDictionaryAsync(bom => bom.Id, bom => bom.Code, cancellationToken);
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var stores = await db.Set<Store>().AsNoTracking().Where(store => storeIds.Contains(store.Id)).ToDictionaryAsync(store => store.Id, store => store.Code, cancellationToken);
        var bins = await db.Set<Bin>().AsNoTracking().Where(bin => binIds.Contains(bin.Id)).ToDictionaryAsync(bin => bin.Id, bin => bin.Code, cancellationToken);

        return orders.Select(order =>
        {
            items.TryGetValue(order.ItemId, out var product);
            var unitActualCost = order.QuantityGood > 0 ? decimal.Round(order.ActualTotalCost / order.QuantityGood, 4) : 0m;
            var operations = order.Operations
                .OrderBy(operation => operation.Sequence)
                .Select(operation => new ProductionOrderOperationResponse(
                    operation.Id,
                    operation.Sequence,
                    operation.Name,
                    operation.WorkCentreId,
                    operation.WorkCentreCode,
                    operation.StandardMinutes,
                    operation.ActualMinutes,
                    operation.LabourRate,
                    operation.OverheadRate,
                    operation.LabourCost,
                    operation.OverheadCost,
                    operation.Status,
                    operation.ConfirmedAt))
                .ToList();
            var materials = order.Materials
                .Select(material =>
                {
                    items.TryGetValue(material.ItemId, out var component);
                    var actualUnit = ActualUnitCost(material.IssuedCost, material.IssuedQuantity, material.StandardUnitCost);
                    return new ProductionOrderMaterialResponse(
                        material.Id,
                        material.ItemId,
                        component?.Code ?? "?",
                        component?.Name ?? "?",
                        component?.Uom ?? "EA",
                        material.QuantityPerUnit,
                        material.RequiredQuantity,
                        material.IssuedQuantity,
                        material.StandardUnitCost,
                        material.IssuedCost,
                        actualUnit);
                })
                .OrderBy(material => material.ItemCode)
                .ToList();
            return new ProductionOrderResponse(
                order.Id,
                order.OrderNo,
                order.BomId,
                bomLookup.GetValueOrDefault(order.BomId) ?? "?",
                order.ItemId,
                product?.Code ?? "?",
                product?.Name ?? "?",
                order.Route,
                order.ProjectType,
                order.ScrapAllowancePercent,
                order.QuantityPlanned,
                order.QuantityGood,
                order.QuantityScrap,
                order.Status,
                order.StoreId,
                stores.GetValueOrDefault(order.StoreId) ?? "?",
                order.BinId,
                bins.GetValueOrDefault(order.BinId) ?? "?",
                order.CostCentre,
                order.DueDate,
                order.Notes,
                order.StandardMaterialCost,
                order.StandardLabourCost,
                order.StandardOverheadCost,
                order.StandardTotalCost,
                order.ActualMaterialCost,
                order.ActualLabourCost,
                order.ActualOverheadCost,
                order.ActualTotalCost,
                unitActualCost,
                order.RequestedBy,
                order.CreatedAt,
                order.ReleasedAt,
                order.ReceivedAt,
                order.ClosedAt,
                operations,
                materials);
        }).ToList();
    }

    private static decimal ActualUnitCost(decimal issuedCost, decimal issuedQuantity, decimal standardUnitCost) =>
        issuedQuantity > 0 ? decimal.Round(issuedCost / issuedQuantity, 4) : standardUnitCost;

    private static MesPostbackResponse MapPostback(MesPostback postback) =>
        new(
            postback.Id,
            postback.ProductionOrderId,
            postback.OrderNo,
            postback.Crew,
            postback.WorkCentre,
            postback.GoodCount,
            postback.RejectCount,
            postback.DowntimeMinutes,
            postback.RecordedAt);
}
