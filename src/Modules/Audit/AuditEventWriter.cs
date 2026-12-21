using System.Data;
using System.Data.Common;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Santechture.Shared.Security;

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
        if (actorUserId is null && Guid.TryParse(httpContext?.User.FindFirst("sub")?.Value, out var parsedUserId))
        {
            actorUserId = parsedUserId;
        }

        var correlationId = Guid.TryParse(httpContext?.Items["CorrelationId"]?.ToString(), out var parsedCorrelation)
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
            userAgent = Truncate(httpContext?.Request.Headers.UserAgent.ToString(), 512),
            before,
            after
        };
        return JsonSerializer.Serialize(payload);
    }

    public static async Task<long> AppendJsonAsync(DbContext context, string payloadJson, CancellationToken cancellationToken)
    {
        DbConnection connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using DbCommand command = connection.CreateCommand();
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = "SELECT audit.append_event(@payload::jsonb);";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "payload";
        parameter.Value = payloadJson;
        command.Parameters.Add(parameter);
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken));
    }

    private static string? NormalizeIp(IPAddress? address)
    {
        if (address is null)
        {
            return null;
        }

        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : address.ToString();
    }

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) ? null : value[..Math.Min(value.Length, maxLength)];
}
