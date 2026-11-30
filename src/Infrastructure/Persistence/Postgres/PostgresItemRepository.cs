using Bellhop.Application.Items;
using Npgsql;
using NpgsqlTypes;

namespace Bellhop.Infrastructure.Persistence.Postgres;

/// <summary>
/// Postgres-backed <see cref="IItemRepository"/>. Stateless: each call borrows a pooled connection
/// from the singleton <see cref="NpgsqlDataSource"/>, so it is safe to register as a singleton.
/// </summary>
public sealed class PostgresItemRepository(NpgsqlDataSource dataSource) : IItemRepository
{
    private const string InsertSql =
        "INSERT INTO items (id, name, description, created_at_utc) VALUES ($1, $2, $3, $4)";

    public async Task AddAsync(Item item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);

        await using var command = dataSource.CreateCommand(InsertSql);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = item.Id });
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = item.Name, NpgsqlDbType = NpgsqlDbType.Varchar });
        command.Parameters.Add(new NpgsqlParameter
        {
            Value = (object?)item.Description ?? DBNull.Value,
            NpgsqlDbType = NpgsqlDbType.Varchar,
        });
        command.Parameters.Add(new NpgsqlParameter<DateTimeOffset>
        {
            TypedValue = item.CreatedAtUtc.ToUniversalTime(),
            NpgsqlDbType = NpgsqlDbType.TimestampTz,
        });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
