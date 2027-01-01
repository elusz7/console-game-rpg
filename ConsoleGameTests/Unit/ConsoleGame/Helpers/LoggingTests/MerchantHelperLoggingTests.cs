using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Exceptions.Inventory;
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
public class MerchantHelperLoggingTests
{
    private readonly Mock<IInputManager> _input = new();
    private readonly Mock<IOutputManager> _output = new();
    private readonly Mock<IRandomProvider> _random = new();
    private readonly Mock<IRecipeDao> _recipes = new();
    private readonly Mock<IItemFactory> _factory = new();
    private readonly Mock<ILogger<MerchantHelper>> _logger = new();
    private MerchantHelper _helper = null!;
    private Merchant _merchant = null!;
    private Player _player = null!;
    private Floor _floor = null!;
    private const string Hero = "Merchant Test Hero";
    private const LogLevel Trace = LogLevel.Trace, Debug = LogLevel.Debug, Info = LogLevel.Information, Warning = LogLevel.Warning;

    [TestInitialize]
    public void Setup()
    {
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);
        _random.Setup(r => r.NextDouble()).Returns(0.99);
        _logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        _recipes.Setup(r => r.GetAllRecipes()).Returns(new List<Recipe>());
        _factory.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Returns(new List<Item>());
        _factory.Setup(f => f.CreateMerchantItems(It.IsAny<int>())).Returns(() => new List<Item>());
        _player = new Player
        {
            Id = 17,
            Name = Hero,
            Level = 5,
            Archetype = new Archetype
            {
                ArchetypeType = ArchetypeType.Martial
            }
        };

        _player.Inventory = new Inventory
        {
            Id = 9,
            Gold = 100m,
            Capacity = 100m,
            Player = _player
        };

        Assert.AreSame(_player, _player.Inventory.Player);
        _merchant = new Merchant(_factory.Object) { HasMetMerchant = true };
        _floor = new Floor(_random.Object, _merchant) { Level = 5 };
        _helper = new MerchantHelper(_input.Object, _output.Object, _random.Object, _recipes.Object, _logger.Object);

        _input.Setup(i => i.ConfirmAction(It.IsAny<string>()))
            .Returns(true);

        _input.Setup(i => i.ReadBoundedInt(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .Throws(new AssertFailedException("Unexpected legacy merchant menu prompt."));

        Menu();
    }

    private sealed record Entry(LogLevel Level, Dictionary<string, object?> State, Exception? Exception)
    {
        public string Template => (string)State["{OriginalFormat}"]!;
    }

    private List<Entry> Logs() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new Entry((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value), (Exception?)i.Arguments[3])).ToList();

    // Identify events by their exact structured template, not rendered text.
    private List<Entry> Find(string prefix) => Logs().Where(e => string.Equals(e.Template, prefix, StringComparison.Ordinal)).ToList();

    private Entry Check(string prefix, LogLevel level, params (string Key, object? Value)[] properties)
    {
        var entries = Find(prefix);
        Assert.AreEqual(1, entries.Count, prefix);
        var entry = entries.Single();
        Assert.AreEqual(level, entry.Level, prefix);
        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(entry.State.ContainsKey(key), key);
            Assert.AreEqual(value, entry.State[key], key);
        }
        return entry;
    }

    private void Absent(string prefix) => Assert.AreEqual(0, Find(prefix).Count, prefix);
    private void Caught<T>(string prefix, LogLevel level, params (string Key, object? Value)[] properties) where T : Exception
    {
        var entry = Check(prefix, level, properties);
        Assert.IsNotNull(entry.Exception);
        Assert.AreEqual(typeof(T), entry.Exception.GetType());
        if (entry.State.TryGetValue("Reason", out var reason)) Assert.AreEqual(entry.Exception.Message, reason);
    }

    private void Rejected(string prefix, string expectedReason, params (string Key, object? Value)[] properties)
    {
        var entry = Check(prefix, Debug, properties);

        Assert.IsNull(entry.Exception, "Expected gameplay rejections should not include an exception object.");
        Assert.IsTrue(entry.State.ContainsKey("Reason"));
        Assert.AreEqual(expectedReason, entry.State["Reason"]);
    }

    private void Order(params string[] prefixes)
    {
        var logs = Logs();
        var previous = -1;

        foreach (var prefix in prefixes)
        {
            var index = logs.FindIndex(previous + 1,
                e => string.Equals(e.Template, prefix, StringComparison.Ordinal));

            Assert.IsTrue(index > previous,
                $"Missing or out-of-order event: {prefix}");

            previous = index;
        }
    }

    // Option 0 leaves the merchant.
