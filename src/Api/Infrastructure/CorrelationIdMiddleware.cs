using Serilog.Context;
using Santechture.Shared.Diagnostics;

namespace Santechture.Api.Infrastructure;

public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[RequestCorrelation.HeaderName].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Length > 64)
        {
            correlationId = Guid.CreateVersion7().ToString();
        }

        context.Items[RequestCorrelation.ItemKey] = correlationId;
        context.Response.Headers[RequestCorrelation.HeaderName] = correlationId;

        using (LogContext.PushProperty(RequestCorrelation.ItemKey, correlationId))
        {
            await next(context);
        }
    }
}
