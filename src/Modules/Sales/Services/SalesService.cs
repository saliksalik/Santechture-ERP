using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Services;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Inventory.Services;
using Santechture.Modules.Sales.Contracts;
using Santechture.Modules.Sales.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Sales.Services;

/// <summary>Order-to-cash: customers, price lists, quotations, credit-controlled sales orders, dispatch, invoicing and collections.</summary>
public sealed partial class SalesService
{
    public static readonly string[] OpenOrderStatuses = ["confirmed", "partially_fulfilled", "fulfilled"];
    private const decimal QuantityTolerance = 0.0001m;
    private static readonly HashSet<string> ComplaintSeverities = new(StringComparer.OrdinalIgnoreCase) { "low", "medium", "high" };

    private readonly SantechtureDbContext db;
    private readonly DocumentNumberService numbers;
    private readonly StockService stock;
    private readonly LedgerService ledger;

    public SalesService(SantechtureDbContext db, DocumentNumberService numbers, StockService stock, LedgerService ledger)
    {
        this.db = db;
        this.numbers = numbers;
        this.stock = stock;
        this.ledger = ledger;
    }

    public async Task<List<CustomerResponse>> ListCustomersAsync(CancellationToken cancellationToken = default)
    {
        var customers = await db.Set<Customer>().AsNoTracking().OrderBy(customer => customer.Code).Take(500).ToListAsync(cancellationToken);
        return customers.Select(MapCustomer).ToList();
    }