// Option -1 selects Refresh Stock, the final positive option.
    private void Menu(params int[] options)
    {
        var queue = new Queue<int>(options);
        var hasLeftMerchant = false;

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int maximum, bool allowBack) =>
            {
                Assert.IsTrue(allowBack);

                Assert.IsFalse(hasLeftMerchant,
                    "Merchant requested another menu selection after leaving.");

                var choice = queue.Count > 0 ? queue.Dequeue() : 0;

                if (choice == -1)
                    choice = maximum;

                Assert.IsTrue(choice >= 0 && choice <= maximum,
                    $"Invalid scripted merchant selection {choice}. Maximum: {maximum}.");

                if (choice == 0)
                    hasLeftMerchant = true;

                return choice;
            });
    }

    private static void AssertMerchantOption(Entry entry, string expectedOption)
    {
        Assert.IsTrue(entry.State.TryGetValue("MerchantOption", out var option),
            "Missing structured MerchantOption property.");

        Assert.IsNotNull(option);

        Assert.IsInstanceOfType(option, typeof(Enum),
            "MerchantOption should be logged as a structured enum value.");

        Assert.AreEqual(expectedOption, option.ToString());
    }

    private void Select(Item? item) => _input.Setup(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>())).Returns(item);
    private void Meet() => _helper.Meeting(_floor, _player);
    private void First(bool received = false) { _floor.Merchant.HasMetMerchant = false; _floor.Merchant.HasReceivedStarterPack = received; }
    private void Gifts(params Item[] items) => _factory.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Returns(items.ToList());
    private void Stock(params Item[] items)
    {
        _factory.Setup(f => f.CreateMerchantItems(It.IsAny<int>())).Returns(items.ToList);
        _floor.Merchant.UpdateMerchantItems(_floor.Level);
    }

    private Weapon Sword(string name = "Sword", int level = 5, decimal weight = 1m) => new(_random.Object) { Id = 11, Name = name, RequiredLevel = level, Weight = weight, Value = 20m, Durability = 20, AttackPower = 10, DamageType = DamageType.Martial };
    private Armor Shield(int level = 5) => new(_random.Object) { Id = 21, Name = "Armor", RequiredLevel = level, Weight = 1m, Value = 20m, Durability = 20, DefensePower = 5, Resistance = 3 };
    private static Consumable Potion() => new() { Name = "Potion", RequiredLevel = 1, ConsumableType = ConsumableType.Health, Power = 5, Durability = 2 };
    private T Own<T>(T item) where T : Item { _player.Inventory.AddItem(item); return item; }

    private (Recipe Recipe, WeaponRune Rune, Ingredient Ingredient) CommonRecipe(int id = 31, Ingredient? shared = null)
    {
        var rune = new WeaponRune { Id = id, Name = $"Fire Rune {id}", RuneType = "WeaponRune", Rarity = RarityLevel.Common, Element = ElementType.Fire, Power = 2, Duration = 3 };
        var ingredient = shared ?? new Ingredient { Id = id + 10, Name = $"Fire Essence {id}", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Common };
        var recipe = new Recipe { Id = id + 20, Name = $"Recipe {id}", RuneId = rune.Id, Rune = rune };
        recipe.Ingredients.Add(new RecipeIngredient { Id = id + 30, RecipeId = recipe.Id, Recipe = recipe, IngredientId = ingredient.Id, Ingredient = ingredient, Quantity = 2 });
        return (recipe, rune, ingredient);
    }

    private (Recipe Recipe, WeaponRune Rune, Ingredient Ingredient) Starter()
    {
        First();
        var data = CommonRecipe();
        _recipes.Setup(r => r.GetAllRecipes()).Returns([data.Recipe]);
        return data;
    }

    private void OverflowStarter()
    {
        var data = Starter();
        _player.Inventory.Ingredients.Add(new InventoryIngredient { Inventory = _player.Inventory, InventoryId = _player.Inventory.Id, Ingredient = data.Ingredient, IngredientId = data.Ingredient.Id, Quantity = int.MaxValue });
    }

    private Weapon Purchase(bool reject = false, bool restockFailure = false)
    {
        var item = Sword();
        Stock(item);
        Select(item);
        Menu(1);
        if (reject) _player.Inventory.Gold = 0m;
        if (restockFailure) _factory.Setup(f => f.TargetedStockRefresh(item, _floor.Level)).Throws(new InvalidOperationException("Restock failed"));
        return item;
    }

    private Weapon Sale(bool runed = false, bool equipped = false)
    {
        var item = Own(Sword());
        if (runed)
        {
            var rune = CommonRecipe().Rune;
            _player.AddRune(rune, 1);
            _player.EquipRune(item, _player.Inventory.Runes.Single());
        }
        if (equipped) _player.Equip(item);
        Select(item);
        Menu(2);
        return item;
    }

    private Weapon Purification(bool reject = false)
    {
        var item = Sword(); item.Curse(); Own(item);
        Select(item); Menu(3);
        if (reject) _player.Inventory.Gold = 0m;
        return item;
    }

    private Armor Reforge(bool reject = false)
    {
        var item = Own(Shield()); Select(item); Menu(3);
        if (reject) _player.Inventory.Gold = 0m;
        return item;
    }

    private T Enchant<T>(T item, int option, bool reject = false) where T : Item
    {
        Own(item); Select(item); Menu(option);
        if (reject) _player.Inventory.Gold = 0m;
        return item;
    }

    // Simulate a stale menu: available items disappear after the menu is generated.
    private void StaleServiceMenu()
    {
        var calls = 0;

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int maximum, bool allowBack) =>
            {
                Assert.IsTrue(allowBack);

                calls++;

                if (calls == 2)
                    return 0;

                Assert.AreEqual(1, calls,
                    "Unexpected additional merchant menu.");

                foreach (var item in _player.Inventory.Items.ToList())
                    _player.Inventory.RemoveItem(item);

                Assert.IsTrue(maximum >= 3);

                return 3;
            });
    }

    private InvalidOperationException RefreshFailure()
    {
        Menu(-1);
        var error = new InvalidOperationException("Stock generation failed");
        _factory.Setup(f => f.CreateMerchantItems(_floor.Level)).Throws(error);
        return error;
    }

    private const string Start = "Player {PlayerName} entered merchant encounter with {MerchantName}. First meeting: {IsFirstMeeting}, Current gold: {CurrentGold}, Player level: {PlayerLevel}";
    private const string End = "Player {PlayerName} completed merchant encounter with {MerchantName}. Remaining gold: {CurrentGold}";
    private const string FirstEnd = "Player {PlayerName} completed their first meeting with merchant {MerchantName}. Starter pack marked received: {HasReceivedStarterPack}";
    private const string GiftStart = "Distributing merchant gifts to player {PlayerName}. Starter pack previously received: {HasReceivedStarterPack}";
    private const string GiftSkipPack = "Skipped rune starter pack for player {PlayerName} because it was previously received.";
    private const string GiftCount = "Generated merchant gifts for player {PlayerName}. Archetype: {ArchetypeType}, Player level: {PlayerLevel}, Generated gifts: {GiftCount}";
    private const string GiftItem = "Merchant gifted item {ItemName} to player {PlayerName}. Item ID: {ItemId}, Required level: {RequiredLevel}";
    private const string GiftFail = "Merchant gift {ItemName} was skipped for player {PlayerName}. Item ID: {ItemId}, Exception type: {ExceptionType}, Reason: {Reason}";
    private const string GiftEnd = "Completed merchant item gift distribution for player {PlayerName}. Awarded items: {GiftedItemCount}, Skipped items: {SkippedItemCount}";
    private const string Recipes = "Evaluated recipes for merchant rune starter pack for player {PlayerName}. Rarity: {RuneRarity}, Eligible recipes: {RecipeCount}";
    private const string NoRecipes = "Unable to generate rune starter pack for player {PlayerName} because no {RuneRarity} recipes are available.";
    private const string Rune = "Selected starter pack rune {RuneName} for player {PlayerName}. Rune ID: {RuneId}, Rarity: {RuneRarity}, Tier: {RuneTier}";
    private const string SelectedRecipes = "Selected starter pack recipes for player {PlayerName}. Recipe count: {RecipeCount}, Selected rune recipes: {SelectedRecipes}";
    private const string Ingredients = "Generated starter pack ingredients for player {PlayerName}. Unique ingredients: {IngredientCount}";
    private const string Validated = "Validated starter pack inventory quantity increases for player {PlayerName}. Rune quantity increase: {RuneQuantity}, Ingredient quantity increases: {IngredientCount}";
    private const string Ingredient = "Granted starter pack ingredient {IngredientName} to player {PlayerName}. Ingredient ID: {IngredientId}, Quantity awarded: {Quantity}";
    private const string Award = "Awarded rune starter pack to player {PlayerName}. Rune: {RuneName}, Rune ID: {RuneId}, Rune tier: {RuneTier}, Recipes selected: {RecipeCount}, Ingredients awarded: {IngredientCount}";
    private const string MenuEval = "Generated merchant menu for player {PlayerName}. Available options: {OptionCount}, Current gold: {CurrentGold}";
    private const string MenuChoice = "Player {PlayerName} selected merchant option {MerchantOption}. Current gold: {CurrentGold}";
    private const string BuyEval = "Evaluated merchant stock for player {PlayerName}. Available items: {StockCount}, Current gold: {CurrentGold}";
    private const string BuyEmpty = "Merchant stock is empty for player {PlayerName}.";
    private const string BuyCancel = "Player {PlayerName} cancelled merchant purchase selection.";
    private const string BuyAttempt = "Player {PlayerName} is attempting to purchase item {ItemName}. Item ID: {ItemId}, Gold before: {GoldBefore}";
    private const string BuySuccess = "Player {PlayerName} purchased item {ItemName}. Item ID: {ItemId}, Gold spent: {GoldSpent}, Gold before: {GoldBefore}, Gold after: {GoldAfter}";
    private const string BuyFail = "Purchase of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}";
    private const string Removed = "Removed purchased item {ItemName} from merchant stock. Item ID: {ItemId}";
    private const string Restocked = "Completed merchant restocking after purchase of item {ItemName}. Item ID: {ItemId}";
    private const string RestockFail = "Merchant restocking failed after successful purchase of item {ItemName} by player {PlayerName}. Item ID: {ItemId}";
    private const string SellEval = "Evaluated items available for sale for player {PlayerName}. Available items: {AvailableItemCount}";
    private const string SellEmpty = "Player {PlayerName} has no items available to sell.";
    private const string SellCancel = "Player {PlayerName} cancelled merchant sale selection.";
    private const string SellAttempt = "Player {PlayerName} is attempting to sell item {ItemName}. Item ID: {ItemId}, Has equipped rune: {HasEquippedRune}, Gold before: {GoldBefore}";
    private const string SellSuccess = "Player {PlayerName} sold item {ItemName}. Item ID: {ItemId}, Gold earned: {GoldEarned}, Gold before: {GoldBefore}, Gold after: {GoldAfter}";
    private const string RuneSold = "Player {PlayerName} sold equipped rune {RuneName} with item {ItemName}. Rune tier: {RuneTier}, Item ID: {ItemId}";
    private const string SellFail = "Sale of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}";
    private const string SellMissing = "Sale failed because item {ItemName} was not found in the inventory of player {PlayerName}. Item ID: {ItemId}";
    private const string PurifyEval = "Evaluated items available for purification for player {PlayerName}. Cursed items: {CursedItemCount}";
    private const string PurifyEmpty = "Player {PlayerName} has no cursed items available to purify.";
    private const string PurifyCancel = "Player {PlayerName} cancelled item purification selection.";
    private const string PurifyAttempt = "Player {PlayerName} is attempting to purify item {ItemName}. Item ID: {ItemId}";
    private const string PurifySuccess = "Player {PlayerName} purified item {ItemName}. Item ID: {ItemId}, Previously cursed: {WasCursed}, Currently cursed: {IsCursed}, Gold spent: {GoldSpent}";
    private const string PurifyFail = "Purification of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}";
    private const string ReforgeEval = "Evaluated armor available for reforging for player {PlayerName}. Available items: {AvailableItemCount}";
    private const string ReforgeEmpty = "Player {PlayerName} has no armor available to reforge.";
    private const string ReforgeCancel = "Player {PlayerName} cancelled armor reforging selection.";
    private const string ReforgeAttempt = "Player {PlayerName} is attempting to reforge armor {ItemName}. Item ID: {ItemId}, Defense before: {DefenseBefore}, Resistance before: {ResistanceBefore}";
    private const string ReforgeSuccess = "Player {PlayerName} reforged armor {ItemName}. Item ID: {ItemId}, Defense before: {DefenseBefore}, Defense after: {DefenseAfter}, Resistance before: {ResistanceBefore}, Resistance after: {ResistanceAfter}, Gold spent: {GoldSpent}";
    private const string ReforgeFail = "Reforging of armor {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}";
    private const string EnchantEval = "Evaluated items available for enchantment for player {PlayerName}. Available items: {AvailableItemCount}, Player level: {PlayerLevel}";
    private const string EnchantEmpty = "Player {PlayerName} has no items available to enchant.";
    private const string EnchantCancel = "Player {PlayerName} cancelled item enchantment selection.";
    private const string EnchantAttempt = "Player {PlayerName} is attempting to enchant item {ItemName}. Item ID: {ItemId}, Required level: {RequiredLevel}";
    private const string WeaponEnchant = "Player {PlayerName} enchanted weapon {ItemName}. Item ID: {ItemId}, Level before: {LevelBefore}, Level after: {LevelAfter}, Attack before: {AttackBefore}, Attack after: {AttackAfter}, Gold spent: {GoldSpent}";
    private const string ArmorEnchant = "Player {PlayerName} enchanted armor {ItemName}. Item ID: {ItemId}, Level before: {LevelBefore}, Level after: {LevelAfter}, Defense before: {DefenseBefore}, Defense after: {DefenseAfter}, Resistance before: {ResistanceBefore}, Resistance after: {ResistanceAfter}, Gold spent: {GoldSpent}";
    private const string EnchantFail = "Enchantment of item {ItemName} was rejected for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}";
    private const string RefreshEval = "Evaluated merchant stock refresh for player {PlayerName}. Refresh price: {RefreshPrice}, Available gold: {AvailableGold}";
    private const string RefreshReject = "Merchant stock refresh rejected for player {PlayerName} due to insufficient gold. Refresh price: {RefreshPrice}, Available gold: {AvailableGold}";
    private const string Payment = "Collected merchant stock refresh payment from player {PlayerName}. Payment: {GoldPaid}, Remaining gold: {CurrentGold}";
    private const string Refund = "Refunded merchant stock refresh payment to player {PlayerName}. Refund: {GoldRefunded}, Current gold: {CurrentGold}";
    private const string RefreshSuccess = "Player {PlayerName} successfully refreshed merchant stock. Gold spent: {GoldSpent}, Gold before: {GoldBefore}, Gold after: {GoldAfter}, Next refresh price: {NextRefreshPrice}";
    private const string TransactionConfirmation = "Player {PlayerName} responded to merchant transaction confirmation. Merchant option: {MerchantOption}, Item: {ItemName}, Item ID: {ItemId}, Price: {Price}, Confirmed: {IsConfirmed}";
    private const string StaleItemSelection = "Merchant item selection is no longer available for player {PlayerName}. Merchant option: {MerchantOption}, Item: {ItemName}, Item ID: {ItemId}";
    private const string TransactionPriceChanged = "Merchant transaction price changed before execution for player {PlayerName}. Merchant option: {MerchantOption}, Item: {ItemName}, Previous price: {PreviousPrice}, Current price: {CurrentPrice}";
    private const string RefreshCancelled = "Player {PlayerName} cancelled merchant stock refresh. Refresh price: {RefreshPrice}";
    private const string RefreshPriceChanged = "Merchant stock refresh price changed before confirmation for player {PlayerName}. Previous price: {PreviousPrice}, Current price: {CurrentPrice}";

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        Assert.AreEqual("inputManager", Assert.ThrowsException<ArgumentNullException>(() => new MerchantHelper(null!, _output.Object, _random.Object, _recipes.Object, _logger.Object)).ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        Assert.AreEqual("outputManager", Assert.ThrowsException<ArgumentNullException>(() => new MerchantHelper(_input.Object, null!, _random.Object, _recipes.Object, _logger.Object)).ParamName);
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        Assert.AreEqual("randomProvider", Assert.ThrowsException<ArgumentNullException>(() => new MerchantHelper(_input.Object, _output.Object, null!, _recipes.Object, _logger.Object)).ParamName);
    }

    [TestMethod]
    public void Constructor_NullRecipeDao_ThrowsArgumentNullException()
    {
        Assert.AreEqual("recipeDao", Assert.ThrowsException<ArgumentNullException>(() => new MerchantHelper(_input.Object, _output.Object, _random.Object, null!, _logger.Object)).ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        Assert.AreEqual("logger", Assert.ThrowsException<ArgumentNullException>(() => new MerchantHelper(_input.Object, _output.Object, _random.Object, _recipes.Object, null!)).ParamName);
    }

    [TestMethod]
    public void Meeting_NullFloor_DoesNotLogEncounter()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(
            () => _helper.Meeting((Floor)null!, _player));

        Assert.AreEqual("floor", exception.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void Meeting_NullPlayer_DoesNotLogEncounter()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(
            () => _helper.Meeting(_floor, null!));

        Assert.AreEqual("player", exception.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void Meeting_FirstMeeting_LogsEncounterStart()
    {
        First(true); Meet();
        Check(Start, Debug, ("PlayerName", Hero), ("MerchantName", "A Mysterious Stranger"), ("IsFirstMeeting", true), ("CurrentGold", 100m), ("PlayerLevel", 5));
    }

    [TestMethod]
    public void Meeting_ReturningPlayer_LogsEncounterStart()
    {
        Meet();
        Check(Start, Debug, ("PlayerName", Hero), ("MerchantName", "Senmothis"), ("IsFirstMeeting", false));
    }

    [TestMethod]
    public void Meeting_FirstMeetingCompleted_LogsInformation()
    {
        First(true); Meet();
        Check(FirstEnd, Info, ("PlayerName", Hero), ("MerchantName", "Senmothis"), ("HasReceivedStarterPack", true));
        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
    }

    [TestMethod]
    public void Meeting_NormalExit_LogsEncounterCompletion()
    {
        Meet();
        Check(End, Debug, ("PlayerName", Hero), ("CurrentGold", 100m));
    }

    [TestMethod]
    public void Meeting_Exception_DoesNotLogEncounterCompletion()
    {
        var error = new InvalidOperationException("Merchant menu input failed.");

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(Meet));

        Check(Start, Debug, ("PlayerName", Hero));

        Absent(MenuChoice);
        Absent(End);
    }

    [TestMethod]
    public void Meeting_ReturningPlayer_DoesNotLogFirstMeetingCompletion()
    {
        Meet(); Absent(FirstEnd);
    }

    [TestMethod]
    public void Meeting_FirstMeeting_LogsGiftDistributionStart()
    {
        First(true); Meet();
        Check(GiftStart, Debug, ("PlayerName", Hero), ("HasReceivedStarterPack", true));
    }

    [TestMethod]
    public void Meeting_StarterPackPreviouslyReceived_LogsSkippedStarterPack()
    {
        First(true); Meet(); Check(GiftSkipPack, Trace, ("PlayerName", Hero));
        _recipes.Verify(r => r.GetAllRecipes(), Times.Never);
    }

    [TestMethod]
    public void Meeting_MerchantGifts_LogsGeneratedGiftCount()
    {
        First(true); Gifts(Sword(), Shield()); Meet();
        Check(GiftCount, Trace, ("GiftCount", 2), ("ArchetypeType", ArchetypeType.Martial), ("PlayerLevel", 5));
    }

    [TestMethod]
    public void Meeting_GiftAwarded_LogsItemDetails()
    {
        First(true); var item = Sword(); Gifts(item); Meet();
        Check(GiftItem, Trace, ("ItemName", item.Name), ("ItemId", item.Id), ("RequiredLevel", item.RequiredLevel));
        Assert.IsTrue(_player.Inventory.Items.Contains(item));
    }

    [TestMethod]
    public void Meeting_GiftOverweight_LogsRejection()
    {
        First(true);
        _player.Inventory.Capacity = 1m;

        var item = Sword(weight: 2m);
        Gifts(item);

        Meet();

        Rejected(GiftFail, $"You cannot add {item.Name} to your inventory. Will exceed carrying capacity.",
            ("ExceptionType", nameof(OverweightException)));
    }

    [TestMethod]
    public void Meeting_GiftConsumableCapacityExceeded_LogsRejection()
    {
        First(true);
        _player.Inventory.Capacity = 10m;

        for (var i = 0; i < 3; i++)
            Own(Potion());

        Gifts(Potion());
        Meet();

        Rejected(GiftFail, "You cannot carry more than 3 Health consumables.",
            ("ExceptionType", nameof(ConsumableCapacityException)));
    }

    [TestMethod]
    public void Meeting_MixedGiftResults_LogsDistributionSummary()
    {
        First(true); _player.Inventory.Capacity = 2m; Gifts(Sword("Heavy", weight: 3m), Sword("Light")); Meet();
        Check(GiftEnd, Debug, ("GiftedItemCount", 1), ("SkippedItemCount", 1));
    }

    [TestMethod]
    public void Meeting_StarterPack_LogsEligibleCommonRecipeCount()
    {
        Starter();

        Meet();

        Check(Recipes, Trace,
            ("PlayerName", Hero),
            ("RuneRarity", RarityLevel.Common),
            ("RecipeCount", 1));
    }

    [TestMethod]
    public void Meeting_NoCommonRecipes_LogsWarning()
    {
        First();

        Meet();

        var entry = Check(NoRecipes, Warning,
            ("PlayerName", Hero),
            ("RuneRarity", RarityLevel.Common));

        Assert.IsNull(entry.Exception);

        Absent(Award);
        Absent(Validated);
        Absent(Rune);

        Assert.IsFalse(_merchant.HasReceivedStarterPack);
        Assert.IsTrue(_merchant.HasMetMerchant);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
    }
    

    [TestMethod]
    public void Meeting_StarterPack_LogsSelectedRune()
    {
        var data = Starter(); Meet();
        Check(Rune, Trace, ("RuneName", data.Rune.Name), ("RuneId", data.Rune.Id), ("RuneRarity", RarityLevel.Common), ("RuneTier", 1));
    }

    [TestMethod]
    public void Meeting_TraceEnabled_LogsSelectedRecipes()
    {
        var data = Starter(); Meet();
        Check(SelectedRecipes, Trace, ("RecipeCount", 1), ("SelectedRecipes", data.Rune.Name));
    }

    [TestMethod]
    public void Meeting_TraceDisabled_DoesNotLogSelectedRecipes()
    {
        Starter(); _logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(false); Meet();
        Absent(SelectedRecipes); Check(Award, Info);
    }

    [TestMethod]
    public void Meeting_StarterPack_LogsUniqueIngredientCount()
    {
        var data = Starter(); var second = CommonRecipe(32, data.Ingredient);
        _recipes.Setup(r => r.GetAllRecipes()).Returns([data.Recipe, second.Recipe]); Meet();
        Check(Ingredients, Trace, ("IngredientCount", 1)); Assert.AreEqual(1, _player.Inventory.Ingredients.Single().Quantity);
    }

    [TestMethod]
    public void Meeting_ValidStarterPack_LogsQuantityValidation()
    {
        Starter(); Meet(); Check(Validated, Trace, ("RuneQuantity", 1), ("IngredientCount", 1));
    }

    [TestMethod]
    public void Meeting_StarterPack_LogsEachIngredientAward()
    {
        var data = Starter(); var second = CommonRecipe(32);
        _recipes.Setup(r => r.GetAllRecipes()).Returns([data.Recipe, second.Recipe]); Meet();
        var entries = Find(Ingredient); Assert.AreEqual(2, entries.Count);
        foreach (var ingredient in new[] { data.Ingredient, second.Ingredient })
        {
            var entry = entries.Single(e => Equals(e.State["IngredientId"], ingredient.Id));
            Assert.AreEqual(Trace, entry.Level); Assert.AreEqual(ingredient.Name, entry.State["IngredientName"]); Assert.AreEqual(1, entry.State["Quantity"]);
        }
    }

    [TestMethod]
    public void Meeting_StarterPackSuccess_LogsAwardSummary()
    {
        var data = Starter();

        Meet();

        Check(Award, Info,
            ("RuneName", data.Rune.Name),
            ("RuneId", data.Rune.Id),
            ("RuneTier", 1),
            ("RecipeCount", 1),
            ("IngredientCount", 1));

        Check(FirstEnd, Info,
            ("PlayerName", Hero),
            ("MerchantName", "Senmothis"),
            ("HasReceivedStarterPack", true));

        Assert.AreEqual(1, _player.Inventory.Runes.Single().Quantity);
        Assert.IsTrue(_merchant.HasReceivedStarterPack);
        Assert.IsTrue(_merchant.HasMetMerchant);

        Order(
            Start,
            GiftStart,
            Recipes,
            Rune,
            SelectedRecipes,
            Ingredients,
            Validated,
            Ingredient,
            Award,
            GiftCount,
            GiftEnd,
            FirstEnd,
            End);
    }
    
    [TestMethod]
    public void Meeting_StarterPackMixedRarityRecipes_OnlyEvaluatesCommonRecipes()
    {
        First();

        var common = CommonRecipe(31);
        var rare = CommonRecipe(32);
        var uncommon = CommonRecipe(33);

        rare.Rune.Rarity = RarityLevel.Rare;
        uncommon.Rune.Rarity = RarityLevel.Uncommon;

        _recipes.Setup(r => r.GetAllRecipes())
            .Returns([rare.Recipe, common.Recipe, uncommon.Recipe]);

        Meet();

        Check(Recipes, Trace,
            ("PlayerName", Hero),
            ("RuneRarity", RarityLevel.Common),
            ("RecipeCount", 1));

        Check(Rune, Trace,
            ("RuneName", common.Rune.Name),
            ("RuneId", common.Rune.Id),
            ("RuneRarity", RarityLevel.Common),
            ("RuneTier", 1));

        Check(Award, Info,
            ("RuneId", common.Rune.Id),
            ("RecipeCount", 1),
            ("IngredientCount", 1));

        Absent(NoRecipes);

        Assert.IsTrue(_merchant.HasReceivedStarterPack);

        Assert.AreEqual(1, _player.Inventory.Runes.Count);
        Assert.AreEqual(common.Rune.Id, _player.Inventory.Runes.Single().RuneId);

        Assert.AreEqual(1, _player.Inventory.Ingredients.Count);
        Assert.AreEqual(common.Ingredient.Id, _player.Inventory.Ingredients.Single().IngredientId);
    }

    [TestMethod]
    public void Meeting_StarterPackQuantityOverflow_DoesNotLogAwardSuccess()
    {
        OverflowStarter(); Assert.ThrowsException<OverflowException>(Meet);
        Absent(Award); Absent(Validated); Absent(GiftCount);
        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.IsFalse(_floor.Merchant.HasReceivedStarterPack);
    }

    [TestMethod]
    public void Meeting_MerchantMenu_LogsAvailableOptionCount()
    {
        Meet();

        Check(MenuEval, Trace,
            ("PlayerName", Hero),
            ("OptionCount", 4),
            ("CurrentGold", 100m));

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Once());
    }

    [TestMethod]
    public void Meeting_MenuSelection_LogsSelectedOption()
    {
        Meet();

        var entry = Check(MenuChoice, Trace,
            ("PlayerName", Hero),
            ("CurrentGold", 100m));

        AssertMerchantOption(entry, "Exit");
    }

    [TestMethod]
    public void Meeting_MultipleMenuSelections_LogsEachSelection()
    {
        Menu(1, 2);

        Meet();

        var entries = Find(MenuChoice);

        Assert.AreEqual(3, entries.Count);

        AssertMerchantOption(entries[0], "Buy");
        AssertMerchantOption(entries[1], "Sell");
        AssertMerchantOption(entries[2], "Exit");

        Assert.IsTrue(entries.All(e => e.Level == Trace));

        CollectionAssert.AreEqual(
            new[] { 100m, 100m, 100m },
            entries.Select(e => (decimal)e.State["CurrentGold"]!).ToArray());
    }

    [TestMethod]
    public void Meeting_BuyItems_LogsAvailableStock()
    {
        Stock(Sword(), Shield()); Menu(1); Meet(); Check(BuyEval, Trace, ("StockCount", 2), ("CurrentGold", 100m));
    }

    [TestMethod]
    public void Meeting_BuyItemsEmptyStock_LogsUnavailableItems()
    {
        Menu(1); Meet(); Check(BuyEmpty, Debug, ("PlayerName", Hero));
    }

    [TestMethod]
    public void Meeting_PurchaseCancelled_LogsCancellation()
    {
        Stock(Sword()); Menu(1); Select(null); Meet(); Check(BuyCancel, Trace); Absent(BuySuccess);
    }

    [TestMethod]
    public void Meeting_PurchaseSelected_LogsAttempt()
    {
        var item = Purchase(); Meet(); Check(BuyAttempt, Trace, ("ItemName", item.Name), ("ItemId", item.Id), ("GoldBefore", 100m));
    }

    [TestMethod]
    public void Meeting_PurchaseSuccess_LogsGoldSpent()
    {
        var item = Purchase(); Meet();
        Check(BuySuccess, Debug, ("ItemName", item.Name), ("GoldBefore", 100m), ("GoldAfter", _player.AvailableGold()), ("GoldSpent", 100m - _player.AvailableGold()));
        Assert.IsTrue(_player.AvailableGold() < 100m); Assert.IsTrue(_player.Inventory.Items.Contains(item));
    }

    [TestMethod]
    public void Meeting_PurchaseRejected_LogsRejection()
    {
        var item = Purchase(reject: true);

        Meet();

        Rejected(BuyFail, $"You are short by {item.GetBuyPrice():F2} gold.",
            ("ItemId", item.Id));
    }

    [TestMethod]
    public void Meeting_PurchaseSuccess_LogsStockRemoval()
    {
        var item = Purchase(); Meet(); Check(Removed, Trace, ("ItemName", item.Name), ("ItemId", item.Id)); Assert.IsFalse(_floor.Merchant.GetMerchantItems().Contains(item));
    }

    [TestMethod]
    public void Meeting_RestockSuccess_LogsCompletion()
    {
        var item = Purchase(); var replacement = Sword("Replacement");
        _factory.Setup(f => f.TargetedStockRefresh(item, _floor.Level)).Returns(replacement); Meet();
        Check(Restocked, Debug, ("ItemId", item.Id)); Assert.IsTrue(_floor.Merchant.GetMerchantItems().Contains(replacement));
    }

    [TestMethod]
    public void Meeting_RestockFailure_LogsWarning()
    {
        var item = Purchase(); var error = new InvalidOperationException("Restock failed");
        _factory.Setup(f => f.TargetedStockRefresh(item, _floor.Level)).Throws(error); Meet();
        Assert.AreSame(error, Check(RestockFail, Warning, ("ItemId", item.Id)).Exception);
    }

    [TestMethod]
    public void Meeting_PurchaseRejected_DoesNotLogPurchaseSuccess()
    {
        var item = Purchase(reject: true); Meet(); Absent(BuySuccess); Absent(Removed); Absent(Restocked);
        Assert.IsTrue(_floor.Merchant.GetMerchantItems().Contains(item)); _factory.Verify(f => f.TargetedStockRefresh(It.IsAny<Item>(), It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_SellItems_LogsAvailableItems()
    {
        Own(Sword()); Own(Shield()); Menu(2); Meet(); Check(SellEval, Trace, ("AvailableItemCount", 2));
    }

    [TestMethod]
    public void Meeting_NoItemsToSell_LogsUnavailableItems()
    {
        Menu(2); Meet(); Check(SellEmpty, Debug);
    }

    [TestMethod]
    public void Meeting_SaleCancelled_LogsCancellation()
    {
        Own(Sword()); Menu(2); Select(null); Meet(); Check(SellCancel, Trace); Absent(SellSuccess);
    }

    [TestMethod]
    public void Meeting_SaleSelected_LogsAttempt()
    {
        var item = Sale(); Meet(); Check(SellAttempt, Trace, ("ItemId", item.Id), ("HasEquippedRune", false), ("GoldBefore", 100m));
    }

    [TestMethod]
    public void Meeting_SaleSuccess_LogsGoldEarned()
    {
        var item = Sale(); Meet(); Check(SellSuccess, Debug, ("ItemId", item.Id), ("GoldBefore", 100m), ("GoldAfter", _player.AvailableGold()), ("GoldEarned", _player.AvailableGold() - 100m));
        Assert.IsTrue(_player.AvailableGold() > 100m); Assert.IsFalse(_player.Inventory.Items.Contains(item));
    }

    [TestMethod]
    public void Meeting_RunedItemSold_LogsRuneDetails()
    {
        var item = Sale(runed: true); var rune = item.EquippedRune!.InventoryRune; var name = rune.Rune.Name; var tier = rune.Tier; Meet();
        Check(RuneSold, Debug, ("RuneName", name), ("RuneTier", tier), ("ItemId", item.Id));
        Assert.IsNull(item.EquippedRune);
        Assert.AreEqual(0, rune.Quantity);
        Assert.AreEqual(0, rune.EquippedRunes.Count);
        Order(
            SellEval,
            TransactionConfirmation,
            SellAttempt,
            SellSuccess,
            RuneSold,
            End);
    }

    [TestMethod]
    public void Meeting_SaleInvalidOperation_LogsRejection()
    {
        var item = Sale(equipped: true);

        Meet();

        Rejected(SellFail, "Cannot sell an equipped item.", ("ItemId", item.Id));
    }

    [TestMethod]
    public void Meeting_SaleItemNotFound_LogsWarning()
    {
        Own(Sword()); var missing = Sword("Missing"); Select(missing); Menu(2); Meet(); Caught<ItemNotFoundException>(SellMissing, Warning, ("ItemName", missing.Name));
    }

    [TestMethod]
    public void Meeting_SaleRejected_DoesNotLogSuccess()
    {
        Sale(equipped: true); Meet(); Absent(SellSuccess); Assert.AreEqual(100m, _player.AvailableGold());
    }

    [TestMethod]
    public void Meeting_PurifyItems_LogsCursedItemCount()
    {
        Purification(); Select(null); Meet(); Check(PurifyEval, Trace, ("CursedItemCount", 1));
    }

    [TestMethod]
    public void Meeting_NoCursedItems_LogsUnavailableItems()
    {
        Purification(); StaleServiceMenu(); Meet(); Check(PurifyEmpty, Debug);
    }

    [TestMethod]
    public void Meeting_PurificationCancelled_LogsCancellation()
    {
        Purification(); Select(null); Meet(); Check(PurifyCancel, Trace); Absent(PurifySuccess);
    }

    [TestMethod]
    public void Meeting_PurificationSelected_LogsAttempt()
    {
        var item = Purification(); Meet(); Check(PurifyAttempt, Trace, ("ItemId", item.Id));
    }

    [TestMethod]
    public void Meeting_PurificationSuccess_LogsCurseAndGoldChanges()
    {
        var item = Purification(); Meet(); Check(PurifySuccess, Debug, ("ItemId", item.Id), ("WasCursed", true), ("IsCursed", false), ("GoldSpent", 100m - _player.AvailableGold())); Assert.IsFalse(item.IsCursed()); Assert.IsTrue(_player.AvailableGold() < 100m);
    }

    [TestMethod]
    public void Meeting_PurificationRejected_LogsRejection()
    {
        var item = Purification(reject: true);

        Meet();

        Rejected(PurifyFail, $"You are short by {item.GetPurificationPrice()} gold.",
            ("ItemId", item.Id));

        Absent(PurifySuccess);
    }

    [TestMethod]
    public void Meeting_ReforgeArmor_LogsAvailableItems()
    {
        Reforge(); Select(null); Meet(); Check(ReforgeEval, Trace, ("AvailableItemCount", 1));
    }

    [TestMethod]
    public void Meeting_NoArmorToReforge_LogsUnavailableItems()
    {
        Reforge(); StaleServiceMenu(); Meet(); Check(ReforgeEmpty, Debug);
    }

    [TestMethod]
    public void Meeting_ReforgeCancelled_LogsCancellation()
    {
        Reforge(); Select(null); Meet(); Check(ReforgeCancel, Trace); Absent(ReforgeSuccess);
    }

    [TestMethod]
    public void Meeting_ReforgeSelected_LogsAttempt()
    {
        var item = Reforge(); var defense = item.DefensePower; var resistance = item.Resistance; Meet(); Check(ReforgeAttempt, Trace, ("ItemId", item.Id), ("DefenseBefore", defense), ("ResistanceBefore", resistance));
    }

    [TestMethod]
    public void Meeting_ReforgeSuccess_LogsStatAndGoldChanges()
    {
        var item = Reforge(); var defense = item.DefensePower; var resistance = item.Resistance; Meet();
        Check(ReforgeSuccess, Debug, ("DefenseBefore", defense), ("DefenseAfter", item.DefensePower), ("ResistanceBefore", resistance), ("ResistanceAfter", item.Resistance), ("GoldSpent", 100m - _player.AvailableGold()));
        Assert.AreEqual(defense + resistance, item.DefensePower + item.Resistance); Assert.AreNotEqual(defense, item.DefensePower); Assert.IsTrue(_player.AvailableGold() < 100m);
    }

    [TestMethod]
    public void Meeting_ReforgeRejected_LogsRejection()
    {
        var item = Reforge(reject: true);

        Meet();

        Rejected(ReforgeFail, $"You are short by {item.GetReforgePrice()} gold.",
            ("ItemId", item.Id));

        Absent(ReforgeSuccess);
    }

    [TestMethod]
    public void Meeting_EnchantItems_LogsAvailableItems()
    {
        Enchant(Sword(level: 4), 3); Select(null); Meet(); Check(EnchantEval, Trace, ("AvailableItemCount", 1), ("PlayerLevel", 5));
    }

    [TestMethod]
    public void Meeting_NoEnchantableItems_LogsUnavailableItems()
    {
        Enchant(Sword(level: 4), 3); StaleServiceMenu(); Meet(); Check(EnchantEmpty, Debug);
    }

    [TestMethod]
    public void Meeting_EnchantCancelled_LogsCancellation()
    {
        Enchant(Sword(level: 4), 3); Select(null); Meet(); Check(EnchantCancel, Trace); Absent(WeaponEnchant);
    }

    [TestMethod]
    public void Meeting_EnchantSelected_LogsAttempt()
    {
        var item = Enchant(Sword(level: 4), 3); Meet(); Check(EnchantAttempt, Trace, ("ItemId", item.Id), ("RequiredLevel", 4));
    }

    [TestMethod]
    public void Meeting_WeaponEnchanted_LogsLevelAttackAndGoldChanges()
    {
        var item = Enchant(Sword(level: 4), 3); var attack = item.AttackPower; Meet();
        Check(WeaponEnchant, Debug, ("LevelBefore", 4), ("LevelAfter", 5), ("AttackBefore", attack), ("AttackAfter", item.AttackPower), ("GoldSpent", 100m - _player.AvailableGold()));
        Assert.AreEqual(5, item.RequiredLevel); Assert.IsTrue(item.AttackPower > attack); Assert.IsTrue(_player.AvailableGold() < 100m);
    }

    [TestMethod]
    public void Meeting_ArmorEnchanted_LogsLevelDefenseResistanceAndGoldChanges()
    {
        var item = Enchant(Shield(level: 4), 4); var defense = item.DefensePower; var resistance = item.Resistance; Meet();
        Check(ArmorEnchant, Debug, ("LevelBefore", 4), ("LevelAfter", 5), ("DefenseBefore", defense), ("DefenseAfter", item.DefensePower), ("ResistanceBefore", resistance), ("ResistanceAfter", item.Resistance), ("GoldSpent", 100m - _player.AvailableGold()));
        Assert.AreEqual(5, item.RequiredLevel); Assert.IsTrue(item.DefensePower > defense); Assert.IsTrue(item.Resistance > resistance);
    }

    [TestMethod]
    public void Meeting_EnchantRejected_LogsRejection()
    {
        var item = Enchant(Sword(level: 4), 3, reject: true);

        Meet();

        Rejected(EnchantFail, $"You are short by {item.GetEnchantmentPrice()} gold.",
            ("ItemId", item.Id));

        Absent(WeaponEnchant);
    }

    [TestMethod]
    public void Meeting_RefreshStock_LogsPriceEvaluation()
    {
        Menu(-1); Meet(); Check(RefreshEval, Trace, ("RefreshPrice", 15), ("AvailableGold", 100m));
    }

    [TestMethod]
    public void Meeting_RefreshStockInsufficientGold_LogsRejection()
    {
        _player.Inventory.Gold = 14.99m;
        Menu(-1);

        Meet();

        Check(RefreshEval, Trace,
            ("RefreshPrice", 15),
            ("AvailableGold", 14.99m));

        Check(RefreshReject, Debug,
            ("RefreshPrice", 15m),
            ("AvailableGold", 14.99m));

        Check(End, Debug, ("CurrentGold", 14.99m));

        Absent(Payment);
        Absent(Refund);
        Absent(RefreshSuccess);
        Absent(RefreshCancelled);

        Assert.AreEqual(14.99m, _player.AvailableGold());
        Assert.AreEqual(15, _floor.Merchant.StockRefreshPrice(_floor.Level));

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never());

        _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()), Times.Never());

        Order(RefreshEval, RefreshReject, End);
    }

    [TestMethod]
    public void Meeting_RefreshStockPayment_LogsGoldCollected()
    {
        Menu(-1); Meet(); Check(Payment, Trace, ("GoldPaid", 15), ("CurrentGold", 85m));
    }

    [TestMethod]
    public void Meeting_RefreshStockSuccess_LogsGoldAndNextPrice()
    {
        Menu(-1); Meet(); Check(RefreshSuccess, Debug, ("GoldSpent", 15m), ("GoldBefore", 100m), ("GoldAfter", 85m), ("NextRefreshPrice", 30)); Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));
    }

    [TestMethod]
    public void Meeting_RefreshStockFailure_LogsRefund()
    {
        RefreshFailure(); Assert.ThrowsException<InvalidOperationException>(Meet); Check(Refund, Debug, ("GoldRefunded", 15), ("CurrentGold", 100m)); Assert.AreEqual(100m, _player.AvailableGold()); Assert.AreEqual(15, _floor.Merchant.StockRefreshPrice(_floor.Level));
    }

    [TestMethod]
    public void Meeting_RefreshStockFailure_PropagatesOriginalException()
    {
        var error = RefreshFailure(); Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(Meet));
    }

    [TestMethod]
    public void Meeting_RefreshStockFailure_DoesNotLogSuccess()
    {
        RefreshFailure(); Assert.ThrowsException<InvalidOperationException>(Meet); Absent(RefreshSuccess); Absent(End);
    }

    [TestMethod]
    public void Meeting_PurchaseSuccess_LogsEventsInExecutionOrder()
    {
        Purchase();

        Meet();

        Order(
            BuyEval,
            TransactionConfirmation,
            BuyAttempt,
            BuySuccess,
            Removed,
            Restocked,
            End);
    }

    [TestMethod]
    public void Meeting_RestockFailure_PreservesPurchaseSuccessLog()
    {
        var item = Purchase(restockFailure: true); Meet(); Check(BuySuccess, Debug); Check(RestockFail, Warning); Absent(Restocked); Order(BuySuccess, RestockFail, End); Assert.IsTrue(_player.Inventory.Items.Contains(item));
    }

    [TestMethod]
    public void Meeting_SaleRejected_DoesNotLogRuneSale()
    {
        var item = Sale(runed: true, equipped: true); Meet(); Absent(RuneSold); Absent(SellSuccess); Assert.IsNotNull(item.EquippedRune);
    }

    [TestMethod]
    public void Meeting_StarterPackFailure_DoesNotLogFirstMeetingCompletion()
    {
        OverflowStarter(); Assert.ThrowsException<OverflowException>(Meet); Absent(FirstEnd); Absent(End); Assert.IsFalse(_floor.Merchant.HasMetMerchant);
    }

    [TestMethod]
    public void Meeting_RefreshStockPaymentFailure_DoesNotLogRefund()
    {
        // Invalid floor level deliberately produces a nonpositive refresh price.
        _floor = new Floor(_random.Object, _merchant) { Level = -3 }; Menu(-1);
        Assert.ThrowsException<ArgumentOutOfRangeException>(Meet); Absent(Payment); Absent(Refund); Absent(RefreshSuccess);
        _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_RefreshStockSuccess_DoesNotLogRefund()
    {
        Menu(-1); Meet(); Check(RefreshSuccess, Debug); Absent(Refund);
        Order(RefreshEval, Payment, RefreshSuccess, End);
    }

    [TestMethod]
    public void Meeting_StarterPackRuneQuantityOverflow_DoesNotLogValidationOrAward()
    {
        var data = Starter();
        _player.AddRune(data.Rune, 1);
        _player.Inventory.Runes.Single().Quantity = int.MaxValue;

        Assert.ThrowsException<OverflowException>(Meet);

        Check(Rune, Trace, ("RuneId", data.Rune.Id));
        Absent(Validated);
        Absent(Award);
        Absent(FirstEnd);
        Absent(End);
        Assert.IsFalse(_floor.Merchant.HasMetMerchant);
        Assert.IsFalse(_floor.Merchant.HasReceivedStarterPack);
    }

    [TestMethod]
    public void Meeting_StarterPackNoCommonRecipes_LogsWarningAndCompletedFirstVisit()
    {
        First();

        var data = CommonRecipe();
        data.Rune.Rarity = RarityLevel.Rare;

        _recipes.Setup(r => r.GetAllRecipes()).Returns([data.Recipe]);

        Meet();

        Check(Recipes, Trace,
            ("PlayerName", Hero),
            ("RuneRarity", RarityLevel.Common),
            ("RecipeCount", 0));

        Check(NoRecipes, Warning,
            ("PlayerName", Hero),
            ("RuneRarity", RarityLevel.Common));

        Check(FirstEnd, Info,
            ("PlayerName", Hero),
            ("MerchantName", "Senmothis"),
            ("HasReceivedStarterPack", false));

        Absent(Award);
        Absent(Validated);
        Absent(Rune);
        Absent(SelectedRecipes);

        Assert.IsTrue(_merchant.HasMetMerchant);
        Assert.IsFalse(_merchant.HasReceivedStarterPack);

        Assert.AreEqual(0, _player.Inventory.Runes.Count);
        Assert.AreEqual(0, _player.Inventory.Ingredients.Count);

        Order(
            Start,
            GiftStart,
            Recipes,
            NoRecipes,
            GiftCount,
            GiftEnd,
            FirstEnd,
            End);
    }

    [TestMethod]
    public void Meeting_PurchaseNoRestockCandidate_LogsCompletedAttemptWithoutWarning()
    {
        var item = Purchase();
        _factory.Setup(f => f.TargetedStockRefresh(item, _floor.Level)).Returns((Item?)null);

        Meet();

        Check(BuySuccess, Debug, ("GoldSpent", 20m), ("GoldAfter", 80m));
        Check(Restocked, Debug, ("ItemId", item.Id));
        Absent(RestockFail);
        Assert.AreEqual(0, _floor.Merchant.GetMerchantItems().Count);
        Assert.AreEqual(15, _floor.Merchant.StockRefreshPrice(_floor.Level));
        Order(
            TransactionConfirmation,
            BuyAttempt,
            BuySuccess,
            Removed,
            Restocked,
            End);
    }

    [TestMethod]
    public void Meeting_EnchantRandomFailure_LogsRejectionAndReducedGoldWithoutSuccess()
    {
        var item = Enchant(Sword(level: 4), 3);
        _random.Setup(r => r.NextDouble()).Returns(0d);

        Meet();

        Rejected(EnchantFail, "Enchantment attempt failed.", ("ItemId", item.Id));
        Check(End, Debug, ("CurrentGold", 80m));

        Absent(WeaponEnchant);

        Assert.AreEqual(4, item.RequiredLevel);
        Assert.AreEqual(10, item.AttackPower);

        Order(
            TransactionConfirmation,
            EnchantAttempt,
            EnchantFail,
            End);
    }

    [TestMethod]
    public void Meeting_ReforgeRandomFailure_LogsRejectionAndReducedGoldWithoutSuccess()
    {
        var armor = Reforge();
        _random.Setup(r => r.NextDouble()).Returns(0d);

        Meet();

        Rejected(ReforgeFail, "Reforge attempt failed.", ("ItemId", armor.Id));
        Check(End, Debug, ("CurrentGold", 93.40m));

        Absent(ReforgeSuccess);

        Assert.AreEqual(5, armor.DefensePower);
        Assert.AreEqual(3, armor.Resistance);

        Order(
            TransactionConfirmation,
            ReforgeAttempt,
            ReforgeFail,
            End);
    }

    [TestMethod]
    public void Meeting_RefreshStockRepeated_LogsActualPaymentAndNextPriceEachTime()
    {
        _player.Inventory.Gold = 100.75m;
        Menu(-1, -1);

        Meet();

        var payments = Find(Payment);
        Assert.AreEqual(2, payments.Count);
        CollectionAssert.AreEqual(new[] { 15, 30 }, payments.Select(e => (int)e.State["GoldPaid"]!).ToArray());
        CollectionAssert.AreEqual(new[] { 85.75m, 55.75m }, payments.Select(e => (decimal)e.State["CurrentGold"]!).ToArray());
        var successes = Find(RefreshSuccess);
        Assert.AreEqual(2, successes.Count);
        CollectionAssert.AreEqual(new[] { 30, 60 }, successes.Select(e => (int)e.State["NextRefreshPrice"]!).ToArray());
        CollectionAssert.AreEqual(new[] { 15m, 30m }, successes.Select(e => (decimal)e.State["GoldSpent"]!).ToArray());
        Assert.IsTrue(payments.All(e => e.Level == Trace));
        Assert.IsTrue(successes.All(e => e.Level == Debug));
        Check(End, Debug, ("CurrentGold", 55.75m));
        Absent(Refund);
    }
private (
    Item Item,
    decimal Price,
    string Prompt,
    string Attempt,
    string Success,
    string Failure) PrepareTransaction(string option)
{
    switch (option)
    {
        case "Buy":
        {
            var item = Purchase();
            var price = item.GetBuyPrice();

            return (item, price,
                $"purchasing {item.Name} for {price:F2} gold",
                BuyAttempt, BuySuccess, BuyFail);
        }

        case "Sell":
        {
            var item = Sale();
            var price = item.GetSellPrice();

            return (item, price,
                $"selling {item.Name} for {price:F2} gold",
                SellAttempt, SellSuccess, SellFail);
        }

        case "Purify":
        {
            var item = Purification();
            var price = item.GetPurificationPrice();

            return (item, price,
                $"purifying {item.Name} for {price:F2} gold",
                PurifyAttempt, PurifySuccess, PurifyFail);
        }

        case "Reforge":
        {
            var item = Reforge();
            var price = item.GetReforgePrice();

            return (item, price,
                $"reforging {item.Name} for {price:F2} gold",
                ReforgeAttempt, ReforgeSuccess, ReforgeFail);
        }

        case "Enchant":
        {
            var item = Enchant(Sword(level: 4), 3);
            var price = item.GetEnchantmentPrice();

            return (item, price,
                $"enchanting {item.Name} for {price:F2} gold",
                EnchantAttempt, WeaponEnchant, EnchantFail);
        }

        default:
            throw new ArgumentOutOfRangeException(nameof(option));
    }
}

private static decimal GetTransactionPrice(Item item, string option)
{
    return option switch
    {
        "Buy" => item.GetBuyPrice(),
        "Sell" => item.GetSellPrice(),
        "Purify" => ((Weapon)item).GetPurificationPrice(),
        "Reforge" => ((Armor)item).GetReforgePrice(),
        "Enchant" => ((Weapon)item).GetEnchantmentPrice(),
        _ => throw new ArgumentOutOfRangeException(nameof(option))
    };
}

private void AssertNoSuccessfulTransaction()
{
    Absent(BuySuccess);
    Absent(SellSuccess);
    Absent(PurifySuccess);
    Absent(ReforgeSuccess);
    Absent(WeaponEnchant);
    Absent(ArmorEnchant);
    Absent(Removed);
    Absent(Restocked);
    Absent(RuneSold);
}

#region Transaction Confirmation Logging

[DataTestMethod]
[DataRow("Buy")]
[DataRow("Sell")]
[DataRow("Purify")]
[DataRow("Reforge")]
[DataRow("Enchant")]
public void Meeting_TransactionConfirmed_LogsConfirmationBeforeAttemptAndSuccess(
    string option)
{
    var transaction = PrepareTransaction(option);

    Meet();

    var entry = Check(TransactionConfirmation, Trace,
        ("PlayerName", Hero),
        ("ItemName", transaction.Item.Name),
        ("ItemId", transaction.Item.Id),
        ("Price", transaction.Price),
        ("IsConfirmed", true));

    AssertMerchantOption(entry, option);
    Assert.IsNull(entry.Exception);

    Check(transaction.Attempt, Trace);
    Check(transaction.Success, Debug);

    Absent(transaction.Failure);

    Order(
        Start,
        TransactionConfirmation,
        transaction.Attempt,
        transaction.Success,
        End);

    _input.Verify(i => i.ConfirmAction(transaction.Prompt),
        Times.Once());
}

[DataTestMethod]
[DataRow("Buy")]
[DataRow("Sell")]
[DataRow("Purify")]
[DataRow("Reforge")]
[DataRow("Enchant")]
public void Meeting_TransactionDeclined_LogsConfirmationWithoutAttemptOrSuccess(
    string option)
{
    var transaction = PrepareTransaction(option);

    _input.Setup(i => i.ConfirmAction(transaction.Prompt))
        .Returns(false);

    Meet();

    var entry = Check(TransactionConfirmation, Trace,
        ("PlayerName", Hero),
        ("ItemName", transaction.Item.Name),
        ("ItemId", transaction.Item.Id),
        ("Price", transaction.Price),
        ("IsConfirmed", false));

    AssertMerchantOption(entry, option);
    Assert.IsNull(entry.Exception);

    Absent(transaction.Attempt);
    Absent(transaction.Success);
    Absent(transaction.Failure);

    AssertNoSuccessfulTransaction();

    Assert.AreEqual(100m, _player.AvailableGold());

    Check(End, Debug, ("CurrentGold", 100m));

    Assert.IsFalse(Logs().Any(e =>
        e.Level is LogLevel.Warning or LogLevel.Error or LogLevel.Critical));

    Order(Start, TransactionConfirmation, End);

    _input.Verify(i => i.ConfirmAction(transaction.Prompt),
        Times.Once());
}

[DataTestMethod]
[DataRow("Buy")]
[DataRow("Sell")]
[DataRow("Purify")]
[DataRow("Reforge")]
[DataRow("Enchant")]
public void Meeting_TransactionSelectionCancelled_DoesNotLogConfirmationOrAttempt(
    string option)
{
    var transaction = PrepareTransaction(option);

    Select(null);

    Meet();

    var cancellation = option switch
    {
        "Buy" => BuyCancel,
        "Sell" => SellCancel,
        "Purify" => PurifyCancel,
        "Reforge" => ReforgeCancel,
        "Enchant" => EnchantCancel,
        _ => throw new ArgumentOutOfRangeException(nameof(option))
    };

    Check(cancellation, Trace, ("PlayerName", Hero));

    Absent(TransactionConfirmation);
    Absent(transaction.Attempt);
    Absent(transaction.Success);
    Absent(transaction.Failure);

    AssertNoSuccessfulTransaction();

    Assert.AreEqual(100m, _player.AvailableGold());

    _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
        Times.Never());

    Order(Start, cancellation, End);
}

