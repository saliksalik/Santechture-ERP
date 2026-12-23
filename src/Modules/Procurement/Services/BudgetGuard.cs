using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Entities;
using Santechture.Modules.Finance.Services;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Modules.Workflow.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Procurement.Services;

/// <summary>Budget check = budget amount - posted GL actual - pending requisitions - remaining open PO commitments.</summary>
public sealed class BudgetGuard(SantechtureDbContext db, LedgerService ledger)
{
    public async Task<BudgetAvailabilityResponse> GetAvailabilityAsync(
        string costCentre,
        string accountCode,
        int fiscalYear,
        Guid? excludeRequestId = null,
        Guid? excludeOrderId = null,
        CancellationToken cancellationToken = default)
    {
        var centre = costCentre.Trim().ToUpperInvariant();
        var code = accountCode.Trim();
        var account = await db.Set<Account>().AsNoTracking().SingleOrDefaultAsync(item => item.Code == code, cancellationToken)
            ?? throw AppException.Validation($"Unknown GL account '{code}'.");
        var budget = await db.Set<Budget>().AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.FiscalYear == fiscalYear && item.CostCentre == centre && item.AccountId == account.Id,
                cancellationToken);
        var budgetAmount = budget?.Amount ?? 0m;
        var actual = await ledger.GetActualAsync(account.Id, centre, fiscalYear, cancellationToken);
        var pendingRows = await db.Set<PurchaseRequest>().AsNoTracking()
            .Where(item => item.Status == "submitted"
                           && item.CostCentre == centre
                           && item.AccountId == account.Id
                           && (excludeRequestId == null || item.Id != excludeRequestId))
            .Select(item => new { item.TotalAmount, item.WorkflowInstanceId })
            .ToListAsync(cancellationToken);
        var workflowIds = pendingRows.Where(row => row.WorkflowInstanceId is not null).Select(row => row.WorkflowInstanceId!.Value).Distinct().ToList();
        var rejectedWorkflowIds = workflowIds.Count == 0
            ? []
            : (await db.Set<WorkflowInstance>().AsNoTracking()
                .Where(instance => workflowIds.Contains(instance.Id)
                                   && (instance.Status == "rejected" || instance.Status == "returned" || instance.Status == "cancelled"))
                .Select(instance => instance.Id)
                .ToListAsync(cancellationToken)).ToHashSet();
        var pendingRequests = pendingRows
            .Where(row => row.WorkflowInstanceId is not { } workflowId || !rejectedWorkflowIds.Contains(workflowId))
            .Select(row => row.TotalAmount);
        var openOrderLines = await (
            from order in db.Set<PurchaseOrder>()
            join line in db.Set<PurchaseOrderLine>() on order.Id equals line.OrderId
            where (order.Status == "confirmed" || order.Status == "partially_received")
                  && order.CostCentre == centre
                  && order.AccountId == account.Id
                  && (excludeOrderId == null || order.Id != excludeOrderId)
            select new { line.Quantity, line.ReceivedQuantity, line.UnitPrice }
        ).ToListAsync(cancellationToken);
        var committed = pendingRequests.Sum()
                        + openOrderLines.Sum(line => Math.Max(0m, line.Quantity - line.ReceivedQuantity) * line.UnitPrice);
        var available = decimal.Round(budgetAmount - actual - committed, 2);
        return new BudgetAvailabilityResponse(
            account.Id,
            account.Code,
            centre,
            fiscalYear,
            budget is not null,
            budgetAmount,
            decimal.Round(actual, 2),
            decimal.Round(committed, 2),
            available);
    }
}
