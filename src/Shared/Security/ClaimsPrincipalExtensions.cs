using System.Security.Claims;

namespace Santechture.Shared.Security;

public static class ClaimsPrincipalExtensions
{
    public static bool TryGetUserId(this ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirst(AppClaimTypes.Subject)?.Value, out userId);

    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        principal.TryGetUserId(out var userId)
            ? userId
            : throw new InvalidOperationException("Authenticated principal is missing the subject claim.");

    public static List<string> GetPermissions(this ClaimsPrincipal principal) =>
        principal.FindAll(AppClaimTypes.Permission).Select(claim => claim.Value).ToList();
}
