using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Quality.Contracts;
using Santechture.Modules.Quality.Seeding;
using Santechture.Modules.Quality.Services;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Quality;

public sealed class QualityModule : IModule
{
    private static readonly string[] ReadPermissions =
    [
        "quality.master.manage",
        "quality.inspection.record",
        "quality.ncm.manage",
        "quality.analytics.read"
    ];

    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<QualityService>();
        services.AddScoped<ISeedContributor, QualitySeedContributor>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/quality").WithTags("Quality").RequireAuthorization();

        group.MapGet("/defect-codes", ListDefectCodesAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/defect-codes", CreateDefectCodeAsync).RequirePermission("quality.master.manage");

        group.MapGet("/sampling-plans", ListSamplingPlansAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/sampling-plans", CreateSamplingPlanAsync).RequirePermission("quality.master.manage");
        group.MapGet("/sampling-plans/sample-size", LookupSampleSizeAsync).RequireAnyPermission(ReadPermissions);

        group.MapGet("/templates", ListTemplatesAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/templates", CreateTemplateAsync).RequirePermission("quality.master.manage");

        group.MapGet("/inspections", ListInspectionsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/inspections", CreateInspectionAsync).RequirePermission("quality.inspection.record");
        group.MapPost("/inspections/{id:guid}/disposition", RecordDispositionAsync).RequirePermission("quality.inspection.record");

        group.MapGet("/ncm", ListNcmsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/ncm", CreateNcmAsync).RequirePermission("quality.ncm.manage");
        group.MapPost("/ncm/{id:guid}/capa", AddCapaAsync).RequirePermission("quality.ncm.manage");
        group.MapPost("/capa/{id:guid}/close", CloseCapaAsync).RequirePermission("quality.ncm.manage");

        group.MapGet("/pareto", GetParetoAsync).RequireAnyPermission(ReadPermissions);
        group.MapGet("/analytics", GetAnalyticsAsync).RequireAnyPermission(ReadPermissions);
    }

    private static Task<List<DefectCodeResponse>> ListDefectCodesAsync(QualityService quality, CancellationToken cancellationToken) =>
        quality.ListDefectCodesAsync(cancellationToken);

    private static Task<DefectCodeResponse> CreateDefectCodeAsync(CreateDefectCodeRequest request, QualityService quality, CancellationToken cancellationToken) =>
        quality.CreateDefectCodeAsync(request, cancellationToken);

    private static Task<List<SamplingPlanResponse>> ListSamplingPlansAsync(QualityService quality, CancellationToken cancellationToken) =>
        quality.ListSamplingPlansAsync(cancellationToken);

    private static Task<SamplingPlanResponse> CreateSamplingPlanAsync(CreateSamplingPlanRequest request, QualityService quality, CancellationToken cancellationToken) =>
        quality.CreateSamplingPlanAsync(request, cancellationToken);

    private static Task<SampleSizeResponse> LookupSampleSizeAsync(int lotSize, QualityService quality, CancellationToken cancellationToken) =>
        quality.LookupSampleSizeAsync(lotSize, cancellationToken);

    private static Task<List<InspectionTemplateResponse>> ListTemplatesAsync(QualityService quality, CancellationToken cancellationToken) =>
        quality.ListTemplatesAsync(cancellationToken);

    private static Task<InspectionTemplateResponse> CreateTemplateAsync(CreateInspectionTemplateRequest request, QualityService quality, CancellationToken cancellationToken) =>
        quality.CreateTemplateAsync(request, cancellationToken);

    private static Task<List<InspectionResponse>> ListInspectionsAsync(QualityService quality, CancellationToken cancellationToken) =>
        quality.ListInspectionsAsync(cancellationToken);

    private static Task<InspectionResponse> CreateInspectionAsync(
        CreateInspectionRequest request,
        HttpContext httpContext,
        QualityService quality,
        CancellationToken cancellationToken) =>
        quality.CreateInspectionAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<InspectionResponse> RecordDispositionAsync(
        Guid id,
        RecordDispositionRequest request,
        HttpContext httpContext,
        QualityService quality,
        CancellationToken cancellationToken) =>
        quality.RecordDispositionAsync(id, request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<NcmResponse>> ListNcmsAsync(QualityService quality, CancellationToken cancellationToken) =>
        quality.ListNcmsAsync(cancellationToken);

    private static Task<NcmResponse> CreateNcmAsync(
        CreateNcmRequest request,
        HttpContext httpContext,
        QualityService quality,
        CancellationToken cancellationToken) =>
        quality.CreateNcmAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<NcmResponse> AddCapaAsync(Guid id, CreateCapaRequest request, QualityService quality, CancellationToken cancellationToken) =>
        quality.AddCapaAsync(id, request, cancellationToken);

    private static Task<NcmResponse> CloseCapaAsync(Guid id, CloseCapaRequest request, QualityService quality, CancellationToken cancellationToken) =>
        quality.CloseCapaAsync(id, request, cancellationToken);

    private static Task<QualityParetoResponse> GetParetoAsync(DateTimeOffset? from, DateTimeOffset? to, QualityService quality, CancellationToken cancellationToken) =>
        quality.GetParetoAsync(from, to, cancellationToken);

    private static Task<QualityAnalyticsResponse> GetAnalyticsAsync(QualityService quality, CancellationToken cancellationToken) =>
        quality.GetAnalyticsAsync(cancellationToken);
}
