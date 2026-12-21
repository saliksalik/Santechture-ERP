using Serilog;
using Serilog.Events;
using Serilog.Formatting.Json;
using Santechture.Composition;
using Santechture.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog(logger => logger
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(new JsonFormatter()));

builder.Services.AddSantechtureCore(builder.Configuration);
builder.Services.AddHostedService<ScheduledWorker>();

var host = builder.Build();
await host.RunAsync();
