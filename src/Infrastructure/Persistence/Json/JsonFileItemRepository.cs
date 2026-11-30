using System.Text.Json;
using Bellhop.Application.Items;

namespace Bellhop.Infrastructure.Persistence.Json;

/// <summary>
/// Stores items as a JSON array in a single file.
/// <list type="bullet">
/// <item>Writes are serialized with a semaphore (safe within one process/instance only).</item>
/// <item>Each write goes to a temp file in the same directory, is flushed to disk, then renamed over
/// the target, so a failed or interrupted write never leaves a partially written file.</item>
/// <item>A corrupt file is never overwritten: the write fails loudly instead.</item>
/// </list>
/// </summary>
public sealed class JsonFileItemRepository : IItemRepository, IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonFileItemRepository(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = Path.GetFullPath(filePath);
    }

    public string FilePath { get; }

    /// <summary>Creates the directory and an empty JSON array file if they don't exist.</summary>
    public async Task EnsureCreatedAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(FilePath))
            {
                await WriteAtomicallyAsync([], cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task AddAsync(Item item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var items = await ReadAllAsync(cancellationToken);
            items.Add(StoredItem.FromDomain(item));
            await WriteAtomicallyAsync(items, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<List<StoredItem>> ReadAllAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(FilePath))
        {
            return [];
        }

        await using var stream = new FileStream(
            FilePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, useAsync: true);

        if (stream.Length == 0)
        {
            return [];
        }

        try
        {
            return await JsonSerializer.DeserializeAsync<List<StoredItem>>(stream, SerializerOptions, cancellationToken)
                ?? [];
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"The item store '{FilePath}' is not valid JSON. Refusing to overwrite it.", ex);
        }
    }

    private async Task WriteAtomicallyAsync(List<StoredItem> items, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);

        // Same directory => same volume => File.Move is an atomic rename.
        var tempPath = Path.Combine(directory, $".{Path.GetFileName(FilePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(
                tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, items, SerializerOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, FilePath, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort; a stray temp file is harmless and never read.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>On-disk shape, kept separate from the domain model so either can evolve.</summary>
    private sealed record StoredItem(Guid Id, string Name, string? Description, DateTimeOffset CreatedAtUtc)
    {
        public static StoredItem FromDomain(Item item) => new(item.Id, item.Name, item.Description, item.CreatedAtUtc);
    }
}
