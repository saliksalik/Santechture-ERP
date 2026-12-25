using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Seeding;
using Santechture.Modules.Procurement.Services;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Procurement;

public sealed class ProcurementModule : IModule
{
    private static readonly string[] VendorReadPermissions = ["procurement.vendor.read", "procurement.po.create", "procurement.grn.post", "procurement.invoice.capture", "finance.payment.propose"];
    private static readonly string[] RequisitionReadPermissions = ["procurement.pr.create", "procurement.po.create", "finance.gl.read"];
    private static readonly string[] OrderReadPermissions = ["procurement.po.create", "procurement.grn.post", "procurement.invoice.capture", "finance.gl.read"];
    private static readonly string[] ReturnReadPermissions = ["procurement.grn.post", "procurement.po.create", "finance.gl.read"];
    private static readonly string[] InvoiceReadPermissions = ["procurement.invoice.capture", "procurement.invoice.release", "finance.payment.propose", "finance.gl.read"];
    private static readonly string[] PaymentReadPermissions = ["finance.payment.propose", "finance.payment.approve", "finance.gl.read"];
    private static readonly string[] LandedCostReadPermissions = ["procurement.po.create", "procurement.grn.post", "inventory.stock.read", "finance.gl.read"];

    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<VendorService>();
        services.AddScoped<BudgetGuard>();
        services.AddScoped<RequisitionService>();
        services.AddScoped<PurchaseOrderService>();
        services.AddScoped<GoodsReceiptService>();
        services.AddScoped<ThreeWayMatchService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<LandedCostService>();
        services.AddScoped<IApSubledgerProvider, ProcurementApSubledgerProvider>();
        services.AddScoped<ISeedContributor, ProcurementSeedContributor>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/procurement").WithTags("Procurement").RequireAuthorization();

        group.MapGet("/vendors", ListVendorsAsync).RequireAnyPermission(VendorReadPermissions);
        group.MapPost("/vendors", CreateVendorAsync).RequirePermission("procurement.vendor.manage");
        group.MapPost("/vendors/{id:guid}/blacklist", BlacklistVendorAsync).RequirePermission("procurement.vendor.manage");

        group.MapGet("/purchase-requests", ListRequestsAsync).RequireAnyPermission(RequisitionReadPermissions);
        group.MapPost("/purchase-requests", CreateRequestAsync).RequirePermission("procurement.pr.create");
        group.MapPost("/purchase-requests/{id:guid}/submit", SubmitRequestAsync).RequirePermission("procurement.pr.create");
        group.MapPost("/purchase-requests/{id:guid}/attachment", AttachRequestAsync).RequirePermission("procurement.pr.create");
        group.MapPost("/purchase-requests/{id:guid}/cancel", CancelRequestAsync).RequirePermission("procurement.pr.create");
        group.MapPost("/purchase-requests/from-replenishment", CreateRequestFromReplenishmentAsync).RequirePermission("procurement.pr.create");
        group.MapGet("/budget-availability", GetBudgetAvailabilityAsync)
            .RequireAnyPermission(RequisitionReadPermissions);

        group.MapGet("/purchase-orders", ListOrdersAsync)
            .RequireAnyPermission(OrderReadPermissions);
        group.MapGet("/purchase-orders/{id:guid}", GetOrderAsync)
            .RequireAnyPermission(OrderReadPermissions);
        group.MapPost("/purchase-orders", CreateOrderAsync).RequirePermission("procurement.po.create");
        group.MapPost("/purchase-orders/{id:guid}/submit", SubmitOrderAsync).RequirePermission("procurement.po.create");
        group.MapPost("/purchase-orders/{id:guid}/cancel", CancelOrderAsync).RequirePermission("procurement.po.create");
        group.MapPost("/purchase-orders/{id:guid}/close", CloseOrderAsync).RequirePermission("procurement.po.create");
        group.MapGet("/purchase-orders/{id:guid}/pre-audit", GetOrderPreAuditAsync).RequireAnyPermission("procurement.po.create", "procurement.po.confirm");
        group.MapPost("/purchase-orders/{id:guid}/confirm", ConfirmOrderAsync).RequirePermission("procurement.po.confirm");

        group.MapGet("/goods-receipts", ListReceiptsAsync).RequireAnyPermission(OrderReadPermissions);
        group.MapPost("/goods-receipts", PostReceiptAsync).RequirePermission("procurement.grn.post");
        group.MapGet("/goods-returns", ListReturnsAsync).RequireAnyPermission(ReturnReadPermissions);
        group.MapPost("/goods-returns", ReturnGoodsAsync).RequirePermission("procurement.grn.post");

