using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Maintenance.Contracts;
using Santechture.Modules.Maintenance.Seeding;
using Santechture.Modules.Maintenance.Services;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Maintenance;

public sealed class MaintenanceModule : IModule
{
    private static readonly string[] ReadPermissions = ["maintenance.workorder.read", "maintenance.workorder.manage", "maintenance.asset.manage"];

    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<MaintenanceService>();
        services.AddScoped<ISeedContributor, MaintenanceSeedContributor>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/maintenance").WithTags("Maintenance").RequireAuthorization();

        group.MapGet("/assets", ListAssetsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/assets", CreateAssetAsync).RequirePermission("maintenance.asset.manage");
        group.MapPatch("/assets/{id:guid}", UpdateAssetAsync).RequirePermission("maintenance.asset.manage");

        group.MapGet("/work-orders", ListWorkOrdersAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/work-orders", CreateWorkOrderAsync).RequirePermission("maintenance.workorder.manage");
        group.MapPost("/work-orders/{id:guid}/start", StartWorkOrderAsync).RequirePermission("maintenance.workorder.manage");
        group.MapPost("/work-orders/{id:guid}/parts", IssuePartAsync).RequirePermission("maintenance.workorder.manage");
        group.MapPost("/work-orders/{id:guid}/complete", CompleteWorkOrderAsync).RequirePermission("maintenance.workorder.manage");
        group.MapPost("/work-orders/{id:guid}/close", CloseWorkOrderAsync).RequirePermission("maintenance.workorder.manage");

        group.MapGet("/preventive-schedules", ListSchedulesAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/preventive-schedules", CreateScheduleAsync).RequirePermission("maintenance.asset.manage");
        group.MapPost("/preventive/run", RunPreventiveAsync).RequirePermission("maintenance.workorder.manage");

        group.MapGet("/reliability", GetReliabilityAsync).RequireAnyPermission(ReadPermissions);
        group.MapGet("/sensor-readings", ListSensorReadingsAsync).RequireAnyPermission(ReadPermissions);

        endpoints.MapPost("/api/v1/maintenance/sensor-readings", RecordSensorReadingAsync).WithTags("Maintenance").AllowAnonymous().RequireRateLimiting("device");
    }

    private static Task<List<AssetResponse>> ListAssetsAsync(MaintenanceService maintenance, CancellationToken cancellationToken) =>
        maintenance.ListAssetsAsync(cancellationToken);

    private static Task<AssetResponse> CreateAssetAsync(CreateAssetRequest request, MaintenanceService maintenance, CancellationToken cancellationToken) =>
        maintenance.CreateAssetAsync(request, cancellationToken);

    private static Task<AssetResponse> UpdateAssetAsync(Guid id, UpdateAssetRequest request, MaintenanceService maintenance, CancellationToken cancellationToken) =>
        maintenance.UpdateAssetAsync(id, request, cancellationToken);

    private static Task<List<MaintenanceWorkOrderResponse>> ListWorkOrdersAsync(MaintenanceService maintenance, CancellationToken cancellationToken) =>
        maintenance.ListWorkOrdersAsync(cancellationToken);

    private static Task<MaintenanceWorkOrderResponse> CreateWorkOrderAsync(
        CreateWorkOrderRequest request,
        HttpContext httpContext,
        MaintenanceService maintenance,
        CancellationToken cancellationToken) =>
        maintenance.CreateWorkOrderAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<MaintenanceWorkOrderResponse> StartWorkOrderAsync(Guid id, MaintenanceService maintenance, CancellationToken cancellationToken) =>
        maintenance.StartWorkOrderAsync(id, cancellationToken);

    private static Task<MaintenanceWorkOrderResponse> IssuePartAsync(
        Guid id,
        IssuePartRequest request,
        HttpContext httpContext,
        MaintenanceService maintenance,
        CancellationToken cancellationToken) =>
        maintenance.IssuePartAsync(id, request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<MaintenanceWorkOrderResponse> CompleteWorkOrderAsync(
        Guid id,
        CompleteWorkOrderRequest? request,
        MaintenanceService maintenance,
        CancellationToken cancellationToken) =>
        maintenance.CompleteWorkOrderAsync(id, request ?? new CompleteWorkOrderRequest(null, null, null, null, null, null), cancellationToken);

    private static Task<MaintenanceWorkOrderResponse> CloseWorkOrderAsync(Guid id, MaintenanceService maintenance, CancellationToken cancellationToken) =>
        maintenance.CloseWorkOrderAsync(id, cancellationToken);

    private static Task<List<PreventiveScheduleResponse>> ListSchedulesAsync(MaintenanceService maintenance, CancellationToken cancellationToken) =>
        maintenance.ListSchedulesAsync(cancellationToken);

    private static Task<PreventiveScheduleResponse> CreateScheduleAsync(
        CreatePreventiveScheduleRequest request,
        MaintenanceService maintenance,
        CancellationToken cancellationToken) =>
        maintenance.CreateScheduleAsync(request, cancellationToken);

    private static Task<RunPreventiveResponse> RunPreventiveAsync(
        HttpContext httpContext,
        MaintenanceService maintenance,
        CancellationToken cancellationToken) =>
        maintenance.RunPreventiveAsync(httpContext.User.GetUserId(), cancellationToken);

    private static Task<ReliabilityResponse> GetReliabilityAsync(MaintenanceService maintenance, CancellationToken cancellationToken) =>
        maintenance.GetReliabilityAsync(cancellationToken);

    private static Task<SensorReadingResponse> RecordSensorReadingAsync(
        SensorReadingRequest request,
        HttpContext httpContext,
        MaintenanceService maintenance,
        CancellationToken cancellationToken) =>
        maintenance.RecordSensorReadingAsync(request, httpContext.Request.Headers["X-Api-Key"].ToString(), cancellationToken);

    private static Task<List<SensorReadingResponse>> ListSensorReadingsAsync(MaintenanceService maintenance, CancellationToken cancellationToken) =>
        maintenance.ListSensorReadingsAsync(cancellationToken);
}
