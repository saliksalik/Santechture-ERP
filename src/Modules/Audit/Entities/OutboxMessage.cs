namespace Santechture.Modules.Audit.Entities;

public sealed class OutboxMessage
{
    public long Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public string Type { get; set; } = string.Empty;

    public string Payload { get; set; } = "{}";

    public string Status { get; set; } = "pending";

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }
}
