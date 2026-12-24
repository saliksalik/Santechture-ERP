using Santechture.Shared.Persistence;

namespace Santechture.Modules.Reporting.Entities;

public sealed class ReportingSnapshot : AuditableEntity
{
    public string Key { get; set; } = string.Empty;

    public string Payload { get; set; } = "{}";

    public DateTimeOffset RefreshedAt { get; set; }
}
