using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Bellhop.Api.Security;

/// <summary>
/// Single-key validator. Both keys are hashed with SHA-256 before a constant-time comparison,
/// so neither the content nor the length of the expected key leaks through timing.
/// </summary>
public sealed class ConfiguredApiKeyValidator : IApiKeyValidator
{
    private readonly byte[] _expectedKeyHash;
    private readonly string _clientId;

    public ConfiguredApiKeyValidator(IOptions<ApiKeySettings> options)
    {
        var settings = options.Value;
        ArgumentException.ThrowIfNullOrWhiteSpace(settings.Key, "ApiKey:Key");

        _expectedKeyHash = SHA256.HashData(Encoding.UTF8.GetBytes(settings.Key));
        _clientId = settings.ClientId;
    }

    public ValueTask<ApiKeyValidationResult> ValidateAsync(string presentedKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentedKey);

        var presentedHash = SHA256.HashData(Encoding.UTF8.GetBytes(presentedKey));
        var isValid = CryptographicOperations.FixedTimeEquals(presentedHash, _expectedKeyHash);

        return ValueTask.FromResult(isValid ? ApiKeyValidationResult.Valid(_clientId) : ApiKeyValidationResult.Invalid);
    }
}
