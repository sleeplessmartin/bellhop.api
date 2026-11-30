using Bellhop.Infrastructure;
using Bellhop.Infrastructure.Persistence.Postgres;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Bellhop.IntegrationTests;

/// <summary>Startup validation, migrate-on-startup and the <c>migrate</c> command's connection choice.</summary>
public sealed class DatabaseStartupTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Missing_connection_string_fails_at_startup()
    {
        // InitializeAsync is not called, so no connection string is configured.
        await using var factory = new BellhopApiFactory(postgres);

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(ex), e => e is OptionsValidationException
            && e.Message.Contains("connection string", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Startup_applies_migrations_when_enabled()
    {
        await using var factory = new BellhopApiFactory(postgres);
        await factory.InitializeAsync();

        using var client = factory.CreateClient();

        Assert.True(await TableExistsAsync(factory.ConnectionString, "items"));
    }

    [Fact]
    public async Task Startup_skips_migrations_when_disabled()
    {
        await using var factory = new BellhopApiFactory(postgres);
        await factory.InitializeAsync();
        factory.Settings["Database:ApplyMigrationsOnStartup"] = "false";

        using var client = factory.CreateClient();

        Assert.False(await TableExistsAsync(factory.ConnectionString, "items"));
    }

    [Fact]
    public async Task Migrate_command_prefers_the_migrator_connection_string()
    {
        var runtimeDatabase = await postgres.CreateDatabaseAsync(Ct);
        var migratorDatabase = await postgres.CreateDatabaseAsync(Ct);
        await using var services = BuildPersistence(new()
        {
            ["ConnectionStrings:Bellhop"] = runtimeDatabase,
            ["ConnectionStrings:BellhopMigrator"] = migratorDatabase,
        });

        var applied = await services.MigrateDatabaseAsync(Ct);

        Assert.Equal(PostgresSchemaMigrator.Migrations.Count, applied);
        Assert.True(await TableExistsAsync(migratorDatabase, "items"));
        Assert.False(await TableExistsAsync(runtimeDatabase, "items"));
    }

    [Fact]
    public async Task Migrate_command_falls_back_to_the_runtime_connection_string()
    {
        var runtimeDatabase = await postgres.CreateDatabaseAsync(Ct);
        await using var services = BuildPersistence(new() { ["ConnectionStrings:Bellhop"] = runtimeDatabase });

        await services.MigrateDatabaseAsync(Ct);

        Assert.True(await TableExistsAsync(runtimeDatabase, "items"));
    }

    private static ServiceProvider BuildPersistence(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddPersistence(configuration);
        return services.BuildServiceProvider();
    }

    private static async Task<bool> TableExistsAsync(string connectionString, string table)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var command = dataSource.CreateCommand("SELECT to_regclass($1) IS NOT NULL");
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = table });
        return (bool)(await command.ExecuteScalarAsync(Ct))!;
    }

    // Startup may wrap several validation failures in an AggregateException.
    private static IEnumerable<Exception> Flatten(Exception ex) =>
        ex is AggregateException agg ? agg.Flatten().InnerExceptions : [ex];
}
