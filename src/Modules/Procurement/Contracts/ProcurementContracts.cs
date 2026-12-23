namespace Santechture.Modules.Procurement.Contracts;

public sealed record VendorResponse(
    Guid Id,
    string Code,
    string Name,
    string? TaxNumber,
    string? Category,
    string? Email,
    string? Phone,
    bool IsBlacklisted,
    string? BlacklistReason,
    bool IsActive);

public sealed record CreateVendorRequest(string Code, string Name, string? TaxNumber, string? Category, string? Email, string? Phone);

public sealed record BlacklistVendorRequest(bool IsBlacklisted, string? Reason);

public sealed record PurchaseRequestLineInput(Guid ItemId, decimal Quantity, decimal UnitPrice);

public sealed record CreatePurchaseRequestRequest(
    string Title,
    string CostCentre,
    string AccountCode,
    string? Justification,
    string? AttachmentName,
    IReadOnlyList<PurchaseRequestLineInput>? Lines);

public sealed record PurchaseRequestLineResponse(
    Guid Id,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string Uom,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record PurchaseRequestResponse(
    Guid Id,
    string PrNo,
    string Title,
    string CostCentre,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    string? Justification,
    string? AttachmentName,
    string Currency,
    string Status,
    string? WorkflowStatus,
    Guid? WorkflowInstanceId,
    Guid RequestedBy,
    decimal TotalAmount,
    DateTimeOffset CreatedAt,
    IReadOnlyList<PurchaseRequestLineResponse> Lines);

public sealed record FromReplenishmentRequest(string CostCentre, string AccountCode, IReadOnlyList<Guid>? ItemIds);

public sealed record AttachRequisitionRequest(string? AttachmentName);

public sealed record BudgetAvailabilityResponse(
    Guid AccountId,
    string AccountCode,
    string CostCentre,
    int FiscalYear,
    bool HasBudget,
    decimal BudgetAmount,
    decimal Actual,
    decimal Committed,
    decimal Available);

public sealed record CreatePurchaseOrderRequest(
    Guid PrId,
    Guid VendorId,
    string? Currency,
    string? Incoterms,
    string? LcReference,
    DateOnly? ExpectedDate,
    string? Notes);

public sealed record PurchaseOrderLineResponse(
    Guid Id,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string Uom,
    decimal Quantity,
    decimal UnitPrice,
    decimal ReceivedQuantity,
    decimal InvoicedQuantity,
    decimal LineTotal);

public sealed record GateCheckResponse(string Name, bool Passed, string Message);

public sealed record PurchaseOrderResponse(
    Guid Id,
    string PoNo,
    Guid? PrId,
    string? PrNo,
    Guid VendorId,
    string VendorCode,
    string VendorName,
    string CostCentre,
    string AccountCode,
    string Currency,
    string? Incoterms,
    string? LcReference,
    string Status,
    string? WorkflowStatus,
    Guid? WorkflowInstanceId,
    Guid RequestedBy,
    DateTimeOffset OrderDate,
    DateOnly? ExpectedDate,
    decimal TotalAmount,
    string? Notes,
    DateTimeOffset CreatedAt,
    IReadOnlyList<PurchaseOrderLineResponse> Lines);

public sealed record GoodsReceiptLineInput(Guid OrderLineId, decimal Quantity, string? BatchNo, DateOnly? ExpiryDate, bool QcHold);

public sealed record PostGoodsReceiptRequest(Guid OrderId, Guid StoreId, Guid BinId, string? Notes, IReadOnlyList<GoodsReceiptLineInput>? Lines);

public sealed record GoodsReceiptLineResponse(
    Guid Id,
    Guid OrderLineId,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal Quantity,
    string BatchNo,
    Guid? BatchId,
    DateOnly? ExpiryDate,
    bool QcHold,
    decimal UnitCost,
    decimal LineTotal);

public sealed record GoodsReceiptResponse(
    Guid Id,
    string GrnNo,
    Guid OrderId,
    string OrderNo,
    Guid VendorId,
    Guid StoreId,
    Guid BinId,
    string Status,
    DateTimeOffset ReceivedAt,
    string? Notes,
    decimal TotalAmount,
    IReadOnlyList<GoodsReceiptLineResponse> Lines);

public sealed record ReturnGoodsRequest(
    Guid OrderId,
    Guid ItemId,
    Guid StoreId,
    Guid BinId,
    Guid? BatchId,
    decimal Quantity,
    string Reason);

public sealed record GoodsReturnResponse(
    Guid Id,
    string ReturnNo,
    Guid OrderId,
    string OrderNo,
    Guid ItemId,
    string ItemCode,
    decimal Quantity,
    decimal UnitCost,
    decimal TotalAmount,
    string Reason,
    DateTimeOffset CreatedAt);

public sealed record VendorInvoiceLineInput(Guid OrderLineId, decimal Quantity, decimal UnitPrice);

public sealed record CaptureInvoiceRequest(
    Guid OrderId,
    string VendorInvoiceNo,
    DateTimeOffset? InvoiceDate,
    DateOnly? DueDate,
    decimal? TaxAmount,
    IReadOnlyList<VendorInvoiceLineInput>? Lines);

public sealed record ReleaseInvoiceRequest(string? Reason);

public sealed record MatchLineResponse(
    Guid OrderLineId,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal PoQuantity,
    decimal PoUnitPrice,
    decimal ReceivedQuantity,
    decimal InvoicedQuantity,
    decimal InvoiceUnitPrice,
    decimal PriceTolerancePercent,
    decimal QuantityTolerancePercent,
    decimal PriceVariance,
    string Status);

public sealed record VendorInvoiceLineResponse(
    Guid Id,
    Guid OrderLineId,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record VendorInvoiceResponse(
    Guid Id,
    string InvoiceNo,
    string VendorInvoiceNo,
    Guid OrderId,
    string OrderNo,
    Guid VendorId,
    string VendorName,
    DateTimeOffset InvoiceDate,
    DateOnly? DueDate,
    string Status,
    string MatchResult,
    string? HoldReason,
    string? ReleaseReason,
    decimal Subtotal,
    decimal TaxAmount,
    decimal TotalAmount,
    decimal VarianceAmount,
    bool GlPosted,
    DateTimeOffset? PaidAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<VendorInvoiceLineResponse> Lines,
    IReadOnlyList<MatchLineResponse>? MatchLines = null);

public sealed record CreatePaymentProposalRequest(IReadOnlyList<Guid>? InvoiceIds, string? Notes);

public sealed record PaymentProposalLineResponse(
    Guid Id,
    Guid InvoiceId,
    string InvoiceNo,
    string VendorInvoiceNo,
    Guid VendorId,
    string VendorName,
    decimal Amount);

public sealed record PaymentProposalResponse(
    Guid Id,
    string ProposalNo,
    string Status,
    string? WorkflowStatus,
    Guid? WorkflowInstanceId,
    decimal TotalAmount,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt,
    IReadOnlyList<PaymentProposalLineResponse> Lines);

public sealed record PaymentResponse(
    Guid Id,
    string PaymentNo,
    Guid ProposalId,
    string ProposalNo,
    Guid InvoiceId,
    string InvoiceNo,
    Guid VendorId,
    string VendorName,
    decimal Amount,
    DateTimeOffset PaidAt);

public sealed record PostLandedCostRequest(Guid OrderId, string Description, decimal Amount, string AllocationMethod);

public sealed record LandedCostAllocationResponse(
    Guid OrderLineId,
    Guid ItemId,
    string ItemCode,
    Guid? BatchId,
    string? BatchNo,
    decimal Quantity,
    decimal AllocatedAmount);

public sealed record LandedCostResponse(
    Guid Id,
    string CostNo,
    Guid OrderId,
    string OrderNo,
    string Description,
    decimal Amount,
    string AllocationMethod,
    string Status,
    DateTimeOffset CreatedAt,
    IReadOnlyList<LandedCostAllocationResponse> Allocations);
