using Bellhop.Application.Items;

namespace Bellhop.Api.Contracts;

public sealed record ItemResponse(Guid Id, string Name, string? Description, DateTimeOffset CreatedAtUtc)
{
    public static ItemResponse From(Item item) => new(item.Id, item.Name, item.Description, item.CreatedAtUtc);
}
