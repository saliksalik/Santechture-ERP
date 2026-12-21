namespace Santechture.Modules.Iam.Entities;

public sealed class MfaSecret
{
    public Guid UserId { get; set; }

    public string SecretEncrypted { get; set; } = string.Empty;

    public string RecoveryCodeHashes { get; set; } = "[]";

    public DateTimeOffset? ConfirmedAt { get; set; }
}
