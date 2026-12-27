using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Runes;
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
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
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

    private void SeedCoreItem(Item item)
    {
        // Core definitions are created through trusted database initialization,
        // not through the administrative DAO.
        Assert.IsTrue(item.IsCore, "The fixture must be marked as core.");

        _context.Items.Add(item);
        _context.SaveChanges();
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

        var originalDurability = item.Durability;

        item.Name = "Updated Item";
        item.Description = "Updated description.";
        item.RequiredLevel = 5;
        item.Value = 12.5M;
        item.Weight = 2.5M;

        // Act
        _itemDao.UpdateItem(item);
        _context.ChangeTracker.Clear();

        var result = _context.Items.Single(i => i.Id == item.Id);

        // Assert
        Assert.AreEqual("Updated Item", result.Name);
        Assert.AreEqual("Updated description.", result.Description);
        Assert.AreEqual(5, result.RequiredLevel);
        Assert.AreEqual(12.5M, result.Value);
        Assert.AreEqual(2.5M, result.Weight);
        Assert.AreEqual(originalDurability, result.Durability);
    }

    [TestMethod]
    public void UpdateItem_PersistsWeaponPropertyChanges()
    {
        // Arrange
        var weapon = (Weapon)CreateItem("Test Weapon", 1, 10, TestItemType.Weapon);
        _itemDao.AddItem(weapon);

        var originalDurability = weapon.Durability;

        weapon.AttackPower = 25;
        weapon.DamageType = DamageType.Magical;

        // Act
        _itemDao.UpdateItem(weapon);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Weapon>()
            .Single(i => i.Id == weapon.Id);

        // Assert
        Assert.AreEqual(25, result.AttackPower);
        Assert.AreEqual(DamageType.Magical, result.DamageType);
        Assert.AreEqual(originalDurability, result.Durability);
    }

    [TestMethod]
    public void UpdateItem_PersistsArmorPropertyChanges()
    {
        // Arrange
        var armor = (Armor)CreateItem("Test Armor", 1, 10, TestItemType.Armor);
        _itemDao.AddItem(armor);

        var originalDurability = armor.Durability;

        armor.DefensePower = 30;
        armor.Resistance = 15;
        armor.ArmorType = ArmorType.Chest;

        // Act
        _itemDao.UpdateItem(armor);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Armor>()
            .Single(i => i.Id == armor.Id);

        // Assert
        Assert.AreEqual(30, result.DefensePower);
        Assert.AreEqual(15, result.Resistance);
        Assert.AreEqual(ArmorType.Chest, result.ArmorType);
        Assert.AreEqual(originalDurability, result.Durability);
    }

    [TestMethod]
    public void UpdateItem_PersistsConsumablePropertyChanges()
    {
        // Arrange
        var consumable = (Consumable)CreateItem("Test Consumable", 1, 10, TestItemType.Consumable);
        _itemDao.AddItem(consumable);

        var originalDurability = consumable.Durability;

        consumable.Power = 30;
        consumable.ConsumableType = ConsumableType.Durability;

        // Act
        _itemDao.UpdateItem(consumable);
        _context.ChangeTracker.Clear();

        var result = _context.Items.OfType<Consumable>()
            .Single(i => i.Id == consumable.Id);

        // Assert
        Assert.AreEqual(30, result.Power);
        Assert.AreEqual(ConsumableType.Durability, result.ConsumableType);
        Assert.AreEqual(originalDurability, result.Durability);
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
    public void UpdateItem_CustomFlagChangedToTrue_RejectsModification()
    {
        // Arrange
        var item = CreateItem("Test Item", 1, 10, TestItemType.Valuable);
        _itemDao.AddItem(item);
        int itemId = item.Id;

        item.IsCore = true;
        item.Name = "Rejected Item";

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _itemDao.UpdateItem(item));

        // Assert
        Assert.AreEqual("Custom items cannot be converted into core game items.", exception.Message);

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var result = _context.Items.Single(i => i.Id == itemId);

        Assert.IsFalse(result.IsCore);
        Assert.AreEqual("Test Item", result.Name);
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

        SeedCoreItem(item);

        var itemId = item.Id;

        // Act & Assert
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _itemDao.DeleteItem(item));

        Assert.AreEqual("Core game items cannot be deleted.", exception.Message);

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var result = _context.Items.SingleOrDefault(i => i.Id == itemId);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsTrue(result.IsCore);
        Assert.AreEqual("Core Item", result.Name);
    }

    #region Core definition protection and write contracts

    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    [DataRow(TestItemType.Consumable)]
    [DataRow(TestItemType.Valuable)]
    public void AddItem_CoreItem_RejectsCreation(TestItemType type)
    {
        var item = CreateCoreItem("Core Item", 1, 10, type);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _itemDao.AddItem(item));

        Assert.AreEqual("Core game items cannot be created through administration.", exception.Message);
        _context.SaveChanges();
        Assert.AreEqual(0, _context.Items.Count());
    }

    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    [DataRow(TestItemType.Consumable)]
    [DataRow(TestItemType.Valuable)]
    public void UpdateItem_CoreItem_RejectsModification(TestItemType type)
    {
        var item = CreateCoreItem("Core Item", 1, 10, type);
        SeedCoreItem(item);
        int itemId = item.Id;
        decimal originalValue = item.Value;

        item.Name = "Rejected Item";
        item.Value = 99M;

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _itemDao.UpdateItem(item));

        Assert.AreEqual("Core game items cannot be modified.", exception.Message);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persisted = _context.Items.Single(i => i.Id == itemId);
        Assert.IsTrue(persisted.IsCore);
        Assert.AreEqual("Core Item", persisted.Name);
        Assert.AreEqual(originalValue, persisted.Value);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UpdateItem_CoreFlagChangedToFalse_RejectsModification(bool detached)
    {
        var item = CreateCoreItem("Core Item", 1, 10, TestItemType.Weapon);
        SeedCoreItem(item);
        int itemId = item.Id;

        if (detached)
            _context.ChangeTracker.Clear();

        item.IsCore = false;
        item.Name = "Rejected Item";

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _itemDao.UpdateItem(item));

        Assert.AreEqual("Core game items cannot be modified.", exception.Message);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persisted = _context.Items.Single(i => i.Id == itemId);
        Assert.IsTrue(persisted.IsCore);
        Assert.AreEqual("Core Item", persisted.Name);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeleteItem_CoreFlagChangedToFalse_RejectsDeletion(bool detached)
    {
        var item = CreateCoreItem("Core Item", 1, 10, TestItemType.Weapon);
        SeedCoreItem(item);
        int itemId = item.Id;

        if (detached)
            _context.ChangeTracker.Clear();

        item.IsCore = false;
        item.Name = "Rejected Item";

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _itemDao.DeleteItem(item));

        Assert.AreEqual("Core game items cannot be deleted.", exception.Message);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persisted = _context.Items.Single(i => i.Id == itemId);
        Assert.IsTrue(persisted.IsCore);
        Assert.AreEqual("Core Item", persisted.Name);
    }

    [TestMethod]
    public void UpdateItem_RejectedCoreModification_DoesNotLeakThroughLaterSaveChanges()
    {
        var item = CreateCoreItem("Core Item", 1, 10, TestItemType.Weapon);
        SeedCoreItem(item);
        int itemId = item.Id;
        decimal originalValue = item.Value;

        item.Name = "Rejected Item";
        item.Value = 99M;

        Assert.ThrowsException<InvalidOperationException>(() => _itemDao.UpdateItem(item));

        // Exercise a successful subsequent administrative save in the same context.
        var custom = CreateItem("Custom Item", 1, 10, TestItemType.Armor);
        _itemDao.AddItem(custom);

        _context.ChangeTracker.Clear();

        var persisted = _context.Items.Single(i => i.Id == itemId);
        Assert.AreEqual("Core Item", persisted.Name);
        Assert.AreEqual(originalValue, persisted.Value);
        Assert.IsTrue(persisted.IsCore);
        Assert.IsTrue(_context.Items.Any(i => i.Id == custom.Id && !i.IsCore));
        Assert.AreEqual(2, _context.Items.Count());
    }

    [DataTestMethod]
    [DataRow("add")]
    [DataRow("update")]
    [DataRow("delete")]
    public void AdministrativeWrite_WithPendingUnrelatedCoreMutation_RejectsEntireSave(string operation)
    {
        var core = CreateCoreItem("Core Item", 1, 10, TestItemType.Weapon);
        SeedCoreItem(core);
        int coreId = core.Id;
        decimal originalValue = core.Value;

        var custom = CreateItem("Custom Item", 1, 10, TestItemType.Armor);
        _itemDao.AddItem(custom);
        int customId = custom.Id;

        // The target of the administrative operation is custom, but a different
        // protected row has also been modified in this context.
        core.IsCore = false;
        core.Value = 99M;

        Action write = operation switch
        {
            "add" => () => _itemDao.AddItem(CreateItem("New Item", 1, 10, TestItemType.Valuable)),
            "update" => () =>
            {
                custom.Name = "Rejected Update";
                _itemDao.UpdateItem(custom);
            },
            "delete" => () => _itemDao.DeleteItem(custom),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        Assert.ThrowsException<InvalidOperationException>(write);

        // Do not clear tracking ourselves before the subsequent save.
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persistedCore = _context.Items.Single(i => i.Id == coreId);
        Assert.IsTrue(persistedCore.IsCore);
        Assert.AreEqual(originalValue, persistedCore.Value);

        var persistedCustom = _context.Items.Single(i => i.Id == customId);
        Assert.AreEqual("Custom Item", persistedCustom.Name);
        Assert.AreEqual(2, _context.Items.Count());
    }

    [TestMethod]
    public void DeleteItem_RejectedCoreDeletion_PreservesRuneAttachments()
    {
        // Seed a deliberately protected equipment row with an attachment
        // to prove rejected administrative deletion cannot consume the rune.
        var weapon = (Weapon)CreateCoreItem("Core Sword", 1, 10, TestItemType.Weapon);
        var inventory = CreateInventory(100);
        inventory.Capacity = 100M;
        inventory.Items.Add(weapon);

        var player = CreatePlayer("Hero",
            CreateArchetype("Warrior", ArchetypeType.Martial), inventory);

        _context.Players.Add(player);
        _context.SaveChanges();

        var rune = CreateRune("Fire Rune", 2, ElementType.Fire,
            RarityLevel.Common, TestRuneType.Weapon);

        var stack = new InventoryRune
        {
            Inventory = inventory,
            Rune = rune,
            Tier = 1,
            Quantity = 2
        };
        _context.InventoryRunes.Add(stack);
        _context.SaveChanges();

        var attachment = new EquippedRune
        {
            InventoryId = stack.InventoryId,
            RuneId = stack.RuneId,
            Tier = stack.Tier,
            InventoryRune = stack,
            Weapon = weapon
        };
        _context.EquippedRunes.Add(attachment);
        _context.SaveChanges();

        int weaponId = weapon.Id;
        int inventoryId = inventory.Id;
        int runeId = rune.Id;
        int attachmentId = attachment.Id;
        _context.ChangeTracker.Clear();

        var selected = _context.Items.OfType<Weapon>().Single(w => w.Id == weaponId);
        selected.IsCore = false;

        Assert.ThrowsException<InvalidOperationException>(() => _itemDao.DeleteItem(selected));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persistedWeapon = _context.Items.OfType<Weapon>().Single(w => w.Id == weaponId);
        Assert.IsTrue(persistedWeapon.IsCore);
        Assert.AreEqual(inventoryId, persistedWeapon.InventoryId);
        var persistedStack = _context.InventoryRunes.Include(r => r.EquippedRunes)
            .Single(r => r.InventoryId == inventoryId && r.RuneId == runeId && r.Tier == 1);

        Assert.AreEqual(2, persistedStack.Quantity);
        Assert.AreEqual(attachmentId, persistedStack.EquippedRunes.Single().Id);
        Assert.AreEqual(weaponId, persistedStack.EquippedRunes.Single().WeaponId);
        Assert.IsTrue(_context.Runes.Any(r => r.Id == runeId));
    }

    [TestMethod]
    public void UpdateItem_UnsavedItem_RejectsImplicitInsertion()
    {
        var item = CreateItem("Unsaved Item", 1, 10, TestItemType.Weapon);

        Assert.AreEqual(0, item.Id);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _itemDao.UpdateItem(item));

        _context.SaveChanges();
        Assert.AreEqual(0, _context.Items.Count());
    }

    [TestMethod]
    public void UpdateItem_MissingPersistedItem_RejectsModification()
    {
        var item = CreateItem("Missing Item", 1, 10, TestItemType.Weapon);
        item.Id = 999;

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _itemDao.UpdateItem(item));

        Assert.AreEqual("Item 999 could not be found.", exception.Message);
        _context.SaveChanges();
        Assert.AreEqual(0, _context.Items.Count());
    }

    [TestMethod]
    public void DeleteItem_MissingPersistedItem_RejectsDeletion()
    {
        var item = CreateItem("Missing Item", 1, 10, TestItemType.Weapon);
        item.Id = 999;

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _itemDao.DeleteItem(item));

        Assert.AreEqual("Item 999 could not be found.", exception.Message);
        _context.SaveChanges();
        Assert.AreEqual(0, _context.Items.Count());
    }

    #endregion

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
        SeedCoreItem(coreItem);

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

        SeedCoreItem(coreItem1);
        SeedCoreItem(coreItem2);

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
        SeedCoreItem(CreateCoreItem("Below Minimum", 4, 10, type));
        SeedCoreItem(CreateCoreItem("Minimum Level", 5, 10, type));
        SeedCoreItem(CreateCoreItem("Middle Level", 7, 10, type));
        SeedCoreItem(CreateCoreItem("Maximum Level", 10, 10, type));
        SeedCoreItem(CreateCoreItem("Above Maximum", 11, 10, type));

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
        SeedCoreItem(CreateCoreItem(
            "Low Level Gem", 1, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Old Gem", 7, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Recent Gem", 15, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Current Gem", 20, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Current Item", 10, 10, type));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem("Core Item", 10, 10, type));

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
        SeedCoreItem(CreateCoreItem(
            "Eligible Weapon", 7, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "Eligible Armor", 5, 10, TestItemType.Armor));

        SeedCoreItem(CreateCoreItem(
            "Eligible Consumable", 10, 10, TestItemType.Consumable));

        // Valuables inside and below the permitted range.
        SeedCoreItem(CreateCoreItem(
            "Old Valuable", 1, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Current Valuable", 10, 10, TestItemType.Valuable));

        // Functional items below the permitted range.
        SeedCoreItem(CreateCoreItem(
            "Old Weapon", 4, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "Old Armor", 4, 10, TestItemType.Armor));

        SeedCoreItem(CreateCoreItem(
            "Old Consumable", 4, 10, TestItemType.Consumable));

        // Items above the requested level.
        SeedCoreItem(CreateCoreItem(
            "Future Weapon", 11, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Starting Weapon", 1, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "Starting Armor", 1, 10, TestItemType.Armor));

        SeedCoreItem(CreateCoreItem(
            "Starting Consumable", 1, 10, TestItemType.Consumable));

        SeedCoreItem(CreateCoreItem(
            "Starting Valuable", 1, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Old Weapon", 1, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "Old Armor", 4, 10, TestItemType.Armor));

        SeedCoreItem(CreateCoreItem(
            "Future Consumable", 11, 10, TestItemType.Consumable));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Negative Level Item", -1, 10, type));

        SeedCoreItem(CreateCoreItem(
            "Zero Level Item", 0, 10, type));

        SeedCoreItem(CreateCoreItem(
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

        SeedCoreItem(item);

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
        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Old Item", 10, 10, type));

        SeedCoreItem(CreateCoreItem(
            "Eligible Item 1", 15, 10, type));

        SeedCoreItem(CreateCoreItem(
            "Eligible Item 2", 17, 10, type));

        SeedCoreItem(CreateCoreItem(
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
            SeedCoreItem(CreateCoreItem(
                $"Weapon Level {level}",
                level,
                10,
                TestItemType.Weapon));

            SeedCoreItem(CreateCoreItem(
                $"Armor Level {level}",
                level,
                10,
                TestItemType.Armor));

            SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Old Weapon", 10, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "Highest Weapon", 19, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "Highest Armor", 19, 10, TestItemType.Armor));

        SeedCoreItem(CreateCoreItem(
            "Highest Consumable", 19, 10,
            TestItemType.Consumable));

        SeedCoreItem(CreateCoreItem(
            "Common Gem", 1, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Rare Gem", 10, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Epic Gem", 19, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Legendary Gem", 25, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Core Weapon", 15, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "Core Armor", 17, 10, TestItemType.Armor));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Core Weapon", 15, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "Core Armor", 17, 10, TestItemType.Armor));

        SeedCoreItem(CreateCoreItem(
            "Core Consumable", 19, 10,
            TestItemType.Consumable));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Common Gem", 1, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Uncommon Gem", 5, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Rare Gem", 10, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
            "Epic Gem", 19, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem(
            "Excluded Weapon", 13, 10,
            TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "Minimum Level Weapon", 14, 10,
            TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "High Level Weapon", 19, 10,
            TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem(
            "High Level Armor", 19, 10,
            TestItemType.Armor));

        SeedCoreItem(CreateCoreItem(
            "High Level Consumable", 19, 10,
            TestItemType.Consumable));

        SeedCoreItem(CreateCoreItem(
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
        SeedCoreItem(CreateCoreItem("Highest Weapon", 19, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem("Below Minimum Gem", 11, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Minimum Level Gem", 12, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Older Gem", 13, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Middle Level Gem", 15, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Highest Level Gem", 19, 10, TestItemType.Valuable));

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