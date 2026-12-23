using Santechture.Shared.Persistence;

namespace Santechture.Modules.Finance.Entities;

public sealed class Account : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = "expense";

    public bool IsActive { get; set; } = true;
}

public sealed class FiscalPeriod : AuditableEntity
{
    public int Year { get; set; }

    public int Month { get; set; }

    public string Status { get; set; } = "open";

    public DateTimeOffset? ClosedAt { get; set; }

    public Guid? ClosedBy { get; set; }

    public string? CloseReason { get; set; }
}

public sealed class Budget : AuditableEntity
{
    public int FiscalYear { get; set; }

    public string CostCentre { get; set; } = string.Empty;

    public Guid AccountId { get; set; }

    public decimal Amount { get; set; }
}

public sealed class TaxRule : AuditableEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public decimal RatePercent { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class Journal : AuditableEntity
{
    public string JournalNo { get; set; } = string.Empty;

    public DateTimeOffset JournalDate { get; set; }

    public int FiscalYear { get; set; }

    public int FiscalMonth { get; set; }

    public string SourceType { get; set; } = string.Empty;

    public Guid? SourceId { get; set; }

    public string SourceNo { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Status { get; set; } = "posted";

    public List<JournalLine> Lines { get; set; } = [];
}

public sealed class JournalLine
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid JournalId { get; set; }

    public Guid AccountId { get; set; }

    public string? CostCentre { get; set; }

    public string Description { get; set; } = string.Empty;

    public decimal Debit { get; set; }

    public decimal Credit { get; set; }
}
