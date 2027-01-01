using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Services;
using ConsoleGameEntities.Exceptions.Recipes;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Moq;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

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

    // Exact structured templates; rendered messages are not used as event identifiers.
    private const string CraftRequest = "Player {PlayerName} requested rune crafting using recipe {RecipeId}.";
    private const string CraftMissingRecipe = "Rune crafting failed for player {PlayerName}: Recipe {RecipeId} was not found.";
    private const string CraftValidatedRecipe = "Validated recipe {RecipeId} for rune {RuneName}. Rune ID: {RuneId}, Required ingredient types: {IngredientCount}";
    private const string CraftValidatedIngredient = "Validated crafting ingredient {IngredientName} for player {PlayerName}. Ingredient ID: {IngredientId}, Required: {RequiredQuantity}, Available: {AvailableQuantity}";
    private const string CraftConsumed = "Player {PlayerName} consumed {Quantity} of ingredient {IngredientName} while crafting rune {RuneName}. Ingredient ID: {IngredientId}";
    private const string CraftSuccess = "Player {PlayerName} crafted rune {RuneName}. Rune ID: {RuneId}, Tier: {RuneTier}, Rarity: {Rarity}, Element: {ElementType}, Rune type: {RuneType}, Recipe ID: {RecipeId}";
    private const string FuseRequest = "Player {PlayerName} requested rune fusion. Rune ID: {RuneId}, Tier: {RuneTier}, Required copies: {RequiredQuantity}";
    private const string FuseRejected = "Rune fusion rejected for player {PlayerName}: Rune {RuneName} is already at maximum rarity and tier.";
    private const string FuseValidatedSource = "Validated rune fusion source for player {PlayerName}. Rune: {RuneName}, Tier: {RuneTier}, Rarity: {Rarity}, Owned copies: {OwnedQuantity}, Unequipped copies: {AvailableQuantity}";
    private const string FuseConsumed = "Player {PlayerName} consumed {Quantity} copies of rune {RuneName} at tier {RuneTier} for fusion.";
    private const string FuseSuccess = "Player {PlayerName} fused rune {SourceRuneName} into {ResultRuneName}. Source rune ID: {SourceRuneId}, Result rune ID: {ResultRuneId}, Source tier: {SourceTier}, Result tier: {ResultTier}, Source rarity: {SourceRarity}, Result rarity: {ResultRarity}, Copies consumed: {ConsumedQuantity}, Copies awarded: {AwardedQuantity}";
    private const string DestroyRequest = "Player {PlayerName} requested rune destruction. Rune ID: {RuneId}, Tier: {RuneTier}";
    private const string DestroyMissingRecipe = "Rune destruction failed for player {PlayerName}: No recipe found for rune {RuneName}. Rune ID: {RuneId}";
    private const string DestroyValidatedRefunds = "Validated ingredient refunds for destruction of rune {RuneName} at tier {RuneTier}. Player: {PlayerName}, Ingredient types: {IngredientCount}";
    private const string DestroyRemoved = "Player {PlayerName} removed rune {RuneName} at tier {RuneTier} for destruction.";
    private const string DestroyReturned = "Player {PlayerName} received {Quantity} of ingredient {IngredientName} from destruction of rune {RuneName}. Ingredient ID: {IngredientId}";
    private const string DestroySuccess = "Player {PlayerName} destroyed rune {RuneName}. Rune ID: {RuneId}, Tier: {RuneTier}, Rarity: {Rarity}, Refunded ingredient types: {IngredientCount}";
    private const string TransmuteRequest = "Player {PlayerName} requested essence transmutation. Essence ID: {EssenceId}, Required quantity: {RequiredQuantity}";
    private const string TransmuteValidatedSource = "Validated essence {EssenceName} for transmutation by player {PlayerName}. Essence ID: {EssenceId}, Rarity: {Rarity}, Available quantity: {AvailableQuantity}";
    private const string TransmuteConsumed = "Player {PlayerName} consumed {Quantity} of essence {EssenceName} for transmutation. Essence ID: {EssenceId}";
    private const string TransmuteSuccess = "Player {PlayerName} transmuted essence {SourceEssenceName} into {ResultEssenceName}. Source essence ID: {SourceEssenceId}, Result essence ID: {ResultEssenceId}, Source rarity: {SourceRarity}, Result rarity: {ResultRarity}, Quantity consumed: {ConsumedQuantity}, Quantity awarded: {AwardedQuantity}";
    private const string FuseResolvingDestination = "Resolving fusion destination for rune {RuneName}. Element: {ElementType}, Rune type: {RuneType}, Target rarity: {TargetRarity}, Target tier: {TargetTier}";
    private const string FuseMissingDestination = "Fusion destination not found for rune {RuneName}. Element: {ElementType}, Rune type: {RuneType}, Target rarity: {TargetRarity}, Target tier: {TargetTier}";
    private const string FuseResolvedDestination = "Resolved fusion destination rune {RuneName}. Rune ID: {RuneId}, Target tier: {TargetTier}, Rarity: {Rarity}";
    private const string DestroyCalculatedRefund = "Calculated rune destruction refund for ingredient {IngredientName}. Ingredient ID: {IngredientId}, Original recipe quantity: {RecipeQuantity}, Rune tier: {RuneTier}, Refund quantity: {RefundQuantity}";
    private const string TransmuteResolvingDestination = "Resolving essence transmutation destination. Current rarity: {CurrentRarity}, Target rarity: {TargetRarity}";
    private const string TransmuteMissingDestination = "Essence transmutation destination not found for rarity {TargetRarity}.";
    private const string TransmuteResolvedDestination = "Resolved essence transmutation destination {EssenceName}. Essence ID: {EssenceId}, Rarity: {Rarity}";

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
        _player = new Player { Id = PlayerId, Name = "Test Player", Inventory = new Inventory { Id = 2, PlayerId = PlayerId } };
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
        _recipeDaoMock.Setup(d => d.GetRecipeById(RecipeId)).Callback(() => AssertLog(LogLevel.Debug, CraftRequest, 1, ("PlayerName", _player.Name), ("RecipeId", RecipeId))).Returns(CreateRecipe(3));
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Debug, CraftRequest, 1, ("PlayerName", _player.Name), ("RecipeId", RecipeId));
    }

    [TestMethod]
    public void CraftRune_RecipeNotFound_LogsMissingRecipe()
    {
        Assert.ThrowsException<RecipeNotFoundException>(() => _service.CraftRune(_player, RecipeId));
        AssertLog(LogLevel.Debug, CraftMissingRecipe, 1, ("PlayerName", _player.Name), ("RecipeId", RecipeId));
        AssertNoSuccess();
    }

    [TestMethod]
    public void CraftRune_ValidRecipe_LogsRecipeValidation()
    {
        SetupRecipe();
        AddOwnedIngredient(IngredientId, 5);
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Debug, CraftValidatedRecipe, 1, ("RecipeId", RecipeId), ("RuneName", "Test Rune 20"), ("RuneId", RuneId), ("IngredientCount", 1));
    }

    [TestMethod]
    public void CraftRune_IngredientsValidated_LogsRequiredQuantities()
    {
        SetupRecipe();
        AddOwnedIngredient(IngredientId, 5);
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Trace, CraftValidatedIngredient, 1, ("PlayerName", _player.Name), ("IngredientId", IngredientId), ("IngredientName", "Ingredient 30"), ("RequiredQuantity", 3), ("AvailableQuantity", 5));
    }

    [TestMethod]
    public void CraftRune_Success_LogsConsumedIngredients()
    {
        SetupRecipe(3, CreateRecipeIngredient(31, 2));
        AddOwnedIngredient(IngredientId, 5);
        AddOwnedIngredient(31, 4);
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Trace, CraftConsumed, 1, ("PlayerName", _player.Name), ("IngredientId", IngredientId), ("Quantity", 3), ("IngredientName", "Ingredient 30"), ("RuneName", "Test Rune 20"));
        AssertLog(LogLevel.Trace, CraftConsumed, 1, ("PlayerName", _player.Name), ("IngredientId", 31), ("Quantity", 2), ("IngredientName", "Ingredient 31"), ("RuneName", "Test Rune 20"));
        Assert.AreEqual(2, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(2, OwnedIngredient(31).Quantity);
    }

    [TestMethod]
    public void CraftRune_Success_LogsCraftedRune()
    {
        SetupRecipe();
        AddOwnedIngredient(IngredientId, 5);
        _service.CraftRune(_player, RecipeId);
        AssertLog(LogLevel.Information, CraftSuccess, 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneId", RuneId), ("RuneTier", 1), ("Rarity", RarityLevel.Common), ("ElementType", ElementType.Fire), ("RuneType", "WeaponRune"), ("RecipeId", RecipeId));
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void CraftRune_InsufficientIngredients_DoesNotLogConsumption()
    {
        SetupRecipe(3, CreateRecipeIngredient(31, 4));
        AddOwnedIngredient(IngredientId, 5);
        AddOwnedIngredient(31, 2);
        Assert.ThrowsException<IngredientQuantityException>(() => _service.CraftRune(_player, RecipeId));
        AssertLog(LogLevel.Trace, CraftConsumed, 0);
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
        AssertLog(LogLevel.Trace, CraftConsumed, 0);
        AssertNoSuccess();
        Assert.AreEqual(5, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(int.MaxValue, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_ValidRequest_LogsFusionAttempt()
    {
        SetupSuccessfulFusion();
        _service.FuseRune(_player, RuneId, 1);
        AssertLog(LogLevel.Debug, FuseRequest, 1, ("PlayerName", _player.Name), ("RuneId", RuneId), ("RuneTier", 1), ("RequiredQuantity", 3));
    }

    [TestMethod]
    public void FuseRune_SourceValidated_LogsAvailableCopies()
    {
        SetupSuccessfulFusion(quantity: 5, equippedCount: 2);
        _service.FuseRune(_player, RuneId, 1);
        AssertLog(LogLevel.Debug, FuseValidatedSource, 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneTier", 1), ("Rarity", RarityLevel.Common), ("OwnedQuantity", 5), ("AvailableQuantity", 3));
    }

    [TestMethod]
    public void FuseRune_MythicTierThree_LogsRejection()
    {
        AddOwnedRune(tier: 3, rarity: RarityLevel.Mythic);
        Assert.ThrowsException<RuneFusionException>(() => _service.FuseRune(_player, RuneId, 3));
        AssertLog(LogLevel.Debug, FuseRejected, 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"));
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
        AssertLog(LogLevel.Debug, FuseResolvingDestination, 1, ("RuneName", "Test Rune 20"), ("ElementType", ElementType.Fire), ("RuneType", "WeaponRune"), ("TargetRarity", targetRarity), ("TargetTier", targetTier));
        AssertLog(LogLevel.Debug, FuseResolvedDestination, 1, ("RuneId", tier == 3 ? ExpectedRuneId : RuneId), ("RuneName", tier == 3 ? "Test Rune 21" : "Test Rune 20"), ("TargetTier", targetTier), ("Rarity", targetRarity));
        _runeDaoMock.Verify(d => d.FindRune(ElementType.Fire, targetRarity, "WeaponRune"), Times.Once());
    }

    [TestMethod]
    public void FuseRune_ResultingRuneNotFound_LogsMissingDestination()
    {
        AddOwnedRune();
        Assert.ThrowsException<RuneNotFoundException>(() => _service.FuseRune(_player, RuneId, 1));
        AssertLog(LogLevel.Debug, FuseMissingDestination, 1, ("RuneName", "Test Rune 20"), ("ElementType", ElementType.Fire), ("RuneType", "WeaponRune"), ("TargetRarity", RarityLevel.Common), ("TargetTier", 2));
        AssertNoSuccess();
        AssertLog(LogLevel.Trace, FuseConsumed, 0);
        Assert.AreEqual(3, OwnedRune(RuneId, 1).Quantity);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void FuseRune_TierUpgrade_LogsSuccessfulFusion(int tier)
    {
        SetupSuccessfulFusion(tier: tier, quantity: 4);
        _service.FuseRune(_player, RuneId, tier);
        AssertLog(LogLevel.Information, FuseSuccess, 1, ("PlayerName", _player.Name), ("SourceRuneName", "Test Rune 20"), ("ResultRuneName", "Test Rune 20"), ("SourceRuneId", RuneId), ("ResultRuneId", RuneId), ("SourceTier", tier), ("ResultTier", tier + 1), ("SourceRarity", RarityLevel.Common), ("ResultRarity", RarityLevel.Common), ("ConsumedQuantity", 3), ("AwardedQuantity", 1));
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
        AssertLog(LogLevel.Information, FuseSuccess, 1, ("PlayerName", _player.Name), ("SourceRuneName", "Test Rune 20"), ("ResultRuneName", "Test Rune 21"), ("SourceRuneId", RuneId), ("ResultRuneId", ExpectedRuneId), ("SourceTier", 3), ("ResultTier", 1), ("SourceRarity", rarity), ("ResultRarity", rarity + 1), ("ConsumedQuantity", 3), ("AwardedQuantity", 1));
        Assert.AreEqual(1, OwnedRune(RuneId, 3).Quantity);
        Assert.AreEqual(1, OwnedRune(ExpectedRuneId, 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_Success_LogsConsumedCopies()
    {
        SetupSuccessfulFusion(quantity: 5);
        _service.FuseRune(_player, RuneId, 1);
        AssertLog(LogLevel.Trace, FuseConsumed, 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("Quantity", 3), ("RuneTier", 1));
        Assert.AreEqual(2, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_DestinationQuantityOverflow_DoesNotLogSuccess()
    {
        SetupSuccessfulFusion(quantity: 5);
        AddOwnedRune(quantity: int.MaxValue, tier: 2);
        Assert.ThrowsException<OverflowException>(() => _service.FuseRune(_player, RuneId, 1));
        AssertLog(LogLevel.Trace, FuseConsumed, 0);
        AssertNoSuccess();
        Assert.AreEqual(5, OwnedRune(RuneId, 1).Quantity);
        Assert.AreEqual(int.MaxValue, OwnedRune(RuneId, 2).Quantity);
    }

    [TestMethod]
    public void DestroyRune_ValidRequest_LogsDestructionAttempt()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        _service.DestroyRune(_player, RuneId, 1);
        AssertLog(LogLevel.Debug, DestroyRequest, 1, ("PlayerName", _player.Name), ("RuneId", RuneId), ("RuneTier", 1));
    }

    [TestMethod]
    public void DestroyRune_RecipeNotFound_LogsMissingRecipe()
    {
        AddOwnedRune(quantity: 2);
        Assert.ThrowsException<RecipeNotFoundException>(() => _service.DestroyRune(_player, RuneId, 1));
        AssertLog(LogLevel.Debug, DestroyMissingRecipe, 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneId", RuneId));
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
            AssertLog(LogLevel.Trace, DestroyCalculatedRefund, 1, ("IngredientId", id), ("IngredientName", $"Ingredient {id}"), ("RecipeQuantity", original), ("RuneTier", tier), ("RefundQuantity", refund));
        }
    }

    [TestMethod]
    public void DestroyRune_RefundsValidated_LogsValidationSummary()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        _service.DestroyRune(_player, RuneId, 1);
        AssertLog(LogLevel.Debug, DestroyValidatedRefunds, 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneTier", 1), ("IngredientCount", 3));
    }

    [TestMethod]
    public void DestroyRune_Success_LogsReturnedIngredients()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        _service.DestroyRune(_player, RuneId, 1);
        foreach (var (id, quantity) in new[] { (31, 1), (32, 1), (33, 2) })
        {
            AssertLog(LogLevel.Trace, DestroyReturned, 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("IngredientId", id), ("IngredientName", $"Ingredient {id}"), ("Quantity", quantity));
            Assert.AreEqual(quantity, OwnedIngredient(id).Quantity);
        }
    }

    [TestMethod]
    public void DestroyRune_Success_LogsDestroyedRune()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        _service.DestroyRune(_player, RuneId, 1);
        AssertLog(LogLevel.Trace, DestroyRemoved, 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneTier", 1));
        AssertLog(LogLevel.Information, DestroySuccess, 1, ("PlayerName", _player.Name), ("RuneName", "Test Rune 20"), ("RuneId", RuneId), ("RuneTier", 1), ("Rarity", RarityLevel.Common), ("IngredientCount", 3));
        Assert.AreEqual(1, OwnedRune(RuneId, 1).Quantity);
    }

    [TestMethod]
    public void DestroyRune_IngredientQuantityOverflow_DoesNotLogSuccess()
    {
        SetupRuneAndRecipeForDestruction(quantity: 2);
        AddOwnedIngredient(31, 10);
        AddOwnedIngredient(32, int.MaxValue);
        Assert.ThrowsException<OverflowException>(() => _service.DestroyRune(_player, RuneId, 1));
        AssertLog(LogLevel.Trace, DestroyReturned, 0);
        AssertLog(LogLevel.Trace, DestroyRemoved, 0);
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
        AssertLog(LogLevel.Debug, TransmuteRequest, 1, ("PlayerName", _player.Name), ("EssenceId", IngredientId), ("RequiredQuantity", 5));
    }

    [TestMethod]
    public void TransmuteEssence_ValidSource_LogsEssenceValidation()
    {
        SetupSuccessfulTransmutation(quantity: 7);
        _service.TransmuteEssence(_player, IngredientId);
        AssertLog(LogLevel.Debug, TransmuteValidatedSource, 1, ("PlayerName", _player.Name), ("EssenceId", IngredientId), ("EssenceName", "Ingredient 30"), ("Rarity", RarityLevel.Common), ("AvailableQuantity", 7));
    }

    [TestMethod]
    public void TransmuteEssence_ValidSource_LogsDestinationLookup()
    {
        SetupSuccessfulTransmutation(quantity: 7);
        _service.TransmuteEssence(_player, IngredientId);
        AssertLog(LogLevel.Debug, TransmuteResolvingDestination, 1, ("CurrentRarity", RarityLevel.Common), ("TargetRarity", RarityLevel.Uncommon));
        AssertLog(LogLevel.Debug, TransmuteResolvedDestination, 1, ("EssenceName", "Uncommon Essence"), ("EssenceId", ExpectedIngredientId), ("Rarity", RarityLevel.Uncommon));
        _ingredientDaoMock.Verify(d => d.GetEssenceByRarity(RarityLevel.Uncommon), Times.Once());
    }

    [TestMethod]
    public void TransmuteEssence_NextEssenceNotFound_LogsMissingDestination()
    {
        AddOwnedIngredient(IngredientId, 7);
        Assert.ThrowsException<IngredientNotFoundException>(() => _service.TransmuteEssence(_player, IngredientId));
        AssertLog(LogLevel.Debug, TransmuteMissingDestination, 1, ("TargetRarity", RarityLevel.Uncommon));
        AssertLog(LogLevel.Trace, TransmuteConsumed, 0);
        AssertNoSuccess();
        Assert.AreEqual(7, OwnedIngredient(IngredientId).Quantity);
    }

    [TestMethod]
    public void TransmuteEssence_Success_LogsConsumedEssences()
    {
        SetupSuccessfulTransmutation(quantity: 7);
        _service.TransmuteEssence(_player, IngredientId);
        AssertLog(LogLevel.Trace, TransmuteConsumed, 1, ("PlayerName", _player.Name), ("EssenceId", IngredientId), ("EssenceName", "Ingredient 30"), ("Quantity", 5));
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
        AssertLog(LogLevel.Information, TransmuteSuccess, 1, ("PlayerName", _player.Name), ("SourceEssenceName", "Ingredient 30"), ("ResultEssenceName", $"{rarity + 1} Essence"), ("SourceEssenceId", IngredientId), ("ResultEssenceId", ExpectedIngredientId), ("SourceRarity", rarity), ("ResultRarity", rarity + 1), ("ConsumedQuantity", 5), ("AwardedQuantity", 1));
        Assert.AreEqual(2, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(1, OwnedIngredient(ExpectedIngredientId).Quantity);
    }

    [TestMethod]
    public void TransmuteEssence_InsufficientQuantity_DoesNotLogConsumption()
    {
        SetupSuccessfulTransmutation(quantity: 4);
        Assert.ThrowsException<IngredientQuantityException>(() => _service.TransmuteEssence(_player, IngredientId));
        AssertLog(LogLevel.Trace, TransmuteConsumed, 0);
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
        AssertLog(LogLevel.Trace, TransmuteConsumed, 0);
        AssertNoSuccess();
        Assert.AreEqual(7, OwnedIngredient(IngredientId).Quantity);
        Assert.AreEqual(int.MaxValue, OwnedIngredient(ExpectedIngredientId).Quantity);
    }


    // ---------- Transaction logging contracts ----------

    [TestMethod]
    public void CraftRune_Success_LogsValidationConsumptionAndCompletionInOrder()
    {
        SetupRecipe(3, CreateRecipeIngredient(31, 2));
        AddOwnedIngredient(IngredientId, 5);
        AddOwnedIngredient(31, 4);

        _service.CraftRune(_player, RecipeId);

        AssertLog(LogLevel.Trace, CraftValidatedIngredient, 2);
        AssertLog(LogLevel.Trace, CraftConsumed, 2);
        AssertOrder(CraftRequest, CraftValidatedRecipe, CraftValidatedIngredient, CraftValidatedIngredient,
            CraftConsumed, CraftConsumed, CraftSuccess);
    }

    [TestMethod]
    public void FuseRune_Success_LogsValidationConsumptionAndCompletionInOrder()
    {
        SetupSuccessfulFusion();

        _service.FuseRune(_player, RuneId, 1);

        AssertOrder(FuseRequest, FuseValidatedSource, FuseResolvingDestination, FuseResolvedDestination, FuseConsumed, FuseSuccess);
    }

    [TestMethod]
    public void DestroyRune_Success_LogsAllRefundCalculationsBeforeAnyMutation()
    {
        SetupRuneAndRecipeForDestruction(tier: 2);

        _service.DestroyRune(_player, RuneId, 2);

        AssertLog(LogLevel.Trace, DestroyCalculatedRefund, 3);
        AssertLog(LogLevel.Trace, DestroyReturned, 3);
        AssertOrder(DestroyRequest, DestroyCalculatedRefund, DestroyCalculatedRefund, DestroyCalculatedRefund,
            DestroyValidatedRefunds, DestroyRemoved, DestroyReturned, DestroyReturned, DestroyReturned, DestroySuccess);
    }

    [TestMethod]
    public void TransmuteEssence_Success_LogsValidationConsumptionAndCompletionInOrder()
    {
        SetupSuccessfulTransmutation();

        _service.TransmuteEssence(_player, IngredientId);

        AssertOrder(TransmuteRequest, TransmuteValidatedSource, TransmuteResolvingDestination,
            TransmuteResolvedDestination, TransmuteConsumed, TransmuteSuccess);
    }

    [TestMethod]
    public void CraftRune_InvalidRecipe_DoesNotLogValidationOrMutation()
    {
        var recipe = CreateRecipe(3);
        recipe.Ingredients[0].Ingredient = null!;
        _recipeDaoMock.Setup(d => d.GetRecipeById(RecipeId)).Returns(recipe);
        AddOwnedIngredient(IngredientId, 5);

        Assert.ThrowsException<InvalidRecipeException>(() => _service.CraftRune(_player, RecipeId));

        AssertLog(LogLevel.Debug, CraftRequest, 1);
        AssertLog(LogLevel.Debug, CraftValidatedRecipe, 0);
        AssertLog(LogLevel.Trace, CraftValidatedIngredient, 0);
        AssertNoMutationLogs();
    }

    [TestMethod]
    public void CraftRune_LaterIngredientMissing_DoesNotLogMutation()
    {
        SetupRecipe(3, CreateRecipeIngredient(31, 2));
        AddOwnedIngredient(IngredientId, 5);

        Assert.ThrowsException<IngredientNotFoundException>(() => _service.CraftRune(_player, RecipeId));

        AssertLog(LogLevel.Trace, CraftValidatedIngredient, 1, ("IngredientId", IngredientId));
        AssertNoMutationLogs();
    }

    [TestMethod]
    public void FuseRune_InsufficientUnequippedCopies_DoesNotLogSourceValidatedOrDestinationLookup()
    {
        AddOwnedRune(quantity: 4, equippedCount: 2);

        Assert.ThrowsException<RuneQuantityException>(() => _service.FuseRune(_player, RuneId, 1));

        AssertLog(LogLevel.Debug, FuseRequest, 1);
        AssertLog(LogLevel.Debug, FuseValidatedSource, 0);
        AssertLog(LogLevel.Debug, FuseResolvingDestination, 0);
        AssertNoMutationLogs();
    }

    [TestMethod]
    public void DestroyRune_InvalidRecipe_DoesNotLogCalculatedRefundsOrMutation()
    {
        AddOwnedRune(quantity: 2);
        var recipe = CreateRecipe(3);
        recipe.Ingredients[0].Quantity = 0;
        _recipeDaoMock.Setup(d => d.GetRecipeByRuneId(RuneId)).Returns(recipe);

        Assert.ThrowsException<InvalidRecipeException>(() => _service.DestroyRune(_player, RuneId, 1));

        AssertLog(LogLevel.Debug, DestroyRequest, 1);
        AssertLog(LogLevel.Trace, DestroyCalculatedRefund, 0);
        AssertLog(LogLevel.Debug, DestroyValidatedRefunds, 0);
        AssertNoMutationLogs();
    }

    [TestMethod]
    public void DestroyRune_LaterRefundCalculationOverflow_DoesNotLogMutationOrValidationSummary()
    {
        AddOwnedRune(quantity: 2, tier: 3);
        var recipe = CreateRecipe(2, CreateRecipeIngredient(31, int.MaxValue));
        _recipeDaoMock.Setup(d => d.GetRecipeByRuneId(RuneId)).Returns(recipe);

        Assert.ThrowsException<OverflowException>(() => _service.DestroyRune(_player, RuneId, 3));

        AssertLog(LogLevel.Trace, DestroyCalculatedRefund, 1, ("IngredientId", IngredientId));
        AssertLog(LogLevel.Debug, DestroyValidatedRefunds, 0);
        AssertNoMutationLogs();
    }

    [TestMethod]
    public void TransmuteEssence_MaximumRarity_DoesNotLogValidationOrLookup()
    {
        AddOwnedIngredient(IngredientId, 5, ComponentType.Essence, RarityLevel.Mythic);

        Assert.ThrowsException<InvalidIngredientException>(() => _service.TransmuteEssence(_player, IngredientId));

        AssertLog(LogLevel.Debug, TransmuteRequest, 1);
        AssertLog(LogLevel.Debug, TransmuteValidatedSource, 0);
        AssertLog(LogLevel.Debug, TransmuteResolvingDestination, 0);
        AssertNoMutationLogs();
    }

    [DataTestMethod]
    [DataRow("Craft")]
    [DataRow("Fuse")]
    [DataRow("Destroy")]
    [DataRow("Transmute")]
    public void DaoLookupFailure_DoesNotLogSuccessOrMutation(string operation)
    {
        var error = new InvalidOperationException("Unexpected DAO failure.");
        Action execute;
        switch (operation)
        {
            case "Craft":
                _recipeDaoMock.Setup(d => d.GetRecipeById(RecipeId)).Throws(error);
                execute = () => _service.CraftRune(_player, RecipeId);
                break;
            case "Fuse":
                AddOwnedRune();
                _runeDaoMock.Setup(d => d.FindRune(ElementType.Fire, RarityLevel.Common, "WeaponRune")).Throws(error);
                execute = () => _service.FuseRune(_player, RuneId, 1);
                break;
            case "Destroy":
                AddOwnedRune();
                _recipeDaoMock.Setup(d => d.GetRecipeByRuneId(RuneId)).Throws(error);
                execute = () => _service.DestroyRune(_player, RuneId, 1);
                break;
            case "Transmute":
                AddOwnedIngredient(IngredientId, 7);
                _ingredientDaoMock.Setup(d => d.GetEssenceByRarity(RarityLevel.Uncommon)).Throws(error);
                execute = () => _service.TransmuteEssence(_player, IngredientId);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(execute));
        AssertNoMutationLogs();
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
            .Returns(tier == 3 ? CreateRuneDefinition(ExpectedRuneId, expectedRarity, isArmor) : OwnedRune(RuneId, tier).Rune);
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

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object?> State, Exception? Exception)
    {
        public string Template => (string)State["{OriginalFormat}"]!;
    }

    private List<LogEntry> Logs() => _loggerMock.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new LogEntry((LogLevel)i.Arguments[0],
            ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value),
            (Exception?)i.Arguments[3])).ToList();

    private void AssertLog(LogLevel level, string template, int expectedCount, params (string Key, object? Value)[] properties)
    {
        var matching = Logs().Where(e => string.Equals(e.Template, template, StringComparison.Ordinal))
            .Where(e => properties.All(p => e.State.TryGetValue(p.Key, out var value) && Equals(p.Value, value))).ToList();

        Assert.AreEqual(expectedCount, matching.Count, $"Unexpected log count: {template}");
        foreach (var entry in matching)
        {
            Assert.AreEqual(level, entry.Level, template);
            Assert.IsNull(entry.Exception, $"Unexpected exception payload: {template}");
        }
    }

    private void AssertOrder(params string[] templates)
    {
        var logs = Logs();
        var previous = -1;
        foreach (var template in templates)
        {
            var index = logs.FindIndex(previous + 1, e => string.Equals(e.Template, template, StringComparison.Ordinal));
            Assert.IsTrue(index > previous, $"Missing or out-of-order event: {template}");
            previous = index;
        }
    }

    private void AssertNoLogging() => Assert.AreEqual(0, Logs().Count);

    private void AssertNoSuccess()
        => Assert.IsFalse(Logs().Any(e => e.Level == LogLevel.Information ||
            e.Template == CraftSuccess || e.Template == FuseSuccess || e.Template == DestroySuccess || e.Template == TransmuteSuccess));

    private void AssertNoMutationLogs()
    {
        var mutationTemplates = new[] { CraftConsumed, FuseConsumed, DestroyRemoved, DestroyReturned, TransmuteConsumed };
        Assert.IsFalse(Logs().Any(e => mutationTemplates.Contains(e.Template)), "A failed transaction must not report a mutation.");
        AssertNoSuccess();
    }
}