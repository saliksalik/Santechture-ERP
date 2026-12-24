using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Sales.Contracts;
using Santechture.Modules.Sales.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Sales.Services;

public sealed partial class SalesService
{
    public async Task<List<CustomerReceiptResponse>> ListReceiptsAsync(CancellationToken cancellationToken = default)
    {
        var receipts = await db.Set<CustomerReceipt>().AsNoTracking()
            .Include(receipt => receipt.Allocations)
            .OrderByDescending(receipt => receipt.ReceiptDate)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapReceiptsAsync(receipts, cancellationToken);
    }

    public async Task<CustomerReceiptResponse> CreateReceiptAsync(CreateReceiptRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.CustomerReceiptsKey(request.CustomerId), cancellationToken);
        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.CustomerId, cancellationToken)
            ?? throw AppException.Validation("Customer not found.");
        if (request.Amount <= 0)
        {
            throw AppException.Validation("Receipt amount must be greater than zero.");
        }

        var amount = decimal.Round(request.Amount, 2);
        var method = string.IsNullOrWhiteSpace(request.Method) ? "bank_transfer" : request.Method.Trim().ToLowerInvariant();
        if (method.Length > 30)
        {
            throw AppException.Validation("Receipt method must be 30 characters or fewer.");
        }

        var invoices = await db.Set<SalesInvoice>()
            .Where(invoice => invoice.CustomerId == customer.Id && invoice.OutstandingAmount > 0)
            .OrderBy(invoice => invoice.InvoiceDate).ThenBy(invoice => invoice.InvoiceNo)
            .ToListAsync(cancellationToken);
        var allocations = new List<CustomerReceiptAllocation>();
        var now = DateTimeOffset.UtcNow;
        var receiptNo = await numbers.NextAsync("RCPT", cancellationToken);
        var receipt = new CustomerReceipt
        {
            ReceiptNo = receiptNo,
            CustomerId = customer.Id,
            ReceiptDate = now,
            Amount = amount,
            Method = method,
            Reference = request.Reference?.Trim().Truncate(120),
            Notes = request.Notes?.Trim().Truncate(500),
            CreatedBy = actorUserId
        };

        if (request.Allocations is { Count: > 0 })
        {
            if (request.Allocations.Select(item => item.InvoiceId).Distinct().Count() != request.Allocations.Count)
            {
                throw AppException.Validation("Manual allocations cannot repeat the same invoice.");
            }

            foreach (var input in request.Allocations)
            {
                var allocationAmount = decimal.Round(input.Amount, 2);
                if (allocationAmount <= 0)
                {
                    throw AppException.Validation("Allocation amount must be greater than zero.");
                }

                var invoice = invoices.SingleOrDefault(item => item.Id == input.InvoiceId)
                    ?? throw AppException.Validation("Invoice is not open for this customer.");
                if (allocationAmount > invoice.OutstandingAmount + 0.004m)
                {
                    throw AppException.Validation($"Allocation {allocationAmount:0.00} exceeds outstanding {invoice.OutstandingAmount:0.00} on {invoice.InvoiceNo}.");
                }

                allocations.Add(ApplyAllocation(receipt.Id, invoice, allocationAmount));
            }

            if (allocations.Sum(item => item.Amount) > amount + 0.004m)
            {
                throw AppException.Validation("Allocated amount cannot exceed the receipt amount.");
            }
        }
        else
        {
            var remaining = amount;
            foreach (var invoice in invoices)
            {
                if (remaining <= 0)
                {
                    break;
                }

                var take = Math.Min(remaining, invoice.OutstandingAmount);
                if (take <= 0)
                {
                    continue;
                }

                allocations.Add(ApplyAllocation(receipt.Id, invoice, decimal.Round(take, 2)));
                remaining -= take;
            }
        }

        var allocated = allocations.Sum(item => item.Amount);
        receipt.UnallocatedAmount = decimal.Round(amount - allocated, 2);
        receipt.Allocations = allocations;
        db.Set<CustomerReceipt>().Add(receipt);
        var journalLines = new List<JournalPostingLine>
        {
            new("1000", null, $"Customer receipt {receiptNo} ({customer.Code})", amount, 0)
        };
        if (allocated > 0)
        {
            journalLines.Add(new JournalPostingLine("1200", null, $"AR settlement {receiptNo}", 0, allocated));
        }

        if (receipt.UnallocatedAmount > 0)
        {
            journalLines.Add(new JournalPostingLine("2300", null, $"Customer advance {receiptNo}", 0, receipt.UnallocatedAmount));
        }

        await ledger.PostAsync(
            new JournalPostingRequest(now, "customer_receipt", receipt.Id, receiptNo, $"Customer receipt {receiptNo} from {customer.Code}", journalLines),
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapReceiptsAsync([receipt], cancellationToken))[0];
    }

    public async Task<ArAgeingResponse> GetArAgeingAsync(CancellationToken cancellationToken = default)
    {
        var today = DateTimeOffset.UtcNow.UtcDateTime.Date;
        var currentStart = new DateTimeOffset(today.AddDays(-30), TimeSpan.Zero);
        var days31Start = new DateTimeOffset(today.AddDays(-60), TimeSpan.Zero);
        var days61Start = new DateTimeOffset(today.AddDays(-90), TimeSpan.Zero);
        var openInvoices = db.Set<SalesInvoice>().AsNoTracking().Where(invoice => invoice.OutstandingAmount > 0);
        var total = await openInvoices.SumAsync(invoice => invoice.OutstandingAmount, cancellationToken);
        var aggregates = await openInvoices
            .GroupBy(invoice => invoice.CustomerId)
            .Select(group => new
            {
                CustomerId = group.Key,
                Bucket0 = group.Sum(invoice => invoice.InvoiceDate >= currentStart ? invoice.OutstandingAmount : 0m),
                Bucket31 = group.Sum(invoice => invoice.InvoiceDate < currentStart && invoice.InvoiceDate >= days31Start ? invoice.OutstandingAmount : 0m),
                Bucket61 = group.Sum(invoice => invoice.InvoiceDate < days31Start && invoice.InvoiceDate >= days61Start ? invoice.OutstandingAmount : 0m),
                Bucket90 = group.Sum(invoice => invoice.InvoiceDate < days61Start ? invoice.OutstandingAmount : 0m)
            })
            .OrderByDescending(row => row.Bucket0 + row.Bucket31 + row.Bucket61 + row.Bucket90)
            .Take(500)
            .ToListAsync(cancellationToken);
        var customers = await LoadCustomersAsync(aggregates.Select(row => row.CustomerId), cancellationToken);
        var rows = aggregates
            .Select(row =>
            {
                customers.TryGetValue(row.CustomerId, out var customer);
                return new ArAgeingRow(
                    row.CustomerId,
                    customer?.Code ?? "?",
                    customer?.Name ?? "?",
                    decimal.Round(row.Bucket0, 2),
                    decimal.Round(row.Bucket31, 2),
                    decimal.Round(row.Bucket61, 2),
                    decimal.Round(row.Bucket90, 2),
                    decimal.Round(row.Bucket0 + row.Bucket31 + row.Bucket61 + row.Bucket90, 2));
            })
            .ToList();
        return new ArAgeingResponse(DateTimeOffset.UtcNow, decimal.Round(total, 2), rows);
    }

    public async Task<CustomerStatementResponse> GetCustomerStatementAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == customerId, cancellationToken)
            ?? throw AppException.NotFound("Customer not found.");
        var openOrders = await db.Set<SalesOrder>().AsNoTracking()
            .Where(order => order.CustomerId == customer.Id && OpenOrderStatuses.Contains(order.Status))
            .SumAsync(order => order.Subtotal, cancellationToken);
        var customerInvoices = db.Set<SalesInvoice>().AsNoTracking().Where(invoice => invoice.CustomerId == customer.Id);
        var invoiceTotalAmount = await customerInvoices.SumAsync(invoice => invoice.TotalAmount, cancellationToken);
        var invoicePaidAmount = await customerInvoices.SumAsync(invoice => invoice.PaidAmount, cancellationToken);
        var outstandingInvoices = await customerInvoices.SumAsync(invoice => invoice.OutstandingAmount, cancellationToken);
        var invoices = await customerInvoices
            .OrderBy(invoice => invoice.InvoiceDate)
            .Take(500)
            .ToListAsync(cancellationToken);
        var receipts = await db.Set<CustomerReceipt>().AsNoTracking()
            .Where(receipt => receipt.CustomerId == customer.Id)
            .OrderBy(receipt => receipt.ReceiptDate)
            .Take(500)
            .ToListAsync(cancellationToken);
        var exposureTotal = openOrders + outstandingInvoices;
        return new CustomerStatementResponse(
            MapCustomer(customer),
            openOrders,
            outstandingInvoices,
            exposureTotal,
            customer.CreditLimit - exposureTotal,
            invoiceTotalAmount,
            invoicePaidAmount,
            invoices.Select(invoice => new StatementInvoiceRow(
                invoice.Id,
                invoice.InvoiceNo,
                invoice.OrderNo,
                invoice.InvoiceDate,
                invoice.DueDate,
                invoice.Status,
                invoice.TotalAmount,
                invoice.PaidAmount,
                invoice.OutstandingAmount)).ToList(),
            receipts.Select(receipt => new StatementReceiptRow(
                receipt.Id,
                receipt.ReceiptNo,
                receipt.ReceiptDate,
                receipt.Amount,
                receipt.Method,
                receipt.Reference,
                receipt.UnallocatedAmount)).ToList());
    }

    public async Task<List<ComplaintResponse>> ListComplaintsAsync(CancellationToken cancellationToken = default)
    {
        var complaints = await db.Set<CustomerComplaint>().AsNoTracking()
            .OrderByDescending(complaint => complaint.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        var customers = await LoadCustomersAsync(complaints.Select(complaint => complaint.CustomerId), cancellationToken);
        return complaints.Select(complaint =>
        {
            customers.TryGetValue(complaint.CustomerId, out var customer);
            return MapComplaint(complaint, customer);
        }).ToList();
    }

    public async Task<ComplaintResponse> CreateComplaintAsync(CreateComplaintRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.CustomerId, cancellationToken)
            ?? throw AppException.Validation("Customer not found.");
        var description = (request.Description ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(description) || description.Length > 1000)
        {
            throw AppException.Validation("Complaint description is required and must be 1000 characters or fewer.");
        }

        var severity = string.IsNullOrWhiteSpace(request.Severity) ? "medium" : request.Severity.Trim().ToLowerInvariant();
        if (!ComplaintSeverities.Contains(severity))
        {
            throw AppException.Validation("Complaint severity must be low, medium or high.");
        }

        SalesOrder? order = null;
        if (request.SalesOrderId is { } orderId)
        {
            order = await db.Set<SalesOrder>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == orderId && item.CustomerId == customer.Id, cancellationToken)
                ?? throw AppException.Validation("Sales order not found for this customer.");
        }

        SalesInvoice? invoice = null;
        if (request.InvoiceId is { } invoiceId)
        {
            invoice = await db.Set<SalesInvoice>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == invoiceId && item.CustomerId == customer.Id, cancellationToken)
                ?? throw AppException.Validation("Invoice not found for this customer.");
        }

        var complaint = new CustomerComplaint
        {
            ComplaintNo = await numbers.NextAsync("CMP", cancellationToken),
            CustomerId = customer.Id,
            SalesOrderId = order?.Id,
            OrderNo = order?.OrderNo,
            InvoiceId = invoice?.Id,
            InvoiceNo = invoice?.InvoiceNo,
            BatchNo = request.BatchNo?.Trim().Truncate(60),
            Description = description,
            Severity = severity,
            Status = "open",
            RaisedBy = actorUserId
        };
        db.Set<CustomerComplaint>().Add(complaint);
        await db.SaveChangesAsync(cancellationToken);
        return MapComplaint(complaint, customer);
    }

    public async Task<ComplaintResponse> ResolveComplaintAsync(Guid id, ResolveComplaintRequest request, CancellationToken cancellationToken = default)
    {
        var complaint = await db.Set<CustomerComplaint>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Complaint not found.");
        if (complaint.Status == "resolved")
        {
            throw AppException.Validation($"Complaint {complaint.ComplaintNo} is already resolved.");
        }

        var notes = (request.ResolutionNotes ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(notes) || notes.Length > 1000)
        {
            throw AppException.Validation("Resolution notes are required and must be 1000 characters or fewer.");
        }

        complaint.Status = "resolved";
        complaint.ResolutionNotes = notes;
        complaint.ResolvedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == complaint.CustomerId, cancellationToken);
        return MapComplaint(complaint, customer);
    }

    private static CustomerReceiptAllocation ApplyAllocation(Guid receiptId, SalesInvoice invoice, decimal amount)
    {
        invoice.PaidAmount = decimal.Round(invoice.PaidAmount + amount, 2);
        invoice.OutstandingAmount = decimal.Round(Math.Max(0m, invoice.OutstandingAmount - amount), 2);
        invoice.Status = invoice.OutstandingAmount <= 0.004m ? "paid" : invoice.PaidAmount > 0 ? "partial" : "open";
        return new CustomerReceiptAllocation
        {
            ReceiptId = receiptId,
            InvoiceId = invoice.Id,
            InvoiceNo = invoice.InvoiceNo,
            Amount = amount
        };
    }

    private async Task<List<CustomerReceiptResponse>> MapReceiptsAsync(IReadOnlyList<CustomerReceipt> receipts, CancellationToken cancellationToken)
    {
        if (receipts.Count == 0)
        {
            return [];
        }

        var customers = await LoadCustomersAsync(receipts.Select(receipt => receipt.CustomerId), cancellationToken);
        return receipts.Select(receipt =>
        {
            customers.TryGetValue(receipt.CustomerId, out var customer);
            return new CustomerReceiptResponse(
                receipt.Id,
                receipt.ReceiptNo,
                receipt.CustomerId,
                customer?.Code ?? "?",
                customer?.Name ?? "?",
                receipt.ReceiptDate,
                receipt.Amount,
                receipt.Method,
                receipt.Reference,
                receipt.Notes,
                receipt.UnallocatedAmount,
                receipt.CreatedAt,
                receipt.Allocations.OrderBy(allocation => allocation.Id).Select(allocation =>
                    new ReceiptAllocationResponse(allocation.InvoiceId, allocation.InvoiceNo, allocation.Amount)).ToList());
        }).ToList();
    }

    private static ComplaintResponse MapComplaint(CustomerComplaint complaint, Customer? customer) =>
        new(
            complaint.Id,
            complaint.ComplaintNo,
            complaint.CustomerId,
            customer?.Code ?? "?",
            customer?.Name ?? "?",
            complaint.SalesOrderId,
            complaint.OrderNo,
            complaint.InvoiceId,
            complaint.InvoiceNo,
            complaint.BatchNo,
            complaint.Description,
            complaint.Severity,
            complaint.Status,
            complaint.ResolutionNotes,
            complaint.CreatedAt,
            complaint.ResolvedAt);
}
