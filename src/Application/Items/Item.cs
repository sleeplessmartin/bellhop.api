namespace Bellhop.Application.Items;

/// <summary>An item created through the API.</summary>
public sealed record Item(Guid Id, string Name, string? Description, DateTimeOffset CreatedAtUtc);
