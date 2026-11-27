using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Recipes;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGame.Models.Results.Crafting.CraftingResults;

namespace ConsoleGame.Services;

public class CraftingService(IRuneDao runeDao, IIngredientDao ingredientDao, IRecipeDao recipeDao) : ICraftingService
{
    private readonly IRuneDao _runeDao = runeDao;
    private readonly IIngredientDao _ingredientDao = ingredientDao;
    private readonly IRecipeDao _recipeDao = recipeDao;

    
    public CraftRuneResult CraftRune(Player player, int recipeId)
    {
        ArgumentNullException.ThrowIfNull(player);

        var recipe = _recipeDao.GetRecipeById(recipeId);

        if (recipe == null)
            throw new RecipeNotFoundException(
                "A recipe was not found in the database.");

        ValidateRecipe(recipe);

        var ingredients = player.Inventory.Ingredients;
        var ingredientsToConsume = new List<(InventoryIngredient PlayerIngredient, RecipeIngredient RequiredIngredient)>();
        foreach (var neededIngredient in recipe.Ingredients)
        {
            var playerIngredient = GetPlayerIngredient(ingredients, neededIngredient.IngredientId, neededIngredient.Quantity);
            ingredientsToConsume.Add((playerIngredient, neededIngredient));
        }

        // Validate the rune reward BEFORE consuming ingredients.
        ValidateRuneAward(player, recipe.Rune, 1);

        // Prepare the result before modifying inventory.
        var ingredientsConsumed = ingredientsToConsume
            .Select(i => new IngredientChange(
                i.RequiredIngredient.Ingredient,
                i.RequiredIngredient.Quantity))
            .ToList();

        // All expected validations have succeeded.
        foreach (var (playerIngredient, neededIngredient) in ingredientsToConsume)
        {
            player.RemoveIngredient(playerIngredient, neededIngredient.Quantity);
        }

        player.AddRune(recipe.Rune, 1);
        return new CraftRuneResult(recipe.Rune, ingredientsConsumed);
    }

    public FuseRuneResult FuseRune(Player player, int runeId, int tier)
    {
        ArgumentNullException.ThrowIfNull(player);

        var playerRune = GetPlayerRune(player, runeId, tier, 3);
        if (playerRune.Rune.Rarity == RarityLevel.Mythic && tier == 3)
            throw new RuneFusionException("This rune cannot be fused at its current tier or rarity.");

        var (expectedRune, expectedTier) = GetFusionResult(playerRune, tier);

        // Verify that the fused rune can be awarded.
        ValidateRuneAward(player, expectedRune, expectedTier);

        // Capture the source definition before mutation.
        var sourceRune = playerRune.Rune;
        var sourceTier = playerRune.Tier;

        player.RemoveRune(runeId, tier, 3);
        player.AddRune(expectedRune, expectedTier);

        return new FuseRuneResult(expectedRune, expectedTier, sourceRune, sourceTier);
    }

    public DestroyRuneResult DestroyRune(Player player, int runeId, int tier)
    {
        ArgumentNullException.ThrowIfNull(player);

        var playerRune = GetPlayerRune(player, runeId, tier, 1);

        var recipe = _recipeDao.GetRecipeByRuneId(runeId);

        if (recipe == null)
            throw new RecipeNotFoundException(
                $"A recipe was not found for {playerRune.Rune.Name}");

        ValidateRecipe(recipe);

        // Calculate and validate ALL refunds before changing inventory.
        var returnedIngredients = CalculateRecipeIngredientReturns(
            player,
            tier,
            recipe.Ingredients);

        // All expected validation has succeeded.
        player.RemoveRune(runeId, tier, 1);

        foreach (var ingredient in returnedIngredients)
        {
            player.AddIngredient(
                ingredient.Ingredient,
                ingredient.Quantity);
        }

        return new DestroyRuneResult(
            playerRune.Rune,
            playerRune.Tier,
            returnedIngredients);
    }

    public TransmuteEssenceResult TransmuteEssence(Player player, int essenceId)
    {
        ArgumentNullException.ThrowIfNull(player);

        var playerEssence = GetEssenceForTransmutation(player, essenceId);
        var nextEssence = GetNextEssence(playerEssence.Ingredient.EssenceRarity!.Value);

        // Validate destination BEFORE consuming five essences.
        ValidateIngredientAward(player, nextEssence, 1);

        var consumedEssence = playerEssence.Ingredient;

        player.RemoveIngredient(playerEssence, 5);
        player.AddIngredient(nextEssence, 1);

        return new TransmuteEssenceResult(consumedEssence, nextEssence);
    }

    private static InventoryIngredient GetPlayerIngredient(List<InventoryIngredient> ingredients, int ingredientId,
        int requiredQuantity)
    {
        var playerIngredient = ingredients.SingleOrDefault(i => i.IngredientId == ingredientId);

        if (playerIngredient == null)
            throw new IngredientNotFoundException(
                "The required ingredient was not found in your inventory.");

        return playerIngredient.Quantity < requiredQuantity
            ? throw new IngredientQuantityException(
                "You don't have enough ingredients.")
            : playerIngredient;
    }

