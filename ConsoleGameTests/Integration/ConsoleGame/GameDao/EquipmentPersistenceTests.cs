using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class EquipmentPersistenceTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private ItemDao _itemDao = null!;
    private PlayerDao _playerDao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();

        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);
        _context.Database.EnsureCreated();
        _itemDao = new ItemDao(_context);
        _playerDao = new PlayerDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Gameplay Equipment Persistence

    [TestMethod]
    public void EquippedWeapon_RemainsEquippedAfterDatabaseReload()
    {
        var weapon = CreateEquipment("Sword", TestItemType.Weapon);
        var player = SeedPlayerWithItem(weapon);

        AssertEquipmentState(player, weapon.Id, false);

        player.Equip(player.Inventory.Items.Single(i => i.Id == weapon.Id));
        _playerDao.SavePlayerState(player);

        var saved = ReloadPlayer(player.Id);
        AssertEquipmentState(saved, weapon.Id, true);
    }

    [TestMethod]
    public void EquippedArmor_RemainsEquippedAfterDatabaseReload()
    {
        var armor = CreateEquipment("Helmet", TestItemType.Armor, level: 5, armorType: ArmorType.Head);
        var player = SeedPlayerWithItem(armor);

        AssertEquipmentState(player, armor.Id, false);

        player.Equip(player.Inventory.Items.Single(i => i.Id == armor.Id));
        _playerDao.SavePlayerState(player);

        var saved = ReloadPlayer(player.Id);
        AssertEquipmentState(saved, armor.Id, true);
        Assert.AreEqual(ArmorType.Head, saved.Inventory.Items.OfType<Armor>().Single().ArmorType);
    }

    [TestMethod]
    public void UnequippedWeapon_RemainsUnequippedAfterDatabaseReload()
    {
        var weapon = CreateEquipment("Sword", TestItemType.Weapon);
        var player = SeedPlayerWithItem(weapon);

        // Persist a genuine equipped state before testing unequipping.
        player.Equip(player.Inventory.Items.Single(i => i.Id == weapon.Id));
        _playerDao.SavePlayerState(player);

        var equipped = ReloadPlayer(player.Id);
        AssertEquipmentState(equipped, weapon.Id, true);

        equipped.Unequip(equipped.Inventory.Items.Single(i => i.Id == weapon.Id));
        _playerDao.SavePlayerState(equipped);

        var saved = ReloadPlayer(player.Id);
        AssertEquipmentState(saved, weapon.Id, false);
    }

    [TestMethod]
    public void UnequippedArmor_RemainsUnequippedAfterDatabaseReload()
    {
        var armor = CreateEquipment("Vambrace", TestItemType.Armor, armorType: ArmorType.Arms);
        var player = SeedPlayerWithItem(armor);

        player.Equip(player.Inventory.Items.Single(i => i.Id == armor.Id));
        _playerDao.SavePlayerState(player);

        var equipped = ReloadPlayer(player.Id);
        AssertEquipmentState(equipped, armor.Id, true);

        equipped.Unequip(equipped.Inventory.Items.Single(i => i.Id == armor.Id));
        _playerDao.SavePlayerState(equipped);

        var saved = ReloadPlayer(player.Id);
        AssertEquipmentState(saved, armor.Id, false);
        Assert.AreEqual(ArmorType.Arms, saved.Inventory.Items.OfType<Armor>().Single().ArmorType);
    }

    #endregion

    #region Administrative Definition Boundary

    [TestMethod]
    public void NewWeapon_DefaultsToUnequippedAfterDatabaseReload()
    {
        var weapon = CreateEquipment("Lance", TestItemType.Weapon);
        _itemDao.AddItem(weapon);

        _context.ChangeTracker.Clear();

        var saved = _context.Items.AsNoTracking().OfType<Weapon>().Single(i => i.Id == weapon.Id);
        Assert.IsFalse(saved.IsEquipped());
        Assert.IsNull(saved.InventoryId);
        Assert.IsNull(saved.MonsterId);
        Assert.AreEqual(Item.MAX_DURABILITY, saved.Durability);
    }

    [TestMethod]
    public void NewArmor_DefaultsToUnequippedAfterDatabaseReload()
    {
        var armor = CreateEquipment("Shin Guards", TestItemType.Armor, armorType: ArmorType.Legs);
        _itemDao.AddItem(armor);

        _context.ChangeTracker.Clear();

        var saved = _context.Items.AsNoTracking().OfType<Armor>().Single(i => i.Id == armor.Id);
        Assert.IsFalse(saved.IsEquipped());
        Assert.IsNull(saved.InventoryId);
        Assert.IsNull(saved.MonsterId);
        Assert.AreEqual(Item.MAX_DURABILITY, saved.Durability);
        Assert.AreEqual(ArmorType.Legs, saved.ArmorType);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void UpdateItem_EquipOrUnequipThroughDefinitionDao_RejectsAndPreservesPersistedState(bool armor, bool initiallyEquipped)
    {
        var item = CreateEquipment(armor ? "Helmet" : "Sword", armor ? TestItemType.Armor : TestItemType.Weapon);
        var player = SeedPlayerWithItem(item);

        if (initiallyEquipped)
        {
            player.Equip(player.Inventory.Items.Single(i => i.Id == item.Id));
            _playerDao.SavePlayerState(player);
        }

        _context.ChangeTracker.Clear();

        // Simulate an invalid administrative attempt to modify the equipment flag.
        var trackedItem = _context.Items.Single(i => i.Id == item.Id);
        var trackedEquipment = (IEquippable)trackedItem;
        Assert.AreEqual(initiallyEquipped, trackedEquipment.IsEquipped());

        if (initiallyEquipped)
            trackedEquipment.Unequip();
        else
            trackedEquipment.Equip();

        var ex = Assert.ThrowsException<InvalidOperationException>(() => _itemDao.UpdateItem(trackedItem));
        StringAssert.Contains(ex.Message, "equipped state");

        // Do not clear the tracker before this save: rejected runtime mutations
        // must not be written by a subsequent unrelated SaveChanges call.
        _context.SaveChanges();

        var saved = ReloadPlayer(player.Id);
        AssertEquipmentState(saved, item.Id, initiallyEquipped);
    }

    #endregion

    #region Helpers

    private static Item CreateEquipment(string name, TestItemType type, int level = 1, ArmorType armorType = ArmorType.Head)
    {
        var item = CreateItem(name, level, 10, type, armorType);
        item.Durability = Item.MAX_DURABILITY;
        item.Weight = 1M;
        return item;
    }

    private Player SeedPlayerWithItem(Item item)
    {
        var archetype = CreateArchetype("Equipment Test Warrior", ArchetypeType.Martial);
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();

        var player = CreatePlayer("Equipment Test Hero", archetype, CreateInventory(100));
        player.ArchetypeId = archetype.Id;
        player.Level = Math.Max(1, item.RequiredLevel);
        player.MaxHealth = 100;
        player.Inventory.Player = player;
        player.Inventory.AddItem(item);

        _playerDao.AddPlayer(player);

        Assert.IsTrue(player.Id > 0);
        Assert.IsTrue(item.Id > 0);
        return ReloadPlayer(player.Id);
    }

    private Player ReloadPlayer(int playerId)
    {
        _context.ChangeTracker.Clear();
        var player = _playerDao.GetPlayerByIdNoTracking(playerId);
        Assert.IsNotNull(player);
        return player;
    }

    private static void AssertEquipmentState(Player player, int itemId, bool equipped)
    {
        // Verify persisted item identity and ownership, as well as the runtime
        // Equipment list reconstructed from the saved flag.
        var item = player.Inventory.Items.Single(i => i.Id == itemId);
        var equipment = (IEquippable)item;

        Assert.AreEqual(equipped, equipment.IsEquipped());
        Assert.AreEqual(equipped, player.Equipment.Contains(equipment));
        Assert.AreSame(player.Inventory, item.Inventory);
        Assert.AreEqual((int?)player.Inventory.Id, item.InventoryId);
        Assert.AreEqual(1, player.Inventory.Items.Count);
        Assert.AreEqual(equipped ? 1 : 0, player.Equipment.Count);
    }

    #endregion
}
