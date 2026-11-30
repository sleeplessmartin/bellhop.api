namespace Bellhop.Infrastructure.Persistence;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>Which <see cref="Application.Items.IItemRepository"/> implementation to use.</summary>
    public string Provider { get; set; } = StorageProviders.JsonFile;
}

public static class StorageProviders
{
    public const string JsonFile = "JsonFile";
    public const string Postgres = "Postgres";

    public static IReadOnlyList<string> All { get; } = [JsonFile, Postgres];
}
