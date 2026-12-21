using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Audit;
using Santechture.Modules.Workflow.Entities;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Workflow.Services;

public sealed class WorkflowEscalationService(SantechtureDbContext db)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var overdue = await db.Set<WorkflowTask>()
            .Where(t => t.Status == "open" && t.EscalatedAt == null && t.DueAt <= now)
            .ToListAsync(cancellationToken);
        foreach (var task in overdue)
        {
            task.EscalatedAt = now;
            OutboxDispatcher.Enqueue(db, "workflow.task.escalated", new { taskId = task.Id, instanceId = task.InstanceId, dueAt = task.DueAt });
        }

        if (overdue.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return overdue.Count;
    }
}
