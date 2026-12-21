using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Santechture.Modules.Iam.Entities;
using Santechture.Shared.Security;

namespace Santechture.Modules.Iam.Security;

public sealed class AccessTokenIssuer(JwtKeyProvider keys, IOptions<JwtOptions> options)
{
    public (string Token, DateTimeOffset ExpiresAt) Issue(
        User user,
        Session session,
        IReadOnlyCollection<string> permissions,
        IReadOnlyCollection<string> roles)
    {
        var jwt = options.Value;
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(jwt.AccessTokenMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(keys.SigningKey, SecurityAlgorithms.RsaSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
                [JwtRegisteredClaimNames.Jti] = Guid.CreateVersion7().ToString(),
                [IamClaims.SessionId] = session.Id.ToString(),
                [IamClaims.SessionExpiresAt] = session.ExpiresAt.ToUnixTimeSeconds(),
                [IamClaims.Email] = user.Email,
                [IamClaims.Name] = user.FullName,
                [AppClaimTypes.Permission] = permissions.ToArray(),
                [AppClaimTypes.Role] = roles.ToArray()
            }
        };

        return (new JsonWebTokenHandler().CreateToken(descriptor), expiresAt);
    }
}
