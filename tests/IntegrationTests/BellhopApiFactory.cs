using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Bellhop.IntegrationTests;

/// <summary>
/// Hosts the real API in memory with:
/// <list type="bullet">
/// <item>its own empty Postgres database in the shared test container (migrated on startup),</item>
/// <item>a test API key,</item>
/// <item>a static OIDC configuration holding the test signing key, replacing discovery
/// (no Keycloak or network needed; JWT validation itself is unchanged).</item>
/// </list>
/// Call <see cref="InitializeAsync"/> before the first request (xunit does this for class fixtures).
/// </summary>
public sealed class BellhopApiFactory(PostgresFixture postgres) : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ApiKey = "integration-test-api-key-1f9c2b7e";

    /// <summary>Connection string of this factory's database; set by <see cref="InitializeAsync"/>.</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>Extra configuration applied on top of the defaults. Set before the first request.</summary>
    public Dictionary<string, string?> Settings { get; } = new();

    public async ValueTask InitializeAsync()
    {
        ConnectionString = await postgres.CreateDatabaseAsync(TestContext.Current.CancellationToken);
        Settings.TryAdd("ConnectionStrings:Bellhop", ConnectionString);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" => no user-secrets and no appsettings.Development.json are loaded.
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            // Defaults; entries in Settings override them.
            ["Authentication:JwtBearer:Authority"] = TestTokens.Issuer,
            ["Authentication:JwtBearer:Audience"] = TestTokens.Audience,
            ["Authentication:JwtBearer:RequireHttpsMetadata"] = "true",
            ["ApiKey:Key"] = ApiKey,
            ["Database:ApplyMigrationsOnStartup"] = "true",
        }).AddInMemoryCollection(Settings));

        builder.ConfigureTestServices(services =>
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = TestTokens.Issuer };
                configuration.SigningKeys.Add(TestTokens.SigningKey);
                options.Configuration = configuration; // => StaticConfigurationManager, no discovery call
            }));
    }
}
