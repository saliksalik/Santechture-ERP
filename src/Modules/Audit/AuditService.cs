using Microsoft.AspNetCore.Http;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Audit;

public sealed class AuditService(SantechtureDbContext db, IHttpContextAccessor httpContextAccessor)
{
    public Task<long> RecordAsync(
        string action,
        string entityType,
        string entityId,
        object? before = null,
        object? after = null,
        Guid? actorUserId = null,
        string? actorRole = null,
        CancellationToken cancellationToken = default)
    {
        var payload = AuditEventWriter.BuildPayload(
            httpContextAccessor.HttpContext,
            action,
            entityType,
            entityId,
            before,
            after,
            actorUserId,
            actorRole);
        return AuditEventWriter.AppendJsonAsync(db, payload, cancellationToken);
    }
}
