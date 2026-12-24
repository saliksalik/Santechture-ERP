namespace Santechture.Modules.Finance.Contracts;

public sealed record DepreciationEntryResponse(
    Guid Id,
    Guid AssetId,
    string AssetNo,
    string AssetName,
    int Year,
    int Month,
    decimal Amount,
    Guid? JournalId,
    DateTimeOffset PostedAt);

public sealed record FixedAssetResponse(
    Guid Id,
    string AssetNo,
    string Name,
    string Category,
    string? SourceGrnNo,
    string? SourcePoNo,
    Guid? ItemId,
    decimal PurchaseCost,
    int UsefulLifeMonths,
    decimal SalvageValue,
    DateOnly AcquisitionDate,
    string? Custodian,
    string? Location,
    string QrTag,
    string QrPayload,
    string Status,
    decimal AccumulatedDepreciation,
    decimal NetBookValue,
    decimal MonthlyDepreciation,
    DateOnly? DisposalDate,
    decimal? DisposalProceeds,
    string? DisposalReason,
    decimal? GainLoss,
    DateTimeOffset? DisposedAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<DepreciationEntryResponse> Depreciations);

public sealed record CapitalizeAssetRequest(
    string Name,
    string? Category,
    string? SourceGrnNo,
    string? SourcePoNo,
    Guid? ItemId,
    decimal PurchaseCost,
    int UsefulLifeMonths,
    decimal SalvageValue,
    DateOnly? AcquisitionDate,
    string? Custodian,
    string? Location);

public sealed record AssignCustodyRequest(string Custodian, string? Location);

public sealed record DisposeAssetRequest(decimal Proceeds, string Reason, DateOnly? DisposalDate);

public sealed record RunDepreciationRequest(int? Year, int? Month);

public sealed record RunDepreciationResponse(
    string RunNo,
    int Year,
    int Month,
    int AssetsProcessed,
    decimal TotalDepreciation,
    Guid? JournalId,
    DateTimeOffset PostedAt,
    IReadOnlyList<DepreciationEntryResponse> Entries);
