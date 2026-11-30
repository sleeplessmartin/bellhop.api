using Bellhop.Application.Items;
using Bellhop.UnitTests.Fakes;

namespace Bellhop.UnitTests.Items;

public sealed class CreateItemUseCaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemoryItemRepository _repository = new();
    private readonly CreateItemUseCase _useCase;

    public CreateItemUseCaseTests()
    {
        _useCase = new CreateItemUseCase(_repository, new FixedTimeProvider(Now));
    }

    [Fact]
    public async Task Valid_command_creates_and_persists_item_with_server_generated_values()
    {
        var result = await _useCase.ExecuteAsync(
            new CreateItemCommand("Luggage cart", "Brass"), TestContext.Current.CancellationToken);

        var created = Assert.IsType<CreateItemResult.Created>(result);
        Assert.NotEqual(Guid.Empty, created.Item.Id);
        Assert.Equal(7, created.Item.Id.Version);
        Assert.Equal("Luggage cart", created.Item.Name);
        Assert.Equal("Brass", created.Item.Description);
        Assert.Equal(Now, created.Item.CreatedAtUtc);
        Assert.Equal(TimeSpan.Zero, created.Item.CreatedAtUtc.Offset);

        Assert.Equal(created.Item, Assert.Single(_repository.Items));
    }

    [Fact]
    public async Task Each_item_gets_a_unique_id()
    {
        var ct = TestContext.Current.CancellationToken;

        await _useCase.ExecuteAsync(new CreateItemCommand("a", null), ct);
        await _useCase.ExecuteAsync(new CreateItemCommand("b", null), ct);

        Assert.Equal(2, _repository.Items.Select(i => i.Id).Distinct().Count());
    }

    [Fact]
    public async Task Invalid_command_returns_errors_and_persists_nothing()
    {
        var result = await _useCase.ExecuteAsync(
            new CreateItemCommand("", null), TestContext.Current.CancellationToken);

        var invalid = Assert.IsType<CreateItemResult.Invalid>(result);
        Assert.Contains("name", invalid.Errors.Keys);
        Assert.Empty(_repository.Items);
    }
}
