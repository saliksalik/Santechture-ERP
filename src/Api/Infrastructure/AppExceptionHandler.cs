using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Santechture.Shared.Errors;

namespace Santechture.Api.Infrastructure;

public sealed class AppExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not AppException appException)
        {
            return false;
        }

        httpContext.Response.StatusCode = appException.StatusCode;
        if (appException.RetryAfterSeconds is { } retryAfterSeconds)
        {
            httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString();
        }

        var problemDetails = new ProblemDetails
        {
            Status = appException.StatusCode,
            Title = appException.Title,
            Detail = appException.Message,
            Extensions =
            {
                ["code"] = appException.Code,
                ["retryAfterSeconds"] = appException.RetryAfterSeconds
            }
        };
        if (appException.Extensions is not null)
        {
            foreach (var (key, value) in appException.Extensions)
            {
                problemDetails.Extensions[key] = value;
            }
        }

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        });
    }
}
