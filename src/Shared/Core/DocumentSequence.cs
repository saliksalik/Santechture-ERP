namespace Santechture.Shared.Core;

public sealed class DocumentSequence
{
    public string DocType { get; set; } = string.Empty;

    public int Year { get; set; }

    public long LastNumber { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
