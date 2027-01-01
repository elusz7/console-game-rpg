using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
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

    private static readonly string[] ExpectedValuables =
    [
        "Minimum Level Gem",
        "Older Gem",
        "Middle Level Gem",
        "Highest Level Gem"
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
            ExpectedValuables,
            valuables.Select(item => item.Name).ToArray());

        Assert.IsTrue(valuables.All(item => item.RequiredLevel >= 12));
        Assert.IsTrue(result.All(item => item.IsCore));
        Assert.IsFalse(result.Any(item => item.Name == "Below Minimum Gem"));
    }

    private void SeedCoreWeapon(string name, int level, DamageType damageType)
    {
        var weapon = (Weapon)CreateCoreItem(name, level, 10, TestItemType.Weapon);

        weapon.DamageType = damageType;

        SeedCoreItem(weapon);
    }

    private void SeedCoreConsumable(string name, int level, ConsumableType consumableType)
    {
        var consumable = (Consumable)CreateCoreItem(name, level, 10, TestItemType.Consumable);

        consumable.ConsumableType = consumableType;

        SeedCoreItem(consumable);
    }

    private static void AssertItemNames(List<Item> items, params string[] expectedNames)
    {
        CollectionAssert.AreEquivalent(
            expectedNames,
            items.Select(item => item.Name).ToArray());
    }

    private void AssertUntrackedCoreTemplates(List<Item> items)
    {
        Assert.IsTrue(items.All(item => item.IsCore));

        foreach (var item in items)
            Assert.AreEqual(EntityState.Detached, _context.Entry(item).State);

        Assert.AreEqual(0, _context.ChangeTracker.Entries<Item>().Count());
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
    }

    #region Dungeon boss reward queries

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-10)]
    [DataRow(int.MinValue)]
    public void GetDungeonReward_InvalidLevel_ThrowsArgumentOutOfRangeException(int level)
    {
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
                _itemDao.GetDungeonReward(level, ArchetypeType.Martial));

        Assert.AreEqual("level", exception.ParamName);
        Assert.AreEqual(level, exception.ActualValue);
    }

    [TestMethod]
    public void GetDungeonReward_InvalidArchetypeType_ThrowsArgumentOutOfRangeException()
    {
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
                _itemDao.GetDungeonReward(10, (ArchetypeType)999));

        Assert.AreEqual("archetypeType", exception.ParamName);
    }

    [TestMethod]
    public void GetDungeonReward_NextLevelAvailable_ReturnsOnlyNextLevelEquipment()
    {
        // Arrange
        SeedCoreWeapon("Previous Sword", 9, DamageType.Martial);
        SeedCoreWeapon("Current Sword", 10, DamageType.Martial);
        SeedCoreWeapon("Reward Sword", 11, DamageType.Martial);
        SeedCoreWeapon("Future Sword", 12, DamageType.Martial);

        SeedCoreItem(CreateCoreItem("Reward Armor", 11, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        AssertItemNames(result, "Reward Sword", "Reward Armor");

        Assert.IsTrue(result.All(item => item.RequiredLevel == 11));
        Assert.AreEqual(1, result.OfType<Weapon>().Count());
        Assert.AreEqual(1, result.OfType<Armor>().Count());

        AssertUntrackedCoreTemplates(result);
    }

    [DataTestMethod]
    [DataRow(10, 9)]
    [DataRow(15, 14)]
    [DataRow(18, 19)]
    [DataRow(19, 19)]
    [DataRow(20, 19)]
    [DataRow(25, 19)]
    [DataRow(50, 19)]
    [DataRow(100, 19)]
    public void GetDungeonReward_MissingTargetLevel_ReturnsHighestEligibleEquipment(
        int dungeonLevel, int expectedRewardLevel)
    {
        // Arrange
        SeedCoreWeapon("Early Sword", 5, DamageType.Martial);
        SeedCoreWeapon("Intermediate Sword", 9, DamageType.Martial);
        SeedCoreWeapon("Advanced Sword", 14, DamageType.Martial);
        SeedCoreWeapon("Highest Sword", 19, DamageType.Martial);

        SeedCoreItem(CreateCoreItem("Highest Armor", 19, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(dungeonLevel, ArchetypeType.Martial);

        // Assert
        Assert.IsTrue(result.Count > 0);

        Assert.IsTrue(result.All(item =>
            item.RequiredLevel == expectedRewardLevel));

        Assert.IsTrue(result.All(item =>
            item.RequiredLevel <= dungeonLevel + 1));

        Assert.AreEqual(expectedRewardLevel == 19 ? 2 : 1, result.Count);

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetDungeonReward_GapInSeededLevels_DoesNotSelectEquipmentAboveTarget()
    {
        // Arrange
        SeedCoreWeapon("Earlier Sword", 7, DamageType.Martial);
        SeedCoreWeapon("Eligible Sword", 9, DamageType.Martial);
        SeedCoreWeapon("Future Sword", 12, DamageType.Martial);

        SeedCoreItem(CreateCoreItem("Eligible Armor", 9, 10, TestItemType.Armor));
        SeedCoreItem(CreateCoreItem("Future Armor", 13, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        AssertItemNames(result, "Eligible Sword", "Eligible Armor");

        Assert.IsTrue(result.All(item => item.RequiredLevel == 9));

        AssertUntrackedCoreTemplates(result);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, DamageType.Magical)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, DamageType.Martial)]
    public void GetDungeonReward_WeaponCompatibility_ExcludesIncompatibleWeapons(
        ArchetypeType archetypeType, DamageType compatibleType, DamageType incompatibleType)
    {
        // Arrange
        SeedCoreWeapon("Compatible Weapon", 11, compatibleType);
        SeedCoreWeapon("Incompatible Weapon", 11, incompatibleType);

        SeedCoreItem(CreateCoreItem("Reward Armor", 11, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, archetypeType);

        // Assert
        AssertItemNames(result, "Compatible Weapon", "Reward Armor");

        Assert.AreEqual(compatibleType, result.OfType<Weapon>().Single().DamageType);

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetDungeonReward_HybridArchetype_CanReceiveHybridWeapon()
    {
        // Arrange
        SeedCoreWeapon("Hybrid Weapon", 11, DamageType.Hybrid);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Hybrid);

        // Assert
        AssertItemNames(result, "Hybrid Weapon");

        Assert.AreEqual(
            DamageType.Hybrid,
            result.OfType<Weapon>().Single().DamageType);

        AssertUntrackedCoreTemplates(result);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void GetDungeonReward_ArmorAvailable_ReturnsArmorRegardlessOfArchetype(
        ArchetypeType archetypeType)
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Reward Helmet", 11, 10, TestItemType.Armor));
        SeedCoreItem(CreateCoreItem("Reward Chestplate", 11, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, archetypeType);

        // Assert
        AssertItemNames(result, "Reward Helmet", "Reward Chestplate");

        Assert.IsTrue(result.All(item => item is Armor));

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetDungeonReward_HighestLevelWeaponsIncompatible_FallsBackToCompatibleLevel()
    {
        // Arrange
        SeedCoreWeapon("Compatible Sword", 9, DamageType.Martial);
        SeedCoreWeapon("Incompatible Staff", 11, DamageType.Magical);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        AssertItemNames(result, "Compatible Sword");

        Assert.AreEqual(9, result.Single().RequiredLevel);

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetDungeonReward_HigherLevelCompatibleArmor_TakesPriorityOverLowerLevelWeapon()
    {
        // Arrange
        SeedCoreWeapon("Compatible Sword", 9, DamageType.Martial);
        SeedCoreWeapon("Incompatible Staff", 11, DamageType.Magical);

        SeedCoreItem(CreateCoreItem("Reward Armor", 11, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        AssertItemNames(result, "Reward Armor");

        Assert.IsInstanceOfType<Armor>(result.Single());
        Assert.AreEqual(11, result.Single().RequiredLevel);
    }

    [TestMethod]
    public void GetDungeonReward_OnlyIncompatibleWeaponsAvailable_ReturnsEmptyList()
    {
        // Arrange
        SeedCoreWeapon("Magic Staff", 9, DamageType.Magical);
        SeedCoreWeapon("Advanced Magic Staff", 11, DamageType.Magical);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetDungeonReward_HigherLevelNonCoreEquipment_DoesNotAffectRewardLevel()
    {
        // Arrange
        SeedCoreWeapon("Core Sword", 9, DamageType.Martial);
        SeedCoreItem(CreateCoreItem("Core Armor", 9, 10, TestItemType.Armor));

        _itemDao.AddItem(CreateItem("Generated Sword", 11, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Generated Armor", 11, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        AssertItemNames(result, "Core Sword", "Core Armor");

        Assert.IsTrue(result.All(item => item.RequiredLevel == 9));

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetDungeonReward_ConsumablesAndValuables_DoNotAffectRewardLevel()
    {
        // Arrange
        SeedCoreWeapon("Core Sword", 9, DamageType.Martial);

        SeedCoreItem(CreateCoreItem("Advanced Potion", 11, 10, TestItemType.Consumable));
        SeedCoreItem(CreateCoreItem("Rare Ruby", 11, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        AssertItemNames(result, "Core Sword");

        Assert.AreEqual(9, result.Single().RequiredLevel);

        Assert.IsFalse(result.Any(item => item is Consumable or Valuable));
    }

    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    public void GetDungeonReward_InvalidRequiredLevels_AreExcluded(TestItemType type)
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Negative Level Equipment", -1, 10, type));
        SeedCoreItem(CreateCoreItem("Zero Level Equipment", 0, 10, type));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetDungeonReward_OnlyFutureEquipmentAvailable_ReturnsEmptyList()
    {
        // Arrange
        SeedCoreWeapon("Future Sword", 12, DamageType.Martial);

        SeedCoreItem(CreateCoreItem("Future Armor", 15, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetDungeonReward_NoEquipmentAvailable_ReturnsEmptyList()
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Health Potion", 10, 10, TestItemType.Consumable));
        SeedCoreItem(CreateCoreItem("Ruby", 11, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetDungeonReward_OnlyNonCoreEquipmentAvailable_ReturnsEmptyList()
    {
        // Arrange
        _itemDao.AddItem(CreateItem("Generated Sword", 11, 10, TestItemType.Weapon));
        _itemDao.AddItem(CreateItem("Generated Armor", 11, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetDungeonReward_MultipleEligibleTemplates_ReturnsAllTemplatesInIdOrder()
    {
        // Arrange
        SeedCoreWeapon("Reward Sword A", 11, DamageType.Martial);
        SeedCoreItem(CreateCoreItem("Reward Armor A", 11, 10, TestItemType.Armor));
        SeedCoreWeapon("Reward Sword B", 11, DamageType.Martial);
        SeedCoreItem(CreateCoreItem("Reward Armor B", 11, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Gameplay template selection should not depend on administrative sorting.
        _itemDao.SortOrder = "DESC";

        // Act
        var result = _itemDao.GetDungeonReward(10, ArchetypeType.Martial);

        // Assert
        AssertItemNames(result,
            "Reward Sword A",
            "Reward Armor A",
            "Reward Sword B",
            "Reward Armor B");

        CollectionAssert.AreEqual(
            result.Select(item => item.Id).OrderBy(id => id).ToArray(),
            result.Select(item => item.Id).ToArray());

        AssertUntrackedCoreTemplates(result);
    }

    #endregion

    #region Dungeon healing consumable queries

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-10)]
    [DataRow(int.MinValue)]
    public void GetHealingConsumablesAtLevel_InvalidLevel_ThrowsArgumentOutOfRangeException(
        int level)
    {
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _itemDao.GetHealingConsumablesAtLevel(level));

        Assert.AreEqual("level", exception.ParamName);
        Assert.AreEqual(level, exception.ActualValue);
    }

    [TestMethod]
    public void GetHealingConsumablesAtLevel_MixedConsumableTypes_ReturnsOnlyHealthConsumables()
    {
        // Arrange
        SeedCoreConsumable("Health Potion", 10, ConsumableType.Health);
        SeedCoreConsumable("Greater Health Potion", 10, ConsumableType.Health);
        SeedCoreConsumable("Resource Potion", 10, ConsumableType.Resource);
        SeedCoreConsumable("Repair Kit", 10, ConsumableType.Durability);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetHealingConsumablesAtLevel(10);

        // Assert
        AssertItemNames(result, "Health Potion", "Greater Health Potion");

        Assert.IsTrue(result.All(item =>
            item is Consumable { ConsumableType: ConsumableType.Health }));

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetHealingConsumablesAtLevel_PreservesFiveLevelAvailabilityWindow()
    {
        // Arrange
        SeedCoreConsumable("Old Potion", 4, ConsumableType.Health);
        SeedCoreConsumable("Minimum Level Potion", 5, ConsumableType.Health);
        SeedCoreConsumable("Middle Level Potion", 7, ConsumableType.Health);
        SeedCoreConsumable("Current Level Potion", 10, ConsumableType.Health);
        SeedCoreConsumable("Future Potion", 11, ConsumableType.Health);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetHealingConsumablesAtLevel(10);

        // Assert
        AssertItemNames(result,
            "Minimum Level Potion",
            "Middle Level Potion",
            "Current Level Potion");

        Assert.IsTrue(result.All(item =>
            item.RequiredLevel is >= 5 and <= 10));

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetHealingConsumablesAtLevel_NonCoreHealthConsumables_AreExcluded()
    {
        // Arrange
        SeedCoreConsumable("Core Health Potion", 10, ConsumableType.Health);

        var generatedPotion = (Consumable)CreateItem(
            "Generated Health Potion", 10, 10, TestItemType.Consumable);

        generatedPotion.ConsumableType = ConsumableType.Health;

        _itemDao.AddItem(generatedPotion);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetHealingConsumablesAtLevel(10);

        // Assert
        AssertItemNames(result, "Core Health Potion");

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetHealingConsumablesAtLevel_OtherItemTypes_AreExcluded()
    {
        // Arrange
        SeedCoreConsumable("Health Potion", 10, ConsumableType.Health);

        SeedCoreItem(CreateCoreItem("Sword", 10, 10, TestItemType.Weapon));
        SeedCoreItem(CreateCoreItem("Armor", 10, 10, TestItemType.Armor));
        SeedCoreItem(CreateCoreItem("Ruby", 10, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetHealingConsumablesAtLevel(10);

        // Assert
        AssertItemNames(result, "Health Potion");

        Assert.IsTrue(result.All(item => item is Consumable));
    }

    [TestMethod]
    public void GetHealingConsumablesAtLevel_InvalidRequiredLevels_AreExcluded()
    {
        // Arrange
        SeedCoreConsumable("Negative Level Potion", -1, ConsumableType.Health);
        SeedCoreConsumable("Zero Level Potion", 0, ConsumableType.Health);
        SeedCoreConsumable("Valid Potion", 1, ConsumableType.Health);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetHealingConsumablesAtLevel(1);

        // Assert
        AssertItemNames(result, "Valid Potion");

        Assert.AreEqual(1, result.Single().RequiredLevel);
    }

    [DataTestMethod]
    [DataRow(19)]
    [DataRow(20)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(100)]
    [DataRow(int.MaxValue)]
    public void GetHealingConsumablesAtLevel_BeyondMaximumLevel_PreservesEligibleConsumables(
        int dungeonLevel)
    {
        // Arrange
        SeedCoreConsumable("Old Health Potion", 13, ConsumableType.Health);
        SeedCoreConsumable("Minimum Level Potion", 14, ConsumableType.Health);
        SeedCoreConsumable("Advanced Health Potion", 17, ConsumableType.Health);
        SeedCoreConsumable("Highest Health Potion", 19, ConsumableType.Health);

        SeedCoreConsumable("Highest Repair Kit", 19, ConsumableType.Durability);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetHealingConsumablesAtLevel(dungeonLevel);

        // Assert
        AssertItemNames(result,
            "Minimum Level Potion",
            "Advanced Health Potion",
            "Highest Health Potion");

        Assert.IsTrue(result.All(item =>
            item.RequiredLevel is >= 14 and <= 19));

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetHealingConsumablesAtLevel_NoHealthConsumablesAvailable_ReturnsEmptyList()
    {
        // Arrange
        SeedCoreConsumable("Resource Potion", 10, ConsumableType.Resource);
        SeedCoreConsumable("Repair Kit", 10, ConsumableType.Durability);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetHealingConsumablesAtLevel(10);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetHealingConsumablesAtLevel_OnlyFutureHealthConsumables_ReturnsEmptyList()
    {
        // Arrange
        SeedCoreConsumable("Future Health Potion", 11, ConsumableType.Health);

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetHealingConsumablesAtLevel(10);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetHealingConsumablesAtLevel_OnlyOutdatedHealingTemplates_ReturnsEmptyList()
    {
        // Arrange
        SeedCoreConsumable("Old Health Potion", 4, ConsumableType.Health);
        SeedCoreConsumable("Current Resource Potion", 10, ConsumableType.Resource);

        SeedCoreItem(CreateCoreItem("Current Sword", 10, 10, TestItemType.Weapon));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetHealingConsumablesAtLevel(10);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    #endregion

    #region Dungeon valuable queries

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-10)]
    [DataRow(int.MinValue)]
    public void GetValuablesAvailableAtLevel_InvalidLevel_ThrowsArgumentOutOfRangeException(
        int level)
    {
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _itemDao.GetValuablesAvailableAtLevel(level));

        Assert.AreEqual("level", exception.ParamName);
        Assert.AreEqual(level, exception.ActualValue);
    }

    [TestMethod]
    public void GetValuablesAvailableAtLevel_MixedItemTypes_ReturnsOnlyValuables()
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Ruby", 10, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Sapphire", 10, 10, TestItemType.Valuable));

        SeedCoreItem(CreateCoreItem("Sword", 10, 10, TestItemType.Weapon));
        SeedCoreItem(CreateCoreItem("Armor", 10, 10, TestItemType.Armor));
        SeedCoreItem(CreateCoreItem("Potion", 10, 10, TestItemType.Consumable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetValuablesAvailableAtLevel(10);

        // Assert
        AssertItemNames(result, "Ruby", "Sapphire");

        Assert.IsTrue(result.All(item => item is Valuable));

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetValuablesAvailableAtLevel_PreservesSevenLevelAvailabilityWindow()
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Current Sword", 10, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem("Old Gem", 2, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Minimum Level Gem", 3, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Middle Level Gem", 7, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Current Gem", 10, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Future Gem", 11, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetValuablesAvailableAtLevel(10);

        // Assert
        AssertItemNames(result,
            "Minimum Level Gem",
            "Middle Level Gem",
            "Current Gem");

        Assert.IsTrue(result.All(item =>
            item.RequiredLevel is >= 3 and <= 10));

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetValuablesAvailableAtLevel_NonCoreValuables_AreExcluded()
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Core Ruby", 10, 10, TestItemType.Valuable));

        _itemDao.AddItem(CreateItem("Generated Ruby", 10, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetValuablesAvailableAtLevel(10);

        // Assert
        AssertItemNames(result, "Core Ruby");

        AssertUntrackedCoreTemplates(result);
    }

    [DataTestMethod]
    [DataRow(20)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(100)]
    [DataRow(int.MaxValue)]
    public void GetValuablesAvailableAtLevel_BeyondFunctionalMaximum_PreservesSevenLevelWindow(
        int dungeonLevel)
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Highest Sword", 19, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem("Old Gem", 11, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Minimum Level Gem", 12, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Middle Level Gem", 15, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Higher Level Gem", 19, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetValuablesAvailableAtLevel(dungeonLevel);

        // Assert
        AssertItemNames(result,
            "Minimum Level Gem",
            "Middle Level Gem",
            "Higher Level Gem");

        Assert.IsTrue(result.All(item => item.RequiredLevel >= 12));
        Assert.IsTrue(result.All(item => item.RequiredLevel <= dungeonLevel));

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetValuablesAvailableAtLevel_ValuablesAboveFunctionalMaximum_RemainAvailable()
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Highest Functional Item", 19, 10, TestItemType.Weapon));

        SeedCoreItem(CreateCoreItem("Epic Gem", 19, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Legendary Gem", 25, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Future Gem", 26, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetValuablesAvailableAtLevel(25);

        // Assert
        AssertItemNames(result, "Epic Gem", "Legendary Gem");

        Assert.AreEqual(25, result.Max(item => item.RequiredLevel));

        AssertUntrackedCoreTemplates(result);
    }

    [DataTestMethod]
    [DataRow(1, 1)]
    [DataRow(5, 2)]
    [DataRow(10, 3)]
    [DataRow(25, 4)]
    [DataRow(100, 4)]
    public void GetValuablesAvailableAtLevel_WithoutFunctionalTemplates_ReturnsEligibleValuables(
        int dungeonLevel, int expectedCount)
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Common Gem", 1, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Uncommon Gem", 5, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Rare Gem", 10, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Legendary Gem", 25, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetValuablesAvailableAtLevel(dungeonLevel);

        // Assert
        Assert.AreEqual(expectedCount, result.Count);

        Assert.IsTrue(result.All(item => item.RequiredLevel <= dungeonLevel));
        Assert.IsTrue(result.All(item => item is Valuable));

        Assert.IsTrue(result.Any(item => item.Name == "Common Gem"));

        AssertUntrackedCoreTemplates(result);
    }

    [TestMethod]
    public void GetValuablesAvailableAtLevel_InvalidRequiredLevels_AreExcluded()
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Negative Level Gem", -1, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Zero Level Gem", 0, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Valid Gem", 1, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetValuablesAvailableAtLevel(1);

        // Assert
        AssertItemNames(result, "Valid Gem");
    }

    [TestMethod]
    public void GetValuablesAvailableAtLevel_NoValuablesAvailable_ReturnsEmptyList()
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Sword", 10, 10, TestItemType.Weapon));
        SeedCoreItem(CreateCoreItem("Armor", 10, 10, TestItemType.Armor));
        SeedCoreItem(CreateCoreItem("Health Potion", 10, 10, TestItemType.Consumable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetValuablesAvailableAtLevel(10);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetValuablesAvailableAtLevel_OnlyFutureValuables_ReturnsEmptyList()
    {
        // Arrange
        SeedCoreItem(CreateCoreItem("Future Gem", 11, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetValuablesAvailableAtLevel(10);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    #endregion

    #region Dungeon loot query integrity

    private List<Item> QueryDungeonLoot(string query, int level = 10)
    {
        return query switch
        {
            "reward" => _itemDao.GetDungeonReward(level, ArchetypeType.Martial),
            "healing" => _itemDao.GetHealingConsumablesAtLevel(level),
            "valuables" => _itemDao.GetValuablesAvailableAtLevel(level),

            _ => throw new ArgumentOutOfRangeException(nameof(query))
        };
    }

    [DataTestMethod]
    [DataRow("reward")]
    [DataRow("healing")]
    [DataRow("valuables")]
    public void DungeonLootQuery_EmptyDatabase_ReturnsEmptyList(string query)
    {
        // Arrange
        Assert.IsFalse(_context.Items.Any());

        // Act
        var result = QueryDungeonLoot(query);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);

        AssertUntrackedCoreTemplates(result);
    }

    [DataTestMethod]
    [DataRow("reward")]
    [DataRow("healing")]
    [DataRow("valuables")]
    public void DungeonLootQuery_ReturnsDetachedCoreTemplates(string query)
    {
        // Arrange
        SeedCoreWeapon("Core Sword", 10, DamageType.Martial);
        SeedCoreConsumable("Core Health Potion", 10, ConsumableType.Health);
        SeedCoreItem(CreateCoreItem("Core Ruby", 10, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var result = QueryDungeonLoot(query);

        // Assert
        Assert.AreEqual(1, result.Count);

        AssertUntrackedCoreTemplates(result);
    }

    [DataTestMethod]
    [DataRow("reward")]
    [DataRow("healing")]
    [DataRow("valuables")]
    public void DungeonLootQuery_ModifyingReturnedTemplate_DoesNotModifyPersistedItem(string query)
    {
        // Arrange
        SeedCoreWeapon("Core Sword", 10, DamageType.Martial);
        SeedCoreConsumable("Core Health Potion", 10, ConsumableType.Health);
        SeedCoreItem(CreateCoreItem("Core Ruby", 10, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        var template = QueryDungeonLoot(query).Single();

        var itemId = template.Id;
        var originalName = template.Name;
        var originalLevel = template.RequiredLevel;
        var originalValue = template.Value;
        var originalDurability = template.Durability;

        // Act
        template.Name = "Modified Runtime Template";
        template.RequiredLevel = 99;
        template.Value = 999M;
        template.IsCore = false;

        Assert.IsFalse(_context.ChangeTracker.HasChanges());
        Assert.AreEqual(0, _context.SaveChanges());

        _context.ChangeTracker.Clear();

        // Assert
        var persisted = _context.Items.AsNoTracking()
            .Single(item => item.Id == itemId);

        Assert.AreEqual(originalName, persisted.Name);
        Assert.AreEqual(originalLevel, persisted.RequiredLevel);
        Assert.AreEqual(originalValue, persisted.Value);
        Assert.AreEqual(originalDurability, persisted.Durability);

        Assert.IsTrue(persisted.IsCore);
        Assert.AreEqual(3, _context.Items.Count());
    }

    [DataTestMethod]
    [DataRow("reward")]
    [DataRow("healing")]
    [DataRow("valuables")]
    public void DungeonLootQuery_RepeatedQueries_ReturnIndependentTemplateInstances(string query)
    {
        // Arrange
        SeedCoreWeapon("Core Sword", 10, DamageType.Martial);
        SeedCoreConsumable("Core Health Potion", 10, ConsumableType.Health);
        SeedCoreItem(CreateCoreItem("Core Ruby", 10, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        var first = QueryDungeonLoot(query).Single();
        var originalName = first.Name;

        first.Name = "Modified Template";

        var second = QueryDungeonLoot(query).Single();

        // Assert
        Assert.AreNotSame(first, second);
        Assert.AreEqual(first.Id, second.Id);
        Assert.AreEqual(originalName, second.Name);

        Assert.IsTrue(second.IsCore);

        Assert.AreEqual(EntityState.Detached, _context.Entry(first).State);
        Assert.AreEqual(EntityState.Detached, _context.Entry(second).State);

        Assert.IsFalse(_context.ChangeTracker.HasChanges());
    }

    [DataTestMethod]
    [DataRow("reward")]
    [DataRow("healing")]
    [DataRow("valuables")]
    public void DungeonLootQuery_ReturnsResultsInIdOrderRegardlessOfAdministrativeSortOrder(
        string query)
    {
        // Arrange
        SeedCoreWeapon("Sword Z", 10, DamageType.Martial);
        SeedCoreWeapon("Sword A", 10, DamageType.Martial);

        SeedCoreConsumable("Potion Z", 10, ConsumableType.Health);
        SeedCoreConsumable("Potion A", 10, ConsumableType.Health);

        SeedCoreItem(CreateCoreItem("Gem Z", 10, 10, TestItemType.Valuable));
        SeedCoreItem(CreateCoreItem("Gem A", 10, 10, TestItemType.Valuable));

        _context.ChangeTracker.Clear();

        // Act
        _itemDao.SortOrder = "ASC";
        var ascending = QueryDungeonLoot(query);

        _itemDao.SortOrder = "DESC";
        var descending = QueryDungeonLoot(query);

        _itemDao.SortOrder = "INVALID";
        var invalid = QueryDungeonLoot(query);

        // Assert
        Assert.AreEqual(2, ascending.Count);
        Assert.AreEqual(2, descending.Count);
        Assert.AreEqual(2, invalid.Count);

        var expectedIds = ascending.Select(item => item.Id)
            .OrderBy(id => id)
            .ToArray();

        CollectionAssert.AreEqual(
            expectedIds,
            ascending.Select(item => item.Id).ToArray());

        CollectionAssert.AreEqual(
            expectedIds,
            descending.Select(item => item.Id).ToArray());

        CollectionAssert.AreEqual(
            expectedIds,
            invalid.Select(item => item.Id).ToArray());

        AssertUntrackedCoreTemplates(ascending);
        AssertUntrackedCoreTemplates(descending);
        AssertUntrackedCoreTemplates(invalid);
    }

    #endregion

    [DataTestMethod]
    [DataRow(1000)]
    [DataRow(1000000)]
    [DataRow(int.MaxValue)]
    public void GetDungeonReward_ExtremeRequestedLevel_ReturnsHighestCompatibleEquipment(
        int dungeonLevel)
    {
        // Arrange
        SeedCoreWeapon("Lower Sword", 15, DamageType.Martial);
        SeedCoreWeapon("Highest Compatible Sword", 19, DamageType.Martial);
        SeedCoreWeapon("Incompatible Staff", 25, DamageType.Magical);

        SeedCoreItem(CreateCoreItem("Highest Armor", 19, 10, TestItemType.Armor));

        _context.ChangeTracker.Clear();

        // Act
        var result = _itemDao.GetDungeonReward(dungeonLevel, ArchetypeType.Martial);

        // Assert
        AssertItemNames(result, "Highest Compatible Sword", "Highest Armor");

        Assert.IsTrue(result.All(item => item.RequiredLevel == 19));

        AssertUntrackedCoreTemplates(result);
    }
}