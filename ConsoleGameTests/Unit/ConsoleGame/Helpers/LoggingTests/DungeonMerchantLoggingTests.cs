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
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.LoggingTests;

[TestClass]
public class DungeonMerchantLoggingTests
{
    private const string Hero = "Dungeon Merchant Hero";
    private const LogLevel Trace = LogLevel.Trace, Debug = LogLevel.Debug, Info = LogLevel.Information, Warning = LogLevel.Warning;
    private const string Start = "Player {PlayerName} entered merchant encounter with {MerchantName}. First meeting: {IsFirstMeeting}, Current gold: {CurrentGold}, Player level: {PlayerLevel}";
    private const string End = "Player {PlayerName} completed merchant encounter with {MerchantName}. Remaining gold: {CurrentGold}";
    private const string CampaignFirstEnd = "Player {PlayerName} completed their first meeting with merchant {MerchantName}. Starter pack marked received: {HasReceivedStarterPack}";
    private const string DungeonFirstEnd = "Player {PlayerName} completed their first dungeon meeting with merchant {MerchantName}. Dungeon level: {DungeonLevel}, Target inventory value: {TargetInventoryValue}, Existing inventory value: {ExistingInventoryValue}, Gold awarded: {GoldAwarded}, Starter pack marked received: {HasReceivedStarterPack}";
    private const string GiftStart = "Distributing merchant gifts to player {PlayerName}. Starter pack previously received: {HasReceivedStarterPack}";
    private const string GiftCount = "Generated merchant gifts for player {PlayerName}. Archetype: {ArchetypeType}, Player level: {PlayerLevel}, Generated gifts: {GiftCount}";
    private const string GiftItem = "Merchant gifted item {ItemName} to player {PlayerName}. Item ID: {ItemId}, Required level: {RequiredLevel}";
    private const string GiftEnd = "Completed merchant item gift distribution for player {PlayerName}. Awarded items: {GiftedItemCount}, Skipped items: {SkippedItemCount}";
    private const string Recipes = "Evaluated recipes for merchant rune starter pack for player {PlayerName}. Rarity: {RuneRarity}, Eligible recipes: {RecipeCount}";
    private const string NoRecipes = "Unable to generate rune starter pack for player {PlayerName} because no {RuneRarity} recipes are available.";
    private const string Rune = "Selected starter pack rune {RuneName} for player {PlayerName}. Rune ID: {RuneId}, Rarity: {RuneRarity}, Tier: {RuneTier}";
    private const string Award = "Awarded rune starter pack to player {PlayerName}. Rune: {RuneName}, Rune ID: {RuneId}, Rune tier: {RuneTier}, Recipes selected: {RecipeCount}, Ingredients awarded: {IngredientCount}";
    private const string Validated = "Validated starter pack inventory quantity increases for player {PlayerName}. Rune quantity increase: {RuneQuantity}, Ingredient quantity increases: {IngredientCount}";
    private const string MenuChoice = "Player {PlayerName} selected merchant option {MerchantOption}. Current gold: {CurrentGold}";
    private const string RefreshEval = "Evaluated merchant stock refresh for player {PlayerName}. Refresh price: {RefreshPrice}, Available gold: {AvailableGold}";

    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IRecipeDao> _recipes = null!;
    private Mock<IItemFactory> _items = null!;
    private Mock<ILogger<MerchantHelper>> _logger = null!;
    private MerchantHelper _helper = null!;
    private Player _player = null!;
    private Dungeon _dungeon = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _random = new Mock<IRandomProvider>();
        _recipes = new Mock<IRecipeDao>();
        _items = new Mock<IItemFactory>();
        _logger = new Mock<ILogger<MerchantHelper>>();

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        _recipes.Setup(r => r.GetAllRecipes()).Returns([]);
        _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Returns([]);
        _items.Setup(f => f.CreateMerchantItems(It.IsAny<int>())).Returns(() => new List<Item>());

        _player = new Player
        {
            Id = 17, Name = Hero, Level = 10,
            Archetype = new Archetype { ArchetypeType = ArchetypeType.Martial },
            Inventory = new Inventory { Id = 9, Gold = 50m, Capacity = 100m }
        };
        _player.Inventory.Player = _player;

