using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Reporting.Entities;

namespace Santechture.Modules.Reporting.Persistence;

public sealed class ReportingSnapshotConfiguration : IEntityTypeConfiguration<ReportingSnapshot>
{
    public void Configure(EntityTypeBuilder<ReportingSnapshot> builder)
    {
        builder.ToTable("snapshots", "reporting");
        builder.Property(x => x.Key).HasMaxLength(60).IsRequired();
        builder.HasIndex(x => x.Key).IsUnique();
        builder.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
    }
}
