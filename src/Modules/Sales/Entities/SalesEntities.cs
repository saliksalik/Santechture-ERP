using Santechture.Shared.Persistence;

namespace Santechture.Modules.Sales.Entities;

public sealed class Customer : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? ContactName { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public decimal CreditLimit { get; set; }

    public int PaymentTermsDays { get; set; } = 30;

    public bool IsActive { get; set; } = true;
}

public sealed class PriceListEntry : AuditableEntity
{
    public Guid CustomerId { get; set; }

    public Guid ItemId { get; set; }

    public decimal UnitPrice { get; set; }

    public DateOnly ValidFrom { get; set; }

    public DateOnly ValidTo { get; set; }
}

public sealed class Quotation : AuditableEntity
{
    public string QuotationNo { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public DateOnly ValidUntil { get; set; }

    public string Status { get; set; } = "draft";

    public string? Notes { get; set; }

    public decimal Subtotal { get; set; }

    public Guid? ConvertedOrderId { get; set; }

    public string? ConvertedOrderNo { get; set; }

    public List<QuotationLine> Lines { get; set; } = [];
}

public sealed class QuotationLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid QuotationId { get; set; }

    public Guid ItemId { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal LineTotal { get; set; }
}

public sealed class SalesOrder : AuditableEntity
{
    public string OrderNo { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public Guid? QuotationId { get; set; }

    public string? QuotationNo { get; set; }

    public string Status { get; set; } = "confirmed";

    public DateTimeOffset OrderDate { get; set; }

    public DateOnly? RequiredDate { get; set; }

    public string? CreditHoldReason { get; set; }

    public decimal AdvanceReceived { get; set; }

    public decimal Subtotal { get; set; }

    public Guid? ReleasedBy { get; set; }

    public DateTimeOffset? ReleasedAt { get; set; }

    public string? ReleaseNotes { get; set; }

    public string? Notes { get; set; }

    public List<SalesOrderLine> Lines { get; set; } = [];
}

public sealed class SalesOrderLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid OrderId { get; set; }

    public Guid ItemId { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal LineTotal { get; set; }

    public decimal DeliveredQuantity { get; set; }
}

public sealed class DeliveryNote : AuditableEntity
{
    public string DeliveryNo { get; set; } = string.Empty;

    public Guid SalesOrderId { get; set; }

    public string OrderNo { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public Guid StoreId { get; set; }

    public string Status { get; set; } = "dispatched";

    public string? Carrier { get; set; }

    public string? TrackingNo { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset DispatchedAt { get; set; }

    public Guid DispatchedBy { get; set; }

    public decimal TotalCost { get; set; }

    public Guid? InvoiceId { get; set; }

    public string? InvoiceNo { get; set; }

    public List<DeliveryLine> Lines { get; set; } = [];
}

public sealed class DeliveryLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid DeliveryNoteId { get; set; }

    public Guid ItemId { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitCost { get; set; }

    public decimal Cost { get; set; }

    public string? BatchNos { get; set; }
}

public sealed class SalesInvoice : AuditableEntity
{
    public string InvoiceNo { get; set; } = string.Empty;

    public Guid SalesOrderId { get; set; }

    public string OrderNo { get; set; } = string.Empty;

    public Guid DeliveryNoteId { get; set; }

    public string DeliveryNo { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public DateTimeOffset InvoiceDate { get; set; }

    public DateOnly DueDate { get; set; }

    public string Status { get; set; } = "open";

    public decimal Subtotal { get; set; }

    public decimal SalesTaxPercent { get; set; }

    public decimal SalesTaxAmount { get; set; }

    public decimal WhtPercent { get; set; }

    public decimal WhtAmount { get; set; }

    public decimal TotalAmount { get; set; }

    public decimal PaidAmount { get; set; }

    public decimal OutstandingAmount { get; set; }

    public Guid? JournalId { get; set; }

    public List<SalesInvoiceLine> Lines { get; set; } = [];
}

public sealed class SalesInvoiceLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid InvoiceId { get; set; }

    public Guid ItemId { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal LineTotal { get; set; }

    public decimal SalesTaxAmount { get; set; }

    public decimal WhtAmount { get; set; }
}

public sealed class CustomerReceipt : AuditableEntity
{
    public string ReceiptNo { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public DateTimeOffset ReceiptDate { get; set; }

    public decimal Amount { get; set; }

    public string Method { get; set; } = "bank_transfer";

    public string? Reference { get; set; }

    public string? Notes { get; set; }

    public decimal UnallocatedAmount { get; set; }

    public Guid CreatedBy { get; set; }

    public List<CustomerReceiptAllocation> Allocations { get; set; } = [];
}

public sealed class CustomerReceiptAllocation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ReceiptId { get; set; }

    public Guid InvoiceId { get; set; }

    public string InvoiceNo { get; set; } = string.Empty;

    public decimal Amount { get; set; }
}

public sealed class CustomerComplaint : AuditableEntity
{
    public string ComplaintNo { get; set; } = string.Empty;

    public Guid CustomerId { get; set; }

    public Guid? SalesOrderId { get; set; }

    public string? OrderNo { get; set; }

    public Guid? InvoiceId { get; set; }

    public string? InvoiceNo { get; set; }

    public string? BatchNo { get; set; }

    public string Description { get; set; } = string.Empty;

    public string Severity { get; set; } = "medium";

    public string Status { get; set; } = "open";

    public string? ResolutionNotes { get; set; }

    public Guid RaisedBy { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }
}
