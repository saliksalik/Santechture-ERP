using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Entities;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Sales.Contracts;
using Santechture.Modules.Sales.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Sales.Services;

public sealed partial class SalesService
{
    public async Task<List<DeliveryNoteResponse>> ListDeliveriesAsync(CancellationToken cancellationToken = default)
    {
        var deliveries = await db.Set<DeliveryNote>().AsNoTracking()
            .Include(delivery => delivery.Lines)
            .OrderByDescending(delivery => delivery.DispatchedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapDeliveriesAsync(deliveries, cancellationToken);
    }

    public async Task<DeliveryNoteResponse> CreateDeliveryAsync(CreateDeliveryRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.SalesOrderKey(request.SalesOrderId), cancellationToken);
        var order = await db.Set<SalesOrder>().Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == request.SalesOrderId, cancellationToken)
            ?? throw AppException.NotFound("Sales order not found.");
        if (order.Status == "credit_hold")
        {
            throw AppException.Validation("Order is on credit hold and must be released by finance before dispatch.");
        }

        if (order.Status is not ("confirmed" or "partially_fulfilled"))
        {
            throw AppException.Validation($"Order {order.OrderNo} cannot be dispatched from status {order.Status}.");
        }

        var store = await db.Set<Store>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.StoreId, cancellationToken)
            ?? throw AppException.Validation("Dispatch store not found.");
        var pending = order.Lines
            .Where(line => line.Quantity - line.DeliveredQuantity > QuantityTolerance)
            .OrderBy(line => line.ItemId)
            .Select(line => (line.ItemId, Quantity: line.Quantity - line.DeliveredQuantity))
            .ToList();
        if (pending.Count == 0)
        {
            throw AppException.Validation($"Order {order.OrderNo} has no remaining quantity to deliver.");
        }

        foreach (var itemId in pending.Select(line => line.ItemId).Distinct().OrderBy(id => id))
        {
            await DbLocks.AcquireAsync(db, DbLocks.StockKey(itemId), cancellationToken);
        }

        var deliveryId = Guid.CreateVersion7();
        var deliveryNo = await numbers.NextAsync("DN", cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var deliveryLines = new List<DeliveryLine>();
        decimal totalCost = 0;
        foreach (var (itemId, quantity) in pending)
        {
            var issue = await stock.IssueForDispatchAsync(deliveryId, deliveryNo, order.OrderNo, itemId, store.Id, quantity, actorUserId, cancellationToken);
            var batchNos = string.Join(", ", issue.Lines
                .Select(line => line.BatchNo)
                .Where(batchNo => !string.IsNullOrWhiteSpace(batchNo))
                .Distinct(StringComparer.Ordinal));
            deliveryLines.Add(new DeliveryLine
            {
                ItemId = itemId,
                Quantity = quantity,
                UnitCost = quantity > 0 ? decimal.Round(issue.TotalCost / quantity, 4) : 0m,
                Cost = issue.TotalCost,
                BatchNos = batchNos.Length == 0 ? null : batchNos.Truncate(500)
            });
            totalCost += issue.TotalCost;
        }

        foreach (var deliveryLine in deliveryLines)
        {
            var orderLine = order.Lines.Single(line => line.ItemId == deliveryLine.ItemId);
            orderLine.DeliveredQuantity += deliveryLine.Quantity;
        }

        order.Status = order.Lines.All(line => line.DeliveredQuantity >= line.Quantity - QuantityTolerance)
            ? "fulfilled"
            : "partially_fulfilled";
        var delivery = new DeliveryNote
        {
            Id = deliveryId,
            DeliveryNo = deliveryNo,
            SalesOrderId = order.Id,
            OrderNo = order.OrderNo,
            CustomerId = order.CustomerId,
            StoreId = store.Id,
            Status = "dispatched",
            Carrier = request.Carrier?.Trim().Truncate(120),
            TrackingNo = request.TrackingNo?.Trim().Truncate(80),
            Notes = request.Notes?.Trim().Truncate(500),
            DispatchedAt = now,
            DispatchedBy = actorUserId,
            TotalCost = totalCost,
            Lines = deliveryLines
        };
        db.Set<DeliveryNote>().Add(delivery);
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapDeliveriesAsync([delivery], cancellationToken))[0];
    }

    public async Task<List<SalesInvoiceResponse>> ListInvoicesAsync(CancellationToken cancellationToken = default)
    {
        var invoices = await db.Set<SalesInvoice>().AsNoTracking()
            .Include(invoice => invoice.Lines)
            .OrderByDescending(invoice => invoice.InvoiceDate)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapInvoicesAsync(invoices, cancellationToken);
    }

    public async Task<SalesInvoiceResponse> CreateInvoiceAsync(CreateSalesInvoiceRequest request, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.DeliveryKey(request.DeliveryNoteId), cancellationToken);
        var delivery = await db.Set<DeliveryNote>().Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == request.DeliveryNoteId, cancellationToken)
            ?? throw AppException.NotFound("Delivery note not found.");
        if (delivery.InvoiceId is not null)
        {
            throw AppException.Validation($"Delivery note {delivery.DeliveryNo} is already invoiced.");
        }

        await DbLocks.AcquireAsync(db, DbLocks.SalesOrderKey(delivery.SalesOrderId), cancellationToken);
        var order = await db.Set<SalesOrder>().Include(item => item.Lines).SingleAsync(item => item.Id == delivery.SalesOrderId, cancellationToken);
        var customer = await db.Set<Customer>().SingleAsync(item => item.Id == delivery.CustomerId, cancellationToken);
        var defaultTaxes = request.SalesTaxPercent is null || request.WhtPercent is null
            ? await db.Set<TaxRule>().AsNoTracking()
                .Where(rule => rule.IsActive && (rule.Code == "VAT15" || rule.Code == "WHT1"))
                .ToDictionaryAsync(rule => rule.Code, cancellationToken)
            : new Dictionary<string, TaxRule>();
        var salesTaxPercent = decimal.Round(request.SalesTaxPercent ?? (defaultTaxes.TryGetValue("VAT15", out var vatRule) ? vatRule.RatePercent : 15m), 2);
        var whtPercent = decimal.Round(request.WhtPercent ?? (defaultTaxes.TryGetValue("WHT1", out var whtRule) ? whtRule.RatePercent : 1m), 2);
        if (salesTaxPercent is < 0 or > 100 || whtPercent is < 0 or > 100)
        {
            throw AppException.Validation("Sales tax and withholding tax rates must be between 0 and 100.");
        }

        var lines = new List<SalesInvoiceLine>();
        foreach (var deliveryLine in delivery.Lines)
        {
            var orderLine = order.Lines.SingleOrDefault(line => line.ItemId == deliveryLine.ItemId)
                ?? throw AppException.Validation("Delivery line has no matching sales order line.");
            var lineTotal = decimal.Round(deliveryLine.Quantity * orderLine.UnitPrice, 2);
            lines.Add(new SalesInvoiceLine
            {
                ItemId = deliveryLine.ItemId,
                Quantity = deliveryLine.Quantity,
                UnitPrice = orderLine.UnitPrice,
                LineTotal = lineTotal,
                SalesTaxAmount = decimal.Round(lineTotal * salesTaxPercent / 100m, 2),
                WhtAmount = decimal.Round(lineTotal * whtPercent / 100m, 2)
            });
        }

        var subtotal = lines.Sum(line => line.LineTotal);
        if (subtotal <= 0)
        {
            throw AppException.Validation("Invoice subtotal must be greater than zero.");
        }

        var taxTotal = lines.Sum(line => line.SalesTaxAmount);
        var whtTotal = lines.Sum(line => line.WhtAmount);
        var total = decimal.Round(subtotal + taxTotal - whtTotal, 2);
        var now = DateTimeOffset.UtcNow;
        var invoiceNo = await numbers.NextAsync("SINV", cancellationToken);
        var invoice = new SalesInvoice
        {
            InvoiceNo = invoiceNo,
            SalesOrderId = order.Id,
            OrderNo = order.OrderNo,
            DeliveryNoteId = delivery.Id,
            DeliveryNo = delivery.DeliveryNo,
            CustomerId = customer.Id,
            InvoiceDate = now,
            DueDate = DateOnly.FromDateTime(now.UtcDateTime.AddDays(customer.PaymentTermsDays)),
            Status = "open",
            Subtotal = subtotal,
            SalesTaxPercent = salesTaxPercent,
            SalesTaxAmount = taxTotal,
            WhtPercent = whtPercent,
            WhtAmount = whtTotal,
            TotalAmount = total,
            PaidAmount = 0m,
            OutstandingAmount = total,
            Lines = lines
        };
        db.Set<SalesInvoice>().Add(invoice);
        var journalLines = new List<JournalPostingLine>
        {
            new("1200", null, $"Receivable {invoiceNo} ({customer.Code})", total, 0),
            new("4100", null, $"Sales revenue {invoiceNo}", 0, subtotal)
        };
        if (whtTotal > 0)
        {
            journalLines.Add(new JournalPostingLine("1450", null, $"WHT receivable {invoiceNo}", whtTotal, 0));
        }

        if (taxTotal > 0)
        {
            journalLines.Add(new JournalPostingLine("2200", null, $"Sales tax payable {invoiceNo}", 0, taxTotal));
        }

        var journal = await ledger.PostAsync(
            new JournalPostingRequest(now, "sales_invoice", invoice.Id, invoiceNo, $"Sales invoice {invoiceNo} for {order.OrderNo}", journalLines),
            cancellationToken);
        invoice.JournalId = journal.Id;
        delivery.Status = "invoiced";
        delivery.InvoiceId = invoice.Id;
        delivery.InvoiceNo = invoiceNo;
        var allDelivered = order.Lines.All(line => line.DeliveredQuantity >= line.Quantity - QuantityTolerance);
        var otherDeliveriesInvoiced = await db.Set<DeliveryNote>()
            .Where(item => item.SalesOrderId == order.Id && item.Id != delivery.Id)
            .AllAsync(item => item.InvoiceId != null, cancellationToken);
        if (allDelivered && otherDeliveriesInvoiced)
        {
            order.Status = "invoiced";
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapInvoicesAsync([invoice], cancellationToken))[0];
    }

    private async Task<List<DeliveryNoteResponse>> MapDeliveriesAsync(IReadOnlyList<DeliveryNote> deliveries, CancellationToken cancellationToken)
    {
        if (deliveries.Count == 0)
        {
            return [];
        }

        var customers = await LoadCustomersAsync(deliveries.Select(delivery => delivery.CustomerId), cancellationToken);
        var items = await LoadItemsAsync(deliveries.SelectMany(delivery => delivery.Lines).Select(line => line.ItemId), cancellationToken);
        var stores = await LoadStoresAsync(deliveries.Select(delivery => delivery.StoreId), cancellationToken);
        return deliveries.Select(delivery =>
        {
            customers.TryGetValue(delivery.CustomerId, out var customer);
            stores.TryGetValue(delivery.StoreId, out var store);
            return new DeliveryNoteResponse(
                delivery.Id,
                delivery.DeliveryNo,
                delivery.SalesOrderId,
                delivery.OrderNo,
                delivery.CustomerId,
                customer?.Code ?? "?",
                customer?.Name ?? "?",
                delivery.StoreId,
                store?.Code ?? "?",
                delivery.Status,
                delivery.Carrier,
                delivery.TrackingNo,
                delivery.Notes,
                delivery.DispatchedAt,
                delivery.InvoiceId,
                delivery.InvoiceNo,
                delivery.Lines.OrderBy(line => line.Id).Select(line =>
                {
                    items.TryGetValue(line.ItemId, out var item);
                    return new DeliveryLineResponse(
                        line.Id,
                        line.ItemId,
                        item?.Code ?? "?",
                        item?.Name ?? "?",
                        line.Quantity,
                        line.BatchNos);
                }).ToList());
        }).ToList();
    }

    private async Task<List<SalesInvoiceResponse>> MapInvoicesAsync(IReadOnlyList<SalesInvoice> invoices, CancellationToken cancellationToken)
    {
        if (invoices.Count == 0)
        {
            return [];
        }

        var customers = await LoadCustomersAsync(invoices.Select(invoice => invoice.CustomerId), cancellationToken);
        var items = await LoadItemsAsync(invoices.SelectMany(invoice => invoice.Lines).Select(line => line.ItemId), cancellationToken);
        return invoices.Select(invoice =>
        {
            customers.TryGetValue(invoice.CustomerId, out var customer);
            return new SalesInvoiceResponse(
                invoice.Id,
                invoice.InvoiceNo,
                invoice.SalesOrderId,
                invoice.OrderNo,
                invoice.DeliveryNoteId,
                invoice.DeliveryNo,
                invoice.CustomerId,
                customer?.Code ?? "?",
                customer?.Name ?? "?",
                invoice.InvoiceDate,
                invoice.DueDate,
                invoice.Status,
                invoice.Subtotal,
                invoice.SalesTaxPercent,
                invoice.SalesTaxAmount,
                invoice.WhtPercent,
                invoice.WhtAmount,
                invoice.TotalAmount,
                invoice.PaidAmount,
                invoice.OutstandingAmount,
                invoice.JournalId,
                invoice.Lines.OrderBy(line => line.Id).Select(line =>
                {
                    items.TryGetValue(line.ItemId, out var item);
                    return new SalesInvoiceLineResponse(
                        line.Id,
                        line.ItemId,
                        item?.Code ?? "?",
                        item?.Name ?? "?",
                        line.Quantity,
                        line.UnitPrice,
                        line.LineTotal,
                        line.SalesTaxAmount,
                        line.WhtAmount);
                }).ToList());
        }).ToList();
    }
}
