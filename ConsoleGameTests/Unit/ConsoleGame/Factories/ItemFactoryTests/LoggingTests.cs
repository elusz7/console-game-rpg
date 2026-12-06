using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests;

[TestClass]
public class LoggingTests
{
    private Mock<IItemDao> _itemDaoMock = null!;
    private Mock<IRandomProvider> _randomProviderMock = null!;
    private Mock<ILogger<ItemFactory>> _loggerMock = null!;
    private ItemFactory _factory = null!;

    [TestInitialize]
    public void Setup()
    {
        _itemDaoMock = new Mock<IItemDao>();
        _randomProviderMock = new Mock<IRandomProvider>();
        _loggerMock = new Mock<ILogger<ItemFactory>>();

        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.5);
        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int max) => min);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(true);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(false);
        SetupAvailableItems();

        _factory = new ItemFactory(_itemDaoMock.Object, _randomProviderMock.Object, _loggerMock.Object);
    }

    private void SetupAvailableItems(params Item[] items)
    {
        _itemDaoMock.Setup(d => d.GetItemsAvailableAtLevel(It.IsAny<int>())).Returns(items.ToList());
    }

    private Valuable CreateValuable(string name = "Gem", int level = 1) => new(_randomProviderMock.Object)
    {
        Name = name, Description = "Test valuable", Weight = 1, RequiredLevel = level, ItemType = nameof(ItemType.Valuable), IsCore = true
    };

    private Weapon CreateWeapon(string name = "Sword", int level = 1, DamageType damageType = DamageType.Martial) => new(_randomProviderMock.Object)
    {
        Name = name, Description = "Test weapon", Weight = 1, RequiredLevel = level, ItemType = nameof(ItemType.Weapon), DamageType = damageType, IsCore = true
    };

    private Armor CreateArmor(string name = "Chestplate") => new(_randomProviderMock.Object)
    {
        Name = name, Description = "Test armor", Weight = 1, RequiredLevel = 1, ItemType = nameof(ItemType.Armor), ArmorType = ArmorType.Chest, IsCore = true
    };

    private Consumable CreateConsumable(string name = "Potion") => new(_randomProviderMock.Object)
    {
        Name = name, Description = "Test consumable", Weight = 1, RequiredLevel = 1, ItemType = nameof(ItemType.Consumable), ConsumableType = ConsumableType.Health, IsCore = true
    };

    private void SetupMixedItems()
    {
        SetupAvailableItems(CreateWeapon(), CreateWeapon("Staff", damageType: DamageType.Magical), CreateArmor(), CreateConsumable(), CreateValuable());
    }

    // Inspect ILogger.Log's structured state, not culture-dependent rendered text.
    private List<IReadOnlyList<KeyValuePair<string, object?>>> FindLogs(LogLevel level, string templatePrefix)
    {
        return _loggerMock.Invocations
            .Where(i => i.Method.Name == nameof(ILogger.Log) && Equals(i.Arguments[0], level))
            .Select(i => i.Arguments[2])
            .OfType<IReadOnlyList<KeyValuePair<string, object?>>>()
            .Where(state => state.Any(p => p.Key == "{OriginalFormat}" && p.Value is string template && template.StartsWith(templatePrefix, StringComparison.Ordinal)))
            .ToList();
    }

    private void AssertLog(LogLevel level, string templatePrefix, params (string Key, object? Value)[] properties)
    {
        var logs = FindLogs(level, templatePrefix);
        Assert.AreEqual(1, logs.Count, $"Expected one {level} log starting with '{templatePrefix}'.");
        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(logs[0].Any(p => p.Key == key && Equals(p.Value, value)), $"Missing or incorrect property '{key}' in '{templatePrefix}'. Expected: {value}");
        }
    }

    private void AssertNoLogging()
    {
        Assert.IsFalse(_loggerMock.Invocations.Any(i => i.Method.Name == nameof(ILogger.Log)));
        _itemDaoMock.Verify(d => d.GetItemsAvailableAtLevel(It.IsAny<int>()), Times.Never);
    }

    private void AssertItemLogs(string templatePrefix, List<Item> items)
    {
        var logs = FindLogs(LogLevel.Trace, templatePrefix);
        Assert.AreEqual(items.Count, logs.Count);
        // Match as a multiset, because legitimate loot may repeat a template.
        foreach (var item in items)
        {
            var index = logs.FindIndex(state => state.Any(p => p.Key == "ItemName" && Equals(p.Value, item.Name))
                && state.Any(p => p.Key == "ItemType" && Equals(p.Value, item.ItemType))
                && state.Any(p => p.Key == "RequiredLevel" && Equals(p.Value, item.RequiredLevel))
                && state.Any(p => p.Key == "ItemValue" && Equals(p.Value, item.Value)));
            Assert.IsTrue(index >= 0, $"Missing trace entry for {item.Name}.");
            logs.RemoveAt(index);
        }
    }

    // General loot generation

    [TestMethod]
    public void GenerateLoot_Success_LogsGenerationParameters()
    {
        SetupMixedItems();
        _factory.GenerateLoot(10, 10, true);
        AssertLog(LogLevel.Debug, "Generating loot for floor", ("FloorLevel", 10), ("MonsterCount", 10), ("Campaign", true));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GenerateLoot_Success_LogsValuableBudget(bool campaign)
    {
        SetupMixedItems();
        _factory.GenerateLoot(10, 2, campaign);
        var expectedBudget = campaign ? 48.60M : 40.50M;
        AssertLog(LogLevel.Debug, "Calculated valuable budget", ("FloorLevel", 10), ("ValuableBudget", expectedBudget), ("HardBudgetLimit", expectedBudget * 1.25M));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void GenerateLoot_InvalidLevel_DoesNotLogGeneration(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GenerateLoot(level, 2, false));
        Assert.AreEqual("level", exception.ParamName);
        AssertNoLogging();
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void GenerateLoot_InvalidMonsterCount_DoesNotLogGeneration(int count)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GenerateLoot(1, count, false));
        Assert.AreEqual("numMonsters", exception.ParamName);
        AssertNoLogging();
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never);
    }

    [TestMethod]
    public void GenerateLoot_NoAvailableItems_LogsSkippedGeneration()
    {
        var loot = _factory.GenerateLoot(1, 2, false);
        Assert.AreEqual(0, loot.Count);
        AssertLog(LogLevel.Debug, "Retrieved {AvailableTemplateCount} item templates", ("AvailableTemplateCount", 0), ("FloorLevel", 1));
        AssertLog(LogLevel.Debug, "Skipping loot generation for floor", ("FloorLevel", 1));
        Assert.AreEqual(0, FindLogs(LogLevel.Debug, "Generated {LootCount} loot items").Count);
    }

    [TestMethod]
    public void GenerateLoot_Success_LogsLootCoverage()
    {
        SetupMixedItems();
        var loot = _factory.GenerateLoot(10, 10, false);
        Assert.IsTrue(loot.Count > 0);
        AssertLog(LogLevel.Debug, "Generated {LootCount} loot items", ("LootCount", loot.Count), ("FloorLevel", 10), ("MonsterCount", 10), ("MinimumLootCount", 6), ("LootCoverage", (decimal)loot.Count / 10 * 100M));
    }

    [TestMethod]
    public void GenerateLoot_Success_LogsLootComposition()
    {
        // Arrange
        SetupAvailableItems(CreateWeapon(), CreateArmor(), CreateConsumable(), CreateValuable());

        _randomProviderMock.SetupSequence(r => r.Next(2)).Returns(0).Returns(1);

        // Act
        var loot = _factory.GenerateLoot(10, 10, false);

        // Assert
        Assert.AreEqual(1, loot.OfType<Weapon>().Count());
        Assert.AreEqual(1, loot.OfType<Armor>().Count());
        Assert.AreEqual(1, loot.OfType<Consumable>().Count());
        Assert.IsTrue(loot.OfType<Valuable>().Any());

        AssertLog(LogLevel.Debug, "Loot composition for floor", ("FloorLevel", 10), ("WeaponCount", 1), ("ArmorCount", 1), ("ConsumableCount", 1), ("ValuableCount", loot.OfType<Valuable>().Count()), ("CursedCount", 0));
    }

    [TestMethod]
    public void GenerateLoot_Success_LogsLootValuation()
    {
        SetupMixedItems();
        var loot = _factory.GenerateLoot(10, 10, false);
        const decimal budget = 59.70M;
        var valuableValue = loot.OfType<Valuable>().Sum(i => i.Value);
        var equipmentValue = loot.Where(i => i is Weapon or Armor).Sum(i => i.Value);
        var consumableValue = loot.OfType<Consumable>().Sum(i => i.Value);
        AssertLog(LogLevel.Debug, "Loot valuation for floor", ("FloorLevel", 10), ("ValuableBudget", budget), ("ValuableValue", valuableValue), ("BudgetUtilization", valuableValue / budget * 100M), ("EquipmentValue", equipmentValue), ("ConsumableValue", consumableValue), ("TotalLootValue", loot.Sum(i => i.Value)));
    }

    // Loot allocation and budget

    [TestMethod]
    public void GenerateLoot_Success_LogsAllocationTargets()
    {
        SetupMixedItems();
        _factory.GenerateLoot(10, 10, false);
        AssertLog(LogLevel.Debug, "Loot allocation targets", ("MinimumLootCount", 6), ("MaximumLootCount", 10), ("TargetEquipmentCount", 2), ("TargetConsumableCount", 1), ("TargetValuableCount", 3));
    }

    [TestMethod]
    public void GenerateLoot_NoEquipmentAvailable_LogsAllocationShortfall()
    {
        SetupAvailableItems(CreateConsumable(), CreateValuable());
        var loot = _factory.GenerateLoot(10, 10, false);
        Assert.IsFalse(loot.Any(i => i is Weapon or Armor));
        AssertLog(LogLevel.Debug, "Equipment allocation shortfall", ("TargetEquipmentCount", 2), ("MissingEquipmentCount", 2));
    }

    [TestMethod]
    public void GenerateLoot_NoConsumablesAvailable_LogsAllocationShortfall()
    {
        SetupAvailableItems(CreateWeapon(), CreateValuable());
        var loot = _factory.GenerateLoot(10, 10, false);
        Assert.IsFalse(loot.OfType<Consumable>().Any());
        AssertLog(LogLevel.Debug, "Consumable allocation shortfall", ("TargetConsumableCount", 1), ("MissingConsumableCount", 1));
    }

    [TestMethod]
    public void GenerateLoot_MissingAllocatedItems_LogsAdjustedValuableCount()
    {
        SetupAvailableItems(CreateValuable());
        _factory.GenerateLoot(10, 10, false);
        AssertLog(LogLevel.Debug, "Adjusted minimum valuable count", ("MinimumValuableCount", 6), ("EquipmentShortfall", 2), ("ConsumableShortfall", 1));
    }

    [TestMethod]
    public void GenerateLoot_NoAffordableValuables_LogsTerminationReason()
    {
        SetupAvailableItems(CreateValuable("Expensive gem", 5));
        var loot = _factory.GenerateLoot(5, 1, false);
        Assert.AreEqual(0, loot.Count);
        AssertLog(LogLevel.Debug, "Valuable generation stopped: No affordable valuable", ("RemainingBudget", 18.75M));
    }

    [TestMethod]
    public void GenerateLoot_BelowMinimumCoverage_LogsShortfall()
    {
        SetupAvailableItems(CreateWeapon());
        var loot = _factory.GenerateLoot(10, 10, false);
        Assert.AreEqual(2, loot.Count);
        AssertLog(LogLevel.Debug, "Loot coverage shortfall", ("FloorLevel", 10), ("LootCount", 2), ("MinimumLootCount", 6), ("MissingLootCount", 4));
    }

    [TestMethod]
    public void GenerateLoot_WithinHardBudget_DoesNotLogWarning()
    {
        SetupMixedItems();
        var loot = _factory.GenerateLoot(10, 10, false);
        Assert.IsTrue(loot.OfType<Valuable>().Sum(i => i.Value) <= 59.70M * 1.25M);
        Assert.IsFalse(_loggerMock.Invocations.Any(i => i.Method.Name == nameof(ILogger.Log) && Equals(i.Arguments[0], LogLevel.Warning)));
    }

    [TestMethod]
    public void GenerateLoot_TraceEnabled_LogsOnlyFinalLootItems()
    {
        SetupAvailableItems(CreateValuable("Original Valuable"), CreateValuable("Affordable Jackpot", 3), CreateValuable("Unaffordable Jackpot", 5));
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        var loot = _factory.GenerateLoot(10, 2, false);
        Assert.AreEqual(2, loot.Count);
        Assert.IsTrue(loot.Any(i => i.Name == "Affordable Jackpot"));
        Assert.IsFalse(loot.Any(i => i.Name == "Unaffordable Jackpot"));
        AssertItemLogs("Generated loot item", loot);
    }

    // Jackpot replacement

    [TestMethod]
    public void GenerateLoot_JackpotEligible_LogsEligibility()
    {
        SetupAvailableItems(CreateValuable("Original Valuable"));
        _factory.GenerateLoot(10, 2, false);
        AssertLog(LogLevel.Debug, "Loot qualifies for jackpot replacement", ("FloorLevel", 10), ("ValuableValue", 18M), ("JackpotThreshold", 40.50M * 0.75M));
    }

    [TestMethod]
    public void GenerateLoot_JackpotReplacement_LogsValueIncrease()
    {
        SetupAvailableItems(CreateValuable("Low Valuable"), CreateValuable("Jackpot Valuable", 3));
        _randomProviderMock.SetupSequence(r => r.Next(2)).Returns(0).Returns(0).Returns(1);
        _randomProviderMock.SetupSequence(r => r.NextDouble()).Returns(0.5).Returns(0.0).Returns(0.5).Returns(0.5).Returns(0.5);
        var loot = _factory.GenerateLoot(10, 2, false);
        Assert.AreEqual(28.95M, loot.Sum(i => i.Value));
        AssertLog(LogLevel.Debug, "Jackpot replacement completed", ("OriginalItemName", "Low Valuable"), ("OriginalValue", 6.75M), ("JackpotItemName", "Jackpot Valuable"), ("JackpotValue", 19.95M), ("ValueIncrease", 13.20M));
    }

    [TestMethod]
    public void GenerateLoot_NoSuitableJackpot_LogsSkippedReplacement()
    {
        SetupAvailableItems(CreateValuable("Original Valuable"));
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        var loot = _factory.GenerateLoot(10, 2, false);
        Assert.AreEqual(18M, loot.Sum(i => i.Value));
        AssertLog(LogLevel.Trace, "Skipping jackpot replacement: No suitable replacement candidates", ("AvailableBudget", 31.50M));
        Assert.AreEqual(0, FindLogs(LogLevel.Debug, "Jackpot replacement completed").Count);
    }

    // Curse application

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GenerateLoot_ApplyCurses_LogsCurseParameters(bool campaign)
    {
        SetupAvailableItems(CreateWeapon());
        _factory.GenerateLoot(10, 10, campaign);
        AssertLog(LogLevel.Debug, "Applying random curses", ("Campaign", campaign), ("CurseChance", campaign ? 0.05 : 0.02), ("EligibleItemCount", 2), ("MaxCursedItems", 2));
    }

    [TestMethod]
    public void GenerateLoot_CursesApplied_LogsCursedItemCount()
    {
        SetupAvailableItems(CreateWeapon("Sword", 10));
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.0);
        var loot = _factory.GenerateLoot(10, 30, false);
        Assert.AreEqual(5, loot.Count);
        Assert.AreEqual(2, loot.OfType<ICursable>().Count(i => i.IsCursed()));
        AssertLog(LogLevel.Debug, "Completed random curse application", ("CursedItemCount", 2), ("EligibleItemCount", 5));
    }

    [TestMethod]
    public void GenerateLoot_TraceEnabled_LogsIndividualCursedItems()
    {
        SetupAvailableItems(CreateWeapon(), CreateArmor());
        _randomProviderMock.SetupSequence(r => r.Next(2)).Returns(0).Returns(1).Returns(0);
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.0);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        var loot = _factory.GenerateLoot(10, 10, true);
        var cursed = loot.Where(i => i is ICursable c && c.IsCursed()).ToList();
        Assert.AreEqual(2, cursed.Count);
        Assert.AreEqual(2, FindLogs(LogLevel.Trace, "Applied curse to loot item").Count);
        foreach (var item in cursed)
        {
            var logs = FindLogs(LogLevel.Trace, "Applied curse to loot item");
            Assert.AreEqual(1, logs.Count(state => state.Any(p => p.Key == "ItemName" && Equals(p.Value, item.Name)) && state.Any(p => p.Key == "ItemType" && Equals(p.Value, item.ItemType)) && state.Any(p => p.Key == "RequiredLevel" && Equals(p.Value, item.RequiredLevel))));
        }
    }

    // Merchant inventory

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void CreateMerchantItems_InvalidLevel_DoesNotLogGeneration(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.CreateMerchantItems(level));
        Assert.AreEqual("level", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void CreateMerchantItems_Success_LogsAvailableTemplates()
    {
        SetupMixedItems();
        _factory.CreateMerchantItems(5);
        AssertLog(LogLevel.Debug, "Available merchant templates", ("FloorLevel", 5), ("WeaponTemplateCount", 2), ("ArmorTemplateCount", 1), ("ConsumableTemplateCount", 1));
    }

    [TestMethod]
    public void CreateMerchantItems_Success_LogsInventoryComposition()
    {
        SetupAvailableItems(CreateWeapon("Sword"), CreateWeapon("Staff", damageType: DamageType.Magical), CreateWeapon("Axe"), CreateWeapon("Dagger"), CreateArmor("A1"), CreateArmor("A2"), CreateArmor("A3"), CreateArmor("A4"), CreateArmor("A5"), CreateConsumable("P1"), CreateConsumable("P2"), CreateConsumable("P3"), CreateConsumable("P4"));
        var items = _factory.CreateMerchantItems(5);
        Assert.AreEqual(10, items.Count);
        Assert.AreEqual(3, items.OfType<Weapon>().Count());
        Assert.AreEqual(4, items.OfType<Armor>().Count());
        Assert.AreEqual(3, items.OfType<Consumable>().Count());
        AssertLog(LogLevel.Debug, "Generated merchant inventory", ("FloorLevel", 5), ("ItemCount", 10), ("WeaponCount", 3), ("MaximumWeapons", 3), ("ArmorCount", 4), ("MaximumArmor", 4), ("ConsumableCount", 3), ("MaximumConsumables", 3));
    }

    [TestMethod]
    public void CreateMerchantItems_NoMartialWeapons_LogsMissingTemplate()
    {
        SetupAvailableItems(CreateWeapon("Staff", damageType: DamageType.Magical));
        var items = _factory.CreateMerchantItems(5);
        Assert.AreEqual(DamageType.Magical, items.OfType<Weapon>().Single().DamageType);
        AssertLog(LogLevel.Debug, "No Martial weapon templates available");
    }

    [TestMethod]
    public void CreateMerchantItems_NoMagicalWeapons_LogsMissingTemplate()
    {
        SetupAvailableItems(CreateWeapon());
        var items = _factory.CreateMerchantItems(5);
        Assert.AreEqual(DamageType.Martial, items.OfType<Weapon>().Single().DamageType);
        AssertLog(LogLevel.Debug, "No Magical weapon templates available");
    }

    // Merchant gifts

    [TestMethod]
    public void GetMerchantGifts_InvalidArchetype_DoesNotLogGeneration()
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GetMerchantGifts((ArchetypeType)999, 1));
        Assert.AreEqual("type", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    public void GetMerchantGifts_Success_LogsGiftComposition(ArchetypeType type, DamageType expectedDamageType)
    {
        SetupMixedItems();
        var gifts = _factory.GetMerchantGifts(type, 1);
        Assert.AreEqual(3, gifts.Count);
        Assert.AreEqual(expectedDamageType, gifts.OfType<Weapon>().Single().DamageType);
        AssertLog(LogLevel.Debug, "Generated {GiftCount} merchant gifts", ("GiftCount", 3), ("ArchetypeType", type), ("FloorLevel", 1), ("WeaponCount", 1), ("ArmorCount", 1), ("ConsumableCount", 1));
    }

    [TestMethod]
    public void GetMerchantGifts_TraceEnabled_LogsIndividualGifts()
    {
        SetupMixedItems();
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        var gifts = _factory.GetMerchantGifts(ArchetypeType.Magical, 1);
        Assert.AreEqual(3, gifts.Count);
        AssertItemLogs("Generated merchant gift", gifts);
        Assert.IsTrue(FindLogs(LogLevel.Trace, "Generated merchant gift").All(state => state.Any(p => p.Key == "ArchetypeType" && Equals(p.Value, ArchetypeType.Magical))));
    }

    // Targeted stock refresh

    [TestMethod]
    public void TargetedStockRefresh_IneligibleItem_LogsSkippedRefresh()
    {
        var sold = CreateValuable();
        Assert.IsNull(_factory.TargetedStockRefresh(sold, 5));
        AssertLog(LogLevel.Debug, "Skipping targeted stock refresh for item {SoldItemName}: Item type", ("SoldItemName", sold.Name), ("ItemType", sold.ItemType));
        _itemDaoMock.Verify(d => d.GetItemsAvailableAtLevel(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void TargetedStockRefresh_NoMatchingItems_LogsSkippedRefresh()
    {
        var sold = CreateWeapon();
        SetupAvailableItems(CreateWeapon("Staff", damageType: DamageType.Magical), CreateArmor());
        Assert.IsNull(_factory.TargetedStockRefresh(sold, 5));
        AssertLog(LogLevel.Debug, "Found {MatchingTemplateCount} matching merchant templates", ("MatchingTemplateCount", 0), ("SoldItemName", sold.Name));
        AssertLog(LogLevel.Debug, "Skipping targeted stock refresh for item {SoldItemName}: No matching", ("SoldItemName", sold.Name));
    }

    [TestMethod]
    public void TargetedStockRefresh_NoAlternatives_LogsOriginalTemplateFallback()
    {
        var sold = CreateWeapon();
        SetupAvailableItems(CreateWeapon());
        var replacement = _factory.TargetedStockRefresh(sold, 5);
        Assert.IsNotNull(replacement);
        Assert.AreEqual(sold.Name, replacement.Name);
        AssertLog(LogLevel.Debug, "No alternative templates available", ("SoldItemName", sold.Name));
        AssertLog(LogLevel.Debug, "Targeted stock refresh completed", ("FloorLevel", 5), ("SoldItemName", sold.Name), ("ReplacementItemName", replacement.Name), ("ReplacementRequiredLevel", replacement.RequiredLevel), ("AlternativeSelected", false));
    }

    [TestMethod]
    public void TargetedStockRefresh_AlternativeAvailable_LogsReplacement()
    {
        var sold = CreateWeapon();
        SetupAvailableItems(CreateWeapon(), CreateWeapon("Axe", 4), CreateWeapon("Staff", damageType: DamageType.Magical));
        var replacement = _factory.TargetedStockRefresh(sold, 5);
        Assert.IsNotNull(replacement);
        Assert.AreEqual("Axe", replacement.Name);
        AssertLog(LogLevel.Debug, "Targeted stock refresh completed", ("FloorLevel", 5), ("SoldItemName", sold.Name), ("ReplacementItemName", "Axe"), ("ReplacementRequiredLevel", 4), ("AlternativeSelected", true));
        Assert.AreEqual(0, FindLogs(LogLevel.Debug, "No alternative templates available").Count);
    }

    [TestMethod]
    public void TargetedStockRefresh_InvalidArguments_DoesNotLogRefresh()
    {
        var nullException = Assert.ThrowsException<ArgumentNullException>(() => _factory.TargetedStockRefresh(null!, 1));
        Assert.AreEqual("soldItem", nullException.ParamName);
        var levelException = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.TargetedStockRefresh(CreateWeapon(), 0));
        Assert.AreEqual("level", levelException.ParamName);
        AssertNoLogging();
    }
}