using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Production.Contracts;
using Santechture.Modules.Production.Seeding;
using Santechture.Modules.Production.Services;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Production;

public sealed class ProductionModule : IModule
{
    private static readonly string[] ReadPermissions = ["production.order.read", "production.bom.manage", "production.order.manage"];

    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<BomService>();
        services.AddScoped<ProductionOrderService>();
        services.AddScoped<ISeedContributor, ProductionSeedContributor>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/production").WithTags("Production").RequireAuthorization();

        group.MapGet("/work-centres", ListWorkCentresAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/work-centres", CreateWorkCentreAsync).RequirePermission("production.bom.manage");

        group.MapGet("/boms", ListBomsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/boms", CreateBomAsync).RequirePermission("production.bom.manage");
        group.MapPost("/boms/{id:guid}/roll-up", RollUpAsync).RequirePermission("production.bom.manage");

        group.MapGet("/mrp", GetMrpAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/mrp/draft-pr", CreateMrpDraftPrAsync).RequirePermission("production.order.manage");

        group.MapGet("/orders", ListOrdersAsync).RequireAnyPermission(ReadPermissions);
        group.MapGet("/orders/{id:guid}", GetOrderAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/orders", CreateOrderAsync).RequirePermission("production.order.manage");
        group.MapPost("/orders/{id:guid}/release", ReleaseAsync).RequirePermission("production.order.manage");
        group.MapPost("/orders/{id:guid}/issue-materials", IssueMaterialsAsync).RequirePermission("production.order.manage");
        group.MapPost("/orders/{id:guid}/operations/{operationId:guid}/confirm", ConfirmOperationAsync).RequirePermission("production.order.manage");
        group.MapPost("/orders/{id:guid}/receive", ReceiveAsync).RequirePermission("production.order.manage");
        group.MapPost("/orders/{id:guid}/close", CloseAsync).RequirePermission("production.order.manage");
        group.MapGet("/orders/{id:guid}/variance", GetVarianceAsync).RequireAnyPermission(ReadPermissions);

        group.MapGet("/mes-postbacks", ListMesPostbacksAsync).RequireAnyPermission(ReadPermissions);
        group.MapGet("/oee", GetOeeAsync).RequireAnyPermission(ReadPermissions);

        endpoints.MapPost("/api/v1/mes/postback", MesPostbackAsync).WithTags("MES").AllowAnonymous().RequireRateLimiting("device");
    }

    private static Task<List<WorkCentreResponse>> ListWorkCentresAsync(BomService boms, CancellationToken cancellationToken) =>
        boms.ListWorkCentresAsync(cancellationToken);

    private static Task<WorkCentreResponse> CreateWorkCentreAsync(CreateWorkCentreRequest request, BomService boms, CancellationToken cancellationToken) =>
        boms.CreateWorkCentreAsync(request, cancellationToken);

    private static Task<List<BomResponse>> ListBomsAsync(BomService boms, CancellationToken cancellationToken) =>
        boms.ListBomsAsync(cancellationToken);

    private static Task<BomResponse> CreateBomAsync(CreateBomRequest request, BomService boms, CancellationToken cancellationToken) =>
        boms.CreateBomAsync(request, cancellationToken);

    private static Task<CostRollupResponse> RollUpAsync(Guid id, BomService boms, CancellationToken cancellationToken) =>
        boms.RollUpAsync(id, cancellationToken);

    private static Task<MrpResponse> GetMrpAsync(Guid bomId, decimal quantity, int? horizonDays, BomService boms, CancellationToken cancellationToken) =>
        boms.GetMrpAsync(bomId, quantity, horizonDays ?? 30, cancellationToken);

    private static Task<Santechture.Modules.Procurement.Contracts.PurchaseRequestResponse> CreateMrpDraftPrAsync(
        CreateMrpDraftPrRequest request,
        HttpContext httpContext,
        BomService boms,
        CancellationToken cancellationToken) =>
        boms.CreateMrpDraftPrAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<ProductionOrderResponse>> ListOrdersAsync(ProductionOrderService orders, CancellationToken cancellationToken) =>
        orders.ListOrdersAsync(cancellationToken);

    private static Task<ProductionOrderResponse> GetOrderAsync(Guid id, ProductionOrderService orders, CancellationToken cancellationToken) =>
        orders.GetOrderAsync(id, cancellationToken);

    private static Task<ProductionOrderResponse> CreateOrderAsync(
        CreateProductionOrderRequest request,
        HttpContext httpContext,
        ProductionOrderService orders,
        CancellationToken cancellationToken) =>
        orders.CreateAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<ProductionOrderResponse> ReleaseAsync(Guid id, HttpContext httpContext, ProductionOrderService orders, CancellationToken cancellationToken) =>
        orders.ReleaseAsync(id, httpContext.User.GetUserId(), cancellationToken);

    private static Task<ProductionOrderResponse> IssueMaterialsAsync(Guid id, HttpContext httpContext, ProductionOrderService orders, CancellationToken cancellationToken) =>
        orders.IssueMaterialsAsync(id, httpContext.User.GetUserId(), cancellationToken);

    private static Task<ProductionOrderResponse> ConfirmOperationAsync(
        Guid id,
        Guid operationId,
        ConfirmOperationRequest? request,
        HttpContext httpContext,
        ProductionOrderService orders,
        CancellationToken cancellationToken) =>
        orders.ConfirmOperationAsync(id, operationId, request ?? new ConfirmOperationRequest(null), httpContext.User.GetUserId(), cancellationToken);

    private static Task<ProductionOrderResponse> ReceiveAsync(
        Guid id,
        ReceiveProductionOrderRequest request,
        HttpContext httpContext,
        ProductionOrderService orders,
        CancellationToken cancellationToken) =>
        orders.ReceiveAsync(id, request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<ProductionOrderResponse> CloseAsync(Guid id, ProductionOrderService orders, CancellationToken cancellationToken) =>
        orders.CloseAsync(id, cancellationToken);

    private static Task<ProductionVarianceResponse> GetVarianceAsync(Guid id, ProductionOrderService orders, CancellationToken cancellationToken) =>
        orders.GetVarianceAsync(id, cancellationToken);

    private static Task<MesPostbackResponse> MesPostbackAsync(
        MesPostbackRequest request,
        HttpContext httpContext,
        ProductionOrderService orders,
        CancellationToken cancellationToken) =>
        orders.RecordMesPostbackAsync(request, httpContext.Request.Headers["X-Api-Key"].ToString(), cancellationToken);

    private static Task<List<MesPostbackResponse>> ListMesPostbacksAsync(ProductionOrderService orders, CancellationToken cancellationToken) =>
        orders.ListMesPostbacksAsync(cancellationToken);

    private static Task<List<OeeRowResponse>> GetOeeAsync(ProductionOrderService orders, CancellationToken cancellationToken) =>
        orders.GetOeeAsync(cancellationToken);
}