    public async Task<CustomerResponse> CreateCustomerAsync(CreateCustomerRequest request, CancellationToken cancellationToken = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 30)
        {
            throw AppException.Validation("Customer code is required and must be 30 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation("Customer name is required and must be 150 characters or fewer.");
        }

        if (request.CreditLimit < 0)
        {
            throw AppException.Validation("Credit limit cannot be negative.");
        }

        if (request.PaymentTermsDays < 0 || request.PaymentTermsDays > 365)
        {
            throw AppException.Validation("Payment terms must be between 0 and 365 days (0 = advance payment).");
        }

        if (await db.Set<Customer>().AnyAsync(customer => customer.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Customer code '{code}' already exists.");
        }

        var customer = new Customer
        {
            Code = code,
            Name = name,
            ContactName = request.ContactName?.Trim().Truncate(120),
            Email = request.Email?.Trim().Truncate(150),
            Phone = request.Phone?.Trim().Truncate(40),
            CreditLimit = decimal.Round(request.CreditLimit, 2),
            PaymentTermsDays = request.PaymentTermsDays,
            IsActive = true
        };
        db.Set<Customer>().Add(customer);
        await db.SaveChangesAsync(cancellationToken);
        return MapCustomer(customer);
    }

    public async Task<List<PriceListResponse>> ListPriceListAsync(Guid? customerId, CancellationToken cancellationToken = default)
    {
        var query = db.Set<PriceListEntry>().AsNoTracking();
        if (customerId is { } id)
        {
            query = query.Where(entry => entry.CustomerId == id);
        }

        var entries = await query.OrderBy(entry => entry.CustomerId).ThenBy(entry => entry.ValidFrom).Take(500).ToListAsync(cancellationToken);
        var customers = await LoadCustomersAsync(entries.Select(entry => entry.CustomerId), cancellationToken);
        var items = await LoadItemsAsync(entries.Select(entry => entry.ItemId), cancellationToken);
        return entries.Select(entry =>
        {
            customers.TryGetValue(entry.CustomerId, out var customer);
            items.TryGetValue(entry.ItemId, out var item);
            return new PriceListResponse(
                entry.Id,
                entry.CustomerId,
                customer?.Code ?? "?",
                customer?.Name ?? "?",
                entry.ItemId,
                item?.Code ?? "?",
                item?.Name ?? "?",
                entry.UnitPrice,
                entry.ValidFrom,
                entry.ValidTo);
        }).ToList();
    }

    public async Task<PriceListResponse> UpsertPriceListAsync(UpsertPriceListRequest request, CancellationToken cancellationToken = default)
    {
        if (request.UnitPrice <= 0)
        {
            throw AppException.Validation("Price list unit price must be greater than zero.");
        }

        if (request.ValidTo < request.ValidFrom)
        {
            throw AppException.Validation("Price list valid-to date must be on or after valid-from.");
        }

        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.CustomerId, cancellationToken)
            ?? throw AppException.Validation("Customer not found.");
        var item = await db.Set<Item>().AsNoTracking().SingleOrDefaultAsync(entry => entry.Id == request.ItemId, cancellationToken)
            ?? throw AppException.Validation("Item not found.");
        var entry = await db.Set<PriceListEntry>().SingleOrDefaultAsync(
            row => row.CustomerId == request.CustomerId && row.ItemId == request.ItemId && row.ValidFrom == request.ValidFrom,
            cancellationToken);
        if (entry is null)
        {
            entry = new PriceListEntry
            {
                CustomerId = request.CustomerId,
                ItemId = request.ItemId,
                UnitPrice = decimal.Round(request.UnitPrice, 2),
                ValidFrom = request.ValidFrom,
                ValidTo = request.ValidTo
            };
            db.Set<PriceListEntry>().Add(entry);
        }
        else
        {
            entry.UnitPrice = decimal.Round(request.UnitPrice, 2);
            entry.ValidTo = request.ValidTo;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new PriceListResponse(
            entry.Id,
            customer.Id,
            customer.Code,
            customer.Name,
            item.Id,
            item.Code,
            item.Name,
            entry.UnitPrice,
            entry.ValidFrom,
            entry.ValidTo);
    }

    public async Task<List<QuotationResponse>> ListQuotationsAsync(CancellationToken cancellationToken = default)
    {
        var quotations = await db.Set<Quotation>().AsNoTracking()
            .Include(quotation => quotation.Lines)
            .OrderByDescending(quotation => quotation.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapQuotationsAsync(quotations, cancellationToken);
    }

    public async Task<QuotationResponse> CreateQuotationAsync(CreateQuotationRequest request, CancellationToken cancellationToken = default)
    {
        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.CustomerId && item.IsActive, cancellationToken)
            ?? throw AppException.Validation("Active customer not found.");
        var inputs = request.Lines ?? [];
        if (inputs.Count == 0)
        {
            throw AppException.Validation("A quotation requires at least one line.");
        }

        var itemIds = inputs.Select(line => line.ItemId).Distinct().ToList();
        if (itemIds.Count != inputs.Count)
        {
            throw AppException.Validation("Quotation lines cannot repeat the same item.");
        }

        if (request.ValidUntil == default)
        {
            throw AppException.Validation("Quotation valid-until date is required.");
        }

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var items = await LoadItemsAsync(itemIds, cancellationToken);
        var priceEntries = await db.Set<PriceListEntry>().AsNoTracking()
            .Where(entry => entry.CustomerId == customer.Id && itemIds.Contains(entry.ItemId) && entry.ValidFrom <= today && entry.ValidTo >= today)
            .OrderByDescending(entry => entry.ValidFrom)
            .ToListAsync(cancellationToken);
        var listPrices = new Dictionary<Guid, decimal>();
        foreach (var entry in priceEntries)
        {
            listPrices.TryAdd(entry.ItemId, entry.UnitPrice);
        }

        var lines = new List<QuotationLine>();
        foreach (var input in inputs)
        {
            if (!items.TryGetValue(input.ItemId, out var item))
            {
                throw AppException.Validation("Quotation item not found.");
            }

            if (input.Quantity <= 0)
            {
                throw AppException.Validation($"Quantity for {item.Code} must be greater than zero.");
            }

            decimal unitPrice;
            if (input.UnitPrice is { } explicitPrice)
            {
                unitPrice = explicitPrice;
            }
            else if (listPrices.TryGetValue(item.Id, out var listPrice))
            {
                unitPrice = listPrice;
            }
            else
            {
                throw AppException.Validation($"No active price list entry for {item.Code} and customer {customer.Code}. Provide a unit price or add a price list entry.");
            }

            if (unitPrice <= 0)
            {
                throw AppException.Validation($"Unit price for {item.Code} must be greater than zero.");
            }

            unitPrice = decimal.Round(unitPrice, 2);
            lines.Add(new QuotationLine
            {
                ItemId = item.Id,
                Quantity = input.Quantity,
                UnitPrice = unitPrice,
                LineTotal = decimal.Round(input.Quantity * unitPrice, 2)
            });
        }

        var quotation = new Quotation
        {
            QuotationNo = await numbers.NextAsync("QTN", cancellationToken),
            CustomerId = customer.Id,
            ValidUntil = request.ValidUntil,
            Status = "draft",
            Notes = request.Notes?.Trim().Truncate(500),
            Subtotal = lines.Sum(line => line.LineTotal),
            Lines = lines
        };
        db.Set<Quotation>().Add(quotation);
        await db.SaveChangesAsync(cancellationToken);
        return (await MapQuotationsAsync([quotation], cancellationToken))[0];
    }

    public async Task<SalesOrderResponse> ConvertQuotationAsync(Guid quotationId, ConvertQuotationRequest? request, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.QuotationKey(quotationId), cancellationToken);
        var quotation = await db.Set<Quotation>().Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == quotationId, cancellationToken)
            ?? throw AppException.NotFound("Quotation not found.");
        if (quotation.Status != "draft")
        {
            throw AppException.Validation($"Quotation {quotation.QuotationNo} is already {quotation.Status}.");
        }

