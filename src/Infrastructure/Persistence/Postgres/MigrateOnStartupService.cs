using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bellhop.Infrastructure.Persistence.Postgres;

/// <summary>
/// Applies pending migrations at startup when <see cref="DatabaseOptions.ApplyMigrationsOnStartup"/> is true,
/// so an unreachable database or a failed migration stops the app immediately instead of failing the
/// first request. In production, migrations run through the <c>migrate</c> command instead.
/// </summary>
internal sealed class MigrateOnStartupService(
    PostgresSchemaMigrator migrator,
    IOptions<DatabaseOptions> options,
    ILogger<MigrateOnStartupService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (options.Value.ApplyMigrationsOnStartup)
        {
            await migrator.MigrateAsync(cancellationToken);
        }
        else
        {
            logger.LogInformation(
                "Skipping database migrations on startup ({Setting} is false).",
                $"{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.ApplyMigrationsOnStartup)}");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
