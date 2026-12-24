using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Xunit;

namespace Santechture.Tests.Integration;

public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();

    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();

    private WebApplicationFactory<Program> _factory = null!;

    public HttpClient Client { get; private set; } = null!;

    public IServiceProvider Services => _factory.Services;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await _redis.StartAsync();

        Environment.SetEnvironmentVariable("ConnectionStrings__Postgres", _postgres.GetConnectionString());
        Environment.SetEnvironmentVariable("ConnectionStrings__Redis", _redis.GetConnectionString());
        Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", string.Empty);
        Environment.SetEnvironmentVariable("Security__RateLimits__AuthPermitLimit", "100000");
        Environment.SetEnvironmentVariable("Security__RateLimits__ScansPermitLimit", "100000");
        Environment.SetEnvironmentVariable("Security__RateLimits__DevicePermitLimit", "100000");
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Development");

        _factory = new WebApplicationFactory<Program>();
        Client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
    }

    public async Task<T> WithDbAsync<T>(Func<SantechtureDbContext, IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SantechtureDbContext>();
        await db.Database.MigrateAsync();
        return await action(db, scope.ServiceProvider);
    }

    public Task EnsureSeededAsync() =>
        WithDbAsync(async (_, services) =>
        {
            await services.GetRequiredService<Seeder>().SeedAsync();
            return 0;
        });

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
        Environment.SetEnvironmentVariable("ConnectionStrings__Postgres", null);
        Environment.SetEnvironmentVariable("ConnectionStrings__Redis", null);
        Environment.SetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT", null);
        Environment.SetEnvironmentVariable("Security__RateLimits__AuthPermitLimit", null);
        Environment.SetEnvironmentVariable("Security__RateLimits__ScansPermitLimit", null);
        Environment.SetEnvironmentVariable("Security__RateLimits__DevicePermitLimit", null);
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", null);
        await _redis.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;
