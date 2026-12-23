namespace Santechture.Modules.Quality.Contracts;

public sealed record DefectCodeResponse(Guid Id, string Code, string Name, string Category, string Severity, bool IsActive);

public sealed record CreateDefectCodeRequest(string Code, string Name, string? Category, string? Severity);

public sealed record SamplingPlanResponse(
    Guid Id,
    string Code,
    string Name,
    int LotSizeFrom,
    int LotSizeTo,
    int SampleSize,
    int AcceptNumber,
    int RejectNumber,
    bool IsActive);

public sealed record CreateSamplingPlanRequest(
    string Code,
    string Name,
    int LotSizeFrom,
    int LotSizeTo,
    int SampleSize,
    int AcceptNumber,
    int RejectNumber);

public sealed record SampleSizeResponse(string PlanCode, string PlanName, int LotSize, int SampleSize, int AcceptNumber, int RejectNumber);

public sealed record InspectionTemplateItemResponse(Guid Id, int Sequence, string CheckPoint, bool Required);

public sealed record InspectionTemplateResponse(
    Guid Id,
    string Code,
    string Name,
    string StageCode,
    string? Description,
    bool IsActive,
    IReadOnlyList<InspectionTemplateItemResponse> Items);

public sealed record InspectionTemplateItemInput(int Sequence, string CheckPoint, bool? Required);

public sealed record CreateInspectionTemplateRequest(
    string Code,
    string Name,
    string StageCode,
    string? Description,
    IReadOnlyList<InspectionTemplateItemInput>? Items);

public sealed record InspectionResultResponse(Guid Id, string CheckPoint, string Result, string? MeasuredValue, string? Notes);

public sealed record InspectionResultInput(string CheckPoint, string Result, string? MeasuredValue, string? Notes);

public sealed record InspectionResponse(
    Guid Id,
    string InspectionNo,
    Guid? TemplateId,
    string? TemplateCode,
    string UnitSerial,
    string StageCode,
    string Status,
    string? Disposition,
    Guid? DefectCodeId,
    string? DefectCode,
    string? DefectName,
    Guid? NcmId,
    string? NcmNo,
    string? Notes,
    string? EvidenceName,
    Guid InspectorId,
    DateTimeOffset InspectedAt,
    DateTimeOffset CreatedAt,
    IReadOnlyList<InspectionResultResponse> Results);

public sealed record CreateInspectionRequest(
    string UnitSerial,
    string StageCode,
    Guid? TemplateId,
    Guid? DefectCodeId,
    string? Notes,
    string? EvidenceName,
    IReadOnlyList<InspectionResultInput>? Results);

public sealed record RecordDispositionRequest(string Disposition, string? Notes, Guid? DefectCodeId);

public sealed record CapaActionResponse(
    Guid Id,
    string CapaNo,
    Guid NcmId,
    string ActionType,
    string Description,
    string? RootCause,
    string Owner,
    DateOnly DueDate,
    string Status,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? ClosedAt,
    string? EvidenceName,
    string? ClosureNotes,
    DateTimeOffset CreatedAt);

public sealed record CreateCapaRequest(string ActionType, string Description, string? RootCause, string Owner, DateOnly DueDate);

public sealed record CloseCapaRequest(string? EvidenceName, string? ClosureNotes);

public sealed record NcmResponse(
    Guid Id,
    string NcmNo,
    Guid? InspectionId,
    string? InspectionNo,
    string? UnitSerial,
    string? StageCode,
    Guid? DefectCodeId,
    string? DefectCode,
    string? DefectName,
    string Title,
    string? Description,
    string? RootCause,
    string Status,
    string? Owner,
    DateTimeOffset RaisedAt,
    DateTimeOffset? ClosedAt,
    IReadOnlyList<CapaActionResponse> Capas);

public sealed record CreateNcmRequest(
    string Title,
    string? Description,
    Guid? InspectionId,
    string? UnitSerial,
    string? StageCode,
    Guid? DefectCodeId,
    string? Owner,
    string? RootCause);

public sealed record ParetoRow(string DefectCode, string DefectName, int Count, decimal Percent, decimal CumulativePercent);

public sealed record QualityParetoResponse(DateTimeOffset From, DateTimeOffset To, int Total, IReadOnlyList<ParetoRow> Rows);

public sealed record QualityTrendRow(DateOnly Date, int Inspections, int Failed, int Ncms);

public sealed record QualityAnalyticsResponse(
    int InspectionsTotal,
    int InspectionsPassed,
    decimal PassRatePercent,
    int OpenNcms,
    int CapasTotal,
    int CapasClosed,
    decimal CapaClosureRatePercent,
    IReadOnlyList<ParetoRow> Pareto,
    IReadOnlyList<QualityTrendRow> Trend);
