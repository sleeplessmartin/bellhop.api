using System.Security.Claims;

namespace Bellhop.Api.Security;

internal static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// True when the principal holds an authenticated identity from <paramref name="scheme"/>.
    /// Relies on each scheme setting its identity's AuthenticationType to the scheme name
    /// (configured for JwtBearer in <see cref="SecurityExtensions"/>).
    /// </summary>
    public static bool IsAuthenticatedBy(this ClaimsPrincipal principal, string scheme) =>
        principal.Identities.Any(identity => identity.IsAuthenticated
            && string.Equals(identity.AuthenticationType, scheme, StringComparison.Ordinal));
}
