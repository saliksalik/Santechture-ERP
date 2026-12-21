using System.Text.Json;

namespace Santechture.Modules.Workflow.Contracts;

public sealed record WorkflowCondition(string Field, string Operator, string Value);

public sealed record WorkflowStepDefinition(
    string Id,
    string Name,
    int Order,
    string ApproverPermission,
    int SlaHours,
    WorkflowCondition? Condition = null);

public sealed record WorkflowDefinitionRequest(string Name, IReadOnlyList<WorkflowStepDefinition> Steps);

public sealed record WorkflowDefinitionResponse(
    Guid Id,
    string Name,
    int Version,
    bool IsActive,
    IReadOnlyList<WorkflowStepDefinition> Steps,
    DateTimeOffset CreatedAt);

public sealed record SubmitWorkflowRequest(
    string? DefinitionName,
    string Title,
    string? DocumentType,
    Dictionary<string, JsonElement>? Payload);

public sealed record ActOnTaskRequest(string? Reason);

public sealed record DelegateTaskRequest(string DelegateToEmail, DateTimeOffset? ValidTo);

public sealed record WorkflowTaskResponse(
    Guid Id,
    Guid InstanceId,
    string DocumentNo,
    string Title,
    string StepId,
    string StepName,
    string ApproverPermission,
    int Order,
    string Status,
    DateTimeOffset DueAt,
    DateTimeOffset? EscalatedAt,
    Guid? ActedBy,
    string? ActedByEmail,
    DateTimeOffset? ActedAt,
    string? Reason,
    DateTimeOffset CreatedAt,
    string RequestedByEmail,
    bool IsOverdue);

public sealed record WorkflowInstanceResponse(
    Guid Id,
    Guid DefinitionId,
    string DocumentType,
    string DocumentNo,
    string Title,
    string Status,
    int CurrentOrder,
    Guid RequestedBy,
    string RequestedByEmail,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    JsonElement Payload,
    IReadOnlyList<WorkflowTaskResponse> Tasks);
