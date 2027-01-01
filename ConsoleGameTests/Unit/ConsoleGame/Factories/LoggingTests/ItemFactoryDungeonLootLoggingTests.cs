using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.LoggingTests;

[TestClass]
public class ItemFactoryDungeonLootLoggingTests
{
    private const int Level = 10;
    private const string Start = "Generating dungeon loot at level {DungeonLevel}. Archetype: {ArchetypeType}, Elites: {EliteCount}, Regular monsters: {RegularMonsterCount}";
    private const string Reward = "Generated dungeon boss reward {ItemName}. Dungeon level: {DungeonLevel}, Required level: {RequiredLevel}, Item type: {ItemType}, Value: {ItemValue:F2}";
    private const string MissingReward = "No compatible dungeon boss reward templates available. Dungeon level: {DungeonLevel}, Archetype: {ArchetypeType}";
    private const string Healing = "Generated {ConsumableCount} healing consumables for {EliteCount} elite monsters.";
    private const string MissingHealing = "No healing consumable templates available for dungeon level {DungeonLevel}.";
    private const string Valuables = "Generated {ValuableCount} valuables for {RegularMonsterCount} regular monsters. Minimum: {MinimumValuables}, Maximum: {MaximumValuables}";
    private const string MissingValuables = "No valuable templates available for dungeon level {DungeonLevel}.";
    private const string Summary = "Generated dungeon loot at level {DungeonLevel}. Total items: {LootCount}, Boss reward: {HasBossReward}, Consumables: {ConsumableCount}, Valuables: {ValuableCount}, Total value: {TotalLootValue:F2}";

    private Mock<IItemDao> _dao = null!;
    private Mock<ILogger<ItemFactory>> _logger = null!;
    private ItemFactory _factory = null!;
    private List<Item> _rewards = null!;
    private List<Item> _healing = null!;
    private List<Item> _valuables = null!;

