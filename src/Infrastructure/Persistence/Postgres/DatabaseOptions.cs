namespace Bellhop.Infrastructure.Persistence.Postgres;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Name of the entry under <c>ConnectionStrings</c> the app uses at runtime.</summary>
    public string ConnectionStringName { get; set; } = "Bellhop";

    /// <summary>
    /// Name of the entry under <c>ConnectionStrings</c> used by the <c>migrate</c> command, typically a
    /// role that owns the schema. When it isn't set, migrations use the runtime connection string.
    /// </summary>
    public string MigrationConnectionStringName { get; set; } = "BellhopMigrator";

    /// <summary>
    /// Apply pending schema migrations when the app starts, using the runtime connection string.
    /// On in Development (appsettings.Development.json); off by default elsewhere.
    /// </summary>
    public bool ApplyMigrationsOnStartup { get; set; }

    /// <summary>Resolved from <c>ConnectionStrings:{ConnectionStringName}</c>; not bound directly.</summary>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>Resolved from <c>ConnectionStrings:{MigrationConnectionStringName}</c>; may be empty.</summary>
    public string MigrationConnectionString { get; set; } = string.Empty;
}
