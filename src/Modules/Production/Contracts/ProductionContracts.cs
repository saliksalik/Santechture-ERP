namespace Santechture.Modules.Production.Contracts;

public sealed record WorkCentreResponse(
    Guid Id,
    string Code,
    string Name,
    decimal HourlyRate,
    decimal OverheadRatePerHour,
    bool IsActive);

public sealed record CreateWorkCentreRequest(string Code, string Name, decimal HourlyRate, decimal OverheadRatePerHour);

public sealed record BomLineInput(Guid ItemId, decimal Quantity);

public sealed record BomOperationInput(int Sequence, string Name, Guid WorkCentreId, decimal StandardMinutes);

public sealed record CreateBomRequest(
    string Code,
    string Name,
    Guid ProductItemId,
    string? Route,
    string? ProjectType,
    decimal? ScrapPercent,
    IReadOnlyList<BomLineInput>? Lines,
    IReadOnlyList<BomOperationInput>? Operations);

public sealed record BomLineResponse(
    Guid Id,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string Uom,
    decimal Quantity,
    decimal ScrapMultiplier,
    decimal StandardUnitCost,
    decimal LineStandardCost);

public sealed record BomOperationResponse(
    Guid Id,
    int Sequence,
    string Name,
    Guid WorkCentreId,
    string WorkCentreCode,
    decimal StandardMinutes,
    decimal HourlyRate,
    decimal OverheadRatePerHour,
    decimal LabourCost,
    decimal OverheadCost);

public sealed record BomResponse(
    Guid Id,
    string Code,
    string Name,
    Guid ProductItemId,
    string ProductItemCode,
    string ProductItemName,
    string Route,
    string ProjectType,
    decimal ScrapPercent,
    bool IsActive,
    decimal StandardMaterialCost,
    decimal StandardLabourCost,
    decimal StandardOverheadCost,
    decimal StandardTotalCost,
    DateTimeOffset? RolledUpAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<BomLineResponse> Lines,
    IReadOnlyList<BomOperationResponse> Operations);

public sealed record CostRollupLine(
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal Quantity,
    decimal ScrapMultiplier,
    decimal UnitCost,
    decimal ExtendedCost,
    bool FromSubAssembly);

public sealed record CostRollupResponse(
    Guid BomId,
    string BomCode,
    string ProductItemCode,
    string ProductItemName,
    decimal ScrapPercent,
    decimal MaterialCost,
    decimal LabourCost,
    decimal OverheadCost,
    decimal TotalCost,
    DateTimeOffset RolledUpAt,
    IReadOnlyList<CostRollupLine> Lines,
    IReadOnlyList<BomOperationResponse> Operations);

public sealed record MrpLine(
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string Uom,
    decimal QuantityPerUnit,
    decimal RequiredQuantity,
    decimal OnHandQuantity,
    decimal OpenPoQuantity,
    decimal ShortageQuantity,
    decimal StandardCost,
    decimal EstimatedPurchaseCost);

public sealed record MrpResponse(
    Guid BomId,
    string BomCode,
    string ProductItemCode,
    string ProductItemName,
    decimal Quantity,
    int HorizonDays,
    decimal EstimatedShortageCost,
    IReadOnlyList<MrpLine> Lines);

public sealed record CreateMrpDraftPrRequest(Guid BomId, decimal Quantity, string? CostCentre, string? AccountCode);

public sealed record CreateProductionOrderRequest(
    Guid BomId,
    decimal QuantityPlanned,
    Guid StoreId,
    Guid BinId,
    string? CostCentre,
    DateOnly? DueDate,
    string? Notes);

public sealed record ConfirmOperationRequest(decimal? ActualMinutes);

public sealed record ReceiveProductionOrderRequest(decimal GoodQuantity, decimal ScrapQuantity, string? BatchNo, string? Notes);

