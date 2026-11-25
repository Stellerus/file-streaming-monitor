// File Streaming Monitor server.
// The API contract is docs/api/reference/openapi.yaml (contract-first); the endpoints below implement it.

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddSingleton<FileCatalog>();
builder.Services.AddSingleton<SessionStore>();
builder.Services.AddSingleton<MonitoringState>();
builder.Services.AddSingleton<LiveFeed>();
builder.Services.AddSingleton<AdminToken>();
builder.Services.AddHostedService<MetricsTicker>();
builder.Services.AddAdminRateLimiting();

var app = builder.Build();

// Every error leaves the server as application/problem+json (RFC 9457), including unknown routes.
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();

// Resolve the token at start-up so a generated token is logged immediately.
app.Services.GetRequiredService<AdminToken>();

app.MapDocumentation();
app.MapFileEndpoints();
app.MapAdminEndpoints();

app.Run();

public partial class Program { }
