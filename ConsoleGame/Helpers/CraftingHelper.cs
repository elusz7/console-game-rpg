using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Recipes;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGame.Models.Results.CraftingResults;

namespace ConsoleGame.Helpers;

public class CraftingHelper(
    IOutputManager outputManager,
    IInputManager inputManager,
    IRecipeDao recipeDao,
    ICraftingService craftingService,
    RecipeMenu recipeMenu) : ICraftingHelper
{
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IRecipeDao _recipeDao = recipeDao ?? throw new ArgumentNullException(nameof(recipeDao));
    private readonly ICraftingService _craftingService = craftingService ?? throw new ArgumentNullException(nameof(craftingService));
    private readonly RecipeMenu _recipeMenu = recipeMenu ?? throw new ArgumentNullException(nameof(recipeMenu));

    public void CraftingTable(IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);

        while (true)
        {
            _outputManager.WriteLine("\n=== Crafting Table ===", ConsoleColor.Cyan);

            _outputManager.WriteLine("1. Craft Rune", ConsoleColor.Yellow);
            _outputManager.WriteLine("2. Fuse Runes", ConsoleColor.Yellow);
            _outputManager.WriteLine("3. Destroy Rune", ConsoleColor.Yellow);
            _outputManager.WriteLine("4. Transmute Essence", ConsoleColor.Yellow);
            _outputManager.WriteLine("5. View Recipes", ConsoleColor.Yellow);
            _outputManager.WriteLine("0. Back", ConsoleColor.Yellow);

            var choice = _inputManager.ReadMenuChoice(5, allowBack: true);

            switch (choice)
            {
                case 1:
                    CraftRune(player);
                    break;

                case 2:
                    FuseRunes(player);
                    break;

                case 3:
                    DestroyRune(player);
                    break;

                case 4:
                    TransmuteEssence(player);
                    break;

                case 5:
                    _recipeMenu.RecipeMainMenu((Player)player);
                    break;

                case 0:
                    return;
            }
        }
    }

    private void CraftRune(IPlayer player)
    {
        var allRecipes = _recipeDao.GetAllRecipes();
        var craftableRecipes = player.GetCraftableRecipes(allRecipes);

        if (craftableRecipes.Count == 0)
        {
            _outputManager.WriteLine("\nYou have no recipes available to craft.", ConsoleColor.Yellow);
            return;
        }

        var recipe = _inputManager.Selector(
            craftableRecipes,
            r => ColorfulToStringHelper.RecipeToString(r, player.Inventory.Ingredients),
            "Select a rune to craft",
            r => ColorfulToStringHelper.GetRarityColor(r.Rune.Rarity));

        if (recipe == null)
        {
            _outputManager.WriteLine("\nRune crafting cancelled.", ConsoleColor.Yellow);
            return;
        }

        if (!ConfirmCraftingAction(
                recipe,
                craftableRecipes,
                () => player.GetCraftableRecipes(allRecipes),
                $"crafting {recipe.Rune.Name} (Tier 1)",
                "Rune crafting cancelled.",
                $"Ingredients required: {string.Join(", ", recipe.Ingredients.Select(i => $"{i.Ingredient.Name} x{i.Quantity}"))}"))
        {
            return;
        }

        CraftRuneResult result;

        try
        {
            result = _craftingService.CraftRune((Player)player, recipe.Id);
        }
        catch (Exception ex) when (ex is RecipeException or IngredientException)
        {
            _outputManager.WriteLine($"\nUnable to craft rune: {ex.Message}", ConsoleColor.Red);
            return;
        }

        DisplayCraftRuneResult(result);
    }

    private void FuseRunes(IPlayer player)
    {
        var fuseableRunes = player.GetFuseableRunes();

        if (fuseableRunes.Count == 0)
        {
            _outputManager.WriteLine("\nYou have no runes available to fuse.", ConsoleColor.Yellow);
            return;
        }

        var rune = _inputManager.Selector(
            fuseableRunes,
            r => ColorfulToStringHelper.RuneToString(r, r.GetNumberOfUnequippedCopies()),
            "Select a rune to fuse",
            r => ColorfulToStringHelper.GetRarityColor(r.Rune.Rarity));

        if (rune == null)
        {
            _outputManager.WriteLine("\nRune fusion cancelled.", ConsoleColor.Yellow);
            return;
        }

        if (!ConfirmCraftingAction(
                rune,
                fuseableRunes,
                player.GetFuseableRunes,
                $"fusing 3 unequipped copies of {rune.Rune.Name} (Tier {rune.Tier})",
                "Rune fusion cancelled.",
                "Fusion consumes three rune copies to create one upgraded rune."))
        {
            return;
        }

        FuseRuneResult result;

        try
        {
            result = _craftingService.FuseRune((Player)player, rune.RuneId, rune.Tier);
        }
        catch (RuneException ex)
        {
            _outputManager.WriteLine($"\nUnable to fuse rune: {ex.Message}", ConsoleColor.Red);
            return;
        }

        DisplayFuseRuneResult(result);
    }

    private void DestroyRune(IPlayer player)
    {
        var destroyableRunes = player.GetDestroyableRunes();

        if (destroyableRunes.Count == 0)
        {
            _outputManager.WriteLine("\nYou have no runes available to destroy.", ConsoleColor.Yellow);
            return;
        }

        var rune = _inputManager.Selector(
            destroyableRunes,
            r => ColorfulToStringHelper.RuneToString(r, r.GetNumberOfUnequippedCopies()),
            "Select a rune to destroy",
            r => ColorfulToStringHelper.GetRarityColor(r.Rune.Rarity));

        if (rune == null)
        {
            _outputManager.WriteLine("\nRune destruction cancelled.", ConsoleColor.Yellow);
            return;
        }

        if (!ConfirmCraftingAction(
                rune,
                destroyableRunes,
                player.GetDestroyableRunes,
                $"destroying 1 unequipped copy of {rune.Rune.Name} (Tier {rune.Tier})",
                "Rune destruction cancelled.",
                "The rune will be permanently destroyed in exchange for recovered ingredients. This action cannot be undone."))
        {
            return;
        }

        DestroyRuneResult result;

        try
        {
            result = _craftingService.DestroyRune((Player)player, rune.RuneId, rune.Tier);
        }
        catch (Exception ex) when (ex is RuneException or RecipeException)
        {
            _outputManager.WriteLine($"\nUnable to destroy rune: {ex.Message}", ConsoleColor.Red);
            return;
        }

        DisplayDestroyRuneResult(result);
    }

    private void TransmuteEssence(IPlayer player)
    {
        var transmutableEssence = player.GetTransmutableEssence();

        if (transmutableEssence.Count == 0)
        {
            _outputManager.WriteLine("\nYou have no essence available to transmute.", ConsoleColor.Yellow);
            return;
        }

        var essence = _inputManager.Selector(
            transmutableEssence,
            e => $"{e.Ingredient.Name} | Rarity: {e.Ingredient.EssenceRarity} | Available Quantity: {e.Quantity}",
            "Select an essence to transmute",
            e => ColorfulToStringHelper.GetRarityColor(e.Ingredient.EssenceRarity!.Value));

        if (essence == null)
        {
            _outputManager.WriteLine("\nEssence transmutation cancelled.", ConsoleColor.Yellow);
            return;
        }

        if (!ConfirmCraftingAction(
                essence,
                transmutableEssence,
                player.GetTransmutableEssence,
                $"transmuting 5 copies of {essence.Ingredient.Name}",
                "Essence transmutation cancelled.",
                "Transmutation consumes five essences to create one essence of the next rarity."))
        {
            return;
        }

        TransmuteEssenceResult result;

        try
        {
            result = _craftingService.TransmuteEssence((Player)player, essence.IngredientId);
        }
        catch (IngredientException ex)
        {
            _outputManager.WriteLine($"\nUnable to transmute essence: {ex.Message}", ConsoleColor.Red);
            return;
        }

        DisplayTransmuteEssenceResult(result);
    }

    private bool ConfirmCraftingAction<T>(
        T selection,
        IReadOnlyList<T> offeredItems,
        Func<IEnumerable<T>> getAvailableItems,
        string action,
        string cancellationMessage,
        string? details = null) where T : class
    {
        if (!ContainsSelection(offeredItems, selection) ||
            !ContainsSelection(getAvailableItems(), selection))
        {
            _outputManager.WriteLine(
                "\nThe selected resource is no longer available for this operation.",
                ConsoleColor.Yellow);

            return false;
        }

        if (!string.IsNullOrWhiteSpace(details))
        {
            _outputManager.WriteLine($"\n{details}", ConsoleColor.Yellow);
        }

        if (!_inputManager.ConfirmAction(action))
        {
            _outputManager.WriteLine($"\n{cancellationMessage}", ConsoleColor.Yellow);
            return false;
        }

        // Resource availability may have changed since the selection
        // was originally offered.
        if (!ContainsSelection(getAvailableItems(), selection))
        {
            _outputManager.WriteLine(
                "\nThe selected resource is no longer available for this operation.",
                ConsoleColor.Yellow);

            return false;
        }

        return true;
    }

    private static bool ContainsSelection<T>(IEnumerable<T> availableItems, T selection) where T : class
    {
        return availableItems.Any(item => ReferenceEquals(item, selection));
    }

    private void DisplayCraftRuneResult(CraftRuneResult result)
    {
        _outputManager.WriteLine(
            $"\nSuccessfully crafted {result.CraftedRune.Name} (Tier 1)!",
            ConsoleColor.Green);

        DisplayIngredientChanges("Ingredients consumed:", result.IngredientsConsumed);
    }

    private void DisplayFuseRuneResult(FuseRuneResult result)
    {
        _outputManager.WriteLine(
            "\nRune fusion successful!",
            ConsoleColor.Green);

        _outputManager.WriteLine(
            $"Consumed: {result.ConsumedRune.Name} (Tier {result.ConsumedTier}) x3",
            ConsoleColor.Yellow);

        _outputManager.WriteLine(
            $"Created: {result.ResultRune.Name} (Tier {result.ResultTier})",
            ColorfulToStringHelper.GetRarityColor(result.ResultRune.Rarity));
    }

    private void DisplayDestroyRuneResult(DestroyRuneResult result)
    {
        _outputManager.WriteLine(
            $"\nSuccessfully destroyed {result.DestroyedRune.Name} (Tier {result.DestroyedTier})!",
            ConsoleColor.Green);

        DisplayIngredientChanges("Ingredients recovered:", result.IngredientsReturned);
    }

    private void DisplayTransmuteEssenceResult(TransmuteEssenceResult result)
    {
        _outputManager.WriteLine(
            $"\nSuccessfully transmuted {result.ConsumedEssence.Name}!",
            ConsoleColor.Green);

        _outputManager.WriteLine(
            $"Consumed: {result.ConsumedEssence.Name} x5",
            ConsoleColor.Yellow);

        _outputManager.WriteLine(
            $"Produced: {result.ProducedEssence.Name} x1",
            ConsoleColor.Green);
    }

    private void DisplayIngredientChanges(string heading, IReadOnlyList<IngredientChange> ingredients)
    {
        _outputManager.WriteLine($"\n{heading}", ConsoleColor.Yellow);

        foreach (var ingredient in ingredients)
        {
            _outputManager.WriteLine(
                $"\t{ingredient.Ingredient.Name} x{ingredient.Quantity}");
        }
    }
}