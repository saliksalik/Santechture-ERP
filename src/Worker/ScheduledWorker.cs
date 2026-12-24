using Santechture.Modules.Audit;
using Santechture.Modules.Maintenance.Services;
using Santechture.Modules.Reporting.Services;
using Santechture.Modules.Workflow.Services;

namespace Santechture.Worker;

public sealed class ScheduledWorker(IServiceScopeFactory scopeFactory, ILogger<ScheduledWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(
            RunLoopAsync("outbox", TimeSpan.FromSeconds(5), TimeSpan.Zero, RunOutboxAsync, stoppingToken),
            RunLoopAsync("workflow-escalation", TimeSpan.FromMinutes(15), TimeSpan.Zero, RunEscalationAsync, stoppingToken),
            RunLoopAsync("audit-verifier", TimeSpan.FromHours(24), TimeSpan.FromSeconds(10), RunAuditVerificationAsync, stoppingToken),
            RunLoopAsync("pm-scheduler", TimeSpan.FromHours(1), TimeSpan.FromMinutes(5), RunPreventiveAsync, stoppingToken),
            RunLoopAsync("reporting-refresh", TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(30), RunReportingRefreshAsync, stoppingToken));

    private async Task RunLoopAsync(
        string job,
        TimeSpan interval,
        TimeSpan initialDelay,
        Func<IServiceProvider, CancellationToken, Task> action,
        CancellationToken stoppingToken)
    {
        if (initialDelay > TimeSpan.Zero)
        {
            await Task.Delay(initialDelay, stoppingToken);
        }

        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await action(scope.ServiceProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Scheduled job {Job} failed; will retry in {Interval}", job, interval);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunOutboxAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var dispatched = await services.GetRequiredService<OutboxDispatcher>().DispatchAsync(cancellationToken);
        if (dispatched > 0)
        {
            logger.LogInformation("Outbox dispatcher processed {Count} message(s)", dispatched);
        }
    }

    private async Task RunEscalationAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var escalated = await services.GetRequiredService<WorkflowEscalationService>().RunAsync(cancellationToken);
        if (escalated > 0)
        {
            logger.LogWarning("Escalated {Count} overdue workflow task(s)", escalated);
        }
    }

    private async Task RunPreventiveAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<MaintenanceService>().RunPreventiveAsync(Guid.Empty, cancellationToken);
        if (result.GeneratedCount > 0)
        {
            logger.LogInformation("Generated {Count} preventive maintenance work order(s)", result.GeneratedCount);
        }
    }

    private async Task RunReportingRefreshAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var dashboard = await services.GetRequiredService<ReportingService>().RefreshAsync(cancellationToken);
        logger.LogInformation("Reporting snapshot refreshed at {RefreshedAt}", dashboard.GeneratedAt);
    }

    private async Task RunAuditVerificationAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<AuditMaintenanceService>().RunNightlyAsync(cancellationToken);
        logger.LogInformation(
            "Audit chain check finished: verified={Verified}, events={EventCount}, checkpointEventId={LastEventId}",
            result.Verified,
            result.EventCount,
            result.LastEventId);
    }
}
