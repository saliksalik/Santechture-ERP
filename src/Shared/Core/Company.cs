namespace Santechture.Shared.Core;

public sealed class Company : Persistence.AuditableEntity
{
    public string Name { get; set; } = string.Empty;
}
