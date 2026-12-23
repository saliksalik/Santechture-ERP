using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Procurement.Entities;

namespace Santechture.Modules.Procurement.Persistence;

public sealed class VendorConfiguration : IEntityTypeConfiguration<Vendor>
{
    public void Configure(EntityTypeBuilder<Vendor> builder)
    {
        builder.ToTable("vendors", "procurement");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TaxNumber).HasMaxLength(60);
        builder.Property(x => x.Category).HasMaxLength(60);
        builder.Property(x => x.Email).HasMaxLength(320);
        builder.Property(x => x.Phone).HasMaxLength(40);
        builder.Property(x => x.BlacklistReason).HasMaxLength(300);
    }
}

public sealed class PurchaseRequestConfiguration : IEntityTypeConfiguration<PurchaseRequest>
{
    public void Configure(EntityTypeBuilder<PurchaseRequest> builder)
    {
        builder.ToTable("purchase_requests", "procurement");
        builder.Property(x => x.PrNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.PrNo).IsUnique();
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CostCentre).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Justification).HasMaxLength(500);
        builder.Property(x => x.AttachmentName).HasMaxLength(200);
        builder.Property(x => x.Currency).HasMaxLength(8).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("draft");
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.Status, x.RequestedBy });
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Santechture.Modules.Finance.Entities.Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PurchaseRequestLineConfiguration : IEntityTypeConfiguration<PurchaseRequestLine>
{
    public void Configure(EntityTypeBuilder<PurchaseRequestLine> builder)
    {
        builder.ToTable("purchase_request_lines", "procurement");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Quantity).HasPrecision(18, 2);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 4);
        builder.HasIndex(x => x.RequestId);
        builder.HasOne<Santechture.Modules.Inventory.Entities.Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.ToTable("purchase_orders", "procurement");
        builder.Property(x => x.PoNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.PoNo).IsUnique();
        builder.Property(x => x.PrNo).HasMaxLength(40);
        builder.Property(x => x.CostCentre).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(8).IsRequired();
        builder.Property(x => x.Incoterms).HasMaxLength(40);
        builder.Property(x => x.LcReference).HasMaxLength(80);
        builder.Property(x => x.Status).HasMaxLength(24).HasDefaultValue("draft");
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasIndex(x => new { x.Status, x.VendorId });
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(x => x.VendorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Santechture.Modules.Finance.Entities.Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.ToTable("purchase_order_lines", "procurement");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Quantity).HasPrecision(18, 2);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 4);
        builder.Property(x => x.ReceivedQuantity).HasPrecision(18, 2);
        builder.HasIndex(x => x.OrderId);
        builder.HasOne<Santechture.Modules.Inventory.Entities.Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.ToTable("goods_receipts", "procurement");
        builder.Property(x => x.GrnNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.GrnNo).IsUnique();
        builder.Property(x => x.OrderNo).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("posted");
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.HasIndex(x => x.OrderId);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("goods_receipt_lines", "procurement");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Quantity).HasPrecision(18, 2);
        builder.Property(x => x.BatchNo).HasMaxLength(80).IsRequired();
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.HasIndex(x => x.ReceiptId);
        builder.HasIndex(x => x.OrderLineId);
    }
}

public sealed class GoodsReturnConfiguration : IEntityTypeConfiguration<GoodsReturn>
{
    public void Configure(EntityTypeBuilder<GoodsReturn> builder)
    {
        builder.ToTable("goods_returns", "procurement");
        builder.Property(x => x.ReturnNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.ReturnNo).IsUnique();
        builder.Property(x => x.OrderNo).HasMaxLength(40).IsRequired();
        builder.Property(x => x.BatchNo).HasMaxLength(80);
        builder.Property(x => x.Quantity).HasPrecision(18, 2);
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.Reason).HasMaxLength(300).IsRequired();
    }
}

public sealed class VendorInvoiceConfiguration : IEntityTypeConfiguration<VendorInvoice>
{
    public void Configure(EntityTypeBuilder<VendorInvoice> builder)
    {
        builder.ToTable("vendor_invoices", "procurement");
        builder.Property(x => x.InvoiceNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.InvoiceNo).IsUnique();
        builder.Property(x => x.VendorInvoiceNo).HasMaxLength(80).IsRequired();
        builder.Property(x => x.OrderNo).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("captured");
        builder.Property(x => x.MatchResult).HasMaxLength(24).IsRequired();
        builder.Property(x => x.HoldReason).HasMaxLength(300);
        builder.Property(x => x.ReleaseReason).HasMaxLength(300);
        builder.Property(x => x.Subtotal).HasPrecision(18, 2);
        builder.Property(x => x.TaxAmount).HasPrecision(18, 2);
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.VarianceAmount).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.Status, x.VendorId });
        builder.HasIndex(x => x.OrderId);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(x => x.VendorId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class VendorInvoiceLineConfiguration : IEntityTypeConfiguration<VendorInvoiceLine>
{
    public void Configure(EntityTypeBuilder<VendorInvoiceLine> builder)
    {
        builder.ToTable("vendor_invoice_lines", "procurement");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Quantity).HasPrecision(18, 2);
        builder.Property(x => x.UnitPrice).HasPrecision(18, 4);
        builder.HasIndex(x => x.InvoiceId);
        builder.HasIndex(x => x.OrderLineId);
    }
}

public sealed class PaymentProposalConfiguration : IEntityTypeConfiguration<PaymentProposal>
{
    public void Configure(EntityTypeBuilder<PaymentProposal> builder)
    {
        builder.ToTable("payment_proposals", "procurement");
        builder.Property(x => x.ProposalNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.ProposalNo).IsUnique();
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("draft");
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.ProposalId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PaymentProposalLineConfiguration : IEntityTypeConfiguration<PaymentProposalLine>
{
    public void Configure(EntityTypeBuilder<PaymentProposalLine> builder)
    {
        builder.ToTable("payment_proposal_lines", "procurement");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasIndex(x => x.ProposalId);
        builder.HasIndex(x => x.InvoiceId);
    }
}

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", "procurement");
        builder.Property(x => x.PaymentNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.PaymentNo).IsUnique();
        builder.Property(x => x.ProposalNo).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasIndex(x => x.ProposalId);
    }
}

public sealed class LandedCostConfiguration : IEntityTypeConfiguration<LandedCost>
{
    public void Configure(EntityTypeBuilder<LandedCost> builder)
    {
        builder.ToTable("landed_costs", "procurement");
        builder.Property(x => x.CostNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.CostNo).IsUnique();
        builder.Property(x => x.OrderNo).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.Property(x => x.AllocationMethod).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("posted");
        builder.HasIndex(x => x.OrderId);
        builder.HasMany(x => x.Allocations).WithOne().HasForeignKey(x => x.LandedCostId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class LandedCostAllocationConfiguration : IEntityTypeConfiguration<LandedCostAllocation>
{
    public void Configure(EntityTypeBuilder<LandedCostAllocation> builder)
    {
        builder.ToTable("landed_cost_allocations", "procurement");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.BatchNo).HasMaxLength(80);
        builder.Property(x => x.Quantity).HasPrecision(18, 2);
        builder.Property(x => x.AllocatedAmount).HasPrecision(18, 2);
        builder.HasIndex(x => x.LandedCostId);
    }
}
