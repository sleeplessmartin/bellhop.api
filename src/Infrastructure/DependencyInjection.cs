using Bellhop.Application.Items;
using Bellhop.Infrastructure.Persistence;
using Bellhop.Infrastructure.Persistence.Json;
using Bellhop.Infrastructure.Persistence.Postgres;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Bellhop.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers storage. The provider (<c>Storage:Provider</c>: JsonFile | Postgres) is read when services
    /// are resolved, not here, so every configuration source (including test overrides) is honoured.
    /// Implementations are created lazily; only the selected one is ever instantiated.
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName))
            .Validate(o => StorageProviders.All.Contains(o.Provider, StringComparer.Ordinal),
                $"Storage:Provider must be one of: {string.Join(", ", StorageProviders.All)}.")
            .ValidateOnStart();

        services.AddSingleton<IItemRepository>(sp =>
            sp.GetRequiredService<IOptions<StorageOptions>>().Value.Provider switch
            {
                StorageProviders.Postgres => sp.GetRequiredService<PostgresItemRepository>(),
                _ => sp.GetRequiredService<JsonFileItemRepository>(),
            });

        services.AddHostedService<StorageInitializer>();

        AddJsonFileStorage(services, configuration);
        AddPostgresStorage(services, configuration);

        return services;
    }

    private static void AddJsonFileStorage(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JsonFileStorageOptions>()
            .Bind(configuration.GetSection(JsonFileStorageOptions.SectionName))
            .Validate<IOptions<StorageOptions>>(
                (o, storage) => storage.Value.Provider != StorageProviders.JsonFile || !string.IsNullOrWhiteSpace(o.FilePath),
                $"{JsonFileStorageOptions.SectionName}:FilePath is required.")
            .ValidateOnStart();

        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<JsonFileStorageOptions>>().Value;
            var environment = sp.GetRequiredService<IHostEnvironment>();
            return new JsonFileItemRepository(Path.GetFullPath(options.FilePath, environment.ContentRootPath));
        });
    }

    private static void AddPostgresStorage(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PostgresStorageOptions>()
            .Bind(configuration.GetSection(PostgresStorageOptions.SectionName))
            .Configure(o => o.ConnectionString = configuration.GetConnectionString(o.ConnectionStringName) ?? string.Empty)
            .Validate<IOptions<StorageOptions>>(
                (o, storage) => storage.Value.Provider != StorageProviders.Postgres || !string.IsNullOrWhiteSpace(o.ConnectionString),
                "The Postgres connection string is missing. Set ConnectionStrings:Bellhop (user-secrets locally, "
                + "ConnectionStrings__Bellhop in production).")
            .ValidateOnStart();

        // Owns the connection pool; disposed by the container on shutdown.
        services.AddSingleton(sp =>
            NpgsqlDataSource.Create(sp.GetRequiredService<IOptions<PostgresStorageOptions>>().Value.ConnectionString));
        services.AddSingleton<PostgresItemRepository>();
        services.AddSingleton<PostgresSchemaMigrator>();
    }
}