        var customer = await db.Set<Customer>().SingleAsync(item => item.Id == quotation.CustomerId, cancellationToken);
        if (!customer.IsActive)
        {
            throw AppException.Validation("Customer is inactive.");
        }

        await DbLocks.AcquireAsync(db, DbLocks.CustomerCreditKey(customer.Id), cancellationToken);

        var advance = decimal.Round(request?.AdvanceReceived ?? 0m, 2);
        if (advance < 0)
        {
            throw AppException.Validation("Advance received cannot be negative.");
        }

        var exposure = await GetExposureTotalsAsync(customer.Id, cancellationToken);
        string status;
        string? holdReason = null;
        if (customer.PaymentTermsDays == 0)
        {
            if (advance + 0.01m < quotation.Subtotal)
            {
                status = "credit_hold";
                holdReason = $"Advance payment required ({advance:0.00} of {quotation.Subtotal:0.00} received).";
            }
            else
            {
                status = "confirmed";
            }
        }
        else if (exposure.OpenOrders + exposure.OutstandingInvoices + quotation.Subtotal > customer.CreditLimit)
        {
            status = "credit_hold";
            holdReason = $"Credit limit exceeded (limit {customer.CreditLimit:0.00}, exposure {exposure.OpenOrders + exposure.OutstandingInvoices:0.00}).";
        }
        else
        {
            status = "confirmed";
        }

