using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Workflow.Entities;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Procurement.Services;

internal static class ProcurementHelpers
{
    public static string EffectiveStatus(string stored, string? workflowStatus) =>
        stored switch
        {
            "submitted" => workflowStatus switch
            {
                "approved" => "approved",
                "rejected" or "returned" or "cancelled" => "rejected",
                _ => "pending"
            },
            _ => stored
        };

    public static async Task<string> EffectiveStatusAsync(
        SantechtureDbContext db,
        string storedStatus,
        Guid? workflowInstanceId,
        CancellationToken cancellationToken)
    {
        if (storedStatus != "submitted")
        {
            return storedStatus;
        }

        if (workflowInstanceId is null)
        {
            return EffectiveStatus(storedStatus, null);
        }

        var workflowStatus = await db.Set<WorkflowInstance>().AsNoTracking()
            .Where(instance => instance.Id == workflowInstanceId)
            .Select(instance => instance.Status)
            .SingleOrDefaultAsync(cancellationToken);
        return EffectiveStatus(storedStatus, workflowStatus);
    }

    public static async Task<Dictionary<Guid, string>> WorkflowStatusesAsync(
        SantechtureDbContext db,
        IEnumerable<Guid?> workflowInstanceIds,
        CancellationToken cancellationToken)
    {
        var ids = workflowInstanceIds.Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        return await db.Set<WorkflowInstance>().AsNoTracking()
            .Where(instance => ids.Contains(instance.Id))
            .ToDictionaryAsync(instance => instance.Id, instance => instance.Status, cancellationToken);
    }

    public static string? WorkflowStatusOf(Dictionary<Guid, string> statuses, Guid? workflowInstanceId) =>
        workflowInstanceId is { } id ? statuses.GetValueOrDefault(id) : null;

    public static string Trim(string? value, int maxLength) =>
        value is null ? string.Empty : value.Trim().Truncate(maxLength) ?? string.Empty;

    public static string? TrimOrNull(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Truncate(maxLength);
}
