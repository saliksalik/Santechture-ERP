using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Audit.Contracts;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;

namespace Santechture.Modules.Audit;

public sealed class AuditModule : IModule
{
    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<AuditSaveChangesInterceptor>();
        services.AddScoped<AuditStore>();
        services.AddScoped<AuditService>();
        services.AddScoped<OutboxDispatcher>();
        services.AddScoped<AuditMaintenanceService>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/audit").WithTags("Audit").RequireAuthorization();
        group.MapGet("/events", ListAsync).RequirePermission("audit.read");
        group.MapGet("/stats", StatsAsync).RequirePermission("audit.read");
        group.MapPost("/verify", VerifyAsync).RequirePermission("audit.verify");
    }

    private static Task<AuditEventPage> ListAsync(
        string? action,
        string? entityType,
        Guid? actorUserId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int? page,
        int? pageSize,
        AuditStore store,
        CancellationToken cancellationToken) =>
        store.QueryAsync(action, entityType, actorUserId, from, to, page ?? 1, pageSize ?? 50, cancellationToken);

    private static Task<AuditStatsResponse> StatsAsync(int? days, AuditStore store, CancellationToken cancellationToken) =>
        store.StatsAsync(days ?? 14, cancellationToken);

    private static Task<AuditVerifyResponse> VerifyAsync(AuditStore store, CancellationToken cancellationToken) =>
        store.VerifyAsync(cancellationToken);
}
