using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Entities;

public sealed class Permission : AuditableEntity
{
    public string Key { get; set; } = string.Empty;

    public string? Description { get; set; }
}
