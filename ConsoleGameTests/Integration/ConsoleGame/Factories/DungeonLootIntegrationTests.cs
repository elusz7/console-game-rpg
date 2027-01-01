using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Models.PlayableCharacters.Behaviors;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Factories;

// The original part owns TestClass, TestInitialize, TestCleanup, and the SQLite fixtures.
public partial class DungeonFactoryIntegrationTests
{
    private static List<Item> DungeonTreasure(Dungeon dungeon)
        => dungeon.Monsters.Where(m => m.Treasure != null).Select(m => m.Treasure!).ToList();

    private static List<Monster> RegularMonsters(Dungeon dungeon)
        => dungeon.Monsters.Where(m => m is not BossMonster && m is not EliteMonster).ToList();

    private void RemoveLootTemplates(Func<Item, bool> predicate)
    {
        _context.Items.RemoveRange(_context.Items.AsEnumerable().Where(predicate).ToList());
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    [TestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced, 1, 4, 6)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun, 1, 5, 9)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced, 2, 7, 13)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun, 3, 10, 19)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced, 3, 10, 19)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun, 4, 15, 29)]
    public void CreateDungeon_SizeAndBalance_GeneratesAndAssignsExpectedLoot(
        DungeonSize size, DungeonBalance balance, int expectedPotions, int minimumValuables, int maximumValuables)
    {
        var dungeon = CreateDungeon(size: size, balance: balance);
        var boss = dungeon.Monsters.OfType<BossMonster>().Single();
        var elites = dungeon.Monsters.OfType<EliteMonster>().ToList();
        var regulars = RegularMonsters(dungeon);
        var loot = DungeonTreasure(dungeon);

        Assert.IsTrue(boss.Treasure is Weapon or Armor);
        Assert.AreEqual(11, boss.Treasure!.RequiredLevel);
        Assert.AreEqual(expectedPotions, elites.Count(e => e.Treasure is Consumable));
        Assert.IsTrue(elites.All(e => e.Treasure == null || e.Treasure is Consumable { ConsumableType: ConsumableType.Health }));

        int valuableCount = regulars.Count(m => m.Treasure is Valuable);
        Assert.IsTrue(valuableCount >= minimumValuables && valuableCount <= maximumValuables,
            $"Expected {minimumValuables}–{maximumValuables} valuables, got {valuableCount}.");

        Assert.IsTrue(regulars.All(m => m.Treasure == null || m.Treasure is Valuable));
        Assert.AreEqual(1 + expectedPotions + valuableCount, loot.Count);
        Assert.AreEqual(1, loot.Count(i => i is Weapon or Armor));
        Assert.AreEqual(loot.Count, loot.Distinct<Item>(ReferenceEqualityComparer.Instance).Count());
        AssertValidMonsterAssignments(dungeon);
    }

    [TestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void CreateDungeon_WeaponsOnlyRewardPool_ProducesCompatibleBossWeapon(ArchetypeType archetype)
    {
        RemoveLootTemplates(i => i is Armor);
        var dungeon = CreateDungeon(archetypeType: archetype);
        var reward = dungeon.Monsters.OfType<BossMonster>().Single().Treasure;

        Assert.IsInstanceOfType<Weapon>(reward);
        var weapon = (Weapon)reward!;
        Assert.AreEqual(11, weapon.RequiredLevel);
        Assert.IsTrue(PlayerEquipmentManager.IsWeaponDamageTypeCompatible(archetype, weapon.DamageType));
    }

    [TestMethod]
    public void CreateDungeon_ArmorOnlyRewardPool_ProducesBossArmor()
    {
        RemoveLootTemplates(i => i is Weapon);
        var dungeon = CreateDungeon();
        var reward = dungeon.Monsters.OfType<BossMonster>().Single().Treasure;

        Assert.IsInstanceOfType<Armor>(reward);
        Assert.AreEqual(11, reward!.RequiredLevel);
    }

    [TestMethod]
    public void CreateDungeon_ExactRewardLevelMissing_FallsBackToHighestEligibleEquipment()
    {
        // The fixture normally has equipment at level 11 for a level-10 dungeon.
        // Removing this tier leaves level 9 as the highest compatible tier <= 11.
        RemoveLootTemplates(i => (i is Weapon or Armor) && i.RequiredLevel == 11);

        var dungeon = CreateDungeon();
        var reward = dungeon.Monsters.OfType<BossMonster>().Single().Treasure;

        Assert.IsNotNull(reward);
        Assert.IsTrue(reward is Weapon or Armor);
        Assert.AreEqual(9, reward.RequiredLevel);
    }

    [TestMethod]
    public void CreateDungeon_AboveEquipmentTemplateCap_StillGeneratesBossReward()
    {
        RemoveLootTemplates(i => (i is Weapon or Armor) && i.RequiredLevel > 9);

        var dungeon = CreateDungeon();
        var reward = dungeon.Monsters.OfType<BossMonster>().Single().Treasure;

        Assert.IsNotNull(reward);
        Assert.IsTrue(reward is Weapon or Armor);
        Assert.AreEqual(9, reward.RequiredLevel);
    }

    [TestMethod]
    public void CreateDungeon_NoEquipmentTemplates_GeneratesOtherLootWithoutBossReward()
    {
        RemoveLootTemplates(i => i is Weapon or Armor);
        var dungeon = CreateDungeon();

        Assert.IsNull(dungeon.Monsters.OfType<BossMonster>().Single().Treasure);
        Assert.AreEqual(1, dungeon.Monsters.OfType<EliteMonster>().Count(e => e.Treasure is Consumable));
        Assert.IsTrue(RegularMonsters(dungeon).Count(m => m.Treasure is Valuable) is >= 4 and <= 6);
        Assert.IsFalse(DungeonTreasure(dungeon).Any(i => i is Weapon or Armor));
    }

    [TestMethod]
    public void CreateDungeon_NoHealingTemplates_DoesNotAssignNonHealingConsumables()
    {
        RemoveLootTemplates(i => i is Consumable { ConsumableType: ConsumableType.Health });
        var dungeon = CreateDungeon();

        Assert.IsTrue(dungeon.Monsters.OfType<EliteMonster>().All(e => e.Treasure == null));
        Assert.IsTrue(dungeon.Monsters.OfType<BossMonster>().Single().Treasure is Weapon or Armor);
        Assert.IsTrue(RegularMonsters(dungeon).Count(m => m.Treasure is Valuable) is >= 4 and <= 6);
        Assert.IsFalse(DungeonTreasure(dungeon).Any(i => i is Consumable));
    }

    [TestMethod]
    public void CreateDungeon_NoValuableTemplates_DoesNotAssignLootToRegularMonsters()
    {
        RemoveLootTemplates(i => i is Valuable);
        var dungeon = CreateDungeon();

        Assert.IsTrue(RegularMonsters(dungeon).All(m => m.Treasure == null));
        Assert.IsTrue(dungeon.Monsters.OfType<BossMonster>().Single().Treasure is Weapon or Armor);
        Assert.AreEqual(1, dungeon.Monsters.OfType<EliteMonster>().Count(e => e.Treasure is Consumable));
        Assert.IsFalse(DungeonTreasure(dungeon).Any(i => i is Valuable));
    }

    [TestMethod]
    public void CreateDungeon_EmptyItemDatabase_GeneratesDungeonWithoutTreasure()
    {
        RemoveLootTemplates(_ => true);
        var dungeon = CreateDungeon();

        Assert.AreEqual(16, dungeon.Monsters.Count);
        Assert.AreEqual(0, DungeonTreasure(dungeon).Count);
        Assert.AreEqual(0, dungeon.Merchant.GetMerchantItems().Count);
        AssertValidMonsterAssignments(dungeon);
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(15)]
    public void CreateDungeon_Treasure_UsesEligibleCoreTemplatesAndRuntimeInstances(int level)
    {
        var dungeon = CreateDungeon(level: level);
        var templates = _context.Items.AsNoTracking().Where(i => i.IsCore).ToList();
        var loot = DungeonTreasure(dungeon);

        Assert.IsTrue(loot.Count > 0);

        foreach (var monster in dungeon.Monsters.Where(m => m.Treasure != null))
        {
            var item = monster.Treasure!;
            Assert.AreEqual(0, item.Id);
            Assert.IsFalse(item.IsCore);
            Assert.IsNull(item.InventoryId);
            Assert.AreSame(monster, item.Monster);
            Assert.IsTrue(item.Value > 0M);
            Assert.IsTrue(item.RequiredLevel > 0);

            var template = templates.Single(t => t.Name == item.Name && t.GetType() == item.GetType());
            Assert.AreNotSame(template, item);
            Assert.AreEqual(template.RequiredLevel, item.RequiredLevel);
            Assert.AreEqual(template.Description, item.Description);

            switch (item)
            {
                case Weapon weapon:
                    Assert.IsInstanceOfType<BossMonster>(monster);
                    Assert.IsTrue(weapon.AttackPower > 0);
                    Assert.IsTrue(PlayerEquipmentManager.IsWeaponDamageTypeCompatible(ArchetypeType.Martial, weapon.DamageType));
                    Assert.AreEqual(((Weapon)template).DamageType, weapon.DamageType);
                    break;
                case Armor armor:
                    Assert.IsInstanceOfType<BossMonster>(monster);
                    Assert.IsTrue(armor.DefensePower > 0);
                    Assert.AreEqual(((Armor)template).ArmorType, armor.ArmorType);
                    break;
                case Consumable potion:
                    Assert.IsInstanceOfType<EliteMonster>(monster);
                    Assert.AreEqual(ConsumableType.Health, potion.ConsumableType);
                    Assert.IsTrue(potion.Power > 0);
                    Assert.IsTrue(potion.RequiredLevel <= level);
                    break;
                case Valuable:
                    Assert.IsFalse(monster is BossMonster or EliteMonster);
                    Assert.IsTrue(item.RequiredLevel <= level);
                    break;
                default:
                    Assert.Fail($"Unexpected item type {item.GetType().Name}");
                    break;
            }
        }

        var bossReward = dungeon.Monsters.OfType<BossMonster>().Single().Treasure;
        Assert.IsNotNull(bossReward);
        Assert.IsTrue(bossReward.RequiredLevel <= level + 1);
        Assert.AreEqual(loot.Count, loot.Distinct<Item>(ReferenceEqualityComparer.Instance).Count());
    }

    [TestMethod]
    public void CreateDungeon_NonCoreItemTemplates_AreNotUsedForTreasure()
    {
        var custom = (Weapon)CreateItem("Non-core future reward", 11, 999, TestItemType.Weapon);
        custom.DamageType = DamageType.Martial;
        custom.IsCore = false;
        // Remove all eligible core equipment, leaving only the non-core candidate.
        RemoveLootTemplates(i => i is Weapon or Armor);
        _context.Items.Add(custom);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var dungeon = CreateDungeon();

        Assert.IsNull(dungeon.Monsters.OfType<BossMonster>().Single().Treasure);
        Assert.IsFalse(DungeonTreasure(dungeon).Any(i => i.Name == custom.Name));
    }

    [TestMethod]
    public void CreateDungeon_TreasureAndMerchantStock_AreIndependentRuntimeItems()
    {
        var dungeon = CreateDungeon(size: DungeonSize.Large);
        var treasure = DungeonTreasure(dungeon).ToHashSet<Item>(ReferenceEqualityComparer.Instance);
        var merchantStock = dungeon.Merchant.GetMerchantItems();

        Assert.IsTrue(treasure.Count > 0);
        Assert.IsTrue(merchantStock.Count > 0);
        Assert.IsFalse(treasure.Overlaps(merchantStock));
        Assert.IsTrue(merchantStock.All(i => i.Monster == null));
    }

    [TestMethod]
    public void CreateDungeon_MultipleDungeons_DoNotShareOrMutateTreasure()
    {
        var first = CreateDungeon();
        var firstItems = DungeonTreasure(first);
        var original = firstItems.Select(i => (i, i.Monster, i.Name, i.Value)).ToArray();
        var second = CreateDungeon();

        var secondItems = DungeonTreasure(second).ToHashSet<Item>(ReferenceEqualityComparer.Instance);
        Assert.IsFalse(secondItems.Overlaps(firstItems));

        CollectionAssert.AreEqual(original, DungeonTreasure(first).Select(i => (i, i.Monster, i.Name, i.Value)).ToArray());

        var firstReward = first.Monsters.OfType<BossMonster>().Single().Treasure!;
        var secondReward = second.Monsters.OfType<BossMonster>().Single().Treasure!;
        var originalSecondName = secondReward.Name;
        firstReward.Name = "Changed first reward";

        Assert.AreEqual(originalSecondName, secondReward.Name);
        Assert.AreNotSame(firstReward, secondReward);
    }

    [TestMethod]
    public void CreateDungeon_RuntimeTreasure_DoesNotModifyOrInsertPersistedItemDefinitions()
    {
        var original = _context.Items.AsNoTracking().OrderBy(i => i.Id)
            .Select(i => new { i.Id, i.Name, i.RequiredLevel, i.Value, i.Durability, i.IsCore, i.InventoryId })
            .ToArray();

        var dungeon = CreateDungeon();
        var loot = DungeonTreasure(dungeon);

        Assert.IsTrue(loot.Count > 0);
        var trackedItems = _context.ChangeTracker.Entries<Item>()
            .Select(e => e.Entity).ToHashSet<Item>(ReferenceEqualityComparer.Instance);

        Assert.IsFalse(trackedItems.Overlaps(loot));

        foreach (var item in loot)
        {
            item.Name = "Modified runtime treasure";
            item.Value += 100M;
        }

        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persisted = _context.Items.AsNoTracking().OrderBy(i => i.Id)
            .Select(i => new { i.Id, i.Name, i.RequiredLevel, i.Value, i.Durability, i.IsCore, i.InventoryId })
            .ToArray();

        CollectionAssert.AreEqual(original, persisted);
    }
}
