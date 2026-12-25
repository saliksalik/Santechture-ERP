using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Entities;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Inventory.Services;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Modules.Workflow.Services;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Procurement.Services;

public sealed class RequisitionService(
    SantechtureDbContext db,
    DocumentNumberService numbers,
    WorkflowService workflow,
    BudgetGuard budget,
    InventoryService inventory)
{
    public async Task<List<PurchaseRequestResponse>> ListAsync(CancellationToken cancellationToken = default)
    {
        var requests = await db.Set<PurchaseRequest>().AsNoTracking()
            .Include(request => request.Lines)
            .OrderByDescending(request => request.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapRequestsAsync(requests, cancellationToken);
    }

    public async Task<PurchaseRequestResponse> CreateAsync(CreatePurchaseRequestRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var title = ProcurementHelpers.Trim(request.Title, 200);
        if (string.IsNullOrWhiteSpace(title))
        {
            throw AppException.Validation("Title is required.");
        }

        var costCentre = ProcurementHelpers.Trim(request.CostCentre, 64).ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(costCentre))
        {
            throw AppException.Validation("Cost centre is required.");
        }

        var accountCode = ProcurementHelpers.Trim(request.AccountCode, 20);
        var account = await db.Set<Account>().SingleOrDefaultAsync(item => item.Code == accountCode && item.IsActive, cancellationToken)
            ?? throw AppException.Validation($"Unknown or inactive GL account '{accountCode}'.");
        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw AppException.Validation("At least one requisition line is required.");
        }

        var itemIds = request.Lines.Select(line => line.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var lines = new List<PurchaseRequestLine>();
        foreach (var input in request.Lines)
        {
            if (!items.TryGetValue(input.ItemId, out var item) || !item.IsActive)
            {
                throw AppException.Validation("Requisition contains an unknown or inactive item.");
            }

            if (input.Quantity <= 0)
            {
                throw AppException.Validation($"Quantity for {item.Code} must be greater than zero.");
            }

            if (input.UnitPrice < 0)
            {
                throw AppException.Validation($"Unit price for {item.Code} cannot be negative.");
            }

            lines.Add(new PurchaseRequestLine { ItemId = item.Id, Quantity = input.Quantity, UnitPrice = decimal.Round(input.UnitPrice, 4) });
        }

        var entity = new PurchaseRequest
        {
            PrNo = await numbers.NextAsync("PR", cancellationToken),
            Title = title,
            CostCentre = costCentre,
            AccountId = account.Id,
            Justification = ProcurementHelpers.TrimOrNull(request.Justification, 500),
            AttachmentName = ProcurementHelpers.TrimOrNull(request.AttachmentName, 200),
            Currency = "USD",
            Status = "draft",
            RequestedBy = actorUserId,
            TotalAmount = lines.Sum(line => decimal.Round(line.Quantity * line.UnitPrice, 2)),
            Lines = lines
        };
        db.Set<PurchaseRequest>().Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return Map(entity, items, new Dictionary<Guid, Account> { [account.Id] = account }, workflowStatus: null);
    }

    public async Task<PurchaseRequestResponse> SubmitAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.RequisitionKey(id), cancellationToken);
        var request = await db.Set<PurchaseRequest>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Purchase requisition not found.");
        if (request.RequestedBy != actorUserId)
        {
            throw AppException.Forbidden("Forbidden", "Only the requester can submit their own requisition.");
        }

        var effective = await ProcurementHelpers.EffectiveStatusAsync(db, request.Status, request.WorkflowInstanceId, cancellationToken);
        if (effective is not ("draft" or "rejected"))
        {
            throw AppException.Validation($"Only draft or rejected requisitions can be submitted (current status: {effective}).");
        }

        if (request.Lines.Count == 0)
        {
            throw AppException.Validation("At least one requisition line is required.");
        }

        if (request.AttachmentName is null)
        {
            throw AppException.Validation("An attachment reference is required before submitting a requisition.");
        }

        var account = await db.Set<Account>().SingleOrDefaultAsync(item => item.Id == request.AccountId, cancellationToken)
            ?? throw AppException.Validation("Requisition account not found.");
        request.TotalAmount = request.Lines.Sum(line => decimal.Round(line.Quantity * line.UnitPrice, 2));
        var availability = await budget.GetAvailabilityAsync(
            request.CostCentre,
            account.Code,
            DateTimeOffset.UtcNow.Year,
            excludeRequestId: request.Id,
            cancellationToken: cancellationToken);
        if (!availability.HasBudget)
        {
            throw AppException.Validation($"No budget configured for {request.CostCentre} / {account.Code}.");
        }

        if (request.TotalAmount > availability.Available)
        {
            throw AppException.Validation(
                $"Budget exceeded for {request.CostCentre}/{account.Code}: requested {request.TotalAmount:0.00}, available {availability.Available:0.00}.");
        }

        var instance = await workflow.SubmitAsync(
            new SubmitWorkflowRequest(
                "purchase-requisition",
                ProcurementHelpers.Trim($"PR {request.PrNo} - {request.Title}", 200),
                "WF",
                new Dictionary<string, JsonElement> { ["amount"] = JsonSerializer.SerializeToElement(request.TotalAmount) }),
            actorUserId,
            cancellationToken);
        request.WorkflowInstanceId = instance.Id;
        request.Status = "submitted";
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapRequestsAsync([request], cancellationToken)).Single();
    }

    public async Task<PurchaseRequestResponse> AttachAsync(Guid id, AttachRequisitionRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var purchaseRequest = await db.Set<PurchaseRequest>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Purchase requisition not found.");
        if (purchaseRequest.RequestedBy != actorUserId)
        {
            throw AppException.Forbidden("Forbidden", "Only the requester can change the attachment of their own requisition.");
        }

        var effective = await ProcurementHelpers.EffectiveStatusAsync(db, purchaseRequest.Status, purchaseRequest.WorkflowInstanceId, cancellationToken);
        if (effective is not ("draft" or "rejected"))
        {
            throw AppException.Validation($"Attachments can only be changed on draft or rejected requisitions (current status: {effective}).");
        }

        var attachment = ProcurementHelpers.TrimOrNull(request.AttachmentName, 200);
        if (attachment is null)
        {
            throw AppException.Validation("Attachment name is required.");
        }

        purchaseRequest.AttachmentName = attachment;
        await db.SaveChangesAsync(cancellationToken);
        return (await MapRequestsAsync([purchaseRequest], cancellationToken)).Single();
    }

    public async Task<PurchaseRequestResponse> CancelAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var request = await db.Set<PurchaseRequest>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Purchase requisition not found.");
        if (request.RequestedBy != actorUserId)
        {
            throw AppException.Forbidden("Forbidden", "Only the requester can cancel their own requisition.");
        }

        var effective = await ProcurementHelpers.EffectiveStatusAsync(db, request.Status, request.WorkflowInstanceId, cancellationToken);
        if (effective is "converted" or "cancelled")
        {
            throw AppException.Validation($"Requisition cannot be cancelled (current status: {effective}).");
        }

        request.Status = "cancelled";
        await db.SaveChangesAsync(cancellationToken);
        return (await MapRequestsAsync([request], cancellationToken)).Single();
    }

    public async Task<PurchaseRequestResponse> CreateFromReplenishmentAsync(
        FromReplenishmentRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var suggestions = await inventory.GetReplenishmentAsync(cancellationToken);
        if (request.ItemIds is { Count: > 0 })
        {
            var wanted = request.ItemIds.ToHashSet();
            suggestions = suggestions.Where(item => wanted.Contains(item.ItemId)).ToList();
        }

        if (suggestions.Count == 0)
        {
            throw AppException.Validation("No replenishment suggestions available.");
        }

        var itemIds = suggestions.Select(item => item.ItemId).ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var lines = suggestions
            .Where(suggestion => items.ContainsKey(suggestion.ItemId))
            .Select(suggestion => new PurchaseRequestLineInput(suggestion.ItemId, suggestion.SuggestedQuantity, items[suggestion.ItemId].StandardCost))
            .ToList();
        return await CreateAsync(
            new CreatePurchaseRequestRequest(
                $"Replenishment draft {DateTimeOffset.UtcNow:yyyy-MM-dd}",
                request.CostCentre,
                request.AccountCode,
                "Generated from inventory replenishment suggestions",
                null,
                lines),
            actorUserId,
            cancellationToken);
    }

    private async Task<List<PurchaseRequestResponse>> MapRequestsAsync(IReadOnlyList<PurchaseRequest> requests, CancellationToken cancellationToken)
    {
        if (requests.Count == 0)
        {
            return [];
        }

        var workflowStatuses = await ProcurementHelpers.WorkflowStatusesAsync(db, requests.Select(request => request.WorkflowInstanceId), cancellationToken);
        var itemIds = requests.SelectMany(request => request.Lines).Select(line => line.ItemId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var accountIds = requests.Select(request => request.AccountId).Distinct().ToList();
        var accounts = await db.Set<Account>().AsNoTracking().Where(account => accountIds.Contains(account.Id)).ToDictionaryAsync(account => account.Id, cancellationToken);
        return requests.Select(request => Map(request, items, accounts, ProcurementHelpers.WorkflowStatusOf(workflowStatuses, request.WorkflowInstanceId))).ToList();
    }

    private static PurchaseRequestResponse Map(
        PurchaseRequest request,
        IReadOnlyDictionary<Guid, Item> items,
        IReadOnlyDictionary<Guid, Account> accounts,
        string? workflowStatus)
    {
        accounts.TryGetValue(request.AccountId, out var account);
        var lines = request.Lines.Select(line =>
        {
            items.TryGetValue(line.ItemId, out var item);
            return new PurchaseRequestLineResponse(
                line.Id,
                line.ItemId,
                item?.Code ?? "?",
                item?.Name ?? "?",
                item?.Uom ?? "EA",
                line.Quantity,
                line.UnitPrice,
                decimal.Round(line.Quantity * line.UnitPrice, 2));
        }).ToList();
        return new PurchaseRequestResponse(
            request.Id,
            request.PrNo,
            request.Title,
            request.CostCentre,
            request.AccountId,
            account?.Code ?? "?",
            account?.Name ?? "?",
            request.Justification,
            request.AttachmentName,
            request.Currency,
            ProcurementHelpers.EffectiveStatus(request.Status, workflowStatus),
            workflowStatus,
            request.WorkflowInstanceId,
            request.RequestedBy,
            request.TotalAmount,
            request.CreatedAt,
            lines);
    }
}
