using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Inventory.Contracts;
using Santechture.Modules.Inventory.Seeding;
using Santechture.Modules.Inventory.Services;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Inventory;

public sealed class InventoryModule : IModule
{
    private static readonly string[] ItemReadPermissions = ["inventory.stock.read", "procurement.pr.create", "procurement.po.create", "procurement.invoice.capture", "inventory.master.manage", "production.bom.manage", "production.order.read", "production.order.manage", "maintenance.workorder.read", "maintenance.workorder.manage"];
    private static readonly string[] LocationReadPermissions = ["inventory.stock.read", "procurement.grn.post", "inventory.master.manage", "production.order.read", "production.order.manage", "maintenance.workorder.manage"];

    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<StockService>();
        services.AddScoped<InventoryService>();
        services.AddScoped<ISeedContributor, InventorySeedContributor>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/inventory").WithTags("Inventory").RequireAuthorization();

        group.MapGet("/items", ListItemsAsync).RequireAnyPermission(ItemReadPermissions);
        group.MapPost("/items", CreateItemAsync).RequirePermission("inventory.master.manage");
        group.MapGet("/locations", GetLocationsAsync).RequireAnyPermission(LocationReadPermissions);
        group.MapPost("/warehouses", CreateWarehouseAsync).RequirePermission("inventory.master.manage");
        group.MapPost("/stores", CreateStoreAsync).RequirePermission("inventory.master.manage");
        group.MapPost("/bins", CreateBinAsync).RequirePermission("inventory.master.manage");

        group.MapGet("/stock", GetStockAsync).RequirePermission("inventory.stock.read");
        group.MapGet("/ledger", GetLedgerAsync).RequirePermission("inventory.stock.read");
        group.MapPost("/issues", IssueAsync).RequirePermission("inventory.stock.issue");
        group.MapPost("/status-change", ChangeStatusAsync).RequirePermission("inventory.stock.issue");

        group.MapGet("/transfers", ListTransfersAsync).RequirePermission("inventory.stock.read");
        group.MapGet("/transfers/{id:guid}", GetTransferAsync).RequirePermission("inventory.stock.read");
        group.MapPost("/transfers", CreateTransferAsync).RequirePermission("inventory.transfer.create");
        group.MapPost("/transfers/{id:guid}/approve", ApproveTransferAsync).RequirePermission("inventory.transfer.approve");

        group.MapGet("/cycle-counts", ListCycleCountsAsync).RequirePermission("inventory.stock.read");
        group.MapPost("/cycle-counts", CreateCycleCountAsync).RequirePermission("inventory.count.manage");
        group.MapPost("/cycle-counts/{id:guid}/approve-adjustment", ApproveCycleCountAsync).RequirePermission("inventory.count.approve");

        group.MapGet("/alerts", GetAlertsAsync).RequirePermission("inventory.stock.read");
        group.MapGet("/replenishment", GetReplenishmentAsync).RequirePermission("inventory.stock.read");
    }

    private static Task<List<ItemResponse>> ListItemsAsync(InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.ListItemsAsync(cancellationToken);

    private static Task<ItemResponse> CreateItemAsync(CreateItemRequest request, InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.CreateItemAsync(request, cancellationToken);

    private static Task<List<WarehouseNode>> GetLocationsAsync(InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.GetLocationTreeAsync(cancellationToken);

    private static Task<WarehouseNode> CreateWarehouseAsync(CreateWarehouseRequest request, InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.CreateWarehouseAsync(request, cancellationToken);

    private static Task<StoreNode> CreateStoreAsync(CreateStoreRequest request, InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.CreateStoreAsync(request, cancellationToken);

    private static Task<BinNode> CreateBinAsync(CreateBinRequest request, InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.CreateBinAsync(request, cancellationToken);

    private static Task<List<StockOnHandRow>> GetStockAsync(Guid? itemId, Guid? storeId, string? status, InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.GetStockAsync(itemId, storeId, status, cancellationToken);

    private static Task<StockLedgerPage> GetLedgerAsync(
        Guid? itemId,
        Guid? storeId,
        Guid? batchId,
        string? sourceType,
        int? page,
        int? pageSize,
        InventoryService inventory,
        CancellationToken cancellationToken) =>
        inventory.GetLedgerAsync(itemId, storeId, batchId, sourceType, page, pageSize, cancellationToken);

    private static Task<IssueStockResponse> IssueAsync(IssueStockRequest request, HttpContext httpContext, StockService stock, CancellationToken cancellationToken) =>
        stock.IssueAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static async Task<NoContent> ChangeStatusAsync(ChangeStockStatusRequest request, HttpContext httpContext, StockService stock, CancellationToken cancellationToken)
    {
        await stock.ChangeStatusAsync(request, httpContext.User.GetUserId(), cancellationToken);
        return TypedResults.NoContent();
    }

    private static Task<List<TransferResponse>> ListTransfersAsync(InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.ListTransfersAsync(cancellationToken);

    private static Task<TransferResponse> GetTransferAsync(Guid id, InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.GetTransferAsync(id, cancellationToken);

    private static async Task<TransferResponse> CreateTransferAsync(
        CreateTransferRequest request,
        HttpContext httpContext,
        StockService stock,
        InventoryService inventory,
        CancellationToken cancellationToken)
    {
        var created = await stock.CreateTransferAsync(request, httpContext.User.GetUserId(), cancellationToken);
        return await inventory.GetTransferAsync(created.Id, cancellationToken);
    }

    private static async Task<TransferResponse> ApproveTransferAsync(
        Guid id,
        HttpContext httpContext,
        StockService stock,
        InventoryService inventory,
        CancellationToken cancellationToken)
    {
        var approved = await stock.ApproveTransferAsync(id, httpContext.User.GetUserId(), cancellationToken);
        return await inventory.GetTransferAsync(approved.Id, cancellationToken);
    }

    private static Task<List<CycleCountResponse>> ListCycleCountsAsync(InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.ListCycleCountsAsync(cancellationToken);

    private static async Task<List<CycleCountResponse>> CreateCycleCountAsync(
        CreateCycleCountRequest request,
        HttpContext httpContext,
        StockService stock,
        InventoryService inventory,
        CancellationToken cancellationToken)
    {
        await stock.CreateCycleCountAsync(request, httpContext.User.GetUserId(), cancellationToken);
        return await inventory.ListCycleCountsAsync(cancellationToken);
    }

    private static async Task<List<CycleCountResponse>> ApproveCycleCountAsync(
        Guid id,
        ApproveCycleCountAction? request,
        HttpContext httpContext,
        StockService stock,
        InventoryService inventory,
        CancellationToken cancellationToken)
    {
        await stock.ApproveCycleCountAsync(id, request?.Reason, httpContext.User.GetUserId(), cancellationToken);
        return await inventory.ListCycleCountsAsync(cancellationToken);
    }

    private static Task<List<InventoryAlertResponse>> GetAlertsAsync(string? type, InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.GetAlertsAsync(type, cancellationToken);

    private static Task<List<ReplenishmentSuggestion>> GetReplenishmentAsync(InventoryService inventory, CancellationToken cancellationToken) =>
        inventory.GetReplenishmentAsync(cancellationToken);
}