[DataTestMethod]
[DataRow("Buy")]
[DataRow("Sell")]
[DataRow("Purify")]
[DataRow("Reforge")]
[DataRow("Enchant")]
public void Meeting_TransactionConfirmationThrows_DoesNotLogConfirmationResultOrCompletion(
    string option)
{
    var transaction = PrepareTransaction(option);

    var error = new InvalidOperationException("Confirmation failed.");

    _input.Setup(i => i.ConfirmAction(transaction.Prompt))
        .Throws(error);

    Assert.AreSame(error,
        Assert.ThrowsException<InvalidOperationException>(Meet));

    Check(Start, Debug);

    Absent(TransactionConfirmation);
    Absent(transaction.Attempt);
    Absent(transaction.Success);
    Absent(transaction.Failure);
    Absent(End);

    AssertNoSuccessfulTransaction();

    Assert.AreEqual(100m, _player.AvailableGold());
}

[TestMethod]
public void Meeting_ArmorEnchantmentConfirmed_LogsActualPriceAndSuccessfulTransaction()
{
    var armor = Enchant(Shield(level: 4), 4);
    var price = armor.GetEnchantmentPrice();

    Meet();

    var entry = Check(TransactionConfirmation, Trace,
        ("PlayerName", Hero),
        ("ItemName", armor.Name),
        ("ItemId", armor.Id),
        ("Price", price),
        ("IsConfirmed", true));

    AssertMerchantOption(entry, "Enchant");

    Check(ArmorEnchant, Debug,
        ("LevelBefore", 4),
        ("LevelAfter", 5));

    Absent(WeaponEnchant);

    Order(
        TransactionConfirmation,
        EnchantAttempt,
        ArmorEnchant,
        End);
}

