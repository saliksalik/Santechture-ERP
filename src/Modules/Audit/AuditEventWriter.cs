using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Santechture.Shared.Diagnostics;
using Santechture.Shared.Persistence;
using Santechture.Shared.Security;
using Santechture.Shared.Text;

namespace Santechture.Modules.Audit;

internal static class AuditEventWriter
{
    public static string BuildPayload(
        HttpContext? httpContext,
        string action,
        string entityType,
        string entityId,
        object? before,
        object? after,
        Guid? actorUserIdOverride = null,
        string? actorRoleOverride = null)
    {
        Guid? actorUserId = actorUserIdOverride;
        if (actorUserId is null && httpContext?.User.TryGetUserId(out var parsedUserId) == true)
        {
            actorUserId = parsedUserId;
        }

        var correlationId = Guid.TryParse(httpContext?.Items[RequestCorrelation.ItemKey]?.ToString(), out var parsedCorrelation)
            ? parsedCorrelation
            : Guid.CreateVersion7();

        var payload = new
        {
            actorUserId,
            actorRole = actorRoleOverride ?? httpContext?.User.FindFirst(AppClaimTypes.Role)?.Value,
            action,
            entityType,
            entityId,
            correlationId,
            ip = NormalizeIp(httpContext?.Connection.RemoteIpAddress),
            userAgent = httpContext?.Request.Headers.UserAgent.ToString().Truncate(512),
            before,
            after
        };
        return JsonSerializer.Serialize(payload);
    }

    public static Task<long> AppendJsonAsync(SantechtureDbContext context, string payloadJson, CancellationToken cancellationToken) =>
        RawSql.ScalarAsync<long>(
            context,
            "SELECT audit.append_event(@payload::jsonb);",
            [("payload", payloadJson)],
            cancellationToken);

    private static string? NormalizeIp(IPAddress? address) =>
        address is null ? null : address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : address.ToString();
}
