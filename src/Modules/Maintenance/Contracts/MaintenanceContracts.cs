namespace Santechture.Modules.Maintenance.Contracts;

public sealed record AssetResponse(
    Guid Id,
    string Code,
    string Name,
    string Type,
    Guid? ParentId,
    string? ParentCode,
    string Criticality,
    string Status,
    string? Manufacturer,
    string? Model,
    string? SerialNo,
    DateOnly? InstalledAt,
    decimal OperatingHours,
    string? MonitoredMetric,
    decimal? AlertThreshold,
    string? ThresholdDirection,
    string? Notes,
    DateTimeOffset CreatedAt);

public sealed record CreateAssetRequest(
    string Code,
    string Name,
    string Type,
    Guid? ParentId,
    string? Criticality,
    string? Status,
    string? Manufacturer,
    string? Model,
    string? SerialNo,
    DateOnly? InstalledAt,
    decimal? OperatingHours,
    string? MonitoredMetric,
    decimal? AlertThreshold,
    string? ThresholdDirection,
    string? Notes);

public sealed record UpdateAssetRequest(
    string? Criticality,
    string? Status,
    decimal? OperatingHours,
    string? MonitoredMetric,
    decimal? AlertThreshold,
    string? ThresholdDirection,
    string? Notes);

public sealed record WorkOrderPartResponse(
    Guid Id,
    Guid ItemId,
    string ItemCode,
    string ItemName,
    Guid StoreId,
    Guid BinId,
    decimal Quantity,
    decimal UnitCost,
    decimal TotalCost,
    string IssueNo,
    DateTimeOffset IssuedAt);

public sealed record MaintenanceWorkOrderResponse(
    Guid Id,
    string WorkOrderNo,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string Type,
    string Title,
    string? Description,
    string Priority,
    string Status,
    DateOnly? ScheduledDate,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? ClosedAt,
    decimal? ActualHours,
    decimal? DowntimeMinutes,
    string? FailureCode,
    string? CauseCode,
    string? RcaText,
    string? AssignedTo,
    decimal PartsCost,
    decimal LabourCost,
    decimal TotalCost,
    string Source,
    string? Notes,
    DateTimeOffset CreatedAt,
    IReadOnlyList<WorkOrderPartResponse> Parts);

public sealed record CreateWorkOrderRequest(
    Guid AssetId,
    string Type,
    string Title,
    string? Description,
    string? Priority,
    DateOnly? ScheduledDate,
    string? AssignedTo);

public sealed record IssuePartRequest(Guid ItemId, Guid StoreId, Guid BinId, decimal Quantity, string? Notes);

public sealed record CompleteWorkOrderRequest(
    decimal? ActualHours,
    decimal? DowntimeMinutes,
    string? FailureCode,
    string? CauseCode,
    string? RcaText,
    string? Notes);

public sealed record PreventiveScheduleResponse(
    Guid Id,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string Name,
    string? TaskDescription,
    int FrequencyDays,
    string Priority,
    DateOnly NextDueAt,
    DateTimeOffset? LastGeneratedAt,
    bool IsActive);

public sealed record CreatePreventiveScheduleRequest(
    Guid AssetId,
    string Name,
    string? TaskDescription,
    int FrequencyDays,
    string? Priority,
    DateOnly? NextDueAt);

public sealed record RunPreventiveResponse(int GeneratedCount, IReadOnlyList<MaintenanceWorkOrderResponse> Generated);

public sealed record SensorReadingRequest(
    Guid? AssetId,
    string? AssetCode,
    string Metric,
    decimal Value,
    string? Unit,
    DateTimeOffset? RecordedAt);

public sealed record SensorReadingResponse(
    Guid Id,
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string Metric,
    decimal Value,
    string? Unit,
    decimal? Threshold,
    string? Direction,
    bool Breached,
    Guid? WorkOrderId,
    string? WorkOrderNo,
    DateTimeOffset RecordedAt);

public sealed record AssetReliabilityRow(
    Guid AssetId,
    string AssetCode,
    string AssetName,
    string Type,
    string Criticality,
    string Status,
    decimal OperatingHours,
    int Breakdowns,
    decimal DowntimeHours,
    decimal? MtbfHours,
    decimal MttrHours,
    decimal AvailabilityPercent,
    int PreventiveTotal,
    int PreventiveOnTime,
    decimal PreventiveCompliancePercent,
    decimal MaintenanceCost,
    int OpenWorkOrders);

public sealed record ReliabilityResponse(
    IReadOnlyList<AssetReliabilityRow> Assets,
    decimal AverageAvailabilityPercent,
    decimal PreventiveCompliancePercent,
    decimal TotalMaintenanceCost,
    int OpenWorkOrders,
    int TotalBreakdowns);
