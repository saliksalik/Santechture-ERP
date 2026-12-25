using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Santechture.Modules.Audit.Entities;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Audit;

/// <summary>
/// Transactional outbox scaffold. Messages are enqueued in the same transaction as the business change
/// and this dispatcher retries/expires them, but delivery is intentionally a no-op until a real
/// consumer (notification or integration bus) is attached. Do not treat "processed" as delivered.
/// </summary>
public sealed class OutboxDispatcher(SantechtureDbContext db, ILogger<OutboxDispatcher> logger)
{
    public static void Enqueue(SantechtureDbContext db, string type, object payload)
    {
        var now = DateTimeOffset.UtcNow;
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Type = type,
            Payload = JsonSerializer.Serialize(payload),
            Status = "pending",
            OccurredAt = now,
            NextAttemptAt = now
        });
    }

    public async Task<int> DispatchAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var messages = await db.Set<OutboxMessage>()
            .Where(m => m.Status == "pending" && m.NextAttemptAt <= now)
            .OrderBy(m => m.Id)
            .Take(50)
            .ToListAsync(cancellationToken);
        if (messages.Count == 0)
        {
            return 0;
        }

        foreach (var message in messages)
        {
            try
            {
                logger.LogInformation("Outbox message dispatched: {Type} #{MessageId}", message.Type, message.Id);
                message.Status = "processed";
                message.ProcessedAt = DateTimeOffset.UtcNow;
            }
            catch (Exception exception)
            {
                message.Attempts++;
                message.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(30);
                if (message.Attempts >= 5)
                {
                    message.Status = "failed";
                }

                logger.LogError(exception, "Outbox dispatch failed for message #{MessageId}", message.Id);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return messages.Count;
    }
}
