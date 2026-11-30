using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Bellhop.IntegrationTests;

/// <summary>
/// Mints RS256 access tokens for tests. The API trusts <see cref="SigningKey"/> through a static
/// OIDC configuration, so the real JwtBearer pipeline validates signature, issuer, audience and lifetime.
/// </summary>
internal static class TestTokens
{
    public const string Issuer = "https://auth.test.bellhop.invalid/realms/test";
    public const string Audience = "bellhop-api";

    public static RsaSecurityKey SigningKey { get; } = CreateKey("test-signing-key");

    /// <summary>A key the API does not trust.</summary>
    public static RsaSecurityKey UntrustedKey { get; } = CreateKey("untrusted-key");

    public static string Create(
        string? scope = "items.write",
        string issuer = Issuer,
        string audience = Audience,
        DateTimeOffset? expires = null,
        SecurityKey? signingKey = null)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = expires ?? now.AddMinutes(5);
        var issuedAt = expiresAt < now ? expiresAt.AddMinutes(-5) : now;

        var claims = new Dictionary<string, object>
        {
            ["sub"] = "test-client",
            ["azp"] = "test-client",
        };
        if (scope is not null)
        {
            claims["scope"] = scope;
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Claims = claims,
            SigningCredentials = new SigningCredentials(signingKey ?? SigningKey, SecurityAlgorithms.RsaSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private static RsaSecurityKey CreateKey(string keyId) => new(RSA.Create(2048)) { KeyId = keyId };
}
