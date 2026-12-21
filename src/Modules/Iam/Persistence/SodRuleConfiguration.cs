using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Iam.Entities;

namespace Santechture.Modules.Iam.Persistence;

public sealed class SodRuleConfiguration : IEntityTypeConfiguration<SodRule>
{
    public void Configure(EntityTypeBuilder<SodRule> builder)
    {
        builder.ToTable("sod_rules", "iam");
        builder.Property(x => x.PermissionA).HasMaxLength(100).IsRequired();
        builder.Property(x => x.PermissionB).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(300).IsRequired();
        builder.HasIndex(x => new { x.PermissionA, x.PermissionB }).IsUnique();
    }
}
