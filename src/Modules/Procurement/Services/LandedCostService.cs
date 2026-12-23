using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Services;
using Santechture.Modules.Inventory.Contracts;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Inventory.Services;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Procurement.Services;

public sealed class LandedCostService(
    SantechtureDbContext db,
    DocumentNumberService numbers,
    StockService stock,
    LedgerService ledger)
{
    public async Task<List<LandedCostResponse>> ListAsync(Guid? orderId, CancellationToken cancellationToken = default)
    {
        var query = db.Set<LandedCost>().AsNoTracking().Include(cost => cost.Allocations).AsQueryable();
        if (orderId is { } filter)
        {
            query = query.Where(cost => cost.OrderId == filter);
        }

        var costs = await query.OrderByDescending(cost => cost.CreatedAt).Take(200).ToListAsync(cancellationToken);
        return await MapCostsAsync(costs, cancellationToken);
    }

    public async Task<LandedCostResponse> PostAsync(PostLandedCostRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var description = ProcurementHelpers.Trim(request.Description, 200);
        if (string.IsNullOrWhiteSpace(description))
        {
            throw AppException.Validation("Landed cost description is required.");
        }

        var amount = decimal.Round(request.Amount, 2);
        if (amount <= 0)
        {
            throw AppException.Validation("Landed cost amount must be greater than zero.");
        }

        var method = request.AllocationMethod?.Trim().ToLowerInvariant() ?? string.Empty;
        if (method is not ("quantity" or "value"))
        {
            throw AppException.Validation("Allocation method must be 'quantity' or 'value'.");
        }

        var order = await db.Set<PurchaseOrder>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == request.OrderId, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        if (order.Status is not ("confirmed" or "partially_received" or "received"))
        {
            throw AppException.Validation($"Landed costs can only be applied after goods are received (current status: {order.Status}).");
        }

        var receiptRows = await (
            from receiptLine in db.Set<GoodsReceiptLine>()
            join receipt in db.Set<GoodsReceipt>() on receiptLine.ReceiptId equals receipt.Id
            join orderLine in db.Set<PurchaseOrderLine>() on receiptLine.OrderLineId equals orderLine.Id
            where receipt.OrderId == order.Id && receipt.Status == "posted" && receiptLine.Quantity > 0
            select new
            {
                receiptLine.OrderLineId,
                receiptLine.ItemId,
                receiptLine.Quantity,
                receiptLine.BatchId,
                receiptLine.BatchNo,
                receipt.StoreId,
                receipt.BinId,
                orderLine.UnitPrice
            }
        ).ToListAsync(cancellationToken);
        if (receiptRows.Count == 0)
        {
            throw AppException.Validation("No posted goods receipts found to allocate the landed cost against.");
        }

        var buckets = receiptRows
            .GroupBy(row => new { row.OrderLineId, row.ItemId, row.BatchId, row.BatchNo, row.StoreId, row.BinId, row.UnitPrice })
            .Select(group => new
            {
                group.Key.OrderLineId,
                group.Key.ItemId,
                group.Key.BatchId,
                group.Key.BatchNo,
                group.Key.StoreId,
                group.Key.BinId,
                Quantity = group.Sum(row => row.Quantity),
                Basis = method == "quantity"
                    ? group.Sum(row => row.Quantity)
                    : group.Sum(row => row.Quantity * group.Key.UnitPrice)
            })
            .OrderBy(item => item.OrderLineId)
            .ThenBy(item => item.BatchNo, StringComparer.Ordinal)
            .ToList();
        var totalBasis = buckets.Sum(item => item.Basis);
        if (totalBasis <= 0)
        {
            throw AppException.Validation("Allocation basis is zero; nothing to allocate.");
        }

        var allocations = new List<LandedCostAllocation>();
        decimal allocated = 0;
        for (var index = 0; index < buckets.Count; index++)
        {
            var bucket = buckets[index];
            var share = index == buckets.Count - 1
                ? amount - allocated
                : decimal.Round(amount * bucket.Basis / totalBasis, 2);
            allocated += share;
            allocations.Add(new LandedCostAllocation
            {
                LandedCostId = Guid.Empty,
                OrderLineId = bucket.OrderLineId,
                ItemId = bucket.ItemId,
                StoreId = bucket.StoreId,
                BinId = bucket.BinId,
                BatchId = bucket.BatchId,
                BatchNo = bucket.BatchNo,
                Quantity = bucket.Quantity,
                AllocatedAmount = share
            });
        }

        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var costNo = await numbers.NextAsync("LC", cancellationToken);
        var cost = new LandedCost
        {
            CostNo = costNo,
            OrderId = order.Id,
            OrderNo = order.PoNo,
            Description = description,
            Amount = amount,
            AllocationMethod = method,
            Status = "posted",
            CreatedBy = actorUserId,
            Allocations = allocations
        };
        foreach (var allocation in cost.Allocations)
        {
            allocation.LandedCostId = cost.Id;
        }

        db.Set<LandedCost>().Add(cost);
        await db.SaveChangesAsync(cancellationToken);
        await stock.ApplyLandedCostAsync(
            cost.Id,
            cost.CostNo,
            cost.Allocations
                .Select(allocation => new LandedCostApplication(
                    allocation.ItemId,
                    allocation.StoreId,
                    allocation.BinId,
                    allocation.BatchId,
                    allocation.BatchNo,
                    allocation.AllocatedAmount))
                .ToList(),
            cancellationToken);
        await ledger.PostAsync(
            new JournalPostingRequest(
                now,
                "landed_cost",
                cost.Id,
                cost.CostNo,
                $"Landed cost {cost.CostNo}: {description}",
                [
                    new JournalPostingLine("1300", order.CostCentre, $"Landed cost {cost.CostNo}", amount, 0),
                    new JournalPostingLine("2160", null, $"Landed cost clearing {cost.CostNo}", 0, amount)
                ]),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (await MapCostsAsync([cost], cancellationToken)).Single();
    }

    private async Task<List<LandedCostResponse>> MapCostsAsync(IReadOnlyList<LandedCost> costs, CancellationToken cancellationToken)
    {
        var itemIds = costs.SelectMany(cost => cost.Allocations).Select(allocation => allocation.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        return costs.Select(cost => new LandedCostResponse(
            cost.Id,
            cost.CostNo,
            cost.OrderId,
            cost.OrderNo,
            cost.Description,
            cost.Amount,
            cost.AllocationMethod,
            cost.Status,
            cost.CreatedAt,
            cost.Allocations.Select(allocation => new LandedCostAllocationResponse(
                allocation.OrderLineId,
                allocation.ItemId,
                items.GetValueOrDefault(allocation.ItemId)?.Code ?? "?",
                allocation.BatchId,
                allocation.BatchNo,
                allocation.Quantity,
                allocation.AllocatedAmount)).ToList())).ToList();
    }
}