        _dungeon = CreateDungeon(10);
        _helper = new MerchantHelper(_input.Object, _output.Object, _random.Object, _recipes.Object, _logger.Object);
    }

    private Dungeon CreateDungeon(int level)
    {
        var dungeon = new Dungeon(_random.Object);
        dungeon.SetParameters(level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian);
        dungeon.Merchant = new Merchant(_items.Object);
        return dungeon;
    }

    private void Meet() => _helper.Meeting(_dungeon, _player);

    private static Weapon GiftWeapon(string name, int id, decimal value = 20m) => new()
    {
        Id = id, Name = name, RequiredLevel = 1, Value = value,
        Weight = 1m, Durability = 20, AttackPower = 5, DamageType = DamageType.Martial
    };

    private static (Recipe Recipe, WeaponRune Rune, Ingredient Ingredient) MakeRecipe(int id, RarityLevel rarity)
    {
        var rune = new WeaponRune
        {
            Id = id, Name = $"{rarity} Fire Rune {id}", RuneType = "WeaponRune",
            Rarity = rarity, Element = ElementType.Fire, Power = 2, Duration = 3
        };
        var ingredient = new Ingredient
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

    #region Structured assertions

    private sealed record Entry(LogLevel Level, string Template, Dictionary<string, object?> Properties, Exception? Exception);

    private List<Entry> Logs() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i =>
        {
            var properties = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value);
            var template = (string)properties["{OriginalFormat}"]!;
            properties.Remove("{OriginalFormat}");
            return new Entry((LogLevel)i.Arguments[0], template, properties, i.Arguments[3] as Exception);
        }).ToList();

    private List<Entry> Find(string template) => Logs().Where(e => e.Template == template).ToList();

    private Entry Check(string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        var entries = Find(template);
        Assert.AreEqual(1, entries.Count, template);
        var entry = entries.Single();
        Assert.AreEqual(level, entry.Level, template);
        Assert.IsNull(entry.Exception, template);
        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(entry.Properties.TryGetValue(key, out var actual), $"Missing {key}: {template}");
            Assert.AreEqual(value, actual, key);
        }
        return entry;
    }

    private void Absent(params string[] templates)
    {
        foreach (var template in templates)
            Assert.AreEqual(0, Find(template).Count, template);
    }

    private void Order(params string[] templates)
    {
        var logs = Logs();
        var previous = -1;
        foreach (var template in templates)
        {
            var index = logs.FindIndex(previous + 1, entry => entry.Template == template);
            Assert.IsTrue(index > previous, $"Missing or out-of-order event: {template}");
            previous = index;
        }
    }

    private void CheckFirstEnd(decimal target, decimal existing, decimal awarded, bool received)
        => Check(DungeonFirstEnd, Info, ("PlayerName", Hero), ("MerchantName", Merchant.MerchantName),
            ("DungeonLevel", _dungeon.Level), ("TargetInventoryValue", target),
            ("ExistingInventoryValue", existing), ("GoldAwarded", awarded), ("HasReceivedStarterPack", received));

    #endregion

    [TestMethod]
    public void Meeting_NullDungeonOrPlayer_DoesNotLogEncounter()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.Meeting((IDungeon)null!, _player));
        Assert.ThrowsException<ArgumentNullException>(() => _helper.Meeting(_dungeon, null!));
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void Meeting_FirstDungeonVisit_LogsEncounterWithActualPlayerAndMerchantContext()
    {
        Meet();

        Check(Start, Debug, ("PlayerName", Hero), ("MerchantName", "A Mysterious Stranger"),
            ("IsFirstMeeting", true), ("CurrentGold", 50m), ("PlayerLevel", 10));
        CheckFirstEnd(100m, 50m, 50m, false);
        Check(End, Debug, ("PlayerName", Hero), ("MerchantName", Merchant.MerchantName), ("CurrentGold", 100m));
        Absent(CampaignFirstEnd, GiftStart, MenuChoice);
        Order(Start, DungeonFirstEnd, End);
    }

    [TestMethod]
    public void Meeting_FirstDungeonVisit_LogsPhysicalGiftsThenRareStarterPackThenCompletion()
    {
        var item = GiftWeapon("Dungeon Sword", 11);
        var common = MakeRecipe(31, RarityLevel.Common);
        var rare = MakeRecipe(32, RarityLevel.Rare);
        GiveItems(item);
        GiveRecipes(common.Recipe, rare.Recipe);

        Meet();

        Check(GiftCount, Trace, ("PlayerName", Hero), ("ArchetypeType", ArchetypeType.Martial), ("PlayerLevel", 10), ("GiftCount", 1));
        Check(GiftItem, Trace, ("PlayerName", Hero), ("ItemId", item.Id), ("ItemName", item.Name), ("RequiredLevel", item.RequiredLevel));
        Check(GiftEnd, Debug, ("GiftedItemCount", 1), ("SkippedItemCount", 0));
        Check(Recipes, Trace, ("PlayerName", Hero), ("RuneRarity", RarityLevel.Rare), ("RecipeCount", 1));
        Check(Rune, Trace, ("RuneName", rare.Rune.Name), ("RuneId", rare.Rune.Id), ("RuneRarity", RarityLevel.Rare), ("RuneTier", 1));
        Check(Validated, Trace, ("RuneQuantity", 1), ("IngredientCount", 1));
        Check(Award, Info, ("RuneName", rare.Rune.Name), ("RuneId", rare.Rune.Id), ("RuneTier", 1), ("RecipeCount", 1), ("IngredientCount", 1));
        CheckFirstEnd(100m, 70m, 30m, true);
        Check(End, Debug, ("CurrentGold", 80m));
        Absent(CampaignFirstEnd, GiftStart, NoRecipes);
        Order(Start, GiftCount, GiftItem, GiftEnd, Recipes, Rune, Validated, Award, DungeonFirstEnd, End);
    }

    [TestMethod]
    [DataRow(10, 50, 100, 50)]
    [DataRow(15, 50, 350, 300)]
    [DataRow(20, 50, 600, 550)]
    [DataRow(10, 100, 100, 0)]
    [DataRow(10, 125, 100, 0)]
    public void Meeting_FirstDungeonVisit_LogsTargetWealthAndActualGoldAward(int level, int gold, int target, int award)
    {
        _dungeon = CreateDungeon(level);
        _player.Level = level;
        _player.Inventory.Gold = gold;

        Meet();

        CheckFirstEnd(target, gold, award, false);
        Check(Start, Debug, ("CurrentGold", (decimal)gold), ("PlayerLevel", level));
        Check(End, Debug, ("CurrentGold", (decimal)(gold + award)));
        Assert.AreEqual(gold + award, _player.AvailableGold());
        Order(Start, DungeonFirstEnd, End);
    }

    [TestMethod]
    public void Meeting_FirstDungeonVisit_SufficientItems_SkipsPhysicalGiftLogs()
    {
        _player.Inventory.AddItem(GiftWeapon("Owned Sword", 11));
        _player.Inventory.AddItem(GiftWeapon("Owned Spare", 12));
        GiveItems(GiftWeapon("Not Awarded", 13));

        Meet();

        Absent(GiftCount, GiftItem, GiftEnd);
        CheckFirstEnd(100m, 90m, 10m, false);
        _items.Verify(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Meeting_FirstDungeonVisit_NoEligibleRareRecipes_LogsWarningAndIncompletePack(bool hasCommonRecipe)
    {
        if (hasCommonRecipe)
            GiveRecipes(MakeRecipe(31, RarityLevel.Common).Recipe);

        Meet();

        Check(Recipes, Trace, ("PlayerName", Hero), ("RuneRarity", RarityLevel.Rare), ("RecipeCount", 0));
        Check(NoRecipes, Warning, ("PlayerName", Hero), ("RuneRarity", RarityLevel.Rare));
        Absent(Rune, Validated, Award);
        CheckFirstEnd(100m, 50m, 50m, false);
        Check(End, Debug, ("CurrentGold", 100m));
        Assert.IsFalse(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        Order(Start, Recipes, NoRecipes, DungeonFirstEnd, End);
    }

    [TestMethod]
    [DataRow(RarityLevel.Rare)]
    [DataRow(RarityLevel.Mythic)]
    public void Meeting_FirstDungeonVisit_RareOrBetterRuneOwned_DoesNotLogStarterPackAward(RarityLevel rarity)
    {
        var existing = MakeRecipe(31, rarity);
        _player.AddRune(existing.Rune, 1);

        Meet();

        Absent(Recipes, NoRecipes, Rune, Validated, Award);
        CheckFirstEnd(100m, 50m, 50m, false);
        _recipes.Verify(r => r.GetAllRecipes(), Times.Never);
    }

    [TestMethod]
    public void Meeting_FirstDungeonVisit_PreviouslyReceivedPack_DoesNotLogNewAward()
    {
        _dungeon.Merchant.HasReceivedStarterPack = true;

        Meet();

        Absent(Recipes, NoRecipes, Rune, Validated, Award);
        CheckFirstEnd(100m, 50m, 50m, true);
        _recipes.Verify(r => r.GetAllRecipes(), Times.Never);
    }

    [TestMethod]
    public void Meeting_FirstDungeonVisit_StarterPackOverflow_LogsNoAwardOrEncounterCompletion()
    {
        var rare = MakeRecipe(31, RarityLevel.Rare);
        GiveRecipes(rare.Recipe);
        _player.Inventory.Ingredients.Add(new InventoryIngredient
        {
            Inventory = _player.Inventory, InventoryId = _player.Inventory.Id,
            Ingredient = rare.Ingredient, IngredientId = rare.Ingredient.Id, Quantity = int.MaxValue
        });

        Assert.ThrowsException<OverflowException>(Meet);

        Check(Start, Debug, ("IsFirstMeeting", true));
        Check(Rune, Trace, ("RuneId", rare.Rune.Id));
        Absent(Validated, Award, DungeonFirstEnd, CampaignFirstEnd, End);
        Assert.IsFalse(_dungeon.Merchant.HasMetMerchant);
        Assert.IsFalse(_dungeon.Merchant.HasReceivedStarterPack);
    }

    [TestMethod]
    public void Meeting_FirstDungeonVisit_ItemGenerationException_LogsStartWithoutCompletion()
    {
        var error = new InvalidOperationException("Gift generation failed.");
        _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(Meet));

        Check(Start, Debug, ("IsFirstMeeting", true));
        Absent(GiftCount, GiftEnd, Recipes, Award, DungeonFirstEnd, End);
        Assert.IsFalse(_dungeon.Merchant.HasMetMerchant);
    }

    [TestMethod]
    public void Meeting_ReturningDungeonPlayer_LogsStandardMenuWithoutFirstVisitEvents()
    {
        var rare = MakeRecipe(31, RarityLevel.Rare);
        GiveRecipes(rare.Recipe);
        Meet();
        var gold = _player.AvailableGold();
        _logger.Invocations.Clear();

        Meet();

        Check(Start, Debug, ("IsFirstMeeting", false), ("MerchantName", Merchant.MerchantName), ("CurrentGold", gold));
        var selection = Check(MenuChoice, Trace, ("PlayerName", Hero), ("CurrentGold", gold));
        Assert.IsInstanceOfType(selection.Properties["MerchantOption"], typeof(Enum));
        Assert.AreEqual("Exit", selection.Properties["MerchantOption"]!.ToString());
        Check(End, Debug, ("CurrentGold", gold));
        Absent(DungeonFirstEnd, CampaignFirstEnd, GiftCount, Recipes, Award);
        Order(Start, MenuChoice, End);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Meeting_SwitchBetweenCampaignAndDungeon_RefreshUsesActiveMerchantLevel(bool dungeonFirst)
    {
        var campaignMerchant = new Merchant(_items.Object) { HasMetMerchant = true };
        var floor = new Floor(_random.Object, campaignMerchant) { Level = 5 };
        _dungeon = CreateDungeon(15);
        _dungeon.Merchant.HasMetMerchant = true;
        _player.Level = 15;
        _player.Inventory.Gold = 1000m;
        // Declining refresh exercises the active merchant price without changing stock.
        _input.Setup(i => i.ConfirmAction(It.IsAny<string>())).Returns(false);

        void VisitAndCheck(bool dungeon)
        {
            _logger.Invocations.Clear();
            var calls = 0;
            _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
                .Returns((int maximum, bool _) => ++calls == 1 ? maximum : 0);

            var merchant = dungeon ? _dungeon.Merchant : floor.Merchant;
            var level = dungeon ? _dungeon.Level : floor.Level;
            var price = merchant.StockRefreshPrice(level);

            if (dungeon)
                Meet();
            else
                _helper.Meeting(floor, _player);

            Check(RefreshEval, Trace, ("RefreshPrice", price), ("AvailableGold", 1000m));
            Check(End, Debug, ("CurrentGold", 1000m));
            Absent(DungeonFirstEnd, CampaignFirstEnd);
            Assert.AreEqual(2, calls);
        }

        VisitAndCheck(dungeonFirst);
        VisitAndCheck(!dungeonFirst);
        Assert.AreEqual(1000m, _player.AvailableGold());
        _items.Verify(f => f.CreateMerchantItems(It.IsAny<int>()), Times.Never);
    }
}