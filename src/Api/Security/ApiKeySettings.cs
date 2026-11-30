namespace Bellhop.Api.Security;

public sealed class ApiKeySettings
{
    public const string SectionName = "ApiKey";

    /// <summary>
    /// The shared API key. Supply via user-secrets (development) or the ApiKey__Key environment
    /// variable / fly secret. Never put a real value in appsettings or source control.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Client identifier attached to requests authenticated with <see cref="Key"/>.</summary>
    public string ClientId { get; set; } = "default";
}