        var order = new SalesOrder
        {
            OrderNo = await numbers.NextAsync("SO", cancellationToken),
            CustomerId = customer.Id,
            QuotationId = quotation.Id,
            QuotationNo = quotation.QuotationNo,
            Status = status,
            OrderDate = DateTimeOffset.UtcNow,
            CreditHoldReason = holdReason,
            AdvanceReceived = advance,
            Subtotal = quotation.Subtotal,
            Notes = request?.Notes?.Trim().Truncate(500) ?? quotation.Notes,
            Lines = quotation.Lines.Select(line => new SalesOrderLine
            {
                ItemId = line.ItemId,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                LineTotal = line.LineTotal
            }).ToList()
        };
        db.Set<SalesOrder>().Add(order);
        quotation.Status = "converted";
        quotation.ConvertedOrderId = order.Id;
        quotation.ConvertedOrderNo = order.OrderNo;
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapOrdersAsync([order], cancellationToken))[0];
    }

    public async Task<List<SalesOrderResponse>> ListOrdersAsync(string? status, CancellationToken cancellationToken = default)
    {
        var query = db.Set<SalesOrder>().AsNoTracking().Include(order => order.Lines).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalized = status.Trim().ToLowerInvariant();
            query = query.Where(order => order.Status == normalized);
        }

        var orders = await query.OrderByDescending(order => order.OrderDate).Take(200).ToListAsync(cancellationToken);
        return await MapOrdersAsync(orders, cancellationToken);
    }

    public async Task<SalesOrderResponse> GetOrderAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<SalesOrder>().AsNoTracking().Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Sales order not found.");
        return (await MapOrdersAsync([order], cancellationToken))[0];
    }

    public async Task<SalesOrderResponse> ReleaseCreditAsync(Guid id, ReleaseCreditRequest? request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<SalesOrder>().Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Sales order not found.");
        if (order.Status != "credit_hold")
        {
            throw AppException.Validation("Only credit-held orders can be released.");
        }

        var customer = await db.Set<Customer>().SingleAsync(item => item.Id == order.CustomerId, cancellationToken);
        var advance = decimal.Round(order.AdvanceReceived + (request?.AdvanceReceived ?? 0m), 2);
        if (request?.AdvanceReceived is < 0)
        {
            throw AppException.Validation("Advance received cannot be negative.");
        }

        if (customer.PaymentTermsDays == 0 && advance + 0.01m < order.Subtotal)
        {
            throw AppException.Validation($"Advance received {advance:0.00} does not cover the order total {order.Subtotal:0.00}.");
        }

        order.AdvanceReceived = advance;
        order.Status = "confirmed";
        order.CreditHoldReason = null;
        order.ReleasedBy = actorUserId;
        order.ReleasedAt = DateTimeOffset.UtcNow;
        order.ReleaseNotes = request?.Notes?.Trim().Truncate(300) ?? "Released by finance authority";
        await db.SaveChangesAsync(cancellationToken);
        return (await MapOrdersAsync([order], cancellationToken))[0];
    }

    public async Task<CustomerExposureResponse> GetCustomerExposureAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await db.Set<Customer>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == customerId, cancellationToken)
            ?? throw AppException.NotFound("Customer not found.");
        var ordersQuery = db.Set<SalesOrder>().AsNoTracking()
            .Where(order => order.CustomerId == customerId && OpenOrderStatuses.Contains(order.Status));
        var invoicesQuery = db.Set<SalesInvoice>().AsNoTracking()
            .Where(invoice => invoice.CustomerId == customerId && invoice.OutstandingAmount > 0);
        var openTotal = await ordersQuery.SumAsync(order => order.Subtotal, cancellationToken);
        var invoiceTotal = await invoicesQuery.SumAsync(invoice => invoice.OutstandingAmount, cancellationToken);
        var orders = await ordersQuery
            .OrderBy(order => order.OrderDate)
            .Take(500)
            .Select(order => new ExposureOrderRow(order.Id, order.OrderNo, order.Status, order.Subtotal, order.OrderDate))
            .ToListAsync(cancellationToken);
        var invoices = await invoicesQuery
            .OrderBy(invoice => invoice.InvoiceDate)
            .Take(500)
            .Select(invoice => new ExposureInvoiceRow(
                invoice.Id,
                invoice.InvoiceNo,
                invoice.Status,
                invoice.TotalAmount,
                invoice.PaidAmount,
                invoice.OutstandingAmount,
                invoice.DueDate))
            .ToListAsync(cancellationToken);
        var exposure = openTotal + invoiceTotal;
        return new CustomerExposureResponse(
            customer.Id,
            customer.Code,
            customer.Name,
            customer.CreditLimit,
            customer.PaymentTermsDays,
            openTotal,
            invoiceTotal,
            exposure,
            customer.CreditLimit - exposure,
            orders,
            invoices);
    }

    private async Task<(decimal OpenOrders, decimal OutstandingInvoices)> GetExposureTotalsAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var openOrders = await db.Set<SalesOrder>().AsNoTracking()
            .Where(order => order.CustomerId == customerId && OpenOrderStatuses.Contains(order.Status))
            .SumAsync(order => order.Subtotal, cancellationToken);
        var outstanding = await db.Set<SalesInvoice>().AsNoTracking()
            .Where(invoice => invoice.CustomerId == customerId && invoice.OutstandingAmount > 0)
            .SumAsync(invoice => invoice.OutstandingAmount, cancellationToken);
        return (openOrders, outstanding);
    }

    private async Task<List<QuotationResponse>> MapQuotationsAsync(IReadOnlyList<Quotation> quotations, CancellationToken cancellationToken)
    {
        if (quotations.Count == 0)
        {
            return [];
        }

        var customers = await LoadCustomersAsync(quotations.Select(quotation => quotation.CustomerId), cancellationToken);
        var items = await LoadItemsAsync(quotations.SelectMany(quotation => quotation.Lines).Select(line => line.ItemId), cancellationToken);
        return quotations.Select(quotation =>
        {
            customers.TryGetValue(quotation.CustomerId, out var customer);
            return new QuotationResponse(
                quotation.Id,
                quotation.QuotationNo,
                quotation.CustomerId,
                customer?.Code ?? "?",
                customer?.Name ?? "?",
                quotation.ValidUntil,
                quotation.Status,
                quotation.Notes,
                quotation.Subtotal,
                quotation.ConvertedOrderId,
                quotation.ConvertedOrderNo,
                quotation.CreatedAt,
                quotation.Lines.Select(line =>
                {
                    items.TryGetValue(line.ItemId, out var item);
                    return new QuotationLineResponse(
                        line.Id,
                        line.ItemId,
                        item?.Code ?? "?",
                        item?.Name ?? "?",
                        line.Quantity,
                        line.UnitPrice,
                        line.LineTotal);
                }).ToList());
        }).ToList();
    }

    private async Task<List<SalesOrderResponse>> MapOrdersAsync(IReadOnlyList<SalesOrder> orders, CancellationToken cancellationToken)
    {
        if (orders.Count == 0)
        {
            return [];
        }

        var customers = await LoadCustomersAsync(orders.Select(order => order.CustomerId), cancellationToken);
        var items = await LoadItemsAsync(orders.SelectMany(order => order.Lines).Select(line => line.ItemId), cancellationToken);
        return orders.Select(order =>
        {
            customers.TryGetValue(order.CustomerId, out var customer);
            return new SalesOrderResponse(
                order.Id,
                order.OrderNo,
                order.CustomerId,
                customer?.Code ?? "?",
                customer?.Name ?? "?",
                order.QuotationNo,
                order.Status,
                order.OrderDate,
                order.RequiredDate,
                order.CreditHoldReason,
                order.AdvanceReceived,
                order.Subtotal,
                order.ReleasedBy,
                order.ReleasedAt,
                order.ReleaseNotes,
                order.Notes,
                order.CreatedAt,
                order.Lines.OrderBy(line => line.Id).Select(line =>
                {
                    items.TryGetValue(line.ItemId, out var item);
                    return new SalesOrderLineResponse(
                        line.Id,
                        line.ItemId,
                        item?.Code ?? "?",
                        item?.Name ?? "?",
                        line.Quantity,
                        line.UnitPrice,
                        line.LineTotal,
                        line.DeliveredQuantity);
                }).ToList());
        }).ToList();
    }

    private async Task<Dictionary<Guid, Customer>> LoadCustomersAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var distinct = ids.Distinct().ToList();
        return distinct.Count == 0
            ? new Dictionary<Guid, Customer>()
            : await db.Set<Customer>().AsNoTracking().Where(customer => distinct.Contains(customer.Id)).ToDictionaryAsync(customer => customer.Id, cancellationToken);
    }

    private async Task<Dictionary<Guid, Item>> LoadItemsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var distinct = ids.Distinct().ToList();
        return distinct.Count == 0
            ? new Dictionary<Guid, Item>()
            : await db.Set<Item>().AsNoTracking().Where(item => distinct.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
    }

    private async Task<Dictionary<Guid, Store>> LoadStoresAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var distinct = ids.Distinct().ToList();
        return distinct.Count == 0
            ? new Dictionary<Guid, Store>()
            : await db.Set<Store>().AsNoTracking().Where(store => distinct.Contains(store.Id)).ToDictionaryAsync(store => store.Id, cancellationToken);
    }

    private static CustomerResponse MapCustomer(Customer customer) =>
        new(
            customer.Id,
            customer.Code,
            customer.Name,
            customer.ContactName,
            customer.Email,
            customer.Phone,
            customer.CreditLimit,
            customer.PaymentTermsDays,
            customer.IsActive);
}
