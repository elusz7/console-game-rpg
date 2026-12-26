using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Items;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class ItemDaoTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    private ItemDao _itemDao = null!;

    private static readonly string[] AscendingSwordNames =
    [
        "Bronze Sword",
        "Copper Sword",
        "Iron Sword"
    ];

    private static readonly string[] DescendingSwordNames =
    [
        "Iron Sword",
        "Copper Sword",
        "Bronze Sword"
    ];

    private static readonly string[] AllSwordNames =
    [
        "Iron Sword",
        "Bronze Sword",
        "Copper Sword"
    ];

    [TestInitialize]
    public void Initialize()
    {
        // Create and open an isolated in-memory SQLite database.
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        // Configure the real GameContext to use SQLite.
        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);

        // Create the database schema.
        _context.Database.EnsureCreated();

        // Use the real DAO
        _itemDao = new ItemDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static Item CreateCoreItem(string name, int level, int power, TestItemType type)
    {
        var item = CreateItem(name, level, power, type);

        item.IsCore = true;

        return item;
    }

    [TestMethod]
    public void AddItem_PersistsItem()
    {
        // Arrange
        var item = CreateItem("Test Item", 1, 10, TestItemType.Weapon);
        var dao = new ItemDao(_context);

        // Act
        dao.AddItem(item);

        _context.ChangeTracker.Clear();

        var result = _context.Items.Single(i => i.Name == "Test Item");

        // Assert
        Assert.AreNotEqual(0, result.Id);
        Assert.AreEqual("Test Item", result.Name);
        Assert.AreEqual("A test weapon.", result.Description);
        Assert.AreEqual(1, result.RequiredLevel);
        Assert.AreEqual(4.6M, result.Value);
        Assert.AreEqual(3, result.Durability);
        Assert.IsFalse(result.IsCore);
    }

    [TestMethod]
    public void AddItem_PersistsWeaponWithWeaponProperties()
    {
        // Arrange
        var weapon = CreateItem("Test Weapon", 2, 15, TestItemType.Weapon);

        // Act
        _itemDao.AddItem(weapon);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Weapon>()
            .Single(i => i.Name == "Test Weapon");

        // Assert
        Assert.AreNotEqual(0, result.Id);
        Assert.AreEqual("Test Weapon", result.Name);
        Assert.AreEqual("A test weapon.", result.Description);
        Assert.AreEqual(2, result.RequiredLevel);
        Assert.AreEqual(4.6M, result.Value);
        Assert.AreEqual(3, result.Durability);
        Assert.AreEqual(15, result.AttackPower);
        Assert.AreEqual(DamageType.Martial, result.DamageType);
    }

    [TestMethod]
    public void AddItem_PersistsArmorWithArmorProperties()
    {
        // Arrange
        var armor = CreateItem("Test Armor", 3, 20, TestItemType.Armor);

        // Act
        _itemDao.AddItem(armor);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Armor>()
            .Single(i => i.Name == "Test Armor");

        // Assert
        Assert.AreNotEqual(0, result.Id);
        Assert.AreEqual("Test Armor", result.Name);
        Assert.AreEqual("A test armor.", result.Description);
        Assert.AreEqual(3, result.RequiredLevel);
        Assert.AreEqual(4.6M, result.Value);
        Assert.AreEqual(3, result.Durability);
        Assert.AreEqual(20, result.DefensePower);
        Assert.AreEqual(ArmorType.Head, result.ArmorType);
    }

    [TestMethod]
    public void AddItem_PersistsConsumableWithConsumableProperties()
    {
        // Arrange
        var consumable = CreateItem("Test Consumable", 1, 25, TestItemType.Consumable);

        var dao = new ItemDao(_context);

        // Act
        dao.AddItem(consumable);

        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Consumable>()
            .Single(i => i.Name == "Test Consumable");

        // Assert
        Assert.AreNotEqual(0, result.Id);
        Assert.AreEqual("Test Consumable", result.Name);
        Assert.AreEqual("A test consumable.", result.Description);
        Assert.AreEqual(1, result.RequiredLevel);
        Assert.AreEqual(4.6M, result.Value);
        Assert.AreEqual(3, result.Durability);
        Assert.AreEqual(25, result.Power);
        Assert.AreEqual(ConsumableType.Health, result.ConsumableType);
    }

    [TestMethod]
    public void AddItem_PersistsValuableWithValuableProperties()
    {
        // Arrange
        var valuable = CreateItem("Test Valuable", 1, 50, TestItemType.Valuable);

        // Act
        _itemDao.AddItem(valuable);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Valuable>()
            .Single(i => i.Name == "Test Valuable");

        // Assert
        Assert.AreNotEqual(0, result.Id);
        Assert.AreEqual("Test Valuable", result.Name);
        Assert.AreEqual("A test valuable.", result.Description);
        Assert.AreEqual(1, result.RequiredLevel);
        Assert.AreEqual(4.6M, result.Value);
        Assert.AreEqual(3, result.Durability);
    }

    [TestMethod]
    public void UpdateItem_PersistsItemChanges()
    {
        // Arrange
        var item = CreateItem("Test Item", 1, 10, TestItemType.Weapon);
        _itemDao.AddItem(item);
        _context.SaveChanges();

        item.Name = "Updated Item";
        item.Description = "Updated description.";
        item.RequiredLevel = 5;
        item.Value = 12.5M;
        item.Durability = 8;

        // Act
        _itemDao.UpdateItem(item);
        _context.ChangeTracker.Clear();

        var result = _context.Items.Single(i => i.Id == item.Id);

        // Assert
        Assert.AreEqual("Updated Item", result.Name);
        Assert.AreEqual("Updated description.", result.Description);
        Assert.AreEqual(5, result.RequiredLevel);
        Assert.AreEqual(12.5M, result.Value);
        Assert.AreEqual(8, result.Durability);
    }

    [TestMethod]
    public void UpdateItem_PersistsWeaponPropertyChanges()
    {
        // Arrange
        var weapon = (Weapon)CreateItem("Test Weapon", 1, 10, TestItemType.Weapon);

        _itemDao.AddItem(weapon);
        _context.SaveChanges();

        weapon.AttackPower = 25;
        weapon.DamageType = DamageType.Magical;
        weapon.Durability = 10;

        // Act
        _itemDao.UpdateItem(weapon);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Weapon>()
            .Single(i => i.Id == weapon.Id);

        // Assert
        Assert.AreEqual(25, result.AttackPower);
        Assert.AreEqual(DamageType.Magical, result.DamageType);
        Assert.AreEqual(10, result.Durability);
    }

    [TestMethod]
    public void UpdateItem_PersistsArmorPropertyChanges()
    {
        // Arrange
        var armor = (Armor)CreateItem("Test Armor", 1, 10, TestItemType.Armor);

        _itemDao.AddItem(armor);
        _context.SaveChanges();

        armor.DefensePower = 30;
        armor.ArmorType = ArmorType.Chest;
        armor.Durability = 12;

        // Act
        _itemDao.UpdateItem(armor);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Armor>()
            .Single(i => i.Id == armor.Id);

        // Assert
        Assert.AreEqual(30, result.DefensePower);
        Assert.AreEqual(ArmorType.Chest, result.ArmorType);
        Assert.AreEqual(12, result.Durability);
    }

    [TestMethod]
    public void UpdateItem_PersistsConsumablePropertyChanges()
    {
        // Arrange
        var consumable = (Consumable)CreateItem("Test Consumable", 1, 10, TestItemType.Consumable);

        _itemDao.AddItem(consumable);
        _context.SaveChanges();

        consumable.Power = 30;
        consumable.ConsumableType = ConsumableType.Durability;
        consumable.Durability = 5;

        // Act
        _itemDao.UpdateItem(consumable);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Consumable>()
            .Single(i => i.Id == consumable.Id);

        // Assert
        Assert.AreEqual(30, result.Power);
        Assert.AreEqual(ConsumableType.Durability, result.ConsumableType);
        Assert.AreEqual(5, result.Durability);
    }

    [TestMethod]
    public void UpdateItem_PersistsValuablePropertyChanges()
    {
        // Arrange
        var valuable = CreateItem("Test Valuable", 1, 10, TestItemType.Valuable);

        _itemDao.AddItem(valuable);
        _context.SaveChanges();

        valuable.Value = 25.5M;
        valuable.Name = "Updated Valuable";
        valuable.Description = "Updated valuable description.";

        // Act
        _itemDao.UpdateItem(valuable);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Valuable>()
            .Single(i => i.Id == valuable.Id);

        // Assert
        Assert.AreEqual("Updated Valuable", result.Name);
        Assert.AreEqual("Updated valuable description.", result.Description);
        Assert.AreEqual(25.5M, result.Value);
    }

    [TestMethod]
    public void UpdateItem_PersistsIsCoreChanges()
    {
        // Arrange
        var item = CreateItem("Test Item", 1, 10, TestItemType.Valuable);
        _itemDao.AddItem(item);
        _context.SaveChanges();

        Assert.IsFalse(item.IsCore);

        item.IsCore = true;

        // Act
        _itemDao.UpdateItem(item);
        _context.ChangeTracker.Clear();

        var result = _context.Items.Single(i => i.Id == item.Id);

        // Assert
        Assert.IsTrue(result.IsCore);
    }

    [TestMethod]
    public void DeleteItem_RemovesNonCoreItem()
    {
        // Arrange
        var item = CreateItem("Test Item", 1, 10, TestItemType.Valuable);
        _itemDao.AddItem(item);

        var itemId = item.Id;

        // Act
        _itemDao.DeleteItem(item);

        // Assert
        Assert.IsFalse(_context.Items.Any(i => i.Id == itemId));
    }

    [TestMethod]
    public void DeleteItem_ThrowsForCoreItemAndPreservesIt()
    {
        // Arrange
        var item = CreateItem("Core Item", 1, 10, TestItemType.Valuable);
        item.IsCore = true;

        _itemDao.AddItem(item);

        var itemId = item.Id;

        // Act & Assert
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _itemDao.DeleteItem(item));

        Assert.AreEqual("Core game items cannot be deleted.", exception.Message);

        _context.ChangeTracker.Clear();

        var result = _context.Items.SingleOrDefault(i => i.Id == itemId);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsTrue(result.IsCore);
        Assert.AreEqual("Core Item", result.Name);
    }

    [TestMethod]
    public void GetItemsByName_ReturnsMatchingItems()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Rusty Iron Shield", 1, 10, TestItemType.Armor));
        _itemDao.AddItem(CreateItem("Health Potion", 1, 10, TestItemType.Consumable));

        // Act
        var result = _itemDao.GetItemsByName("Iron");

        // Assert
        Assert.AreEqual(2, result.Count);
        Assert.IsTrue(result.All(i => i.Name.Contains("Iron")));
    }

    [TestMethod]
    public void GetItemsByName_IsCaseInsensitive()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));

        // Act
        var result = _itemDao.GetItemsByName("iRoN");

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("Iron Sword", result[0].Name);
    }

    [TestMethod]
    public void GetItemsByName_ReturnsEmptyListWhenNoMatchesExist()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));

        // Act
        var result = _itemDao.GetItemsByName("Dragon");

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetItemsByName_IncludesInventoryAndPlayer()
    {
        // Arrange
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Magical);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);

        var item = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        inventory.AddItem(item);

        _context.Players.Add(player);
        _context.SaveChanges();

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsByName("Iron Sword");

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.IsNotNull(result[0].Inventory);
        Assert.AreEqual("Test Player", result[0].Inventory!.Player.Name);
    }

    [TestMethod]
    public void GetItemsByName_SortsAscendingByName()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Copper Sword", 1, 10, TestItemType.Weapon));

        _itemDao.SortOrder = "ASC";

        // Act
        var result = _itemDao.GetItemsByName("Sword");

        // Assert
        CollectionAssert.AreEqual(
            AscendingSwordNames,
            result.Select(i => i.Name).ToArray());
    }

    [TestMethod]
    public void GetItemsByName_SortsDescendingByName()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Copper Sword", 1, 10, TestItemType.Weapon));

        _itemDao.SortOrder = "DESC";

        // Act
        var result = _itemDao.GetItemsByName("Sword");

        // Assert
        CollectionAssert.AreEqual(
            DescendingSwordNames,
            result.Select(i => i.Name).ToArray());
    }

    [TestMethod]
    public void GetItemsByName_ReturnsUnsortedResultsForInvalidSortOrder()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Copper Sword", 1, 10, TestItemType.Weapon));

        _itemDao.SortOrder = "INVALID";

        // Act
        var result = _itemDao.GetItemsByName("Sword");

        // Assert
        Assert.AreEqual(3, result.Count);
        CollectionAssert.AreEquivalent(
            AllSwordNames,
            result.Select(i => i.Name).ToArray());
    }

    [TestMethod]
    public void GetAllItems_ReturnsAllItems()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Leather Armor", 1, 10, TestItemType.Armor));
        _itemDao.AddItem(CreateItem("Health Potion", 1, 10, TestItemType.Consumable));

        // Act
        var result = _itemDao.GetAllItems();

        // Assert
        Assert.AreEqual(3, result.Count);
        Assert.IsTrue(result.Any(i => i.Name == "Iron Sword"));
        Assert.IsTrue(result.Any(i => i.Name == "Leather Armor"));
        Assert.IsTrue(result.Any(i => i.Name == "Health Potion"));
    }

    [TestMethod]
    public void GetAllItems_IncludesInventoryAndPlayer()
    {
        // Arrange
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        var item = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);

        inventory.AddItem(item);
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetAllItems();

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.IsNotNull(result[0].Inventory);
        Assert.AreEqual("Test Player", result[0].Inventory!.Player.Name);
    }

    [TestMethod]
    public void GetAllItems_SortsAscendingByName()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Copper Sword", 1, 10, TestItemType.Weapon));

        _itemDao.SortOrder = "ASC";

        // Act
        var result = _itemDao.GetAllItems();

        // Assert
        CollectionAssert.AreEqual(
            AscendingSwordNames,
            result.Select(i => i.Name).ToArray());
    }

    [TestMethod]
    public void GetAllItems_SortsDescendingByName()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Copper Sword", 1, 10, TestItemType.Weapon));

        _itemDao.SortOrder = "DESC";

        // Act
        var result = _itemDao.GetAllItems();

        // Assert
        CollectionAssert.AreEqual(
            DescendingSwordNames,
            result.Select(i => i.Name).ToArray());
    }

    [TestMethod]
    public void GetAllItems_ReturnsUnsortedResultsForInvalidSortOrder()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Copper Sword", 1, 10, TestItemType.Weapon));

        _itemDao.SortOrder = "INVALID";

        // Act
        var result = _itemDao.GetAllItems();

        // Assert
        Assert.AreEqual(3, result.Count);
        CollectionAssert.AreEquivalent(
            AllSwordNames,
            result.Select(i => i.Name).ToArray());
    }

    [TestMethod]
    public void GetAllItems_ReturnsEmptyListWhenNoItemsExist()
    {
        // Arrange

        // Act
        var result = _itemDao.GetAllItems();

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetAllNonCoreItems_ReturnsOnlyNonCoreItems()
    {
        // Arrange
        var nonCoreItem1 = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        var nonCoreItem2 = CreateItem("Health Potion", 1, 10, TestItemType.Consumable);
        var coreItem = CreateItem("Core Sword", 1, 10, TestItemType.Weapon);
        coreItem.IsCore = true;

        _itemDao.AddItem(nonCoreItem1);
        _itemDao.AddItem(nonCoreItem2);
        _itemDao.AddItem(coreItem);

        // Act
        var result = _itemDao.GetAllNonCoreItems();

        // Assert
        Assert.AreEqual(2, result.Count);
        Assert.IsTrue(result.All(i => !i.IsCore));
        Assert.IsTrue(result.Any(i => i.Name == "Iron Sword"));
        Assert.IsTrue(result.Any(i => i.Name == "Health Potion"));
    }

    [TestMethod]
    public void GetAllNonCoreItems_IncludesInventoryAndPlayer()
    {
        // Arrange
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Magical);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        var item = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);

        inventory.AddItem(item);
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetAllNonCoreItems();

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.IsNotNull(result[0].Inventory);
        Assert.AreEqual("Test Player", result[0].Inventory!.Player.Name);
    }

    [TestMethod]
    public void GetAllNonCoreItems_SortsAscendingByName()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Copper Sword", 1, 10, TestItemType.Weapon));

        _itemDao.SortOrder = "ASC";

        // Act
        var result = _itemDao.GetAllNonCoreItems();

        // Assert
        CollectionAssert.AreEqual(
            AscendingSwordNames,
            result.Select(i => i.Name).ToArray());
    }

    [TestMethod]
    public void GetAllNonCoreItems_SortsDescendingByName()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Copper Sword", 1, 10, TestItemType.Weapon));

        _itemDao.SortOrder = "DESC";

        // Act
        var result = _itemDao.GetAllNonCoreItems();

        // Assert
        CollectionAssert.AreEqual(
            DescendingSwordNames,
            result.Select(i => i.Name).ToArray());
    }

    [TestMethod]
    public void GetAllNonCoreItems_ReturnsUnsortedResultsForInvalidSortOrder()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Copper Sword", 1, 10, TestItemType.Weapon));

        _itemDao.SortOrder = "INVALID";

        // Act
        var result = _itemDao.GetAllNonCoreItems();

        // Assert
        Assert.AreEqual(3, result.Count);
        CollectionAssert.AreEquivalent(
            AllSwordNames,
            result.Select(i => i.Name).ToArray());
    }

    [TestMethod]
    public void GetAllNonCoreItems_ExcludesCoreItemsAndReturnsEmptyWhenNoNonCoreItemsExist()
    {
        // Arrange
        var coreItem1 = CreateItem("Core Sword", 1, 10, TestItemType.Weapon);
        var coreItem2 = CreateItem("Core Armor", 1, 10, TestItemType.Armor);

        coreItem1.IsCore = true;
        coreItem2.IsCore = true;

        _itemDao.AddItem(coreItem1);
        _itemDao.AddItem(coreItem2);

        // Act
        var result = _itemDao.GetAllNonCoreItems();

        // Assert
        Assert.AreEqual(0, result.Count);
        Assert.IsTrue(result.All(i => !i.IsCore));
    }

    [TestMethod]
    public void GetItemsByType_ReturnsWeapons()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Health Potion", 1, 10, TestItemType.Consumable));

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Weapon);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.IsTrue(result.All(i => i is Weapon));
    }

    [TestMethod]
    public void GetItemsByType_ReturnsArmor()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Armor", 1, 10, TestItemType.Armor));
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Armor);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.IsTrue(result.All(i => i is Armor));
    }

    [TestMethod]
    public void GetItemsByType_ReturnsValuables()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Gold Ring", 1, 10, TestItemType.Valuable));
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Valuable);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.IsTrue(result.All(i => i is Valuable));
    }

    [TestMethod]
    public void GetItemsByType_ReturnsConsumables()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Health Potion", 1, 10, TestItemType.Consumable));
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 10, TestItemType.Weapon));

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Consumable);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.IsTrue(result.All(i => i is Consumable));
    }

    [TestMethod]
    public void GetItemsByType_SortsWeaponsByAttackPowerAscending()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 30, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Steel Sword", 1, 20, TestItemType.Weapon));

        _itemDao.SortOrder = "ASC";

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Weapon);

        // Assert
        Assert.AreEqual(10, ((Weapon)result[0]).AttackPower);
        Assert.AreEqual(20, ((Weapon)result[1]).AttackPower);
        Assert.AreEqual(30, ((Weapon)result[2]).AttackPower);
    }

    [TestMethod]
    public void GetItemsByType_SortsWeaponsByAttackPowerDescending()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Sword", 1, 30, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Bronze Sword", 1, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Steel Sword", 1, 20, TestItemType.Weapon));

        _itemDao.SortOrder = "DESC";

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Weapon);

        // Assert
        Assert.AreEqual(30, ((Weapon)result[0]).AttackPower);
        Assert.AreEqual(20, ((Weapon)result[1]).AttackPower);
        Assert.AreEqual(10, ((Weapon)result[2]).AttackPower);
    }

    [TestMethod]
    public void GetItemsByType_SortsArmorByDefensePowerAscending()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Armor", 1, 30, TestItemType.Armor));
        _itemDao.AddItem(CreateItem("Bronze Armor", 1, 10, TestItemType.Armor));
        _itemDao.AddItem(CreateItem("Steel Armor", 1, 20, TestItemType.Armor));

        _itemDao.SortOrder = "ASC";

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Armor);

        // Assert
        Assert.AreEqual(10, ((Armor)result[0]).DefensePower);
        Assert.AreEqual(20, ((Armor)result[1]).DefensePower);
        Assert.AreEqual(30, ((Armor)result[2]).DefensePower);
    }

    [TestMethod]
    public void GetItemsByType_SortsArmorByDefensePowerDescending()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Iron Armor", 1, 30, TestItemType.Armor));
        _itemDao.AddItem(CreateItem("Bronze Armor", 1, 10, TestItemType.Armor));
        _itemDao.AddItem(CreateItem("Steel Armor", 1, 20, TestItemType.Armor));

        _itemDao.SortOrder = "DESC";

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Armor);

        // Assert
        Assert.AreEqual(30, ((Armor)result[0]).DefensePower);
        Assert.AreEqual(20, ((Armor)result[1]).DefensePower);
        Assert.AreEqual(10, ((Armor)result[2]).DefensePower);
    }

    [TestMethod]
    public void GetItemsByType_SortsValuablesByValueAscending()
    {
        // Arrange
        var valuable1 = CreateItem("Gold Ring", 1, 10, TestItemType.Valuable);
        var valuable2 = CreateItem("Silver Ring", 1, 10, TestItemType.Valuable);
        var valuable3 = CreateItem("Bronze Ring", 1, 10, TestItemType.Valuable);

        valuable1.Value = 30M;
        valuable2.Value = 10M;
        valuable3.Value = 20M;

        _itemDao.AddItem(valuable1);
        _itemDao.AddItem(valuable2);
        _itemDao.AddItem(valuable3);

        _itemDao.SortOrder = "ASC";

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Valuable);

        // Assert
        Assert.AreEqual(10M, result[0].Value);
        Assert.AreEqual(20M, result[1].Value);
        Assert.AreEqual(30M, result[2].Value);
    }

    [TestMethod]
    public void GetItemsByType_SortsValuablesByValueDescending()
    {
        // Arrange
        var valuable1 = CreateItem("Gold Ring", 1, 10, TestItemType.Valuable);
        var valuable2 = CreateItem("Silver Ring", 1, 10, TestItemType.Valuable);
        var valuable3 = CreateItem("Bronze Ring", 1, 10, TestItemType.Valuable);

        valuable1.Value = 30M;
        valuable2.Value = 10M;
        valuable3.Value = 20M;

        _itemDao.AddItem(valuable1);
        _itemDao.AddItem(valuable2);
        _itemDao.AddItem(valuable3);

        _itemDao.SortOrder = "DESC";

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Valuable);

        // Assert
        Assert.AreEqual(30M, result[0].Value);
        Assert.AreEqual(20M, result[1].Value);
        Assert.AreEqual(10M, result[2].Value);
    }

    [TestMethod]
    public void GetItemsByType_SortsConsumablesByPowerAscending()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Strong Potion", 1, 30, TestItemType.Consumable));
        _itemDao.AddItem(CreateItem("Weak Potion", 1, 10, TestItemType.Consumable));
        _itemDao.AddItem(CreateItem("Medium Potion", 1, 20, TestItemType.Consumable));

        _itemDao.SortOrder = "ASC";

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Consumable);

        // Assert
        Assert.AreEqual(10, ((Consumable)result[0]).Power);
        Assert.AreEqual(20, ((Consumable)result[1]).Power);
        Assert.AreEqual(30, ((Consumable)result[2]).Power);
    }

    [TestMethod]
    public void GetItemsByType_SortsConsumablesByPowerDescending()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Strong Potion", 1, 30, TestItemType.Consumable));
        _itemDao.AddItem(CreateItem("Weak Potion", 1, 10, TestItemType.Consumable));
        _itemDao.AddItem(CreateItem("Medium Potion", 1, 20, TestItemType.Consumable));

        _itemDao.SortOrder = "DESC";

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Consumable);

        // Assert
        Assert.AreEqual(30, ((Consumable)result[0]).Power);
        Assert.AreEqual(20, ((Consumable)result[1]).Power);
        Assert.AreEqual(10, ((Consumable)result[2]).Power);
    }

    [TestMethod]
    public void GetItemsByType_InvalidType_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var invalidType = (ItemType)999;

        // Act & Assert
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _itemDao.GetItemsByType(invalidType));

        Assert.IsTrue(exception.ParamName == "type");
        Assert.AreEqual(invalidType, exception.ActualValue);
    }

    [TestMethod]
    public void GetItemsByType_IncludesInventoryAndPlayer()
    {
        // Arrange
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        var item = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);

        inventory.AddItem(item);
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsByType(ItemType.Weapon);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.IsNotNull(result[0].Inventory);
        Assert.AreEqual("Test Player", result[0].Inventory!.Player.Name);
    }

    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    [DataRow(TestItemType.Consumable)]
    public void GetItemsAvailableAtLevel_FunctionalItems_ReturnsItemsWithinFiveLevels(
        TestItemType type)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem("Below Minimum", 4, 10, type));
        _itemDao.AddItem(CreateCoreItem("Minimum Level", 5, 10, type));
        _itemDao.AddItem(CreateCoreItem("Middle Level", 7, 10, type));
        _itemDao.AddItem(CreateCoreItem("Maximum Level", 10, 10, type));
        _itemDao.AddItem(CreateCoreItem("Above Maximum", 11, 10, type));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(10);

        // Assert
        Assert.AreEqual(3, result.Count);

        CollectionAssert.AreEquivalent(
            new[]
            {
                "Minimum Level",
                "Middle Level",
                "Maximum Level"
            },
            result.Select(i => i.Name).ToArray());

        Assert.IsTrue(result.All(i =>
            i.RequiredLevel is >= 5 and <= 10));

        Assert.IsTrue(result.All(i => i.IsCore));
    }

    [TestMethod]
    public void GetItemsAvailableAtLevel_WithoutFunctionalItems_ReturnsValuablesAtOrBelowLevel()
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Low Level Gem", 1, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Old Gem", 7, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Recent Gem", 15, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Current Gem", 20, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Future Gem", 21, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(20);

        // Assert
        Assert.AreEqual(4, result.Count);

        CollectionAssert.AreEquivalent(
            new[]
            {
                "Low Level Gem",
                "Old Gem",
                "Recent Gem",
                "Current Gem"
            },
            result.Select(i => i.Name).ToArray());

        Assert.IsTrue(result.All(i => i is Valuable));
        Assert.IsTrue(result.All(i => i.IsCore));
        Assert.IsTrue(result.All(i => i.RequiredLevel <= 20));
    }

    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    [DataRow(TestItemType.Consumable)]
    [DataRow(TestItemType.Valuable)]
    public void GetItemsAvailableAtLevel_ItemsAboveLevel_AreExcluded(
        TestItemType type)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Current Item", 10, 10, type));

        _itemDao.AddItem(CreateCoreItem(
            "Future Item", 11, 10, type));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(10);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("Current Item", result[0].Name);
        Assert.AreEqual(10, result[0].RequiredLevel);
    }

    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    [DataRow(TestItemType.Consumable)]
    [DataRow(TestItemType.Valuable)]
    public void GetItemsAvailableAtLevel_NonCoreItems_AreExcluded(
        TestItemType type)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem("Core Item", 10, 10, type));

        _itemDao.AddItem(CreateItem("Non-Core Item", 10, 10, type));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(10);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("Core Item", result[0].Name);
        Assert.IsTrue(result[0].IsCore);
    }

    [TestMethod]
    public void GetItemsAvailableAtLevel_MixedItemTypes_ReturnsOnlyEligibleCoreItems()
    {
        // Arrange

        // Eligible functional items.
        _itemDao.AddItem(CreateCoreItem(
            "Eligible Weapon", 7, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Eligible Armor", 5, 10, TestItemType.Armor));

        _itemDao.AddItem(CreateCoreItem(
            "Eligible Consumable", 10, 10, TestItemType.Consumable));

        // Valuables inside and below the permitted range.
        _itemDao.AddItem(CreateCoreItem(
            "Old Valuable", 1, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Current Valuable", 10, 10, TestItemType.Valuable));

        // Functional items below the permitted range.
        _itemDao.AddItem(CreateCoreItem(
            "Old Weapon", 4, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Old Armor", 4, 10, TestItemType.Armor));

        _itemDao.AddItem(CreateCoreItem(
            "Old Consumable", 4, 10, TestItemType.Consumable));

        // Items above the requested level.
        _itemDao.AddItem(CreateCoreItem(
            "Future Weapon", 11, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Future Valuable", 11, 10, TestItemType.Valuable));

        // Non-core items.
        _itemDao.AddItem(CreateItem(
            "Generated Weapon", 7, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateItem(
            "Generated Valuable", 1, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(10);

        // Assert
        // Assert
        Assert.AreEqual(4, result.Count);

        CollectionAssert.AreEquivalent(
            new[]
            {
                "Eligible Weapon",
                "Eligible Armor",
                "Eligible Consumable",
                "Current Valuable"
            },
            result.Select(i => i.Name).ToArray());

        Assert.IsTrue(result.All(i => i.IsCore));
        Assert.IsTrue(result.All(i => i.RequiredLevel <= 10));

        Assert.IsTrue(result.Where(i => i is not Valuable).All(i => i.RequiredLevel >= 5));
        Assert.IsTrue(result.OfType<Valuable>().All(i => i.RequiredLevel >= 3));

        Assert.AreEqual(1, result.OfType<Weapon>().Count());
        Assert.AreEqual(1, result.OfType<Armor>().Count());
        Assert.AreEqual(1, result.OfType<Consumable>().Count());
        Assert.AreEqual(1, result.OfType<Valuable>().Count());
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    public void GetItemsAvailableAtLevel_LowRequestedLevel_ReturnsEligibleItemsStartingAtLevelOne(
        int level)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Starting Weapon", 1, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Starting Armor", 1, 10, TestItemType.Armor));

        _itemDao.AddItem(CreateCoreItem(
            "Starting Consumable", 1, 10, TestItemType.Consumable));

        _itemDao.AddItem(CreateCoreItem(
            "Starting Valuable", 1, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Future Weapon", level + 1, 10, TestItemType.Weapon));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(level);

        // Assert
        Assert.AreEqual(4, result.Count);

        Assert.IsTrue(result.All(i => i.RequiredLevel == 1));
        Assert.IsTrue(result.All(i => i.IsCore));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-10)]
    [DataRow(int.MinValue)]
    public void GetItemsAvailableAtLevel_InvalidLevel_ThrowsArgumentOutOfRangeException(
        int level)
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _itemDao.GetItemsAvailableAtLevel(level));

        // Assert
        Assert.AreEqual("level", exception.ParamName);
        Assert.AreEqual(level, exception.ActualValue);
    }

    [TestMethod]
    public void GetItemsAvailableAtLevel_NoItemsQualify_ReturnsEmptyList()
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Old Weapon", 1, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Old Armor", 4, 10, TestItemType.Armor));

        _itemDao.AddItem(CreateCoreItem(
            "Future Consumable", 11, 10, TestItemType.Consumable));

        _itemDao.AddItem(CreateCoreItem(
            "Future Valuable", 15, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(10);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetItemsAvailableAtLevel_NoItemsExist_ReturnsEmptyList()
    {
        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(10);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetItemsAvailableAtLevel_OnlyNonCoreItemsExist_ReturnsEmptyList()
    {
        // Arrange
        _itemDao.AddItem(CreateItem(
            "Generated Weapon", 10, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateItem(
            "Generated Armor", 10, 10, TestItemType.Armor));

        _itemDao.AddItem(CreateItem(
            "Generated Consumable", 10, 10, TestItemType.Consumable));

        _itemDao.AddItem(CreateItem(
            "Generated Valuable", 10, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(10);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);
    }

    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    [DataRow(TestItemType.Consumable)]
    [DataRow(TestItemType.Valuable)]
    public void GetItemsAvailableAtLevel_InvalidItemLevels_AreExcluded(
        TestItemType type)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Negative Level Item", -1, 10, type));

        _itemDao.AddItem(CreateCoreItem(
            "Zero Level Item", 0, 10, type));

        _itemDao.AddItem(CreateCoreItem(
            "Valid Item", 1, 10, type));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(1);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("Valid Item", result[0].Name);
        Assert.AreEqual(1, result[0].RequiredLevel);
    }

    [TestMethod]
    public void GetItemsAvailableAtLevel_DoesNotModifyPersistedItems()
    {
        // Arrange
        var item = CreateCoreItem(
            "Core Weapon", 5, 20, TestItemType.Weapon);

        _itemDao.AddItem(item);

        var itemId = item.Id;
        var originalValue = item.Value;
        var originalDurability = item.Durability;

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(5);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(itemId, result[0].Id);

        Assert.IsFalse(_context.ChangeTracker.HasChanges());

        _context.ChangeTracker.Clear();

        var persistedItem = _context.Items
            .Single(i => i.Id == itemId);

        Assert.AreEqual("Core Weapon", persistedItem.Name);
        Assert.AreEqual(5, persistedItem.RequiredLevel);
        Assert.AreEqual(originalValue, persistedItem.Value);
        Assert.AreEqual(originalDurability, persistedItem.Durability);
        Assert.IsTrue(persistedItem.IsCore);

        Assert.AreEqual(20, ((Weapon)persistedItem).AttackPower);
    }

    [TestMethod]
    public void GetItemsAvailableAtLevel_ReturnsUntrackedCoreTemplates()
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Core Weapon", 5, 10, TestItemType.Weapon));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(5);

        // Assert
        Assert.AreEqual(1, result.Count);

        Assert.AreEqual(
            EntityState.Detached,
            _context.Entry(result[0]).State);

        Assert.AreEqual(
            0,
            _context.ChangeTracker.Entries<Item>().Count());
    }

    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    [DataRow(TestItemType.Consumable)]
    public void GetItemsAvailableAtLevel_BeyondMaximumLevel_PreservesFunctionalItems(
        TestItemType type)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Old Item", 10, 10, type));

        _itemDao.AddItem(CreateCoreItem(
            "Eligible Item 1", 15, 10, type));

        _itemDao.AddItem(CreateCoreItem(
            "Eligible Item 2", 17, 10, type));

        _itemDao.AddItem(CreateCoreItem(
            "Highest Level Item", 19, 10, type));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(25);

        // Assert
        Assert.AreEqual(3, result.Count);

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Eligible Item 1",
                "Eligible Item 2",
                "Highest Level Item"
            },
            result.Select(item => item.Name).ToList());

        Assert.IsTrue(result.All(item => item.IsCore));

        Assert.IsTrue(
            result.All(item => item.RequiredLevel <= 25));

        Assert.IsFalse(
            result.Any(item => item.Name == "Old Item"));
    }
    
    [DataTestMethod]
    [DataRow(19)]
    [DataRow(20)]
    [DataRow(21)]
    [DataRow(24)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(100)]
    public void GetItemsAvailableAtLevel_BeyondMaximumLevel_PreservesFiveLevelWindow(
        int requestedLevel)
    {
        // Arrange
        for (int level = 1; level <= 19; level++)
        {
            _itemDao.AddItem(CreateCoreItem(
                $"Weapon Level {level}",
                level,
                10,
                TestItemType.Weapon));

            _itemDao.AddItem(CreateCoreItem(
                $"Armor Level {level}",
                level,
                10,
                TestItemType.Armor));

            _itemDao.AddItem(CreateCoreItem(
                $"Consumable Level {level}",
                level,
                10,
                TestItemType.Consumable));
        }

        _context.ChangeTracker.Clear();

        // Act
        var result =
            _itemDao.GetItemsAvailableAtLevel(requestedLevel);

        // Assert
        // Highest available functional level: 19.
        // Minimum eligible level: 19 - 5 = 14.
        // Six inclusive levels, three categories per level.
        Assert.AreEqual(18, result.Count);

        Assert.AreEqual(6, result.OfType<Weapon>().Count());
        Assert.AreEqual(6, result.OfType<Armor>().Count());
        Assert.AreEqual(6, result.OfType<Consumable>().Count());

        CollectionAssert.AreEquivalent(
            new List<int> { 14, 15, 16, 17, 18, 19 },
            result.Select(item => item.RequiredLevel)
                .Distinct()
                .ToList());

        Assert.AreEqual(
            14,
            result.Min(item => item.RequiredLevel));

        Assert.AreEqual(
            19,
            result.Max(item => item.RequiredLevel));

        Assert.IsTrue(result.All(item => item.IsCore));

        for (int level = 14; level <= 19; level++)
        {
            Assert.AreEqual(
                3,
                result.Count(item =>
                    item.RequiredLevel == level),
                $"Incorrect allocation at level {level}.");
        }
    }
    
    [TestMethod]
    public void GetItemsAvailableAtLevel_BeyondMaximumLevel_StillIncludesEligibleValuables()
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Old Weapon", 10, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Highest Weapon", 19, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Highest Armor", 19, 10, TestItemType.Armor));

        _itemDao.AddItem(CreateCoreItem(
            "Highest Consumable", 19, 10,
            TestItemType.Consumable));

        _itemDao.AddItem(CreateCoreItem(
            "Common Gem", 1, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Rare Gem", 10, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Epic Gem", 19, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Legendary Gem", 25, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Future Gem", 26, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(25);

        // Assert
        // Assert
        Assert.AreEqual(5, result.Count);

        Assert.AreEqual(1, result.OfType<Weapon>().Count());
        Assert.AreEqual(1, result.OfType<Armor>().Count());
        Assert.AreEqual(1, result.OfType<Consumable>().Count());
        Assert.AreEqual(2, result.OfType<Valuable>().Count());

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Highest Weapon",
                "Highest Armor",
                "Highest Consumable",
                "Epic Gem",
                "Legendary Gem"
            },
            result.Select(item => item.Name).ToList());

        Assert.IsFalse(result.Any(item => item.Name == "Future Gem"));
        Assert.IsFalse(result.Any(item => item.Name == "Old Weapon"));
        Assert.IsFalse(result.Any(item => item.Name == "Common Gem"));
        Assert.IsFalse(result.Any(item => item.Name == "Rare Gem"));

        Assert.IsTrue(result.All(item => item.IsCore));
        Assert.IsTrue(result.All(item => item.RequiredLevel <= 25));
        Assert.IsTrue(result.Where(item => item is not Valuable).All(item => item.RequiredLevel >= 14));
        Assert.IsTrue(result.OfType<Valuable>().All(item => item.RequiredLevel >= 12));
    }
    
    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    [DataRow(TestItemType.Consumable)]
    [DataRow(TestItemType.Valuable)]
    public void GetItemsAvailableAtLevel_NonCoreHighLevelItem_DoesNotAffectMaximumLevel(
        TestItemType nonCoreType)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Core Weapon", 15, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Core Armor", 17, 10, TestItemType.Armor));

        _itemDao.AddItem(CreateCoreItem(
            "Core Consumable", 19, 10,
            TestItemType.Consumable));

        var generatedItem = CreateItem(
            "High Level Runtime Item",
            100,
            10,
            nonCoreType);

        generatedItem.IsCore = false;

        _itemDao.AddItem(generatedItem);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(100);

        // Assert
        Assert.AreEqual(3, result.Count);

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Core Weapon",
                "Core Armor",
                "Core Consumable"
            },
            result.Select(item => item.Name).ToList());

        Assert.IsTrue(result.All(item => item.IsCore));

        Assert.IsFalse(
            result.Any(item =>
                item.Name == "High Level Runtime Item"));

        Assert.AreEqual(
            19,
            result.Max(item => item.RequiredLevel));
    }
    
    [DataTestMethod]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(100)]
    public void GetItemsAvailableAtLevel_HighLevelValuable_DoesNotAffectFunctionalMaximumLevel(
        int valuableLevel)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Core Weapon", 15, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Core Armor", 17, 10, TestItemType.Armor));

        _itemDao.AddItem(CreateCoreItem(
            "Core Consumable", 19, 10,
            TestItemType.Consumable));

        _itemDao.AddItem(CreateCoreItem(
            "High Level Gem",
            valuableLevel,
            10,
            TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result =
            _itemDao.GetItemsAvailableAtLevel(valuableLevel);

        // Assert
        Assert.AreEqual(4, result.Count);

        Assert.AreEqual(1, result.OfType<Weapon>().Count());
        Assert.AreEqual(1, result.OfType<Armor>().Count());
        Assert.AreEqual(1, result.OfType<Consumable>().Count());
        Assert.AreEqual(1, result.OfType<Valuable>().Count());

        var functionalItems = result
            .Where(item =>
                item is Weapon or Armor or Consumable)
            .ToList();

        Assert.AreEqual(
            19,
            functionalItems.Max(item => item.RequiredLevel));

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Core Weapon",
                "Core Armor",
                "Core Consumable",
                "High Level Gem"
            },
            result.Select(item => item.Name).ToList());

        var valuable = result.OfType<Valuable>().Single();

        Assert.AreEqual(valuableLevel, valuable.RequiredLevel);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(10)]
    [DataRow(20)]
    [DataRow(25)]
    [DataRow(100)]
    [DataRow(int.MaxValue)]
    public void GetItemsAvailableAtLevel_EmptyDatabase_ReturnsEmptyList(
        int requestedLevel)
    {
        // Arrange
        Assert.IsFalse(_context.Items.Any());

        // Act
        var result =
            _itemDao.GetItemsAvailableAtLevel(requestedLevel);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);

        Assert.IsFalse(
            _context.ChangeTracker.HasChanges());
    }
    
    [DataTestMethod]
    [DataRow(1, 1)]
    [DataRow(5, 2)]
    [DataRow(10, 3)]
    [DataRow(19, 4)]
    [DataRow(25, 5)]
    [DataRow(100, 5)]
    public void GetItemsAvailableAtLevel_OnlyValuablesAvailable_ReturnsEligibleValuables(
        int requestedLevel,
        int expectedCount)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Common Gem", 1, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Uncommon Gem", 5, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Rare Gem", 10, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Epic Gem", 19, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateCoreItem(
            "Legendary Gem", 25, 10, TestItemType.Valuable));

        var nonCoreValuable = CreateItem(
            "Runtime Gem", 1, 10, TestItemType.Valuable);

        nonCoreValuable.IsCore = false;

        _itemDao.AddItem(nonCoreValuable);

        _context.ChangeTracker.Clear();

        // Act
        var result =
            _itemDao.GetItemsAvailableAtLevel(requestedLevel);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(expectedCount, result.Count);

        Assert.IsTrue(
            result.All(item => item is Valuable));

        Assert.IsTrue(result.All(item => item.IsCore));

        Assert.IsTrue(
            result.All(item =>
                item.RequiredLevel <= requestedLevel));

        Assert.IsTrue(
            result.Any(item => item.Name == "Common Gem"));

        Assert.IsFalse(
            result.Any(item => item.Name == "Runtime Gem"));

        Assert.AreEqual(
            0,
            result.OfType<Weapon>().Count());

        Assert.AreEqual(
            0,
            result.OfType<Armor>().Count());

        Assert.AreEqual(
            0,
            result.OfType<Consumable>().Count());
    }
    
    [DataTestMethod]
    [DataRow(1000)]
    [DataRow(1000000)]
    [DataRow(int.MaxValue)]
    public void GetItemsAvailableAtLevel_ExtremeRequestedLevel_DoesNotReturnEmptyFunctionalPool(
        int requestedLevel)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem(
            "Excluded Weapon", 13, 10,
            TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "Minimum Level Weapon", 14, 10,
            TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "High Level Weapon", 19, 10,
            TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem(
            "High Level Armor", 19, 10,
            TestItemType.Armor));

        _itemDao.AddItem(CreateCoreItem(
            "High Level Consumable", 19, 10,
            TestItemType.Consumable));

        _itemDao.AddItem(CreateCoreItem(
            "Common Gem", 1, 10,
            TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result =
            _itemDao.GetItemsAvailableAtLevel(requestedLevel);

        // Assert
        // Assert
        Assert.AreEqual(4, result.Count);

        Assert.AreEqual(2, result.OfType<Weapon>().Count());
        Assert.AreEqual(1, result.OfType<Armor>().Count());
        Assert.AreEqual(1, result.OfType<Consumable>().Count());
        Assert.AreEqual(0, result.OfType<Valuable>().Count());

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Minimum Level Weapon",
                "High Level Weapon",
                "High Level Armor",
                "High Level Consumable"
            },
            result.Select(item => item.Name).ToList());

        Assert.IsFalse(result.Any(item => item.Name == "Excluded Weapon"));
        Assert.IsFalse(result.Any(item => item.Name == "Common Gem"));

        Assert.IsTrue(result.All(item => item.IsCore));
        Assert.IsTrue(result.All(item => item.RequiredLevel is >= 14 and <= 19));
    }
    
    [DataTestMethod]
    [DataRow(19)]
    [DataRow(25)]
    [DataRow(100)]
    [DataRow(int.MaxValue)]
    public void GetItemsAvailableAtLevel_Valuables_PreservesSevenLevelWindow(int requestedLevel)
    {
        // Arrange
        _itemDao.AddItem(CreateCoreItem("Highest Weapon", 19, 10, TestItemType.Weapon));

        _itemDao.AddItem(CreateCoreItem("Below Minimum Gem", 11, 10, TestItemType.Valuable));
        _itemDao.AddItem(CreateCoreItem("Minimum Level Gem", 12, 10, TestItemType.Valuable));
        _itemDao.AddItem(CreateCoreItem("Older Gem", 13, 10, TestItemType.Valuable));
        _itemDao.AddItem(CreateCoreItem("Middle Level Gem", 15, 10, TestItemType.Valuable));
        _itemDao.AddItem(CreateCoreItem("Highest Level Gem", 19, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetItemsAvailableAtLevel(requestedLevel);
        var valuables = result.OfType<Valuable>().ToList();

        // Assert
        Assert.AreEqual(5, result.Count);
        Assert.AreEqual(4, valuables.Count);
        Assert.AreEqual(1, result.OfType<Weapon>().Count());

        CollectionAssert.AreEquivalent(
            new[]
            {
                "Minimum Level Gem",
                "Older Gem",
                "Middle Level Gem",
                "Highest Level Gem"
            },
            valuables.Select(item => item.Name).ToArray());

        Assert.IsTrue(valuables.All(item => item.RequiredLevel >= 12));
        Assert.IsTrue(result.All(item => item.IsCore));
        Assert.IsFalse(result.Any(item => item.Name == "Below Minimum Gem"));
    }
    
    
}