namespace Bellhop.Application.Items;

/// <summary>
/// Persistence port for items. Implemented in Infrastructure (JSON file today, Postgres later).
/// </summary>
public interface IItemRepository
{
    Task AddAsync(Item item, CancellationToken cancellationToken);
}
