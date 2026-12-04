// File Streaming Monitor server: composition root of the API layer.
// The API contract is docs/api/reference/openapi.yaml (contract-first); the endpoints implement it.
//
// Layers (separate projects, dependencies point inwards):
//   FileStreaming.Server          HTTP endpoints, security, error handling, logging, hosting   (this project)
//   FileStreaming.Infrastructure  file system, session journal (SQLite / EF Core), live feed
//   FileStreaming.Application     use cases and the real-time monitoring module
//   FileStreaming.Domain          the transfer session and its rules

using FileStreaming.Application;
using FileStreaming.Application.Monitoring;
using FileStreaming.Application.Privacy;
using FileStreaming.Infrastructure;

// Container health check: "dotnet FileStreaming.Server.dll --health" asks the running server for /health and exits
// with 0 or 1. The runtime image has no shell or curl, so the server binary checks itself.
if (args.Contains(HealthCheckCommand.Argument))
{
    Environment.Exit(await HealthCheckCommand.RunAsync());
}

var builder = WebApplication.CreateBuilder(args);

// Settings objects, bound once from configuration (appsettings.json, environment variables such as
// Monitoring__Enabled) when first used, so that every configuration source is already in place.
builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<IConfiguration>().GetSection("Monitoring").Get<MonitoringOptions>() ?? new MonitoringOptions());
builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<IConfiguration>().GetSection("Privacy").Get<PrivacyOptions>() ?? new PrivacyOptions());

builder.Services.AddApplication();
builder.Services.AddInfrastructure();

builder.Services.AddSingleton<AdminToken>();
builder.Services.AddAdminRateLimiting();
builder.Services.AddTrustedProxies();
builder.Services.AddHostedService<MetricsTicker>();

// Graceful stop (docker compose stop/restart): live streams end at once (AdminEndpoints), transfers still running
// after 5 s are aborted so that their sessions are saved as interrupted with the bytes sent, well before Docker's
// stop_grace_period ends with SIGKILL.
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(5));

// Errors: expected failures are returned by the use cases and mapped by Problems; everything unexpected
// (and requests the framework cannot read) goes through one handler. All errors leave as application/problem+json.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<UnexpectedExceptionHandler>();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();

// Resolve the token at start-up so that a generated token is logged immediately.
app.Services.GetRequiredService<AdminToken>();

// Apply database migrations and close sessions left active by a crash before the first request (NFR-08).
await app.Services.InitializeInfrastructureAsync();

app.MapDocumentation();
app.MapFileEndpoints();
app.MapAdminEndpoints();

app.Run();

/// <summary>Entry point; public for the integration tests (WebApplicationFactory).</summary>
public partial class Program;
