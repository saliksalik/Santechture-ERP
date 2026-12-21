namespace Santechture.Modules.Iam.Security;

public sealed class PasswordPolicyOptions
{
    public const string SectionName = "Iam:PasswordPolicy";

    public int MinLength { get; set; } = 12;

    public int MaxLength { get; set; } = 128;

    public bool RequireUppercase { get; set; } = true;

    public bool RequireLowercase { get; set; } = true;

    public bool RequireDigit { get; set; } = true;

    public bool RequireSymbol { get; set; } = true;

    public int ExpiryDays { get; set; } = 90;

    public int HistoryCount { get; set; } = 5;

    public int MaxFailedAttempts { get; set; } = 5;

    public int LockoutMinutes { get; set; } = 15;
}
