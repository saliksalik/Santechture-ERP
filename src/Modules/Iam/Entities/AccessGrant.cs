using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Entities;

public sealed class AccessGrant : AuditableEntity
{
    public Guid UserId { get; set; }

    public Guid PermissionId { get; set; }

    public DateTimeOffset ValidFrom { get; set; }

    public DateTimeOffset ValidTo { get; set; }
}