[TestMethod]
public void Meeting_PurchaseConfirmationDeclinedThenRetried_LogsTwoConfirmationsAndOnePurchase()
{
    var item = Purchase();
    var price = item.GetBuyPrice();

    Menu(1, 1);

    var confirmations = 0;

    _input.Setup(i => i.ConfirmAction(
            $"purchasing {item.Name} for {price:F2} gold"))
        .Returns(() =>
        {
            Assert.AreEqual(100m, _player.AvailableGold());

            Absent(BuySuccess);
            Absent(Removed);
            Absent(Restocked);

            return ++confirmations == 2;
        });

    Meet();

    Assert.AreEqual(2, confirmations);

    var entries = Find(TransactionConfirmation);

    Assert.AreEqual(2, entries.Count);

    CollectionAssert.AreEqual(
        new[] { false, true },
        entries.Select(e => (bool)e.State["IsConfirmed"]!).ToArray());

    foreach (var entry in entries)
    {
        Assert.AreEqual(Trace, entry.Level);

        AssertMerchantOption(entry, "Buy");

        Assert.AreEqual(item.Id, entry.State["ItemId"]);
        Assert.AreEqual(price, entry.State["Price"]);

        Assert.IsNull(entry.Exception);
    }

    Check(BuyAttempt, Trace);
    Check(BuySuccess, Debug);
    Check(Removed, Trace);
    Check(Restocked, Debug);

    Assert.AreEqual(100m - price, _player.AvailableGold());

    _factory.Verify(f => f.TargetedStockRefresh(item, _floor.Level),
        Times.Once());

    Order(
        TransactionConfirmation,
        TransactionConfirmation,
        BuyAttempt,
        BuySuccess,
        Removed,
        Restocked,
        End);
}

