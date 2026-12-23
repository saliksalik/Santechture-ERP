using Santechture.Shared.Persistence;

namespace Santechture.Modules.Inventory.Entities;

public sealed class Item : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Category { get; set; } = "general";

    public string Uom { get; set; } = "EA";

    public string PurchaseUom { get; set; } = "EA";

    public decimal UomConversion { get; set; } = 1m;

    public decimal StandardCost { get; set; }

    public decimal PriceTolerancePercent { get; set; } = 2m;

    public decimal QuantityTolerancePercent { get; set; }

    public decimal MinStock { get; set; }

    public decimal MaxStock { get; set; }

    public decimal SafetyStock { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class Warehouse : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}

public sealed class Store : AuditableEntity
{
    public Guid WarehouseId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}

public sealed class Bin : AuditableEntity
{
    public Guid StoreId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}

public sealed class Batch : AuditableEntity
{
    public Guid ItemId { get; set; }

    public string BatchNo { get; set; } = string.Empty;

    public DateOnly? ExpiryDate { get; set; }
}

public sealed class StockLedgerEntry
{
    public long Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public Guid ItemId { get; set; }

    public Guid StoreId { get; set; }

    public Guid BinId { get; set; }

    public Guid? BatchId { get; set; }

    public string? BatchNo { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitCost { get; set; }

    public decimal ValueAdjustment { get; set; }

    public string Status { get; set; } = "unrestricted";

    public string SourceType { get; set; } = string.Empty;

    public Guid? SourceId { get; set; }

    public string SourceNo { get; set; } = string.Empty;

    public string? Notes { get; set; }

    public Guid? CreatedBy { get; set; }
}

public sealed class StockTransfer : AuditableEntity
{
    public string TransferNo { get; set; } = string.Empty;

    public Guid ItemId { get; set; }

    public Guid? BatchId { get; set; }

    public Guid FromStoreId { get; set; }

    public Guid FromBinId { get; set; }

    public Guid ToStoreId { get; set; }

    public Guid ToBinId { get; set; }

    public decimal Quantity { get; set; }

    public string ScanCode { get; set; } = string.Empty;

    public string Status { get; set; } = "pending";

    public Guid RequestedBy { get; set; }

    public Guid? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public string? Reason { get; set; }
}

public sealed class CycleCount : AuditableEntity
{
    public string CountNo { get; set; } = string.Empty;

    public Guid ItemId { get; set; }

    public Guid? BatchId { get; set; }

    public Guid StoreId { get; set; }

    public Guid BinId { get; set; }

    public decimal SystemQuantity { get; set; }

    public decimal CountedQuantity { get; set; }

    public string Status { get; set; } = "counted";

    public Guid CountedBy { get; set; }

    public Guid? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public string? Reason { get; set; }
}
