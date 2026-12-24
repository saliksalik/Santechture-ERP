namespace Santechture.Modules.Sales.Contracts;

public sealed record CustomerResponse(
    Guid Id,
    string Code,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    decimal CreditLimit,
    int PaymentTermsDays,
    bool IsActive);

public sealed record CreateCustomerRequest(
    string Code,
    string Name,
    string? ContactName,
    string? Email,
    string? Phone,
    decimal CreditLimit,
    int PaymentTermsDays);

public sealed record PriceListResponse(
    Guid Id,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal UnitPrice,
    DateOnly ValidFrom,
    DateOnly ValidTo);

public sealed record UpsertPriceListRequest(
    Guid CustomerId,
    Guid ItemId,
    decimal UnitPrice,
    DateOnly ValidFrom,
    DateOnly ValidTo);

public sealed record QuotationLineResponse(
    Guid Id,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record QuotationResponse(
    Guid Id,
    string QuotationNo,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    DateOnly ValidUntil,
    string Status,
    string? Notes,
    decimal Subtotal,
    Guid? ConvertedOrderId,
    string? ConvertedOrderNo,
    DateTimeOffset CreatedAt,
    IReadOnlyList<QuotationLineResponse> Lines);

public sealed record QuotationLineInput(Guid ItemId, decimal Quantity, decimal? UnitPrice);

public sealed record CreateQuotationRequest(
    Guid CustomerId,
    DateOnly ValidUntil,
    string? Notes,
    IReadOnlyList<QuotationLineInput>? Lines);

public sealed record ConvertQuotationRequest(decimal? AdvanceReceived, string? Notes);

public sealed record SalesOrderLineResponse(
    Guid Id,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    decimal DeliveredQuantity);

public sealed record SalesOrderResponse(
    Guid Id,
    string OrderNo,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    string? QuotationNo,
    string Status,
    DateTimeOffset OrderDate,
    DateOnly? RequiredDate,
    string? CreditHoldReason,
    decimal AdvanceReceived,
    decimal Subtotal,
    Guid? ReleasedBy,
    DateTimeOffset? ReleasedAt,
    string? ReleaseNotes,
    string? Notes,
    DateTimeOffset CreatedAt,
    IReadOnlyList<SalesOrderLineResponse> Lines);

public sealed record ReleaseCreditRequest(string? Notes, decimal? AdvanceReceived);

public sealed record ExposureOrderRow(Guid Id, string OrderNo, string Status, decimal Subtotal, DateTimeOffset OrderDate);

public sealed record ExposureInvoiceRow(
    Guid Id,
    string InvoiceNo,
    string Status,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingAmount,
    DateOnly DueDate);

public sealed record CustomerExposureResponse(
    Guid CustomerId,
    string Code,
    string Name,
    decimal CreditLimit,
    int PaymentTermsDays,
    decimal OpenOrderTotal,
    decimal OutstandingInvoices,
    decimal Exposure,
    decimal AvailableCredit,
    IReadOnlyList<ExposureOrderRow> Orders,
    IReadOnlyList<ExposureInvoiceRow> Invoices);

public sealed record DeliveryLineResponse(
    Guid Id,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal Quantity,
    decimal UnitCost,
    decimal Cost,
    string? BatchNos);

public sealed record DeliveryNoteResponse(
    Guid Id,
    string DeliveryNo,
    Guid SalesOrderId,
    string OrderNo,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    Guid StoreId,
    string StoreCode,
    string Status,
    string? Carrier,
    string? TrackingNo,
    string? Notes,
    DateTimeOffset DispatchedAt,
    decimal TotalCost,
    Guid? InvoiceId,
    string? InvoiceNo,
    IReadOnlyList<DeliveryLineResponse> Lines);

public sealed record CreateDeliveryRequest(
    Guid SalesOrderId,
    Guid StoreId,
    string? Carrier,
    string? TrackingNo,
    string? Notes);

public sealed record SalesInvoiceLineResponse(
    Guid Id,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    decimal SalesTaxAmount,
    decimal WhtAmount);

public sealed record SalesInvoiceResponse(
    Guid Id,
    string InvoiceNo,
    Guid SalesOrderId,
    string OrderNo,
    Guid DeliveryNoteId,
    string DeliveryNo,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    DateTimeOffset InvoiceDate,
    DateOnly DueDate,
    string Status,
    decimal Subtotal,
    decimal SalesTaxPercent,
    decimal SalesTaxAmount,
    decimal WhtPercent,
    decimal WhtAmount,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingAmount,
    Guid? JournalId,
    IReadOnlyList<SalesInvoiceLineResponse> Lines);

public sealed record CreateSalesInvoiceRequest(Guid DeliveryNoteId, decimal? SalesTaxPercent, decimal? WhtPercent);

public sealed record ReceiptAllocationResponse(Guid InvoiceId, string InvoiceNo, decimal Amount);

public sealed record CustomerReceiptResponse(
    Guid Id,
    string ReceiptNo,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    DateTimeOffset ReceiptDate,
    decimal Amount,
    string Method,
    string? Reference,
    string? Notes,
    decimal UnallocatedAmount,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ReceiptAllocationResponse> Allocations);

public sealed record ReceiptAllocationInput(Guid InvoiceId, decimal Amount);

public sealed record CreateReceiptRequest(
    Guid CustomerId,
    decimal Amount,
    string? Method,
    string? Reference,
    string? Notes,
    IReadOnlyList<ReceiptAllocationInput>? Allocations);

public sealed record ArAgeingRow(
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    decimal Bucket0To30,
    decimal Bucket31To60,
    decimal Bucket61To90,
    decimal BucketOver90,
    decimal Total);

public sealed record ArAgeingResponse(DateTimeOffset GeneratedAt, decimal TotalOutstanding, IReadOnlyList<ArAgeingRow> Rows);

public sealed record StatementInvoiceRow(
    Guid Id,
    string InvoiceNo,
    string OrderNo,
    DateTimeOffset InvoiceDate,
    DateOnly DueDate,
    string Status,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal OutstandingAmount);

public sealed record StatementReceiptRow(
    Guid Id,
    string ReceiptNo,
    DateTimeOffset ReceiptDate,
    decimal Amount,
    string Method,
    string? Reference,
    decimal UnallocatedAmount);

public sealed record CustomerStatementResponse(
    CustomerResponse Customer,
    decimal OpenOrderTotal,
    decimal OutstandingInvoices,
    decimal Exposure,
    decimal AvailableCredit,
    decimal InvoicedTotal,
    decimal PaidTotal,
    IReadOnlyList<StatementInvoiceRow> Invoices,
    IReadOnlyList<StatementReceiptRow> Receipts);

public sealed record ComplaintResponse(
    Guid Id,
    string ComplaintNo,
    Guid CustomerId,
    string CustomerCode,
    string CustomerName,
    Guid? SalesOrderId,
    string? OrderNo,
    Guid? InvoiceId,
    string? InvoiceNo,
    string? BatchNo,
    string Description,
    string Severity,
    string Status,
    string? ResolutionNotes,
    DateTimeOffset RaisedAt,
    DateTimeOffset? ResolvedAt);

public sealed record CreateComplaintRequest(
    Guid CustomerId,
    Guid? SalesOrderId,
    Guid? InvoiceId,
    string? BatchNo,
    string Description,
    string? Severity);

public sealed record ResolveComplaintRequest(string ResolutionNotes);