#endregion


#region Stale Transaction Logging

[DataTestMethod]
[DataRow("Buy")]
[DataRow("Purify")]
[DataRow("Reforge")]
[DataRow("Enchant")]
public void Meeting_StaleItemSelection_LogsRejectionWithoutConfirmation(
    string option)
{
    var transaction = PrepareTransaction(option);

    Item staleItem = option == "Reforge"
        ? Shield()
        : Sword("Unavailable Item", level: 4);

    if (option == "Purify")
        ((Weapon)staleItem).Curse();

    Select(staleItem);

    Meet();

    var entry = Check(StaleItemSelection, Debug,
        ("PlayerName", Hero),
        ("ItemName", staleItem.Name),
        ("ItemId", staleItem.Id));

    AssertMerchantOption(entry, option);
    Assert.IsNull(entry.Exception);

    Absent(TransactionConfirmation);
    Absent(transaction.Attempt);
    Absent(transaction.Success);
    Absent(transaction.Failure);

    AssertNoSuccessfulTransaction();

    Assert.AreEqual(100m, _player.AvailableGold());

    _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
        Times.Never());

    Order(Start, StaleItemSelection, End);
}

[DataTestMethod]
[DataRow("Buy")]
[DataRow("Purify")]
[DataRow("Reforge")]
[DataRow("Enchant")]
public void Meeting_ItemBecomesUnavailableDuringConfirmation_LogsStaleSelectionWithoutAttempt(
    string option)
{
    var transaction = PrepareTransaction(option);

    _input.Setup(i => i.ConfirmAction(transaction.Prompt))
        .Returns(() =>
        {
            if (option == "Buy")
                _floor.Merchant.RemoveMerchantItem(transaction.Item);
            else
                _player.Inventory.RemoveItem(transaction.Item);

            return true;
        });

    Meet();

    var confirmation = Check(TransactionConfirmation, Trace,
        ("PlayerName", Hero),
        ("ItemName", transaction.Item.Name),
        ("ItemId", transaction.Item.Id),
        ("Price", transaction.Price),
        ("IsConfirmed", true));

    AssertMerchantOption(confirmation, option);

    var stale = Check(StaleItemSelection, Debug,
        ("PlayerName", Hero),
        ("ItemName", transaction.Item.Name),
        ("ItemId", transaction.Item.Id));

    AssertMerchantOption(stale, option);
    Assert.IsNull(stale.Exception);

    Absent(transaction.Attempt);
    Absent(transaction.Success);
    Absent(transaction.Failure);

    AssertNoSuccessfulTransaction();

    Assert.AreEqual(100m, _player.AvailableGold());

    Order(
        TransactionConfirmation,
        StaleItemSelection,
        End);
}

