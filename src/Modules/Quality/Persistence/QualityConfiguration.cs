using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Quality.Entities;

namespace Santechture.Modules.Quality.Persistence;

public sealed class DefectCodeConfiguration : IEntityTypeConfiguration<DefectCode>
{
    public void Configure(EntityTypeBuilder<DefectCode> builder)
    {
        builder.ToTable("defect_codes", "quality");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Severity).HasMaxLength(20).IsRequired();
    }
}

public sealed class SamplingPlanConfiguration : IEntityTypeConfiguration<SamplingPlan>
{
    public void Configure(EntityTypeBuilder<SamplingPlan> builder)
    {
        builder.ToTable("sampling_plans", "quality");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.HasIndex(x => new { x.LotSizeFrom, x.LotSizeTo });
    }
}

public sealed class InspectionTemplateConfiguration : IEntityTypeConfiguration<InspectionTemplate>
{
    public void Configure(EntityTypeBuilder<InspectionTemplate> builder)
    {
        builder.ToTable("inspection_templates", "quality");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.StageCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class InspectionTemplateItemConfiguration : IEntityTypeConfiguration<InspectionTemplateItem>
{
    public void Configure(EntityTypeBuilder<InspectionTemplateItem> builder)
    {
        builder.ToTable("inspection_template_items", "quality");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CheckPoint).HasMaxLength(300).IsRequired();
        builder.HasIndex(x => x.TemplateId);
    }
}

public sealed class InspectionConfiguration : IEntityTypeConfiguration<Inspection>
{
    public void Configure(EntityTypeBuilder<Inspection> builder)
    {
        builder.ToTable("inspections", "quality");
        builder.Property(x => x.InspectionNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.InspectionNo).IsUnique();
        builder.Property(x => x.TemplateCode).HasMaxLength(40);
        builder.Property(x => x.UnitSerial).HasMaxLength(60).IsRequired();
        builder.Property(x => x.StageCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("completed");
        builder.Property(x => x.Disposition).HasMaxLength(20);
        builder.Property(x => x.NcmNo).HasMaxLength(40);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.EvidenceName).HasMaxLength(200);
        builder.HasIndex(x => new { x.UnitSerial, x.StageCode, x.InspectedAt });
        builder.HasIndex(x => x.InspectedAt);
        builder.HasOne<InspectionTemplate>().WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DefectCode>().WithMany().HasForeignKey(x => x.DefectCodeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Results).WithOne().HasForeignKey(x => x.InspectionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class InspectionResultConfiguration : IEntityTypeConfiguration<InspectionResult>
{
    public void Configure(EntityTypeBuilder<InspectionResult> builder)
    {
        builder.ToTable("inspection_results", "quality");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.CheckPoint).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Result).HasMaxLength(12).IsRequired();
        builder.Property(x => x.MeasuredValue).HasMaxLength(80);
        builder.Property(x => x.Notes).HasMaxLength(300);
        builder.HasIndex(x => x.InspectionId);
    }
}

public sealed class NonConformanceConfiguration : IEntityTypeConfiguration<NonConformance>
{
    public void Configure(EntityTypeBuilder<NonConformance> builder)
    {
        builder.ToTable("ncms", "quality");
        builder.Property(x => x.NcmNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.NcmNo).IsUnique();
        builder.Property(x => x.InspectionNo).HasMaxLength(40);
        builder.Property(x => x.UnitSerial).HasMaxLength(60);
        builder.Property(x => x.StageCode).HasMaxLength(40);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.Property(x => x.RootCause).HasMaxLength(500);
        builder.Property(x => x.Status).HasMaxLength(20).HasDefaultValue("open");
        builder.Property(x => x.Owner).HasMaxLength(120);
        builder.HasIndex(x => x.RaisedAt);
        builder.HasIndex(x => new { x.Status, x.RaisedAt });
        builder.HasOne<Inspection>().WithMany().HasForeignKey(x => x.InspectionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DefectCode>().WithMany().HasForeignKey(x => x.DefectCodeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Capas).WithOne().HasForeignKey(x => x.NcmId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CapaActionConfiguration : IEntityTypeConfiguration<CapaAction>
{
    public void Configure(EntityTypeBuilder<CapaAction> builder)
    {
        builder.ToTable("capa_actions", "quality");
        builder.Property(x => x.CapaNo).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => x.CapaNo).IsUnique();
        builder.Property(x => x.ActionType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.RootCause).HasMaxLength(500);
        builder.Property(x => x.Owner).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.EvidenceName).HasMaxLength(200);
        builder.Property(x => x.ClosureNotes).HasMaxLength(500);
        builder.HasIndex(x => x.NcmId);
        builder.HasIndex(x => x.Status);
    }
}
