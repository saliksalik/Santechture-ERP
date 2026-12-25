using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Entities;
using Santechture.Modules.Finance.Services;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Modules.Workflow.Services;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Procurement.Services;

public sealed class PurchaseOrderService(
    SantechtureDbContext db,
    DocumentNumberService numbers,
    WorkflowService workflow,
    BudgetGuard budget,
    LedgerService ledger)
{
    public async Task<List<PurchaseOrderResponse>> ListAsync(CancellationToken cancellationToken = default)
    {
        var orders = await db.Set<PurchaseOrder>().AsNoTracking()
            .Include(order => order.Lines)
            .OrderByDescending(order => order.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapOrdersAsync(orders, cancellationToken);
    }

    public async Task<PurchaseOrderResponse> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<PurchaseOrder>().AsNoTracking()
            .Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        return (await MapOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<PurchaseOrderResponse> CreateFromPrAsync(CreatePurchaseOrderRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var purchaseRequest = await db.Set<PurchaseRequest>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == request.PrId, cancellationToken)
            ?? throw AppException.NotFound("Purchase requisition not found.");
        var effective = await ProcurementHelpers.EffectiveStatusAsync(db, purchaseRequest.Status, purchaseRequest.WorkflowInstanceId, cancellationToken);
        if (effective != "approved")
        {
            throw AppException.Validation($"Purchase requisition must be approved before creating a purchase order (current status: {effective}).");
        }

        if (purchaseRequest.Lines.Count == 0)
        {
            throw AppException.Validation("Purchase requisition has no lines.");
        }

        var vendor = await db.Set<Vendor>().SingleOrDefaultAsync(item => item.Id == request.VendorId, cancellationToken)
            ?? throw AppException.Validation("Vendor not found.");
        if (!vendor.IsActive)
        {
            throw AppException.Validation("Vendor is inactive.");
        }

        if (vendor.IsBlacklisted)
        {
            throw AppException.Validation($"Vendor {vendor.Code} is blacklisted: {vendor.BlacklistReason}");
        }

        var currency = ProcurementHelpers.Trim(request.Currency, 8).ToUpperInvariant();
        if (currency.Length == 0)
        {
            currency = purchaseRequest.Currency;
        }

        if (currency.Length != 3)
        {
            throw AppException.Validation("Currency must be a 3-letter code.");
        }

        var order = new PurchaseOrder
        {
            PoNo = await numbers.NextAsync("PO", cancellationToken),
            PrId = purchaseRequest.Id,
            PrNo = purchaseRequest.PrNo,
            VendorId = vendor.Id,
            CostCentre = purchaseRequest.CostCentre,
            AccountId = purchaseRequest.AccountId,
            Currency = currency,
            Incoterms = ProcurementHelpers.TrimOrNull(request.Incoterms, 40),
            LcReference = ProcurementHelpers.TrimOrNull(request.LcReference, 80),
            Status = "draft",
            RequestedBy = actorUserId,
            OrderDate = DateTimeOffset.UtcNow,
            ExpectedDate = request.ExpectedDate,
            Notes = ProcurementHelpers.TrimOrNull(request.Notes, 500),
            TotalAmount = purchaseRequest.TotalAmount,
            Lines = purchaseRequest.Lines.Select(line => new PurchaseOrderLine
            {
                OrderId = Guid.Empty,
                ItemId = line.ItemId,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice
            }).ToList()
        };
        foreach (var line in order.Lines)
        {
            line.OrderId = order.Id;
        }

        purchaseRequest.Status = "converted";
        db.Set<PurchaseOrder>().Add(order);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(order.Id, cancellationToken);
    }

    public async Task<PurchaseOrderResponse> SubmitAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.PurchaseOrderKey(id), cancellationToken);
        var order = await db.Set<PurchaseOrder>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        if (order.RequestedBy != actorUserId)
        {
            throw AppException.Forbidden("Forbidden", "Only the requester can submit their own purchase order.");
        }

        var effective = await ProcurementHelpers.EffectiveStatusAsync(db, order.Status, order.WorkflowInstanceId, cancellationToken);
        if (effective is not ("draft" or "rejected"))
        {
            throw AppException.Validation($"Only draft or rejected purchase orders can be submitted (current status: {effective}).");
        }

        var instance = await workflow.SubmitAsync(
            new SubmitWorkflowRequest(
                "purchase-order",
                ProcurementHelpers.Trim($"PO {order.PoNo} - {order.Lines.Count} line(s)", 200),
                "WF",
                new Dictionary<string, JsonElement> { ["amount"] = JsonSerializer.SerializeToElement(order.TotalAmount) }),
            actorUserId,
            cancellationToken);
        order.WorkflowInstanceId = instance.Id;
        order.Status = "submitted";
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return await GetAsync(order.Id, cancellationToken);
    }

    public async Task<List<GateCheckResponse>> GetPreAuditAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<PurchaseOrder>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        var vendor = await db.Set<Vendor>().AsNoTracking().SingleAsync(item => item.Id == order.VendorId, cancellationToken);
        var account = await db.Set<Account>().AsNoTracking().SingleAsync(item => item.Id == order.AccountId, cancellationToken);
        return await EvaluateGateAsync(order, vendor, account, cancellationToken);
    }

    public async Task<PurchaseOrderResponse> ConfirmAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<PurchaseOrder>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        var effective = await ProcurementHelpers.EffectiveStatusAsync(db, order.Status, order.WorkflowInstanceId, cancellationToken);
        if (effective != "approved")
        {
            throw AppException.Validation($"Purchase order must be approved before confirmation (current status: {effective}).");
        }

        var vendor = await db.Set<Vendor>().SingleAsync(item => item.Id == order.VendorId, cancellationToken);
        var account = await db.Set<Account>().SingleAsync(item => item.Id == order.AccountId, cancellationToken);
        var checks = await EvaluateGateAsync(order, vendor, account, cancellationToken);
        var failed = checks.Where(check => !check.Passed).ToList();
        if (failed.Count > 0)
        {
            throw AppException.Validation($"Pre-audit gate failed: {string.Join(" ", failed.Select(check => check.Message))}");
        }

        order.Status = "confirmed";
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(order.Id, cancellationToken);
    }

    public async Task<PurchaseOrderResponse> CancelAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<PurchaseOrder>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        if (order.RequestedBy != actorUserId)
        {
            throw AppException.Forbidden("Forbidden", "Only the requester can cancel their own purchase order.");
        }

        if (order.Status is "confirmed" or "partially_received" or "received" or "closed")
        {
            throw AppException.Validation($"Purchase order cannot be cancelled (current status: {order.Status}).");
        }

        if (order.Status == "cancelled")
        {
            throw AppException.Validation("Purchase order is already cancelled.");
        }

        order.Status = "cancelled";
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(order.Id, cancellationToken);
    }

    public async Task<PurchaseOrderResponse> CloseAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var order = await db.Set<PurchaseOrder>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Purchase order not found.");
        if (order.RequestedBy != actorUserId)
        {
            throw AppException.Forbidden("Forbidden", "Only the requester can close their own purchase order.");
        }

        if (order.Status is not ("confirmed" or "partially_received" or "received"))
        {
            throw AppException.Validation($"Only confirmed or received purchase orders can be closed (current status: {order.Status}).");
        }

        order.Status = "closed";
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(order.Id, cancellationToken);
    }

    private async Task<List<GateCheckResponse>> EvaluateGateAsync(PurchaseOrder order, Vendor vendor, Account account, CancellationToken cancellationToken)
    {
        var checks = new List<GateCheckResponse>
        {
            new("vendor_active", vendor.IsActive, vendor.IsActive ? $"Vendor {vendor.Code} is active." : $"Vendor {vendor.Code} is inactive."),
            new("vendor_blacklist", !vendor.IsBlacklisted, vendor.IsBlacklisted ? $"Vendor {vendor.Code} is blacklisted: {vendor.BlacklistReason}" : "Vendor is not blacklisted.")
        };
        var budgetStatus = await budget.GetAvailabilityAsync(
            order.CostCentre,
            account.Code,
            DateTimeOffset.UtcNow.Year,
            excludeOrderId: order.Id,
            cancellationToken: cancellationToken);
        var budgetMessage = !budgetStatus.HasBudget
            ? $"No budget configured for {order.CostCentre} / {account.Code}."
            : budgetStatus.Available < order.TotalAmount
                ? $"Budget exceeded: PO total {order.TotalAmount:0.00}, available {budgetStatus.Available:0.00}."
                : $"Available budget {budgetStatus.Available:0.00}.";
        checks.Add(new GateCheckResponse("budget", budgetStatus.HasBudget && budgetStatus.Available >= order.TotalAmount, budgetMessage));
        try
        {
            await ledger.RequireOpenPeriodAsync(DateTimeOffset.UtcNow, cancellationToken);
            checks.Add(new GateCheckResponse("fiscal_period", true, "Current fiscal period is open."));
        }
        catch (AppException exception)
        {
            checks.Add(new GateCheckResponse("fiscal_period", false, exception.Message));
        }

        return checks;
    }

    private async Task<List<PurchaseOrderResponse>> MapOrdersAsync(IReadOnlyList<PurchaseOrder> orders, CancellationToken cancellationToken)
    {
        var workflowStatuses = await ProcurementHelpers.WorkflowStatusesAsync(db, orders.Select(order => order.WorkflowInstanceId), cancellationToken);
        var itemIds = orders.SelectMany(order => order.Lines).Select(line => line.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var vendorIds = orders.Select(order => order.VendorId).Distinct().ToList();
        var vendors = await db.Set<Vendor>().AsNoTracking().Where(vendor => vendorIds.Contains(vendor.Id)).ToDictionaryAsync(vendor => vendor.Id, cancellationToken);
        var accountIds = orders.Select(order => order.AccountId).Distinct().ToList();
        var accounts = await db.Set<Account>().AsNoTracking().Where(account => accountIds.Contains(account.Id)).ToDictionaryAsync(account => account.Id, cancellationToken);
        var orderIds = orders.Select(order => order.Id).ToList();
        var invoicedPairs = await (
            from line in db.Set<VendorInvoiceLine>()
            join invoice in db.Set<VendorInvoice>() on line.InvoiceId equals invoice.Id
            where orderIds.Contains(invoice.OrderId)
            group line by line.OrderLineId
            into grouped
            select new { OrderLineId = grouped.Key, Quantity = grouped.Sum(line => line.Quantity) }
        ).ToListAsync(cancellationToken);
        var invoicedByLine = invoicedPairs.ToDictionary(pair => pair.OrderLineId, pair => pair.Quantity);
        return orders.Select(order =>
        {
            var workflowStatus = ProcurementHelpers.WorkflowStatusOf(workflowStatuses, order.WorkflowInstanceId);
            vendors.TryGetValue(order.VendorId, out var vendor);
            accounts.TryGetValue(order.AccountId, out var account);
            var lines = order.Lines.Select(line =>
            {
                items.TryGetValue(line.ItemId, out var item);
                return new PurchaseOrderLineResponse(
                    line.Id,
                    line.ItemId,
                    item?.Code ?? "?",
                    item?.Name ?? "?",
                    item?.Uom ?? "EA",
                    line.Quantity,
                    line.UnitPrice,
                    line.ReceivedQuantity,
                    invoicedByLine.GetValueOrDefault(line.Id),
                    decimal.Round(line.Quantity * line.UnitPrice, 2));
            }).ToList();
            return new PurchaseOrderResponse(
                order.Id,
                order.PoNo,
                order.PrId,
                order.PrNo,
                order.VendorId,
                vendor?.Code ?? "?",
                vendor?.Name ?? "?",
                order.CostCentre,
                account?.Code ?? "?",
                order.Currency,
                order.Incoterms,
                order.LcReference,
                ProcurementHelpers.EffectiveStatus(order.Status, workflowStatus),
                workflowStatus,
                order.WorkflowInstanceId,
                order.RequestedBy,
                order.OrderDate,
                order.ExpectedDate,
                order.TotalAmount,
                order.Notes,
                order.CreatedAt,
                lines);
        }).ToList();
    }
}
