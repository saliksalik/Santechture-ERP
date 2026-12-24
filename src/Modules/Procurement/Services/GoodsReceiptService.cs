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

public sealed class GoodsReceiptService(
    SantechtureDbContext db,
    DocumentNumberService numbers,
    StockService stock,
    LedgerService ledger,
    ThreeWayMatchService match)
{
    public async Task<List<GoodsReceiptResponse>> ListAsync(CancellationToken cancellationToken = default)
    {
        var receipts = await db.Set<GoodsReceipt>().AsNoTracking()
            .Include(receipt => receipt.Lines)
            .OrderByDescending(receipt => receipt.ReceivedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapReceiptsAsync(receipts, cancellationToken);
    }

    public async Task<List<GoodsReturnResponse>> ListReturnsAsync(CancellationToken cancellationToken = default)
    {
        var returns = await db.Set<GoodsReturn>().AsNoTracking()
            .OrderByDescending(item => item.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        var itemIds = returns.Select(item => item.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        return returns.Select(item => new GoodsReturnResponse(
            item.Id,
            item.ReturnNo,
            item.OrderId,
            item.OrderNo,
            item.ItemId,
            items.GetValueOrDefault(item.ItemId)?.Code ?? "?",
            item.Quantity,
            item.UnitCost,
            item.TotalAmount,
            item.Reason,
            item.CreatedAt)).ToList();
    }

    public async Task<GoodsReceiptResponse> PostAsync(PostGoodsReceiptRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.PurchaseOrderKey(request.OrderId), cancellationToken);
        var order = await db.Set<PurchaseOrder>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == request.OrderId, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        if (order.Status is not ("confirmed" or "partially_received"))
        {
            throw AppException.Validation($"Goods can only be received against confirmed purchase orders (current status: {order.Status}).");
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw AppException.Validation("At least one goods receipt line is required.");
        }

        var store = await db.Set<Store>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.StoreId, cancellationToken)
            ?? throw AppException.Validation("Store not found.");
        var bin = await db.Set<Bin>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.BinId, cancellationToken)
            ?? throw AppException.Validation("Bin not found.");
        if (bin.StoreId != store.Id)
        {
            throw AppException.Validation("Bin does not belong to the selected store.");
        }

        var orderLines = order.Lines.ToDictionary(line => line.Id);
        var seen = new HashSet<Guid>();
        var inputs = new List<(PurchaseOrderLine OrderLine, decimal Quantity, string BatchNo, DateOnly? ExpiryDate, bool QcHold)>();
        foreach (var input in request.Lines)
        {
            if (!orderLines.TryGetValue(input.OrderLineId, out var orderLine))
            {
                throw AppException.Validation("Receipt line does not belong to the selected purchase order.");
            }

            if (!seen.Add(orderLine.Id))
            {
                throw AppException.Validation("A purchase order line can only appear once per goods receipt.");
            }

            if (input.Quantity <= 0)
            {
                throw AppException.Validation("Received quantity must be greater than zero.");
            }

            var remaining = orderLine.Quantity - orderLine.ReceivedQuantity;
            if (input.Quantity > remaining)
            {
                throw AppException.Validation(
                    $"Over-delivery: line ordered {orderLine.Quantity:0.##}, already received {orderLine.ReceivedQuantity:0.##}, remaining {remaining:0.##}.");
            }

            var batchNo = ProcurementHelpers.Trim(input.BatchNo, 80);
            if (batchNo.Length == 0)
            {
                throw AppException.Validation("Batch number is required for every goods receipt line.");
            }

            inputs.Add((orderLine, input.Quantity, batchNo, input.ExpiryDate, input.QcHold));
        }

        var now = DateTimeOffset.UtcNow;
        var grnNo = await numbers.NextAsync("GRN", cancellationToken);
        var receipt = new GoodsReceipt
        {
            GrnNo = grnNo,
            OrderId = order.Id,
            OrderNo = order.PoNo,
            VendorId = order.VendorId,
            StoreId = store.Id,
            BinId = bin.Id,
            Status = "posted",
            ReceivedBy = actorUserId,
            ReceivedAt = now,
            Notes = ProcurementHelpers.TrimOrNull(request.Notes, 500),
            Lines = inputs.Select(input => new GoodsReceiptLine
            {
                ReceiptId = Guid.Empty,
                OrderLineId = input.OrderLine.Id,
                ItemId = input.OrderLine.ItemId,
                Quantity = input.Quantity,
                BatchNo = input.BatchNo,
                ExpiryDate = input.ExpiryDate,
                QcHold = input.QcHold,
                UnitCost = input.OrderLine.UnitPrice
            }).ToList()
        };
        foreach (var line in receipt.Lines)
        {
            line.ReceiptId = receipt.Id;
        }

        receipt.TotalAmount = receipt.Lines.Sum(line => decimal.Round(line.Quantity * line.UnitCost, 2));
        db.Set<GoodsReceipt>().Add(receipt);
        await db.SaveChangesAsync(cancellationToken);

        foreach (var line in receipt.Lines)
        {
            var orderLine = orderLines[line.OrderLineId];
            var ledgerEntry = await stock.ReceiveAsync(
                new StockReceiptRequest(
                    line.ItemId,
                    receipt.StoreId,
                    receipt.BinId,
                    line.BatchNo,
                    line.ExpiryDate,
                    line.Quantity,
                    line.UnitCost,
                    line.QcHold ? "qc_hold" : "unrestricted",
                    "grn",
                    receipt.Id,
                    receipt.GrnNo,
                    line.QcHold ? "Received on QC hold" : null,
                    actorUserId),
                cancellationToken);
            line.BatchId = ledgerEntry.BatchId;
            orderLine.ReceivedQuantity += line.Quantity;
        }

        UpdateReceiptStatus(order);
        if (receipt.TotalAmount > 0)
        {
            await ledger.PostAsync(
                new JournalPostingRequest(
                    now,
                    "grn_accrual",
                    receipt.Id,
                    receipt.GrnNo,
                    $"GRN accrual {receipt.GrnNo} for {order.PoNo}",
                    [
                        new JournalPostingLine("1300", order.CostCentre, $"Goods received {receipt.GrnNo}", receipt.TotalAmount, 0),
                        new JournalPostingLine("2150", null, $"GRN accrual {receipt.GrnNo}", 0, receipt.TotalAmount)
                    ]),
                cancellationToken);
        }

        await match.RefreshForOrderAsync(order.Id, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapReceiptsAsync([receipt], cancellationToken)).Single();
    }

    public async Task<GoodsReturnResponse> ReturnAsync(ReturnGoodsRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var reason = ProcurementHelpers.TrimOrNull(request.Reason, 300);
        if (reason is null)
        {
            throw AppException.Validation("A reason is required to return goods to the vendor.");
        }

        if (request.Quantity <= 0)
        {
            throw AppException.Validation("Return quantity must be greater than zero.");
        }

        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.PurchaseOrderKey(request.OrderId), cancellationToken);
        var order = await db.Set<PurchaseOrder>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == request.OrderId, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        if (order.Status is not ("confirmed" or "partially_received" or "received"))
        {
            throw AppException.Validation($"Goods cannot be returned against this purchase order (current status: {order.Status}).");
        }

        var orderLine = order.Lines.SingleOrDefault(line => line.ItemId == request.ItemId)
            ?? throw AppException.Validation("Item is not part of the selected purchase order.");
        if (request.Quantity > orderLine.ReceivedQuantity)
        {
            throw AppException.Validation($"Return quantity {request.Quantity:0.##} exceeds received quantity {orderLine.ReceivedQuantity:0.##}.");
        }

        var item = await db.Set<Item>().AsNoTracking().SingleOrDefaultAsync(entry => entry.Id == request.ItemId, cancellationToken)
            ?? throw AppException.Validation("Item not found.");
        Batch? batch = null;
        if (request.BatchId is { } batchId)
        {
            batch = await db.Set<Batch>().AsNoTracking().SingleOrDefaultAsync(entry => entry.Id == batchId && entry.ItemId == request.ItemId, cancellationToken)
                ?? throw AppException.Validation("Batch not found for the selected item.");
        }

        var lastGrnId = await (
            from line in db.Set<GoodsReceiptLine>()
            join receipt in db.Set<GoodsReceipt>() on line.ReceiptId equals receipt.Id
            where receipt.OrderId == order.Id && line.ItemId == request.ItemId && receipt.Status == "posted"
            orderby receipt.ReceivedAt descending
            select receipt.Id
        ).FirstOrDefaultAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var returnNo = await numbers.NextAsync("GRT", cancellationToken);
        var goodsReturn = new GoodsReturn
        {
            ReturnNo = returnNo,
            OrderId = order.Id,
            OrderNo = order.PoNo,
            VendorId = order.VendorId,
            GrnId = lastGrnId == Guid.Empty ? null : lastGrnId,
            ItemId = item.Id,
            StoreId = request.StoreId,
            BinId = request.BinId,
            BatchId = batch?.Id,
            BatchNo = batch?.BatchNo,
            Quantity = request.Quantity,
            UnitCost = orderLine.UnitPrice,
            TotalAmount = decimal.Round(request.Quantity * orderLine.UnitPrice, 2),
            Reason = reason,
            ProcessedBy = actorUserId
        };
        db.Set<GoodsReturn>().Add(goodsReturn);
        await stock.ReturnOutboundAsync(
            goodsReturn.ItemId,
            goodsReturn.StoreId,
            goodsReturn.BinId,
            goodsReturn.BatchId,
            goodsReturn.Quantity,
            "goods_return",
            goodsReturn.Id,
            goodsReturn.ReturnNo,
            goodsReturn.Reason,
            actorUserId,
            cancellationToken);
        orderLine.ReceivedQuantity -= goodsReturn.Quantity;
        UpdateReceiptStatus(order);

        if (goodsReturn.TotalAmount > 0)
        {
            await ledger.PostAsync(
                new JournalPostingRequest(
                    now,
                    "goods_return",
                    goodsReturn.Id,
                    goodsReturn.ReturnNo,
                    $"Return to vendor {goodsReturn.ReturnNo} for {order.PoNo}",
                    [
                        new JournalPostingLine("2150", order.CostCentre, $"Return {goodsReturn.ReturnNo}", goodsReturn.TotalAmount, 0),
                        new JournalPostingLine("1300", null, $"Return {goodsReturn.ReturnNo}", 0, goodsReturn.TotalAmount)
                    ]),
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return new GoodsReturnResponse(
            goodsReturn.Id,
            goodsReturn.ReturnNo,
            goodsReturn.OrderId,
            goodsReturn.OrderNo,
            goodsReturn.ItemId,
            item.Code,
            goodsReturn.Quantity,
            goodsReturn.UnitCost,
            goodsReturn.TotalAmount,
            goodsReturn.Reason,
            goodsReturn.CreatedAt);
    }

    private static void UpdateReceiptStatus(PurchaseOrder order)
    {
        if (order.Lines.Count > 0 && order.Lines.All(line => line.ReceivedQuantity >= line.Quantity))
        {
            order.Status = "received";
        }
        else if (order.Lines.Any(line => line.ReceivedQuantity > 0))
        {
            order.Status = "partially_received";
        }
        else
        {
            order.Status = "confirmed";
        }
    }

    private async Task<List<GoodsReceiptResponse>> MapReceiptsAsync(IReadOnlyList<GoodsReceipt> receipts, CancellationToken cancellationToken)
    {
        var itemIds = receipts.SelectMany(receipt => receipt.Lines).Select(line => line.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        return receipts.Select(receipt => new GoodsReceiptResponse(
            receipt.Id,
            receipt.GrnNo,
            receipt.OrderId,
            receipt.OrderNo,
            receipt.VendorId,
            receipt.StoreId,
            receipt.BinId,
            receipt.Status,
            receipt.ReceivedAt,
            receipt.Notes,
            receipt.TotalAmount,
            receipt.Lines.Select(line =>
            {
                items.TryGetValue(line.ItemId, out var item);
                return new GoodsReceiptLineResponse(
                    line.Id,
                    line.OrderLineId,
                    line.ItemId,
                    item?.Code ?? "?",
                    item?.Name ?? "?",
                    line.Quantity,
                    line.BatchNo,
                    line.BatchId,
                    line.ExpiryDate,
                    line.QcHold,
                    line.UnitCost,
                    decimal.Round(line.Quantity * line.UnitCost, 2));
            }).ToList())).ToList();
    }
}
