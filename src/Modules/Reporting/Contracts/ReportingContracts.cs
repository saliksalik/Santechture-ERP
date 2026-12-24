namespace Santechture.Modules.Reporting.Contracts;

public sealed record ExecutiveMetricsResponse(
    decimal RevenueYtd,
    decimal ReceivableOutstanding,
    int OpenSalesOrders,
    int CreditHeldOrders,
    decimal ProcurementSpend,
    int OpenPurchaseOrders,
    int PendingThreeWayExceptions,
    decimal InventoryValue,
    int LowStockItems,
    int ExpiringSoonBatches,
    decimal AverageProductionYieldPercent,
    int OpenProductionOrders,
    decimal AverageMachineAvailabilityPercent,
    int OpenMaintenanceWorkOrders,
    decimal QualityPassRatePercent,
    int OpenNcms,
    decimal CapaClosureRatePercent,
    int TraceTotalUnits,
    int TraceWipUnits,
    int OpenTraceExceptions,
    int ScansToday,
    int DuplicateRejectionsToday);

public sealed record ExecutiveDashboardResponse(DateTimeOffset GeneratedAt, ExecutiveMetricsResponse Metrics);

public sealed record SpendByCategoryRow(string Category, decimal Amount);

public sealed record VendorSpendRow(Guid VendorId, string VendorCode, string VendorName, decimal TotalSpend, int PurchaseOrderCount);

public sealed record MatchExceptionRow(string Reason, int Count, decimal Amount);

public sealed record PurchaseOrderRow(string PoNo, string VendorName, string Status, decimal TotalAmount, DateTimeOffset OrderDate);

public sealed record ProcurementReportResponse(
    DateTimeOffset GeneratedAt,
    decimal TotalSpend,
    int PurchaseOrderCount,
    decimal? AveragePrToPoDays,
    decimal? MedianPrToPoDays,
    IReadOnlyList<SpendByCategoryRow> SpendByCategory,
    IReadOnlyList<VendorSpendRow> TopVendors,
    IReadOnlyList<MatchExceptionRow> MatchExceptions,
    IReadOnlyList<PurchaseOrderRow> PurchaseOrders);

public sealed record InventoryItemRow(
    Guid ItemId,
    string ItemCode,
    string ItemName,
    string Category,
    decimal OnHand,
    decimal Value,
    decimal MinStock,
    bool LowStock);

public sealed record ExpiringBatchRow(Guid ItemId, string ItemCode, string ItemName, string BatchNo, DateOnly ExpiryDate, decimal Quantity);

public sealed record InventoryReportResponse(
    DateTimeOffset GeneratedAt,
    decimal TotalValue,
    int SkuCount,
    int LowStockCount,
    int ExpiringSoonBatches,
    int ExpiredBatches,
    IReadOnlyList<InventoryItemRow> Items,
    IReadOnlyList<ExpiringBatchRow> ExpiringBatches);

public sealed record ProductionYieldRow(
    Guid OrderId,
    string OrderNo,
    string ItemCode,
    string ItemName,
    decimal QuantityPlanned,
    decimal QuantityGood,
    decimal QuantityScrap,
    decimal YieldPercent,
    decimal StandardTotalCost,
    decimal ActualTotalCost,
    string Status,
    DateTimeOffset? ReceivedAt);

public sealed record ProductionReportResponse(
    DateTimeOffset GeneratedAt,
    decimal AverageYieldPercent,
    int OrdersProduced,
    IReadOnlyList<ProductionYieldRow> Orders);
