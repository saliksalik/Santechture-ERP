namespace Santechture.Modules.Iam.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Iam:Jwt";

    public string Issuer { get; set; } = "santechture";

    public string Audience { get; set; } = "santechture-api";

    public int AccessTokenMinutes { get; set; } = 15;

    public string? SigningKeyPem { get; set; }

    public string? SigningKeyPath { get; set; }
}