[TestMethod]
public void Meeting_SaleStaleSelection_PreservesMissingItemWarningWithoutConfirmation()
{
    Own(Sword());

    var missing = Sword("Missing Sword");

    Select(missing);
    Menu(2);

    Meet();

    Caught<ItemNotFoundException>(SellMissing, Warning,
        ("PlayerName", Hero),
        ("ItemName", missing.Name),
        ("ItemId", missing.Id));

    Absent(TransactionConfirmation);
    Absent(SellAttempt);
    Absent(SellSuccess);
    Absent(RuneSold);

    _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
        Times.Never());

    Assert.AreEqual(100m, _player.AvailableGold());

    Order(Start, SellMissing, End);
}

[TestMethod]
public void Meeting_SaleItemRemovedDuringConfirmation_LogsMissingItemWarningWithoutSuccess()
{
    var item = Sale();

    var price = item.GetSellPrice();

    _input.Setup(i => i.ConfirmAction(
            $"selling {item.Name} for {price:F2} gold"))
        .Returns(() =>
        {
            _player.Inventory.RemoveItem(item);

            return true;
        });

    Meet();

    var confirmation = Check(TransactionConfirmation, Trace,
        ("ItemName", item.Name),
        ("ItemId", item.Id),
        ("Price", price),
        ("IsConfirmed", true));

    AssertMerchantOption(confirmation, "Sell");

    Caught<ItemNotFoundException>(SellMissing, Warning,
        ("ItemName", item.Name),
        ("ItemId", item.Id));

    Absent(SellAttempt);
    Absent(SellSuccess);
    Absent(RuneSold);

    Assert.AreEqual(100m, _player.AvailableGold());

    Order(
        TransactionConfirmation,
        SellMissing,
        End);
}

