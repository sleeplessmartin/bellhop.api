using System.Text.Json;
using Bellhop.Application.Items;
using Bellhop.Infrastructure.Persistence.Json;

namespace Bellhop.IntegrationTests;

public sealed class JsonFileItemRepositoryTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "bellhop-tests", Guid.NewGuid().ToString("N"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string FilePath => Path.Combine(_directory, "nested", "items.json");

    [Fact]
    public async Task EnsureCreated_creates_directory_and_empty_array()
    {
        using var repository = new JsonFileItemRepository(FilePath);

        await repository.EnsureCreatedAsync(Ct);

        Assert.Equal(0, (await ReadArrayAsync()).GetArrayLength());
    }

    [Fact]
    public async Task EnsureCreated_does_not_touch_existing_data()
    {
        using var repository = new JsonFileItemRepository(FilePath);
        await repository.AddAsync(NewItem("keep me"), Ct);

        await repository.EnsureCreatedAsync(Ct);

        Assert.Equal(1, (await ReadArrayAsync()).GetArrayLength());
    }

    [Fact]
    public async Task Concurrent_writes_are_all_persisted_and_leave_no_temp_files()
    {
        using var repository = new JsonFileItemRepository(FilePath);
        var items = Enumerable.Range(0, 50).Select(i => NewItem($"item {i}")).ToList();

        await Task.WhenAll(items.Select(item => Task.Run(() => repository.AddAsync(item, Ct), Ct)));

        var stored = await ReadArrayAsync();
        Assert.Equal(50, stored.GetArrayLength());
        Assert.Equal(
            items.Select(i => i.Id).Order(),
            stored.EnumerateArray().Select(e => e.GetProperty("id").GetGuid()).Order());
        Assert.Equal(["items.json"], Directory.GetFiles(Path.GetDirectoryName(FilePath)!).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Corrupt_file_is_never_overwritten()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, "{ corrupt", Ct);
        using var repository = new JsonFileItemRepository(FilePath);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.AddAsync(NewItem("x"), Ct));

        Assert.Equal("{ corrupt", await File.ReadAllTextAsync(FilePath, Ct));
    }

    [Fact]
    public async Task Cancelled_write_leaves_existing_file_intact()
    {
        using var repository = new JsonFileItemRepository(FilePath);
        await repository.AddAsync(NewItem("first"), Ct);
        var before = await File.ReadAllTextAsync(FilePath, Ct);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => repository.AddAsync(NewItem("second"), new CancellationToken(canceled: true)));

        Assert.Equal(before, await File.ReadAllTextAsync(FilePath, Ct));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static Item NewItem(string name) =>
        new(Guid.CreateVersion7(), name, null, DateTimeOffset.UtcNow);

    private async Task<JsonElement> ReadArrayAsync()
    {
        await using var stream = File.OpenRead(FilePath);
        return (await JsonDocument.ParseAsync(stream, cancellationToken: Ct)).RootElement.Clone();
    }
}
