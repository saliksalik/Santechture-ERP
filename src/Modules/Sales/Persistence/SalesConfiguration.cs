using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Sales.Entities;

namespace Santechture.Modules.Sales.Persistence;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers", "sales");
        builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.ContactName).HasMaxLength(120);
        builder.Property(x => x.Email).HasMaxLength(150);
        builder.Property(x => x.Phone).HasMaxLength(40);
    }
}

public sealed class PriceListEntryConfiguration : IEntityTypeConfiguration<PriceListEntry>
{
    public void Configure(EntityTypeBuilder<PriceListEntry> builder)
    {
        builder.ToTable("price_list", "sales");
        builder.HasIndex(x => new { x.CustomerId, x.ItemId, x.ValidFrom });
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class QuotationConfiguration : IEntityTypeConfiguration<Quotation>
{
    public void Configure(EntityTypeBuilder<Quotation> builder)
    {
        builder.ToTable("quotations", "sales");
        builder.Property(x => x.QuotationNo).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.QuotationNo).IsUnique();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.ConvertedOrderNo).HasMaxLength(30);
        builder.HasIndex(x => x.CustomerId);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.QuotationId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class QuotationLineConfiguration : IEntityTypeConfiguration<QuotationLine>
{
    public void Configure(EntityTypeBuilder<QuotationLine> builder)
    {
        builder.ToTable("quotation_lines", "sales");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.QuotationId);
    }
}

public sealed class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.ToTable("sales_orders", "sales");
        builder.Property(x => x.OrderNo).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.OrderNo).IsUnique();
        builder.Property(x => x.QuotationNo).HasMaxLength(30);
        builder.Property(x => x.Status).HasMaxLength(30).IsRequired();
        builder.Property(x => x.CreditHoldReason).HasMaxLength(200);
        builder.Property(x => x.ReleaseNotes).HasMaxLength(300);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => x.Status);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Quotation>().WithMany().HasForeignKey(x => x.QuotationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SalesOrderLineConfiguration : IEntityTypeConfiguration<SalesOrderLine>
{
    public void Configure(EntityTypeBuilder<SalesOrderLine> builder)
    {
        builder.ToTable("sales_order_lines", "sales");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.OrderId);
    }
}

public sealed class DeliveryNoteConfiguration : IEntityTypeConfiguration<DeliveryNote>
{
    public void Configure(EntityTypeBuilder<DeliveryNote> builder)
    {
        builder.ToTable("delivery_notes", "sales");
        builder.Property(x => x.DeliveryNo).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.DeliveryNo).IsUnique();
        builder.Property(x => x.OrderNo).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Carrier).HasMaxLength(120);
        builder.Property(x => x.TrackingNo).HasMaxLength(80);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.InvoiceNo).HasMaxLength(30);
        builder.HasIndex(x => x.SalesOrderId);
        builder.HasIndex(x => x.CustomerId);
        builder.HasOne<SalesOrder>().WithMany().HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.DeliveryNoteId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class DeliveryLineConfiguration : IEntityTypeConfiguration<DeliveryLine>
{
    public void Configure(EntityTypeBuilder<DeliveryLine> builder)
    {
        builder.ToTable("delivery_lines", "sales");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.BatchNos).HasMaxLength(500);
        builder.HasIndex(x => x.DeliveryNoteId);
    }
}

public sealed class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> builder)
    {
        builder.ToTable("sales_invoices", "sales");
        builder.Property(x => x.InvoiceNo).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.InvoiceNo).IsUnique();
        builder.Property(x => x.OrderNo).HasMaxLength(30).IsRequired();
        builder.Property(x => x.DeliveryNo).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.DeliveryNoteId).IsUnique();
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeliveryNote>().WithMany().HasForeignKey(x => x.DeliveryNoteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SalesInvoiceLineConfiguration : IEntityTypeConfiguration<SalesInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> builder)
    {
        builder.ToTable("sales_invoice_lines", "sales");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.InvoiceId);
    }
}

public sealed class CustomerReceiptConfiguration : IEntityTypeConfiguration<CustomerReceipt>
{
    public void Configure(EntityTypeBuilder<CustomerReceipt> builder)
    {
        builder.ToTable("customer_receipts", "sales");
        builder.Property(x => x.ReceiptNo).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.ReceiptNo).IsUnique();
        builder.Property(x => x.Method).HasMaxLength(30).IsRequired();
        builder.Property(x => x.Reference).HasMaxLength(120);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasIndex(x => x.CustomerId);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Allocations).WithOne().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CustomerReceiptAllocationConfiguration : IEntityTypeConfiguration<CustomerReceiptAllocation>
{
    public void Configure(EntityTypeBuilder<CustomerReceiptAllocation> builder)
    {
        builder.ToTable("receipt_allocations", "sales");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.InvoiceNo).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.ReceiptId);
        builder.HasIndex(x => x.InvoiceId);
    }
}

public sealed class CustomerComplaintConfiguration : IEntityTypeConfiguration<CustomerComplaint>
{
    public void Configure(EntityTypeBuilder<CustomerComplaint> builder)
    {
        builder.ToTable("customer_complaints", "sales");
        builder.Property(x => x.ComplaintNo).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.ComplaintNo).IsUnique();
        builder.Property(x => x.OrderNo).HasMaxLength(30);
        builder.Property(x => x.InvoiceNo).HasMaxLength(30);
        builder.Property(x => x.BatchNo).HasMaxLength(60);
        builder.Property(x => x.Description).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.Severity).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ResolutionNotes).HasMaxLength(1000);
        builder.HasIndex(x => x.CustomerId);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }
}
