using Santechture.Shared.Persistence;

namespace Santechture.Modules.Production.Entities;

public sealed class WorkCentre : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public decimal HourlyRate { get; set; }

    public decimal OverheadRatePerHour { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class Bom : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public Guid ProductItemId { get; set; }

    public string Route { get; set; } = "standard";

    public string ProjectType { get; set; } = "standard";

    public decimal ScrapPercent { get; set; }

    public bool IsActive { get; set; } = true;

    public decimal StandardMaterialCost { get; set; }

    public decimal StandardLabourCost { get; set; }

    public decimal StandardOverheadCost { get; set; }

    public decimal StandardTotalCost { get; set; }

    public DateTimeOffset? RolledUpAt { get; set; }

    public List<BomLine> Lines { get; set; } = [];

    public List<BomOperation> Operations { get; set; } = [];
}

public sealed class BomLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BomId { get; set; }

    public Guid ItemId { get; set; }

    public decimal Quantity { get; set; }
}

public sealed class BomOperation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid BomId { get; set; }

    public int Sequence { get; set; }

    public string Name { get; set; } = string.Empty;

    public Guid WorkCentreId { get; set; }

    public decimal StandardMinutes { get; set; }
}

public sealed class ProductionOrder : AuditableEntity
{
    public string OrderNo { get; set; } = string.Empty;

    public Guid BomId { get; set; }

    public Guid ItemId { get; set; }

    public string Route { get; set; } = "standard";

    public string ProjectType { get; set; } = "standard";

    public decimal QuantityPlanned { get; set; }

    public decimal QuantityGood { get; set; }

    public decimal QuantityScrap { get; set; }

    public string Status { get; set; } = "planned";

    public Guid StoreId { get; set; }

    public Guid BinId { get; set; }

    public string CostCentre { get; set; } = "CC-OPS";

    public DateOnly? DueDate { get; set; }

    public string? Notes { get; set; }

    public Guid RequestedBy { get; set; }

    public Guid? ReleasedBy { get; set; }

    public DateTimeOffset? ReleasedAt { get; set; }

    public DateTimeOffset? ReceivedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public decimal ScrapAllowancePercent { get; set; }

    public decimal StandardMaterialCost { get; set; }

    public decimal StandardLabourCost { get; set; }

    public decimal StandardOverheadCost { get; set; }

    public decimal StandardTotalCost { get; set; }

    public decimal ActualMaterialCost { get; set; }

    public decimal ActualLabourCost { get; set; }

    public decimal ActualOverheadCost { get; set; }

    public decimal ActualTotalCost { get; set; }

    public List<ProductionOrderMaterial> Materials { get; set; } = [];

    public List<ProductionOrderOperation> Operations { get; set; } = [];
}

public sealed class ProductionOrderMaterial
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid OrderId { get; set; }

    public Guid ItemId { get; set; }

    public decimal QuantityPerUnit { get; set; }

    public decimal RequiredQuantity { get; set; }

    public decimal IssuedQuantity { get; set; }

    public decimal StandardUnitCost { get; set; }

    public decimal IssuedCost { get; set; }
}

public sealed class ProductionOrderOperation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid OrderId { get; set; }

    public int Sequence { get; set; }

    public string Name { get; set; } = string.Empty;

    public Guid WorkCentreId { get; set; }

    public string WorkCentreCode { get; set; } = string.Empty;

    public decimal StandardMinutes { get; set; }

    public decimal LabourRate { get; set; }

    public decimal OverheadRate { get; set; }

    public decimal? ActualMinutes { get; set; }

    public decimal LabourCost { get; set; }

    public decimal OverheadCost { get; set; }

    public string Status { get; set; } = "pending";

    public DateTimeOffset? ConfirmedAt { get; set; }

    public Guid? ConfirmedBy { get; set; }
}

public sealed class MesPostback : AuditableEntity
{
    public Guid ProductionOrderId { get; set; }

    public string OrderNo { get; set; } = string.Empty;

    public string Crew { get; set; } = string.Empty;

    public string? WorkCentre { get; set; }

    public int GoodCount { get; set; }

    public int RejectCount { get; set; }

    public decimal DowntimeMinutes { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
