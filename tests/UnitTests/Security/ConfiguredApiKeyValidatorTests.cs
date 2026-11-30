using Bellhop.Api.Security;
using Microsoft.Extensions.Options;

namespace Bellhop.UnitTests.Security;

public sealed class ConfiguredApiKeyValidatorTests
{
    private const string ExpectedKey = "unit-test-key-0123456789";

    private readonly ConfiguredApiKeyValidator _validator =
        new(Options.Create(new ApiKeySettings { Key = ExpectedKey, ClientId = "client-a" }));

    [Fact]
    public async Task Matching_key_is_valid_and_carries_client_id()
    {
        var result = await _validator.ValidateAsync(ExpectedKey, TestContext.Current.CancellationToken);

        Assert.True(result.IsValid);
        Assert.Equal("client-a", result.ClientId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("wrong")]
    [InlineData("unit-test-key-0123456788")]   // same length, last char differs
    [InlineData("UNIT-TEST-KEY-0123456789")]   // case-sensitive
    [InlineData("unit-test-key-0123456789 ")]  // trailing whitespace
    public async Task Non_matching_key_is_invalid(string presented)
    {
        var result = await _validator.ValidateAsync(presented, TestContext.Current.CancellationToken);

        Assert.False(result.IsValid);
        Assert.Null(result.ClientId);
    }

    [Fact]
    public void Empty_configured_key_is_rejected_at_construction()
    {
        Assert.ThrowsAny<ArgumentException>(
            () => new ConfiguredApiKeyValidator(Options.Create(new ApiKeySettings { Key = "" })));
    }
}
