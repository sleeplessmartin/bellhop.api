using Microsoft.Extensions.Hosting;

namespace Bellhop.Infrastructure.Persistence.Json;

/// <summary>
/// Creates the JSON file at startup so a bad path or missing write permission fails fast,
/// instead of on the first request.
/// </summary>
internal sealed class JsonFileStorageInitializer(JsonFileItemRepository repository) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => repository.EnsureCreatedAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
