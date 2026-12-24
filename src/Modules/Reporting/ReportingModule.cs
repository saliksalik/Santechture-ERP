using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Maintenance.Contracts;
using Santechture.Modules.Quality.Contracts;
using Santechture.Modules.Reporting.Contracts;
using Santechture.Modules.Reporting.Services;
using Santechture.Modules.Sales.Contracts;
using Santechture.Modules.Trace.Contracts;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;

namespace Santechture.Modules.Reporting;

public sealed class ReportingModule : IModule
{
    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<ReportingService>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/reporting").WithTags("Reporting").RequireAuthorization();

        group.MapGet("/executive", GetExecutiveAsync).RequirePermission("reporting.read");
        group.MapPost("/refresh", RefreshAsync).RequirePermission("reporting.refresh");
        group.MapGet("/procurement", GetProcurementAsync).RequirePermission("reporting.read");
        group.MapGet("/inventory", GetInventoryAsync).RequirePermission("reporting.read");
        group.MapGet("/production", GetProductionAsync).RequirePermission("reporting.read");
        group.MapGet("/maintenance", GetMaintenanceAsync).RequirePermission("reporting.read");
        group.MapGet("/quality", GetQualityAsync).RequirePermission("reporting.read");
        group.MapGet("/trace", GetTraceAsync).RequirePermission("reporting.read");
        group.MapGet("/ar-ageing", GetArAgeingAsync).RequirePermission("reporting.read");
    }

    private static Task<ExecutiveDashboardResponse> GetExecutiveAsync(ReportingService reporting, CancellationToken cancellationToken) =>
        reporting.GetExecutiveAsync(cancellationToken);

    private static Task<ExecutiveDashboardResponse> RefreshAsync(ReportingService reporting, CancellationToken cancellationToken) =>
        reporting.RefreshAsync(cancellationToken);

    private static Task<ProcurementReportResponse> GetProcurementAsync(ReportingService reporting, CancellationToken cancellationToken) =>
        reporting.GetProcurementReportAsync(cancellationToken);

    private static Task<InventoryReportResponse> GetInventoryAsync(ReportingService reporting, CancellationToken cancellationToken) =>
        reporting.GetInventoryReportAsync(cancellationToken);

    private static Task<ProductionReportResponse> GetProductionAsync(ReportingService reporting, CancellationToken cancellationToken) =>
        reporting.GetProductionReportAsync(cancellationToken);

    private static Task<ReliabilityResponse> GetMaintenanceAsync(ReportingService reporting, CancellationToken cancellationToken) =>
        reporting.GetMaintenanceReportAsync(cancellationToken);

    private static Task<QualityAnalyticsResponse> GetQualityAsync(ReportingService reporting, CancellationToken cancellationToken) =>
        reporting.GetQualityReportAsync(cancellationToken);

    private static Task<ControlTowerResponse> GetTraceAsync(ReportingService reporting, CancellationToken cancellationToken) =>
        reporting.GetTraceReportAsync(cancellationToken);

    private static Task<ArAgeingResponse> GetArAgeingAsync(ReportingService reporting, CancellationToken cancellationToken) =>
        reporting.GetArAgeingReportAsync(cancellationToken);
}
