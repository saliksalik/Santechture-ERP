using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Audit;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Modules.Workflow.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Workflow.Services;

public sealed class WorkflowService(SantechtureDbContext db, DocumentNumberService numbers)
{
    private static readonly HashSet<string> Operators = ["eq", "ne", "gt", "gte", "lt", "lte"];

    public async Task<List<WorkflowDefinitionResponse>> ListDefinitionsAsync(CancellationToken cancellationToken)
    {
        var definitions = await db.Set<WorkflowDefinition>()
            .AsNoTracking()
            .OrderBy(d => d.Name)
            .ThenByDescending(d => d.Version)
            .Take(500)
            .ToListAsync(cancellationToken);
        return definitions.Select(ToDefinitionResponse).ToList();
    }

    public async Task<WorkflowDefinitionResponse> CreateDefinitionAsync(WorkflowDefinitionRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            throw AppException.Validation("Definition name is required.");
        }

        if (request.Steps is null || request.Steps.Count == 0)
        {
            throw AppException.Validation("At least one workflow step is required.");
        }

        ValidateSteps(request.Steps);
        var maxVersion = await db.Set<WorkflowDefinition>()
            .Where(d => d.Name == name)
            .MaxAsync(d => (int?)d.Version, cancellationToken) ?? 0;
        var active = await db.Set<WorkflowDefinition>().Where(d => d.Name == name && d.IsActive).ToListAsync(cancellationToken);
        foreach (var definition in active)
        {
            definition.IsActive = false;
        }

