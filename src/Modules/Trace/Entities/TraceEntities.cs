using Santechture.Shared.Persistence;

namespace Santechture.Modules.Trace.Entities;

public sealed class TraceRoute : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;

    public List<TraceRouteStage> Stages { get; set; } = [];
}

public sealed class TraceRouteStage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid RouteId { get; set; }

    public int Sequence { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool RequiresInspection { get; set; }
}

public sealed class ProductRoute : AuditableEntity
{
    public Guid ProductItemId { get; set; }

    public Guid RouteId { get; set; }
}

public sealed class SerialPattern : AuditableEntity
{
    public string UnitType { get; set; } = string.Empty;

    public string Prefix { get; set; } = string.Empty;

    public string TypeCode { get; set; } = string.Empty;

    public int NextSequence { get; set; } = 1;

    public bool IsActive { get; set; } = true;
}

public sealed class TraceUnit : AuditableEntity
{
    public string UnitType { get; set; } = "device";

    public string Serial { get; set; } = string.Empty;

    public int SerialYear { get; set; }

    public int SequenceNumber { get; set; }

    public Guid? ProductItemId { get; set; }

    public Guid? ParentId { get; set; }

    public Guid? RouteId { get; set; }

    public string StageCode { get; set; } = string.Empty;

    public string Status { get; set; } = "active";

    public decimal Quantity { get; set; } = 1;

    public string Uom { get; set; } = "EA";

    public string? AssetTag { get; set; }

    public int? DeclaredQuantity { get; set; }

    public int? CountedQuantity { get; set; }

    public int LabelPrintCount { get; set; }

    public DateTimeOffset? LabelPrintedAt { get; set; }

    public DateTimeOffset StageEnteredAt { get; set; }
}

public sealed class ScanEvent
{
    public long Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public Guid UnitId { get; set; }

    public string UnitSerial { get; set; } = string.Empty;

    public string StageCode { get; set; } = string.Empty;

    public string ScanType { get; set; } = "in";

    public decimal Qty { get; set; } = 1;

    public string? DeviceId { get; set; }

    public string? Location { get; set; }

    public Guid? OperatorId { get; set; }

    public string Status { get; set; } = "ok";

    public string? OverrideReason { get; set; }

    public Guid? OverrideId { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public string? Payload { get; set; }
}

public sealed class TraceHold : AuditableEntity
{
    public string? UnitSerial { get; set; }

    public string? StageCode { get; set; }

    public string HoldType { get; set; } = "quality";

    public string Reason { get; set; } = string.Empty;

    public string Status { get; set; } = "active";

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? ReleasedAt { get; set; }

    public Guid? ReleasedBy { get; set; }

    public string? ReleaseReason { get; set; }
}

public sealed class TraceException : AuditableEntity
{
    public string ExceptionNo { get; set; } = string.Empty;

    public string? UnitSerial { get; set; }

    public string? StageCode { get; set; }

    public string ExceptionType { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;

    public string? DeviceId { get; set; }

    public string Status { get; set; } = "open";

    public string? ResolutionNotes { get; set; }

    public Guid? ResolvedBy { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }
}

public sealed class TraceOverride : AuditableEntity
{
    public string UnitSerial { get; set; } = string.Empty;

    public string StageCode { get; set; } = string.Empty;

    public string ScanType { get; set; } = "out";

    public string Outcome { get; set; } = "override";

    public string Reason { get; set; } = string.Empty;

    public string SecondApproverEmail { get; set; } = string.Empty;

    public Guid RequestedBy { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public long? ScanEventId { get; set; }
}

public sealed class SerialRange : AuditableEntity
{
    public string Prefix { get; set; } = string.Empty;

    public int Year { get; set; }

    public string FromSerial { get; set; } = string.Empty;

    public string ToSerial { get; set; } = string.Empty;

    public int FromSequence { get; set; }

    public int ToSequence { get; set; }

    public int Count { get; set; }

    public Guid? ProductItemId { get; set; }
}

public sealed class DecommissionRecord : AuditableEntity
{
    public Guid UnitId { get; set; }

    public string UnitSerial { get; set; } = string.Empty;

    public string WitnessName { get; set; } = string.Empty;

    public string ApproverEmail { get; set; } = string.Empty;

    public Guid ApprovedBy { get; set; }

    public string Reason { get; set; } = string.Empty;

    public string Disposition { get; set; } = "scrap";

    public string? Notes { get; set; }

    public DateTimeOffset DecommissionedAt { get; set; }
}

public sealed class StageReconciliation : AuditableEntity
{
    public Guid RouteId { get; set; }

    public string StageCode { get; set; } = string.Empty;

    public int InCount { get; set; }

    public int OutCount { get; set; }
}
