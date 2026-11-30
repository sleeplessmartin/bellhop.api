namespace Bellhop.Application.Items;

/// <summary>Business rules for <see cref="Item"/>, shared by validation and persistence.</summary>
public static class ItemRules
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;
}
