using System.Data;
using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Santechture.Modules.Audit.Contracts;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Audit;

public sealed class AuditStore(SantechtureDbContext db)
{
    public async Task<AuditEventPage> QueryAsync(
        string? action,
        string? entityType,
        Guid? actorUserId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var filters = new List<string>();
        var parameters = new List<(string Name, object Value)>();
        if (!string.IsNullOrWhiteSpace(action))
        {
            filters.Add("action = @action");
            parameters.Add(("action", action));
        }

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            filters.Add("entity_type = @entityType");
            parameters.Add(("entityType", entityType));
        }

        if (actorUserId is { } actor)
        {
            filters.Add("actor_user_id = @actorUserId");
            parameters.Add(("actorUserId", actor));
        }

        if (from is { } fromValue)
        {
            filters.Add("occurred_at >= @from");
            parameters.Add(("from", fromValue));
        }

        if (to is { } toValue)
        {
            filters.Add("occurred_at <= @to");
            parameters.Add(("to", toValue));
        }

        var where = filters.Count == 0 ? string.Empty : " WHERE " + string.Join(" AND ", filters);
        DbConnection connection = await OpenAsync(cancellationToken);
        var total = await ScalarCountAsync(connection, $"SELECT count(*)::int FROM audit.audit_events{where}", parameters, cancellationToken);

        await using DbCommand command = CreateCommand(
            connection,
            $"""
            SELECT id, occurred_at, actor_user_id, actor_role, action, entity_type, entity_id, correlation_id, ip::text, user_agent,
                   before_state::text, after_state::text, prev_hash, event_hash
            FROM audit.audit_events{where}
            ORDER BY id DESC
            LIMIT @limit OFFSET @offset
            """,
            parameters);
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        AddParameter(command, "limit", pageSize);
        AddParameter(command, "offset", (page - 1) * pageSize);

        var items = new List<AuditEventResponse>();
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new AuditEventResponse(
                reader.GetInt64(0),
                new DateTimeOffset(reader.GetFieldValue<DateTime>(1)),
                reader.IsDBNull(2) ? null : reader.GetGuid(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetGuid(7),
                reader.IsDBNull(8) ? null : reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                ParseJson(reader.IsDBNull(10) ? null : reader.GetString(10)),
                ParseJson(reader.IsDBNull(11) ? null : reader.GetString(11)),
                Convert.ToHexString(reader.GetFieldValue<byte[]>(12)).ToLowerInvariant(),
                Convert.ToHexString(reader.GetFieldValue<byte[]>(13)).ToLowerInvariant()));
        }

        return new AuditEventPage(items, total, page, pageSize);
    }

    public async Task<AuditVerifyResponse> VerifyAsync(CancellationToken cancellationToken)
    {
        DbConnection connection = await OpenAsync(cancellationToken);
        await using DbCommand command = connection.CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            SELECT e.id, e.prev_hash, e.event_hash,
                   sha256(e.prev_hash || convert_to(jsonb_build_object(
                       'prev', encode(e.prev_hash, 'hex'),
                       'event', jsonb_build_object(
                           'actorUserId', e.actor_user_id,
                           'actorRole', e.actor_role,
                           'action', e.action,
                           'entityType', e.entity_type,
                           'entityId', e.entity_id,
                           'correlationId', e.correlation_id,
                           'ip', e.ip,
                           'userAgent', e.user_agent,
                           'before', e.before_state,
                           'after', e.after_state))::text, 'UTF8')) AS computed_hash
            FROM audit.audit_events e
            ORDER BY e.id;
            """;

        var zeroHash = new byte[32];
        var previousHash = zeroHash;
        var checkedAt = DateTimeOffset.UtcNow;
        var count = 0;
        long lastEventId = 0;
        string headHash = Convert.ToHexString(zeroHash).ToLowerInvariant();

        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            count++;
            var id = reader.GetInt64(0);
            var storedPrevHash = reader.GetFieldValue<byte[]>(1);
            var storedEventHash = reader.GetFieldValue<byte[]>(2);
            var computedHash = reader.GetFieldValue<byte[]>(3);

            if (!storedPrevHash.AsSpan().SequenceEqual(previousHash))
            {
                return new AuditVerifyResponse(false, count, lastEventId, headHash, id, "chain link broken", checkedAt);
            }

            if (!storedEventHash.AsSpan().SequenceEqual(computedHash))
            {
                return new AuditVerifyResponse(false, count, lastEventId, headHash, id, "hash mismatch", checkedAt);
            }

            previousHash = storedEventHash;
            lastEventId = id;
            headHash = Convert.ToHexString(storedEventHash).ToLowerInvariant();
        }

        return new AuditVerifyResponse(true, count, lastEventId, headHash, null, null, checkedAt);
    }

    public async Task WriteCheckpointAsync(long uptoEventId, string headHash, CancellationToken cancellationToken)
    {
        DbConnection connection = await OpenAsync(cancellationToken);
        await using DbCommand command = CreateCommand(
            connection,
            "INSERT INTO audit.audit_checkpoints (upto_event_id, chain_hash, created_at) VALUES (@upto, decode(@hash, 'hex'), now());",
            []);
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        AddParameter(command, "upto", uptoEventId);
        AddParameter(command, "hash", headHash);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<DbConnection> OpenAsync(CancellationToken cancellationToken)
    {
        DbConnection connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        return connection;
    }

    private static DbCommand CreateCommand(DbConnection connection, string sql, IEnumerable<(string Name, object Value)> parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            AddParameter(command, name, value);
        }

        return command;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static async Task<int> ScalarCountAsync(
        DbConnection connection,
        string sql,
        IEnumerable<(string Name, object Value)> parameters,
        CancellationToken cancellationToken)
    {
        await using DbCommand command = CreateCommand(connection, sql, parameters);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
    }

    private static JsonElement? ParseJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
