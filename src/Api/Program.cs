using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Json;
using Santechture.Api.Infrastructure;
using Santechture.Composition;
using Santechture.Shared.Diagnostics;
using Santechture.Shared.Errors;
using Santechture.Shared.Modules;
using Santechture.Shared.Persistence;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog(logger => logger
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(new JsonFormatter()));

var postgres = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
var redis = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("ConnectionStrings:Redis is required.");

if (builder.Environment.IsProduction())
{
    var encryptionKey = builder.Configuration["Security:EncryptionKey"];
    var encryptionKeyPath = builder.Configuration["Security:EncryptionKeyPath"];
    var hasEncryptionKey = !string.IsNullOrWhiteSpace(encryptionKeyPath)
        || (!string.IsNullOrWhiteSpace(encryptionKey) && !string.Equals(encryptionKey, "dev-only-not-a-secret", StringComparison.Ordinal));
    if (!hasEncryptionKey)
    {
        throw new InvalidOperationException("Production requires Security:EncryptionKey or Security:EncryptionKeyPath with non-default key material.");
    }

    var signingKeyPem = builder.Configuration["Iam:Jwt:SigningKeyPem"];
    var signingKeyPath = builder.Configuration["Iam:Jwt:SigningKeyPath"];
    if (string.IsNullOrWhiteSpace(signingKeyPem) && string.IsNullOrWhiteSpace(signingKeyPath))
    {
        throw new InvalidOperationException("Production requires Iam:Jwt:SigningKeyPem or Iam:Jwt:SigningKeyPath.");
    }
}

var maxRequestBodyBytes = builder.Configuration.GetValue<long?>("Security:MaxRequestBodyBytes") ?? 1_048_576L;
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxRequestBodyBytes);

var corsSection = builder.Configuration.GetSection("Security:Cors:AllowedOrigins");
string[] originValues = corsSection.GetChildren().Any() ? corsSection.Get<string[]>() ?? [] : [];
if (!string.IsNullOrWhiteSpace(corsSection.Value))
{
    originValues = [.. originValues, .. corsSection.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}
var allowedOrigins = originValues
    .Select(origin => origin.Trim().TrimEnd('/'))
    .Where(origin => origin.Length > 0)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (allowedOrigins.Length > 0)
    {
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
    }
}));

var authPermitLimit = builder.Configuration.GetValue<int?>("Security:RateLimits:AuthPermitLimit") ?? 60;
var scanPermitLimit = builder.Configuration.GetValue<int?>("Security:RateLimits:ScansPermitLimit") ?? 12_000;
var devicePermitLimit = builder.Configuration.GetValue<int?>("Security:RateLimits:DevicePermitLimit") ?? 6_000;
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetSlidingWindowLimiter(ClientIp(context), _ => SlidingWindowOptions(authPermitLimit)));
    options.AddPolicy("scans", context =>
        RateLimitPartition.GetFixedWindowLimiter(ClientIp(context), _ => PerMinuteLimit(scanPermitLimit)));
    options.AddPolicy("device", context =>
        RateLimitPartition.GetFixedWindowLimiter(ClientIp(context), _ => PerMinuteLimit(devicePermitLimit)));
    options.OnRejected = async (context, cancellationToken) =>
    {
        var httpContext = context.HttpContext;
        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        int? retryAfterSeconds = null;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            retryAfterSeconds = (int)Math.Ceiling(retryAfter.TotalSeconds);
            httpContext.Response.Headers.RetryAfter = retryAfterSeconds.Value.ToString(CultureInfo.InvariantCulture);
        }

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too many requests",
            Detail = "Rate limit exceeded. Try again later.",
            Extensions =
            {
                ["code"] = ErrorCodes.RateLimited,
                ["retryAfterSeconds"] = retryAfterSeconds
            }
        };
        var problemDetailsService = httpContext.RequestServices.GetService<IProblemDetailsService>();
        if (problemDetailsService is not null)
        {
            await problemDetailsService.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem });
            return;
        }
        EnrichProblem(problem, httpContext);
        httpContext.Response.ContentType = "application/problem+json";
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
    };
});

builder.Services.AddSantechtureCore(builder.Configuration);

builder.Services.AddHealthChecks()
    .AddNpgSql(postgres, name: "postgres")
    .AddRedis(sp => sp.GetRequiredService<IConnectionMultiplexer>(), name: "redis");

builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    EnrichProblem(context.ProblemDetails, context.HttpContext));
builder.Services.AddExceptionHandler<AppExceptionHandler>();

builder.Services.AddOpenApi();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("santechture-api"))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddEntityFrameworkCoreInstrumentation()
        .AddOtlpExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddPrometheusExporter()
        .AddOtlpExporter());

var app = builder.Build();

var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    ForwardLimit = 1
};
forwardedHeaders.KnownProxies.Clear();
forwardedHeaders.KnownIPNetworks.Clear();
var trustedProxyNetworks = builder.Configuration.GetSection("Security:ForwardedHeaders:KnownNetworks").Get<string[]>()
    ?? ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.1/32", "::1/128"];
foreach (var cidr in trustedProxyNetworks)
{
    var parts = cidr.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (parts.Length == 2 && IPAddress.TryParse(parts[0], out var address) && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var prefix))
    {
        forwardedHeaders.KnownIPNetworks.Add(new System.Net.IPNetwork(address, prefix));
    }
}
app.UseForwardedHeaders(forwardedHeaders);

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseCors();
app.UseRateLimiter();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseMiddleware<UserSecurityGateMiddleware>();
app.UseAuthorization();
app.UseOpenTelemetryPrometheusScrapingEndpoint();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");

// API docs are development-only by default; the demo Compose stack opts in explicitly via Api:EnableApiDocs.
if (builder.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("Api:EnableApiDocs"))
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

foreach (var module in app.Services.GetServices<IModule>())
{
    module.Map(app);
}

if (await CliCommands.TryRunAsync(app, args))
{
    return;
}

if (builder.Configuration.GetValue<bool?>("Database:MigrateOnStartup") ?? true)
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<SantechtureDbContext>().Database.MigrateAsync();
}

await app.RunAsync();

static string ClientIp(HttpContext context) =>
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

static FixedWindowRateLimiterOptions PerMinuteLimit(int permitLimit) => new()
{
    PermitLimit = permitLimit,
    Window = TimeSpan.FromMinutes(1),
    QueueLimit = 0,
    AutoReplenishment = true
};

// Sliding window for authentication: eliminates the fixed-window boundary burst that lets an attacker double its request rate at the window seam.
static SlidingWindowRateLimiterOptions SlidingWindowOptions(int permitLimit) => new()
{
    PermitLimit = permitLimit,
    Window = TimeSpan.FromMinutes(1),
    SegmentsPerWindow = 6,
    QueueLimit = 0,
    AutoReplenishment = true
};

static void EnrichProblem(ProblemDetails problem, HttpContext httpContext)
{
    problem.Extensions["traceId"] =
        System.Diagnostics.Activity.Current?.TraceId.ToString() ?? httpContext.TraceIdentifier;
    if (httpContext.Items.TryGetValue(RequestCorrelation.ItemKey, out var correlationId))
    {
        problem.Extensions["correlationId"] = correlationId;
    }
}

public partial class Program;
