using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Entities;

public sealed class Role : AuditableEntity
{
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }
}
