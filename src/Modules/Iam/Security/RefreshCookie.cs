using Microsoft.AspNetCore.Http;

namespace Santechture.Modules.Iam.Security;

internal static class RefreshCookie
{
    public const string Name = "santechture.refresh";

    private const string CookiePath = "/api/v1/auth";

    public static void Write(HttpContext context, string token, DateTimeOffset expiresAt)
    {
        context.Response.Cookies.Append(Name, token, CreateOptions(context, expiresAt));
    }

    public static void Delete(HttpContext context)
    {
        context.Response.Cookies.Delete(Name, CreateOptions(context, expiresAt: null));
    }

    private static CookieOptions CreateOptions(HttpContext context, DateTimeOffset? expiresAt) =>
        new()
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = expiresAt
        };
}
