using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Modules.Workflow.Seeding;
using Santechture.Modules.Workflow.Services;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Workflow;

public sealed class WorkflowModule : IModule
{
    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<WorkflowService>();
        services.AddScoped<WorkflowEscalationService>();
        services.AddScoped<ISeedContributor, WorkflowSeedContributor>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var definitions = endpoints.MapGroup("/api/v1/workflow-definitions").WithTags("Workflow").RequireAuthorization();
        definitions.MapGet("", ListDefinitionsAsync).RequirePermission("workflow.definition.manage");
        definitions.MapPost("", CreateDefinitionAsync).RequirePermission("workflow.definition.manage");

        var instances = endpoints.MapGroup("/api/v1/workflow-instances").WithTags("Workflow").RequireAuthorization();
        instances.MapPost("", SubmitAsync).RequirePermission("workflow.task.read");
        instances.MapGet("/{id:guid}", GetInstanceAsync).RequirePermission("workflow.task.read");

        var approvals = endpoints.MapGroup("/api/v1/approvals").WithTags("Workflow").RequireAuthorization();
        approvals.MapGet("", ListApprovalsAsync).RequirePermission("workflow.task.read");
        approvals.MapPost("/{id:guid}/approve", ApproveAsync).RequirePermission("workflow.task.act");
        approvals.MapPost("/{id:guid}/reject", RejectAsync).RequirePermission("workflow.task.act");
        approvals.MapPost("/{id:guid}/return", ReturnAsync).RequirePermission("workflow.task.act");
        approvals.MapPost("/{id:guid}/delegate", DelegateAsync).RequirePermission("workflow.task.act");
    }

    private static Task<List<WorkflowDefinitionResponse>> ListDefinitionsAsync(WorkflowService workflows, CancellationToken cancellationToken) =>
        workflows.ListDefinitionsAsync(cancellationToken);

    private static Task<WorkflowDefinitionResponse> CreateDefinitionAsync(
        WorkflowDefinitionRequest request,
        WorkflowService workflows,
        CancellationToken cancellationToken) =>
        workflows.CreateDefinitionAsync(request, cancellationToken);

    private static Task<WorkflowInstanceResponse> SubmitAsync(
        SubmitWorkflowRequest request,
        HttpContext httpContext,
        WorkflowService workflows,
        CancellationToken cancellationToken) =>
        workflows.SubmitAsync(request, Actor(httpContext).UserId, cancellationToken);

    private static Task<WorkflowInstanceResponse> GetInstanceAsync(
        Guid id,
        WorkflowService workflows,
        CancellationToken cancellationToken) =>
        workflows.GetInstanceAsync(id, cancellationToken);

    private static Task<List<WorkflowTaskResponse>> ListApprovalsAsync(
        string? assignee,
        HttpContext httpContext,
        WorkflowService workflows,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(assignee) && !string.Equals(assignee, "me", StringComparison.OrdinalIgnoreCase))
        {
            throw new Santechture.Shared.Errors.AppException(
                Santechture.Shared.Errors.ErrorCodes.ValidationFailed,
                400,
                "Validation failed",
                "Only assignee=me is supported.");
        }

        var actor = Actor(httpContext);
        return workflows.ListApprovalsAsync(actor.UserId, actor.Permissions, cancellationToken);
    }

    private static Task ApproveAsync(Guid id, ActOnTaskRequest? request, HttpContext httpContext, WorkflowService workflows, CancellationToken cancellationToken) =>
        ActAsync(id, "approve", request?.Reason, httpContext, workflows, cancellationToken);

    private static Task RejectAsync(Guid id, ActOnTaskRequest? request, HttpContext httpContext, WorkflowService workflows, CancellationToken cancellationToken) =>
        ActAsync(id, "reject", request?.Reason, httpContext, workflows, cancellationToken);

    private static Task ReturnAsync(Guid id, ActOnTaskRequest? request, HttpContext httpContext, WorkflowService workflows, CancellationToken cancellationToken) =>
        ActAsync(id, "return", request?.Reason, httpContext, workflows, cancellationToken);

    private static Task ActAsync(
        Guid id,
        string action,
        string? reason,
        HttpContext httpContext,
        WorkflowService workflows,
        CancellationToken cancellationToken)
    {
        var actor = Actor(httpContext);
        return workflows.ActAsync(id, action, actor.UserId, actor.Permissions, reason, cancellationToken);
    }

    private static Task DelegateAsync(
        Guid id,
        DelegateTaskRequest request,
        HttpContext httpContext,
        WorkflowService workflows,
        CancellationToken cancellationToken)
    {
        var actor = Actor(httpContext);
        return workflows.DelegateAsync(id, actor.UserId, actor.Permissions, request, cancellationToken);
    }

    private static (Guid UserId, List<string> Permissions) Actor(HttpContext context)
    {
        var userId = Guid.Parse(context.User.FindFirst("sub")!.Value);
        var permissions = context.User.FindAll(AppClaimTypes.Permission).Select(claim => claim.Value).ToList();
        return (userId, permissions);
    }
}
