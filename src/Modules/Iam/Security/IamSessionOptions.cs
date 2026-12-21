namespace Santechture.Modules.Iam.Security;

public sealed class IamSessionOptions
{
    public const string SectionName = "Iam:Sessions";

    public int IdleMinutes { get; set; } = 30;

    public int AbsoluteHours { get; set; } = 8;

    public int MaxConcurrent { get; set; } = 3;

    public int RefreshTokenDays { get; set; } = 7;
}
