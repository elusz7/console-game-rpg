namespace ConsoleGameEntities.Models.Runes.Recipes;

public class RecipeIngredient
{
    public int Id { get; set; }

    public int RecipeId { get; set; }
    public virtual Recipe Recipe { get; set; } = null!;

    public int IngredientId { get; set; }
    public virtual Ingredient Ingredient { get; set; } = null!;

    public int Quantity { get; set; }
}