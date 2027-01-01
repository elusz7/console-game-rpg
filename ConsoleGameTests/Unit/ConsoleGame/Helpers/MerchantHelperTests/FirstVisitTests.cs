using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MerchantHelperTests;

[TestClass]
public class FirstVisitTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IRecipeDao> _recipes = null!;
    private Mock<IItemFactory> _items = null!;
    private MerchantHelper _merchantHelper = null!;
    private Floor _floor = null!;
    private Player _player = null!;
    private List<string> _messages = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _random = new Mock<IRandomProvider>();
        _recipes = new Mock<IRecipeDao>();
        _items = new Mock<IItemFactory>();
        _messages = [];

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => _messages.Add(message));

        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);

        // Returning players immediately leave the merchant menu.
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns(0);

        _player = new Player
        {
            Id = 17,
            Level = 5,
            Name = "Gift Test Hero",
            Archetype = new Archetype { ArchetypeType = ArchetypeType.Martial },
            Inventory = new Inventory
            {
                Id = 9,
                Gold = 50,
                Capacity = 100m
            }
        };

        _player.Inventory.Player = _player;

        _floor = new Floor(_random.Object, new Merchant(_items.Object))
        {
            Level = 5
        };

        _recipes.Setup(r => r.GetAllRecipes()).Returns([]);

        _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()))
            .Returns([]);

        _merchantHelper = new MerchantHelper(
            _input.Object, _output.Object, _random.Object, _recipes.Object, NullLogger<MerchantHelper>.Instance);
    }

    private static Weapon GiftWeapon(string name, decimal weight = 1m) => new()
    {
        Name = name,
        RequiredLevel = 1,
        Durability = 20,
        Weight = weight,
        Value = 10m,
        AttackPower = 5,
        DamageType = DamageType.Martial
    };

    private static (Recipe recipe, WeaponRune rune, Ingredient ingredient) CommonRecipe(int id = 31,
        Ingredient? sharedIngredient = null)
    {
        var rune = new WeaponRune
        {
            Id = id,
            Name = $"Common Fire Rune {id}",
            RuneType = "WeaponRune",
            Rarity = RarityLevel.Common,
            Element = ElementType.Fire,
            Power = 2,
            Duration = 3
        };
        var ingredient = sharedIngredient ?? new Ingredient
        {
            Id = id + 10,
            Name = $"Fire Essence {id}",
            ComponentType = ComponentType.Essence,
            EssenceRarity = RarityLevel.Common
        };
        var recipe = new Recipe
        {
            Id = id + 20,
            Name = $"Fire Rune Recipe {id}",
            RuneId = rune.Id,
            Rune = rune
        };
        recipe.Ingredients.Add(new RecipeIngredient
        {
            Id = id + 30,
            RecipeId = recipe.Id,
            Recipe = recipe,
            IngredientId = ingredient.Id,
            Ingredient = ingredient,
            Quantity = 2
        });
        return (recipe, rune, ingredient);
    }

    private void GiveRecipes(params Recipe[] recipes) =>
        _recipes.Setup(r => r.GetAllRecipes()).Returns(recipes.ToList());

    private void GivePhysicalGifts(params Item[] gifts) =>
        _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()))
            .Returns(gifts.ToList());

    [TestMethod]
    public void Meeting_FirstVisit_ValidGifts_AwardsItemsRuneAndIngredients()
    {
        var (recipe, rune, ingredient) = CommonRecipe();
        var sword = GiftWeapon("Welcome Sword");
        GiveRecipes(recipe);
        GivePhysicalGifts(sword);

        _merchantHelper.Meeting(_floor, _player);

        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);
        CollectionAssert.Contains(_player.Inventory.Items, sword);
        Assert.AreSame(_player.Inventory, sword.Inventory);
        var awardedRune = _player.Inventory.Runes.Single(r => r.RuneId == rune.Id && r.Tier == 1);
        Assert.AreEqual(1, awardedRune.Quantity);
        var awardedIngredient = _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id);
        Assert.AreEqual(1, awardedIngredient.Quantity,
            "The starter pack gives one copy of each distinct ingredient, not the recipe quantity.");
        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
        _items.Verify(f => f.GetMerchantGifts(ArchetypeType.Martial, _player.Level), Times.Once);
        Assert.AreEqual(50m, _player.AvailableGold(),
            "First-visit gifts must not charge the player gold.");

        _input.VerifyNoOtherCalls();

        _output.Verify(o => o.WriteLine(
            "\n=== Merchant ===",
            ConsoleColor.Cyan), Times.Never());

        _output.Verify(o => o.WriteLine(
            $"{sword.Name} has been gifted to you!",
            ConsoleColor.Green), Times.Once());

        _items.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    public void Meeting_FirstVisit_NoCommonRecipes_SkipsStarterPack()
    {
        var gift = GiftWeapon("Ordinary Gift");
        GivePhysicalGifts(gift);

        _merchantHelper.Meeting(_floor, _player);

        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsFalse(_floor.Merchant.HasReceivedStarterPack);

        CollectionAssert.Contains(_player.Inventory.Items, gift);

        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
        Assert.AreEqual(50m, _player.AvailableGold());

        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
        _items.Verify(f => f.GetMerchantGifts(ArchetypeType.Martial, _player.Level), Times.Once);
        _random.Verify(r => r.Next(It.IsAny<int>()), Times.Never);

        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Meeting_FirstVisit_IngredientOverflow_DoesNotAwardStarterPack()
    {
        var (recipe, rune, ingredient) = CommonRecipe();
        GiveRecipes(recipe);
        _player.Inventory.Ingredients.Add(new InventoryIngredient
        {
            Inventory = _player.Inventory,
            InventoryId = _player.Inventory.Id,
            Ingredient = ingredient,
            IngredientId = ingredient.Id,
            Quantity = int.MaxValue
        });

        Assert.ThrowsException<OverflowException>(() => _merchantHelper.Meeting(_floor, _player));

        Assert.IsFalse(_floor.Merchant.HasMetMerchant);
        Assert.IsFalse(_floor.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(int.MaxValue,
            _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
        Assert.IsFalse(_player.Inventory.Runes.Any(r => r.RuneId == rune.Id),
            "Prevalidation must reject the entire starter pack before awarding the rune.");
        Assert.AreEqual(0, _player.Inventory.Items.Count);
    }

    [TestMethod]
    public void Meeting_FirstVisit_FailedGifting_DoesNotMarkMerchantAsMet()
    {
        _recipes.Setup(r => r.GetAllRecipes())
            .Throws(new InvalidOperationException("Recipe loading failed"));

        var error = Assert.ThrowsException<InvalidOperationException>(() => _merchantHelper.Meeting(_floor, _player));

        Assert.AreEqual("Recipe loading failed", error.Message);
        Assert.IsFalse(_floor.Merchant.HasMetMerchant);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
        Assert.AreEqual(0, _player.Inventory.Items.Count);
        _items.Verify(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public void Meeting_FirstVisit_OverweightGift_SkipsItemAndContinues()
    {
        var (recipe, rune, ingredient) = CommonRecipe();
        GiveRecipes(recipe);

        _player.Inventory.Capacity = 2m;

        var tooHeavy = GiftWeapon("Heavy Gift", weight: 5m);
        var fits = GiftWeapon("Light Gift", weight: 1m);

        GivePhysicalGifts(tooHeavy, fits);

        _merchantHelper.Meeting(_floor, _player);

        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);

        CollectionAssert.DoesNotContain(_player.Inventory.Items, tooHeavy);
        CollectionAssert.Contains(_player.Inventory.Items, fits);

        Assert.IsNull(tooHeavy.Inventory);
        Assert.AreSame(_player.Inventory, fits.Inventory);

        Assert.AreEqual(1, _player.Inventory.Runes.Single(r => r.RuneId == rune.Id).Quantity);
        Assert.AreEqual(1, _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);

        Assert.IsTrue(_messages.Any(m => m.Contains(
            "cannot carry Heavy Gift", StringComparison.OrdinalIgnoreCase)));

        Assert.AreEqual(50m, _player.AvailableGold());

        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Meeting_FirstVisit_RepeatInteraction_DoesNotGiftTwice()
    {
        // Arrange
        var (recipe, rune, ingredient) = CommonRecipe();
        var sword = GiftWeapon("One-Time Sword");

        GiveRecipes(recipe);
        GivePhysicalGifts(sword);

        var originalGold = _player.AvailableGold();

        // Act - first meeting
        _merchantHelper.Meeting(_floor, _player);

        // Assert - first meeting
        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);

        var itemCount = _player.Inventory.Items.Count;

        var awardedRune = _player.Inventory.Runes.Single(r => r.RuneId == rune.Id && r.Tier == 1);

        var awardedIngredient = _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id);

        var runeCount = awardedRune.Quantity;
        var ingredientCount = awardedIngredient.Quantity;

        Assert.AreEqual(originalGold, _player.AvailableGold());

        _input.VerifyNoOtherCalls();

        _output.Verify(o => o.WriteLine(
            "\n=== Merchant ===",
            ConsoleColor.Cyan), Times.Never());

        // Act - returning player immediately leaves the merchant.
        _merchantHelper.Meeting(_floor, _player);

        // Assert - no duplicate rewards.
        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);

        Assert.AreEqual(itemCount, _player.Inventory.Items.Count);
        Assert.AreEqual(runeCount, awardedRune.Quantity);
        Assert.AreEqual(ingredientCount, awardedIngredient.Quantity);

        Assert.AreSame(sword, _player.Inventory.Items.Single());
        Assert.AreSame(awardedRune, _player.Inventory.Runes.Single());
        Assert.AreSame(awardedIngredient, _player.Inventory.Ingredients.Single());

        Assert.AreEqual(originalGold, _player.AvailableGold());

        _recipes.Verify(r => r.GetAllRecipes(), Times.Once());

        _items.Verify(f => f.GetMerchantGifts(
            It.IsAny<ArchetypeType>(), It.IsAny<int>()), Times.Once());

        _input.Verify(i => i.ReadMenuChoice(
            It.IsAny<int>(), true), Times.Once());

        _input.VerifyNoOtherCalls();

        _output.Verify(o => o.WriteLine(
            "\n=== Merchant ===",
            ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            "0. Leave Merchant",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            $"\nA pleasure as always, {_player.Name}\n",
            ConsoleColor.White), Times.Once());

        _items.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    public void Meeting_FirstVisit_NonInventoryException_Propagates()
    {
        // Arrange
        _items
            .Setup(f => f.GetMerchantGifts(
                It.IsAny<ArchetypeType>(),
                It.IsAny<int>()))
            .Throws(new InvalidOperationException(
                "Merchant gift generation failed."));

        // Act
        var ex = Assert.ThrowsException<InvalidOperationException>(() => _merchantHelper.Meeting(_floor, _player));

        // Assert
        Assert.AreEqual(
            "Merchant gift generation failed.",
            ex.Message);

        Assert.IsFalse(_floor.Merchant.HasMetMerchant);

        Assert.AreEqual(0, _player.Inventory.Items.Count);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);

        _items.Verify(
            f => f.GetMerchantGifts(
                _player.Archetype.ArchetypeType,
                _player.Level),
            Times.Once);
    }

    [TestMethod]
    public void Meeting_FirstVisit_FailedAfterStarterPack_DoesNotDuplicateRewardsOnRetry()
    {
        // Arrange
        var (recipe, rune, ingredient) = CommonRecipe();
        GiveRecipes(recipe);

        var gift = GiftWeapon("Welcome Sword");

        var giftAttempts = 0;

        // First visit: starter pack succeeds, then physical gift
        // generation fails.
        //
        // Second visit: physical gift generation succeeds.
        _items
            .Setup(f => f.GetMerchantGifts(
                It.IsAny<ArchetypeType>(),
                It.IsAny<int>()))
            .Returns(() =>
            {
                giftAttempts++;

                if (giftAttempts == 1)
                {
                    throw new InvalidOperationException(
                        "Physical gift generation failed.");
                }

                return [gift];
            });

        // Act - first visit
        Assert.ThrowsException<InvalidOperationException>(() => _merchantHelper.Meeting(_floor, _player));

        Assert.IsFalse(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);

        // The starter pack was already awarded before the failure.
        Assert.AreEqual(
            1,
            _player.Inventory.Runes.Single(r => r.RuneId == rune.Id && r.Tier == 1).Quantity);

        Assert.AreEqual(
            1,
            _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);

        // Act - retry the first meeting
        _merchantHelper.Meeting(_floor, _player);

        // Assert
        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);

        CollectionAssert.Contains(
            _player.Inventory.Items,
            gift);

        // First-visit starter rewards must not be duplicated.
        Assert.AreEqual(
            1,
            _player.Inventory.Runes.Single(r => r.RuneId == rune.Id && r.Tier == 1).Quantity,
            "Retrying the first meeting must not duplicate the starter rune.");

        Assert.AreEqual(
            1,
            _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity,
            "Retrying the first meeting must not duplicate starter ingredients.");

        _items.Verify(
            f => f.GetMerchantGifts(
                It.IsAny<ArchetypeType>(),
                It.IsAny<int>()),
            Times.Exactly(2));

        _recipes.Verify(r => r.GetAllRecipes(), Times.Once());

        Assert.AreEqual(50m, _player.AvailableGold());

        _input.VerifyNoOtherCalls();

        _output.Verify(o => o.WriteLine(
            "\n=== Merchant ===",
            ConsoleColor.Cyan), Times.Never());

        _items.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    public void Meeting_FirstVisit_OnlyRareRecipes_SkipsStarterPack()
    {
        var (recipe, rune, _) = CommonRecipe();
        rune.Rarity = RarityLevel.Rare;

        GiveRecipes(recipe);

        var physicalGift = GiftWeapon("Rare Recipe Test Sword");
        GivePhysicalGifts(physicalGift);

        _merchantHelper.Meeting(_floor, _player);

        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsFalse(_floor.Merchant.HasReceivedStarterPack);

        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
        Assert.AreEqual(50m, _player.AvailableGold());

        CollectionAssert.Contains(_player.Inventory.Items, physicalGift);

        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
        _items.Verify(f => f.GetMerchantGifts(ArchetypeType.Martial, _player.Level), Times.Once);
        _random.Verify(r => r.Next(It.IsAny<int>()), Times.Never);

        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Meeting_FirstVisit_StarterPack_SelectsAtMostThreeCommonRecipesAndDistinctIngredients()
    {
        var first = CommonRecipe();
        var second = CommonRecipe(32, first.ingredient);
        var third = CommonRecipe(33);
        var fourth = CommonRecipe(34);
        var rare = CommonRecipe(35);
        rare.rune.Rarity = RarityLevel.Rare;
        GiveRecipes(rare.recipe, first.recipe, second.recipe, third.recipe, fourth.recipe);

        _merchantHelper.Meeting(_floor, _player);

        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(first.rune.Id, _player.Inventory.Runes.Single().RuneId);
        CollectionAssert.AreEquivalent(new[] { first.ingredient.Id, third.ingredient.Id },
            _player.Inventory.Ingredients.Select(i => i.IngredientId).ToArray());
        Assert.IsTrue(_player.Inventory.Ingredients.All(i => i.Quantity == 1));
        // One rune draw, then three distinct recipe draws from the Common-only list.
        _random.Verify(r => r.Next(4), Times.Exactly(2));
        _random.Verify(r => r.Next(3), Times.Once);
        _random.Verify(r => r.Next(2), Times.Once);
        _random.Verify(r => r.Next(5), Times.Never);
    }

    [TestMethod]
    public void Meeting_FirstVisit_ExistingRuneAndIngredient_IncrementByOne()
    {
        var (recipe, rune, ingredient) = CommonRecipe();
        GiveRecipes(recipe);
        _player.AddRune(rune, 1);
        _player.AddRune(rune, 2);
        _player.AddIngredient(ingredient, 4);

        _merchantHelper.Meeting(_floor, _player);

        Assert.AreEqual(2, _player.Inventory.Runes.Single(r => r.Tier == 1).Quantity);
        Assert.AreEqual(1, _player.Inventory.Runes.Single(r => r.Tier == 2).Quantity);
        Assert.AreEqual(5, _player.Inventory.Ingredients.Single().Quantity);
    }

    [TestMethod]
    public void Meeting_FirstVisit_RuneOverflow_RejectsEntireStarterPack()
    {
        var (recipe, rune, ingredient) = CommonRecipe();
        GiveRecipes(recipe);
        _player.AddRune(rune, 1);
        _player.Inventory.Runes.Single().Quantity = int.MaxValue;

        Assert.ThrowsException<OverflowException>(() => _merchantHelper.Meeting(_floor, _player));

        Assert.IsFalse(_floor.Merchant.HasMetMerchant);
        Assert.IsFalse(_floor.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(int.MaxValue, _player.Inventory.Runes.Single().Quantity);
        Assert.IsFalse(_player.Inventory.Ingredients.Any(i => i.IngredientId == ingredient.Id));
        _items.Verify(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_FirstVisit_ConsumableCapacityReached_SkipsGiftAndContinues()
    {
        var (recipe, rune, ingredient) = CommonRecipe();
        GiveRecipes(recipe);

        _player.Inventory.Capacity = 10m;

        for (var i = 0; i < 3; i++)
        {
            _player.Inventory.AddItem(new Consumable
            {
                Name = $"Health Potion {i}",
                ConsumableType = ConsumableType.Health,
                Durability = 1
            });
        }

        var potion = new Consumable
        {
            Name = "Gift Potion",
            ConsumableType = ConsumableType.Health,
            Durability = 1
        };

        var sword = GiftWeapon("Welcome Sword");

        GivePhysicalGifts(potion, sword);

        _merchantHelper.Meeting(_floor, _player);

        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);

        Assert.IsFalse(_player.Inventory.Items.Contains(potion));
        Assert.IsNull(potion.Inventory);

        Assert.IsTrue(_player.Inventory.Items.Contains(sword));
        Assert.AreSame(_player.Inventory, sword.Inventory);

        Assert.AreEqual(3, _player.Inventory.Items.OfType<Consumable>().Count());
        Assert.AreEqual(1, _player.Inventory.Runes.Single(r => r.RuneId == rune.Id).Quantity);
        Assert.AreEqual(1, _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);

        Assert.IsTrue(_messages.Any(m => m.Contains(
            "cannot carry Gift Potion", StringComparison.OrdinalIgnoreCase)));

        Assert.AreEqual(50m, _player.AvailableGold());

        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Meeting_FirstVisit_StarterPackPreviouslyReceived_OnlyAwardsPhysicalGifts()
    {
        // Arrange
        var (recipe, rune, ingredient) = CommonRecipe();

        GiveRecipes(recipe);

        _floor.Merchant.HasReceivedStarterPack = true;
        _floor.Merchant.HasMetMerchant = false;

        _player.AddRune(rune, 1);
        _player.AddIngredient(ingredient, 1);

        var originalRune = _player.Inventory.Runes.Single();
        var originalIngredient = _player.Inventory.Ingredients.Single();
        var originalGold = _player.AvailableGold();

        var gift = GiftWeapon("Welcome Sword");

        GivePhysicalGifts(gift);

        // Act
        _merchantHelper.Meeting(_floor, _player);

        // Assert
        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);

        Assert.AreSame(gift, _player.Inventory.Items.Single());
        Assert.AreSame(_player.Inventory, gift.Inventory);

        Assert.AreSame(originalRune, _player.Inventory.Runes.Single());
        Assert.AreSame(originalIngredient, _player.Inventory.Ingredients.Single());

        Assert.AreEqual(1, originalRune.Quantity);
        Assert.AreEqual(1, originalIngredient.Quantity);
        Assert.AreEqual(originalGold, _player.AvailableGold());

        _recipes.Verify(r => r.GetAllRecipes(), Times.Never());

        _items.Verify(f => f.GetMerchantGifts(
            _player.Archetype.ArchetypeType,
            _player.Level), Times.Once());

        _random.Verify(r => r.Next(It.IsAny<int>()), Times.Never());

        _input.VerifyNoOtherCalls();
    }
    
    [TestMethod]
    public void Meeting_FirstVisit_IntroducesMerchantByActualName()
    {
        // Arrange
        Assert.IsFalse(_floor.Merchant.HasMetMerchant);
        Assert.AreEqual("A Mysterious Stranger", _floor.Merchant.GetMerchantName());

        // Act
        _merchantHelper.Meeting(_floor, _player);

        // Assert
        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.AreEqual(Merchant.MerchantName, _floor.Merchant.GetMerchantName());

        _output.Verify(o => o.WriteLine(
            $"Hello, {_player.Name}. I am {Merchant.MerchantName}.",
            ConsoleColor.White), Times.Once);

        _output.Verify(o => o.WriteLine(
            $"Hello, {_player.Name}. I am A Mysterious Stranger.",
            ConsoleColor.White), Times.Never);

        _input.VerifyNoOtherCalls();
    }
    
    [TestMethod]
    public void Meeting_FirstVisit_NoEligibleRecipesThenGiftFailure_RetryCanAwardStarterPack()
    {
        var (recipe, rune, ingredient) = CommonRecipe();
        var gift = GiftWeapon("Welcome Sword");

        GiveRecipes();

        _items.SetupSequence(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()))
            .Throws(new InvalidOperationException("Physical gift generation failed."))
            .Returns([gift]);

        // First encounter: no recipes are available and physical gift
        // generation fails before the encounter completes.
        Assert.ThrowsException<InvalidOperationException>(
            () => _merchantHelper.Meeting(_floor, _player));

        Assert.IsFalse(_floor.Merchant.HasMetMerchant);
        Assert.IsFalse(_floor.Merchant.HasReceivedStarterPack);

        Assert.AreEqual(0, _player.Inventory.Items.Count);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);

        // Eligible recipes become available before retrying.
        GiveRecipes(recipe);

        _merchantHelper.Meeting(_floor, _player);

        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsTrue(_floor.Merchant.HasReceivedStarterPack);

        Assert.AreSame(gift, _player.Inventory.Items.Single());
        Assert.AreEqual(rune.Id, _player.Inventory.Runes.Single().RuneId);
        Assert.AreEqual(1, _player.Inventory.Runes.Single().Quantity);
        Assert.AreEqual(ingredient.Id, _player.Inventory.Ingredients.Single().IngredientId);
        Assert.AreEqual(1, _player.Inventory.Ingredients.Single().Quantity);

        Assert.AreEqual(50m, _player.AvailableGold());

        _recipes.Verify(r => r.GetAllRecipes(), Times.Exactly(2));
        _items.Verify(f => f.GetMerchantGifts(ArchetypeType.Martial, _player.Level), Times.Exactly(2));

        _input.VerifyNoOtherCalls();
    }
    
    [TestMethod]
    public void Meeting_FirstVisit_NoEligibleRecipes_SubsequentVisitOpensStandardMenu()
    {
        GiveRecipes();

        _merchantHelper.Meeting(_floor, _player);

        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsFalse(_floor.Merchant.HasReceivedStarterPack);

        var (recipe, _, _) = CommonRecipe();
        GiveRecipes(recipe);

        // The introduction has already completed.
        // Subsequent meetings should open the standard merchant menu.
        _merchantHelper.Meeting(_floor, _player);

        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
        Assert.IsFalse(_floor.Merchant.HasReceivedStarterPack);

        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
        Assert.AreEqual(50m, _player.AvailableGold());

        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);

        _items.Verify(f => f.GetMerchantGifts(ArchetypeType.Martial, _player.Level), Times.Once);

        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true), Times.Once);

        _output.Verify(o => o.WriteLine(
            "\n=== Merchant ===", ConsoleColor.Cyan), Times.Once);

        _input.VerifyNoOtherCalls();
    }
}