using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Iam.Security;
using Santechture.Modules.Iam.Services;
using Santechture.Modules.Trace.Contracts;
using Santechture.Modules.Trace.Seeding;
using Santechture.Modules.Trace.Services;
using Santechture.Shared.Errors;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Trace;

public sealed class TraceModule : IModule
{
    private static readonly string[] ReadPermissions =
    [
        "trace.master.manage",
        "trace.receipt.post",
        "trace.label.print",
        "trace.unit.read",
        "trace.tower.read",
        "trace.override.request",
        "trace.hold.release",
        "trace.decommission.approve"
    ];

    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<TraceService>();
        services.AddScoped<ISeedContributor, TraceSeedContributor>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/trace").WithTags("Trace").RequireAuthorization();

        group.MapGet("/routes", ListRoutesAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/routes", CreateRouteAsync).RequirePermission("trace.master.manage");
        group.MapGet("/product-routes", ListProductRoutesAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/product-routes", SetProductRouteAsync).RequirePermission("trace.master.manage");
        group.MapGet("/serial-patterns", ListSerialPatternsAsync).RequireAnyPermission(ReadPermissions);

        group.MapGet("/units", ListUnitsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/units", CreateUnitAsync).RequireAnyPermission("trace.master.manage", "trace.receipt.post");
        group.MapGet("/units/{serial}", GetUnitAsync).RequireAnyPermission(ReadPermissions);

        group.MapPost("/receipts", ReceiveCartonAsync).RequirePermission("trace.receipt.post");
        group.MapPost("/labels", PrintLabelsAsync).RequirePermission("trace.label.print");

        group.MapGet("/holds", ListHoldsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/holds", CreateHoldAsync).RequireAnyPermission("trace.master.manage", "trace.hold.release");
        group.MapPost("/holds/{id:guid}/release", ReleaseHoldAsync).RequirePermission("trace.hold.release");

        group.MapGet("/exceptions", ListExceptionsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/exceptions/{id:guid}/resolve", ResolveExceptionAsync).RequireAnyPermission("trace.master.manage", "trace.override.request");

        group.MapPost("/overrides", RequestOverrideAsync).RequirePermission("trace.override.request").RequireStepUp();
        group.MapPost("/overrides/{id:guid}/approve", ApproveOverrideAsync).RequirePermission("trace.override.request");

        group.MapGet("/control-tower", GetControlTowerAsync).RequireAnyPermission("trace.tower.read");
        group.MapGet("/reconciliation", GetReconciliationAsync).RequireAnyPermission("trace.tower.read");

        group.MapGet("/decommission-records", ListDecommissionRecordsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/decommission-records", DecommissionAsync).RequirePermission("trace.decommission.approve");

        var scans = endpoints.MapGroup("/api/v1/trace/scans").WithTags("Trace");
        scans.MapPost("", ScanAsync).RequireRateLimiting("scans");
        scans.MapPost("/batch", BatchScanAsync).RequireRateLimiting("scans");
    }

    private static Task<List<TraceRouteResponse>> ListRoutesAsync(TraceService trace, CancellationToken cancellationToken) =>
        trace.ListRoutesAsync(cancellationToken);

    private static Task<TraceRouteResponse> CreateRouteAsync(CreateRouteRequest request, TraceService trace, CancellationToken cancellationToken) =>
        trace.CreateRouteAsync(request, cancellationToken);

    private static Task<List<ProductRouteResponse>> ListProductRoutesAsync(TraceService trace, CancellationToken cancellationToken) =>
        trace.ListProductRoutesAsync(cancellationToken);

    private static Task<ProductRouteResponse> SetProductRouteAsync(SetProductRouteRequest request, TraceService trace, CancellationToken cancellationToken) =>
        trace.SetProductRouteAsync(request, cancellationToken);

    private static Task<List<SerialPatternResponse>> ListSerialPatternsAsync(TraceService trace, CancellationToken cancellationToken) =>
        trace.ListSerialPatternsAsync(cancellationToken);

    private static Task<List<TraceUnitSummary>> ListUnitsAsync(
        string? query,
        string? unitType,
        string? stageCode,
        string? status,
        TraceService trace,
        CancellationToken cancellationToken) =>
        trace.ListUnitsAsync(query, unitType, stageCode, status, cancellationToken);

    private static Task<TraceUnitDetailResponse> GetUnitAsync(string serial, int? year, TraceService trace, CancellationToken cancellationToken) =>
        trace.GetUnitAsync(serial, year, cancellationToken);

    private static Task<TraceUnitSummary> CreateUnitAsync(
        CreateUnitRequest request,
        HttpContext httpContext,
        TraceService trace,
        CancellationToken cancellationToken) =>
        trace.CreateUnitAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<ReceiptResponse> ReceiveCartonAsync(ReceiveSupplierCartonRequest request, TraceService trace, CancellationToken cancellationToken) =>
        trace.ReceiveSupplierCartonAsync(request, cancellationToken);

    private static Task<List<LabelResponse>> PrintLabelsAsync(
        PrintLabelsRequest request,
        HttpContext httpContext,
        TraceService trace,
        CancellationToken cancellationToken) =>
        trace.PrintLabelsAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<HoldResponse>> ListHoldsAsync(string? status, TraceService trace, CancellationToken cancellationToken) =>
        trace.ListHoldsAsync(status, cancellationToken);

    private static Task<HoldResponse> CreateHoldAsync(
        CreateHoldRequest request,
        HttpContext httpContext,
        TraceService trace,
        CancellationToken cancellationToken) =>
        trace.CreateHoldAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<HoldResponse> ReleaseHoldAsync(
        Guid id,
        ReleaseHoldRequest request,
        HttpContext httpContext,
        TraceService trace,
        CancellationToken cancellationToken) =>
        trace.ReleaseHoldAsync(id, request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<TraceExceptionResponse>> ListExceptionsAsync(string? status, TraceService trace, CancellationToken cancellationToken) =>
        trace.ListExceptionsAsync(status, cancellationToken);

    private static Task<TraceExceptionResponse> ResolveExceptionAsync(
        Guid id,
        ResolveExceptionRequest request,
        HttpContext httpContext,
        TraceService trace,
        CancellationToken cancellationToken) =>
        trace.ResolveExceptionAsync(id, request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<OverrideResponse> RequestOverrideAsync(
        OverrideRequest request,
        HttpContext httpContext,
        TraceService trace,
        CancellationToken cancellationToken) =>
        trace.RequestOverrideAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<ControlTowerResponse> GetControlTowerAsync(string? routeCode, TraceService trace, CancellationToken cancellationToken) =>
        trace.GetControlTowerAsync(routeCode, cancellationToken);

    private static Task<ReconciliationResponse> GetReconciliationAsync(string? routeCode, TraceService trace, CancellationToken cancellationToken) =>
        trace.GetReconciliationAsync(routeCode, cancellationToken);

    private static Task<List<DecommissionRecordResponse>> ListDecommissionRecordsAsync(TraceService trace, CancellationToken cancellationToken) =>
        trace.ListDecommissionRecordsAsync(cancellationToken);

    private static Task<OverrideResponse> ApproveOverrideAsync(
        Guid id,
        HttpContext httpContext,
        TraceService trace,
        CancellationToken cancellationToken) =>
        trace.ApproveOverrideAsync(id, httpContext.User.GetUserId(), httpContext.User.FindFirst(IamClaims.Email)?.Value, cancellationToken);

    private static Task<DecommissionRecordResponse> DecommissionAsync(
        CreateDecommissionRequest request,
        HttpContext httpContext,
        TraceService trace,
        CancellationToken cancellationToken) =>
        trace.DecommissionAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static async Task<ScanResponse> ScanAsync(
        HttpContext httpContext,
        ScanRequest request,
        TraceService trace,
        ApiKeyService apiKeys,
        CancellationToken cancellationToken)
    {
        var (deviceId, operatorId, apiKeyMode) = await AuthenticateScanAsync(httpContext, apiKeys, cancellationToken);
        var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].ToString();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw AppException.Validation("Idempotency-Key header is required for scan requests.");
        }

        return await trace.ScanAsync(request, idempotencyKey, deviceId, operatorId, apiKeyMode, cancellationToken);
    }

    private static async Task<BatchScanResponse> BatchScanAsync(
        HttpContext httpContext,
        BatchScanRequest request,
        TraceService trace,
        ApiKeyService apiKeys,
        CancellationToken cancellationToken)
    {
        var (deviceId, operatorId, apiKeyMode) = await AuthenticateScanAsync(httpContext, apiKeys, cancellationToken);
        var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].ToString();
        return await trace.BatchScanAsync(request, idempotencyKey, deviceId, operatorId, apiKeyMode, cancellationToken);
    }

    private static async Task<(string DeviceId, Guid? OperatorId, bool ApiKeyMode)> AuthenticateScanAsync(
        HttpContext httpContext,
        ApiKeyService apiKeys,
        CancellationToken cancellationToken)
    {
        var apiKey = httpContext.Request.Headers["X-Api-Key"].ToString();
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            var entity = await apiKeys.RequireScopeAsync(apiKey, "trace.scan.write", cancellationToken);
            return ($"apikey:{entity.Name}", null, true);
        }

        if (httpContext.User.Identity?.IsAuthenticated == true)
        {
            if (!httpContext.User.TryGetUserId(out var userId) || !httpContext.User.HasClaim(AppClaimTypes.Permission, "trace.scan.write"))
            {
                throw new AppException(ErrorCodes.Forbidden, StatusCodes.Status403Forbidden, "Forbidden", "Missing permission 'trace.scan.write'.");
            }

            return ($"user:{userId}", userId, false);
        }

        throw new AppException(
            ErrorCodes.ApiKeyInvalid,
            StatusCodes.Status401Unauthorized,
            "Unauthorized",
            "Provide a device X-Api-Key with scope trace.scan.write or sign in with trace.scan.write.");
    }
}
