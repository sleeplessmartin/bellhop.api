using Bellhop.Application.Items;
using Bellhop.Infrastructure.Persistence.Postgres;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Bellhop.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers PostgreSQL storage. Connection strings are read when options are first resolved, not
    /// here, so every configuration source (including test overrides) is honoured.
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .Configure(o =>
            {
                o.ConnectionString = configuration.GetConnectionString(o.ConnectionStringName) ?? string.Empty;
                o.MigrationConnectionString = configuration.GetConnectionString(o.MigrationConnectionStringName) ?? string.Empty;
            })
            .Validate(
                o => !string.IsNullOrWhiteSpace(o.ConnectionString),
                "The Postgres connection string is missing. Set ConnectionStrings:Bellhop (user-secrets locally, "
                + "ConnectionStrings__Bellhop in production).")
            .ValidateOnStart();

        // Owns the connection pool; disposed by the container on shutdown.
        services.AddSingleton(sp =>
            NpgsqlDataSource.Create(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString));
        services.AddSingleton<IItemRepository, PostgresItemRepository>();
        services.AddSingleton<PostgresSchemaMigrator>();
        services.AddHostedService<MigrateOnStartupService>();

        return services;
    }

    /// <summary>
    /// Applies pending migrations and returns how many were applied. Uses
    /// <c>ConnectionStrings:BellhopMigrator</c> when set (a schema-owning role), otherwise the runtime
    /// connection string. Backs the <c>migrate</c> command used by Fly's <c>release_command</c>.
    /// </summary>
    public static async Task<int> MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        var options = services.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        if (string.IsNullOrWhiteSpace(options.MigrationConnectionString))
        {
            return await services.GetRequiredService<PostgresSchemaMigrator>().MigrateAsync(cancellationToken);
        }

        await using var dataSource = NpgsqlDataSource.Create(options.MigrationConnectionString);
        var migrator = new PostgresSchemaMigrator(
            dataSource, services.GetRequiredService<ILogger<PostgresSchemaMigrator>>());
        return await migrator.MigrateAsync(cancellationToken);
    }
}
