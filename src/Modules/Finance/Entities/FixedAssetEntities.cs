using Santechture.Shared.Persistence;

namespace Santechture.Modules.Finance.Entities;

public sealed class FixedAsset : AuditableEntity
{
    public string AssetNo { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Category { get; set; } = "equipment";

    public string? SourceGrnNo { get; set; }

    public string? SourcePoNo { get; set; }

    public Guid? ItemId { get; set; }

    public decimal PurchaseCost { get; set; }

    public int UsefulLifeMonths { get; set; }

    public decimal SalvageValue { get; set; }

    public DateOnly AcquisitionDate { get; set; }

    public string? Custodian { get; set; }

    public string? Location { get; set; }

    public string QrTag { get; set; } = string.Empty;

    public string Status { get; set; } = "active";

    public decimal AccumulatedDepreciation { get; set; }

    public DateOnly? DisposalDate { get; set; }

    public decimal? DisposalProceeds { get; set; }

    public string? DisposalReason { get; set; }

    public decimal? GainLoss { get; set; }

    public DateTimeOffset? DisposedAt { get; set; }

    public List<AssetDepreciationEntry> Depreciations { get; set; } = [];
}

public sealed class AssetDepreciationEntry : AuditableEntity
{
    public Guid AssetId { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public decimal Amount { get; set; }

    public Guid? JournalId { get; set; }

    public DateTimeOffset PostedAt { get; set; }
}
