using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Finance.Entities;

namespace Santechture.Modules.Finance.Persistence;

public sealed class FixedAssetConfiguration : IEntityTypeConfiguration<FixedAsset>
{
    public void Configure(EntityTypeBuilder<FixedAsset> builder)
    {
        builder.ToTable("fixed_assets", "assets");
        builder.Property(x => x.AssetNo).HasMaxLength(30).IsRequired();
        builder.HasIndex(x => x.AssetNo).IsUnique();
        builder.Property(x => x.Name).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(40).IsRequired();
        builder.Property(x => x.SourceGrnNo).HasMaxLength(30);
        builder.Property(x => x.SourcePoNo).HasMaxLength(30);
        builder.Property(x => x.Custodian).HasMaxLength(120);
        builder.Property(x => x.Location).HasMaxLength(120);
        builder.Property(x => x.QrTag).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.DisposalReason).HasMaxLength(500);
        builder.HasIndex(x => x.Status);
        builder.HasMany(x => x.Depreciations).WithOne().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AssetDepreciationEntryConfiguration : IEntityTypeConfiguration<AssetDepreciationEntry>
{
    public void Configure(EntityTypeBuilder<AssetDepreciationEntry> builder)
    {
        builder.ToTable("depreciation_entries", "assets");
        builder.HasIndex(x => new { x.AssetId, x.Year, x.Month }).IsUnique();
        builder.HasIndex(x => new { x.Year, x.Month });
    }
}
