using Santechture.Shared.Persistence;

namespace Santechture.Modules.Workflow.Entities;

public sealed class WorkflowDefinition : AuditableEntity
{
    public string Name { get; set; } = string.Empty;

    public int Version { get; set; }

    public string StepsJson { get; set; } = "[]";

    public bool IsActive { get; set; } = true;
}

public sealed class WorkflowInstance : AuditableEntity
{
    public Guid DefinitionId { get; set; }

    public string DocumentType { get; set; } = "WF";

    public string DocumentNo { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string PayloadJson { get; set; } = "{}";

    public string Status { get; set; } = "pending";

    public int CurrentOrder { get; set; }

    public Guid RequestedBy { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class WorkflowTask
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid InstanceId { get; set; }

    public string StepId { get; set; } = string.Empty;

    public string StepName { get; set; } = string.Empty;

    public string ApproverPermission { get; set; } = string.Empty;

    public int OrderIndex { get; set; }

    public Guid? AssigneeUserId { get; set; }

    public string Status { get; set; } = "open";

    public DateTimeOffset DueAt { get; set; }

    public DateTimeOffset? EscalatedAt { get; set; }

    public Guid? ActedBy { get; set; }

    public DateTimeOffset? ActedAt { get; set; }

    public string? Reason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class WorkflowDelegation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TaskId { get; set; }

    public Guid FromUserId { get; set; }

    public Guid ToUserId { get; set; }

    public DateTimeOffset ValidTo { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
