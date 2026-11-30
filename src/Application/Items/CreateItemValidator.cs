namespace Bellhop.Application.Items;

/// <summary>
/// Validates <see cref="CreateItemCommand"/>. Error keys use the JSON (camelCase) field names
/// so the API can return them unchanged in a ValidationProblem response.
/// </summary>
public static class CreateItemValidator
{
    public static IReadOnlyDictionary<string, string[]> Validate(CreateItemCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(command.Name))
        {
            errors["name"] = ["Name is required."];
        }
        else if (command.Name.Length > ItemRules.NameMaxLength)
        {
            errors["name"] = [$"Name must be at most {ItemRules.NameMaxLength} characters."];
        }

        if (command.Description is { Length: > ItemRules.DescriptionMaxLength })
        {
            errors["description"] = [$"Description must be at most {ItemRules.DescriptionMaxLength} characters."];
        }

        return errors;
    }
}
