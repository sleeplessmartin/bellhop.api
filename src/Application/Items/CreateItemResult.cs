namespace Bellhop.Application.Items;

/// <summary>Outcome of <see cref="CreateItemUseCase"/>: either the created item or validation errors.</summary>
public abstract record CreateItemResult
{
    private CreateItemResult()
    {
    }

    public sealed record Created(Item Item) : CreateItemResult;

    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : CreateItemResult;
}
