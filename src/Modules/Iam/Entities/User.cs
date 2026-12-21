using Santechture.Shared.Persistence;

namespace Santechture.Modules.Iam.Entities;

public sealed class User : AuditableEntity
{
    public string Email { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public DateTimeOffset PasswordChangedAt { get; set; }

    public bool MustChangePassword { get; set; }

    public bool IsActive { get; set; } = true;

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
