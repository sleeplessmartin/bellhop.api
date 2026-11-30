namespace Bellhop.Infrastructure.Persistence.Json;

public sealed class JsonFileStorageOptions
{
    public const string SectionName = "Storage:JsonFile";

    /// <summary>Absolute path, or a path relative to the application content root.</summary>
    public string FilePath { get; set; } = "data/items.json";
}
