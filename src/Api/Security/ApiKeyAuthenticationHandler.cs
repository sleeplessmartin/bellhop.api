using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Bellhop.Api.Security;

public static class ApiKeyDefaults
{
    public const string AuthenticationScheme = "ApiKey";
    public const string HeaderName = "X-Api-Key";
    public const string ClientIdClaimType = "api_key_client_id";
}

/// <summary>Authenticates the X-Api-Key header. The key value is never logged.</summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IApiKeyValidator validator)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyDefaults.HeaderName, out var values)
            || string.IsNullOrEmpty(values.ToString()))
        {
            return AuthenticateResult.NoResult();
        }

        if (values.Count != 1)
        {
            Logger.LogInformation("Rejected request with multiple {Header} headers.", ApiKeyDefaults.HeaderName);
            return AuthenticateResult.Fail("Multiple API keys were supplied.");
        }

        var result = await validator.ValidateAsync(values[0]!, Context.RequestAborted);
        if (!result.IsValid)
        {
            Logger.LogInformation("Rejected request with an invalid {Header} header.", ApiKeyDefaults.HeaderName);
            return AuthenticateResult.Fail("Invalid API key.");
        }

        var identity = new ClaimsIdentity(
            [new Claim(ApiKeyDefaults.ClientIdClaimType, result.ClientId ?? "unknown")],
            authenticationType: Scheme.Name);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}
