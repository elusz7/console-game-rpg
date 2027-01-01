using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Services;
using ConsoleGameEntities.Exceptions.Recipes;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class CraftingServiceTests
{
    private const int PlayerId = 1;
    private const int RecipeId = 10;
    private const int RuneId = 20;
    private const int ExpectedRuneId = 21;
    private const int IngredientId = 30;
    private const int ExpectedIngredientId = 40;

    private Mock<IRuneDao> _runeDaoMock = null!;
    private Mock<IIngredientDao> _ingredientDaoMock = null!;
    private Mock<IRecipeDao> _recipeDaoMock = null!;
    private Mock<ILogger<CraftingService>> _loggerMock = null!;
    private CraftingService _service = null!;
    private Player _player = null!;

    [TestInitialize]
    public void Setup()
    {
        _runeDaoMock = new Mock<IRuneDao>();
        _ingredientDaoMock = new Mock<IIngredientDao>();
        _recipeDaoMock = new Mock<IRecipeDao>();
        _loggerMock = new Mock<ILogger<CraftingService>>();
        _player = new Player { Id = PlayerId, Name = "Test Player" };
        _player.Inventory = new Inventory { Id = 2, PlayerId = PlayerId, Player = _player };
        _service = new CraftingService(_runeDaoMock.Object,
            _ingredientDaoMock.Object, _recipeDaoMock.Object, _loggerMock.Object);
    }

    // ---------- CraftRune: validation, consumption, award ----------

    [TestMethod]
    public void CraftRune_WhenRecipeDoesNotExist_ThrowsRecipeNotFoundException()
    {
        _recipeDaoMock.Setup(r => r.GetRecipeById(RecipeId)).Returns((Recipe?)null);
        Assert.ThrowsException<RecipeNotFoundException>(() => _service.CraftRune(_player, RecipeId));
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void CraftRune_WhenPlayerDoesNotOwnRequiredIngredient_ThrowsIngredientNotFoundException()
    {
        SetupRecipe();
        Assert.ThrowsException<IngredientNotFoundException>(() => _service.CraftRune(_player, RecipeId));
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void CraftRune_WhenIngredientQuantityIsInsufficient_ThrowsIngredientQuantityException()
    {
        SetupRecipe(requiredQuantity: 3);
        AddOwnedIngredient(IngredientId, 2);
        Assert.ThrowsException<IngredientQuantityException>(() => _service.CraftRune(_player, RecipeId));
        Assert.AreEqual(2, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void CraftRune_WhenIngredientQuantityMatchesRequirement_ConsumesAllAvailableCopies()
    {
        SetupRecipe(requiredQuantity: 3);
        AddOwnedIngredient(IngredientId, 3);
        _service.CraftRune(_player, RecipeId);
        Assert.AreEqual(0, OwnedIngredient(IngredientId).Quantity); // Current Inventory leaves zero entries.
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void CraftRune_WhenIngredientQuantityExceedsRequirement_UpdatesRemainingQuantity()
    {
        SetupRecipe(requiredQuantity: 3);
        AddOwnedIngredient(IngredientId, 5);
        _service.CraftRune(_player, RecipeId);
        Assert.AreEqual(2, OwnedIngredient(IngredientId).Quantity);
    }

    [TestMethod]
    public void CraftRune_WhenMultipleIngredientsAreRequired_ConsumesAllIngredients()
    {
        SetupRecipe(2, CreateRecipeIngredient(31, 4));
        AddOwnedIngredient(IngredientId, 2);
        AddOwnedIngredient(31, 6);
        _service.CraftRune(_player, RecipeId);
        Assert.AreEqual(0, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(2, OwnedIngredient(31).Quantity);
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void CraftRune_WhenCraftingSucceeds_AddsRuneAtTierOne()
    {
        SetupRecipe(requiredQuantity: 3);
        AddOwnedIngredient(IngredientId, 3);
        _service.CraftRune(_player, RecipeId);
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void CraftRune_WhenCraftingSucceeds_ReturnsCraftingResult()
    {
        SetupRecipe(requiredQuantity: 3);
        AddOwnedIngredient(IngredientId, 3);
        var result = _service.CraftRune(_player, RecipeId);
        Assert.AreEqual(RuneId, result.CraftedRune.Id);
        Assert.AreEqual(1, result.IngredientsConsumed.Count);
        Assert.AreEqual(IngredientId, result.IngredientsConsumed[0].Ingredient.Id);
        Assert.AreEqual(3, result.IngredientsConsumed[0].Quantity);
    }

    // ---------- CraftRune: malformed recipes ----------

    [TestMethod]
    public void CraftRune_WhenRecipeHasNoIngredients_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(1);
        recipe.Ingredients.Clear();
        AssertInvalidCraftRecipe(recipe);
    }

    private void AssertInvalidCraftRecipe(Recipe recipe)
    {
        _recipeDaoMock.Setup(r => r.GetRecipeById(RecipeId)).Returns(recipe);
        Assert.ThrowsException<InvalidRecipeException>(() => _service.CraftRune(_player, RecipeId));
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void CraftRune_WhenRecipeHasNoRune_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(3);
        recipe.Rune = null!;
        AssertInvalidCraftRecipe(recipe);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void CraftRune_WhenIngredientQuantityIsInvalid_ThrowsInvalidRecipeException(int quantity)
        => AssertInvalidCraftRecipe(CreateRecipe(quantity));

    [TestMethod]
    public void CraftRune_WhenIngredientDefinitionIsMissing_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(3);
        recipe.Ingredients[0].Ingredient = null!;
        AssertInvalidCraftRecipe(recipe);
    }

    [TestMethod]
    public void CraftRune_WhenRecipeHasDuplicateIngredientEntries_ThrowsInvalidRecipeException()
        => AssertInvalidCraftRecipe(CreateRecipe(2, CreateRecipeIngredient(IngredientId, 3)));

    [TestMethod]
    public void CraftRune_WhenLaterIngredientIsMissing_PreservesEarlierIngredient()
    {
        SetupRecipe(2, CreateRecipeIngredient(31, 4));
        AddOwnedIngredient(IngredientId, 2);
        Assert.ThrowsException<IngredientNotFoundException>(() => _service.CraftRune(_player, RecipeId));
        Assert.AreEqual(2, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
    }

    // ---------- FuseRune ----------

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(4)]
    public void FuseRune_WhenTierIsInvalid_ThrowsRuneFusionException(int tier)
        => Assert.ThrowsException<RuneFusionException>(() => _service.FuseRune(_player, RuneId, tier));

    [TestMethod]
    public void FuseRune_WhenPlayerDoesNotOwnRune_ThrowsRuneNotFoundException()
        => Assert.ThrowsException<RuneNotFoundException>(() => _service.FuseRune(_player, RuneId, 1));

    [TestMethod]
    public void FuseRune_WhenInsufficientUnequippedRunes_ThrowsRuneQuantityException()
    {
        AddOwnedRune(quantity: 2);
        Assert.ThrowsException<RuneQuantityException>(() => _service.FuseRune(_player, RuneId, 1));
        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_WhenAllRunesAreEquipped_ThrowsRuneQuantityException()
    {
        AddOwnedRune(quantity: 3, equippedCount: 3);
        Assert.ThrowsException<RuneQuantityException>(() => _service.FuseRune(_player, RuneId, 1));
        Assert.AreEqual(3, OwnedRune(RuneId, 1).EquippedRunes.Count);
    }

    [TestMethod]
    public void FuseRune_WhenMythicRuneIsTierThree_ThrowsRuneFusionException()
    {
        AddOwnedRune(quantity: 3, tier: 3, rarity: RarityLevel.Mythic);
        Assert.ThrowsException<RuneFusionException>(() => _service.FuseRune(_player, RuneId, 3));
        Assert.AreEqual(3, OwnedRune(RuneId, 3).Quantity);
        _runeDaoMock.Verify(d => d.FindRune(It.IsAny<ElementType>(), It.IsAny<RarityLevel>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void FuseRune_WhenResultingRuneDoesNotExist_ThrowsRuneNotFoundException()
    {
        AddOwnedRune(quantity: 3);
        Assert.ThrowsException<RuneNotFoundException>(() => _service.FuseRune(_player, RuneId, 1));
        Assert.AreEqual(3, OwnedRune(RuneId, 1).Quantity);
    }

    [DataTestMethod]
    [DataRow(1, RarityLevel.Common, 2, RarityLevel.Common)]
    [DataRow(2, RarityLevel.Common, 3, RarityLevel.Common)]
    [DataRow(1, RarityLevel.Mythic, 2, RarityLevel.Mythic)]
    [DataRow(2, RarityLevel.Mythic, 3, RarityLevel.Mythic)]
    [DataRow(3, RarityLevel.Common, 1, RarityLevel.Uncommon)]
    [DataRow(3, RarityLevel.Uncommon, 1, RarityLevel.Rare)]
    [DataRow(3, RarityLevel.Rare, 1, RarityLevel.Epic)]
    [DataRow(3, RarityLevel.Epic, 1, RarityLevel.Legendary)]
    [DataRow(3, RarityLevel.Legendary, 1, RarityLevel.Mythic)]
    public void FuseRune_WhenSuccessful_ProducesExpectedTierAndRarity(
        int tier, RarityLevel rarity, int expectedTier, RarityLevel expectedRarity)
    {
        SetupSuccessfulFusion(tier: tier, rarity: rarity);
        var result = _service.FuseRune(_player, RuneId, tier);
        Assert.AreEqual(expectedTier, result.ResultTier);
        Assert.AreEqual(tier == 3 ? ExpectedRuneId : RuneId, result.ResultRune.Id);
        Assert.AreEqual(expectedRarity, result.ResultRune.Rarity);
        Assert.AreEqual(ElementType.Fire, result.ResultRune.Element);
        _runeDaoMock.Verify(d => d.FindRune(ElementType.Fire, expectedRarity, "WeaponRune"), Times.Once);
        Assert.AreEqual(0, OwnedRune(RuneId, tier).Quantity);
        Assert.AreEqual(1, OwnedRune(tier == 3 ? ExpectedRuneId : RuneId, expectedTier).Quantity);
    }

    [TestMethod]
    public void FuseRune_WhenMoreThanThreeRunesExist_LeavesRemainder()
    {
        SetupSuccessfulFusion(quantity: 5);
        _service.FuseRune(_player, RuneId, 1);
        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_WhenSomeRunesAreEquipped_PreservesEquippedRunes()
    {
        SetupSuccessfulFusion(quantity: 4, equippedCount: 1);
        var original = OwnedRune(RuneId, 1).EquippedRunes.Single();
        _service.FuseRune(_player, RuneId, 1);
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
        Assert.AreEqual(1, OwnedRune(RuneId, 1).EquippedRunes.Count);
        Assert.AreSame(original, OwnedRune(RuneId, 1).EquippedRunes.Single());
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FuseRune_WhenFusionSucceeds_PreservesRuneType(bool isArmor)
    {
        SetupSuccessfulFusion(isArmor: isArmor);
        var result = _service.FuseRune(_player, RuneId, 1);
        Assert.AreEqual(isArmor ? "ArmorRune" : "WeaponRune", result.ResultRune.RuneType);
        _runeDaoMock.Verify(d => d.FindRune(ElementType.Fire, RarityLevel.Common,
            isArmor ? "ArmorRune" : "WeaponRune"), Times.Once);
    }

    [TestMethod]
    public void FuseRune_WhenFusionSucceeds_ReturnsCorrectFusionResult()
    {
        SetupSuccessfulFusion();
        var result = _service.FuseRune(_player, RuneId, 1);
        Assert.AreEqual(RuneId, result.ConsumedRune.Id);
        Assert.AreEqual(1, result.ConsumedTier);
        Assert.AreEqual(RuneId, result.ResultRune.Id);
        Assert.AreEqual(2, result.ResultTier);
    }

    // ---------- DestroyRune ----------

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(4)]
    public void DestroyRune_WhenTierIsInvalid_ThrowsRuneFusionException(int tier)
        => Assert.ThrowsException<RuneFusionException>(() => _service.DestroyRune(_player, RuneId, tier));

    [TestMethod]
    public void DestroyRune_WhenPlayerDoesNotOwnRune_ThrowsRuneNotFoundException()
    {
        Assert.ThrowsException<RuneNotFoundException>(() => _service.DestroyRune(_player, RuneId, 1));
        _recipeDaoMock.Verify(d => d.GetRecipeByRuneId(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void DestroyRune_WhenAllRunesAreEquipped_ThrowsRuneQuantityException()
    {
        AddOwnedRune(quantity: 2, equippedCount: 2);
        Assert.ThrowsException<RuneQuantityException>(() => _service.DestroyRune(_player, RuneId, 1));
        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void DestroyRune_WhenRecipeDoesNotExist_ThrowsRecipeNotFoundException()
    {
        AddOwnedRune(quantity: 1);
        Assert.ThrowsException<RecipeNotFoundException>(() => _service.DestroyRune(_player, RuneId, 1));
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void DestroyRune_WhenRecipeHasNoIngredients_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(1);
        recipe.Ingredients.Clear();
        AssertInvalidDestructionRecipe(recipe);
    }

    [DataTestMethod]
    [DataRow(1, 1, 1, 2)]
    [DataRow(2, 2, 2, 4)]
    [DataRow(3, 3, 3, 6)]
    public void DestroyRune_WhenDestroyed_ReturnsCorrectIngredientQuantities(
        int tier, int first, int second, int third)
    {
        SetupRuneAndRecipeForDestruction(tier: tier);
        _service.DestroyRune(_player, RuneId, tier);
        Assert.AreEqual(first, OwnedIngredient(31).Quantity);
        Assert.AreEqual(second, OwnedIngredient(32).Quantity);
        Assert.AreEqual(third, OwnedIngredient(33).Quantity);
        Assert.AreEqual(0, OwnedRune(RuneId, tier).Quantity);
    }

    [TestMethod]
    public void DestroyRune_WhenMultipleCopiesExist_ConsumesOnlyOneRune()
    {
        SetupRuneAndRecipeForDestruction(quantity: 3);
        _service.DestroyRune(_player, RuneId, 1);
        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void DestroyRune_WhenSomeCopiesAreEquipped_PreservesEquippedRunes()
    {
        SetupRuneAndRecipeForDestruction(quantity: 3, equippedCount: 1);
        var equipped = OwnedRune(RuneId, 1).EquippedRunes.Single();
        _service.DestroyRune(_player, RuneId, 1);
        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
        Assert.AreSame(equipped, OwnedRune(RuneId, 1).EquippedRunes.Single());
    }

    [TestMethod]
    public void DestroyRune_WhenDestructionSucceeds_ReturnsCorrectDestructionResult()
    {
        SetupRuneAndRecipeForDestruction(tier: 2);
        var result = _service.DestroyRune(_player, RuneId, 2);
        Assert.AreEqual(RuneId, result.DestroyedRune.Id);
        Assert.AreEqual(2, result.DestroyedTier);
        Assert.AreEqual(3, result.IngredientsReturned.Count);
        Assert.AreEqual(2, result.IngredientsReturned.Single(x => x.Ingredient.Id == 31).Quantity);
        Assert.AreEqual(2, result.IngredientsReturned.Single(x => x.Ingredient.Id == 32).Quantity);
        Assert.AreEqual(4, result.IngredientsReturned.Single(x => x.Ingredient.Id == 33).Quantity);
    }

    [TestMethod]
    public void DestroyRune_WhenRecipeHasNoRune_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(1);
        recipe.Rune = null!;
        AssertInvalidDestructionRecipe(recipe);
    }

    [TestMethod]
    public void DestroyRune_WhenRecipeContainsNullIngredient_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(1);
        recipe.Ingredients.Add(null!);
        AssertInvalidDestructionRecipe(recipe);
    }

    [TestMethod]
    public void DestroyRune_WhenIngredientDefinitionIsMissing_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(1);
        recipe.Ingredients[0].Ingredient = null!;
        AssertInvalidDestructionRecipe(recipe);
    }

    [TestMethod]
    public void DestroyRune_WhenIngredientIdDoesNotMatchDefinition_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(1);
        recipe.Ingredients[0].Ingredient.Id = ExpectedIngredientId;
        AssertInvalidDestructionRecipe(recipe);
    }

    [TestMethod]
    public void DestroyRune_WhenRecipeHasDuplicateIngredientEntries_ThrowsInvalidRecipeException()
        => AssertInvalidDestructionRecipe(CreateRecipe(1, CreateRecipeIngredient(IngredientId, 2)));

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void DestroyRune_WhenIngredientQuantityIsInvalid_ThrowsInvalidRecipeException(int quantity)
        => AssertInvalidDestructionRecipe(CreateRecipe(quantity));

    // ---------- TransmuteEssence ----------

    [TestMethod]
    public void TransmuteEssence_WhenPlayerDoesNotOwnEssence_ThrowsIngredientNotFoundException()
        => Assert.ThrowsException<IngredientNotFoundException>(
            () => _service.TransmuteEssence(_player, IngredientId));

    [TestMethod]
    public void TransmuteEssence_WhenIngredientIsNotEssence_ThrowsInvalidIngredientException()
    {
        AddOwnedIngredient(IngredientId, 5, ComponentType.Core);
        Assert.ThrowsException<InvalidIngredientException>(() => _service.TransmuteEssence(_player, IngredientId));
    }

    [TestMethod]
    public void TransmuteEssence_WhenEssenceHasNoRarity_ThrowsInvalidIngredientException()
    {
        AddOwnedIngredient(IngredientId, 5, ComponentType.Essence, null);
        Assert.ThrowsException<InvalidIngredientException>(() => _service.TransmuteEssence(_player, IngredientId));
    }

    [TestMethod]
    public void TransmuteEssence_WhenEssenceIsMythic_ThrowsInvalidIngredientException()
    {
        AddOwnedIngredient(IngredientId, 5, ComponentType.Essence, RarityLevel.Mythic);
        Assert.ThrowsException<InvalidIngredientException>(() => _service.TransmuteEssence(_player, IngredientId));
    }

    [TestMethod]
    public void TransmuteEssence_WhenQuantityIsBelowFive_ThrowsIngredientQuantityException()
    {
        AddOwnedIngredient(IngredientId, 4);
        Assert.ThrowsException<IngredientQuantityException>(() => _service.TransmuteEssence(_player, IngredientId));
        Assert.AreEqual(4, OwnedIngredient(IngredientId).Quantity);
    }

    [TestMethod]
    public void TransmuteEssence_WhenQuantityIsExactlyFive_ConsumesOriginalEssence()
    {
        SetupSuccessfulTransmutation(quantity: 5);
        _service.TransmuteEssence(_player, IngredientId);
        Assert.AreEqual(0, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(1, OwnedIngredient(ExpectedIngredientId).Quantity);
    }

    [TestMethod]
    public void TransmuteEssence_WhenQuantityExceedsFive_UpdatesRemainingQuantity()
    {
        SetupSuccessfulTransmutation(quantity: 7);
        _service.TransmuteEssence(_player, IngredientId);
        Assert.AreEqual(2, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(1, OwnedIngredient(ExpectedIngredientId).Quantity);
    }

    [TestMethod]
    public void TransmuteEssence_WhenNextEssenceDoesNotExist_ThrowsIngredientNotFoundException()
    {
        AddOwnedIngredient(IngredientId, 5);
        Assert.ThrowsException<IngredientNotFoundException>(() => _service.TransmuteEssence(_player, IngredientId));
        Assert.AreEqual(5, OwnedIngredient(IngredientId).Quantity);
        Assert.IsFalse(_player.Inventory.Ingredients.Any(i => i.IngredientId == ExpectedIngredientId));
    }

    [DataTestMethod]
    [DataRow(RarityLevel.Common, RarityLevel.Uncommon)]
    [DataRow(RarityLevel.Uncommon, RarityLevel.Rare)]
    [DataRow(RarityLevel.Rare, RarityLevel.Epic)]
    [DataRow(RarityLevel.Epic, RarityLevel.Legendary)]
    [DataRow(RarityLevel.Legendary, RarityLevel.Mythic)]
    public void TransmuteEssence_WhenEssenceIsTransmuted_AddsNextRarityEssence(
        RarityLevel currentRarity, RarityLevel expectedRarity)
    {
        SetupSuccessfulTransmutation(5, currentRarity, expectedRarity);
        var result = _service.TransmuteEssence(_player, IngredientId);
        Assert.AreEqual(expectedRarity, OwnedIngredient(ExpectedIngredientId).Ingredient.EssenceRarity);
        Assert.AreEqual(1, OwnedIngredient(ExpectedIngredientId).Quantity);
        _ingredientDaoMock.Verify(d => d.GetEssenceByRarity(expectedRarity), Times.Once);
        Assert.AreEqual(currentRarity, result.ConsumedEssence.EssenceRarity);
        Assert.AreEqual(expectedRarity, result.ProducedEssence.EssenceRarity);
    }

    [TestMethod]
    public void TransmuteEssence_WhenTransmutationSucceeds_ReturnsCorrectTransmutationResult()
    {
        SetupSuccessfulTransmutation();
        var result = _service.TransmuteEssence(_player, IngredientId);
        Assert.AreEqual(IngredientId, result.ConsumedEssence.Id);
        Assert.AreEqual(ExpectedIngredientId, result.ProducedEssence.Id);
        Assert.AreEqual(ComponentType.Essence, result.ConsumedEssence.ComponentType);
        Assert.AreEqual(ComponentType.Essence, result.ProducedEssence.ComponentType);
    }

    // ---------- Helpers ----------

    private static Rune CreateRuneDefinition(int id, RarityLevel rarity, bool isArmor = false)
    {
        Rune rune = isArmor ? new ArmorRune() : new WeaponRune();
        rune.Id = id;
        rune.Name = $"Test Rune {id}";
        rune.RuneType = isArmor ? "ArmorRune" : "WeaponRune";
        rune.Element = ElementType.Fire;
        rune.Rarity = rarity;
        rune.Power = 10;
        return rune;
    }

    private static RecipeIngredient CreateRecipeIngredient(int id, int quantity) => new()
    {
        IngredientId = id,
        Ingredient = new Ingredient { Id = id, Name = $"Ingredient {id}" },
        Quantity = quantity
    };

    private static Recipe CreateRecipe(int quantity, params RecipeIngredient[] extra)
    {
        List<RecipeIngredient> ingredients =
        [
            CreateRecipeIngredient(IngredientId, quantity),
            .. extra
        ];
        return new Recipe
        {
            Id = RecipeId,
            RuneId = RuneId,
            Rune = CreateRuneDefinition(RuneId, RarityLevel.Common),
            Name = "Test Recipe",
            Ingredients = ingredients
        };
    }

    private void SetupRecipe(int requiredQuantity = 3, params RecipeIngredient[] extra)
        => _recipeDaoMock.Setup(d => d.GetRecipeById(RecipeId))
            .Returns(CreateRecipe(requiredQuantity, extra));

    private void AddOwnedIngredient(int id, int quantity, ComponentType type = ComponentType.Essence, RarityLevel? rarity = RarityLevel.Common)
    {
        var ingredient = new Ingredient
        {
            Id = id,
            Name = $"Ingredient {id}",
            ComponentType = type,
            EssenceRarity = rarity
        };
        var owned = new InventoryIngredient
        {
            Inventory = _player.Inventory,
            InventoryId = _player.Inventory.Id,
            IngredientId = id,
            Ingredient = ingredient,
            Quantity = quantity
        };
        _player.Inventory.Ingredients.Add(owned);
    }

    private InventoryIngredient OwnedIngredient(int id)
        => _player.Inventory.Ingredients.Single(i => i.IngredientId == id);

    private void AddOwnedRune(int quantity = 3, int equippedCount = 0, int tier = 1, RarityLevel rarity = RarityLevel.Common, bool isArmor = false)
    {
        var owned = new InventoryRune
        {
            Inventory = _player.Inventory,
            InventoryId = _player.Inventory.Id,
            RuneId = RuneId,
            Rune = CreateRuneDefinition(RuneId, rarity, isArmor),
            Tier = tier,
            Quantity = quantity
        };
        for (var i = 0; i < equippedCount; i++)
        {
            var equipped = new EquippedRune { InventoryRune = owned, Tier = tier };
            if (isArmor) equipped.Armor = new Armor();
            else equipped.Weapon = new Weapon();
            owned.EquippedRunes.Add(equipped);
        }
        _player.Inventory.Runes.Add(owned);
    }

    private InventoryRune OwnedRune(int id, int tier)
        => _player.Inventory.Runes.Single(r => r.RuneId == id && r.Tier == tier);

    private void SetupSuccessfulFusion(
        int tier = 1, RarityLevel rarity = RarityLevel.Common,
        int quantity = 3, int equippedCount = 0, bool isArmor = false)
    {
        AddOwnedRune(quantity, equippedCount, tier, rarity, isArmor);
        var expectedRarity = tier == 3 ? rarity + 1 : rarity;
        _runeDaoMock.Setup(d => d.FindRune(ElementType.Fire, expectedRarity,
                isArmor ? "ArmorRune" : "WeaponRune"))
            .Returns(tier == 3 ? CreateRuneDefinition(ExpectedRuneId, expectedRarity, isArmor) : OwnedRune(RuneId, tier).Rune);
    }

    private void SetupRuneAndRecipeForDestruction(
        int quantity = 1, int equippedCount = 0, int tier = 1)
    {
        AddOwnedRune(quantity, equippedCount, tier);
        var recipe = CreateRecipe(1,
            CreateRecipeIngredient(32, 3), CreateRecipeIngredient(33, 5));
        // Keep the original refund test's first ingredient ID at 31.
        recipe.Ingredients[0] = CreateRecipeIngredient(31, 1);
        _recipeDaoMock.Setup(d => d.GetRecipeByRuneId(RuneId)).Returns(recipe);
    }

    private void AssertInvalidDestructionRecipe(Recipe recipe)
    {
        AddOwnedRune(quantity: 1);
        _recipeDaoMock.Setup(d => d.GetRecipeByRuneId(RuneId)).Returns(recipe);
        Assert.ThrowsException<InvalidRecipeException>(() => _service.DestroyRune(_player, RuneId, 1));
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
    }

    private void SetupSuccessfulTransmutation(
        int quantity = 5,
        RarityLevel currentRarity = RarityLevel.Common,
        RarityLevel expectedRarity = RarityLevel.Uncommon)
    {
        AddOwnedIngredient(IngredientId, quantity, ComponentType.Essence, currentRarity);
        _ingredientDaoMock.Setup(d => d.GetEssenceByRarity(expectedRarity))
            .Returns(new Ingredient
            {
                Id = ExpectedIngredientId,
                Name = $"{expectedRarity} Essence",
                ComponentType = ComponentType.Essence,
                EssenceRarity = expectedRarity
            });
    }

    [TestMethod]
    public void CraftRune_ResultRuneQuantityOverflow_PreservesIngredients()
    {
        // Arrange
        SetupRecipe(requiredQuantity: 3);

        AddOwnedIngredient(IngredientId, 5);
        AddOwnedRune(quantity: int.MaxValue);

        var originalIngredientQuantity = OwnedIngredient(IngredientId).Quantity;
        var originalRuneQuantity = OwnedRune(RuneId, 1).Quantity;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => _service.CraftRune(_player, RecipeId));

        // Assert
        Assert.AreEqual(
            originalIngredientQuantity,
            OwnedIngredient(IngredientId).Quantity);

        Assert.AreEqual(
            originalRuneQuantity,
            OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_ResultRuneQuantityOverflow_PreservesSourceRunes()
    {
        // Arrange
        SetupSuccessfulFusion(quantity: 5);

        var destinationRune = new InventoryRune
        {
            Inventory = _player.Inventory,
            InventoryId = _player.Inventory.Id,
            RuneId = RuneId,
            Rune = OwnedRune(RuneId, 1).Rune,
            Tier = 2,
            Quantity = int.MaxValue,
            EquippedRunes = []
        };

        _player.Inventory.Runes.Add(destinationRune);

        var originalSourceQuantity = OwnedRune(RuneId, 1).Quantity;
        var originalDestinationQuantity = destinationRune.Quantity;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => _service.FuseRune(_player, RuneId, 1));

        // Assert
        Assert.AreEqual(
            originalSourceQuantity,
            OwnedRune(RuneId, 1).Quantity);

        Assert.AreEqual(
            originalDestinationQuantity,
            OwnedRune(RuneId, 2).Quantity);
    }

    [TestMethod]
    public void DestroyRune_IngredientQuantityOverflow_PreservesRuneAndIngredients()
    {
        // Arrange
        SetupRuneAndRecipeForDestruction(quantity: 2);

        AddOwnedIngredient(31, int.MaxValue);

        var originalRuneQuantity = OwnedRune(RuneId, 1).Quantity;
        var originalIngredientQuantity = OwnedIngredient(31).Quantity;
        var originalIngredientCount = _player.Inventory.Ingredients.Count;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => _service.DestroyRune(_player, RuneId, 1));

        // Assert
        Assert.AreEqual(
            originalRuneQuantity,
            OwnedRune(RuneId, 1).Quantity);

        Assert.AreEqual(
            originalIngredientQuantity,
            OwnedIngredient(31).Quantity);

        Assert.AreEqual(
            originalIngredientCount,
            _player.Inventory.Ingredients.Count);

        Assert.IsFalse(
            _player.Inventory.Ingredients.Any(
                i => i.IngredientId == 32 || i.IngredientId == 33));
    }

    [TestMethod]
    public void DestroyRune_SecondIngredientAwardOverflow_PreservesAllQuantities()
    {
        // Arrange
        SetupRuneAndRecipeForDestruction(quantity: 2);

        AddOwnedIngredient(31, 10);
        AddOwnedIngredient(32, int.MaxValue);

        var originalRuneQuantity = OwnedRune(RuneId, 1).Quantity;
        var originalFirstIngredientQuantity = OwnedIngredient(31).Quantity;
        var originalSecondIngredientQuantity = OwnedIngredient(32).Quantity;
        var originalIngredientCount = _player.Inventory.Ingredients.Count;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => _service.DestroyRune(_player, RuneId, 1));

        // Assert
        Assert.AreEqual(
            originalRuneQuantity,
            OwnedRune(RuneId, 1).Quantity);

        Assert.AreEqual(
            originalFirstIngredientQuantity,
            OwnedIngredient(31).Quantity);

        Assert.AreEqual(
            originalSecondIngredientQuantity,
            OwnedIngredient(32).Quantity);

        Assert.AreEqual(
            originalIngredientCount,
            _player.Inventory.Ingredients.Count);

        Assert.IsFalse(
            _player.Inventory.Ingredients.Any(
                i => i.IngredientId == 33));
    }

    [TestMethod]
    public void TransmuteEssence_ResultQuantityOverflow_PreservesOriginalEssence()
    {
        // Arrange
        SetupSuccessfulTransmutation(quantity: 7);

        AddOwnedIngredient(
            ExpectedIngredientId,
            int.MaxValue,
            ComponentType.Essence,
            RarityLevel.Uncommon);

        var originalSourceQuantity = OwnedIngredient(IngredientId).Quantity;
        var originalDestinationQuantity =
            OwnedIngredient(ExpectedIngredientId).Quantity;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => _service.TransmuteEssence(_player, IngredientId));

        // Assert
        Assert.AreEqual(
            originalSourceQuantity,
            OwnedIngredient(IngredientId).Quantity);

        Assert.AreEqual(
            originalDestinationQuantity,
            OwnedIngredient(ExpectedIngredientId).Quantity);
    }


    [TestMethod]
    public void CraftRune_NullPlayer_ThrowsArgumentNullException()
    {
        // Act & Assert
        Assert.ThrowsException<ArgumentNullException>(
            () => _service.CraftRune(null!, RecipeId));

        _recipeDaoMock.Verify(
            d => d.GetRecipeById(It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public void FuseRune_NullPlayer_ThrowsArgumentNullException()
    {
        // Act & Assert
        Assert.ThrowsException<ArgumentNullException>(
            () => _service.FuseRune(null!, RuneId, 1));

        _runeDaoMock.Verify(
            d => d.FindRune(
                It.IsAny<ElementType>(),
                It.IsAny<RarityLevel>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public void DestroyRune_NullPlayer_ThrowsArgumentNullException()
    {
        // Act & Assert
        Assert.ThrowsException<ArgumentNullException>(
            () => _service.DestroyRune(null!, RuneId, 1));

        _recipeDaoMock.Verify(
            d => d.GetRecipeByRuneId(It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public void TransmuteEssence_NullPlayer_ThrowsArgumentNullException()
    {
        // Act & Assert
        Assert.ThrowsException<ArgumentNullException>(
            () => _service.TransmuteEssence(null!, IngredientId));

        _ingredientDaoMock.Verify(
            d => d.GetEssenceByRarity(It.IsAny<RarityLevel>()),
            Times.Never);
    }

    // ---------- Additional transaction and identity regression tests ----------

    [TestMethod]
    public void CraftRune_WhenLaterIngredientIsInsufficient_PreservesAllIngredients()
    {
        SetupRecipe(2, CreateRecipeIngredient(31, 4));
        AddOwnedIngredient(IngredientId, 5);
        AddOwnedIngredient(31, 3);

        Assert.ThrowsException<IngredientQuantityException>(() => _service.CraftRune(_player, RecipeId));

        Assert.AreEqual(5, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(3, OwnedIngredient(31).Quantity);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void CraftRune_WhenTierOneAlreadyOwned_IncrementsOnlyTierOneStack()
    {
        SetupRecipe();
        AddOwnedIngredient(IngredientId, 3);
        AddOwnedRune(quantity: 2, tier: 1);
        AddOwnedRune(quantity: 4, tier: 2);
        var existing = OwnedRune(RuneId, 1);

        _service.CraftRune(_player, RecipeId);

        Assert.AreSame(existing, OwnedRune(RuneId, 1));
        Assert.AreEqual(3, existing.Quantity);
        Assert.AreEqual(4, OwnedRune(RuneId, 2).Quantity);
        Assert.AreEqual(2, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, OwnedIngredient(IngredientId).Quantity);
    }

    [TestMethod]
    public void CraftRune_WhenRuneIdDoesNotMatchDefinition_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(3);
        recipe.RuneId = ExpectedRuneId;
        AddOwnedIngredient(IngredientId, 5);

        AssertInvalidCraftRecipe(recipe);

        Assert.AreEqual(5, OwnedIngredient(IngredientId).Quantity);
    }

    [TestMethod]
    public void CraftRune_WhenIngredientListIsNull_ThrowsInvalidRecipeException()
    {
        var recipe = CreateRecipe(3);
        recipe.Ingredients = null!;

        AssertInvalidCraftRecipe(recipe);
    }

    [TestMethod]
    public void FuseRune_WhenDestinationStackExists_MergesAwardAndPreservesEquippedCopies()
    {
        SetupSuccessfulFusion(quantity: 4, equippedCount: 1);
        AddOwnedRune(quantity: 2, equippedCount: 1, tier: 2);
        var source = OwnedRune(RuneId, 1);
        var destination = OwnedRune(RuneId, 2);
        var equippedSource = source.EquippedRunes.Single();
        var equippedDestination = destination.EquippedRunes.Single();

        var result = _service.FuseRune(_player, RuneId, 1);

        Assert.AreSame(source.Rune, result.ResultRune);
        Assert.AreSame(destination, OwnedRune(RuneId, 2));
        Assert.AreEqual(1, source.Quantity);
        Assert.AreEqual(3, destination.Quantity);
        Assert.AreSame(equippedSource, source.EquippedRunes.Single());
        Assert.AreSame(equippedDestination, destination.EquippedRunes.Single());
        Assert.AreEqual(2, _player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void FuseRune_WhenWrongTierHasEnoughCopies_DoesNotConsumeThem()
    {
        AddOwnedRune(quantity: 2, tier: 1);
        AddOwnedRune(quantity: 4, tier: 2);

        Assert.ThrowsException<RuneQuantityException>(() => _service.FuseRune(_player, RuneId, 1));

        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
        Assert.AreEqual(4, OwnedRune(RuneId, 2).Quantity);
        _runeDaoMock.Verify(d => d.FindRune(It.IsAny<ElementType>(), It.IsAny<RarityLevel>(), It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void FuseRune_RarityUpgradeDestinationOverflow_PreservesSourceAndDestination()
    {
        SetupSuccessfulFusion(tier: 3, rarity: RarityLevel.Legendary, quantity: 4);
        var destination = new InventoryRune
        {
            Inventory = _player.Inventory, InventoryId = _player.Inventory.Id,
            RuneId = ExpectedRuneId, Rune = CreateRuneDefinition(ExpectedRuneId, RarityLevel.Mythic),
            Tier = 1, Quantity = int.MaxValue
        };
        _player.Inventory.Runes.Add(destination);

        Assert.ThrowsException<OverflowException>(() => _service.FuseRune(_player, RuneId, 3));

        Assert.AreEqual(4, OwnedRune(RuneId, 3).Quantity);
        Assert.AreEqual(int.MaxValue, destination.Quantity);
    }

    [TestMethod]
    public void DestroyRune_WhenIngredientsAlreadyOwned_MergesRefunds()
    {
        SetupRuneAndRecipeForDestruction(tier: 2);
        AddOwnedIngredient(31, 8);
        AddOwnedIngredient(33, 10);
        var existing = OwnedIngredient(31);

        _service.DestroyRune(_player, RuneId, 2);

        Assert.AreSame(existing, OwnedIngredient(31));
        Assert.AreEqual(10, existing.Quantity);
        Assert.AreEqual(2, OwnedIngredient(32).Quantity);
        Assert.AreEqual(14, OwnedIngredient(33).Quantity);
        Assert.AreEqual(3, _player.Inventory.Ingredients.Count);
    }

    [TestMethod]
    public void DestroyRune_RefundCalculationOverflow_PreservesAllInventory()
    {
        AddOwnedRune(quantity: 2, tier: 3);
        var recipe = CreateRecipe(2, CreateRecipeIngredient(31, int.MaxValue));
        _recipeDaoMock.Setup(d => d.GetRecipeByRuneId(RuneId)).Returns(recipe);
        AddOwnedIngredient(IngredientId, 7);

        Assert.ThrowsException<OverflowException>(() => _service.DestroyRune(_player, RuneId, 3));

        Assert.AreEqual(2, OwnedRune(RuneId, 3).Quantity);
        Assert.AreEqual(7, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(1, _player.Inventory.Ingredients.Count);
    }

    [TestMethod]
    public void DestroyRune_WhenOtherTierOwned_ConsumesOnlySelectedTier()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2, tier: 2);
        AddOwnedRune(quantity: 4, tier: 1);

        _service.DestroyRune(_player, RuneId, 2);

        Assert.AreEqual(1, OwnedRune(RuneId, 2).Quantity);
        Assert.AreEqual(4, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void TransmuteEssence_WhenDestinationAlreadyOwned_IncrementsExistingStack()
    {
        SetupSuccessfulTransmutation(quantity: 12);
        AddOwnedIngredient(ExpectedIngredientId, 3, ComponentType.Essence, RarityLevel.Uncommon);
        var existing = OwnedIngredient(ExpectedIngredientId);

        _service.TransmuteEssence(_player, IngredientId);

        Assert.AreEqual(7, OwnedIngredient(IngredientId).Quantity);
        Assert.AreSame(existing, OwnedIngredient(ExpectedIngredientId));
        Assert.AreEqual(4, existing.Quantity);
        Assert.AreEqual(2, _player.Inventory.Ingredients.Count);
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(6)]
    public void TransmuteEssence_WhenRarityIsUndefined_RejectsBeforeDestinationLookup(int rawRarity)
    {
        AddOwnedIngredient(IngredientId, 5, ComponentType.Essence, (RarityLevel)rawRarity);

        Assert.ThrowsException<InvalidIngredientException>(() => _service.TransmuteEssence(_player, IngredientId));

        Assert.AreEqual(5, OwnedIngredient(IngredientId).Quantity);
        _ingredientDaoMock.Verify(d => d.GetEssenceByRarity(It.IsAny<RarityLevel>()), Times.Never);
    }

    [TestMethod]
    public void CraftRune_DaoFailure_PropagatesWithoutInventoryChanges()
    {
        AddOwnedIngredient(IngredientId, 5);
        var error = new InvalidOperationException("Recipe lookup failed.");
        _recipeDaoMock.Setup(d => d.GetRecipeById(RecipeId)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.CraftRune(_player, RecipeId)));

        Assert.AreEqual(5, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void FuseRune_DaoFailure_PropagatesWithoutInventoryChanges()
    {
        AddOwnedRune(quantity: 4);
        var error = new InvalidOperationException("Rune lookup failed.");
        _runeDaoMock.Setup(d => d.FindRune(ElementType.Fire, RarityLevel.Common, "WeaponRune")).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.FuseRune(_player, RuneId, 1)));

        Assert.AreEqual(4, OwnedRune(RuneId, 1).Quantity);
        Assert.AreEqual(1, _player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void DestroyRune_DaoFailure_PropagatesWithoutInventoryChanges()
    {
        AddOwnedRune(quantity: 2);
        var error = new InvalidOperationException("Recipe lookup failed.");
        _recipeDaoMock.Setup(d => d.GetRecipeByRuneId(RuneId)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.DestroyRune(_player, RuneId, 1)));

        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
    }

    [TestMethod]
    public void TransmuteEssence_DaoFailure_PropagatesWithoutInventoryChanges()
    {
        AddOwnedIngredient(IngredientId, 7);
        var error = new InvalidOperationException("Essence lookup failed.");
        _ingredientDaoMock.Setup(d => d.GetEssenceByRarity(RarityLevel.Uncommon)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.TransmuteEssence(_player, IngredientId)));

        Assert.AreEqual(7, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(1, _player.Inventory.Ingredients.Count);
    }
}