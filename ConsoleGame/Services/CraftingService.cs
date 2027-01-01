using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Recipes;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGame.Models.Results.CraftingResults;

namespace ConsoleGame.Services;

public class CraftingService(
    IRuneDao runeDao,
    IIngredientDao ingredientDao,
    IRecipeDao recipeDao,
    ILogger<CraftingService> logger) : ICraftingService
{
    private readonly IRuneDao _runeDao = runeDao ?? throw new ArgumentNullException(nameof(runeDao));

    private readonly IIngredientDao _ingredientDao =
        ingredientDao ?? throw new ArgumentNullException(nameof(ingredientDao));

    private readonly IRecipeDao _recipeDao = recipeDao ?? throw new ArgumentNullException(nameof(recipeDao));
    private readonly ILogger<CraftingService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));


    public CraftRuneResult CraftRune(Player player, int recipeId)
    {
        ArgumentNullException.ThrowIfNull(player);

        _logger.LogDebug("Player {PlayerName} requested rune crafting using recipe {RecipeId}.", player.Name, recipeId);

        var recipe = _recipeDao.GetRecipeById(recipeId);

        if (recipe == null)
        {
            _logger.LogDebug("Rune crafting failed for player {PlayerName}: Recipe {RecipeId} was not found.",
                player.Name, recipeId);

            throw new RecipeNotFoundException("A recipe was not found in the database.");
        }

        ValidateRecipe(recipe);

        _logger.LogDebug(
            "Validated recipe {RecipeId} for rune {RuneName}. Rune ID: {RuneId}, Required ingredient types: {IngredientCount}",
            recipeId, recipe.Rune.Name, recipe.Rune.Id, recipe.Ingredients.Count);

        var ingredients = player.Inventory.Ingredients;
        var ingredientsToConsume =
            new List<(InventoryIngredient PlayerIngredient, RecipeIngredient RequiredIngredient)>();

        foreach (var neededIngredient in recipe.Ingredients)
        {
            var playerIngredient =
                GetPlayerIngredient(ingredients, neededIngredient.IngredientId, neededIngredient.Quantity);

            ingredientsToConsume.Add((playerIngredient, neededIngredient));

            _logger.LogTrace(
                "Validated crafting ingredient {IngredientName} for player {PlayerName}. Ingredient ID: {IngredientId}, Required: {RequiredQuantity}, Available: {AvailableQuantity}",
                neededIngredient.Ingredient.Name, player.Name, neededIngredient.IngredientId, neededIngredient.Quantity,
                playerIngredient.Quantity);
        }

        // Validate the rune reward BEFORE consuming ingredients.
        ValidateRuneAward(player, recipe.Rune, 1);

        // Prepare the result before modifying inventory.
        var ingredientsConsumed = ingredientsToConsume
            .Select(i => new IngredientChange(i.RequiredIngredient.Ingredient, i.RequiredIngredient.Quantity))
            .ToList();

        // All expected validations have succeeded.
        foreach (var (playerIngredient, neededIngredient) in ingredientsToConsume)
        {
            player.RemoveIngredient(playerIngredient, neededIngredient.Quantity);

            _logger.LogTrace(
                "Player {PlayerName} consumed {Quantity} of ingredient {IngredientName} while crafting rune {RuneName}. Ingredient ID: {IngredientId}",
                player.Name, neededIngredient.Quantity, neededIngredient.Ingredient.Name, recipe.Rune.Name,
                neededIngredient.IngredientId);
        }

        player.AddRune(recipe.Rune, 1);

        var result = new CraftRuneResult(recipe.Rune, ingredientsConsumed);

        _logger.LogInformation(
            "Player {PlayerName} crafted rune {RuneName}. Rune ID: {RuneId}, Tier: {RuneTier}, Rarity: {Rarity}, Element: {ElementType}, Rune type: {RuneType}, Recipe ID: {RecipeId}",
            player.Name, recipe.Rune.Name, recipe.Rune.Id, 1, recipe.Rune.Rarity, recipe.Rune.Element,
            recipe.Rune.RuneType, recipeId);

        return result;
    }

    public FuseRuneResult FuseRune(Player player, int runeId, int tier)
    {
        ArgumentNullException.ThrowIfNull(player);

        _logger.LogDebug(
            "Player {PlayerName} requested rune fusion. Rune ID: {RuneId}, Tier: {RuneTier}, Required copies: {RequiredQuantity}",
            player.Name, runeId, tier, 3);

        var playerRune = GetPlayerRune(player, runeId, tier, 3);

        if (playerRune.Rune.Rarity == RarityLevel.Mythic && tier == 3)
        {
            _logger.LogDebug(
                "Rune fusion rejected for player {PlayerName}: Rune {RuneName} is already at maximum rarity and tier.",
                player.Name, playerRune.Rune.Name);

            throw new RuneFusionException("This rune cannot be fused at its current tier or rarity.");
        }

        _logger.LogDebug(
            "Validated rune fusion source for player {PlayerName}. Rune: {RuneName}, Tier: {RuneTier}, Rarity: {Rarity}, Owned copies: {OwnedQuantity}, Unequipped copies: {AvailableQuantity}",
            player.Name, playerRune.Rune.Name, playerRune.Tier, playerRune.Rune.Rarity, playerRune.Quantity,
            playerRune.GetNumberOfUnequippedCopies());

        var (expectedRune, expectedTier) = GetFusionResult(playerRune, tier);

        // Verify that the fused rune can be awarded.
        ValidateRuneAward(player, expectedRune, expectedTier);

        // Capture the source definition before mutation.
        var sourceRune = playerRune.Rune;
        var sourceTier = playerRune.Tier;

        player.RemoveRune(runeId, tier, 3);

        _logger.LogTrace(
            "Player {PlayerName} consumed {Quantity} copies of rune {RuneName} at tier {RuneTier} for fusion.",
            player.Name, 3, sourceRune.Name, sourceTier);

        player.AddRune(expectedRune, expectedTier);

        var result = new FuseRuneResult(expectedRune, expectedTier, sourceRune, sourceTier);

        _logger.LogInformation(
            "Player {PlayerName} fused rune {SourceRuneName} into {ResultRuneName}. Source rune ID: {SourceRuneId}, Result rune ID: {ResultRuneId}, Source tier: {SourceTier}, Result tier: {ResultTier}, Source rarity: {SourceRarity}, Result rarity: {ResultRarity}, Copies consumed: {ConsumedQuantity}, Copies awarded: {AwardedQuantity}",
            player.Name, sourceRune.Name, expectedRune.Name, sourceRune.Id, expectedRune.Id, sourceTier, expectedTier,
            sourceRune.Rarity, expectedRune.Rarity, 3, 1);

        return result;
    }

    public DestroyRuneResult DestroyRune(Player player, int runeId, int tier)
    {
        ArgumentNullException.ThrowIfNull(player);

        _logger.LogDebug("Player {PlayerName} requested rune destruction. Rune ID: {RuneId}, Tier: {RuneTier}",
            player.Name, runeId, tier);

        var playerRune = GetPlayerRune(player, runeId, tier, 1);

        var recipe = _recipeDao.GetRecipeByRuneId(runeId);

        if (recipe == null)
        {
            _logger.LogDebug(
                "Rune destruction failed for player {PlayerName}: No recipe found for rune {RuneName}. Rune ID: {RuneId}",
                player.Name, playerRune.Rune.Name, runeId);

            throw new RecipeNotFoundException($"A recipe was not found for {playerRune.Rune.Name}");
        }

        ValidateRecipe(recipe);

        // Calculate and validate ALL refunds before changing inventory.
        var returnedIngredients = CalculateRecipeIngredientReturns(player, tier, recipe.Ingredients);

        _logger.LogDebug(
            "Validated ingredient refunds for destruction of rune {RuneName} at tier {RuneTier}. Player: {PlayerName}, Ingredient types: {IngredientCount}",
            playerRune.Rune.Name, tier, player.Name, returnedIngredients.Count);

        var destroyedRune = playerRune.Rune;
        var destroyedTier = playerRune.Tier;

        // All expected validation has succeeded.
        player.RemoveRune(runeId, tier, 1);

        _logger.LogTrace("Player {PlayerName} removed rune {RuneName} at tier {RuneTier} for destruction.", player.Name,
            destroyedRune.Name, destroyedTier);

        foreach (var ingredient in returnedIngredients)
        {
            player.AddIngredient(ingredient.Ingredient, ingredient.Quantity);

            _logger.LogTrace(
                "Player {PlayerName} received {Quantity} of ingredient {IngredientName} from destruction of rune {RuneName}. Ingredient ID: {IngredientId}",
                player.Name, ingredient.Quantity, ingredient.Ingredient.Name, destroyedRune.Name,
                ingredient.Ingredient.Id);
        }

        var result = new DestroyRuneResult(destroyedRune, destroyedTier, returnedIngredients);

        _logger.LogInformation(
            "Player {PlayerName} destroyed rune {RuneName}. Rune ID: {RuneId}, Tier: {RuneTier}, Rarity: {Rarity}, Refunded ingredient types: {IngredientCount}",
            player.Name, destroyedRune.Name, destroyedRune.Id, destroyedTier, destroyedRune.Rarity,
            returnedIngredients.Count);

        return result;
    }


    public TransmuteEssenceResult TransmuteEssence(Player player, int essenceId)
    {
        ArgumentNullException.ThrowIfNull(player);

        _logger.LogDebug(
            "Player {PlayerName} requested essence transmutation. Essence ID: {EssenceId}, Required quantity: {RequiredQuantity}",
            player.Name, essenceId, 5);

        var playerEssence = GetEssenceForTransmutation(player, essenceId);

        _logger.LogDebug(
            "Validated essence {EssenceName} for transmutation by player {PlayerName}. Essence ID: {EssenceId}, Rarity: {Rarity}, Available quantity: {AvailableQuantity}",
            playerEssence.Ingredient.Name, player.Name, essenceId, playerEssence.Ingredient.EssenceRarity,
            playerEssence.Quantity);

        var nextEssence = GetNextEssence(playerEssence.Ingredient.EssenceRarity!.Value);

        // Validate destination BEFORE consuming five essences.
        ValidateIngredientAward(player, nextEssence, 1);

        var consumedEssence = playerEssence.Ingredient;

        player.RemoveIngredient(playerEssence, 5);

        _logger.LogTrace(
            "Player {PlayerName} consumed {Quantity} of essence {EssenceName} for transmutation. Essence ID: {EssenceId}",
            player.Name, 5, consumedEssence.Name, consumedEssence.Id);

        player.AddIngredient(nextEssence, 1);

        var result = new TransmuteEssenceResult(consumedEssence, nextEssence);

        _logger.LogInformation(
            "Player {PlayerName} transmuted essence {SourceEssenceName} into {ResultEssenceName}. Source essence ID: {SourceEssenceId}, Result essence ID: {ResultEssenceId}, Source rarity: {SourceRarity}, Result rarity: {ResultRarity}, Quantity consumed: {ConsumedQuantity}, Quantity awarded: {AwardedQuantity}",
            player.Name, consumedEssence.Name, nextEssence.Name, consumedEssence.Id, nextEssence.Id,
            consumedEssence.EssenceRarity, nextEssence.EssenceRarity, 5, 1);

        return result;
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
        var expectedRarity = tier == 3 ? playerRune.Rune.Rarity + 1 : playerRune.Rune.Rarity;

        _logger.LogDebug(
            "Resolving fusion destination for rune {RuneName}. Element: {ElementType}, Rune type: {RuneType}, Target rarity: {TargetRarity}, Target tier: {TargetTier}",
            playerRune.Rune.Name, playerRune.Rune.Element, playerRune.Rune.RuneType, expectedRarity, expectedTier);

        var expectedRune = _runeDao.FindRune(playerRune.Rune.Element, expectedRarity, playerRune.Rune.RuneType);

        if (expectedRune == null)
        {
            _logger.LogDebug(
                "Fusion destination not found for rune {RuneName}. Element: {ElementType}, Rune type: {RuneType}, Target rarity: {TargetRarity}, Target tier: {TargetTier}",
                playerRune.Rune.Name, playerRune.Rune.Element, playerRune.Rune.RuneType, expectedRarity, expectedTier);

            throw new RuneNotFoundException("The resulting rune could not be found. Please contact support.");
        }

        _logger.LogDebug(
            "Resolved fusion destination rune {RuneName}. Rune ID: {RuneId}, Target tier: {TargetTier}, Rarity: {Rarity}",
            expectedRune.Name, expectedRune.Id, expectedTier, expectedRune.Rarity);

        return (expectedRune, expectedTier);
    }

    private List<IngredientChange> CalculateRecipeIngredientReturns(Player player, int tier,
        List<RecipeIngredient> ingredients)
    {
        var returnedIngredients = new List<IngredientChange>();

        foreach (var ingredient in ingredients)
        {
            var returnedQuantity = checked(Math.Max(1, ingredient.Quantity / 2) * tier);

            // Validate each destination before awarding anything.
            ValidateIngredientAward(player, ingredient.Ingredient, returnedQuantity);

            _logger.LogTrace(
                "Calculated rune destruction refund for ingredient {IngredientName}. Ingredient ID: {IngredientId}, Original recipe quantity: {RecipeQuantity}, Rune tier: {RuneTier}, Refund quantity: {RefundQuantity}",
                ingredient.Ingredient.Name, ingredient.IngredientId, ingredient.Quantity, tier, returnedQuantity);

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

        _logger.LogDebug(
            "Resolving essence transmutation destination. Current rarity: {CurrentRarity}, Target rarity: {TargetRarity}",
            currentRarity, nextRarity);

        var nextEssence = _ingredientDao.GetEssenceByRarity(nextRarity);

        if (nextEssence == null)
        {
            _logger.LogDebug("Essence transmutation destination not found for rarity {TargetRarity}.", nextRarity);

            throw new IngredientNotFoundException("The required ingredient was not found in the database.");
        }

        _logger.LogDebug(
            "Resolved essence transmutation destination {EssenceName}. Essence ID: {EssenceId}, Rarity: {Rarity}",
            nextEssence.Name, nextEssence.Id, nextEssence.EssenceRarity);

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

        var existingRune = player.Inventory.Runes.SingleOrDefault(ir => ir.RuneId == rune.Id && ir.Tier == tier);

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
            player.Inventory.Ingredients.SingleOrDefault(ii => ii.IngredientId == ingredient.Id);

        if (existingIngredient != null)
        {
            // Verify that the entire refund can be awarded.
            _ = checked(existingIngredient.Quantity + quantity);
        }
    }
}