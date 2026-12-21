using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Shared.Errors;

namespace Santechture.Modules.Iam.Security;

internal sealed class StepUpEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        var userId = Guid.TryParse(httpContext.User.FindFirst("sub")?.Value, out var parsed) ? parsed : Guid.Empty;
        var token = httpContext.Request.Headers["X-MFA-Token"].ToString();
        var store = httpContext.RequestServices.GetRequiredService<MfaChallengeStore>();
        if (userId == Guid.Empty || !await store.ValidateStepUpAsync(token, userId))
        {
            throw new AppException(
                ErrorCodes.MfaRequired,
                StatusCodes.Status403Forbidden,
                "MFA required",
                "Verify a fresh authenticator code before performing this action.",
                extensions: new Dictionary<string, object?> { ["stepUpRequired"] = true });
        }

        return await next(context);
    }
}

public static class StepUpEndpointExtensions
{
    public static RouteHandlerBuilder RequireStepUp(this RouteHandlerBuilder builder) =>
        builder.AddEndpointFilter<StepUpEndpointFilter>();
}
