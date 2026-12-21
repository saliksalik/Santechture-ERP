using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Entities;

public sealed class ApiKey : AuditableEntity
{
    public string Name { get; set; } = string.Empty;

    public string KeyHash { get; set; } = string.Empty;

    public string Scopes { get; set; } = "[]";

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }
}