    private (Rune Rune, int Tier) GetFusionResult(InventoryRune playerRune, int tier)
    {
        var expectedTier = tier == 3 ? 1 : tier + 1;

        var expectedRarity = tier == 3
            ? playerRune.Rune.Rarity + 1
            : playerRune.Rune.Rarity;

        var expectedRune = _runeDao.FindRune(playerRune.Rune.Element, expectedRarity, playerRune.Rune.RuneType);

        return expectedRune == null
            ? throw new RuneNotFoundException("The resulting rune could not be found. Please contact support.")
            : (expectedRune, expectedTier);
    }

    private static List<IngredientChange> CalculateRecipeIngredientReturns(Player player, int tier, List<RecipeIngredient> ingredients)
    {
        var returnedIngredients = new List<IngredientChange>();

        foreach (var ingredient in ingredients)
        {
            var returnedQuantity = checked(Math.Max(1, ingredient.Quantity / 2) + (tier - 1));

            // Validate each destination before awarding anything.
            ValidateIngredientAward(player, ingredient.Ingredient, returnedQuantity);

            returnedIngredients.Add(new IngredientChange(ingredient.Ingredient, returnedQuantity));
        }

        return returnedIngredients;
    }

    private static InventoryIngredient GetEssenceForTransmutation(Player player, int essenceId)
    {
        var playerEssence = player.GetEssence(essenceId);

        if (playerEssence == null)
            throw new IngredientNotFoundException(
                "The required ingredient was not found in your inventory.");

        if (playerEssence.Ingredient.ComponentType != ComponentType.Essence)
            throw new InvalidIngredientException("You cannot transmute non-essence components.");

        if (playerEssence.Quantity < 5)
            throw new IngredientQuantityException(
                "You don't have enough ingredients.");

        ValidateEssenceRarity(playerEssence.Ingredient.EssenceRarity);

        return playerEssence;
    }

    private static void ValidateEssenceRarity(RarityLevel? rarity)
    {
        switch (rarity)
        {
            case RarityLevel.Common:
            case RarityLevel.Uncommon:
            case RarityLevel.Rare:
            case RarityLevel.Epic:
            case RarityLevel.Legendary:
                return;

            default:
                throw new InvalidIngredientException(
                    "This essence cannot be transmuted.");
        }
    }

    private Ingredient GetNextEssence(RarityLevel currentRarity)
    {
        var nextRarity = currentRarity + 1;

        var nextEssence = _ingredientDao.GetEssenceByRarity(nextRarity);

        if (nextEssence == null)
            throw new IngredientNotFoundException(
                "The required ingredient was not found in the database.");

        return nextEssence;
    }

    private static InventoryRune GetPlayerRune(Player player, int runeId, int tier, int requiredQuantity)
    {
        ArgumentNullException.ThrowIfNull(player);

        if (tier is < 1 or > 3)
            throw new RuneFusionException("You must select a valid rune tier.");

        var playerRune = player.GetRune(runeId, tier);

        if (playerRune == null)
            throw new RuneNotFoundException("You don't have this rune in your inventory.");

        return playerRune.GetNumberOfUnequippedCopies() < requiredQuantity
            ? throw new RuneQuantityException("You don't have enough unequipped copies of this rune.")
            : playerRune;
    }

    private static void ValidateRecipe(Recipe recipe)
    {
        if (recipe.Rune == null)
            throw new InvalidRecipeException("No rune attached to this recipe.");

        if (recipe.Rune.Id != recipe.RuneId)
            throw new InvalidRecipeException("The rune configuration for this recipe is invalid.");

        if (recipe.Ingredients == null || recipe.Ingredients.Count == 0)
            throw new InvalidRecipeException("No ingredients are attached to this recipe.");

        var ingredientIds = new HashSet<int>();

        foreach (var ingredient in recipe.Ingredients)
        {
            if (ingredient == null || ingredient.Ingredient == null)
                throw new InvalidRecipeException(
                    "An ingredient was not attached properly to this recipe.");

            if (ingredient.Quantity <= 0)
                throw new InvalidRecipeException(
                    $"Invalid quantity assigned to recipe for {ingredient.Ingredient.Name}.");

            if (ingredient.Ingredient.Id != ingredient.IngredientId)
                throw new InvalidRecipeException(
                    "An ingredient's configuration is invalid.");

            if (!ingredientIds.Add(ingredient.IngredientId))
                throw new InvalidRecipeException(
                    "A recipe cannot contain duplicate ingredients.");
        }
    }
    
    private static void ValidateRuneAward(Player player, Rune rune, int tier)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(rune);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tier);

        var existingRune = player.Inventory.Runes.SingleOrDefault(
            ir => ir.RuneId == rune.Id && ir.Tier == tier);

        if (existingRune != null)
        {
            // Verify that awarding one more rune won't overflow.
            _ = checked(existingRune.Quantity + 1);
        }
    }

    private static void ValidateIngredientAward(Player player, Ingredient ingredient, int quantity)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(ingredient);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        var existingIngredient =
            player.Inventory.Ingredients.SingleOrDefault(
                ii => ii.IngredientId == ingredient.Id);

        if (existingIngredient != null)
        {
            // Verify that the entire refund can be awarded.
            _ = checked(existingIngredient.Quantity + quantity);
        }
    }
}