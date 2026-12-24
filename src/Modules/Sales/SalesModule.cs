using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Sales.Contracts;
using Santechture.Modules.Sales.Seeding;
using Santechture.Modules.Sales.Services;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Sales;

public sealed class SalesModule : IModule
{
    private static readonly string[] ReadPermissions =
    [
        "sales.customer.manage", "sales.quotation.manage", "sales.order.manage", "sales.credit.release",
        "sales.delivery.manage", "sales.invoice.manage", "sales.receipt.manage", "sales.complaint.manage",
        "finance.gl.read", "reporting.read"
    ];

    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<SalesService>();
        services.AddScoped<ISeedContributor, SalesSeedContributor>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/sales").WithTags("Sales").RequireAuthorization();

        group.MapGet("/customers", ListCustomersAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/customers", CreateCustomerAsync).RequirePermission("sales.customer.manage");
        group.MapGet("/customers/{customerId:guid}/exposure", GetCustomerExposureAsync).RequireAnyPermission(ReadPermissions);
        group.MapGet("/customers/{customerId:guid}/statement", GetCustomerStatementAsync).RequireAnyPermission(ReadPermissions);

        group.MapGet("/price-lists", ListPriceListAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/price-lists", UpsertPriceListAsync).RequirePermission("sales.customer.manage");

        group.MapGet("/quotations", ListQuotationsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/quotations", CreateQuotationAsync).RequirePermission("sales.quotation.manage");
        group.MapPost("/quotations/{id:guid}/convert", ConvertQuotationAsync).RequirePermission("sales.quotation.manage");

        group.MapGet("/orders", ListOrdersAsync).RequireAnyPermission(ReadPermissions);
        group.MapGet("/orders/{id:guid}", GetOrderAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/orders/{id:guid}/release-credit", ReleaseCreditAsync).RequirePermission("sales.credit.release");

        group.MapGet("/deliveries", ListDeliveriesAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/deliveries", CreateDeliveryAsync).RequireAnyPermission("sales.order.manage", "sales.delivery.manage");

        group.MapGet("/invoices", ListInvoicesAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/invoices", CreateInvoiceAsync).RequirePermission("sales.invoice.manage");

        group.MapGet("/receipts", ListReceiptsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/receipts", CreateReceiptAsync).RequirePermission("sales.receipt.manage");
        group.MapGet("/ar-ageing", GetArAgeingAsync).RequireAnyPermission(ReadPermissions);

        group.MapGet("/complaints", ListComplaintsAsync).RequireAnyPermission(ReadPermissions);
        group.MapPost("/complaints", CreateComplaintAsync).RequirePermission("sales.complaint.manage");
        group.MapPost("/complaints/{id:guid}/resolve", ResolveComplaintAsync).RequirePermission("sales.complaint.manage");
    }

    private static Task<List<CustomerResponse>> ListCustomersAsync(SalesService sales, CancellationToken cancellationToken) =>
        sales.ListCustomersAsync(cancellationToken);

    private static Task<CustomerResponse> CreateCustomerAsync(CreateCustomerRequest request, SalesService sales, CancellationToken cancellationToken) =>
        sales.CreateCustomerAsync(request, cancellationToken);

    private static Task<CustomerExposureResponse> GetCustomerExposureAsync(Guid customerId, SalesService sales, CancellationToken cancellationToken) =>
        sales.GetCustomerExposureAsync(customerId, cancellationToken);

    private static Task<CustomerStatementResponse> GetCustomerStatementAsync(Guid customerId, SalesService sales, CancellationToken cancellationToken) =>
        sales.GetCustomerStatementAsync(customerId, cancellationToken);

    private static Task<List<PriceListResponse>> ListPriceListAsync(Guid? customerId, SalesService sales, CancellationToken cancellationToken) =>
        sales.ListPriceListAsync(customerId, cancellationToken);

    private static Task<PriceListResponse> UpsertPriceListAsync(UpsertPriceListRequest request, SalesService sales, CancellationToken cancellationToken) =>
        sales.UpsertPriceListAsync(request, cancellationToken);

    private static Task<List<QuotationResponse>> ListQuotationsAsync(SalesService sales, CancellationToken cancellationToken) =>
        sales.ListQuotationsAsync(cancellationToken);

    private static Task<QuotationResponse> CreateQuotationAsync(CreateQuotationRequest request, SalesService sales, CancellationToken cancellationToken) =>
        sales.CreateQuotationAsync(request, cancellationToken);

    private static Task<SalesOrderResponse> ConvertQuotationAsync(Guid id, ConvertQuotationRequest? request, SalesService sales, CancellationToken cancellationToken) =>
        sales.ConvertQuotationAsync(id, request, cancellationToken);

    private static Task<List<SalesOrderResponse>> ListOrdersAsync(string? status, SalesService sales, CancellationToken cancellationToken) =>
        sales.ListOrdersAsync(status, cancellationToken);

    private static Task<SalesOrderResponse> GetOrderAsync(Guid id, SalesService sales, CancellationToken cancellationToken) =>
        sales.GetOrderAsync(id, cancellationToken);

    private static Task<SalesOrderResponse> ReleaseCreditAsync(
        Guid id,
        ReleaseCreditRequest? request,
        HttpContext httpContext,
        SalesService sales,
        CancellationToken cancellationToken) =>
        sales.ReleaseCreditAsync(id, request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<DeliveryNoteResponse>> ListDeliveriesAsync(SalesService sales, CancellationToken cancellationToken) =>
        sales.ListDeliveriesAsync(cancellationToken);

    private static Task<DeliveryNoteResponse> CreateDeliveryAsync(
        CreateDeliveryRequest request,
        HttpContext httpContext,
        SalesService sales,
        CancellationToken cancellationToken) =>
        sales.CreateDeliveryAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<SalesInvoiceResponse>> ListInvoicesAsync(SalesService sales, CancellationToken cancellationToken) =>
        sales.ListInvoicesAsync(cancellationToken);

    private static Task<SalesInvoiceResponse> CreateInvoiceAsync(
        CreateSalesInvoiceRequest request,
        SalesService sales,
        CancellationToken cancellationToken) =>
        sales.CreateInvoiceAsync(request, cancellationToken);

    private static Task<List<CustomerReceiptResponse>> ListReceiptsAsync(SalesService sales, CancellationToken cancellationToken) =>
        sales.ListReceiptsAsync(cancellationToken);

    private static Task<CustomerReceiptResponse> CreateReceiptAsync(
        CreateReceiptRequest request,
        HttpContext httpContext,
        SalesService sales,
        CancellationToken cancellationToken) =>
        sales.CreateReceiptAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<ArAgeingResponse> GetArAgeingAsync(SalesService sales, CancellationToken cancellationToken) =>
        sales.GetArAgeingAsync(cancellationToken);

    private static Task<List<ComplaintResponse>> ListComplaintsAsync(SalesService sales, CancellationToken cancellationToken) =>
        sales.ListComplaintsAsync(cancellationToken);

    private static Task<ComplaintResponse> CreateComplaintAsync(
        CreateComplaintRequest request,
        HttpContext httpContext,
        SalesService sales,
        CancellationToken cancellationToken) =>
        sales.CreateComplaintAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<ComplaintResponse> ResolveComplaintAsync(
        Guid id,
        ResolveComplaintRequest request,
        SalesService sales,
        CancellationToken cancellationToken) =>
        sales.ResolveComplaintAsync(id, request, cancellationToken);
}
