using Microsoft.AspNetCore.Authorization;

namespace Bellhop.Api.Security;

/// <summary>
/// Every listed scheme must have produced an authenticated identity. The default policy behaviour
/// ("any scheme") is not enough because a request needs BOTH a bearer token AND an API key.
/// </summary>
public sealed class AuthenticatedBySchemesRequirement(params string[] schemes) : IAuthorizationRequirement
{
    public IReadOnlyList<string> Schemes { get; } = schemes;
}

public sealed class AuthenticatedBySchemesHandler : AuthorizationHandler<AuthenticatedBySchemesRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context, AuthenticatedBySchemesRequirement requirement)
    {
        if (requirement.Schemes.All(scheme => context.User.IsAuthenticatedBy(scheme)))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Requires an OAuth scope on the bearer-token identity.</summary>
public sealed class ScopeRequirement(string scope) : IAuthorizationRequirement
{
    public string Scope { get; } = scope;
}

public sealed class ScopeHandler : AuthorizationHandler<ScopeRequirement>
{
    // "scope" is used by Keycloak/Auth0/RFC 9068, "scp" by Microsoft Entra ID.
    private static readonly string[] ScopeClaimTypes = ["scope", "scp"];

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ScopeRequirement requirement)
    {
        var grantedScopes = context.User.Identities
            .Where(identity => identity.IsAuthenticated
                && identity.AuthenticationType == Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme)
            .SelectMany(identity => identity.Claims)
            .Where(claim => ScopeClaimTypes.Contains(claim.Type, StringComparer.Ordinal))
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        if (grantedScopes.Contains(requirement.Scope, StringComparer.Ordinal))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
