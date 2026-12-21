using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Api.Infrastructure;

public static class CliCommands
{
    public static async Task<bool> TryRunAsync(WebApplication app, string[] args, CancellationToken cancellationToken = default)
    {
        if (args.Length == 0)
        {
            return false;
        }

        switch (args[0])
        {
            case "openapi":
            {
                var outputPath = args.Length > 1 ? args[1] : "openapi.json";
                app.Urls.Add("http://127.0.0.1:0");
                await app.StartAsync(cancellationToken);
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
                using var client = new HttpClient();
                var json = await client.GetStringAsync($"{address}/openapi/v1.json", cancellationToken);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
                await File.WriteAllTextAsync(outputPath, json, cancellationToken);
                await app.StopAsync(cancellationToken);
                return true;
            }

            case "migrate":
            case "seed":
            {
                await using var scope = app.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<SantechtureDbContext>();
                await db.Database.MigrateAsync(cancellationToken);
                if (args[0] == "seed")
                {
                    await scope.ServiceProvider.GetRequiredService<Seeder>().SeedAsync(cancellationToken);
                }

                return true;
            }

            default:
                return false;
        }
    }
}
