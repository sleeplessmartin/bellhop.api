namespace Bellhop.Application.Items;

/// <summary>Validates the command, assigns server-generated values and persists the item.</summary>
public sealed class CreateItemUseCase(IItemRepository repository, TimeProvider timeProvider)
{
    public async Task<CreateItemResult> ExecuteAsync(CreateItemCommand command, CancellationToken cancellationToken)
    {
        var errors = CreateItemValidator.Validate(command);
        if (errors.Count > 0)
        {
            return new CreateItemResult.Invalid(errors);
        }

        var item = new Item(
            Id: Guid.CreateVersion7(timeProvider.GetUtcNow()),
            Name: command.Name!,
            Description: command.Description,
            CreatedAtUtc: timeProvider.GetUtcNow());

        await repository.AddAsync(item, cancellationToken);

        return new CreateItemResult.Created(item);
    }
}
