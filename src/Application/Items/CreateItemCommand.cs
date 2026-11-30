namespace Bellhop.Application.Items;

/// <summary>Input for <see cref="CreateItemUseCase"/>. Values are unvalidated.</summary>
public sealed record CreateItemCommand(string? Name, string? Description);
