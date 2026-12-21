using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Santechture.Modules.Iam.Security;

public sealed class JwtKeyProvider : IDisposable
{
    private readonly RSA _rsa;

    public JwtKeyProvider(IOptions<JwtOptions> options, ILogger<JwtKeyProvider> logger)
    {
        _rsa = RSA.Create();
        var jwt = options.Value;

        if (!string.IsNullOrWhiteSpace(jwt.SigningKeyPem))
        {
            _rsa.ImportFromPem(jwt.SigningKeyPem);
        }
        else if (!string.IsNullOrWhiteSpace(jwt.SigningKeyPath) && File.Exists(jwt.SigningKeyPath))
        {
            _rsa.ImportFromPem(File.ReadAllText(jwt.SigningKeyPath));
        }
        else
        {
            _rsa.KeySize = 2048;
            logger.LogWarning(
                "No JWT signing key configured (Iam:Jwt:SigningKeyPem or Iam:Jwt:SigningKeyPath); using an ephemeral in-memory RSA key");
        }

        SigningKey = new RsaSecurityKey(_rsa)
        {
            KeyId = Convert.ToHexString(SHA256.HashData(_rsa.ExportSubjectPublicKeyInfo()))[..16].ToLowerInvariant()
        };
    }

    public RsaSecurityKey SigningKey { get; }

    public void Dispose() => _rsa.Dispose();
}
