using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Trace.Entities;

namespace Santechture.Modules.Trace.Persistence;

public sealed class TraceRouteConfiguration : IEntityTypeConfiguration<TraceRoute>
{
    public void Configure(EntityTypeBuilder<TraceRoute> builder)
    {
        builder.ToTable("routes", "trace");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.HasMany(x => x.Stages).WithOne().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TraceRouteStageConfiguration : IEntityTypeConfiguration<TraceRouteStage>
{
    public void Configure(EntityTypeBuilder<TraceRouteStage> builder)
    {
        builder.ToTable("route_stages", "trace");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.HasIndex(x => new { x.RouteId, x.Code }).IsUnique();
        builder.HasIndex(x => new { x.RouteId, x.Sequence }).IsUnique();
    }
}

public sealed class ProductRouteConfiguration : IEntityTypeConfiguration<ProductRoute>
{
    public void Configure(EntityTypeBuilder<ProductRoute> builder)
    {
        builder.ToTable("product_routes", "trace");
        builder.HasIndex(x => x.ProductItemId).IsUnique();
        builder.HasOne<TraceRoute>().WithMany().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SerialPatternConfiguration : IEntityTypeConfiguration<SerialPattern>
{
    public void Configure(EntityTypeBuilder<SerialPattern> builder)
    {
        builder.ToTable("serial_patterns", "trace");
        builder.Property(x => x.UnitType).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.UnitType).IsUnique();
        builder.Property(x => x.Prefix).HasMaxLength(10).IsRequired();
        builder.Property(x => x.TypeCode).HasMaxLength(4).IsRequired();
    }
}

public sealed class TraceUnitConfiguration : IEntityTypeConfiguration<TraceUnit>
{
    public void Configure(EntityTypeBuilder<TraceUnit> builder)
    {
        builder.ToTable("trace_units", "trace");
        builder.Property(x => x.UnitType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Serial).HasMaxLength(60).IsRequired();
        builder.HasIndex(x => new { x.Serial, x.SerialYear }).IsUnique();
        builder.HasIndex(x => x.ParentId);
        builder.HasIndex(x => new { x.StageCode, x.Status });
        builder.HasIndex(x => x.ProductItemId);
        builder.Property(x => x.StageCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Uom).HasMaxLength(10).IsRequired();
        builder.Property(x => x.AssetTag).HasMaxLength(60);
        builder.HasOne<TraceRoute>().WithMany().HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ScanEventConfiguration : IEntityTypeConfiguration<ScanEvent>
{
    public void Configure(EntityTypeBuilder<ScanEvent> builder)
    {
        builder.ToTable("scan_events", "trace");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityByDefaultColumn();
        builder.Property(x => x.UnitSerial).HasMaxLength(60).IsRequired();
        builder.Property(x => x.StageCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ScanType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.DeviceId).HasMaxLength(120);
        builder.Property(x => x.Location).HasMaxLength(120);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.OverrideReason).HasMaxLength(300);
        builder.Property(x => x.IdempotencyKey).HasMaxLength(240).IsRequired();
        builder.HasIndex(x => x.IdempotencyKey).IsUnique();
        builder.HasIndex(x => new { x.UnitId, x.OccurredAt });
        builder.HasIndex(x => new { x.StageCode, x.OccurredAt });
        builder.HasIndex(x => x.OccurredAt);
        builder.HasIndex(x => x.UnitId)
            .HasDatabaseName("uq_unit_consumed_once")
            .IsUnique()
            .HasFilter("scan_type = 'consume' AND status = 'ok'");
        builder.Property(x => x.Payload).HasColumnType("jsonb");
        builder.HasOne<TraceUnit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class TraceHoldConfiguration : IEntityTypeConfiguration<TraceHold>
{
    public void Configure(EntityTypeBuilder<TraceHold> builder)
    {
        builder.ToTable("holds", "trace");
        builder.Property(x => x.UnitSerial).HasMaxLength(60);
        builder.Property(x => x.StageCode).HasMaxLength(40);
        builder.Property(x => x.HoldType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ReleaseReason).HasMaxLength(500);
        builder.HasIndex(x => x.UnitSerial);
        builder.HasIndex(x => x.StageCode);
        builder.HasIndex(x => x.Status);
    }
}

public sealed class TraceExceptionConfiguration : IEntityTypeConfiguration<TraceException>
{
    public void Configure(EntityTypeBuilder<TraceException> builder)
    {
        builder.ToTable("exceptions", "trace");
        builder.Property(x => x.ExceptionNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.ExceptionNo).IsUnique();
        builder.Property(x => x.UnitSerial).HasMaxLength(60);
        builder.Property(x => x.StageCode).HasMaxLength(40);
        builder.Property(x => x.ExceptionType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Message).HasMaxLength(500).IsRequired();
        builder.Property(x => x.DeviceId).HasMaxLength(120);
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ResolutionNotes).HasMaxLength(500);
        builder.HasIndex(x => new { x.Status, x.CreatedAt });
        builder.HasIndex(x => x.ExceptionType);
    }
}

public sealed class TraceOverrideConfiguration : IEntityTypeConfiguration<TraceOverride>
{
    public void Configure(EntityTypeBuilder<TraceOverride> builder)
    {
        builder.ToTable("overrides", "trace");
        builder.Property(x => x.UnitSerial).HasMaxLength(60).IsRequired();
        builder.Property(x => x.StageCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ScanType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Outcome).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(300).IsRequired();
        builder.Property(x => x.SecondApproverEmail).HasMaxLength(200).IsRequired();
        builder.HasIndex(x => x.UnitSerial);
    }
}

public sealed class SerialRangeConfiguration : IEntityTypeConfiguration<SerialRange>
{
    public void Configure(EntityTypeBuilder<SerialRange> builder)
    {
        builder.ToTable("serial_ranges", "trace");
        builder.Property(x => x.Prefix).HasMaxLength(10).IsRequired();
        builder.Property(x => x.FromSerial).HasMaxLength(60).IsRequired();
        builder.Property(x => x.ToSerial).HasMaxLength(60).IsRequired();
        builder.HasIndex(x => new { x.Prefix, x.Year });
    }
}

public sealed class DecommissionRecordConfiguration : IEntityTypeConfiguration<DecommissionRecord>
{
    public void Configure(EntityTypeBuilder<DecommissionRecord> builder)
    {
        builder.ToTable("decommission_records", "trace");
        builder.Property(x => x.UnitSerial).HasMaxLength(60).IsRequired();
        builder.Property(x => x.WitnessName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.ApproverEmail).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Disposition).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.HasIndex(x => x.UnitId).IsUnique();
        builder.HasIndex(x => x.UnitSerial);
    }
}

public sealed class StageReconciliationConfiguration : IEntityTypeConfiguration<StageReconciliation>
{
    public void Configure(EntityTypeBuilder<StageReconciliation> builder)
    {
        builder.ToTable("stage_reconciliation", "trace");
        builder.Property(x => x.StageCode).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => new { x.RouteId, x.StageCode }).IsUnique();
    }
}
