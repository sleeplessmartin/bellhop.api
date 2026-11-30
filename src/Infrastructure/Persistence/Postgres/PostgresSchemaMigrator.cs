using System.Reflection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Bellhop.Infrastructure.Persistence.Postgres;

/// <summary>
/// Minimal forward-only migrator. Applies embedded <c>Migrations/*.sql</c> scripts in file-name order,
/// each in its own transaction, and records them in <c>schema_migrations</c>. A Postgres advisory lock
/// makes concurrent runs (e.g. several instances starting at once) safe.
/// </summary>
public sealed class PostgresSchemaMigrator(NpgsqlDataSource dataSource, ILogger<PostgresSchemaMigrator> logger)
{
    // Arbitrary, app-specific 64-bit key ("Bellhop" in ASCII).
    private const long AdvisoryLockKey = 0x42656C6C686F70;

    private const string ResourcePrefix = "Bellhop.Infrastructure.Persistence.Postgres.Migrations.";

    public static IReadOnlyList<Migration> Migrations { get; } = LoadMigrations();

    public async Task<int> MigrateAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        await ExecuteAsync(connection, null, $"SELECT pg_advisory_lock({AdvisoryLockKey})", cancellationToken);
        try
        {
            await ExecuteAsync(connection, null, """
                CREATE TABLE IF NOT EXISTS schema_migrations (
                    id             text        PRIMARY KEY,
                    applied_at_utc timestamptz NOT NULL DEFAULT now()
                )
                """, cancellationToken);

            var applied = await GetAppliedAsync(connection, cancellationToken);
            var appliedCount = 0;

            foreach (var migration in Migrations.Where(m => !applied.Contains(m.Id)))
            {
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await ExecuteAsync(connection, transaction, migration.Sql, cancellationToken);

                await using (var record = new NpgsqlCommand(
                    "INSERT INTO schema_migrations (id) VALUES ($1)", connection, transaction))
                {
                    record.Parameters.Add(new NpgsqlParameter<string> { TypedValue = migration.Id });
                    await record.ExecuteNonQueryAsync(cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);
                appliedCount++;
                logger.LogInformation("Applied database migration {MigrationId}.", migration.Id);
            }

            if (appliedCount == 0)
            {
                logger.LogInformation("Database schema is up to date ({Count} migrations).", Migrations.Count);
            }

            return appliedCount;
        }
        finally
        {
            // Unlock even if the request was cancelled.
            await ExecuteAsync(connection, null, $"SELECT pg_advisory_unlock({AdvisoryLockKey})", CancellationToken.None);
        }
    }

    private static async Task<HashSet<string>> GetAppliedAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var applied = new HashSet<string>(StringComparer.Ordinal);
        await using var command = new NpgsqlCommand("SELECT id FROM schema_migrations", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            applied.Add(reader.GetString(0));
        }

        return applied;
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static List<Migration> LoadMigrations()
    {
        var assembly = typeof(PostgresSchemaMigrator).Assembly;

        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)
                && name.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(name => new Migration(
                Id: Path.GetFileNameWithoutExtension(name[ResourcePrefix.Length..]),
                Sql: ReadResource(assembly, name)))
            .ToList();
    }

    private static string ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded migration '{name}'.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public sealed record Migration(string Id, string Sql);
}
