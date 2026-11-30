using Bellhop.Application.Items;

namespace Bellhop.UnitTests.Items;

public sealed class CreateItemValidatorTests
{
    [Fact]
    public void Valid_command_has_no_errors()
    {
        var errors = CreateItemValidator.Validate(new CreateItemCommand("Luggage cart", "Brass, four wheels"));

        Assert.Empty(errors);
    }

    [Fact]
    public void Description_is_optional()
    {
        Assert.Empty(CreateItemValidator.Validate(new CreateItemCommand("Luggage cart", null)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Name_is_required(string? name)
    {
        var errors = CreateItemValidator.Validate(new CreateItemCommand(name, null));

        Assert.Equal(["name"], errors.Keys);
    }

    [Fact]
    public void Name_at_max_length_is_valid()
    {
        var name = new string('a', ItemRules.NameMaxLength);

        Assert.Empty(CreateItemValidator.Validate(new CreateItemCommand(name, null)));
    }

    [Fact]
    public void Name_over_max_length_is_invalid()
    {
        var name = new string('a', ItemRules.NameMaxLength + 1);

        var errors = CreateItemValidator.Validate(new CreateItemCommand(name, null));

        Assert.Contains("100", Assert.Single(errors["name"]), StringComparison.Ordinal);
    }

    [Fact]
    public void Description_at_max_length_is_valid()
    {
        var description = new string('d', ItemRules.DescriptionMaxLength);

        Assert.Empty(CreateItemValidator.Validate(new CreateItemCommand("ok", description)));
    }

    [Fact]
    public void Description_over_max_length_is_invalid()
    {
        var description = new string('d', ItemRules.DescriptionMaxLength + 1);

        var errors = CreateItemValidator.Validate(new CreateItemCommand("ok", description));

        Assert.Equal(["description"], errors.Keys);
    }

    [Fact]
    public void All_errors_are_reported_together()
    {
        var errors = CreateItemValidator.Validate(
            new CreateItemCommand(null, new string('d', ItemRules.DescriptionMaxLength + 1)));

        Assert.Equal(2, errors.Count);
        Assert.Contains("name", errors.Keys);
        Assert.Contains("description", errors.Keys);
    }
}
