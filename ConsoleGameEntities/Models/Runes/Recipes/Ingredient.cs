using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Runes.Recipes;

public class Ingredient
{
    public int Id { get; set; }
    public string Name { get; init; }
    public ComponentType ComponentType { get; init; }
    public RarityLevel? EssenceRarity { get; set; }
}