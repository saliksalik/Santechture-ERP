using Microsoft.Extensions.Logging;
using Santechture.Modules.Audit.Contracts;

namespace Santechture.Modules.Audit;

public sealed class AuditMaintenanceService(AuditStore store, ILogger<AuditMaintenanceService> logger)
{
    public async Task<AuditVerifyResponse> RunNightlyAsync(CancellationToken cancellationToken = default)
    {
        var result = await store.VerifyAsync(cancellationToken);
        if (result.Verified)
        {
            await store.WriteCheckpointAsync(result.LastEventId, result.HeadHash, cancellationToken);
        }
        else
        {
            logger.LogCritical(
                "Audit chain verification failed at event {BrokenEventId}: {Reason}",
                result.FirstBrokenEventId,
                result.Reason);
        }

        return result;
    }
}
