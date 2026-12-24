namespace Santechture.Modules.Trace.Contracts;

public sealed record RouteStageResponse(Guid Id, int Sequence, string Code, string Name, bool RequiresInspection);

public sealed record TraceRouteResponse(Guid Id, string Code, string Name, string? Description, bool IsActive, IReadOnlyList<RouteStageResponse> Stages);

public sealed record RouteStageInput(int Sequence, string Code, string Name, bool? RequiresInspection);

public sealed record CreateRouteRequest(string Code, string Name, string? Description, IReadOnlyList<RouteStageInput>? Stages);

public sealed record ProductRouteResponse(Guid Id, Guid ProductItemId, string ProductCode, string ProductName, Guid RouteId, string RouteCode, string RouteName);

public sealed record SetProductRouteRequest(string ProductCode, string RouteCode);

public sealed record SerialPatternResponse(Guid Id, string UnitType, string Prefix, string TypeCode, int NextSequence, bool IsActive);

public sealed record TraceUnitSummary(
    Guid Id,
    string UnitType,
    string Serial,
    int SerialYear,
    string SerialPayload,
    string Status,
    string StageCode,
    Guid? ParentId,
    string? ParentSerial,
    Guid? ProductItemId,
    string? ProductCode,
    string? ProductName,
    Guid? RouteId,
    string? RouteCode,
    decimal Quantity,
    string Uom,
    string? AssetTag,
    int LabelPrintCount,
    DateTimeOffset? LabelPrintedAt,
    DateTimeOffset StageEnteredAt);

public sealed record ScanEventResponse(
    long Id,
    DateTimeOffset OccurredAt,
    Guid UnitId,
    string UnitSerial,
    string StageCode,
    string ScanType,
    decimal Qty,
    string? DeviceId,
    string? Location,
    Guid? OperatorId,
    string Status,
    string? OverrideReason,
    Guid? OverrideId,
    string? Payload);

public sealed record SerialRangeResponse(
    Guid Id,
    string Prefix,
    int Year,
    string FromSerial,
    string ToSerial,
    int FromSequence,
    int ToSequence,
    int Count,
    string? ProductCode);

public sealed record TraceUnitDetailResponse(
    TraceUnitSummary Unit,
    IReadOnlyList<TraceUnitSummary> Ancestors,
    IReadOnlyList<TraceUnitSummary> Children,
    IReadOnlyList<ScanEventResponse> Events,
    SerialRangeResponse? AssetSerialRange);

public sealed record ReceiveSupplierCartonRequest(
    string? CartonSerial,
    string ProductCode,
    int DeclaredQuantity,
    int CountedQuantity,
    string? SupplierName,
    string? Location,
    int? Year);

public sealed record ReceiptResponse(
    Guid CartonId,
    string CartonSerial,
    string CartonPayload,
    string ProductCode,
    string? ProductName,
    int DeclaredQuantity,
    int CountedQuantity,
    bool HasDiscrepancy,
    string? ExceptionNo,
    string StageCode,
    string? SupplierName,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<TraceUnitSummary> Children);

public sealed record PrintLabelsRequest(IReadOnlyList<string> Serials, string? Reason);

public sealed record LabelResponse(
    string Serial,
    string UnitType,
    string UnitName,
    int PrintCount,
    bool IsReprint,
    string Payload,
    string QrText,
    DateTimeOffset PrintedAt);

public sealed record ScanRequest(
    string Serial,
    string? StageCode,
    string ScanType,
    int? Year,
    string? DeviceId,
    string? Location,
    IReadOnlyList<string>? ChildSerials);

public sealed record ScanResponse(
    long EventId,
    DateTimeOffset OccurredAt,
    string UnitSerial,
    string UnitType,
    string StageCode,
    string ScanType,
    string EventStatus,
    string UnitStatus,
    string? AssetTag,
    string? NextStageCode,
    int AffectedUnits,
    string? Message);

public sealed record BatchScanItem(
    string Serial,
    string? StageCode,
    string ScanType,
    int? Year,
    string? DeviceId,
    string? Location,
    IReadOnlyList<string>? ChildSerials,
    string? IdempotencyKey);

public sealed record BatchScanRequest(IReadOnlyList<BatchScanItem> Items);

public sealed record BatchScanItemResult(int Index, string Serial, bool Success, ScanResponse? Result, string? ErrorCode, string? Error);

public sealed record BatchScanResponse(int Total, int Succeeded, int Failed, IReadOnlyList<BatchScanItemResult> Results);

public sealed record HoldResponse(
    Guid Id,
    string? UnitSerial,
    string? StageCode,
    string HoldType,
    string Reason,
    string Status,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReleasedAt,
    string? ReleaseReason);

public sealed record CreateHoldRequest(string? UnitSerial, string? StageCode, string HoldType, string Reason);

public sealed record ReleaseHoldRequest(string ReleaseReason);

public sealed record TraceExceptionResponse(
    Guid Id,
    string ExceptionNo,
    string? UnitSerial,
    string? StageCode,
    string ExceptionType,
    string Message,
    string? DeviceId,
    string Status,
    string? ResolutionNotes,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt);

public sealed record ResolveExceptionRequest(string ResolutionNotes);

public sealed record OverrideRequest(
    string UnitSerial,
    int? Year,
    string? StageCode,
    string? ScanType,
    string Reason,
    string SecondApproverEmail);

public sealed record OverrideResponse(
    Guid Id,
    string UnitSerial,
    string StageCode,
    string ScanType,
    string Outcome,
    string Reason,
    string SecondApproverEmail,
    Guid RequestedBy,
    DateTimeOffset RequestedAt,
    ScanResponse? Scan);

public sealed record CreateDecommissionRequest(
    string UnitSerial,
    int? Year,
    string WitnessName,
    string ApproverEmail,
    string Reason,
    string Disposition,
    string? Notes);

public sealed record DecommissionRecordResponse(
    Guid Id,
    Guid UnitId,
    string UnitSerial,
    string UnitType,
    string WitnessName,
    string ApproverEmail,
    string Reason,
    string Disposition,
    string? Notes,
    DateTimeOffset DecommissionedAt,
    string FinalStageCode,
    IReadOnlyList<string> DecommissionedChildSerials);

public sealed record CreateUnitRequest(
    string UnitType,
    string? Serial,
    string? ProductCode,
    int? Year,
    IReadOnlyList<string>? ChildSerials);

public sealed record StageFunnelRow(
    string StageCode,
    string StageName,
    int Sequence,
    bool RequiresInspection,
    int InCount,
    int OutCount,
    int Wip,
    int HoldCount);

public sealed record ReconciliationRow(string StageCode, string StageName, int InCount, int OutCount, int Wip, int Variance);

public sealed record ControlTowerKpis(
    int TotalUnits,
    int WipUnits,
    int OpenExceptions,
    int ActiveHolds,
    int ScansToday,
    int DuplicateRejections);

public sealed record LiveScanEventResponse(
    long EventId,
    DateTimeOffset OccurredAt,
    string UnitSerial,
    string UnitType,
    string StageCode,
    string ScanType,
    string Status,
    string? DeviceId);

public sealed record ControlTowerResponse(
    string RouteCode,
    string RouteName,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<StageFunnelRow> Stages,
    IReadOnlyList<ReconciliationRow> Reconciliation,
    ControlTowerKpis Kpis,
    IReadOnlyList<LiveScanEventResponse> LiveFeed);

public sealed record ReconciliationResponse(
    string RouteCode,
    string RouteName,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ReconciliationRow> Rows);