        group.MapGet("/vendor-invoices", ListInvoicesAsync)
            .RequireAnyPermission(InvoiceReadPermissions);
        group.MapGet("/vendor-invoices/{id:guid}", GetInvoiceAsync)
            .RequireAnyPermission(InvoiceReadPermissions);
        group.MapPost("/vendor-invoices", CaptureInvoiceAsync).RequirePermission("procurement.invoice.capture");
        group.MapPost("/vendor-invoices/{id:guid}/release", ReleaseInvoiceAsync).RequirePermission("procurement.invoice.release");

        group.MapGet("/payment-proposals", ListProposalsAsync)
            .RequireAnyPermission(PaymentReadPermissions);
        group.MapPost("/payment-proposals", CreateProposalAsync).RequirePermission("finance.payment.propose");
        group.MapPost("/payment-proposals/{id:guid}/submit", SubmitProposalAsync).RequirePermission("finance.payment.propose");
        group.MapPost("/payment-proposals/{id:guid}/pay", PayProposalAsync).RequirePermission("finance.payment.approve");
        group.MapGet("/payments", ListPaymentsAsync)
            .RequireAnyPermission(PaymentReadPermissions);

        group.MapGet("/landed-costs", ListLandedCostsAsync).RequireAnyPermission(LandedCostReadPermissions);
        group.MapPost("/landed-costs", PostLandedCostAsync).RequirePermission("procurement.po.create");
    }

    private static Task<List<VendorResponse>> ListVendorsAsync(VendorService vendors, CancellationToken cancellationToken) =>
        vendors.ListAsync(cancellationToken);

    private static Task<VendorResponse> CreateVendorAsync(CreateVendorRequest request, VendorService vendors, CancellationToken cancellationToken) =>
        vendors.CreateAsync(request, cancellationToken);

    private static Task<VendorResponse> BlacklistVendorAsync(Guid id, BlacklistVendorRequest request, VendorService vendors, CancellationToken cancellationToken) =>
        vendors.SetBlacklistAsync(id, request, cancellationToken);

    private static Task<List<PurchaseRequestResponse>> ListRequestsAsync(RequisitionService requisitions, CancellationToken cancellationToken) =>
        requisitions.ListAsync(cancellationToken);

    private static Task<PurchaseRequestResponse> CreateRequestAsync(
        CreatePurchaseRequestRequest request,
        HttpContext httpContext,
        RequisitionService requisitions,
        CancellationToken cancellationToken) =>
        requisitions.CreateAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<PurchaseRequestResponse> SubmitRequestAsync(
        Guid id,
        HttpContext httpContext,
        RequisitionService requisitions,
        CancellationToken cancellationToken) =>
        requisitions.SubmitAsync(id, httpContext.User.GetUserId(), cancellationToken);

    private static Task<PurchaseRequestResponse> AttachRequestAsync(
        Guid id,
        AttachRequisitionRequest request,
        HttpContext httpContext,
        RequisitionService requisitions,
        CancellationToken cancellationToken) =>
        requisitions.AttachAsync(id, request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<PurchaseRequestResponse> CancelRequestAsync(
        Guid id,
        HttpContext httpContext,
        RequisitionService requisitions,
        CancellationToken cancellationToken) =>
        requisitions.CancelAsync(id, httpContext.User.GetUserId(), cancellationToken);

    private static Task<PurchaseRequestResponse> CreateRequestFromReplenishmentAsync(
        FromReplenishmentRequest request,
        HttpContext httpContext,
        RequisitionService requisitions,
        CancellationToken cancellationToken) =>
        requisitions.CreateFromReplenishmentAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<BudgetAvailabilityResponse> GetBudgetAvailabilityAsync(
        string costCentre,
        string accountCode,
        int? fiscalYear,
        BudgetGuard budget,
        CancellationToken cancellationToken) =>
        budget.GetAvailabilityAsync(costCentre, accountCode, fiscalYear ?? DateTimeOffset.UtcNow.Year, cancellationToken: cancellationToken);

    private static Task<List<PurchaseOrderResponse>> ListOrdersAsync(PurchaseOrderService orders, CancellationToken cancellationToken) =>
        orders.ListAsync(cancellationToken);

    private static Task<PurchaseOrderResponse> GetOrderAsync(Guid id, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        orders.GetAsync(id, cancellationToken);

    private static Task<PurchaseOrderResponse> CreateOrderAsync(
        CreatePurchaseOrderRequest request,
        HttpContext httpContext,
        PurchaseOrderService orders,
        CancellationToken cancellationToken) =>
        orders.CreateFromPrAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<PurchaseOrderResponse> SubmitOrderAsync(
        Guid id,
        HttpContext httpContext,
        PurchaseOrderService orders,
        CancellationToken cancellationToken) =>
        orders.SubmitAsync(id, httpContext.User.GetUserId(), cancellationToken);

    private static Task<PurchaseOrderResponse> CancelOrderAsync(
        Guid id,
        HttpContext httpContext,
        PurchaseOrderService orders,
        CancellationToken cancellationToken) =>
        orders.CancelAsync(id, httpContext.User.GetUserId(), cancellationToken);

    private static Task<PurchaseOrderResponse> CloseOrderAsync(
        Guid id,
        HttpContext httpContext,
        PurchaseOrderService orders,
        CancellationToken cancellationToken) =>
        orders.CloseAsync(id, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<GateCheckResponse>> GetOrderPreAuditAsync(Guid id, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        orders.GetPreAuditAsync(id, cancellationToken);

    private static Task<PurchaseOrderResponse> ConfirmOrderAsync(Guid id, PurchaseOrderService orders, CancellationToken cancellationToken) =>
        orders.ConfirmAsync(id, cancellationToken);

    private static Task<List<GoodsReceiptResponse>> ListReceiptsAsync(GoodsReceiptService receipts, CancellationToken cancellationToken) =>
        receipts.ListAsync(cancellationToken);

    private static Task<GoodsReceiptResponse> PostReceiptAsync(
        PostGoodsReceiptRequest request,
        HttpContext httpContext,
        GoodsReceiptService receipts,
        CancellationToken cancellationToken) =>
        receipts.PostAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<GoodsReturnResponse>> ListReturnsAsync(GoodsReceiptService receipts, CancellationToken cancellationToken) =>
        receipts.ListReturnsAsync(cancellationToken);

    private static Task<GoodsReturnResponse> ReturnGoodsAsync(
        ReturnGoodsRequest request,
        HttpContext httpContext,
        GoodsReceiptService receipts,
        CancellationToken cancellationToken) =>
        receipts.ReturnAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<VendorInvoiceResponse>> ListInvoicesAsync(ThreeWayMatchService match, CancellationToken cancellationToken) =>
        match.ListAsync(cancellationToken);

    private static Task<VendorInvoiceResponse> GetInvoiceAsync(Guid id, ThreeWayMatchService match, CancellationToken cancellationToken) =>
        match.GetAsync(id, cancellationToken);

    private static Task<VendorInvoiceResponse> CaptureInvoiceAsync(
        CaptureInvoiceRequest request,
        HttpContext httpContext,
        ThreeWayMatchService match,
        CancellationToken cancellationToken) =>
        match.CaptureAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<VendorInvoiceResponse> ReleaseInvoiceAsync(
        Guid id,
        ReleaseInvoiceRequest? request,
        HttpContext httpContext,
        ThreeWayMatchService match,
        CancellationToken cancellationToken) =>
        match.ReleaseAsync(id, request ?? new ReleaseInvoiceRequest(null), httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<PaymentProposalResponse>> ListProposalsAsync(PaymentService payments, CancellationToken cancellationToken) =>
        payments.ListProposalsAsync(cancellationToken);

    private static Task<PaymentProposalResponse> CreateProposalAsync(
        CreatePaymentProposalRequest request,
        HttpContext httpContext,
        PaymentService payments,
        CancellationToken cancellationToken) =>
        payments.CreateProposalAsync(request, httpContext.User.GetUserId(), cancellationToken);

    private static Task<PaymentProposalResponse> SubmitProposalAsync(
        Guid id,
        HttpContext httpContext,
        PaymentService payments,
        CancellationToken cancellationToken) =>
        payments.SubmitProposalAsync(id, httpContext.User.GetUserId(), cancellationToken);

    private static Task<PaymentProposalResponse> PayProposalAsync(
        Guid id,
        HttpContext httpContext,
        PaymentService payments,
        CancellationToken cancellationToken) =>
        payments.PayProposalAsync(id, httpContext.User.GetUserId(), cancellationToken);

    private static Task<List<PaymentResponse>> ListPaymentsAsync(PaymentService payments, CancellationToken cancellationToken) =>
        payments.ListPaymentsAsync(cancellationToken);

    private static Task<List<LandedCostResponse>> ListLandedCostsAsync(
        Guid? orderId,
        LandedCostService costs,
        CancellationToken cancellationToken) =>
        costs.ListAsync(orderId, cancellationToken);

    private static Task<LandedCostResponse> PostLandedCostAsync(
        PostLandedCostRequest request,
        HttpContext httpContext,
        LandedCostService costs,
        CancellationToken cancellationToken) =>
        costs.PostAsync(request, httpContext.User.GetUserId(), cancellationToken);
}
