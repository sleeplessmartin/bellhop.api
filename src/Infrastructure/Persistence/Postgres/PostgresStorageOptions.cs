namespace Bellhop.Infrastructure.Persistence.Postgres;

public sealed class PostgresStorageOptions
{
    public const string SectionName = "Storage:Postgres";

    /// <summary>Name of the entry under <c>ConnectionStrings</c> to use.</summary>
    public string ConnectionStringName { get; set; } = "Bellhop";

    /// <summary>
    /// Apply pending schema migrations when the app starts. On in Development (appsettings.Development.json);
    /// off by default elsewhere.
    /// </summary>
    public bool ApplyMigrationsOnStartup { get; set; }

    /// <summary>Resolved from <c>ConnectionStrings:{ConnectionStringName}</c>; not bound directly.</summary>
    public string ConnectionString { get; set; } = string.Empty;
}