[DataTestMethod]
[DataRow("Buy")]
[DataRow("Sell")]
[DataRow("Purify")]
[DataRow("Reforge")]
[DataRow("Enchant")]
public void Meeting_TransactionPriceChangesDuringConfirmation_LogsOriginalAndCurrentPrice(
    string option)
{
    var transaction = PrepareTransaction(option);

    _input.Setup(i => i.ConfirmAction(transaction.Prompt))
        .Returns(() =>
        {
            transaction.Item.Value *= 2m;

            return true;
        });

    Meet();

    var currentPrice = GetTransactionPrice(transaction.Item, option);

    Assert.AreNotEqual(transaction.Price, currentPrice);

    var confirmation = Check(TransactionConfirmation, Trace,
        ("PlayerName", Hero),
        ("ItemName", transaction.Item.Name),
        ("Price", transaction.Price),
        ("IsConfirmed", true));

    AssertMerchantOption(confirmation, option);

    var changed = Check(TransactionPriceChanged, Debug,
        ("PlayerName", Hero),
        ("ItemName", transaction.Item.Name),
        ("PreviousPrice", transaction.Price),
        ("CurrentPrice", currentPrice));

    AssertMerchantOption(changed, option);
    Assert.IsNull(changed.Exception);

    Absent(transaction.Attempt);
    Absent(transaction.Success);
    Absent(transaction.Failure);

    AssertNoSuccessfulTransaction();

    Assert.AreEqual(100m, _player.AvailableGold());

    Assert.IsFalse(Logs().Any(e =>
        e.Level is LogLevel.Warning or LogLevel.Error or LogLevel.Critical));

    Order(
        TransactionConfirmation,
        TransactionPriceChanged,
        End);
}

