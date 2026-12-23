using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Services;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Procurement.Services;

public sealed class ThreeWayMatchService(SantechtureDbContext db, DocumentNumberService numbers, LedgerService ledger)
{
    private sealed record MatchLineData(
        Guid OrderLineId,
        Guid ItemId,
        string ItemCode,
        string ItemName,
        decimal PoQuantity,
        decimal PoUnitPrice,
        decimal ReceivedQuantity,
        decimal InvoicedQuantity,
        decimal InvoiceUnitPrice,
        decimal PriceTolerancePercent,
        decimal QuantityTolerancePercent,
        decimal PriceVariance,
        string Status);

    private sealed record MatchEvaluation(
        string Status,
        string MatchResult,
        string? HoldReason,
        decimal VarianceAmount,
        List<MatchLineData> Lines);

    public async Task<List<VendorInvoiceResponse>> ListAsync(CancellationToken cancellationToken = default)
    {
        var invoices = await db.Set<VendorInvoice>().AsNoTracking()
            .Include(invoice => invoice.Lines)
            .OrderByDescending(invoice => invoice.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        var vendorIds = invoices.Select(invoice => invoice.VendorId).Distinct().ToList();
        var itemIds = invoices.SelectMany(invoice => invoice.Lines).Select(line => line.ItemId).Distinct().ToList();
        var vendors = await db.Set<Vendor>().AsNoTracking().Where(vendor => vendorIds.Contains(vendor.Id)).ToDictionaryAsync(vendor => vendor.Id, cancellationToken);
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        return invoices.Select(invoice =>
        {
            vendors.TryGetValue(invoice.VendorId, out var vendor);
            return MapInvoice(invoice, vendor?.Name ?? "?", items, null);
        }).ToList();
    }

    public async Task<VendorInvoiceResponse> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var invoice = await db.Set<VendorInvoice>().AsNoTracking()
            .Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Vendor invoice not found.");
        var vendor = await db.Set<Vendor>().AsNoTracking().SingleAsync(item => item.Id == invoice.VendorId, cancellationToken);
        var itemIds = invoice.Lines.Select(line => line.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var order = await db.Set<PurchaseOrder>().AsNoTracking()
            .Include(item => item.Lines)
            .SingleAsync(item => item.Id == invoice.OrderId, cancellationToken);
        var evaluation = await EvaluateAsync(invoice, order, cancellationToken);
        var matchLines = evaluation.Lines.Select(line => new MatchLineResponse(
            line.OrderLineId,
            line.ItemId,
            line.ItemCode,
            line.ItemName,
            line.PoQuantity,
            line.PoUnitPrice,
            line.ReceivedQuantity,
            line.InvoicedQuantity,
            line.InvoiceUnitPrice,
            line.PriceTolerancePercent,
            line.QuantityTolerancePercent,
            line.PriceVariance,
            line.Status)).ToList();
        return MapInvoice(invoice, vendor.Name, items, matchLines);
    }

    public async Task<VendorInvoiceResponse> CaptureAsync(CaptureInvoiceRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<PurchaseOrder>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == request.OrderId, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        if (order.Status is not ("confirmed" or "partially_received" or "received"))
        {
            throw AppException.Validation($"Invoices can only be captured against confirmed or received purchase orders (current status: {order.Status}).");
        }

        var vendorInvoiceNo = ProcurementHelpers.Trim(request.VendorInvoiceNo, 80);
        if (string.IsNullOrWhiteSpace(vendorInvoiceNo))
        {
            throw AppException.Validation("Vendor invoice number is required.");
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw AppException.Validation("At least one invoice line is required.");
        }

        var orderLines = order.Lines.ToDictionary(line => line.Id);
        var lines = new List<VendorInvoiceLine>();
        foreach (var input in request.Lines)
        {
            if (!orderLines.TryGetValue(input.OrderLineId, out var orderLine))
            {
                throw AppException.Validation("Invoice line does not belong to the selected purchase order.");
            }

            if (input.Quantity <= 0)
            {
                throw AppException.Validation("Invoice quantity must be greater than zero.");
            }

            if (input.UnitPrice < 0)
            {
                throw AppException.Validation("Invoice unit price cannot be negative.");
            }

            lines.Add(new VendorInvoiceLine
            {
                OrderLineId = orderLine.Id,
                ItemId = orderLine.ItemId,
                Quantity = input.Quantity,
                UnitPrice = decimal.Round(input.UnitPrice, 4)
            });
        }

        var tax = decimal.Round(request.TaxAmount ?? 0m, 2);
        if (tax < 0)
        {
            throw AppException.Validation("Tax amount cannot be negative.");
        }

        var subtotal = lines.Sum(line => decimal.Round(line.Quantity * line.UnitPrice, 2));
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var invoice = new VendorInvoice
        {
            InvoiceNo = await numbers.NextAsync("INV", cancellationToken),
            VendorInvoiceNo = vendorInvoiceNo,
            OrderId = order.Id,
            OrderNo = order.PoNo,
            VendorId = order.VendorId,
            InvoiceDate = request.InvoiceDate ?? DateTimeOffset.UtcNow,
            DueDate = request.DueDate,
            Status = "captured",
            MatchResult = "pending",
            Subtotal = subtotal,
            TaxAmount = tax,
            TotalAmount = subtotal + tax,
            Lines = lines
        };
        foreach (var line in invoice.Lines)
        {
            line.InvoiceId = invoice.Id;
        }

        db.Set<VendorInvoice>().Add(invoice);
        await db.SaveChangesAsync(cancellationToken);
        await ApplyMatchAsync(invoice, order, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(invoice.Id, cancellationToken);
    }

    public async Task<VendorInvoiceResponse> ReleaseAsync(Guid id, ReleaseInvoiceRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var invoice = await db.Set<VendorInvoice>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Vendor invoice not found.");
        if (invoice.Status is not ("hold" or "blocked"))
        {
            throw AppException.Validation($"Only held or blocked invoices can be released (current status: {invoice.Status}).");
        }

        if (invoice.MatchResult == "missing_receipt")
        {
            throw AppException.Validation("Invoice cannot be released before a goods receipt is posted.");
        }

        var reason = ProcurementHelpers.TrimOrNull(request.Reason, 300);
        if (reason is null)
        {
            throw AppException.Validation("A reason is required to release a held invoice.");
        }

        var order = await db.Set<PurchaseOrder>().Include(item => item.Lines)
            .SingleAsync(item => item.Id == invoice.OrderId, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        invoice.Status = "released";
        invoice.MatchResult = "override";
        invoice.ReleaseReason = reason;
        invoice.ReleasedBy = actorUserId;
        if (invoice.TotalAmount > 0 && !invoice.GlPosted)
        {
            await PostInvoiceGlAsync(invoice, order, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task RefreshForOrderAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<PurchaseOrder>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == orderId, cancellationToken);
        if (order is null)
        {
            return;
        }

        var pending = await db.Set<VendorInvoice>().Include(item => item.Lines)
            .Where(invoice => invoice.OrderId == orderId && (invoice.Status == "hold" || invoice.Status == "blocked"))
            .ToListAsync(cancellationToken);
        if (pending.Count == 0)
        {
            return;
        }

        foreach (var invoice in pending)
        {
            await ApplyMatchAsync(invoice, order, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ApplyMatchAsync(VendorInvoice invoice, PurchaseOrder order, CancellationToken cancellationToken)
    {
        var evaluation = await EvaluateAsync(invoice, order, cancellationToken);
        invoice.Status = evaluation.Status;
        invoice.MatchResult = evaluation.MatchResult;
        invoice.HoldReason = evaluation.HoldReason;
        invoice.VarianceAmount = evaluation.VarianceAmount;
        if (invoice.Status == "released" && invoice.TotalAmount > 0 && !invoice.GlPosted)
        {
            await PostInvoiceGlAsync(invoice, order, cancellationToken);
        }
    }

    private async Task PostInvoiceGlAsync(VendorInvoice invoice, PurchaseOrder order, CancellationToken cancellationToken)
    {
        var lines = new List<JournalPostingLine>();
        if (invoice.Subtotal > 0)
        {
            lines.Add(new JournalPostingLine("2150", order.CostCentre, $"Invoice {invoice.InvoiceNo} clearing", invoice.Subtotal, 0));
        }

        if (invoice.TaxAmount > 0)
        {
            lines.Add(new JournalPostingLine("1400", null, $"Input tax {invoice.InvoiceNo}", invoice.TaxAmount, 0));
        }

        lines.Add(new JournalPostingLine("2100", null, $"AP {invoice.InvoiceNo} / {invoice.VendorInvoiceNo}", 0, invoice.TotalAmount));
        await ledger.PostAsync(
            new JournalPostingRequest(
                DateTimeOffset.UtcNow,
                "vendor_invoice",
                invoice.Id,
                invoice.InvoiceNo,
                $"Vendor invoice {invoice.InvoiceNo} ({invoice.VendorInvoiceNo})",
                lines),
            cancellationToken);
        invoice.GlPosted = true;
    }

    private async Task<MatchEvaluation> EvaluateAsync(VendorInvoice invoice, PurchaseOrder order, CancellationToken cancellationToken)
    {
        var orderLines = order.Lines.ToDictionary(line => line.Id);
        var receivedByLine = await (
            from receiptLine in db.Set<GoodsReceiptLine>()
            join receipt in db.Set<GoodsReceipt>() on receiptLine.ReceiptId equals receipt.Id
            where receipt.OrderId == order.Id && receipt.Status == "posted"
            group receiptLine by receiptLine.OrderLineId
            into grouped
            select new { OrderLineId = grouped.Key, Quantity = grouped.Sum(line => line.Quantity) }
        ).ToDictionaryAsync(item => item.OrderLineId, item => item.Quantity, cancellationToken);
        var invoicedByLine = await (
            from invoiceLine in db.Set<VendorInvoiceLine>()
            join existing in db.Set<VendorInvoice>() on invoiceLine.InvoiceId equals existing.Id
            where existing.OrderId == order.Id
            group invoiceLine by invoiceLine.OrderLineId
            into grouped
            select new { OrderLineId = grouped.Key, Quantity = grouped.Sum(line => line.Quantity) }
        ).ToDictionaryAsync(item => item.OrderLineId, item => item.Quantity, cancellationToken);
        var itemIds = order.Lines.Select(line => line.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);

        var lines = new List<MatchLineData>();
        decimal totalVariance = 0;
        string? missingReason = null;
        string? qtyReason = null;
        string? priceReason = null;
        foreach (var line in invoice.Lines)
        {
            if (!orderLines.TryGetValue(line.OrderLineId, out var orderLine))
            {
                continue;
            }

            items.TryGetValue(orderLine.ItemId, out var item);
            var itemCode = item?.Code ?? "?";
            var itemName = item?.Name ?? "?";
            var received = receivedByLine.GetValueOrDefault(line.OrderLineId);
            var invoiced = invoicedByLine.GetValueOrDefault(line.OrderLineId);
            var priceTolerance = item?.PriceTolerancePercent ?? 0m;
            var quantityTolerance = item?.QuantityTolerancePercent ?? 0m;
            var missing = received <= 0m;
            var quantityVariance = !missing && invoiced > received * (1 + quantityTolerance / 100m) + 0.0001m;
            var priceVariance = line.UnitPrice > orderLine.UnitPrice * (1 + priceTolerance / 100m) + 0.0001m;
            var varianceAmount = priceVariance ? decimal.Round((line.UnitPrice - orderLine.UnitPrice) * line.Quantity, 2) : 0m;
            var status = missing ? "missing_receipt" : quantityVariance ? "qty_variance" : priceVariance ? "price_variance" : "ok";
            if (missing && missingReason is null)
            {
                missingReason = $"No goods receipt posted for {itemCode}.";
            }
            else if (quantityVariance && qtyReason is null)
            {
                qtyReason = $"Quantity variance for {itemCode}: invoiced {invoiced:0.##} vs received {received:0.##}.";
            }
            else if (!missing && !quantityVariance && priceVariance && priceReason is null)
            {
                priceReason = $"Price variance for {itemCode}: invoiced {line.UnitPrice:0.####} vs PO {orderLine.UnitPrice:0.####} (tolerance {priceTolerance:0.##}%).";
            }

            totalVariance += varianceAmount;
            lines.Add(new MatchLineData(
                line.OrderLineId,
                orderLine.ItemId,
                itemCode,
                itemName,
                orderLine.Quantity,
                orderLine.UnitPrice,
                received,
                invoiced,
                line.UnitPrice,
                priceTolerance,
                quantityTolerance,
                varianceAmount,
                status));
        }

        return missingReason is not null
            ? new MatchEvaluation("blocked", "missing_receipt", missingReason, decimal.Round(totalVariance, 2), lines)
            : qtyReason is not null
                ? new MatchEvaluation("hold", "qty_variance", qtyReason, decimal.Round(totalVariance, 2), lines)
                : priceReason is not null
                    ? new MatchEvaluation("hold", "price_variance", priceReason, decimal.Round(totalVariance, 2), lines)
                    : new MatchEvaluation("released", "clean", null, decimal.Round(totalVariance, 2), lines);
    }

    private static VendorInvoiceResponse MapInvoice(
        VendorInvoice invoice,
        string vendorName,
        IReadOnlyDictionary<Guid, Item> items,
        IReadOnlyList<MatchLineResponse>? matchLines)
    {
        var lines = invoice.Lines.Select(line =>
        {
            items.TryGetValue(line.ItemId, out var item);
            return new VendorInvoiceLineResponse(
                line.Id,
                line.OrderLineId,
                line.ItemId,
                item?.Code ?? "?",
                item?.Name ?? "?",
                line.Quantity,
                line.UnitPrice,
                decimal.Round(line.Quantity * line.UnitPrice, 2));
        }).ToList();
        return new VendorInvoiceResponse(
            invoice.Id,
            invoice.InvoiceNo,
            invoice.VendorInvoiceNo,
            invoice.OrderId,
            invoice.OrderNo,
            invoice.VendorId,
            vendorName,
            invoice.InvoiceDate,
            invoice.DueDate,
            invoice.Status,
            invoice.MatchResult,
            invoice.HoldReason,
            invoice.ReleaseReason,
            invoice.Subtotal,
            invoice.TaxAmount,
            invoice.TotalAmount,
            invoice.VarianceAmount,
            invoice.GlPosted,
            invoice.PaidAt,
            invoice.CreatedAt,
            lines,
            matchLines);
    }
}
