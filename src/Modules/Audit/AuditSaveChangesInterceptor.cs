using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Santechture.Shared.Auditing;
using Santechture.Shared.Persistence;
using Santechture.Shared.Security;

namespace Santechture.Modules.Audit;

internal sealed record AuditRecord(string Action, string EntityType, string EntityId, Dictionary<string, object?>? Before, Dictionary<string, object?>? After);

public sealed class AuditSaveChangesInterceptor(IHttpContextAccessor httpContextAccessor) : SaveChangesInterceptor
{
    private static readonly HashSet<string> IgnoredEntityNames =
        ["OutboxMessage", "Session", "RefreshToken", "PasswordHistory", "MfaSecret"];

    private static readonly HashSet<string> IgnoredPropertyNames =
        ["PasswordHash", "SecretEncrypted", "RecoveryCodeHashes", "TokenHash", "KeyHash"];

    private readonly ConditionalWeakTable<DbContext, IDbContextTransaction> _startedTransactions = new();

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not SantechtureDbContext context)
        {
            return result;
        }

        var records = CollectRecords(context);
        if (records.Count == 0)
        {
            return result;
        }

        if (context.Database.CurrentTransaction is null)
        {
            var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            _startedTransactions.AddOrUpdate(context, transaction);
        }

        foreach (var record in records)
        {
            var payload = AuditEventWriter.BuildPayload(
                httpContextAccessor.HttpContext,
                record.Action,
                record.EntityType,
                record.EntityId,
                record.Before,
                record.After);
            await AuditEventWriter.AppendJsonAsync(context, payload, cancellationToken);
        }

        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null && _startedTransactions.TryGetValue(eventData.Context, out var transaction))
        {
            _startedTransactions.Remove(eventData.Context);
            try
            {
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Connection already faulted; preserve the original failure.
                }

                throw;
            }
            finally
            {
                await transaction.DisposeAsync();
            }
        }

        return result;
    }

    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null && _startedTransactions.TryGetValue(eventData.Context, out var transaction))
        {
            _startedTransactions.Remove(eventData.Context);
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch
            {
                // Preserve the original save failure.
            }
            finally
            {
                await transaction.DisposeAsync();
            }
        }
    }

    private static List<AuditRecord> CollectRecords(DbContext context)
    {
        var records = new List<AuditRecord>();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var entityName = entry.Entity.GetType().Name;
            if (IgnoredEntityNames.Contains(entityName))
            {
                continue;
            }

            var action = entry.State switch
            {
                EntityState.Added => "created",
                EntityState.Modified => "updated",
                _ => "deleted"
            };
            var entityId = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "Id")?.CurrentValue?.ToString()
                ?? string.Join(':', entry.Metadata.FindPrimaryKey()?.Properties.Select(p => entry.Property(p.Name).CurrentValue) ?? []);
            var before = entry.State is EntityState.Modified or EntityState.Deleted ? Snapshot(entry, original: true) : null;
            var after = entry.State is EntityState.Added or EntityState.Modified ? Snapshot(entry, original: false) : null;
            records.Add(new AuditRecord($"{ToSnakeCase(entityName)}.{action}", ToSnakeCase(entityName), entityId, before, after));
        }

        return records;
    }

    private static Dictionary<string, object?>? Snapshot(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry, bool original)
    {
        var values = new Dictionary<string, object?>();
        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (IgnoredPropertyNames.Contains(name)
                || property.Metadata.PropertyInfo?.GetCustomAttributes(typeof(AuditIgnoreAttribute), inherit: true).Length > 0)
            {
                continue;
            }

            var value = original ? property.OriginalValue : property.CurrentValue;
            values[JsonNamingPolicy.CamelCase.ConvertName(name)] = Normalize(value);
        }

        return values;
    }

    private static object? Normalize(object? value) => value switch
    {
        null => null,
        DateTimeOffset dateTime => dateTime.ToUniversalTime().ToString("O"),
        Guid guid => guid.ToString(),
        _ => value
    };

    private static string ToSnakeCase(string name)
    {
        var builder = new System.Text.StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var current = name[i];
            if (char.IsUpper(current))
            {
                if (i > 0)
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(current));
            }
            else
            {
                builder.Append(current);
            }
        }

        return builder.ToString();
    }
}
