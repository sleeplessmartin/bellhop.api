using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

namespace Bellhop.Api.Security;

/// <summary>
/// Maps authorization failures to the right status code with a ProblemDetails body:
/// <list type="bullet">
/// <item>401: bearer token or API key missing/invalid (authentication is checked first).</item>
/// <item>403: both credentials valid but the token lacks a required scope.</item>
/// </list>
/// The framework default would return 403 when only the API key is missing (because the bearer
/// scheme succeeded), so this handler is needed for correct semantics.
/// </summary>
public sealed class ProblemDetailsAuthorizationResultHandler(IProblemDetailsService problemDetailsService)
    : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Succeeded)
        {
            await _default.HandleAsync(next, context, policy, authorizeResult);
            return;
        }

        if (!context.User.IsAuthenticatedBy(JwtBearerDefaults.AuthenticationScheme))
        {
            // Emits WWW-Authenticate: Bearer (with error="invalid_token" when a bad token was sent).
            await context.ChallengeAsync(JwtBearerDefaults.AuthenticationScheme);
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "Unauthorized",
                "A valid bearer access token is required.");
            return;
        }

        if (!context.User.IsAuthenticatedBy(ApiKeyDefaults.AuthenticationScheme))
        {
            await context.ChallengeAsync(ApiKeyDefaults.AuthenticationScheme);
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "Unauthorized",
                $"A valid API key is required in the {ApiKeyDefaults.HeaderName} header.");
            return;
        }

        var missingScopes = authorizeResult.AuthorizationFailure?.FailedRequirements
            .OfType<ScopeRequirement>()
            .Select(r => r.Scope)
            .ToArray() ?? [];

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        if (missingScopes.Length > 0)
        {
            // RFC 6750 §3.1
            context.Response.Headers.WWWAuthenticate =
                $"Bearer error=\"insufficient_scope\", scope=\"{string.Join(' ', missingScopes)}\"";
        }

        await WriteProblemAsync(context, StatusCodes.Status403Forbidden, "Forbidden",
            missingScopes.Length > 0
                ? $"The access token is missing the required scope: {string.Join(", ", missingScopes)}."
                : "You are not allowed to perform this operation.");
    }

    private async Task WriteProblemAsync(HttpContext context, int statusCode, string title, string detail)
    {
        context.Response.StatusCode = statusCode;
        await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail,
            },
        });
    }
}
