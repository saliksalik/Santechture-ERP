using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Inventory.Entities;

namespace Santechture.Modules.Inventory.Persistence;

public sealed class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> builder)
    {
        builder.ToTable("items", "inventory");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Uom).HasMaxLength(16).IsRequired();
        builder.Property(x => x.PurchaseUom).HasMaxLength(16).IsRequired();
        builder.Property(x => x.UomConversion).HasPrecision(18, 4);
        builder.Property(x => x.StandardCost).HasPrecision(18, 4);
        builder.Property(x => x.PriceTolerancePercent).HasPrecision(6, 2);
        builder.Property(x => x.QuantityTolerancePercent).HasPrecision(6, 2);
        builder.Property(x => x.MinStock).HasPrecision(18, 2);
        builder.Property(x => x.MaxStock).HasPrecision(18, 2);
        builder.Property(x => x.SafetyStock).HasPrecision(18, 2);
    }
}

public sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("warehouses", "inventory");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
    }
}

public sealed class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("stores", "inventory");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => new { x.WarehouseId, x.Code }).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BinConfiguration : IEntityTypeConfiguration<Bin>
{
    public void Configure(EntityTypeBuilder<Bin> builder)
    {
        builder.ToTable("bins", "inventory");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => new { x.StoreId, x.Code }).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BatchConfiguration : IEntityTypeConfiguration<Batch>
{
    public void Configure(EntityTypeBuilder<Batch> builder)
    {
        builder.ToTable("batches", "inventory");
        builder.Property(x => x.BatchNo).HasMaxLength(80).IsRequired();
        builder.HasIndex(x => new { x.ItemId, x.BatchNo }).IsUnique();
        builder.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StockLedgerEntryConfiguration : IEntityTypeConfiguration<StockLedgerEntry>
{
    public void Configure(EntityTypeBuilder<StockLedgerEntry> builder)
    {
        builder.ToTable("stock_ledger_entries", "inventory");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityByDefaultColumn();
        builder.Property(x => x.OccurredAt).HasDefaultValueSql("now()");
        builder.Property(x => x.BatchNo).HasMaxLength(80);
        builder.Property(x => x.Quantity).HasPrecision(18, 2);
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.Property(x => x.ValueAdjustment).HasPrecision(18, 2);
        builder.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("unrestricted");
        builder.Property(x => x.SourceType).HasMaxLength(30).IsRequired();
        builder.Property(x => x.SourceNo).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(300);
        builder.HasIndex(x => new { x.ItemId, x.StoreId, x.BinId });
        builder.HasIndex(x => new { x.BatchId });
        builder.HasIndex(x => x.OccurredAt);
    }
}

public sealed class StockTransferConfiguration : IEntityTypeConfiguration<StockTransfer>
{
    public void Configure(EntityTypeBuilder<StockTransfer> builder)
    {
        builder.ToTable("stock_transfers", "inventory");
        builder.Property(x => x.TransferNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.TransferNo).IsUnique();
        builder.Property(x => x.Quantity).HasPrecision(18, 2);
        builder.Property(x => x.ScanCode).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("pending");
        builder.Property(x => x.Reason).HasMaxLength(300);
    }
}

public sealed class CycleCountConfiguration : IEntityTypeConfiguration<CycleCount>
{
    public void Configure(EntityTypeBuilder<CycleCount> builder)
    {
        builder.ToTable("cycle_counts", "inventory");
        builder.Property(x => x.CountNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.CountNo).IsUnique();
        builder.Property(x => x.SystemQuantity).HasPrecision(18, 2);
        builder.Property(x => x.CountedQuantity).HasPrecision(18, 2);
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("counted");
        builder.Property(x => x.Reason).HasMaxLength(300);
    }
}
