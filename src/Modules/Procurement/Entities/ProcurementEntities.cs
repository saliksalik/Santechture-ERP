using Santechture.Shared.Persistence;

namespace Santechture.Modules.Procurement.Entities;

public sealed class Vendor : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? TaxNumber { get; set; }

    public string? Category { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public bool IsBlacklisted { get; set; }

    public string? BlacklistReason { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class PurchaseRequest : AuditableEntity
{
    public string PrNo { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string CostCentre { get; set; } = string.Empty;

    public Guid AccountId { get; set; }

    public string? Justification { get; set; }

    public string? AttachmentName { get; set; }

    public string Currency { get; set; } = "USD";

    public string Status { get; set; } = "draft";

    public Guid? WorkflowInstanceId { get; set; }

    public Guid RequestedBy { get; set; }

    public decimal TotalAmount { get; set; }

    public List<PurchaseRequestLine> Lines { get; set; } = [];
}

public sealed class PurchaseRequestLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RequestId { get; set; }

    public Guid ItemId { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitPrice { get; set; }
}

public sealed class PurchaseOrder : AuditableEntity
{
    public string PoNo { get; set; } = string.Empty;

    public Guid? PrId { get; set; }

    public string? PrNo { get; set; }

    public Guid VendorId { get; set; }

    public string CostCentre { get; set; } = string.Empty;

    public Guid AccountId { get; set; }

    public string Currency { get; set; } = "USD";

    public string? Incoterms { get; set; }

    public string? LcReference { get; set; }

    public string Status { get; set; } = "draft";

    public Guid? WorkflowInstanceId { get; set; }

    public Guid RequestedBy { get; set; }

    public DateTimeOffset OrderDate { get; set; }

    public DateOnly? ExpectedDate { get; set; }

    public decimal TotalAmount { get; set; }

    public string? Notes { get; set; }

    public List<PurchaseOrderLine> Lines { get; set; } = [];
}

public sealed class PurchaseOrderLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid OrderId { get; set; }

    public Guid ItemId { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal ReceivedQuantity { get; set; }
}

public sealed class GoodsReceipt : AuditableEntity
{
    public string GrnNo { get; set; } = string.Empty;

    public Guid OrderId { get; set; }

    public string OrderNo { get; set; } = string.Empty;

    public Guid VendorId { get; set; }

    public Guid StoreId { get; set; }

    public Guid BinId { get; set; }

    public string Status { get; set; } = "posted";

    public Guid ReceivedBy { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public string? Notes { get; set; }

    public decimal TotalAmount { get; set; }

    public List<GoodsReceiptLine> Lines { get; set; } = [];
}

public sealed class GoodsReceiptLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ReceiptId { get; set; }

    public Guid OrderLineId { get; set; }

    public Guid ItemId { get; set; }

    public decimal Quantity { get; set; }

    public string BatchNo { get; set; } = string.Empty;

    public Guid? BatchId { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    public bool QcHold { get; set; }

    public decimal UnitCost { get; set; }
}

public sealed class GoodsReturn : AuditableEntity
{
    public string ReturnNo { get; set; } = string.Empty;

    public Guid OrderId { get; set; }

    public string OrderNo { get; set; } = string.Empty;

    public Guid VendorId { get; set; }

    public Guid? GrnId { get; set; }

    public Guid ItemId { get; set; }

    public Guid StoreId { get; set; }

    public Guid BinId { get; set; }

    public Guid? BatchId { get; set; }

    public string? BatchNo { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitCost { get; set; }

    public decimal TotalAmount { get; set; }

    public string Reason { get; set; } = string.Empty;

    public Guid ProcessedBy { get; set; }
}

public sealed class VendorInvoice : AuditableEntity
{
    public string InvoiceNo { get; set; } = string.Empty;

    public string VendorInvoiceNo { get; set; } = string.Empty;

    public Guid OrderId { get; set; }

    public string OrderNo { get; set; } = string.Empty;

    public Guid VendorId { get; set; }

    public DateTimeOffset InvoiceDate { get; set; }

    public DateOnly? DueDate { get; set; }

    public string Status { get; set; } = "captured";

    public string MatchResult { get; set; } = "pending";

    public string? HoldReason { get; set; }

    public string? ReleaseReason { get; set; }

    public Guid? ReleasedBy { get; set; }

    public decimal Subtotal { get; set; }

    public decimal TaxAmount { get; set; }

    public decimal TotalAmount { get; set; }

    public decimal VarianceAmount { get; set; }

    public bool GlPosted { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public List<VendorInvoiceLine> Lines { get; set; } = [];
}

public sealed class VendorInvoiceLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid InvoiceId { get; set; }

    public Guid OrderLineId { get; set; }

    public Guid ItemId { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitPrice { get; set; }
}

public sealed class PaymentProposal : AuditableEntity
{
    public string ProposalNo { get; set; } = string.Empty;

    public string Status { get; set; } = "draft";

    public Guid? WorkflowInstanceId { get; set; }

    public Guid CreatedBy { get; set; }

    public decimal TotalAmount { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public Guid? PaidBy { get; set; }

    public List<PaymentProposalLine> Lines { get; set; } = [];
}

public sealed class PaymentProposalLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid ProposalId { get; set; }

    public Guid InvoiceId { get; set; }

    public Guid VendorId { get; set; }

    public decimal Amount { get; set; }
}

public sealed class Payment : AuditableEntity
{
    public string PaymentNo { get; set; } = string.Empty;

    public Guid ProposalId { get; set; }

    public string ProposalNo { get; set; } = string.Empty;

    public Guid InvoiceId { get; set; }

    public Guid VendorId { get; set; }

    public decimal Amount { get; set; }

    public DateTimeOffset PaidAt { get; set; }

    public Guid PaidBy { get; set; }
}

public sealed class LandedCost : AuditableEntity
{
    public string CostNo { get; set; } = string.Empty;

    public Guid OrderId { get; set; }

    public string OrderNo { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string AllocationMethod { get; set; } = "value";

    public string Status { get; set; } = "posted";

    public Guid CreatedBy { get; set; }

    public List<LandedCostAllocation> Allocations { get; set; } = [];
}

public sealed class LandedCostAllocation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid LandedCostId { get; set; }

    public Guid OrderLineId { get; set; }

    public Guid ItemId { get; set; }

    public Guid StoreId { get; set; }

    public Guid BinId { get; set; }

    public Guid? BatchId { get; set; }

    public string? BatchNo { get; set; }

    public decimal Quantity { get; set; }

    public decimal AllocatedAmount { get; set; }
}
