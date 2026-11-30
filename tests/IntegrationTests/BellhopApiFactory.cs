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
/// <item>a temporary JSON file (deleted on dispose),</item>
/// <item>a test API key,</item>
/// <item>a static OIDC configuration holding the test signing key, replacing discovery
/// (no Keycloak or network needed; JWT validation itself is unchanged).</item>
/// </list>
/// </summary>
public sealed class BellhopApiFactory : WebApplicationFactory<Program>
{
    public const string ApiKey = "integration-test-api-key-1f9c2b7e";

    private readonly string _tempDirectory =
        Path.Combine(Path.GetTempPath(), "bellhop-tests", Guid.NewGuid().ToString("N"));

    public string DataFilePath => Path.Combine(_tempDirectory, "items.json");

    /// <summary>Extra configuration applied on top of the defaults. Set before the first request.</summary>
    public Dictionary<string, string?> Settings { get; } = new();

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
            ["Storage:Provider"] = "JsonFile",
            ["Storage:JsonFile:FilePath"] = DataFilePath,
        }).AddInMemoryCollection(Settings));

        builder.ConfigureTestServices(services =>
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = TestTokens.Issuer };
                configuration.SigningKeys.Add(TestTokens.SigningKey);
                options.Configuration = configuration; // => StaticConfigurationManager, no discovery call
            }));
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
