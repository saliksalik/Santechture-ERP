using Santechture.Modules.Inventory.Entities;

namespace Santechture.Modules.Inventory.Contracts;

public sealed record ItemResponse(
    Guid Id,
    string Code,
    string Name,
    string Category,
    string Uom,
    string PurchaseUom,
    decimal UomConversion,
    decimal StandardCost,
    decimal PriceTolerancePercent,
    decimal QuantityTolerancePercent,
    decimal MinStock,
    decimal MaxStock,
    decimal SafetyStock,
    bool IsActive);

public sealed record CreateItemRequest(
    string Code,
    string Name,
    string Category,
    string Uom,
    string? PurchaseUom,
    decimal? UomConversion,
    decimal StandardCost,
    decimal? PriceTolerancePercent,
    decimal? QuantityTolerancePercent,
    decimal MinStock,
    decimal MaxStock,
    decimal SafetyStock);

public sealed record CreateWarehouseRequest(string Code, string Name);

public sealed record CreateStoreRequest(Guid WarehouseId, string Code, string Name);

public sealed record CreateBinRequest(Guid StoreId, string Code, string Name);

public sealed record BinNode(Guid Id, Guid StoreId, string Code, string Name);

public sealed record StoreNode(Guid Id, Guid WarehouseId, string Code, string Name, IReadOnlyList<BinNode> Bins);

public sealed record WarehouseNode(Guid Id, string Code, string Name, IReadOnlyList<StoreNode> Stores);

public sealed record StockOnHandRow(
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string Uom,
    Guid StoreId,
    string StoreCode,
    string StoreName,
    Guid BinId,
    string BinCode,
    Guid? BatchId,
    string? BatchNo,
    DateOnly? ExpiryDate,
    string Status,
    decimal Quantity,
    decimal Value,
    decimal AverageCost);

public sealed record StockLedgerRow(
    long Id,
    DateTimeOffset OccurredAt,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    Guid StoreId,
    string StoreCode,
    string StoreName,
    Guid BinId,
    string BinCode,
    Guid? BatchId,
    string? BatchNo,
    decimal Quantity,
    decimal UnitCost,
    decimal ValueAdjustment,
    string Status,
    string SourceType,
    Guid? SourceId,
    string SourceNo,
    string? Notes);

public sealed record StockLedgerPage(IReadOnlyList<StockLedgerRow> Items, long Total, int Page, int PageSize);

public sealed record IssueStockRequest(Guid ItemId, Guid StoreId, Guid? BinId, decimal Quantity, string? Mode, string? CostCentre, string? Notes);

public sealed record IssueLine(Guid? BatchId, string? BatchNo, DateOnly? ExpiryDate, Guid BinId, decimal Quantity, decimal UnitCost, decimal Cost);

public sealed record IssueStockResponse(string IssueNo, IReadOnlyList<IssueLine> Lines, decimal TotalCost, Guid? JournalId);

public sealed record ChangeStockStatusRequest(
    Guid ItemId,
    Guid StoreId,
    Guid BinId,
    Guid? BatchId,
    string FromStatus,
    string ToStatus,
    decimal Quantity,
    string Reason);

public sealed record CreateTransferRequest(
    Guid ItemId,
    Guid? BatchId,
    Guid FromStoreId,
    Guid FromBinId,
    Guid ToStoreId,
    Guid ToBinId,
    decimal Quantity,
    string ScanCode,
    string? Reason);

public sealed record TransferResponse(
    Guid Id,
    string TransferNo,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    Guid? BatchId,
    string? BatchNo,
    Guid FromStoreId,
    string FromStoreCode,
    Guid FromBinId,
    string FromBinCode,
    Guid ToStoreId,
    string ToStoreCode,
    Guid ToBinId,
    string ToBinCode,
    decimal Quantity,
    string ScanCode,
    string Status,
    string? Reason,
    DateTimeOffset? ApprovedAt);

public sealed record CreateCycleCountRequest(Guid ItemId, Guid? BatchId, Guid StoreId, Guid BinId, decimal CountedQuantity);

public sealed record ApproveCycleCountAction(string? Reason);

public sealed record CycleCountResponse(
    Guid Id,
    string CountNo,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    Guid? BatchId,
    string? BatchNo,
    Guid StoreId,
    string StoreCode,
    Guid BinId,
    string BinCode,
    decimal SystemQuantity,
    decimal CountedQuantity,
    decimal Variance,
    string Status,
    string? Reason,
    DateTimeOffset? ApprovedAt);

public sealed record ReplenishmentSuggestion(
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string Uom,
    decimal OnHand,
    decimal MinStock,
    decimal SafetyStock,
    decimal MaxStock,
    decimal SuggestedQuantity,
    decimal EstimatedCost);

public sealed record InventoryAlertResponse(
    string Type,
    string Severity,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string? BatchNo,
    string? StoreCode,
    string Message,
    decimal Quantity,
    DateOnly? ExpiryDate);

public sealed record StockReceiptRequest(
    Guid ItemId,
    Guid StoreId,
    Guid BinId,
    string? BatchNo,
    DateOnly? ExpiryDate,
    decimal Quantity,
    decimal UnitCost,
    string Status,
    string SourceType,
    Guid? SourceId,
    string SourceNo,
    string? Notes,
    Guid? CreatedBy);

public sealed record LandedCostApplication(Guid ItemId, Guid StoreId, Guid BinId, Guid? BatchId, string? BatchNo, decimal Amount);

public sealed record LayerBalance(
    Guid? BatchId,
    string? BatchNo,
    DateOnly? ExpiryDate,
    Guid StoreId,
    Guid BinId,
    decimal Quantity,
    decimal Value,
    long FirstInboundId)
{
    public decimal AverageCost => Quantity > 0 ? Math.Round(Value / Quantity, 4) : 0m;
}
