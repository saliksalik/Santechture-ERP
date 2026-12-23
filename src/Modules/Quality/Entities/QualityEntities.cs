using Santechture.Shared.Persistence;

namespace Santechture.Modules.Quality.Entities;

public sealed class DefectCode : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Category { get; set; } = "process";

    public string Severity { get; set; } = "major";

    public bool IsActive { get; set; } = true;
}

public sealed class SamplingPlan : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int LotSizeFrom { get; set; }

    public int LotSizeTo { get; set; }

    public int SampleSize { get; set; }

    public int AcceptNumber { get; set; }

    public int RejectNumber { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class InspectionTemplate : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string StageCode { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;

    public List<InspectionTemplateItem> Items { get; set; } = [];
}

public sealed class InspectionTemplateItem
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TemplateId { get; set; }

    public int Sequence { get; set; }

    public string CheckPoint { get; set; } = string.Empty;

    public bool Required { get; set; } = true;
}

public sealed class Inspection : AuditableEntity
{
    public string InspectionNo { get; set; } = string.Empty;

    public Guid? TemplateId { get; set; }

    public string? TemplateCode { get; set; }

    public string UnitSerial { get; set; } = string.Empty;

    public string StageCode { get; set; } = string.Empty;

    public string Status { get; set; } = "completed";

    public string? Disposition { get; set; }

    public Guid? DefectCodeId { get; set; }

    public Guid? NcmId { get; set; }

    public string? NcmNo { get; set; }

    public string? Notes { get; set; }

    public string? EvidenceName { get; set; }

    public Guid InspectorId { get; set; }

    public DateTimeOffset InspectedAt { get; set; }

    public List<InspectionResult> Results { get; set; } = [];
}

public sealed class InspectionResult
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid InspectionId { get; set; }

    public string CheckPoint { get; set; } = string.Empty;

    public string Result { get; set; } = "pass";

    public string? MeasuredValue { get; set; }

    public string? Notes { get; set; }
}

public sealed class NonConformance : AuditableEntity
{
    public string NcmNo { get; set; } = string.Empty;

    public Guid? InspectionId { get; set; }

    public string? InspectionNo { get; set; }

    public string? UnitSerial { get; set; }

    public string? StageCode { get; set; }

    public Guid? DefectCodeId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? RootCause { get; set; }

    public string Status { get; set; } = "open";

    public string? Owner { get; set; }

    public Guid RaisedBy { get; set; }

    public DateTimeOffset RaisedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public List<CapaAction> Capas { get; set; } = [];
}

public sealed class CapaAction : AuditableEntity
{
    public string CapaNo { get; set; } = string.Empty;

    public Guid NcmId { get; set; }

    public string ActionType { get; set; } = "corrective";

    public string Description { get; set; } = string.Empty;

    public string? RootCause { get; set; }

    public string Owner { get; set; } = string.Empty;

    public DateOnly DueDate { get; set; }

    public string Status { get; set; } = "open";

    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public string? EvidenceName { get; set; }

    public string? ClosureNotes { get; set; }
}
