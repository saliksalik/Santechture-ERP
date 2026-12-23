using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Maintenance.Entities;

namespace Santechture.Modules.Maintenance.Persistence;

public sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("assets", "maintenance");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Type).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Criticality).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Manufacturer).HasMaxLength(120);
        builder.Property(x => x.Model).HasMaxLength(120);
        builder.Property(x => x.SerialNo).HasMaxLength(120);
        builder.Property(x => x.OperatingHours).HasPrecision(18, 2);
        builder.Property(x => x.MonitoredMetric).HasMaxLength(60);
        builder.Property(x => x.AlertThreshold).HasPrecision(18, 4);
        builder.Property(x => x.ThresholdDirection).HasMaxLength(10);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.HasIndex(x => new { x.Type, x.ParentId });
        builder.HasOne<Asset>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class MaintenanceWorkOrderConfiguration : IEntityTypeConfiguration<MaintenanceWorkOrder>
{
    public void Configure(EntityTypeBuilder<MaintenanceWorkOrder> builder)
    {
        builder.ToTable("work_orders", "maintenance");
        builder.Property(x => x.WorkOrderNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.WorkOrderNo).IsUnique();
        builder.Property(x => x.Type).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.Property(x => x.Priority).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("open");
        builder.Property(x => x.FailureCode).HasMaxLength(60);
        builder.Property(x => x.CauseCode).HasMaxLength(60);
        builder.Property(x => x.RcaText).HasMaxLength(1000);
        builder.Property(x => x.AssignedTo).HasMaxLength(120);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.ActualHours).HasPrecision(18, 2);
        builder.Property(x => x.DowntimeMinutes).HasPrecision(18, 2);
        builder.Property(x => x.PartsCost).HasPrecision(18, 2);
        builder.Property(x => x.LabourCost).HasPrecision(18, 2);
        builder.Property(x => x.Source).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => new { x.Status, x.AssetId });
        builder.HasOne<Asset>().WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Parts).WithOne().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class WorkOrderPartConfiguration : IEntityTypeConfiguration<WorkOrderPart>
{
    public void Configure(EntityTypeBuilder<WorkOrderPart> builder)
    {
        builder.ToTable("work_order_parts", "maintenance");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Quantity).HasPrecision(18, 4);
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        builder.Property(x => x.TotalCost).HasPrecision(18, 2);
        builder.Property(x => x.IssueNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.WorkOrderId);
        builder.HasOne<Santechture.Modules.Inventory.Entities.Item>().WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PreventiveScheduleConfiguration : IEntityTypeConfiguration<PreventiveSchedule>
{
    public void Configure(EntityTypeBuilder<PreventiveSchedule> builder)
    {
        builder.ToTable("preventive_schedules", "maintenance");
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.TaskDescription).HasMaxLength(1000);
        builder.Property(x => x.Priority).HasMaxLength(16).IsRequired();
        builder.HasIndex(x => new { x.IsActive, x.NextDueAt });
        builder.HasOne<Asset>().WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SensorReadingConfiguration : IEntityTypeConfiguration<SensorReading>
{
    public void Configure(EntityTypeBuilder<SensorReading> builder)
    {
        builder.ToTable("sensor_readings", "maintenance");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Metric).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Unit).HasMaxLength(20);
        builder.Property(x => x.Direction).HasMaxLength(10);
        builder.Property(x => x.Value).HasPrecision(18, 4);
        builder.Property(x => x.Threshold).HasPrecision(18, 4);
        builder.HasIndex(x => new { x.AssetId, x.RecordedAt });
    }
}
