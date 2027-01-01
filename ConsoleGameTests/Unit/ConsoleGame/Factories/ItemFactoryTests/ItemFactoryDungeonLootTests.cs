using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests;

[TestClass]
public class ItemFactoryDungeonLootTests
{
    private const int Level = 10;
    private Mock<IItemDao> _dao = null!;
    private Mock<IRandomProvider> _random = null!;
    private ItemFactory _factory = null!;
    private List<Item> _rewards = null!;
    private List<Item> _healing = null!;
    private List<Item> _valuables = null!;
    private bool _selectLast;

    [TestInitialize]
    public void Initialize()
    {
        _dao = new Mock<IItemDao>(MockBehavior.Strict);
        _random = new Mock<IRandomProvider>();
        _selectLast = false;
        _random.Setup(r => r.Next()).Returns(0);
        _random.Setup(r => r.NextDouble()).Returns(0.5);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => _selectLast ? Math.Max(0, max - 1) : 0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => _selectLast && max > min ? max - 1 : min);

        _rewards = [Template("Boss Sword", 11, TestItemType.Weapon), Template("Boss Armor", 11, TestItemType.Armor)];
        _healing = [Template("Healing Potion", 9, TestItemType.Consumable)];
        _valuables = [Template("Ruby", 8, TestItemType.Valuable)];

        _dao.Setup(d => d.GetDungeonReward(Level, It.IsAny<ArchetypeType>())).Returns(() => _rewards);
        _dao.Setup(d => d.GetHealingConsumablesAtLevel(Level)).Returns(() => _healing);
        _dao.Setup(d => d.GetValuablesAvailableAtLevel(Level)).Returns(() => _valuables);