[TestMethod]
public void Meeting_EnchantItemBecomesIneligibleDuringConfirmation_LogsStaleSelection()
{
    var item = Enchant(Sword(level: 4), 3);
    var price = item.GetEnchantmentPrice();

    _input.Setup(i => i.ConfirmAction(
            $"enchanting {item.Name} for {price:F2} gold"))
        .Returns(() =>
        {
            item.RequiredLevel = _player.Level;

            return true;
        });

    Meet();

    Check(TransactionConfirmation, Trace,
        ("IsConfirmed", true));

    var stale = Check(StaleItemSelection, Debug,
        ("ItemName", item.Name),
        ("ItemId", item.Id));

    AssertMerchantOption(stale, "Enchant");

    Absent(EnchantAttempt);
    Absent(WeaponEnchant);
    Absent(ArmorEnchant);
    Absent(EnchantFail);

    Assert.AreEqual(100m, _player.AvailableGold());
    Assert.AreEqual(10, item.AttackPower);

    Order(
        TransactionConfirmation,
        StaleItemSelection,
        End);
}

#endregion

#region Refresh Confirmation Logging

[TestMethod]
public void Meeting_RefreshStockConfirmationDeclined_LogsCancellationWithoutPayment()
{
    Menu(-1);

    _input.Setup(i => i.ConfirmAction(
            $"refreshing merchant stock for {15m:F2} gold"))
        .Returns(false);

    Meet();

    Check(RefreshEval, Trace,
        ("PlayerName", Hero),
        ("RefreshPrice", 15),
        ("AvailableGold", 100m));

    var entry = Check(RefreshCancelled, Trace,
        ("PlayerName", Hero),
        ("RefreshPrice", 15));

    Assert.IsNull(entry.Exception);

    Absent(Payment);
    Absent(Refund);
    Absent(RefreshSuccess);
    Absent(RefreshReject);

    Check(End, Debug, ("CurrentGold", 100m));

    Assert.AreEqual(100m, _player.AvailableGold());
    Assert.AreEqual(15, _floor.Merchant.StockRefreshPrice(_floor.Level));

    _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()),
        Times.Never());

    Order(RefreshEval, RefreshCancelled, End);
}

[TestMethod]
public void Meeting_RefreshStockConfirmationRequested_LogsEvaluationBeforePayment()
{
    Menu(-1);

    _input.Setup(i => i.ConfirmAction(
            $"refreshing merchant stock for {15m:F2} gold"))
        .Returns(() =>
        {
            Check(RefreshEval, Trace,
                ("RefreshPrice", 15),
                ("AvailableGold", 100m));

            Absent(Payment);
            Absent(Refund);
            Absent(RefreshSuccess);

            Assert.AreEqual(100m, _player.AvailableGold());

            return true;
        });

    Meet();

    Check(Payment, Trace,
        ("GoldPaid", 15),
        ("CurrentGold", 85m));

    Check(RefreshSuccess, Debug,
        ("GoldSpent", 15m),
        ("NextRefreshPrice", 30));

    Absent(RefreshCancelled);
    Absent(Refund);

    Order(RefreshEval, Payment, RefreshSuccess, End);
}

[TestMethod]
public void Meeting_RefreshStockConfirmationDeclinedThenRetried_LogsOnePaymentAndSuccess()
{
    Menu(-1, -1);

    _input.SetupSequence(i => i.ConfirmAction(
            $"refreshing merchant stock for {15m:F2} gold"))
        .Returns(false)
        .Returns(true);

    Meet();

    var evaluations = Find(RefreshEval);

    Assert.AreEqual(2, evaluations.Count);

    foreach (var evaluation in evaluations)
    {
        Assert.AreEqual(Trace, evaluation.Level);
        Assert.AreEqual(15, evaluation.State["RefreshPrice"]);
        Assert.AreEqual(100m, evaluation.State["AvailableGold"]);
    }

    Check(RefreshCancelled, Trace, ("RefreshPrice", 15));

    Check(Payment, Trace,
        ("GoldPaid", 15),
        ("CurrentGold", 85m));

    Check(RefreshSuccess, Debug,
        ("GoldSpent", 15m),
        ("NextRefreshPrice", 30));

    Absent(Refund);

    Assert.AreEqual(85m, _player.AvailableGold());

    _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
        Times.Once());

    Order(
        RefreshEval,
        RefreshCancelled,
        RefreshEval,
        Payment,
        RefreshSuccess,
        End);
}

[TestMethod]
public void Meeting_RefreshStockGoldBecomesInsufficient_LogsRejectionWithoutPayment()
{
    Menu(-1);

    var prompt = $"refreshing merchant stock for {15m:F2} gold";

    _input.Setup(i => i.ConfirmAction(prompt))
        .Returns(() =>
        {
            Assert.AreEqual(100m, _player.AvailableGold());

            Absent(Payment);
            Absent(RefreshSuccess);

            _player.Inventory.Gold = 14.99m;

            return true;
        });

    Meet();

    Check(RefreshEval, Trace,
        ("RefreshPrice", 15),
        ("AvailableGold", 100m));

    Check(RefreshReject, Debug,
        ("RefreshPrice", 15m),
        ("AvailableGold", 14.99m));

    Check(End, Debug, ("CurrentGold", 14.99m));

    Absent(Payment);
    Absent(Refund);
    Absent(RefreshSuccess);
    Absent(RefreshCancelled);

    Assert.AreEqual(14.99m, _player.AvailableGold());
    Assert.AreEqual(15, _floor.Merchant.StockRefreshPrice(_floor.Level));

    _input.Verify(i => i.ConfirmAction(prompt), Times.Once());
    _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());

    _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()), Times.Never());

    Order(RefreshEval, RefreshReject, End);
}

[TestMethod]
public void Meeting_RefreshStockPriceChangesDuringConfirmation_LogsPriceChangeWithoutPayment()
{
    Menu(-1);

    _input.Setup(i => i.ConfirmAction(
            $"refreshing merchant stock for {15m:F2} gold"))
        .Returns(() =>
        {
            // Simulate an external refresh changing the quoted price.
            _floor.Merchant.RefreshMerchantStock(_floor.Level);

            return true;
        });

    Meet();

    Check(RefreshEval, Trace,
        ("RefreshPrice", 15),
        ("AvailableGold", 100m));

    var entry = Check(RefreshPriceChanged, Debug,
        ("PlayerName", Hero),
        ("PreviousPrice", 15),
        ("CurrentPrice", 30));

    Assert.IsNull(entry.Exception);

    Absent(Payment);
    Absent(Refund);
    Absent(RefreshSuccess);
    Absent(RefreshReject);
    Absent(RefreshCancelled);

    Assert.AreEqual(100m, _player.AvailableGold());
    Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

    // Only the simulated external refresh should generate stock.
    _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
        Times.Once());

    Check(End, Debug, ("CurrentGold", 100m));

    Order(RefreshEval, RefreshPriceChanged, End);
}

[TestMethod]
public void Meeting_RefreshStockConfirmationThrows_DoesNotLogPaymentOrEncounterCompletion()
{
    Menu(-1);

    var error = new InvalidOperationException("Refresh confirmation failed.");

    _input.Setup(i => i.ConfirmAction(
            $"refreshing merchant stock for {15m:F2} gold"))
        .Throws(error);

    Assert.AreSame(error,
        Assert.ThrowsException<InvalidOperationException>(Meet));

    Check(RefreshEval, Trace);

    Absent(RefreshCancelled);
    Absent(Payment);
    Absent(Refund);
    Absent(RefreshSuccess);
    Absent(End);

    Assert.AreEqual(100m, _player.AvailableGold());
    Assert.AreEqual(15, _floor.Merchant.StockRefreshPrice(_floor.Level));

    _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()),
        Times.Never());
}

#endregion
}