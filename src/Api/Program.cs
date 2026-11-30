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

// Infrastructure (selected by Storage:Provider)
builder.Services.AddPersistence(builder.Configuration);

// OAuth 2.0 bearer tokens + API key
builder.Services.AddBellhopSecurity(builder.Configuration);

var app = builder.Build();

// Forwarded headers (Fly.io proxy) are enabled by ASPNETCORE_FORWARDEDHEADERS_ENABLED=true; no code needed.
app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/healthz").AllowAnonymous();
app.MapItemsEndpoints();

app.Run();
