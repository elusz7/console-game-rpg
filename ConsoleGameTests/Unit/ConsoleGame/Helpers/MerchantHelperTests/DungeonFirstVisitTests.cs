using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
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
public class DungeonFirstVisitTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IRecipeDao> _recipes = null!;
    private Mock<IItemFactory> _items = null!;
    private MerchantHelper _helper = null!;
    private Dungeon _dungeon = null!;
    private Player _player = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _random = new Mock<IRandomProvider>();
        _recipes = new Mock<IRecipeDao>();
        _items = new Mock<IItemFactory>();

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _recipes.Setup(r => r.GetAllRecipes()).Returns([]);
        _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Returns([]);

        _player = new Player
        {
            Id = 17, Level = 10, Name = "Dungeon Gift Hero",
            Archetype = new Archetype { ArchetypeType = ArchetypeType.Martial },
            Inventory = new Inventory { Id = 9, Gold = 50m, Capacity = 100m }
        };
        _player.Inventory.Player = _player;
        _dungeon = CreateDungeon(10);
        _helper = new MerchantHelper(_input.Object, _output.Object, _random.Object, _recipes.Object, NullLogger<MerchantHelper>.Instance);
    }

    private Dungeon CreateDungeon(int level)
    {
        var dungeon = new Dungeon(_random.Object);
        dungeon.SetParameters(level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian);
        dungeon.Merchant = new Merchant(_items.Object);
        return dungeon;
    }

    private void Meet() => _helper.Meeting(_dungeon, _player);

    private static Weapon GiftWeapon(string name, decimal value = 10m, decimal weight = 1m) => new()
    {
        Name = name, RequiredLevel = 1, Durability = 20, Weight = weight,
        Value = value, AttackPower = 5, DamageType = DamageType.Martial
    };

    private static (Recipe Recipe, WeaponRune Rune, Ingredient Ingredient) CreateRecipe(int id, RarityLevel rarity, Ingredient? shared = null)
    {
        var rune = new WeaponRune
        {
            Id = id, Name = $"{rarity} Fire Rune {id}", RuneType = "WeaponRune",
            Rarity = rarity, Element = ElementType.Fire, Power = 2, Duration = 3
        };
        var ingredient = shared ?? new Ingredient
        {
            Id = id + 100, Name = $"Fire Essence {id}", ComponentType = ComponentType.Essence, EssenceRarity = rarity
        };
        var recipe = new Recipe { Id = id + 200, Name = $"Recipe {id}", RuneId = rune.Id, Rune = rune };
        recipe.Ingredients.Add(new RecipeIngredient
        {
            Id = id + 300, RecipeId = recipe.Id, Recipe = recipe,
            IngredientId = ingredient.Id, Ingredient = ingredient, Quantity = 2
        });
        return (recipe, rune, ingredient);
    }

    private void GiveRecipes(params Recipe[] recipes) => _recipes.Setup(r => r.GetAllRecipes()).Returns(recipes.ToList());
    private void GiveItems(params Item[] items) => _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Returns(items.ToList());

    [TestMethod]
    public void Meeting_NullDungeon_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _helper.Meeting((IDungeon)null!, _player));
        Assert.AreEqual("dungeon", exception.ParamName);
        _recipes.VerifyNoOtherCalls();
        _items.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Meeting_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _helper.Meeting(_dungeon, null!));
        Assert.AreEqual("player", exception.ParamName);
        Assert.IsFalse(_dungeon.Merchant.HasMetMerchant);
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Meeting_FirstVisit_EmptyInventory_AwardsEquipmentGoldAndRareStarterPack()
    {
        var rare = CreateRecipe(31, RarityLevel.Rare);
        var common = CreateRecipe(32, RarityLevel.Common);
        var sword = GiftWeapon("Dungeon Sword", 20m);
        GiveItems(sword);
        GiveRecipes(common.Recipe, rare.Recipe);

        Meet();

        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        Assert.IsTrue(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.AreSame(sword, _player.Inventory.Items.Single());
        Assert.AreSame(_player.Inventory, sword.Inventory);
        var rune = _player.Inventory.Runes.Single();
        Assert.AreEqual(rare.Rune.Id, rune.RuneId);
        Assert.AreEqual(1, rune.Tier);
        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(rare.Ingredient.Id, _player.Inventory.Ingredients.Single().IngredientId);
        Assert.AreEqual(1, _player.Inventory.Ingredients.Single().Quantity);
        Assert.AreEqual(80m, _player.AvailableGold(), "Equipment gifts count toward the 100 gold target.");
        _items.Verify(f => f.GetMerchantGifts(ArchetypeType.Martial, 10), Times.Once);
        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
        _output.Verify(o => o.WriteLine($"{30m:F2} gold has been gifted to you!", ConsoleColor.Green), Times.Once);
        _output.Verify(o => o.WriteLine($"Hello, {_player.Name}. I am {Merchant.MerchantName}.", ConsoleColor.White), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(RarityLevel.Common)]
    [DataRow(RarityLevel.Uncommon)]
    public void Meeting_FirstVisit_OnlyLowerRarityRunes_AwardsRareStarterPack(RarityLevel rarity)
    {
        var existing = CreateRecipe(31, rarity);
        var rare = CreateRecipe(32, RarityLevel.Rare);
        _player.AddRune(existing.Rune, 1);
        GiveRecipes(existing.Recipe, rare.Recipe);

        Meet();

        Assert.IsTrue(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(2, _player.Inventory.Runes.Count);
        Assert.AreEqual(1, _player.Inventory.Runes.Single(r => r.RuneId == existing.Rune.Id).Quantity);
        Assert.AreEqual(1, _player.Inventory.Runes.Single(r => r.RuneId == rare.Rune.Id).Quantity);
    }

    [TestMethod]
    [DataRow(RarityLevel.Rare)]
    [DataRow(RarityLevel.Mythic)]
    public void Meeting_FirstVisit_RareOrBetterRuneOwned_SkipsStarterPack(RarityLevel rarity)
    {
        var existing = CreateRecipe(31, rarity);
        _player.AddRune(existing.Rune, 1);
        GiveRecipes(CreateRecipe(32, RarityLevel.Rare).Recipe);

        Meet();

        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        Assert.IsFalse(_dungeon.Merchant.HasReceivedStarterPack, "No new pack was awarded.");
        Assert.AreEqual(existing.Rune.Id, _player.Inventory.Runes.Single().RuneId);
        Assert.AreEqual(1, _player.Inventory.Runes.Single().Quantity);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
        _recipes.Verify(r => r.GetAllRecipes(), Times.Never);
        _random.Verify(r => r.Next(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_FirstVisit_StarterPackPreviouslyReceived_SkipsRecipeLookup()
    {
        _dungeon.Merchant.HasReceivedStarterPack = true;
        GiveRecipes(CreateRecipe(31, RarityLevel.Rare).Recipe);

        Meet();

        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        Assert.IsTrue(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        _recipes.Verify(r => r.GetAllRecipes(), Times.Never);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Meeting_FirstVisit_NoEligibleRareRecipes_CompletesWithoutMarkingPackReceived(bool hasCommonRecipe)
    {
        if (hasCommonRecipe)
            GiveRecipes(CreateRecipe(31, RarityLevel.Common).Recipe);

        Meet();

        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        Assert.IsFalse(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);
        Assert.AreEqual(100m, _player.AvailableGold());
        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
        _random.Verify(r => r.Next(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    [DataRow(0, true)]
    [DataRow(1, true)]
    [DataRow(2, false)]
    public void Meeting_FirstVisit_PhysicalGiftEligibility_UsesInventoryItemCount(int count, bool eligible)
    {
        for (var i = 0; i < count; i++)
            _player.Inventory.AddItem(GiftWeapon($"Owned {i}"));
        var gift = GiftWeapon("New Gift");
        GiveItems(gift);

        Meet();

        Assert.AreEqual(count + (eligible ? 1 : 0), _player.Inventory.Items.Count);
        Assert.AreEqual(eligible, _player.Inventory.Items.Contains(gift));
        _items.Verify(f => f.GetMerchantGifts(ArchetypeType.Martial, 10), eligible ? Times.Once() : Times.Never());
    }

    [TestMethod]
    [DataRow(10, 50, 100)]
    [DataRow(15, 50, 350)]
    [DataRow(20, 50, 600)]
    [DataRow(10, 100, 100)]
    [DataRow(10, 125, 125)]
    public void Meeting_FirstVisit_GoldGift_OnlyTopsUpToDungeonTarget(int level, int initialGold, int expectedGold)
    {
        _dungeon = CreateDungeon(level);
        _player.Level = level;
        _player.Inventory.Gold = initialGold;

        Meet();

        Assert.AreEqual(expectedGold, _player.AvailableGold());
        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        if (expectedGold == initialGold)
            _output.Verify(o => o.WriteLine(It.Is<string>(s => s.EndsWith(" gold has been gifted to you!")), ConsoleColor.Green), Times.Never);
    }

    [TestMethod]
    public void Meeting_FirstVisit_ExistingAndGiftedItemValue_BothReduceGoldAssistance()
    {
        _player.Inventory.AddItem(GiftWeapon("Owned", 20m));
        GiveItems(GiftWeapon("Gift", 15m));

        Meet();

        Assert.AreEqual(65m, _player.AvailableGold());
        Assert.AreEqual(100m, _player.AvailableGold() + _player.Inventory.Items.Sum(i => i.Value));
    }

    [TestMethod]
    public void Meeting_FirstVisit_OverweightGift_IsNotIncludedInWealthCalculation()
    {
        _player.Inventory.Capacity = 2m;
        var heavy = GiftWeapon("Heavy Gift", 40m, 5m);
        var light = GiftWeapon("Light Gift");
        GiveItems(heavy, light);

        Meet();

        Assert.AreSame(light, _player.Inventory.Items.Single());
        Assert.IsNull(heavy.Inventory);
        Assert.AreEqual(90m, _player.AvailableGold());
        _output.Verify(o => o.WriteLine("You cannot carry Heavy Gift, so the gift was skipped.", ConsoleColor.Yellow), Times.Once);
    }

    [TestMethod]
    public void Meeting_FirstVisit_RareRecipeSelection_IsLimitedToThreeDistinctRecipes()
    {
        var first = CreateRecipe(31, RarityLevel.Rare);
        var second = CreateRecipe(32, RarityLevel.Rare, first.Ingredient);
        var third = CreateRecipe(33, RarityLevel.Rare);
        var fourth = CreateRecipe(34, RarityLevel.Rare);
        var common = CreateRecipe(35, RarityLevel.Common);
        GiveRecipes(common.Recipe, first.Recipe, second.Recipe, third.Recipe, fourth.Recipe);

        Meet();

        Assert.AreEqual(first.Rune.Id, _player.Inventory.Runes.Single().RuneId);
        CollectionAssert.AreEquivalent(new[] { first.Ingredient.Id, third.Ingredient.Id }, _player.Inventory.Ingredients.Select(i => i.IngredientId).ToArray());
        Assert.IsTrue(_player.Inventory.Ingredients.All(i => i.Quantity == 1));
        _random.Verify(r => r.Next(4), Times.Exactly(2));
        _random.Verify(r => r.Next(3), Times.Once);
        _random.Verify(r => r.Next(2), Times.Once);
        _random.Verify(r => r.Next(5), Times.Never);
    }

    [TestMethod]
    public void Meeting_FirstVisit_IngredientOverflow_DoesNotAwardRareStarterPack()
    {
        var rare = CreateRecipe(31, RarityLevel.Rare);
        GiveRecipes(rare.Recipe);
        _player.Inventory.Ingredients.Add(new InventoryIngredient
        {
            Inventory = _player.Inventory, InventoryId = _player.Inventory.Id,
            Ingredient = rare.Ingredient, IngredientId = rare.Ingredient.Id, Quantity = int.MaxValue
        });

        Assert.ThrowsException<OverflowException>(Meet);

        Assert.IsFalse(_dungeon.Merchant.HasMetMerchant);
        Assert.IsFalse(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(int.MaxValue, _player.Inventory.Ingredients.Single().Quantity);
        _input.VerifyNoOtherCalls();
        // Dungeon equipment and gold are awarded before rune validation;
        // this test deliberately does not assume the whole visit is atomic.
    }

    [TestMethod]
    public void Meeting_FirstVisit_ItemGenerationFails_PropagatesBeforeGoldOrRecipes()
    {
        var error = new InvalidOperationException("Gift generation failed.");
        _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(Meet));

        Assert.IsFalse(_dungeon.Merchant.HasMetMerchant);
        Assert.IsFalse(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(50m, _player.AvailableGold());
        _recipes.Verify(r => r.GetAllRecipes(), Times.Never);
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Meeting_SubsequentVisit_OpensMenuWithoutRepeatingAnyGifts()
    {
        var rare = CreateRecipe(31, RarityLevel.Rare);
        GiveRecipes(rare.Recipe);
        var gift = GiftWeapon("Gift");
        GiveItems(gift);

        Meet();
        _input.VerifyNoOtherCalls();
        var gold = _player.AvailableGold();
        var rune = _player.Inventory.Runes.Single();
        var ingredient = _player.Inventory.Ingredients.Single();

        Meet();

        Assert.AreSame(gift, _player.Inventory.Items.Single());
        Assert.AreSame(rune, _player.Inventory.Runes.Single());
        Assert.AreSame(ingredient, _player.Inventory.Ingredients.Single());
        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(1, ingredient.Quantity);
        Assert.AreEqual(gold, _player.AvailableGold());
        _items.Verify(f => f.GetMerchantGifts(ArchetypeType.Martial, 10), Times.Once);
        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true), Times.Once);
        _input.VerifyNoOtherCalls();
        _output.Verify(o => o.WriteLine("\n=== Merchant ===", ConsoleColor.Cyan), Times.Once);
    }
}