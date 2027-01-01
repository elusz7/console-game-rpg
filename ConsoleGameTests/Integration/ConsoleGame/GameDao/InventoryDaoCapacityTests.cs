using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class InventoryDaoCapacityTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private InventoryDao _dao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);
        _context.Database.EnsureCreated();
        _dao = new InventoryDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Available items

    [TestMethod]
    public void GetAvailableItems_FullEquipmentCapacity_StillOffersValuablesAndConsumables()
    {
        var player = SeedPlayer(10M, MakeItem("Owned armor", TestItemType.Armor, 10M));
        var sword = MakeItem("Heavy sword", TestItemType.Weapon, 1M);
        var potion = MakePotion("Health potion", ConsumableType.Health);
        var treasure = MakeItem("Treasure", TestItemType.Valuable, 100M);
        SaveItems(sword, potion, treasure);

        var result = _dao.GetAvailableItems(player);

        CollectionAssert.AreEquivalent(new[] { potion.Id, treasure.Id }, result.Select(i => i.Id).ToArray());
        Assert.AreEqual(1, player.Inventory.Items.Count);
        Assert.AreEqual(100M, player.Inventory.Gold);
    }

    [TestMethod]
    public void GetAvailableItems_EquipmentAtExactRemainingCapacity_IsAvailable()
    {
        var player = SeedPlayer(10M, MakeItem("Owned armor", TestItemType.Armor, 6M));
        var exact = MakeItem("Exact fit", TestItemType.Weapon, 4M);
        var excess = MakeItem("Too heavy", TestItemType.Weapon, 4.01M);
        SaveItems(exact, excess);

        var result = _dao.GetAvailableItems(player);

        CollectionAssert.AreEqual(new[] { exact.Id }, result.Select(i => i.Id).ToArray());
    }

    [DataTestMethod]
    [DataRow(ConsumableType.Health, ConsumableType.Resource)]
    [DataRow(ConsumableType.Resource, ConsumableType.Durability)]
    [DataRow(ConsumableType.Durability, ConsumableType.Health)]
    public void GetAvailableItems_FullConsumableCategory_ExcludesOnlyThatCategory(ConsumableType full, ConsumableType available)
    {
        var player = SeedPlayer(0M,
            MakePotion("Owned 1", full), MakePotion("Owned 2", full), MakePotion("Owned 3", full));

        var rejected = MakePotion("Full type", full);
        var allowed = MakePotion("Other type", available);
        SaveItems(rejected, allowed);

        var result = _dao.GetAvailableItems(player);

        CollectionAssert.AreEqual(new[] { allowed.Id }, result.Select(i => i.Id).ToArray());
    }

    [TestMethod]
    public void GetAvailableItems_UsesPersistedInventoryRatherThanSuppliedNavigation()
    {
        var player = SeedPlayer(10M, MakeItem("Owned armor", TestItemType.Armor, 9M));
        var tooHeavy = MakeItem("Too heavy", TestItemType.Weapon, 2M);
        var fits = MakeItem("Fits", TestItemType.Weapon, 1M);
        SaveItems(tooHeavy, fits);

        // Simulate an incomplete or stale object returned by an earlier read.
        var stalePlayer = new Player { Id = player.Id, Inventory = new Inventory { Capacity = 1000M } };

        var result = _dao.GetAvailableItems(stalePlayer);

        CollectionAssert.AreEqual(new[] { fits.Id }, result.Select(i => i.Id).ToArray());
    }

    [TestMethod]
    public void GetAvailableItems_CoreItem_RemainsExcluded()
    {
        var player = SeedPlayer(10M);
        var core = MakeItem("Core treasure", TestItemType.Valuable, 0M);
        core.IsCore = true;
        var custom = MakeItem("Custom treasure", TestItemType.Valuable, 0M);
        SaveItems(core, custom);

        var result = _dao.GetAvailableItems(player);

        CollectionAssert.AreEqual(new[] { custom.Id }, result.Select(i => i.Id).ToArray());
    }

    [TestMethod]
    public void GetAvailableItems_DoesNotAttachReturnedCandidates()
    {
        var player = SeedPlayer(10M);
        var item = MakeItem("Sword", TestItemType.Weapon, 1M);
        SaveItems(item);
        _context.ChangeTracker.Clear();

        var result = _dao.GetAvailableItems(player);

        Assert.AreEqual(EntityState.Detached, _context.Entry(result.Single()).State);
        Assert.AreEqual(0, _context.ChangeTracker.Entries().Count());
        Assert.IsNull(result.Single().InventoryId);
    }

    [TestMethod]
    public void GetAvailableItems_MissingPlayerInventory_Throws()
    {
        Assert.ThrowsException<InvalidOperationException>(() => _dao.GetAvailableItems(new Player { Id = 999 }));
    }

    #endregion

    #region Transfer revalidation

    [TestMethod]
    public void AddItemToInventory_ConsumableCategoryFilledAfterBrowsing_RejectsSecondTransfer()
    {
        var player = SeedPlayer(0M, MakePotion("Owned 1", ConsumableType.Health),
            MakePotion("Owned 2", ConsumableType.Health));
        var first = MakePotion("First", ConsumableType.Health);
        var second = MakePotion("Second", ConsumableType.Health);
        SaveItems(first, second);

        var available = _dao.GetAvailableItems(player);
        CollectionAssert.AreEquivalent(new[] { first.Id, second.Id }, available.Select(i => i.Id).ToArray());

        _dao.AddItemToInventory(player.Id, first.Id);

        Assert.ThrowsException<ConsumableCapacityException>(() => _dao.AddItemToInventory(player.Id, second.Id));

        _context.ChangeTracker.Clear();
        Assert.AreEqual((int?)player.Inventory.Id, _context.Items.Single(i => i.Id == first.Id).InventoryId);
        Assert.IsNull(_context.Items.Single(i => i.Id == second.Id).InventoryId);
        Assert.AreEqual(3, _context.Items.Count(i => i.InventoryId == player.Inventory.Id));
        Assert.AreEqual(100M, _context.Inventories.Single().Gold);
    }

    [TestMethod]
    public void AddItemToInventory_ValuableAndConsumableAtFullWeight_PersistsBothWithoutSpendingGold()
    {
        var player = SeedPlayer(10M, MakeItem("Owned armor", TestItemType.Armor, 10M));
        var potion = MakePotion("Potion", ConsumableType.Health);
        var treasure = MakeItem("Treasure", TestItemType.Valuable, 100M);
        SaveItems(potion, treasure);

        _dao.AddItemToInventory(player.Id, potion.Id);
        _dao.AddItemToInventory(player.Id, treasure.Id);

        var persisted = ReloadInventory(player.Inventory.Id);
        Assert.AreEqual(3, persisted.Items.Count);
        Assert.AreEqual(10M, persisted.GetCarryingWeight());
        Assert.AreEqual(100M, persisted.Gold);
    }

    #endregion

    #region Scalar capacity changes

    [TestMethod]
    public void UpdateInventory_TrackedCapacityBelowCarryingWeight_RejectsBothScalars()
    {
        var player = SeedPlayer(20M, MakeItem("Armor", TestItemType.Armor, 10M));
        int id = player.Inventory.Id;

        player.Inventory.Capacity = 9.99M;
        player.Inventory.Gold = 200M;

        Assert.ThrowsException<OverweightException>(() => _dao.UpdateInventory(player.Inventory));

        // Check that a subsequent SaveChanges cannot flush the rejected edit.
        _context.SaveChanges();
        var saved = ReloadInventory(id);
        Assert.AreEqual(20M, saved.Capacity);
        Assert.AreEqual(100M, saved.Gold);
        Assert.AreEqual(1, saved.Items.Count);
    }

    [TestMethod]
    public void UpdateInventory_DetachedScalarRequest_UsesPersistedItemsToRejectReduction()
    {
        var player = SeedPlayer(20M, MakeItem("Armor", TestItemType.Armor, 10M));

        var proposed = new Inventory { Id = player.Inventory.Id, Gold = 300M, Capacity = 5M };

        Assert.ThrowsException<OverweightException>(() => _dao.UpdateInventory(proposed));

        var saved = ReloadInventory(proposed.Id);
        Assert.AreEqual(20M, saved.Capacity);
        Assert.AreEqual(100M, saved.Gold);
        Assert.AreEqual(1, saved.Items.Count);
    }

    [TestMethod]
    public void UpdateInventory_CapacityReducesConsumableLimitBelowOwnedCount_RejectsBothScalars()
    {
        var player = SeedPlayer(50M, MakePotion("Owned 1", ConsumableType.Health),
            MakePotion("Owned 2", ConsumableType.Health), MakePotion("Owned 3", ConsumableType.Health),
            MakePotion("Owned 4", ConsumableType.Health));

        player.Inventory.Capacity = 39.99M;
        player.Inventory.Gold = 0M;

        Assert.ThrowsException<ConsumableCapacityException>(() => _dao.UpdateInventory(player.Inventory));

        var saved = ReloadInventory(player.Inventory.Id);
        Assert.AreEqual(50M, saved.Capacity);
        Assert.AreEqual(100M, saved.Gold);
        Assert.AreEqual(4, saved.Items.Count);
    }

    [TestMethod]
    public void UpdateInventory_ExactWeightAndConsumableLimits_PersistsBothScalars()
    {
        var player = SeedPlayer(50M, MakeItem("Armor", TestItemType.Armor, 30M),
            MakePotion("Owned 1", ConsumableType.Health), MakePotion("Owned 2", ConsumableType.Health),
            MakePotion("Owned 3", ConsumableType.Health));

        player.Inventory.Capacity = 30M;
        player.Inventory.Gold = 200M;

        _dao.UpdateInventory(player.Inventory);

        var saved = ReloadInventory(player.Inventory.Id);
        Assert.AreEqual(30M, saved.Capacity);
        Assert.AreEqual(200M, saved.Gold);
        Assert.AreEqual(4, saved.Items.Count);
    }

    [TestMethod]
    public void UpdateInventory_ExistingOverweightInventory_AllowsPartialCapacityRepair()
    {
        var player = SeedPlayer(20M, MakeItem("Armor", TestItemType.Armor, 15M));

        // Simulate pre-existing legacy state without using current DAO rules.
        player.Inventory.Capacity = 10M;
        _context.SaveChanges();

        player.Inventory.Capacity = 12M;
        _dao.UpdateInventory(player.Inventory);

        var saved = ReloadInventory(player.Inventory.Id);
        Assert.AreEqual(12M, saved.Capacity);
        Assert.AreEqual(15M, saved.GetCarryingWeight());
    }

    [TestMethod]
    public void UpdateInventory_GoldOnlyEditWithExistingOverweightInventory_AllowsUnchangedCapacity()
    {
        var player = SeedPlayer(20M, MakeItem("Armor", TestItemType.Armor, 15M));
        player.Inventory.Capacity = 10M;
        _context.SaveChanges();

        player.Inventory.Gold = 125M;
        _dao.UpdateInventory(player.Inventory);

        var saved = ReloadInventory(player.Inventory.Id);
        Assert.AreEqual(10M, saved.Capacity);
        Assert.AreEqual(125M, saved.Gold);
    }

    #endregion

    private Player SeedPlayer(decimal capacity, params Item[] items)
    {
        var inventory = CreateInventory(100);
        inventory.Capacity = capacity;

        foreach (var item in items)
            inventory.AddItem(item);

        var player = CreatePlayer("Hero", CreateArchetype("Warrior", ArchetypeType.Martial), inventory);
        _context.Players.Add(player);
        _context.SaveChanges();
        return player;
    }

    private static Item MakeItem(string name, TestItemType type, decimal weight)
    {
        var item = CreateItem(name, 1, 10, type);
        item.Weight = weight;
        item.IsCore = false;
        return item;
    }

    private static Consumable MakePotion(string name, ConsumableType type)
    {
        var item = (Consumable)CreateItem(name, 1, 10, TestItemType.Consumable, consumable: type);
        item.Weight = 100M;
        item.IsCore = false;
        return item;
    }

    private void SaveItems(params Item[] items)
    {
        _context.Items.AddRange(items);
        _context.SaveChanges();
    }

    private Inventory ReloadInventory(int id)
    {
        _context.ChangeTracker.Clear();
        return _context.Inventories.Include(i => i.Items).Single(i => i.Id == id);
    }
}