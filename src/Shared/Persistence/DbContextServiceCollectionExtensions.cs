using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Santechture.Shared.Persistence;

public static class DbContextServiceCollectionExtensions
{
    public static IServiceCollection AddSantechtureDb(
        this IServiceCollection services,
        string connectionString,
        Func<IServiceProvider, ISaveChangesInterceptor> interceptorFactory) =>
        services.AddDbContext<SantechtureDbContext>((provider, options) =>
            options.UseNpgsql(connectionString)
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(interceptorFactory(provider)));
}
