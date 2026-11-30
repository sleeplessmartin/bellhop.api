namespace Bellhop.Api.Security;

/// <summary>
/// Provider-agnostic resource-server settings. Switching from Keycloak to Entra ID, Auth0, etc.
/// only changes these values: signing keys and issuer come from the provider's OIDC discovery document.
/// </summary>
public sealed class JwtBearerSettings
{
    public const string SectionName = "Authentication:JwtBearer";

    /// <summary>OIDC issuer / authority URL, e.g. http://localhost:8080/realms/bellhop.</summary>
    public string Authority { get; set; } = string.Empty;

    /// <summary>Expected <c>aud</c> claim.</summary>
    public string Audience { get; set; } = string.Empty;

    /// <summary>Keep true outside local development.</summary>
    public bool RequireHttpsMetadata { get; set; } = true;

    /// <summary>Tolerance for clock drift when checking exp/nbf.</summary>
    public TimeSpan ClockSkew { get; set; } = TimeSpan.FromSeconds(30);

    internal bool IsValid(out string? error)
    {
        if (!Uri.TryCreate(Authority, UriKind.Absolute, out var authority))
        {
            error = $"{SectionName}:Authority must be an absolute URL.";
            return false;
        }

        if (RequireHttpsMetadata && authority.Scheme != Uri.UriSchemeHttps)
        {
            error = $"{SectionName}:Authority must use https when RequireHttpsMetadata is true.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(Audience))
        {
            error = $"{SectionName}:Audience is required.";
            return false;
        }

        error = null;
        return true;
    }
}
