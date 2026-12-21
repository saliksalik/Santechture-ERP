using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Audit;
using Santechture.Modules.Finance;
using Santechture.Modules.Iam;
using Santechture.Modules.Inventory;
using Santechture.Modules.Maintenance;
using Santechture.Modules.Procurement;
using Santechture.Modules.Production;
using Santechture.Modules.Quality;
using Santechture.Modules.Reporting;
using Santechture.Modules.Sales;
using Santechture.Modules.Trace;
using Santechture.Modules.Workflow;
using Santechture.Shared.Modules;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;
using StackExchange.Redis;

namespace Santechture.Composition;

public static class SantechtureComposition
{
    public static IServiceCollection AddSantechtureCore(this IServiceCollection services, IConfiguration configuration)
    {
        var postgres = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
        var redis = configuration.GetConnectionString("Redis")
            ?? throw new InvalidOperationException("ConnectionStrings:Redis is required.");

        services.AddHttpContextAccessor();
        services.AddSantechtureDb(postgres, provider => provider.GetRequiredService<AuditSaveChangesInterceptor>());
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(redis);
            options.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(options);
        });

        IModule[] modules =
        [
            new IamModule(),
            new WorkflowModule(),
            new AuditModule(),
            new ProcurementModule(),
            new InventoryModule(),
            new SalesModule(),
            new ProductionModule(),
            new MaintenanceModule(),
            new FinanceModule(),
            new QualityModule(),
            new TraceModule(),
            new ReportingModule()
        ];

        foreach (var module in modules)
        {
            services.AddSingleton(module);
            module.Add(services, configuration);
        }

        services.AddScoped<Seeder>();
        services.AddScoped<ISeedContributor, CoreSeedContributor>();
        services.AddScoped<DocumentNumberService>();
        return services;
    }
}
