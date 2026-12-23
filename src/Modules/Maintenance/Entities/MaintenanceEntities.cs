using Santechture.Shared.Persistence;

namespace Santechture.Modules.Maintenance.Entities;

public sealed class Asset : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = "equipment";

    public Guid? ParentId { get; set; }

    public string Criticality { get; set; } = "medium";

    public string Status { get; set; } = "operational";

    public string? Manufacturer { get; set; }

    public string? Model { get; set; }

    public string? SerialNo { get; set; }

    public DateOnly? InstalledAt { get; set; }

    public decimal OperatingHours { get; set; }

    public string? MonitoredMetric { get; set; }

    public decimal? AlertThreshold { get; set; }

    public string? ThresholdDirection { get; set; } = "above";

    public string? Notes { get; set; }
}

public sealed class MaintenanceWorkOrder : AuditableEntity
{
    public string WorkOrderNo { get; set; } = string.Empty;

    public Guid AssetId { get; set; }

    public string Type { get; set; } = "corrective";

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Priority { get; set; } = "medium";

    public string Status { get; set; } = "open";

    public DateOnly? ScheduledDate { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public decimal? ActualHours { get; set; }

    public decimal? DowntimeMinutes { get; set; }

    public string? FailureCode { get; set; }

    public string? CauseCode { get; set; }

    public string? RcaText { get; set; }

    public string? AssignedTo { get; set; }

    public decimal PartsCost { get; set; }

    public decimal LabourCost { get; set; }

    public string Source { get; set; } = "manual";

    public string? Notes { get; set; }

    public Guid CreatedBy { get; set; }

    public List<WorkOrderPart> Parts { get; set; } = [];
}

public sealed class WorkOrderPart
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid WorkOrderId { get; set; }

    public Guid ItemId { get; set; }

    public Guid StoreId { get; set; }

    public Guid BinId { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitCost { get; set; }

    public decimal TotalCost { get; set; }

    public string IssueNo { get; set; } = string.Empty;

    public DateTimeOffset IssuedAt { get; set; }

    public Guid IssuedBy { get; set; }
}

public sealed class PreventiveSchedule : AuditableEntity
{
    public Guid AssetId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? TaskDescription { get; set; }

    public int FrequencyDays { get; set; } = 90;

    public string Priority { get; set; } = "medium";

    public DateOnly NextDueAt { get; set; }

    public DateTimeOffset? LastGeneratedAt { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class SensorReading
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid AssetId { get; set; }

    public string Metric { get; set; } = string.Empty;

    public decimal Value { get; set; }

    public string? Unit { get; set; }

    public decimal? Threshold { get; set; }

    public string? Direction { get; set; }

    public bool Breached { get; set; }

    public Guid? WorkOrderId { get; set; }

    public DateTimeOffset RecordedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
