using Bellhop.Application.Items;

namespace Bellhop.UnitTests.Fakes;

internal sealed class InMemoryItemRepository : IItemRepository
{
    public List<Item> Items { get; } = [];

    public Task AddAsync(Item item, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Items.Add(item);
        return Task.CompletedTask;
    }
}
