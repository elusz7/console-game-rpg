using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Models.DungeonTests;

[TestClass]
public class DungeonLootAssignmentTests
{
    private Mock<IRandomProvider> _random = null!;
    private Dungeon _dungeon = null!;
    private BossMonster _boss = null!;
    private List<EliteMonster> _elites = null!;
    private List<Monster> _regulars = null!;

    [TestInitialize]
    public void Initialize()
    {
        _random = new Mock<IRandomProvider>();
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);

        _boss = (BossMonster)CreateMonster("Boss", ThreatLevel.Boss, DamageType.Martial, TestMonsterType.Boss);
        _elites = Enumerable.Range(1, 3).Select(i => (EliteMonster)CreateMonster(
            $"Elite {i}", ThreatLevel.Elite, DamageType.Martial, TestMonsterType.Elite)).ToList();
        _regulars = Enumerable.Range(1, 5).Select(i => CreateMonster($"Regular {i}",
            new[] { ThreatLevel.Low, ThreatLevel.Medium, ThreatLevel.High }[(i - 1) % 3],
            DamageType.Martial, TestMonsterType.Common)).ToList();

        _dungeon = new Dungeon(_random.Object)
        {
            Monsters = [_boss, .. _elites, .. _regulars]
        };
    }

    private static Item Reward(bool armor = false) => CreateItem("Reward", 11, 20,
        armor ? TestItemType.Armor : TestItemType.Weapon, armor: ArmorType.Chest);

    private static Item Potion(ConsumableType type = ConsumableType.Health)
        => CreateItem("Potion", 10, 20, TestItemType.Consumable, consumable: type);

    private static Item Gem() => CreateItem("Ruby", 10, 20, TestItemType.Valuable);

    private void AssertAssignments(params Item[] items)
    {
        var assigned = _dungeon.Monsters.Where(m => m.Treasure != null).ToList();
        Assert.AreEqual(items.Length, assigned.Count);
        Assert.AreEqual(items.Length, assigned.Select(m => m.Treasure!).Distinct<Item>(ReferenceEqualityComparer.Instance).Count());

        var assignedItems = assigned.Select(m => m.Treasure!).ToHashSet<Item>(ReferenceEqualityComparer.Instance);
        Assert.IsTrue(assignedItems.SetEquals(items));

        foreach (var monster in assigned)
            Assert.AreSame(monster, monster.Treasure!.Monster);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AssignItemsToMonsters_Equipment_IsAssignedOnlyToBoss(bool armor)
    {
        var reward = Reward(armor);
        _dungeon.AssignItemsToMonsters([reward]);

        Assert.AreSame(reward, _boss.Treasure);
        AssertAssignments(reward);
    }

    [TestMethod]
    public void AssignItemsToMonsters_Potions_AreAssignedToDistinctElites()
    {
        var potions = new[] { Potion(), Potion() };
        _dungeon.AssignItemsToMonsters([.. potions]);

        Assert.AreEqual(2, _elites.Count(e => e.Treasure is Consumable));
        Assert.IsNull(_boss.Treasure);
        Assert.IsTrue(_regulars.All(m => m.Treasure == null));
        AssertAssignments(potions);
    }

    [TestMethod]
    public void AssignItemsToMonsters_Valuables_AreAssignedToDistinctRegularMonsters()
    {
        var gems = new[] { Gem(), Gem(), Gem() };
        _dungeon.AssignItemsToMonsters([.. gems]);

        Assert.AreEqual(3, _regulars.Count(m => m.Treasure is Valuable));
        Assert.IsNull(_boss.Treasure);
        Assert.IsTrue(_elites.All(m => m.Treasure == null));
        AssertAssignments(gems);
    }

    [TestMethod]
    public void AssignItemsToMonsters_MixedLoot_DistributesByCategoryRegardlessOfInputOrder()
    {
        var reward = Reward();
        var potions = new[] { Potion(), Potion() };
        var gems = new[] { Gem(), Gem(), Gem() };
        List<Item> loot = [gems[0], potions[0], reward, gems[1], potions[1], gems[2]];
        var originalLoot = loot.ToArray();
        var originalMonsters = _dungeon.Monsters.ToArray();

        _dungeon.AssignItemsToMonsters(loot);

        Assert.AreSame(reward, _boss.Treasure);
        Assert.AreEqual(2, _elites.Count(e => e.Treasure is Consumable));
        Assert.AreEqual(3, _regulars.Count(m => m.Treasure is Valuable));
        AssertAssignments(originalLoot);
        CollectionAssert.AreEqual(originalLoot, loot.ToArray());
        CollectionAssert.AreEqual(originalMonsters, _dungeon.Monsters.ToArray());
    }

    [TestMethod]
    public void AssignItemsToMonsters_LastRandomIndex_SelectsLastEligibleRecipients()
    {
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => max - 1);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int max) => max - 1);
        var potion = Potion();
        var gem = Gem();

        _dungeon.AssignItemsToMonsters([potion, gem]);

        Assert.AreSame(potion, _elites.Last().Treasure);
        Assert.AreSame(gem, _regulars.Last().Treasure);
        AssertAssignments(potion, gem);
    }

    [TestMethod]
    public void AssignItemsToMonsters_FullEligiblePopulation_AssignsEveryItemExactlyOnce()
    {
        List<Item> loot = [Reward(), .. _elites.Select(_ => Potion()), .. _regulars.Select(_ => Gem())];
        _dungeon.AssignItemsToMonsters(loot);

        Assert.IsTrue(_dungeon.Monsters.All(m => m.Treasure != null));
        AssertAssignments(loot.ToArray());
    }

    [TestMethod]
    public void AssignItemsToMonsters_EmptyLoot_LeavesAllMonstersWithoutTreasure()
    {
        _dungeon.AssignItemsToMonsters([]);

        AssertAssignments();
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AssignItemsToMonsters_NoElitesOrRegulars_AllowsBossRewardOnly()
    {
        _dungeon.Monsters = [_boss];
        var reward = Reward();

        _dungeon.AssignItemsToMonsters([reward]);

        Assert.AreSame(reward, _boss.Treasure);
        AssertAssignments(reward);
    }

    [TestMethod]
    public void AssignItemsToMonsters_NullLoot_RejectsWithoutAssignment()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _dungeon.AssignItemsToMonsters(null!));
        AssertAssignments();
    }

    [TestMethod]
    public void AssignItemsToMonsters_NoBoss_RejectsWithoutAssignment()
    {
        _dungeon.Monsters.RemoveAll(m => m is BossMonster);
        Assert.ThrowsException<InvalidOperationException>(() => _dungeon.AssignItemsToMonsters([Reward(), Gem()]));
        AssertAssignments();
    }

    [TestMethod]
    public void AssignItemsToMonsters_MultipleBosses_RejectsWithoutAssignment()
    {
        _dungeon.Monsters.Add(CreateMonster("Second Boss", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss));
        Assert.ThrowsException<InvalidOperationException>(() => _dungeon.AssignItemsToMonsters([Reward(), Gem()]));
        AssertAssignments();
    }

    [TestMethod]
    public void AssignItemsToMonsters_MultipleBossRewards_RejectsWithoutPartialAssignment()
    {
        Assert.ThrowsException<InvalidOperationException>(() => _dungeon.AssignItemsToMonsters([Reward(), Reward(true), Gem()]));
        AssertAssignments();
    }

    [TestMethod]
    [DataRow(ConsumableType.Resource)]
    [DataRow(ConsumableType.Durability)]
    public void AssignItemsToMonsters_NonHealingConsumable_RejectsWithoutPartialAssignment(ConsumableType type)
    {
        Assert.ThrowsException<InvalidOperationException>(() => _dungeon.AssignItemsToMonsters([Reward(), Potion(type)]));
        AssertAssignments();
    }

    [TestMethod]
    public void AssignItemsToMonsters_TooManyPotions_RejectsWithoutPartialAssignment()
    {
        List<Item> loot = [Reward(), .. Enumerable.Range(0, _elites.Count + 1).Select(_ => Potion())];
        Assert.ThrowsException<InvalidOperationException>(() => _dungeon.AssignItemsToMonsters(loot));
        AssertAssignments();
    }

    [TestMethod]
    public void AssignItemsToMonsters_TooManyValuables_RejectsWithoutPartialAssignment()
    {
        List<Item> loot = [Reward(), Potion(), .. Enumerable.Range(0, _regulars.Count + 1).Select(_ => Gem())];
        Assert.ThrowsException<InvalidOperationException>(() => _dungeon.AssignItemsToMonsters(loot));
        AssertAssignments();
    }

    [TestMethod]
    public void AssignItemsToMonsters_DuplicateItemReference_RejectsWithoutPartialAssignment()
    {
        var gem = Gem();
        Assert.ThrowsException<InvalidOperationException>(() => _dungeon.AssignItemsToMonsters([Reward(), gem, gem]));
        AssertAssignments();
    }

    [TestMethod]
    public void AssignItemsToMonsters_ExistingTreasure_RejectsWithoutOverwritingOrPartialAssignment()
    {
        var existing = Gem();
        _regulars[0].SetLoot(existing);

        Assert.ThrowsException<InvalidOperationException>(() => _dungeon.AssignItemsToMonsters([Reward(), Potion(), Gem()]));

        Assert.AreSame(existing, _regulars[0].Treasure);
        AssertAssignments(existing);
    }

    [TestMethod]
    public void AssignItemsToMonsters_RepeatedAssignment_RejectsWithoutReplacingExistingLoot()
    {
        var reward = Reward();
        var potion = Potion();
        _dungeon.AssignItemsToMonsters([reward, potion]);

        Assert.ThrowsException<InvalidOperationException>(() => _dungeon.AssignItemsToMonsters([Reward(true), Gem()]));

        Assert.AreSame(reward, _boss.Treasure);
        AssertAssignments(reward, potion);
    }
}
