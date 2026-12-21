using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Entities;

public sealed class SodRule : AuditableEntity
{
    public string PermissionA { get; set; } = string.Empty;

    public string PermissionB { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;
}
