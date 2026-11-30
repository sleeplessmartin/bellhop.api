using Bellhop.Api.Endpoints;
using Bellhop.Api.Security;
using Bellhop.Application.Items;
using Bellhop.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

// Application
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<CreateItemUseCase>();

// Infrastructure (PostgreSQL)
builder.Services.AddPersistence(builder.Configuration);

// OAuth 2.0 bearer tokens + API key
builder.Services.AddBellhopSecurity(builder.Configuration);

var app = builder.Build();

// `dotnet Bellhop.Api.dll migrate`: apply database migrations and exit (Fly release_command).
// The web host is not started, so no HTTP endpoints are served.
if (args is ["migrate"])
{
    var applied = await app.Services.MigrateDatabaseAsync(CancellationToken.None);
    app.Logger.LogInformation("Migration command finished; {Count} migration(s) applied.", applied);
    return;
}

// Forwarded headers (Fly.io proxy) are enabled by ASPNETCORE_FORWARDEDHEADERS_ENABLED=true; no code needed.
app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/healthz").AllowAnonymous();
app.MapItemsEndpoints();

await app.RunAsync();