        var created = new WorkflowDefinition
        {
            Name = name,
            Version = maxVersion + 1,
            StepsJson = JsonSerializer.Serialize(request.Steps),
            IsActive = true
        };
        db.Set<WorkflowDefinition>().Add(created);
        await db.SaveChangesAsync(cancellationToken);
        return ToDefinitionResponse(created);
    }

    public async Task<WorkflowInstanceResponse> SubmitAsync(SubmitWorkflowRequest request, Guid requestedBy, CancellationToken cancellationToken)
    {
        var title = request.Title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(title))
        {
            throw AppException.Validation("Title is required.");
        }

        if (title.Length > 200)
        {
            throw AppException.Validation("Title must be 200 characters or fewer.");
        }

        var definitionName = string.IsNullOrWhiteSpace(request.DefinitionName) ? "sample-document" : request.DefinitionName.Trim();
        var definition = await db.Set<WorkflowDefinition>()
            .Where(d => d.Name == definitionName && d.IsActive)
            .OrderByDescending(d => d.Version)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw AppException.NotFound($"Workflow definition '{definitionName}' was not found.");
        var steps = ParseSteps(definition);
        var payloadJson = JsonSerializer.Serialize(request.Payload ?? []);
        using var payloadDocument = JsonDocument.Parse(payloadJson);
        var documentType = string.IsNullOrWhiteSpace(request.DocumentType) ? "WF" : request.DocumentType.Trim().ToUpperInvariant();
        if (documentType.Length > 20)
        {
            throw AppException.Validation("Document type must be 20 characters or fewer.");
        }

        var now = DateTimeOffset.UtcNow;
        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var instance = new WorkflowInstance
        {
            DefinitionId = definition.Id,
            DocumentType = documentType,
            DocumentNo = await numbers.NextAsync(documentType, cancellationToken),
            Title = title,
            PayloadJson = payloadJson,
            Status = "pending",
            CurrentOrder = 0,
            RequestedBy = requestedBy
        };
        db.Set<WorkflowInstance>().Add(instance);
        var firstSteps = WorkflowConditions.NextSteps(steps, payloadDocument.RootElement, afterOrder: 0);
        if (firstSteps.Count == 0)
        {
            instance.Status = "approved";
            instance.CompletedAt = now;
        }
        else
        {
            instance.CurrentOrder = firstSteps[0].Order;
            foreach (var step in firstSteps)
            {
                db.Set<WorkflowTask>().Add(NewTask(instance.Id, step, now));
            }
        }

        OutboxDispatcher.Enqueue(db, "workflow.instance.submitted", new { instanceId = instance.Id, instance.DocumentNo, definition = definition.Name });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return await GetInstanceAsync(instance.Id, cancellationToken);
    }

    public async Task ActAsync(
        Guid taskId,
        string action,
        Guid actorUserId,
        IReadOnlyCollection<string> actorPermissions,
        string? reason,
        CancellationToken cancellationToken)
    {
        var task = await db.Set<WorkflowTask>().SingleOrDefaultAsync(t => t.Id == taskId, cancellationToken)
            ?? throw AppException.NotFound("Task not found.");
        var instance = await db.Set<WorkflowInstance>().SingleAsync(i => i.Id == task.InstanceId, cancellationToken);
        var definition = await db.Set<WorkflowDefinition>().SingleAsync(d => d.Id == instance.DefinitionId, cancellationToken);
        if (task.Status != "open" || instance.Status != "pending")
        {
            throw AppException.Validation("Task is no longer open.");
        }

        if (actorUserId == instance.RequestedBy)
        {
            throw new AppException(ErrorCodes.DutyConflict, 403, "Duty conflict", "The requester cannot act on their own request.");
        }

        if (!await IsEligibleAsync(task, instance, actorUserId, actorPermissions, cancellationToken))
        {
            throw AppException.Forbidden("Forbidden", "You are not eligible to act on this task.");
        }

        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is { Length: > 500 })
        {
            throw AppException.Validation("Reason must be 500 characters or fewer.");
        }

        if (action is "reject" or "return" && trimmedReason is null)
        {
            throw AppException.Validation("A reason is required to reject or return a request.");
        }

        var now = DateTimeOffset.UtcNow;
        task.ActedBy = actorUserId;
        task.ActedAt = now;
        task.Reason = trimmedReason;

        if (action == "reject")
        {
            task.Status = "rejected";
            instance.Status = "rejected";
            instance.CompletedAt = now;
            await CancelOtherOpenTasksAsync(instance.Id, task.Id, cancellationToken);
            OutboxDispatcher.Enqueue(db, "workflow.instance.rejected", new { instanceId = instance.Id, instance.DocumentNo });
        }
        else if (action == "return")
        {
            task.Status = "returned";
            instance.Status = "returned";
            instance.CompletedAt = now;
            await CancelOtherOpenTasksAsync(instance.Id, task.Id, cancellationToken);
            OutboxDispatcher.Enqueue(db, "workflow.instance.returned", new { instanceId = instance.Id, instance.DocumentNo });
        }
        else if (action == "approve")
        {
            task.Status = "approved";
            OutboxDispatcher.Enqueue(db, "workflow.task.approved", new { taskId = task.Id, instanceId = instance.Id });
            var parallelOpen = await db.Set<WorkflowTask>()
                .AnyAsync(t => t.InstanceId == instance.Id && t.Id != task.Id && t.Status == "open" && t.OrderIndex == task.OrderIndex, cancellationToken);
            if (!parallelOpen)
            {
                var steps = ParseSteps(definition);
                using var payload = JsonDocument.Parse(instance.PayloadJson);
                var nextSteps = WorkflowConditions.NextSteps(steps, payload.RootElement, task.OrderIndex);
                if (nextSteps.Count == 0)
                {
                    instance.Status = "approved";
                    instance.CompletedAt = now;
                    OutboxDispatcher.Enqueue(db, "workflow.instance.approved", new { instanceId = instance.Id, instance.DocumentNo });
                }
                else
                {
                    instance.CurrentOrder = nextSteps[0].Order;
                    foreach (var step in nextSteps)
                    {
                        db.Set<WorkflowTask>().Add(NewTask(instance.Id, step, now));
                    }

                    OutboxDispatcher.Enqueue(db, "workflow.instance.advanced", new { instanceId = instance.Id, order = instance.CurrentOrder });
                }
            }
        }
        else
        {
            throw AppException.Validation("Unsupported workflow action.");
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DelegateAsync(
        Guid taskId,
        Guid actorUserId,
        IReadOnlyCollection<string> actorPermissions,
        DelegateTaskRequest request,
        CancellationToken cancellationToken)
    {
        var task = await db.Set<WorkflowTask>().SingleOrDefaultAsync(t => t.Id == taskId, cancellationToken)
            ?? throw AppException.NotFound("Task not found.");
        var instance = await db.Set<WorkflowInstance>().SingleAsync(i => i.Id == task.InstanceId, cancellationToken);
        if (task.Status != "open" || instance.Status != "pending")
        {
            throw AppException.Validation("Task is no longer open.");
        }

        if (!await IsEligibleAsync(task, instance, actorUserId, actorPermissions, cancellationToken))
        {
            throw AppException.Forbidden("Forbidden", "You are not eligible to delegate this task.");
        }

        var email = User.NormalizeEmail(request.DelegateToEmail ?? string.Empty);
        if (string.IsNullOrWhiteSpace(email))
        {
            throw AppException.Validation("Delegate email is required.");
        }

        var target = await db.Set<User>().SingleOrDefaultAsync(u => u.Email == email && u.IsActive, cancellationToken)
            ?? throw AppException.Validation("Delegate user was not found.");
        if (target.Id == actorUserId)
        {
            throw AppException.Validation("You cannot delegate a task to yourself.");
        }

        var now = DateTimeOffset.UtcNow;
        var validTo = request.ValidTo ?? now.AddHours(24);
        if (validTo <= now || validTo > now.AddDays(30))
        {
            throw AppException.Validation("Delegation expiry must be between now and 30 days from now.");
        }

        db.Set<WorkflowDelegation>().Add(new WorkflowDelegation
        {
            TaskId = task.Id,
            FromUserId = actorUserId,
            ToUserId = target.Id,
            ValidTo = validTo,
            CreatedAt = now
        });
        OutboxDispatcher.Enqueue(db, "workflow.task.delegated", new { taskId = task.Id, toUserId = target.Id, validTo });
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<List<WorkflowTaskResponse>> ListApprovalsAsync(Guid userId, List<string> permissions, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return (
            from task in db.Set<WorkflowTask>()
            join instance in db.Set<WorkflowInstance>() on task.InstanceId equals instance.Id
            join requester in db.Set<User>() on instance.RequestedBy equals requester.Id
            where task.Status == "open"
                  && instance.Status == "pending"
                  && (task.AssigneeUserId == userId
                      || (task.AssigneeUserId == null && permissions.Contains(task.ApproverPermission))
                      || db.Set<WorkflowDelegation>().Any(d => d.TaskId == task.Id && d.ToUserId == userId && d.ValidTo > now))
            orderby task.DueAt
            select new WorkflowTaskResponse(
                task.Id,
                instance.Id,
                instance.DocumentNo,
                instance.Title,
                task.StepId,
                task.StepName,
                task.ApproverPermission,
                task.OrderIndex,
                task.Status,
                task.DueAt,
                task.EscalatedAt,
                task.ActedBy,
                null,
                task.ActedAt,
                task.Reason,
                task.CreatedAt,
                requester.Email,
                task.DueAt < now)
        ).Take(500).ToListAsync(cancellationToken);
    }

    public async Task<WorkflowInstanceResponse> GetInstanceAsync(Guid instanceId, CancellationToken cancellationToken)
    {
        var instance = await db.Set<WorkflowInstance>().AsNoTracking().SingleOrDefaultAsync(i => i.Id == instanceId, cancellationToken)
            ?? throw AppException.NotFound("Workflow instance not found.");
        var requester = await db.Set<User>().AsNoTracking().SingleAsync(u => u.Id == instance.RequestedBy, cancellationToken);
        var tasks = await db.Set<WorkflowTask>().AsNoTracking()
            .Where(t => t.InstanceId == instanceId)
            .OrderBy(t => t.OrderIndex)
            .ThenBy(t => t.CreatedAt)
            .ToListAsync(cancellationToken);
        var actorIds = tasks.Where(t => t.ActedBy is not null).Select(t => t.ActedBy!.Value).Distinct().ToList();
        var emails = await db.Set<User>().AsNoTracking()
            .Where(u => actorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Email, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var taskResponses = tasks.Select(t => new WorkflowTaskResponse(
            t.Id,
            t.InstanceId,
            instance.DocumentNo,
            instance.Title,
            t.StepId,
            t.StepName,
            t.ApproverPermission,
            t.OrderIndex,
            t.Status,
            t.DueAt,
            t.EscalatedAt,
            t.ActedBy,
            t.ActedBy is { } actedBy && emails.TryGetValue(actedBy, out var email) ? email : null,
            t.ActedAt,
            t.Reason,
            t.CreatedAt,
            requester.Email,
            t.Status == "open" && t.DueAt < now)).ToList();
        using var payloadDocument = JsonDocument.Parse(instance.PayloadJson);
        return new WorkflowInstanceResponse(
            instance.Id,
            instance.DefinitionId,
            instance.DocumentType,
            instance.DocumentNo,
            instance.Title,
            instance.Status,
            instance.CurrentOrder,
            instance.RequestedBy,
            requester.Email,
            instance.CreatedAt,
            instance.CompletedAt,
            payloadDocument.RootElement.Clone(),
            taskResponses);
    }

    private async Task<bool> IsEligibleAsync(
        WorkflowTask task,
        WorkflowInstance instance,
        Guid actorUserId,
        IReadOnlyCollection<string> actorPermissions,
        CancellationToken cancellationToken)
    {
        if (task.AssigneeUserId == actorUserId)
        {
            return true;
        }

        if (task.AssigneeUserId is null && actorPermissions.Contains(task.ApproverPermission))
        {
            return true;
        }

        var now = DateTimeOffset.UtcNow;
        return await db.Set<WorkflowDelegation>()
            .AnyAsync(d => d.TaskId == task.Id && d.ToUserId == actorUserId && d.ValidTo > now, cancellationToken);
    }

    private async Task CancelOtherOpenTasksAsync(Guid instanceId, Guid exceptTaskId, CancellationToken cancellationToken)
    {
        var others = await db.Set<WorkflowTask>()
            .Where(t => t.InstanceId == instanceId && t.Id != exceptTaskId && t.Status == "open")
            .ToListAsync(cancellationToken);
        foreach (var other in others)
        {
            other.Status = "cancelled";
        }
    }

    private static WorkflowTask NewTask(Guid instanceId, WorkflowStepDefinition step, DateTimeOffset now) =>
        new()
        {
            InstanceId = instanceId,
            StepId = step.Id,
            StepName = step.Name,
            ApproverPermission = step.ApproverPermission,
            OrderIndex = step.Order,
            Status = "open",
            DueAt = now.AddHours(step.SlaHours),
            CreatedAt = now
        };

    private static void ValidateSteps(IReadOnlyList<WorkflowStepDefinition> steps)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var step in steps)
        {
            if (string.IsNullOrWhiteSpace(step.Id) || step.Id.Length > 64)
            {
                throw AppException.Validation("Every step needs an id of 1-64 characters.");
            }

            if (!ids.Add(step.Id))
            {
                throw AppException.Validation($"Duplicate step id '{step.Id}'.");
            }

            if (string.IsNullOrWhiteSpace(step.Name) || step.Name.Length > 150)
            {
                throw AppException.Validation("Every step needs a name of 1-150 characters.");
            }

            if (string.IsNullOrWhiteSpace(step.ApproverPermission) || step.ApproverPermission.Length > 100)
            {
                throw AppException.Validation("Every step needs an approver permission.");
            }

            if (step.Order < 1)
            {
                throw AppException.Validation("Step order must be 1 or greater.");
            }

            if (step.SlaHours < 1 || step.SlaHours > 720)
            {
                throw AppException.Validation("Step SLA hours must be between 1 and 720.");
            }

            if (step.Condition is { } condition
                && (string.IsNullOrWhiteSpace(condition.Field) || !Operators.Contains(condition.Operator) || string.IsNullOrWhiteSpace(condition.Value)))
            {
                throw AppException.Validation("Invalid step condition.");
            }
        }
    }

    private static List<WorkflowStepDefinition> ParseSteps(WorkflowDefinition definition) =>
        JsonSerializer.Deserialize<List<WorkflowStepDefinition>>(definition.StepsJson) ?? [];

    private static WorkflowDefinitionResponse ToDefinitionResponse(WorkflowDefinition definition) =>
        new(
            definition.Id,
            definition.Name,
            definition.Version,
            definition.IsActive,
            ParseSteps(definition),
            definition.CreatedAt);
}