public sealed record ProductionOrderOperationResponse(
    Guid Id,
    int Sequence,
    string Name,
    Guid WorkCentreId,
    string WorkCentreCode,
    decimal StandardMinutes,
    decimal? ActualMinutes,
    decimal LabourRate,
    decimal OverheadRate,
    decimal LabourCost,
    decimal OverheadCost,
    string Status,
    DateTimeOffset? ConfirmedAt);

public sealed record ProductionOrderMaterialResponse(
    Guid Id,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string Uom,
    decimal QuantityPerUnit,
    decimal RequiredQuantity,
    decimal IssuedQuantity,
    decimal StandardUnitCost,
    decimal IssuedCost,
    decimal ActualUnitCost);

public sealed record ProductionOrderResponse(
    Guid Id,
    string OrderNo,
    Guid BomId,
    string BomCode,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string Route,
    string ProjectType,
    decimal ScrapAllowancePercent,
    decimal QuantityPlanned,
    decimal QuantityGood,
    decimal QuantityScrap,
    string Status,
    Guid StoreId,
    string StoreCode,
    Guid BinId,
    string BinCode,
    string CostCentre,
    DateOnly? DueDate,
    string? Notes,
    decimal StandardMaterialCost,
    decimal StandardLabourCost,
    decimal StandardOverheadCost,
    decimal StandardTotalCost,
    decimal ActualMaterialCost,
    decimal ActualLabourCost,
    decimal ActualOverheadCost,
    decimal ActualTotalCost,
    decimal UnitActualCost,
    Guid RequestedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReleasedAt,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyList<ProductionOrderOperationResponse> Operations,
    IReadOnlyList<ProductionOrderMaterialResponse> Materials);

public sealed record ProductionVarianceLineResponse(
    Guid ItemId,
    string ItemCode,
    string ItemName,
    decimal StandardQty,
    decimal ActualQty,
    decimal StandardQtyForOutput,
    decimal StandardUnitCost,
    decimal ActualUnitCost,
    decimal StandardCostForOutput,
    decimal ActualCost,
    decimal PriceVariance,
    decimal UsageVariance,
    decimal TotalVariance);

public sealed record ProductionVarianceResponse(
    Guid OrderId,
    string OrderNo,
    string Status,
    decimal QuantityPlanned,
    decimal QuantityGood,
    decimal QuantityScrap,
    decimal ScrapAllowancePercent,
    decimal StandardMaterialPerUnit,
    decimal StandardLabourPerUnit,
    decimal StandardOverheadPerUnit,
    decimal StandardCostPerUnit,
    decimal ActualMaterialCost,
    decimal ActualLabourCost,
    decimal ActualOverheadCost,
    decimal ActualTotalCost,
    decimal StandardMaterialForOutput,
    decimal StandardLabourForOutput,
    decimal StandardOverheadForOutput,
    decimal StandardTotalForOutput,
    decimal MaterialVariance,
    decimal PriceVariance,
    decimal UsageVariance,
    decimal YieldVariance,
    decimal LabourVariance,
    decimal OverheadVariance,
    decimal RateVariance,
    decimal TotalVariance,
    IReadOnlyList<ProductionVarianceLineResponse> Lines);

public sealed record MesPostbackRequest(
    Guid? ProductionOrderId,
    string? OrderNo,
    string Crew,
    int GoodCount,
    int RejectCount,
    decimal DowntimeMinutes,
    string? WorkCentre,
    DateTimeOffset? RecordedAt);

public sealed record MesPostbackResponse(
    Guid Id,
    Guid ProductionOrderId,
    string OrderNo,
    string Crew,
    string? WorkCentre,
    int GoodCount,
    int RejectCount,
    decimal DowntimeMinutes,
    DateTimeOffset RecordedAt);

public sealed record OeeRowResponse(
    Guid ProductionOrderId,
    string OrderNo,
    string Crew,
    int GoodCount,
    int RejectCount,
    decimal DowntimeMinutes,
    decimal PlannedMinutes,
    decimal QualityPercent,
    decimal AvailabilityPercent,
    decimal OeePercent);
