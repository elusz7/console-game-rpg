using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class ProductionPersistenceTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _context = new GameContext(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Player SeedPlayer(string name, params Item[] items)
    {
        var inventory = CreateInventory(100);
        inventory.Capacity = 100;
        inventory.Items.AddRange(items);
        var player = CreatePlayer(name, CreateArchetype($"{name} Archetype", ArchetypeType.Martial), inventory);
        _context.Players.Add(player);
        _context.SaveChanges();
        return player;
    }

    private (Player Player, Item First, Item? Second, InventoryRune Stack) SeedRunedItems(bool armor, bool shared)
    {
        var type = armor ? TestItemType.Armor : TestItemType.Weapon;
        var first = CreateItem("First equipment", 1, 10, type);
        var second = shared ? CreateItem("Second equipment", 1, 10, type) : null;
        ((IEquippable)first).Equip();
        var player = SeedPlayer("Hero", second == null ? new[] { first } : new[] { first, second! });
        var rune = CreateRune("Rune", 2, ElementType.Fire, RarityLevel.Common, armor ? TestRuneType.Armor : TestRuneType.Weapon);
        var stack = new InventoryRune { Inventory = player.Inventory, Rune = rune, Tier = 1, Quantity = shared ? 3 : 1 };
        _context.InventoryRunes.Add(stack);
        _context.SaveChanges();

        foreach (var item in player.Inventory.Items)
        {
            _context.EquippedRunes.Add(new EquippedRune
            {
                InventoryRune = stack, InventoryId = stack.InventoryId, RuneId = stack.RuneId,
                Tier = 1, Weapon = item as Weapon, Armor = item as Armor
            });
        }

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return (player, first, second, stack);
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low, "Monster")]
    [DataRow(ThreatLevel.Medium, "Monster")]
    [DataRow(ThreatLevel.High, "Monster")]
    [DataRow(ThreatLevel.Elite, "EliteMonster")]
    [DataRow(ThreatLevel.Boss, "BossMonster")]
    public void AddMonster_DefinitionFactory_PersistsCorrectConcreteTypeAndClassification(ThreatLevel threat, string discriminator)
    {
        var monster = MonsterDefinitionRules.Create(threat);
        monster.Name = "Test monster";
        monster.Description = "A definition";
        monster.Level = 3;
        monster.Mythos = MythosType.Primordial;
        monster.CreatureFamily = CreatureFamily.Beast;
        monster.DamageType = DamageType.Hybrid;
        new MonsterDao(_context).AddMonster(monster);
        _context.ChangeTracker.Clear();

        var actual = _context.Monsters.Single(m => m.Id == monster.Id);
        Assert.AreEqual(discriminator, actual.GetType().Name);
        Assert.AreEqual(discriminator, actual.MonsterType);
        Assert.AreEqual(threat, actual.ThreatLevel);
        Assert.AreEqual(MythosType.Primordial, actual.Mythos);
        Assert.AreEqual(CreatureFamily.Beast, actual.CreatureFamily);
        Assert.AreEqual(DamageType.Hybrid, actual.DamageType);
    }

    [TestMethod]
    public void AddMonster_IncompatibleThreatLevel_RejectsPersistence()
    {
        var monster = CreateMonster("Invalid", ThreatLevel.Boss, DamageType.Martial, TestMonsterType.Common);
        Assert.ThrowsException<InvalidOperationException>(() => new MonsterDao(_context).AddMonster(monster));
        Assert.IsFalse(_context.Monsters.Any());
    }

    [TestMethod]
    public void AddMonster_IncorrectExplicitDiscriminator_RejectsPersistence()
    {
        var monster = MonsterDefinitionRules.Create(ThreatLevel.Low);
        monster.Name = "Invalid";
        monster.Description = "Invalid discriminator";
        monster.MonsterType = "EliteMonster";
        Assert.ThrowsException<InvalidOperationException>(() => new MonsterDao(_context).AddMonster(monster));
        Assert.IsFalse(_context.Monsters.Any());
    }

    [TestMethod]
    public void UpdateMonster_CrossTypeThreatChange_RejectsAndPreservesRecord()
    {
        var monster = CreateMonster("Monster", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var dao = new MonsterDao(_context);
        dao.AddMonster(monster);
        monster.ThreatLevel = ThreatLevel.Elite;
        Assert.ThrowsException<InvalidOperationException>(() => dao.UpdateMonster(monster));
        Assert.AreEqual(ThreatLevel.Low, _context.Monsters.Single(m => m.Id == monster.Id).ThreatLevel);
    }

    [TestMethod]
    public void UpdateMonster_DetachedDifferentSubtype_RejectsConversion()
    {
        var monster = CreateMonster("Monster", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var dao = new MonsterDao(_context);
        dao.AddMonster(monster);
        _context.ChangeTracker.Clear();
        var replacement = CreateMonster("Replacement", ThreatLevel.Boss, DamageType.Martial, TestMonsterType.Boss);
        replacement.Id = monster.Id;
        Assert.ThrowsException<InvalidOperationException>(() => dao.UpdateMonster(replacement));
        Assert.AreEqual("Monster", _context.Monsters.Single(m => m.Id == monster.Id).MonsterType);
    }

    [TestMethod]
    public void RoomExists_CaseInsensitiveExactMatch_UsesProviderCompatibleQuery()
    {
        var room = CreateRoom("Crystal Hall");
        _context.Rooms.Add(room);
        _context.SaveChanges();
        var dao = new RoomDao(_context);
        Assert.IsTrue(dao.RoomExists("cRyStAl hAlL"));
        Assert.IsFalse(dao.RoomExists("Crystal"));
    }

    [TestMethod]
    public void GetAvailableItems_ExcludesCoreTemplatesAndMonsterTreasure()
    {
        var player = SeedPlayer("Hero");
        var core = CreateItem("Core sword", 1, 10, TestItemType.Weapon);
        core.IsCore = true;
        var treasure = CreateItem("Treasure", 1, 10, TestItemType.Valuable);
        var monster = CreateMonster("Guardian", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        monster.Treasure = treasure;
        var free = CreateItem("Free sword", 1, 10, TestItemType.Weapon);
        _context.Items.AddRange(core, free);
        _context.Monsters.Add(monster);
        _context.SaveChanges();

        var dao = new InventoryDao(_context);
        CollectionAssert.AreEqual(new[] { free.Id }, dao.GetAvailableItems(player).Select(i => i.Id).ToArray());
        Assert.ThrowsException<InventoryException>(() => dao.AddItemToInventory(player.Id, core.Id));
        Assert.ThrowsException<InventoryException>(() => dao.AddItemToInventory(player.Id, treasure.Id));
        Assert.IsNull(_context.Items.Single(i => i.Id == core.Id).InventoryId);
        Assert.IsNotNull(_context.Items.Single(i => i.Id == treasure.Id).MonsterId);
    }

    [TestMethod]
    public void AddItemToInventory_AvailableEquipment_TransfersOwnershipWithoutChangingGold()
    {
        var player = SeedPlayer("Hero");
        var weapon = (Weapon)CreateItem("Free sword", 1, 10, TestItemType.Weapon);
        weapon.Equip();
        _context.Items.Add(weapon);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        new InventoryDao(_context).AddItemToInventory(player.Id, weapon.Id);
        _context.ChangeTracker.Clear();
        var saved = _context.Items.OfType<Weapon>().Single(w => w.Id == weapon.Id);
        Assert.AreEqual(player.Inventory.Id, saved.InventoryId);
        Assert.IsFalse(saved.IsEquipped());
        Assert.AreEqual(100M, _context.Inventories.Single(i => i.Id == player.Inventory.Id).Gold);
    }

    [TestMethod]
    public void AddItemToInventory_AlreadyOwnedItem_RejectsTransfer()
    {
        var item = CreateItem("Sword", 1, 10, TestItemType.Weapon);
        var owner = SeedPlayer("Owner", item);
        var other = SeedPlayer("Other");
        _context.ChangeTracker.Clear();
        Assert.ThrowsException<InventoryException>(() => new InventoryDao(_context).AddItemToInventory(other.Id, item.Id));
        Assert.AreEqual(owner.Inventory.Id, _context.Items.Single(i => i.Id == item.Id).InventoryId);
    }

    [TestMethod]
    public void AddItemToInventory_OverCapacity_RejectsTransfer()
    {
        var player = SeedPlayer("Hero");
        var item = CreateItem("Heavy sword", 1, 10, TestItemType.Weapon);
        item.Weight = 101;
        _context.Items.Add(item);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        Assert.ThrowsException<OverweightException>(() => new InventoryDao(_context).AddItemToInventory(player.Id, item.Id));
        Assert.IsNull(_context.Items.Single(i => i.Id == item.Id).InventoryId);
    }

    [TestMethod]
    public void RemoveItemFromInventory_ItemOwnedByOtherPlayer_RejectsRemoval()
    {
        var item = CreateItem("Sword", 1, 10, TestItemType.Weapon);
        var owner = SeedPlayer("Owner", item);
        var other = SeedPlayer("Other");
        _context.ChangeTracker.Clear();

        Assert.ThrowsException<ItemNotFoundException>(() => new InventoryDao(_context).RemoveItemFromInventory(other.Id, item.Id));
        Assert.AreEqual(owner.Inventory.Id, _context.Items.Single(i => i.Id == item.Id).InventoryId);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RemoveItemFromInventory_LastRuneCopy_ReleasesEquipmentAndDestroysStack(bool armor)
    {
        var (player, first, _, stack) = SeedRunedItems(armor, false);
        new InventoryDao(_context).RemoveItemFromInventory(player.Id, first.Id);
        _context.ChangeTracker.Clear();

        var saved = _context.Items.Single(i => i.Id == first.Id);
        Assert.IsNull(saved.InventoryId);
        Assert.IsFalse(((IEquippable)saved).IsEquipped());
        Assert.IsFalse(_context.EquippedRunes.Any(e => e.InventoryId == player.Inventory.Id));
        Assert.IsFalse(_context.InventoryRunes.Any(r => r.InventoryId == player.Inventory.Id));
        Assert.IsTrue(_context.Runes.Any(r => r.Id == stack.RuneId));
        Assert.AreEqual(100M, _context.Inventories.Single(i => i.Id == player.Inventory.Id).Gold);
    }

    [TestMethod]
    public void RemoveItemFromInventory_SharedRuneStack_ConsumesExactlyOneCopy()
    {
        var (player, first, second, _) = SeedRunedItems(false, true);
        new InventoryDao(_context).RemoveItemFromInventory(player.Id, first.Id);
        _context.ChangeTracker.Clear();

        var saved = _context.InventoryRunes.Include(r => r.EquippedRunes).Single(r => r.InventoryId == player.Inventory.Id);
        Assert.AreEqual(2, saved.Quantity);
        Assert.AreEqual(1, saved.EquippedRunes.Count);
        Assert.AreEqual(second!.Id, saved.EquippedRunes.Single().WeaponId);
        Assert.IsNull(_context.Items.Single(i => i.Id == first.Id).InventoryId);
    }

    [TestMethod]
    public void RemoveItemFromInventory_DatabaseFailure_RollsBackOwnershipAndRuneConsumption()
    {
        var (player, first, _, _) = SeedRunedItems(false, false);
        _context.Database.ExecuteSqlRaw("CREATE TRIGGER RejectRelease BEFORE UPDATE OF InventoryId ON Items WHEN NEW.InventoryId IS NULL BEGIN SELECT RAISE(ABORT, 'Release rejected'); END;");

        Assert.ThrowsException<DbUpdateException>(() => new InventoryDao(_context).RemoveItemFromInventory(player.Id, first.Id));
        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
        Assert.AreEqual(player.Inventory.Id, _context.Items.Single(i => i.Id == first.Id).InventoryId);
        Assert.AreEqual(1, _context.InventoryRunes.Single(r => r.InventoryId == player.Inventory.Id).Quantity);
        Assert.IsTrue(_context.EquippedRunes.Any(e => e.WeaponId == first.Id));
    }
}
