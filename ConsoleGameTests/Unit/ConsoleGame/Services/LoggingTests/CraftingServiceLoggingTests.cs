using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Services;
using ConsoleGameEntities.Exceptions.Recipes;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Moq;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class CraftingServiceLoggingTests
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
        _loggerMock.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _player = new Player { Id = PlayerId, Name = "Test Player", Inventory = new Inventory { Id = 2 } };
        _player.Inventory.Player = _player;
        _service = new CraftingService(_runeDaoMock.Object, _ingredientDaoMock.Object, _recipeDaoMock.Object, _loggerMock.Object);
    }

    [TestMethod]
    public void Constructor_NullRuneDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new CraftingService(null!, _ingredientDaoMock.Object, _recipeDaoMock.Object, _loggerMock.Object));
        Assert.AreEqual("runeDao", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void Constructor_NullIngredientDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new CraftingService(_runeDaoMock.Object, null!, _recipeDaoMock.Object, _loggerMock.Object));
        Assert.AreEqual("ingredientDao", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void Constructor_NullRecipeDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new CraftingService(_runeDaoMock.Object, _ingredientDaoMock.Object, null!, _loggerMock.Object));
        Assert.AreEqual("recipeDao", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new CraftingService(_runeDaoMock.Object, _ingredientDaoMock.Object, _recipeDaoMock.Object, null!));
        Assert.AreEqual("logger", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void CraftRune_NullPlayer_DoesNotLogCrafting()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.CraftRune(null!, RecipeId));
        AssertNoLogging();
        Assert.AreEqual(0, _recipeDaoMock.Invocations.Count);
        Assert.AreEqual(0, _runeDaoMock.Invocations.Count);
        Assert.AreEqual(0, _ingredientDaoMock.Invocations.Count);
    }

    [TestMethod]
    public void FuseRune_NullPlayer_DoesNotLogFusion()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.FuseRune(null!, RuneId, 1));
        AssertNoLogging();
        Assert.AreEqual(0, _recipeDaoMock.Invocations.Count);
        Assert.AreEqual(0, _runeDaoMock.Invocations.Count);
        Assert.AreEqual(0, _ingredientDaoMock.Invocations.Count);
    }

    [TestMethod]
    public void DestroyRune_NullPlayer_DoesNotLogDestruction()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.DestroyRune(null!, RuneId, 1));
        AssertNoLogging();
        Assert.AreEqual(0, _recipeDaoMock.Invocations.Count);
        Assert.AreEqual(0, _runeDaoMock.Invocations.Count);
        Assert.AreEqual(0, _ingredientDaoMock.Invocations.Count);
    }

    [TestMethod]
    public void TransmuteEssence_NullPlayer_DoesNotLogTransmutation()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.TransmuteEssence(null!, IngredientId));
        AssertNoLogging();
        Assert.AreEqual(0, _recipeDaoMock.Invocations.Count);
        Assert.AreEqual(0, _runeDaoMock.Invocations.Count);
        Assert.AreEqual(0, _ingredientDaoMock.Invocations.Count);
    }

    [TestMethod]
    public void CraftRune_ValidRequest_LogsCraftingAttempt()
    {
        SetupRecipe();
        AddOwnedIngredient(IngredientId, 5);
        _recipeDaoMock.Setup(d => d.GetRecipeById(RecipeId)).Callback(() => AssertLog(LogLevel.Debug, "Player {PlayerName} requested rune crafting", 1, ("PlayerName", _player.Name), ("RecipeId", RecipeId))).Returns(CreateRecipe(3));
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Debug, "Player {PlayerName} requested rune crafting", 1, ("PlayerName", _player.Name), ("RecipeId", RecipeId));
    }

    [TestMethod]
    public void CraftRune_RecipeNotFound_LogsMissingRecipe()
    {
        Assert.ThrowsException<RecipeNotFoundException>(() => _service.CraftRune(_player, RecipeId));
        AssertLog(LogLevel.Debug, "Rune crafting failed", 1, ("PlayerName", _player.Name), ("RecipeId", RecipeId));
        AssertNoSuccess();
    }

    [TestMethod]
    public void CraftRune_ValidRecipe_LogsRecipeValidation()
    {
        SetupRecipe();
        AddOwnedIngredient(IngredientId, 5);
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Debug, "Validated recipe", 1, ("RecipeId", RecipeId), ("RuneName", "Test Rune 20"), ("RuneId", RuneId), ("IngredientCount", 1));
    }

    [TestMethod]
    public void CraftRune_IngredientsValidated_LogsRequiredQuantities()
    {
        SetupRecipe();
        AddOwnedIngredient(IngredientId, 5);
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Trace, "Validated crafting ingredient", 1, ("PlayerName", _player.Name), ("IngredientId", IngredientId), ("IngredientName", "Ingredient 30"), ("RequiredQuantity", 3), ("AvailableQuantity", 5));
    }

    [TestMethod]
    public void CraftRune_Success_LogsConsumedIngredients()
    {
        SetupRecipe(3, CreateRecipeIngredient(31, 2));
        AddOwnedIngredient(IngredientId, 5);
        AddOwnedIngredient(31, 4);
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} of ingredient", 1, ("PlayerName", _player.Name), ("IngredientId", IngredientId), ("Quantity", 3), ("IngredientName", "Ingredient 30"), ("RuneName", "Test Rune 20"));
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} of ingredient", 1, ("PlayerName", _player.Name), ("IngredientId", 31), ("Quantity", 2), ("IngredientName", "Ingredient 31"), ("RuneName", "Test Rune 20"));
        Assert.AreEqual(2, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(2, OwnedIngredient(31).Quantity);
    }

    [TestMethod]
    public void CraftRune_Success_LogsCraftedRune()
    {
        SetupRecipe();
        AddOwnedIngredient(IngredientId, 5);
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Information, "Player {PlayerName} crafted rune", 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneId", RuneId), ("RuneTier", 1), ("Rarity", RarityLevel.Common), ("ElementType", ElementType.Fire), ("RuneType", "WeaponRune"), ("RecipeId", RecipeId));
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void CraftRune_InsufficientIngredients_DoesNotLogConsumption()
    {
        SetupRecipe(3, CreateRecipeIngredient(31, 4));
        AddOwnedIngredient(IngredientId, 5);
        AddOwnedIngredient(31, 2);
        Assert.ThrowsException<IngredientQuantityException>(() => _service.CraftRune(_player, RecipeId));
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} of ingredient", 0);
        AssertNoSuccess();
        Assert.AreEqual(5, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(2, OwnedIngredient(31).Quantity);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
    }

    [TestMethod]
    public void CraftRune_RuneQuantityOverflow_DoesNotLogSuccess()
    {
        SetupRecipe();
        AddOwnedIngredient(IngredientId, 5);
        AddOwnedRune(quantity: int.MaxValue);
        Assert.ThrowsException<OverflowException>(() => _service.CraftRune(_player, RecipeId));
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} of ingredient", 0);
        AssertNoSuccess();
        Assert.AreEqual(5, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(int.MaxValue, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_ValidRequest_LogsFusionAttempt()
    {
        SetupSuccessfulFusion();
        _service.FuseRune(_player, RuneId, 1);
        AssertLog(LogLevel.Debug, "Player {PlayerName} requested rune fusion", 1, ("PlayerName", _player.Name), ("RuneId", RuneId), ("RuneTier", 1), ("RequiredQuantity", 3));
    }

    [TestMethod]
    public void FuseRune_SourceValidated_LogsAvailableCopies()
    {
        SetupSuccessfulFusion(quantity: 5, equippedCount: 2);
        _service.FuseRune(_player, RuneId, 1);
        AssertLog(LogLevel.Debug, "Validated rune fusion source", 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneTier", 1), ("Rarity", RarityLevel.Common), ("OwnedQuantity", 5), ("AvailableQuantity", 3));
    }

    [TestMethod]
    public void FuseRune_MythicTierThree_LogsRejection()
    {
        AddOwnedRune(tier: 3, rarity: RarityLevel.Mythic);
        Assert.ThrowsException<RuneFusionException>(() => _service.FuseRune(_player, RuneId, 3));
        AssertLog(LogLevel.Debug, "Rune fusion rejected", 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"));
        AssertNoSuccess();
        Assert.AreEqual(3, OwnedRune(RuneId, 3).Quantity);
        Assert.AreEqual(0, _runeDaoMock.Invocations.Count);
    }

    [DataTestMethod]
    [DataRow(1, RarityLevel.Common, 2, RarityLevel.Common)]
    [DataRow(2, RarityLevel.Common, 3, RarityLevel.Common)]
    [DataRow(3, RarityLevel.Rare, 1, RarityLevel.Epic)]
    public void FuseRune_ValidSource_LogsDestinationLookup(int tier, RarityLevel rarity, int targetTier, RarityLevel targetRarity)
    {
        SetupSuccessfulFusion(tier: tier, rarity: rarity);
        _service.FuseRune(_player, RuneId, tier);
        AssertLog(LogLevel.Debug, "Resolving fusion destination", 1, ("RuneName", "Test Rune 20"), ("ElementType", ElementType.Fire), ("RuneType", "WeaponRune"), ("TargetRarity", targetRarity), ("TargetTier", targetTier));
        AssertLog(LogLevel.Debug, "Resolved fusion destination", 1, ("RuneId", tier == 3 ? ExpectedRuneId : RuneId), ("RuneName", tier == 3 ? "Test Rune 21" : "Test Rune 20"), ("TargetTier", targetTier), ("Rarity", targetRarity));
        _runeDaoMock.Verify(d => d.FindRune(ElementType.Fire, targetRarity, "WeaponRune"), Times.Once());
    }

    [TestMethod]
    public void FuseRune_ResultingRuneNotFound_LogsMissingDestination()
    {
        AddOwnedRune();
        Assert.ThrowsException<RuneNotFoundException>(() => _service.FuseRune(_player, RuneId, 1));
        AssertLog(LogLevel.Debug, "Fusion destination not found", 1, ("RuneName", "Test Rune 20"), ("ElementType", ElementType.Fire), ("RuneType", "WeaponRune"), ("TargetRarity", RarityLevel.Common), ("TargetTier", 2));
        AssertNoSuccess();
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} copies", 0);
        Assert.AreEqual(3, OwnedRune(RuneId, 1).Quantity);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void FuseRune_TierUpgrade_LogsSuccessfulFusion(int tier)
    {
        SetupSuccessfulFusion(tier: tier, quantity: 4);
        _service.FuseRune(_player, RuneId, tier);
        AssertLog(LogLevel.Information, "Player {PlayerName} fused rune", 1, ("PlayerName", _player.Name), ("SourceRuneName", "Test Rune 20"), ("ResultRuneName", "Test Rune 20"), ("SourceRuneId", RuneId), ("ResultRuneId", RuneId), ("SourceTier", tier), ("ResultTier", tier + 1), ("SourceRarity", RarityLevel.Common), ("ResultRarity", RarityLevel.Common), ("ConsumedQuantity", 3), ("AwardedQuantity", 1));
        Assert.AreEqual(1, OwnedRune(RuneId, tier).Quantity);
        Assert.AreEqual(1, OwnedRune(RuneId, tier + 1).Quantity);
    }

    [DataTestMethod]
    [DataRow(RarityLevel.Common)]
    [DataRow(RarityLevel.Uncommon)]
    [DataRow(RarityLevel.Rare)]
    [DataRow(RarityLevel.Epic)]
    [DataRow(RarityLevel.Legendary)]
    public void FuseRune_RarityUpgrade_LogsSuccessfulFusion(RarityLevel rarity)
    {
        SetupSuccessfulFusion(tier: 3, rarity: rarity, quantity: 4);
        _service.FuseRune(_player, RuneId, 3);
        AssertLog(LogLevel.Information, "Player {PlayerName} fused rune", 1, ("PlayerName", _player.Name), ("SourceRuneName", "Test Rune 20"), ("ResultRuneName", "Test Rune 21"), ("SourceRuneId", RuneId), ("ResultRuneId", ExpectedRuneId), ("SourceTier", 3), ("ResultTier", 1), ("SourceRarity", rarity), ("ResultRarity", rarity + 1), ("ConsumedQuantity", 3), ("AwardedQuantity", 1));
        Assert.AreEqual(1, OwnedRune(RuneId, 3).Quantity);
        Assert.AreEqual(1, OwnedRune(ExpectedRuneId, 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_Success_LogsConsumedCopies()
    {
        SetupSuccessfulFusion(quantity: 5);
        _service.FuseRune(_player, RuneId, 1);
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} copies", 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("Quantity", 3), ("RuneTier", 1));
        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_DestinationQuantityOverflow_DoesNotLogSuccess()
    {
        SetupSuccessfulFusion(quantity: 5);
        AddOwnedRune(quantity: int.MaxValue, tier: 2);
        Assert.ThrowsException<OverflowException>(() => _service.FuseRune(_player, RuneId, 1));
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} copies", 0);
        AssertNoSuccess();
        Assert.AreEqual(5, OwnedRune(RuneId, 1).Quantity);
        Assert.AreEqual(int.MaxValue, OwnedRune(RuneId, 2).Quantity);
    }

    [TestMethod]
    public void DestroyRune_ValidRequest_LogsDestructionAttempt()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        _service.DestroyRune(_player, RuneId, 1);
        AssertLog(LogLevel.Debug, "Player {PlayerName} requested rune destruction", 1, ("PlayerName", _player.Name), ("RuneId", RuneId), ("RuneTier", 1));
    }

    [TestMethod]
    public void DestroyRune_RecipeNotFound_LogsMissingRecipe()
    {
        AddOwnedRune(quantity: 2);
        Assert.ThrowsException<RecipeNotFoundException>(() => _service.DestroyRune(_player, RuneId, 1));
        AssertLog(LogLevel.Debug, "Rune destruction failed", 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneId", RuneId));
        AssertNoSuccess();
        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
    }

    [DataTestMethod]
    [DataRow(1, 1, 1, 2)]
    [DataRow(2, 2, 2, 4)]
    [DataRow(3, 3, 3, 6)]
    public void DestroyRune_ValidRecipe_LogsCalculatedRefunds(int tier, int firstRefund, int secondRefund, int thirdRefund)
    {
        // Arrange
        SetupRuneAndRecipeForDestruction(quantity: 2, tier: tier);

        // Act
        _service.DestroyRune(_player, RuneId, tier);

        // Assert
        foreach (var (id, original, refund) in new[] { (31, 1, firstRefund), (32, 3, secondRefund), (33, 5, thirdRefund) })
        {
            AssertLog(LogLevel.Trace, "Calculated rune destruction refund", 1, ("IngredientId", id), ("IngredientName", $"Ingredient {id}"), ("RecipeQuantity", original), ("RuneTier", tier), ("RefundQuantity", refund));
        }
    }

    [TestMethod]
    public void DestroyRune_RefundsValidated_LogsValidationSummary()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        _service.DestroyRune(_player, RuneId, 1);
        AssertLog(LogLevel.Debug, "Validated ingredient refunds", 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneTier", 1), ("IngredientCount", 3));
    }

    [TestMethod]
    public void DestroyRune_Success_LogsReturnedIngredients()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        _service.DestroyRune(_player, RuneId, 1);
        foreach (var (id, quantity) in new[] { (31, 1), (32, 1), (33, 2) })
        {
            AssertLog(LogLevel.Trace, "Player {PlayerName} received {Quantity} of ingredient", 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("IngredientId", id), ("IngredientName", $"Ingredient {id}"), ("Quantity", quantity));
            Assert.AreEqual(quantity, OwnedIngredient(id).Quantity);
        }
    }

    [TestMethod]
    public void DestroyRune_Success_LogsDestroyedRune()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        _service.DestroyRune(_player, RuneId, 1);
        AssertLog(LogLevel.Trace, "Player {PlayerName} removed rune", 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneTier", 1));
        AssertLog(LogLevel.Information, "Player {PlayerName} destroyed rune", 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneId", RuneId), ("RuneTier", 1), ("Rarity", RarityLevel.Common), ("IngredientCount", 3));
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void DestroyRune_IngredientQuantityOverflow_DoesNotLogSuccess()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        AddOwnedIngredient(31, 10);
        AddOwnedIngredient(32, int.MaxValue);
        Assert.ThrowsException<OverflowException>(() => _service.DestroyRune(_player, RuneId, 1));
        AssertLog(LogLevel.Trace, "Player {PlayerName} received {Quantity} of ingredient", 0);
        AssertLog(LogLevel.Trace, "Player {PlayerName} removed rune", 0);
        AssertNoSuccess();
        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
        Assert.AreEqual(10, OwnedIngredient(31).Quantity);
        Assert.AreEqual(int.MaxValue, OwnedIngredient(32).Quantity);
        Assert.IsFalse(_player.Inventory.Ingredients.Any(i => i.IngredientId == 33));
    }

    [TestMethod]
    public void TransmuteEssence_ValidRequest_LogsTransmutationAttempt()
    {
        SetupSuccessfulTransmutation(quantity: 7);
        _service.TransmuteEssence(_player, IngredientId);
        AssertLog(LogLevel.Debug, "Player {PlayerName} requested essence transmutation", 1, ("PlayerName", _player.Name), ("EssenceId", IngredientId), ("RequiredQuantity", 5));
    }

    [TestMethod]
    public void TransmuteEssence_ValidSource_LogsEssenceValidation()
    {
        SetupSuccessfulTransmutation(quantity: 7);
        _service.TransmuteEssence(_player, IngredientId);
        AssertLog(LogLevel.Debug, "Validated essence", 1, ("PlayerName", _player.Name), ("EssenceId", IngredientId), ("EssenceName", "Ingredient 30"), ("Rarity", RarityLevel.Common), ("AvailableQuantity", 7));
    }

    [TestMethod]
    public void TransmuteEssence_ValidSource_LogsDestinationLookup()
    {
        SetupSuccessfulTransmutation(quantity: 7);
        _service.TransmuteEssence(_player, IngredientId);
        AssertLog(LogLevel.Debug, "Resolving essence transmutation destination", 1, ("CurrentRarity", RarityLevel.Common), ("TargetRarity", RarityLevel.Uncommon));
        AssertLog(LogLevel.Debug, "Resolved essence transmutation destination", 1, ("EssenceName", "Uncommon Essence"), ("EssenceId", ExpectedIngredientId), ("Rarity", RarityLevel.Uncommon));
        _ingredientDaoMock.Verify(d => d.GetEssenceByRarity(RarityLevel.Uncommon), Times.Once());
    }

    [TestMethod]
    public void TransmuteEssence_NextEssenceNotFound_LogsMissingDestination()
    {
        AddOwnedIngredient(IngredientId, 7);
        Assert.ThrowsException<IngredientNotFoundException>(() => _service.TransmuteEssence(_player, IngredientId));
        AssertLog(LogLevel.Debug, "Essence transmutation destination not found", 1, ("TargetRarity", RarityLevel.Uncommon));
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} of essence", 0);
        AssertNoSuccess();
        Assert.AreEqual(7, OwnedIngredient(IngredientId).Quantity);
    }

    [TestMethod]
    public void TransmuteEssence_Success_LogsConsumedEssences()
    {
        SetupSuccessfulTransmutation(quantity: 7);
        _service.TransmuteEssence(_player, IngredientId);
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} of essence", 1, ("PlayerName", _player.Name), ("EssenceId", IngredientId), ("EssenceName", "Ingredient 30"), ("Quantity", 5));
        Assert.AreEqual(2, OwnedIngredient(IngredientId).Quantity);
    }

    [DataTestMethod]
    [DataRow(RarityLevel.Common)]
    [DataRow(RarityLevel.Uncommon)]
    [DataRow(RarityLevel.Rare)]
    [DataRow(RarityLevel.Epic)]
    [DataRow(RarityLevel.Legendary)]
    public void TransmuteEssence_Success_LogsTransmutationResult(RarityLevel rarity)
    {
        SetupSuccessfulTransmutation(quantity: 7, currentRarity: rarity, expectedRarity: rarity + 1);
        _service.TransmuteEssence(_player, IngredientId);
        AssertLog(LogLevel.Information, "Player {PlayerName} transmuted essence", 1, ("PlayerName", _player.Name), ("SourceEssenceName", "Ingredient 30"), ("ResultEssenceName", $"{rarity + 1} Essence"), ("SourceEssenceId", IngredientId), ("ResultEssenceId", ExpectedIngredientId), ("SourceRarity", rarity), ("ResultRarity", rarity + 1), ("ConsumedQuantity", 5), ("AwardedQuantity", 1));
        Assert.AreEqual(2, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(1, OwnedIngredient(ExpectedIngredientId).Quantity);
    }

    [TestMethod]
    public void TransmuteEssence_InsufficientQuantity_DoesNotLogConsumption()
    {
        SetupSuccessfulTransmutation(quantity: 4);
        Assert.ThrowsException<IngredientQuantityException>(() => _service.TransmuteEssence(_player, IngredientId));
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} of essence", 0);
        AssertNoSuccess();
        Assert.AreEqual(4, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(0, _ingredientDaoMock.Invocations.Count);
    }

    [TestMethod]
    public void TransmuteEssence_DestinationQuantityOverflow_DoesNotLogSuccess()
    {
        SetupSuccessfulTransmutation(quantity: 7);
        AddOwnedIngredient(ExpectedIngredientId, int.MaxValue, ComponentType.Essence, RarityLevel.Uncommon);
        Assert.ThrowsException<OverflowException>(() => _service.TransmuteEssence(_player, IngredientId));
        AssertLog(LogLevel.Trace, "Player {PlayerName} consumed {Quantity} of essence", 0);
        AssertNoSuccess();
        Assert.AreEqual(7, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(int.MaxValue, OwnedIngredient(ExpectedIngredientId).Quantity);
    }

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
        var ingredients = new List<RecipeIngredient> { CreateRecipeIngredient(IngredientId, quantity) };
        ingredients.AddRange(extra);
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
            .Returns(CreateRuneDefinition(tier == 3 ? ExpectedRuneId : RuneId, expectedRarity, isArmor));
    }

    private void SetupRuneAndRecipeForDestruction(
        int quantity = 1, int equippedCount = 0, int tier = 1)
    {
        AddOwnedRune(quantity, equippedCount, tier);
        var recipe = CreateRecipe(1,
            CreateRecipeIngredient(32, 3), CreateRecipeIngredient(33, 5));
        recipe.Ingredients[0] = CreateRecipeIngredient(31, 1);
        _recipeDaoMock.Setup(d => d.GetRecipeByRuneId(RuneId)).Returns(recipe);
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
    
    // Inspect the structured state instead of depending on rendered log text.
    private void AssertLog(LogLevel level, string templatePrefix, int expectedCount, params (string Key, object? Value)[] properties)
    {
        var matching = _loggerMock.Invocations
            .Where(i => i.Method.Name == nameof(ILogger.Log) && Equals(i.Arguments[0], level))
            .Select(i => i.Arguments[2])
            .OfType<IReadOnlyList<KeyValuePair<string, object?>>>()
            .Where(state => state.Any(p => p.Key == "{OriginalFormat}" && p.Value is string template && template.StartsWith(templatePrefix, StringComparison.Ordinal)))
            .Where(state => properties.All(expected => state.Any(actual => actual.Key == expected.Key && Equals(actual.Value, expected.Value))))
            .ToList();

        Assert.AreEqual(expectedCount, matching.Count, $"Unexpected log count for {level}: {templatePrefix}.");
    }

    private void AssertNoLogging()
        => Assert.IsFalse(_loggerMock.Invocations.Any(i => i.Method.Name == nameof(ILogger.Log)));

    private void AssertNoSuccess()
        => Assert.IsFalse(_loggerMock.Invocations.Any(i => i.Method.Name == nameof(ILogger.Log) && Equals(i.Arguments[0], LogLevel.Information)));
}