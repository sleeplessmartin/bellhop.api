using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Bellhop.Api.Security;

public static class SecurityExtensions
{
    public static IServiceCollection AddBellhopSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtBearerSettings>()
            .Bind(configuration.GetSection(JwtBearerSettings.SectionName))
            .Validate(s => s.IsValid(out _), "Invalid Authentication:JwtBearer settings (Authority must be an absolute URL — https unless RequireHttpsMetadata is false — and Audience is required).")
            .ValidateOnStart();

        services.AddOptions<ApiKeySettings>()
            .Bind(configuration.GetSection(ApiKeySettings.SectionName))
            .Validate(s => !string.IsNullOrWhiteSpace(s.Key),
                "ApiKey:Key is not configured. Use 'dotnet user-secrets' locally or the ApiKey__Key environment variable.")
            .ValidateOnStart();

        services.AddSingleton<IApiKeyValidator, ConfiguredApiKeyValidator>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer()
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyDefaults.AuthenticationScheme, null);

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtBearerSettings>>((options, settingsAccessor) =>
            {
                var settings = settingsAccessor.Value;

                options.Authority = settings.Authority;
                options.Audience = settings.Audience;
                options.RequireHttpsMetadata = settings.RequireHttpsMetadata;
                options.MapInboundClaims = false; // keep "scope"/"scp"/"sub" as issued

                var tvp = options.TokenValidationParameters;
                tvp.ValidateIssuer = true;          // issuer from OIDC discovery
                tvp.ValidateAudience = true;
                tvp.ValidateLifetime = true;
                tvp.RequireExpirationTime = true;
                tvp.ValidateIssuerSigningKey = true;
                tvp.RequireSignedTokens = true;
                tvp.ClockSkew = settings.ClockSkew;
                // Identity is tagged with the scheme name so policies can tell the two credentials apart.
                tvp.AuthenticationType = JwtBearerDefaults.AuthenticationScheme;
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(SecurityPolicies.ItemsWrite, policy => policy
                .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme, ApiKeyDefaults.AuthenticationScheme)
                .AddRequirements(
                    new AuthenticatedBySchemesRequirement(
                        JwtBearerDefaults.AuthenticationScheme, ApiKeyDefaults.AuthenticationScheme),
                    new ScopeRequirement(Scopes.ItemsWrite)));

        services.AddSingleton<IAuthorizationHandler, AuthenticatedBySchemesHandler>();
        services.AddSingleton<IAuthorizationHandler, ScopeHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationResultHandler>();

        return services;
    }
}
