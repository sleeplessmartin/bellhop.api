namespace Bellhop.Api.Security;

/// <summary>
/// Validates a presented API key. Today: one configured key. Later: per-client keys
/// (e.g. hashed keys in a database) without touching the authentication handler.
/// </summary>
public interface IApiKeyValidator
{
    ValueTask<ApiKeyValidationResult> ValidateAsync(string presentedKey, CancellationToken cancellationToken);
}

public sealed record ApiKeyValidationResult(bool IsValid, string? ClientId)
{
    public static ApiKeyValidationResult Invalid { get; } = new(false, null);

    public static ApiKeyValidationResult Valid(string clientId) => new(true, clientId);
}
