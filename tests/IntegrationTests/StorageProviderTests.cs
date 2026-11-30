using Microsoft.Extensions.Options;

namespace Bellhop.IntegrationTests;

public sealed class StorageProviderTests
{
    [Fact]
    public async Task Unknown_provider_fails_at_startup()
    {
        await using var factory = new BellhopApiFactory();
        factory.Settings["Storage:Provider"] = "Mongo";

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(ex), e => e is OptionsValidationException && e.Message.Contains("Storage:Provider", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Postgres_provider_without_connection_string_fails_at_startup()
    {
        await using var factory = new BellhopApiFactory();
        factory.Settings["Storage:Provider"] = "Postgres";

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(Flatten(ex), e => e is OptionsValidationException && e.Message.Contains("connection string", StringComparison.Ordinal));
    }

    // Startup may wrap several validation failures in an AggregateException.
    private static IEnumerable<Exception> Flatten(Exception ex) =>
        ex is AggregateException agg ? agg.Flatten().InnerExceptions : [ex];
}
