using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Menus;

public class RecipeMenu(IRecipeDao recipeDao, IInputManager inputManager, IOutputManager outputManager)
{
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IRecipeDao _recipeDao = recipeDao ?? throw new ArgumentNullException(nameof(recipeDao));

    public void RecipeMainMenu(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        while (true)
        {
            _outputManager.WriteLine("\n=== Rune Recipes ===", ConsoleColor.Cyan);

            _outputManager.WriteLine("1. Browse Recipes", ConsoleColor.Yellow);
            _outputManager.WriteLine("2. Craftable Recipes", ConsoleColor.Yellow);
            _outputManager.WriteLine("3. Find Recipes", ConsoleColor.Yellow);
            _outputManager.WriteLine("0. Back", ConsoleColor.Yellow);

            var choice = _inputManager.ReadMenuChoice(3, allowBack: true);

            switch (choice)
            {
                case 1:
                    BrowseRecipes(player);
                    break;

                case 2:
                    BrowseCraftableRecipes(player);
                    break;

                case 3:
                    FindRecipes(player);
                    break;

                case 0:
                    return;
            }
        }
    }

    private void BrowseRecipes(Player player)
    {
        var recipes = _recipeDao.GetAllRecipes();

        DisplayRecipes(
            player,
            recipes,
            "Browse Recipes",
            "No recipes are available.");
    }

    private void BrowseCraftableRecipes(Player player)
    {
        var allRecipes = _recipeDao.GetAllRecipes();
        var craftableRecipes = player.GetCraftableRecipes(allRecipes);

        DisplayRecipes(
            player,
            craftableRecipes,
            "Craftable Recipes",
            "You do not currently have enough ingredients to craft any available recipe.");
    }

    private void FindRecipes(Player player)
    {
        while (true)
        {
            _outputManager.WriteLine("\n=== Find Recipes ===", ConsoleColor.Cyan);

            _outputManager.WriteLine("1. Search by Name", ConsoleColor.Yellow);
            _outputManager.WriteLine("2. Filter by Element", ConsoleColor.Yellow);
            _outputManager.WriteLine("3. Filter by Rarity", ConsoleColor.Yellow);
            _outputManager.WriteLine("0. Back", ConsoleColor.Yellow);

            var choice = _inputManager.ReadMenuChoice(3, allowBack: true);

            switch (choice)
            {
                case 1:
                    SearchByName(player);
                    break;

                case 2:
                    FilterByElement(player);
                    break;

                case 3:
                    FilterByRarity(player);
                    break;

                case 0:
                    return;
            }
        }
    }

    private void SearchByName(Player player)
    {
        var searchTerm = _inputManager.ReadOptionalString("\nEnter recipe name: ");

        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            _outputManager.WriteLine("\nRecipe search cancelled.", ConsoleColor.Yellow);
            return;
        }

        searchTerm = searchTerm.Trim();

        var recipes = _recipeDao.GetAllRecipes()
            .Where(r => r.Name.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
            .ToList();

        DisplayRecipes(
            player,
            recipes,
            $"Recipes Matching [{searchTerm}]",
            $"No recipes found matching [{searchTerm}].");
    }

    private void FilterByElement(Player player)
    {
        var element = _inputManager.GetOptionalEnumChoice<ElementType>("Select an element");

        if (element == null)
        {
            _outputManager.WriteLine("\nElement filtering cancelled.", ConsoleColor.Yellow);
            return;
        }

        var recipes = _recipeDao.GetAllRecipes()
            .Where(r => r.Rune.Element == element.Value)
            .ToList();

        DisplayRecipes(
            player,
            recipes,
            $"{element.Value} Recipes",
            $"No recipes found for element [{element.Value}].");
    }

    private void FilterByRarity(Player player)
    {
        var rarity = _inputManager.GetOptionalEnumChoice<RarityLevel>("Select a rarity");

        if (rarity == null)
        {
            _outputManager.WriteLine("\nRarity filtering cancelled.", ConsoleColor.Yellow);
            return;
        }

        var recipes = _recipeDao.GetAllRecipes()
            .Where(r => r.Rune.Rarity == rarity.Value)
            .ToList();

        DisplayRecipes(
            player,
            recipes,
            $"{rarity.Value} Recipes",
            $"No recipes found for rarity [{rarity.Value}].");
    }

    private void DisplayRecipes(Player player, List<Recipe> recipes, string heading, string emptyMessage)
    {
        if (recipes.Count == 0)
        {
            _outputManager.WriteLine($"\n{emptyMessage}", ConsoleColor.Yellow);
            return;
        }

        var availableIngredients = player.Inventory.Ingredients;

        _inputManager.Viewer(
            recipes,
            r => ColorfulToStringHelper.RecipeToString(r, availableIngredients),
            heading,
            r => ColorfulToStringHelper.GetRarityColor(r.Rune.Rarity));
    }
}