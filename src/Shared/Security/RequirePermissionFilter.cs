using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Santechture.Shared.Errors;

namespace Santechture.Shared.Security;

public sealed class RequirePermissionFilter(string permission) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (!context.HttpContext.User.HasClaim(AppClaimTypes.Permission, permission))
        {
            throw new AppException(
                ErrorCodes.Forbidden,
                StatusCodes.Status403Forbidden,
                "Forbidden",
                $"Missing permission '{permission}'.");
        }

        return await next(context);
    }
}

public static class EndpointPermissionExtensions
{
    public static RouteHandlerBuilder RequirePermission(this RouteHandlerBuilder builder, string permission) =>
        builder.AddEndpointFilter(new RequirePermissionFilter(permission));
}
