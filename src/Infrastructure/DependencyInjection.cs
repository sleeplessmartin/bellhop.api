using Bellhop.Application.Items;
using Bellhop.Infrastructure.Persistence.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bellhop.Infrastructure;

public static class DependencyInjection
{
    public const string ProviderKey = "Storage:Provider";

    /// <summary>
    /// Registers the persistence implementation selected by <c>Storage:Provider</c>.
    /// Adding Postgres later = a new implementation + a new case here + configuration.
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var provider = configuration[ProviderKey] ?? "JsonFile";

        return provider switch
        {
            "JsonFile" => services.AddJsonFileStorage(configuration),
            _ => throw new InvalidOperationException(
                $"Unknown {ProviderKey} '{provider}'. Supported values: JsonFile."),
        };
    }

    private static IServiceCollection AddJsonFileStorage(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JsonFileStorageOptions>()
            .Bind(configuration.GetSection(JsonFileStorageOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.FilePath), $"{JsonFileStorageOptions.SectionName}:FilePath is required.")
            .ValidateOnStart();

        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<JsonFileStorageOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            return new JsonFileItemRepository(Path.GetFullPath(options.FilePath, environment.ContentRootPath));
        });
        services.AddSingleton<IItemRepository>(sp => sp.GetRequiredService<JsonFileItemRepository>());
        services.AddHostedService<JsonFileStorageInitializer>();

        return services;
    }
}
