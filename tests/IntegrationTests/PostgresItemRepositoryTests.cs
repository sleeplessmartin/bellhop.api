using Bellhop.Application.Items;
using Bellhop.Infrastructure.Persistence.Postgres;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Bellhop.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class PostgresItemRepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private NpgsqlDataSource _dataSource = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _dataSource = NpgsqlDataSource.Create(postgres.ConnectionString);
        await new PostgresSchemaMigrator(_dataSource, NullLogger<PostgresSchemaMigrator>.Instance).MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => _dataSource.DisposeAsync();

    [Fact]
    public async Task Migrator_is_idempotent_and_records_every_migration()
    {
        var migrator = new PostgresSchemaMigrator(_dataSource, NullLogger<PostgresSchemaMigrator>.Instance);

        Assert.Equal(0, await migrator.MigrateAsync(Ct));

        await using var command = _dataSource.CreateCommand("SELECT id FROM schema_migrations ORDER BY id");
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var applied = new List<string>();
        while (await reader.ReadAsync(Ct))
        {
            applied.Add(reader.GetString(0));
        }

        Assert.Equal(PostgresSchemaMigrator.Migrations.Select(m => m.Id), applied);
        Assert.Contains("0001_create_items", applied);
    }

    [Fact]
    public async Task Concurrent_migrations_do_not_conflict()
    {
        var migrators = Enumerable.Range(0, 5)
            .Select(_ => new PostgresSchemaMigrator(_dataSource, NullLogger<PostgresSchemaMigrator>.Instance));

        await Task.WhenAll(migrators.Select(m => m.MigrateAsync(Ct)));
    }

    [Fact]
    public async Task Add_persists_all_fields()
    {
        var repository = new PostgresItemRepository(_dataSource);
        var item = new Item(Guid.CreateVersion7(), "Luggage cart", "Brass", new DateTimeOffset(2026, 11, 30, 9, 15, 30, TimeSpan.Zero));

        await repository.AddAsync(item, Ct);

        Assert.Equal(item, await ReadAsync(item.Id));
    }

    [Fact]
    public async Task Add_persists_null_description()
    {
        var repository = new PostgresItemRepository(_dataSource);
        var item = new Item(Guid.CreateVersion7(), "Bell", null, DateTimeOffset.UtcNow);

        await repository.AddAsync(item, Ct);

        Assert.Null((await ReadAsync(item.Id))!.Description);
    }

    [Fact]
    public async Task Max_length_values_fit_the_schema()
    {
        var repository = new PostgresItemRepository(_dataSource);
        var item = new Item(
            Guid.CreateVersion7(),
            new string('n', ItemRules.NameMaxLength),
            new string('d', ItemRules.DescriptionMaxLength),
            DateTimeOffset.UtcNow);

        await repository.AddAsync(item, Ct);

        Assert.NotNull(await ReadAsync(item.Id));
    }

    [Fact]
    public async Task Duplicate_id_is_rejected()
    {
        var repository = new PostgresItemRepository(_dataSource);
        var item = new Item(Guid.CreateVersion7(), "Once", null, DateTimeOffset.UtcNow);
        await repository.AddAsync(item, Ct);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => repository.AddAsync(item, Ct));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, ex.SqlState);
    }

    [Fact]
    public async Task Concurrent_adds_are_all_persisted()
    {
        var repository = new PostgresItemRepository(_dataSource);
        var ids = Enumerable.Range(0, 50).Select(_ => Guid.CreateVersion7()).ToArray();

        await Task.WhenAll(ids.Select(id => repository.AddAsync(new Item(id, "concurrent", null, DateTimeOffset.UtcNow), Ct)));

        await using var command = _dataSource.CreateCommand("SELECT count(*) FROM items WHERE id = ANY($1)");
        command.Parameters.Add(new NpgsqlParameter<Guid[]> { TypedValue = ids });
        Assert.Equal(50L, await command.ExecuteScalarAsync(Ct));
    }

    private async Task<Item?> ReadAsync(Guid id)
    {
        await using var command = _dataSource.CreateCommand(
            "SELECT id, name, description, created_at_utc FROM items WHERE id = $1");
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id });
        await using var reader = await command.ExecuteReaderAsync(Ct);

        return await reader.ReadAsync(Ct)
            ? new Item(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetFieldValue<DateTimeOffset>(3))
            : null;
    }
}
