using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MerchantHelperTests;

[TestClass]
public class FirstVisitTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IRecipeDao> _recipes = null!;
    private Mock<IItemFactory> _items = null!;
    private MerchantHelper _merchant = null!;
    private Floor _floor = null!;
    private Player _player = null!;
    private List<string> _messages = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>();
        _output = new Mock<IOutputManager>();
        _random = new Mock<IRandomProvider>();
        _recipes = new Mock<IRecipeDao>();
        _items = new Mock<IItemFactory>();
        _messages = [];

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => _messages.Add(message));

        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        // When returning to the merchant, always select the final option (Exit).
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) => max ?? 1);

        _player = new Player
        {
            Id = 17,
            Level = 5,
            Name = "Gift Test Hero",
            Archetype = new Archetype { ArchetypeType = ArchetypeType.Martial },
            Inventory = new Inventory
            {
                Id = 9, Gold = 50, Capacity = 100m,
                Player = _player
            }
        };

        _floor = new Floor(_items.Object, _random.Object)
        {
            Level = 5,
            HasMetMerchant = false
        };

        _recipes.Setup(r => r.GetAllRecipes()).Returns(new List<Recipe>());
        _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()))
            .Returns(new List<Item>());

        // Uses the updated four-parameter constructor in the user's latest source.
        _merchant = new MerchantHelper(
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

    private static (Recipe recipe, WeaponRune rune, Ingredient ingredient) CommonRecipe()
    {
        var rune = new WeaponRune
        {
            Id = 31,
            Name = "Common Fire Rune",
            RuneType = "WeaponRune",
            Rarity = RarityLevel.Common,
            Element = ElementType.Fire,
            Power = 2,
            Duration = 3
        };
        var ingredient = new Ingredient
        {
            Id = 41,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence,
            EssenceRarity = RarityLevel.Common
        };
        var recipe = new Recipe
        {
            Id = 51,
            Name = "Fire Rune Recipe",
            RuneId = rune.Id,
            Rune = rune
        };
        recipe.Ingredients.Add(new RecipeIngredient
        {
            Id = 61,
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

        _merchant.Meeting(_floor, _player);

        Assert.IsTrue(_floor.HasMetMerchant);
        CollectionAssert.Contains(_player.Inventory.Items, sword);
        Assert.AreSame(_player.Inventory, sword.Inventory);
        var awardedRune = _player.Inventory.Runes.Single(r => r.RuneId == rune.Id && r.Tier == 1);
        Assert.AreEqual(1, awardedRune.Quantity);
        var awardedIngredient = _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id);
        Assert.AreEqual(1, awardedIngredient.Quantity,
            "The starter pack gives one copy of each distinct ingredient, not the recipe quantity.");
        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
        _items.Verify(f => f.GetMerchantGifts(ArchetypeType.Martial, _player.Level), Times.Once);
    }

    [TestMethod]
    public void Meeting_FirstVisit_NoCommonRecipes_SkipsStarterPack()
    {
        var gift = GiftWeapon("Ordinary Gift");
        GivePhysicalGifts(gift);
        // Setup already supplies an empty recipe list.

        _merchant.Meeting(_floor, _player);

        Assert.IsTrue(_floor.HasMetMerchant);
        CollectionAssert.Contains(_player.Inventory.Items, gift);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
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

        Assert.ThrowsException<OverflowException>(() => _merchant.Meeting(_floor, _player));

        Assert.IsFalse(_floor.HasMetMerchant);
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

        var error = Assert.ThrowsException<InvalidOperationException>(() => _merchant.Meeting(_floor, _player));

        Assert.AreEqual("Recipe loading failed", error.Message);
        Assert.IsFalse(_floor.HasMetMerchant);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
        Assert.AreEqual(0, _player.Inventory.Items.Count);
        _items.Verify(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public void Meeting_FirstVisit_OverweightGift_SkipsItemAndContinues()
    {
        _player.Inventory.Capacity = 2m;
        var tooHeavy = GiftWeapon("Heavy Gift", weight: 5m);
        var fits = GiftWeapon("Light Gift", weight: 1m);
        GivePhysicalGifts(tooHeavy, fits);

        _merchant.Meeting(_floor, _player);

        Assert.IsTrue(_floor.HasMetMerchant);
        CollectionAssert.DoesNotContain(_player.Inventory.Items, tooHeavy);
        CollectionAssert.Contains(_player.Inventory.Items, fits);
        Assert.IsNull(tooHeavy.Inventory);
        Assert.AreSame(_player.Inventory, fits.Inventory);
        Assert.IsTrue(_messages.Any(m => m.Contains("cannot carry Heavy Gift",
            StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public void Meeting_FirstVisit_RepeatInteraction_DoesNotGiftTwice()
    {
        var (recipe, rune, ingredient) = CommonRecipe();
        var sword = GiftWeapon("One-Time Sword");
        GiveRecipes(recipe);
        GivePhysicalGifts(sword);

        _merchant.Meeting(_floor, _player);
        Assert.IsTrue(_floor.HasMetMerchant);
        var itemCount = _player.Inventory.Items.Count;
        var runeCount = _player.Inventory.Runes.Single(r => r.RuneId == rune.Id).Quantity;
        var ingredientCount = _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity;

        // A repeat meeting goes to the regular menu and immediately exits.
        _merchant.Meeting(_floor, _player);

        Assert.AreEqual(itemCount, _player.Inventory.Items.Count);
        Assert.AreEqual(runeCount, _player.Inventory.Runes.Single(r => r.RuneId == rune.Id).Quantity);
        Assert.AreEqual(ingredientCount,
            _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
        _items.Verify(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()), Times.Once);
        _input.Verify(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()),
            Times.Once);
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
        var ex = Assert.ThrowsException<InvalidOperationException>(() => _merchant.Meeting(_floor, _player));

        // Assert
        Assert.AreEqual(
            "Merchant gift generation failed.",
            ex.Message);

        Assert.IsFalse(_floor.HasMetMerchant);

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
        Assert.ThrowsException<InvalidOperationException>(() => _merchant.Meeting(_floor, _player));

        Assert.IsFalse(_floor.HasMetMerchant);

        // The starter pack was already awarded before the failure.
        Assert.AreEqual(
            1,
            _player.Inventory.Runes.Single(r => r.RuneId == rune.Id && r.Tier == 1).Quantity);

        Assert.AreEqual(
            1,
            _player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);

        // Act - retry the first meeting
        _merchant.Meeting(_floor, _player);

        // Assert
        Assert.IsTrue(_floor.HasMetMerchant);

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
    }

    [TestMethod]
    public void Meeting_FirstVisit_OnlyRareRecipes_SkipsStarterPack()
    {
        // Arrange
        var (recipe, rune, _) = CommonRecipe();

        // A recipe exists, but its rune is not Common.
        rune.Rarity = RarityLevel.Rare;

        GiveRecipes(recipe);

        var physicalGift = GiftWeapon("Rare Recipe Test Sword");
        GivePhysicalGifts(physicalGift);

        // Act
        _merchant.Meeting(_floor, _player);

        // Assert
        Assert.IsTrue(_floor.HasMetMerchant);

        Assert.AreEqual(
            0,
            _player.Inventory.Runes.Count);

        Assert.AreEqual(
            0,
            _player.Inventory.Ingredients.Count);

        CollectionAssert.Contains(
            _player.Inventory.Items,
            physicalGift);

        _recipes.Verify(
            r => r.GetAllRecipes(),
            Times.Once);

        _items.Verify(
            f => f.GetMerchantGifts(
                _player.Archetype.ArchetypeType,
                _player.Level),
            Times.Once);

        // No starter-rune selection should occur.
        _random.Verify(
            r => r.Next(It.IsAny<int>()),
            Times.Never);
    }
}