        _factory = new ItemFactory(_dao.Object, _random.Object, NullLogger<ItemFactory>.Instance);
    }

    private static Item Template(string name, int level, TestItemType type)
    {
        var item = CreateItem(name, level, 20, type, armor: ArmorType.Chest, consumable: ConsumableType.Health);
        item.Id = 101;
        item.IsCore = true;
        item.Weight = 1M;
        item.ItemType = type.ToString();
        return item;
    }

    private List<Item> Generate(int elites = 4, int regulars = 12, ArchetypeType archetype = ArchetypeType.Martial)
        => _factory.GenerateDungeonLoot(Level, archetype, elites, regulars);

    [TestMethod]
    [DataRow(0, 4, 12, "level")]
    [DataRow(-1, 4, 12, "level")]
    [DataRow(int.MinValue, 4, 12, "level")]
    [DataRow(Level, -1, 12, "eliteCount")]
    [DataRow(Level, 4, -1, "regularMonsterCount")]
    public void GenerateDungeonLoot_InvalidArguments_ThrowsBeforeAccessingDependencies(
        int level, int elites, int regulars, string parameter)
    {
        var error = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _factory.GenerateDungeonLoot(level, ArchetypeType.Martial, elites, regulars));

        Assert.AreEqual(parameter, error.ParamName);
        _dao.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonLoot_InvalidArchetype_ThrowsBeforeAccessingDependencies()
    {
        var error = Assert.ThrowsException<ArgumentOutOfRangeException>(() => Generate(archetype: (ArchetypeType)999));
        Assert.AreEqual("archetypeType", error.ParamName);
        _dao.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void GenerateDungeonLoot_ForwardsLevelAndArchetypeToDao(ArchetypeType archetype)
    {
        Generate(archetype: archetype);

        _dao.Verify(d => d.GetDungeonReward(Level, archetype), Times.Once());
        _dao.Verify(d => d.GetHealingConsumablesAtLevel(Level), Times.Once());
        _dao.Verify(d => d.GetValuablesAvailableAtLevel(Level), Times.Once());
        _dao.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(false, "Boss Sword")]
    [DataRow(true, "Boss Armor")]
    public void GenerateDungeonLoot_SelectsExactlyOneBossReward(bool selectLast, string expectedName)
    {
        _selectLast = selectLast;
        var loot = Generate(0, 0);

        Assert.AreEqual(1, loot.Count);
        Assert.AreEqual(expectedName, loot.Single().Name);
        Assert.AreEqual(11, loot.Single().RequiredLevel);
        Assert.IsTrue(loot.Single() is Weapon or Armor);
        _dao.Verify(d => d.GetHealingConsumablesAtLevel(It.IsAny<int>()), Times.Never());
        _dao.Verify(d => d.GetValuablesAvailableAtLevel(It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 1)]
    [DataRow(2, 1)]
    [DataRow(3, 1)]
    [DataRow(4, 2)]
    [DataRow(5, 2)]
    [DataRow(6, 3)]
    [DataRow(9, 4)]
    public void GenerateDungeonLoot_ElitePopulation_ControlsHealingPotionCount(int elites, int expected)
    {
        var loot = Generate(elites, 0);
        var potions = loot.OfType<Consumable>().ToList();

        Assert.AreEqual(expected, potions.Count);
        Assert.IsTrue(potions.All(p => p.ConsumableType == ConsumableType.Health));
        Assert.IsTrue(potions.All(p => p.RequiredLevel == 9 && p.Power > 0));
        Assert.AreEqual(expected + 1, loot.Count);
        _dao.Verify(d => d.GetHealingConsumablesAtLevel(Level), Times.Exactly(elites == 0 ? 0 : 1));
    }

    [TestMethod]
    [DataRow(0, 0, 0)]
    [DataRow(1, 1, 1)]
    [DataRow(2, 1, 1)]
    [DataRow(3, 1, 1)]
    [DataRow(4, 1, 2)]
    [DataRow(5, 2, 2)]
    [DataRow(13, 4, 6)]
    [DataRow(39, 10, 19)]
    [DataRow(58, 15, 29)]
    public void GenerateDungeonLoot_RegularPopulation_UsesInclusiveValuableBounds(int regulars, int minimum, int maximum)
    {
        _selectLast = false;
        var lower = Generate(0, regulars).OfType<Valuable>().Count();
        _selectLast = true;
        var upper = Generate(0, regulars).OfType<Valuable>().Count();

        Assert.AreEqual(minimum, lower);
        Assert.AreEqual(maximum, upper);
        Assert.IsTrue(upper <= regulars);
        _dao.Verify(d => d.GetValuablesAvailableAtLevel(Level), Times.Exactly(regulars == 0 ? 0 : 2));
    }

    [TestMethod]
    public void GenerateDungeonLoot_ZeroPopulations_OnlyQueriesBossReward()
    {
        Assert.AreEqual(1, Generate(0, 0).Count);

        _dao.Verify(d => d.GetDungeonReward(Level, ArchetypeType.Martial), Times.Once());
        _dao.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(true, false, false, 0, 2, 3)]
    [DataRow(false, true, false, 1, 0, 3)]
    [DataRow(false, false, true, 1, 2, 0)]
    [DataRow(true, true, true, 0, 0, 0)]
    public void GenerateDungeonLoot_MissingTemplateCategory_DoesNotPreventOtherLoot(
        bool missingReward, bool missingHealing, bool missingValuables, int equipment, int potions, int valuables)
    {
        if (missingReward) _rewards.Clear();
        if (missingHealing) _healing.Clear();
        if (missingValuables) _valuables.Clear();

        var loot = Generate();

        Assert.AreEqual(equipment, loot.Count(i => i is Weapon or Armor));
        Assert.AreEqual(potions, loot.OfType<Consumable>().Count());
        Assert.AreEqual(valuables, loot.OfType<Valuable>().Count());
        Assert.AreEqual(equipment + potions + valuables, loot.Count);
    }

    [TestMethod]
    public void GenerateDungeonLoot_EmptyPools_DoNotAttemptRandomSelection()
    {
        _rewards.Clear();
        _healing.Clear();
        _valuables.Clear();

        Assert.AreEqual(0, Generate().Count);
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GenerateDungeonLoot_RepeatedTemplates_ProduceIndependentRuntimeItems()
    {
        var loot = Generate(6, 16);

        Assert.AreEqual(3, loot.OfType<Consumable>().Count());
        Assert.AreEqual(4, loot.OfType<Valuable>().Count());
        Assert.AreEqual(loot.Count, loot.Distinct<Item>(ReferenceEqualityComparer.Instance).Count());
        Assert.IsTrue(loot.All(i => i.Id == 0 && !i.IsCore && i.Monster == null && i.InventoryId == null));
        Assert.IsTrue(loot.All(i => i.Value > 0M));
        Assert.IsTrue(loot.All(i => !_rewards.Concat(_healing).Concat(_valuables).Any(t => ReferenceEquals(t, i))));

        var first = loot.OfType<Consumable>().First();
        var second = loot.OfType<Consumable>().Skip(1).First();
        first.Name = "Changed";
        Assert.AreEqual("Healing Potion", second.Name);
        Assert.AreEqual("Healing Potion", _healing.Single().Name);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GenerateDungeonLoot_Reward_PreservesTemplateProperties(bool armor)
    {
        _selectLast = armor;
        var template = _rewards[armor ? 1 : 0];
        var reward = Generate(0, 0).Single();

        Assert.AreNotSame(template, reward);
        Assert.AreEqual(template.GetType(), reward.GetType());
        Assert.AreEqual(template.Name, reward.Name);
        Assert.AreEqual(template.Description, reward.Description);
        Assert.AreEqual(template.Weight, reward.Weight);
        Assert.AreEqual(template.RequiredLevel, reward.RequiredLevel);
        Assert.AreEqual(template.ItemType, reward.ItemType);
        Assert.IsTrue(reward.Value > 0M);
        Assert.AreEqual(0, reward.Id);
        Assert.IsFalse(reward.IsCore);

        if (reward is Weapon weapon)
        {
            Assert.AreEqual(((Weapon)template).DamageType, weapon.DamageType);
            Assert.IsTrue(weapon.AttackPower > 0);
        }
        else if (reward is Armor rewardArmor)
        {
            Assert.AreEqual(((Armor)template).ArmorType, rewardArmor.ArmorType);
            Assert.IsTrue(rewardArmor.DefensePower > 0);
        }
    }

    [TestMethod]
    public void GenerateDungeonLoot_DoesNotMutateTemplateCollectionsOrDefinitions()
    {
        var templates = _rewards.Concat(_healing).Concat(_valuables).ToArray();
        var original = templates.Select(i => (i.Id, i.Name, i.RequiredLevel, i.Value, i.Durability, i.IsCore)).ToArray();

        Generate();
        Generate();

        CollectionAssert.AreEqual(templates, _rewards.Concat(_healing).Concat(_valuables).ToArray());
        CollectionAssert.AreEqual(original, templates.Select(i => (i.Id, i.Name, i.RequiredLevel, i.Value, i.Durability, i.IsCore)).ToArray());
    }

    [TestMethod]
    public void GenerateDungeonLoot_SeparateCalls_DoNotShareRuntimeItems()
    {
        var first = Generate().ToHashSet<Item>(ReferenceEqualityComparer.Instance);
        var second = Generate();
        Assert.IsFalse(first.Overlaps(second));
    }

    [TestMethod]
    public void GenerateDungeonLoot_DaoException_PropagatesWithoutGeneratingOtherCategories()
    {
        var error = new InvalidOperationException("DAO unavailable");
        _dao.Setup(d => d.GetDungeonReward(Level, ArchetypeType.Martial)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => Generate()));
        _dao.Verify(d => d.GetHealingConsumablesAtLevel(It.IsAny<int>()), Times.Never());
        _dao.Verify(d => d.GetValuablesAvailableAtLevel(It.IsAny<int>()), Times.Never());
    }
}
