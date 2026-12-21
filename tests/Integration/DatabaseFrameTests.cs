using System.Data.Common;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Shared.Seeding;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class DatabaseFrameTests(ApiFixture fixture)
{
    private static readonly string[] ExpectedSchemas =
    [
        "iam", "workflow", "audit", "core", "procurement", "inventory",
        "sales", "production", "maintenance", "finance", "quality", "trace"
    ];

    [Fact]
    public async Task Migration_creates_all_twelve_schemas()
    {
        var schemas = await fixture.WithDbAsync(async (db, _) =>
        {
            await using DbConnection connection = db.Database.GetDbConnection();
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT schema_name FROM information_schema.schemata";
            var result = new List<string>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                result.Add(reader.GetString(0));
            }

            return result;
        });

        schemas.Should().Contain(ExpectedSchemas);
    }

    [Fact]
    public async Task Seed_runner_is_idempotent()
    {
        await fixture.WithDbAsync(async (db, services) =>
        {
            var seeder = services.GetRequiredService<Seeder>();
            await seeder.SeedAsync();
            await seeder.SeedAsync();

            (await db.Companies.CountAsync(c => c.Id == CoreSeedContributor.DemoCompanyId)).Should().Be(1);
            var year = DateTimeOffset.UtcNow.Year;
            (await db.DocumentSequences.CountAsync(s => s.Year == year && CoreSeedContributor.DocumentTypes.Contains(s.DocType)))
                .Should().Be(CoreSeedContributor.DocumentTypes.Length);
            return 0;
        });
    }
}