    [TestInitialize]
    public void Initialize()
    {
        _dao = new Mock<IItemDao>(MockBehavior.Strict);
        _logger = new Mock<ILogger<ItemFactory>>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.NextDouble()).Returns(0.5);
        random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);

        _rewards = [CreateItem("Boss Sword", 11, 20, TestItemType.Weapon)];
        _healing = [CreateItem("Potion", 9, 20, TestItemType.Consumable, consumable: ConsumableType.Health)];
        _valuables = [CreateItem("Gem", 7, 20, TestItemType.Valuable)];

        foreach (var item in _rewards.Concat(_healing).Concat(_valuables))
        {
            item.IsCore = true;
            item.Weight = 1M;
        }

        _dao.Setup(d => d.GetDungeonReward(Level, ArchetypeType.Martial)).Returns(() => _rewards);
        _dao.Setup(d => d.GetHealingConsumablesAtLevel(Level)).Returns(() => _healing);
        _dao.Setup(d => d.GetValuablesAvailableAtLevel(Level)).Returns(() => _valuables);

        _factory = new ItemFactory(_dao.Object, random.Object, _logger.Object);
    }

    private List<Item> Generate(int elites = 4, int regulars = 13)
        => _factory.GenerateDungeonLoot(Level, ArchetypeType.Martial, elites, regulars);

    private List<(LogLevel Level, IReadOnlyList<KeyValuePair<string, object?>> State)> Logs()
        => _logger.Invocations
            .Where(i => i.Method.Name == nameof(ILogger.Log))
            .Select(i => ((LogLevel)i.Arguments[0], (IReadOnlyList<KeyValuePair<string, object?>>)i.Arguments[2]))
            .ToList();

    private int Check(LogLevel level, string template, params (string Name, object Value)[] expected)
    {
        var logs = Logs();
        var matches = logs.Select((entry, index) => (entry, index))
            .Where(x => x.entry.Level == level &&
                x.entry.State.Any(p => p.Key == "{OriginalFormat}" && Equals(p.Value, template)))
            .ToArray();

        Assert.AreEqual(1, matches.Length, template);
        var match = matches.Single();

        foreach (var (name, value) in expected)
        {
            var properties = match.entry.State.Where(p => p.Key == name).ToArray();
            Assert.AreEqual(1, properties.Length, $"Missing or duplicate property {name}: {template}");
            Assert.AreEqual(value, properties.Single().Value, name);
        }

        return match.index;
    }

    private void VerifyAbsent(string template)
        => Assert.IsFalse(Logs().Any(l => l.State.Any(p => p.Key == "{OriginalFormat}" && Equals(p.Value, template))), template);

    private void CheckSummary(List<Item> loot)
    {
        Check(LogLevel.Debug, Summary,
            ("DungeonLevel", Level),
            ("LootCount", loot.Count),
            ("HasBossReward", loot.Any(i => i is Weapon or Armor)),
            ("ConsumableCount", loot.OfType<Consumable>().Count()),
            ("ValuableCount", loot.OfType<Valuable>().Count()),
            ("TotalLootValue", loot.Sum(i => i.Value)));
    }

    [TestMethod]
    public void GenerateDungeonLoot_LogsRequestWithStructuredConfiguration()
    {
        Generate();
        Check(LogLevel.Debug, Start, ("DungeonLevel", Level), ("ArchetypeType", ArchetypeType.Martial),
            ("EliteCount", 4), ("RegularMonsterCount", 13));
    }

    [TestMethod]
    public void GenerateDungeonLoot_LogsSelectedBossReward()
    {
        var reward = Generate().Single(i => i is Weapon or Armor);

        Check(LogLevel.Debug, Reward, ("ItemName", reward.Name), ("DungeonLevel", Level),
            ("RequiredLevel", reward.RequiredLevel), ("ItemType", reward.ItemType), ("ItemValue", reward.Value));
        VerifyAbsent(MissingReward);
    }

    [TestMethod]
    public void GenerateDungeonLoot_LogsActualAllocationsAndValuableBounds()
    {
        var loot = Generate();
        Check(LogLevel.Debug, Healing, ("ConsumableCount", loot.OfType<Consumable>().Count()), ("EliteCount", 4));
        Check(LogLevel.Debug, Valuables, ("ValuableCount", loot.OfType<Valuable>().Count()),
            ("RegularMonsterCount", 13), ("MinimumValuables", 4), ("MaximumValuables", 6));
    }

    [TestMethod]
    public void GenerateDungeonLoot_LogsSummaryWithGeneratedTotals()
    {
        var loot = Generate();
        CheckSummary(loot);
    }

    [TestMethod]
    public void GenerateDungeonLoot_LogsRequestBeforeCompletionSummary()
    {
        Generate();
        Assert.IsTrue(Check(LogLevel.Debug, Start) < Check(LogLevel.Debug, Summary));
    }

    [TestMethod]
    public void GenerateDungeonLoot_NoRewardTemplates_LogsWarningAndSuccessfulPartialSummary()
    {
        _rewards.Clear();
        var loot = Generate();

        Check(LogLevel.Warning, MissingReward, ("DungeonLevel", Level), ("ArchetypeType", ArchetypeType.Martial));
        VerifyAbsent(Reward);
        CheckSummary(loot);
    }

    [TestMethod]
    public void GenerateDungeonLoot_NoHealingOrValuableTemplates_LogsShortfalls()
    {
        _healing.Clear();
        _valuables.Clear();
        var loot = Generate();

        Check(LogLevel.Debug, MissingHealing, ("DungeonLevel", Level));
        Check(LogLevel.Debug, MissingValuables, ("DungeonLevel", Level));
        VerifyAbsent(Healing);
        VerifyAbsent(Valuables);
        CheckSummary(loot);
    }

    [TestMethod]
    public void GenerateDungeonLoot_AllPoolsEmpty_LogsZeroSummary()
    {
        _rewards.Clear();
        _healing.Clear();
        _valuables.Clear();
        var loot = Generate();

        Assert.AreEqual(0, loot.Count);
        Check(LogLevel.Warning, MissingReward);
        Check(LogLevel.Debug, MissingHealing);
        Check(LogLevel.Debug, MissingValuables);
        CheckSummary(loot);
    }

    [TestMethod]
    public void GenerateDungeonLoot_ZeroPopulations_DoNotLogMissingTemplateShortfalls()
    {
        var loot = Generate(0, 0);
        VerifyAbsent(MissingHealing);
        VerifyAbsent(MissingValuables);
        CheckSummary(loot);
    }

    [TestMethod]
    public void GenerateDungeonLoot_InvalidArguments_DoNotLogSuccessfulGeneration()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _factory.GenerateDungeonLoot(0, ArchetypeType.Martial, 4, 13));

        VerifyAbsent(Start);
        VerifyAbsent(Summary);
        _dao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonLoot_DaoFailure_DoesNotLogSuccessfulGeneration()
    {
        var error = new InvalidOperationException("DAO unavailable");
        _dao.Setup(d => d.GetDungeonReward(Level, ArchetypeType.Martial)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => Generate()));
        Check(LogLevel.Debug, Start);
        VerifyAbsent(Summary);
    }
}
