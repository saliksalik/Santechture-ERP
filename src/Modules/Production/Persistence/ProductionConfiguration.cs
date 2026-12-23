using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Production.Entities;

namespace Santechture.Modules.Production.Persistence;

public sealed class WorkCentreConfiguration : IEntityTypeConfiguration<WorkCentre>
{
    public void Configure(EntityTypeBuilder<WorkCentre> builder)
    {
        builder.ToTable("work_centres", "production");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.HourlyRate).HasPrecision(18, 4);
        builder.Property(x => x.OverheadRatePerHour).HasPrecision(18, 4);
    }
}

public sealed class BomConfiguration : IEntityTypeConfiguration<Bom>
{
    public void Configure(EntityTypeBuilder<Bom> builder)
    {
        builder.ToTable("boms", "production");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Route).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ProjectType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ScrapPercent).HasPrecision(6, 2);
        builder.Property(x => x.StandardMaterialCost).HasPrecision(18, 4);
        builder.Property(x => x.StandardLabourCost).HasPrecision(18, 4);
        builder.Property(x => x.StandardOverheadCost).HasPrecision(18, 4);
        builder.Property(x => x.StandardTotalCost).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.ProductItemId, x.IsActive });
        builder.HasOne<Item>().WithMany().HasForeignKey(x => x.ProductItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.BomId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Operations).WithOne().HasForeignKey(x => x.BomId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class BomLineConfiguration : IEntityTypeConfiguration<BomLine>
{
    public void Configure(EntityTypeBuilder<BomLine> builder)
    {
        builder.ToTable("bom_lines", "production");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.HasIndex(x => x.BomId);
        builder.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BomOperationConfiguration : IEntityTypeConfiguration<BomOperation>
{
    public void Configure(EntityTypeBuilder<BomOperation> builder)
    {
        builder.ToTable("bom_operations", "production");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.StandardMinutes).HasPrecision(18, 2);
        builder.HasIndex(x => x.BomId);
        builder.HasOne<WorkCentre>().WithMany().HasForeignKey(x => x.WorkCentreId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ProductionOrderConfiguration : IEntityTypeConfiguration<ProductionOrder>
{
    public void Configure(EntityTypeBuilder<ProductionOrder> builder)
    {
        builder.ToTable("production_orders", "production");
        builder.Property(x => x.OrderNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.OrderNo).IsUnique();
        builder.Property(x => x.Route).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ProjectType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("planned");
        builder.Property(x => x.CostCentre).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.QuantityPlanned).HasPrecision(18, 2);
        builder.Property(x => x.QuantityGood).HasPrecision(18, 2);
        builder.Property(x => x.QuantityScrap).HasPrecision(18, 2);
        builder.Property(x => x.ScrapAllowancePercent).HasPrecision(6, 2);
        builder.Property(x => x.StandardMaterialCost).HasPrecision(18, 4);
        builder.Property(x => x.StandardLabourCost).HasPrecision(18, 4);
        builder.Property(x => x.StandardOverheadCost).HasPrecision(18, 4);
        builder.Property(x => x.StandardTotalCost).HasPrecision(18, 4);
        builder.Property(x => x.ActualMaterialCost).HasPrecision(18, 2);
        builder.Property(x => x.ActualLabourCost).HasPrecision(18, 2);
        builder.Property(x => x.ActualOverheadCost).HasPrecision(18, 2);
        builder.Property(x => x.ActualTotalCost).HasPrecision(18, 2);
        builder.HasIndex(x => new { x.Status, x.ItemId });
        builder.HasOne<Bom>().WithMany().HasForeignKey(x => x.BomId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Bin>().WithMany().HasForeignKey(x => x.BinId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Materials).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Operations).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ProductionOrderMaterialConfiguration : IEntityTypeConfiguration<ProductionOrderMaterial>
{
    public void Configure(EntityTypeBuilder<ProductionOrderMaterial> builder)
    {
        builder.ToTable("order_materials", "production");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.QuantityPerUnit).HasPrecision(18, 4);
        builder.Property(x => x.RequiredQuantity).HasPrecision(18, 4);
        builder.Property(x => x.IssuedQuantity).HasPrecision(18, 4);
        builder.Property(x => x.StandardUnitCost).HasPrecision(18, 4);
        builder.Property(x => x.IssuedCost).HasPrecision(18, 4);
        builder.HasIndex(x => x.OrderId);
        builder.HasOne<Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ProductionOrderOperationConfiguration : IEntityTypeConfiguration<ProductionOrderOperation>
{
    public void Configure(EntityTypeBuilder<ProductionOrderOperation> builder)
    {
        builder.ToTable("order_operations", "production");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.WorkCentreCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.StandardMinutes).HasPrecision(18, 2);
        builder.Property(x => x.LabourRate).HasPrecision(18, 4);
        builder.Property(x => x.OverheadRate).HasPrecision(18, 4);
        builder.Property(x => x.ActualMinutes).HasPrecision(18, 2);
        builder.Property(x => x.LabourCost).HasPrecision(18, 4);
        builder.Property(x => x.OverheadCost).HasPrecision(18, 4);
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("pending");
        builder.HasIndex(x => x.OrderId);
    }
}

public sealed class MesPostbackConfiguration : IEntityTypeConfiguration<MesPostback>
{
    public void Configure(EntityTypeBuilder<MesPostback> builder)
    {
        builder.ToTable("mes_postbacks", "production");
        builder.Property(x => x.OrderNo).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Crew).HasMaxLength(80).IsRequired();
        builder.Property(x => x.WorkCentre).HasMaxLength(80);
        builder.Property(x => x.DowntimeMinutes).HasPrecision(18, 2);
        builder.HasIndex(x => x.ProductionOrderId);
        builder.HasIndex(x => x.RecordedAt);
    }
}
