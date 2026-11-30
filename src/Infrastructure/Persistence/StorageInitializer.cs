using Bellhop.Infrastructure.Persistence.Json;
using Bellhop.Infrastructure.Persistence.Postgres;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bellhop.Infrastructure.Persistence;

/// <summary>
/// Prepares the selected storage at startup so problems (bad path, unreachable database, failed
/// migration) stop the app immediately instead of failing the first request.
/// </summary>
internal sealed class StorageInitializer(
    IServiceProvider services,
    IOptions<StorageOptions> storageOptions,
    IOptions<PostgresStorageOptions> postgresOptions,
    ILogger<StorageInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var provider = storageOptions.Value.Provider;
        logger.LogInformation("Using storage provider {Provider}.", provider);

        switch (provider)
        {
            case StorageProviders.JsonFile:
                await services.GetRequiredService<JsonFileItemRepository>().EnsureCreatedAsync(cancellationToken);
                break;

            case StorageProviders.Postgres when postgresOptions.Value.ApplyMigrationsOnStartup:
                await services.GetRequiredService<PostgresSchemaMigrator>().MigrateAsync(cancellationToken);
                break;

            case StorageProviders.Postgres:
                logger.LogInformation(
                    "Skipping database migrations ({Setting} is false).",
                    $"{PostgresStorageOptions.SectionName}:ApplyMigrationsOnStartup");
                break;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
