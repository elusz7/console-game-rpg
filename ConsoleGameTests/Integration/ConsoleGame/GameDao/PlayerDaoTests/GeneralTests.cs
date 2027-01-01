using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class GeneralTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    private PlayerDao _playerDao = null!;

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

        // Use the real DAO and helper.
        _playerDao = new PlayerDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        // Dispose the context before closing its database connection.
        _context.Dispose();
        _connection.Dispose();
    }

    [TestMethod]
    public void AddPlayer_PersistsPlayerAndRelatedInventory()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("TestPlayer", archetype, inventory);

        // Act
        _playerDao.AddPlayer(player);

        // Clear tracked entities to force a database reload.
        _context.ChangeTracker.Clear();

        var result = _context.Players
            .Include(p => p.Inventory)
            .Single(p => p.Name == "TestPlayer");

        // Assert
        Assert.IsNotNull(result);
        Assert.IsTrue(result.Id > 0);

        Assert.IsTrue(result.Inventory.Id > 0);
        Assert.AreEqual(100, result.Inventory.Gold);

        Assert.AreEqual(result.Id, result.Inventory.PlayerId);
    }

    [TestMethod]
    public void AddPlayer_WithExistingArchetype_ReferencesExistingArchetype()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);

        _context.Archetypes.Add(archetype);
        _context.SaveChanges();

        var existingArchetypeId = archetype.Id;

        var inventory = CreateInventory(100);
        var player = CreatePlayer("TestPlayer", archetype, inventory);

        // Act
        _playerDao.AddPlayer(player);

        // Clear tracked entities to force a database reload.
        _context.ChangeTracker.Clear();

        var result = _context.Players
            .Include(p => p.Archetype)
            .Single(p => p.Name == "TestPlayer");

        var archetypeCount = _context.Archetypes
            .Count(a => a.Name == "Warrior");

        // Assert
        Assert.AreEqual(existingArchetypeId, result.ArchetypeId);
        Assert.AreEqual(existingArchetypeId, result.Archetype.Id);
        Assert.AreEqual(1, archetypeCount);
    }

    [TestMethod]
    public void UpdatePlayer_PersistsTrackedPlayerChanges()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);

        var inventory = CreateInventory(100);
        var player = CreatePlayer("TestPlayer", archetype, inventory);

        _playerDao.AddPlayer(player);

        var playerId = player.Id;

        // Retrieve the tracked player.
        var trackedPlayer = _context.Players
            .Single(p => p.Id == playerId);

        // Act
        trackedPlayer.Level = 5;
        trackedPlayer.MaxHealth = 75;

        _playerDao.UpdatePlayer(trackedPlayer);

        // Clear tracked entities to force a database reload.
        _context.ChangeTracker.Clear();

        var result = _context.Players
            .Single(p => p.Id == playerId);

        // Assert
        Assert.AreEqual(5, result.Level);
        Assert.AreEqual(75, result.MaxHealth);
    }

    [TestMethod]
    public void UpdatePlayer_DetachedPlayer_DoesNotPersistChanges()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("TestPlayer", archetype, inventory);

        _playerDao.AddPlayer(player);

        var playerId = player.Id;

        _context.ChangeTracker.Clear();

        var detachedPlayer = _playerDao.GetPlayerByIdNoTracking(playerId);
        Assert.IsNotNull(detachedPlayer);

        var originalLevel = detachedPlayer.Level;
        var originalMaxHealth = detachedPlayer.MaxHealth;

        // Act
        detachedPlayer.Level = 5;
        detachedPlayer.MaxHealth = 75;

        _playerDao.UpdatePlayer(detachedPlayer);

        _context.ChangeTracker.Clear();

        var persistedPlayer = _context.Players
            .Single(p => p.Id == playerId);

        // Assert
        Assert.AreEqual(originalLevel, persistedPlayer.Level);
        Assert.AreEqual(originalMaxHealth, persistedPlayer.MaxHealth);
    }

    [TestMethod]
    public void UpdatePlayer_PersistsTrackedInventoryChanges()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("TestPlayer", archetype, inventory);

        _playerDao.AddPlayer(player);

        var playerId = player.Id;

        // Retrieve the tracked player and inventory.
        var trackedPlayer = _context.Players
            .Include(p => p.Inventory)
            .Single(p => p.Id == playerId);

        // Act
        trackedPlayer.Inventory.Gold = 250;
        trackedPlayer.Inventory.Capacity = 20M;

        _playerDao.UpdatePlayer(trackedPlayer);

        // Clear tracked entities to force a database reload.
        _context.ChangeTracker.Clear();

        var result = _context.Players
            .Include(p => p.Inventory)
            .Single(p => p.Id == playerId);

        // Assert
        Assert.AreEqual(250, result.Inventory.Gold);
        Assert.AreEqual(20M, result.Inventory.Capacity);
    }

    [TestMethod]
    public void UpdatePlayer_PersistsTrackedItemChanges()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("TestPlayer", archetype, inventory);

        var weapon = (Weapon)CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        inventory.AddItem(weapon);

        _playerDao.AddPlayer(player);

        var playerId = player.Id;
        var weaponId = weapon.Id;

        // Retrieve the tracked player, inventory, and items.
        var trackedPlayer = _context.Players
            .Include(p => p.Inventory)
            .ThenInclude(i => i.Items)
            .Single(p => p.Id == playerId);

        var trackedWeapon = trackedPlayer.Inventory.Items
            .Single(i => i.Id == weaponId);

        // Act
        trackedWeapon.Name = "Enhanced Iron Sword";
        trackedWeapon.Value = 25M;
        trackedWeapon.Durability = 8;

        _playerDao.UpdatePlayer(trackedPlayer);

        // Clear tracked entities to force a database reload.
        _context.ChangeTracker.Clear();

        var result = _context.Players
            .Include(p => p.Inventory)
            .ThenInclude(i => i.Items)
            .Single(p => p.Id == playerId);

        var resultWeapon = result.Inventory.Items
            .OfType<Weapon>()
            .Single(i => i.Id == weaponId);

        // Assert
        Assert.AreEqual("Enhanced Iron Sword", resultWeapon.Name);
        Assert.AreEqual(25M, resultWeapon.Value);
        Assert.AreEqual(8, resultWeapon.Durability);
    }

    [TestMethod]
    public void DeletePlayer_RemovesPlayerAndAppliesInventoryDeleteBehavior()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(100);

        var weapon = (Weapon)CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        inventory.Items.Add(weapon);

        var player = CreatePlayer("TestPlayer", archetype, inventory);
        _playerDao.AddPlayer(player);

        var playerId = player.Id;
        var inventoryId = inventory.Id;
        var weaponId = weapon.Id;
        var archetypeId = archetype.Id;

        // Retrieve the tracked player.
        var trackedPlayer = _context.Players
            .Single(p => p.Id == playerId);

        // Act
        _playerDao.DeletePlayer(trackedPlayer);

        // Clear tracked entities to force database verification.
        _context.ChangeTracker.Clear();

        // Assert
        Assert.IsFalse(_context.Players
            .Any(p => p.Id == playerId));

        Assert.IsFalse(_context.Inventories
            .Any(i => i.Id == inventoryId));

        var resultWeapon = _context.Items
            .OfType<Weapon>()
            .SingleOrDefault(i => i.Id == weaponId);

        Assert.IsNotNull(resultWeapon);
        Assert.IsNull(resultWeapon.InventoryId);

        Assert.IsTrue(_context.Archetypes
            .Any(a => a.Id == archetypeId));
    }

    [TestMethod]
    public void DeletePlayer_RemovesInventoryOwnershipRecordsButPreservesDefinitions()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();

        var rune = CreateRune("Flame Rune", 10, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        var ingredient = CreateIngredient("Fire Essence", ComponentType.Core);

        _context.Runes.Add(rune);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();

        var inventory = CreateInventory(100);
        inventory.Runes.Add(new InventoryRune
        {
            RuneId = rune.Id,
            Quantity = 2,
            Tier = 1
        });
        inventory.Ingredients.Add(new InventoryIngredient
        {
            IngredientId = ingredient.Id,
            Quantity = 5
        });

        var player = CreatePlayer("TestPlayer", archetype, inventory);
        _playerDao.AddPlayer(player);

        var playerId = player.Id;
        var inventoryId = inventory.Id;
        var runeId = rune.Id;
        var ingredientId = ingredient.Id;

        // Act
        _playerDao.DeletePlayer(player);

        // Assert
        _context.ChangeTracker.Clear();

        Assert.IsNull(_context.Players.SingleOrDefault(p => p.Id == playerId));
        Assert.IsNull(_context.Inventories.SingleOrDefault(i => i.Id == inventoryId));

        Assert.AreEqual(0, _context.InventoryRunes
            .Count(ir => ir.InventoryId == inventoryId));

        Assert.AreEqual(0, _context.InventoryIngredients
            .Count(ii => ii.InventoryId == inventoryId));

        Assert.IsNotNull(_context.Runes.SingleOrDefault(r => r.Id == runeId));
        Assert.IsNotNull(_context.Ingredients.SingleOrDefault(i => i.Id == ingredientId));
    }

    [TestMethod]
    public void GetPlayerByName_ReturnsPlayerWithInventoryAndItems()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(150);

        var weapon = (Weapon)CreateItem(
            "Iron Sword", 1, 10, TestItemType.Weapon);

        var armor = (Armor)CreateItem(
            "Iron Armor", 1, 8, TestItemType.Armor);

        inventory.Items.Add(weapon);
        inventory.Items.Add(armor);

        var player = CreatePlayer("TestPlayer", archetype, inventory);

        _playerDao.AddPlayer(player);

        // Clear tracked entities to ensure retrieval from the database.
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByName("TestPlayer");

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("TestPlayer", result.Name);

        Assert.IsNotNull(result.Inventory);
        Assert.AreEqual(150, result.Inventory.Gold);
        Assert.AreEqual(2, result.Inventory.Items.Count);

        Assert.IsTrue(result.Inventory.Items.OfType<Weapon>()
            .Any(i => i.Name == "Iron Sword"));

        Assert.IsTrue(result.Inventory.Items.OfType<Armor>()
            .Any(i => i.Name == "Iron Armor"));
    }

    [TestMethod]
    public void GetPlayerByName_IsCaseInsensitive()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("DragonSlayer", archetype, inventory);

        _playerDao.AddPlayer(player);

        // Act
        var result = _playerDao.GetPlayerByName("dRaGoNsLaYeR");

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(player.Id, result.Id);
        Assert.AreEqual("DragonSlayer", result.Name);
    }

    [TestMethod]
    public void GetPlayerByName_ReturnsNullWhenPlayerDoesNotExist()
    {
        // Act
        var result = _playerDao.GetPlayerByName("MissingPlayer");

        // Assert
        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetPlayerByName_RebuildsEquipment()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(150);

        var equippedWeapon = (Weapon)CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        equippedWeapon.Equip();

        var unequippedWeapon = CreateItem("Wooden Bow", 1, 5, TestItemType.Weapon);

        var equippedArmor = (Armor)CreateItem("Iron Armor", 1, 8, TestItemType.Armor);
        equippedArmor.Equip();

        inventory.Items.Add(equippedWeapon);
        inventory.Items.Add(unequippedWeapon);
        inventory.Items.Add(equippedArmor);

        var player = CreatePlayer("TestPlayer", archetype, inventory);

        _playerDao.AddPlayer(player);

        // Clear tracked entities to force a database reload.
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByName("TestPlayer");

        // Assert
        Assert.IsNotNull(result);

        var equipment = result.Equipment.OfType<Item>().ToList();

        Assert.AreEqual(2, equipment.Count);
        Assert.IsTrue(equipment.Any(i => i.Name == "Iron Sword"));
        Assert.IsTrue(equipment.Any(i => i.Name == "Iron Armor"));
        Assert.IsFalse(equipment.Any(i => i.Name == "Wooden Bow"));
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_ReturnsPlayerWithCompleteGameplayRelationships()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);

        var skill = CreateSkill("Power Strike", TestSkillType.Martial);
        archetype.Skills.Add(skill);

        var inventory = CreateInventory(150);
        var weapon = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        var armor = CreateItem("Iron Armor", 1, 8, TestItemType.Armor);

        inventory.Items.Add(weapon);
        inventory.Items.Add(armor);

        var player = CreatePlayer("TestPlayer", archetype, inventory);

        _playerDao.AddPlayer(player);

        // Add rune and ingredient definitions and ownership records.
        var rune = CreateRune("Flame Rune", 10, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);

        var ingredient = CreateIngredient("Fire Crystal", ComponentType.MonsterPart);

        _context.Runes.Add(rune);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();

        var inventoryRune = new InventoryRune
        {
            InventoryId = inventory.Id,
            RuneId = rune.Id,
            Tier = 1,
            Quantity = 2
        };

        var inventoryIngredient = new InventoryIngredient
        {
            InventoryId = inventory.Id,
            IngredientId = ingredient.Id,
            Quantity = 3
        };

        _context.InventoryRunes.Add(inventoryRune);
        _context.InventoryIngredients.Add(inventoryIngredient);
        _context.SaveChanges();

        var playerId = player.Id;

        // Clear tracked entities to force a database reload.
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(result);

        // Inventory and items
        Assert.AreEqual(150, result.Inventory.Gold);
        Assert.AreEqual(2, result.Inventory.Items.Count);
        Assert.IsTrue(result.Inventory.Items.OfType<Weapon>()
            .Any(i => i.Name == "Iron Sword"));
        Assert.IsTrue(result.Inventory.Items.OfType<Armor>()
            .Any(i => i.Name == "Iron Armor"));

        // Runes and their definitions
        Assert.AreEqual(1, result.Inventory.Runes.Count);
        Assert.AreEqual("Flame Rune", result.Inventory.Runes.Single().Rune.Name);

        // Ingredients and their definitions
        Assert.AreEqual(1, result.Inventory.Ingredients.Count);
        Assert.AreEqual("Fire Crystal", result.Inventory.Ingredients.Single().Ingredient.Name);

        // Archetype and skills
        Assert.AreEqual("Warrior", result.Archetype.Name);
        Assert.AreEqual(1, result.Archetype.Skills.Count);
        Assert.AreEqual("Power Strike", result.Archetype.Skills.Single().Name);
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_ReturnsDetachedPlayerGraph()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(150);
        var weapon = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);

        inventory.Items.Add(weapon);

        var player = CreatePlayer("TestPlayer", archetype, inventory);
        _playerDao.AddPlayer(player);

        var playerId = player.Id;
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(EntityState.Detached, _context.Entry(result).State);
        Assert.AreEqual(EntityState.Detached, _context.Entry(result.Inventory).State);
        Assert.AreEqual(EntityState.Detached, _context.Entry(result.Archetype).State);
        Assert.AreEqual(EntityState.Detached, _context.Entry(result.Inventory.Items.Single()).State);
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_ReturnsNullWhenPlayerDoesNotExist()
    {
        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(7);

        // Assert
        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_RebuildsEquipment()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(150);

        var equippedWeapon = (Weapon)CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        equippedWeapon.Equip();

        var unequippedWeapon = CreateItem("Wooden Bow", 1, 5, TestItemType.Weapon);

        var equippedArmor = (Armor)CreateItem("Iron Armor", 1, 8, TestItemType.Armor);
        equippedArmor.Equip();

        inventory.Items.Add(equippedWeapon);
        inventory.Items.Add(unequippedWeapon);
        inventory.Items.Add(equippedArmor);

        var player = CreatePlayer("TestPlayer", archetype, inventory);
        _playerDao.AddPlayer(player);

        var playerId = player.Id;
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(result);

        var equipment = result.Equipment.OfType<Item>().ToList();

        Assert.AreEqual(2, equipment.Count);
        Assert.IsTrue(equipment.Any(i => i.Name == "Iron Sword"));
        Assert.IsTrue(equipment.Any(i => i.Name == "Iron Armor"));
        Assert.IsFalse(equipment.Any(i => i.Name == "Wooden Bow"));
    }

    [TestMethod]
    public void GetAllPlayers_ReturnsAllPlayers()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var player1 = CreatePlayer("PlayerOne", archetype, CreateInventory(100));
        var player2 = CreatePlayer("PlayerTwo", archetype, CreateInventory(200));
        var player3 = CreatePlayer("PlayerThree", archetype, CreateInventory(300));

        _playerDao.AddPlayer(player1);
        _playerDao.AddPlayer(player2);
        _playerDao.AddPlayer(player3);

        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetAllPlayers();

        // Assert
        Assert.AreEqual(3, result.Count);

        Assert.IsTrue(result.Any(p => p.Name == "PlayerOne"));
        Assert.IsTrue(result.Any(p => p.Name == "PlayerTwo"));
        Assert.IsTrue(result.Any(p => p.Name == "PlayerThree"));
    }

    [TestMethod]
    public void GetAllPlayers_ReturnsEmptyListWhenNoPlayersExist()
    {
        // Act
        var resultList = _playerDao.GetAllPlayers();

        // Assert
        Assert.IsNotNull(resultList);
        Assert.AreEqual(0, resultList.Count);
    }

    [TestMethod]
    public void GetAllPlayersByName_ReturnsMatchingPlayers()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var player1 = CreatePlayer("DragonSlayer", archetype, CreateInventory(100));
        var player2 = CreatePlayer("EvilDragonKnight", archetype, CreateInventory(200));
        var player3 = CreatePlayer("ShadowMage", archetype, CreateInventory(300));

        _playerDao.AddPlayer(player1);
        _playerDao.AddPlayer(player2);
        _playerDao.AddPlayer(player3);

        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetAllPlayers("Dragon");

        // Assert
        Assert.AreEqual(2, result.Count);

        Assert.IsTrue(result.Any(p => p.Name == "DragonSlayer"));
        Assert.IsTrue(result.Any(p => p.Name == "EvilDragonKnight"));
        Assert.IsFalse(result.Any(p => p.Name == "ShadowMage"));
    }

    [TestMethod]
    public void GetAllPlayersByName_IsCaseInsensitive()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var player1 = CreatePlayer("DragonSlayer", archetype, CreateInventory(100));
        var player2 = CreatePlayer("EvilDragonKnight", archetype, CreateInventory(200));

        _playerDao.AddPlayer(player1);
        _playerDao.AddPlayer(player2);

        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetAllPlayers("dRaGoN");

        // Assert
        Assert.AreEqual(2, result.Count);

        Assert.IsTrue(result.Any(p => p.Name == "DragonSlayer"));
        Assert.IsTrue(result.Any(p => p.Name == "EvilDragonKnight"));
    }

    [TestMethod]
    public void GetAllPlayersByName_ReturnsEmptyListWhenNoMatchesExist()
    {
        // Act
        var resultList = _playerDao.GetAllPlayers("Test");

        // Assert
        Assert.IsNotNull(resultList);
        Assert.AreEqual(0, resultList.Count);
    }

    [TestMethod]
    public void GetDistinctPlayerArchetypes_ReturnsOnlyArchetypesUsedByPlayers()
    {
        // Arrange
        var warrior = CreateArchetype("Warrior", ArchetypeType.Martial);
        var mage = CreateArchetype("Mage", ArchetypeType.Magical);

        var player1 = CreatePlayer("PlayerOne", warrior, CreateInventory(100));
        var player2 = CreatePlayer("PlayerTwo", warrior, CreateInventory(200));
        var player3 = CreatePlayer("PlayerThree", mage, CreateInventory(300));

        _playerDao.AddPlayer(player1);
        _playerDao.AddPlayer(player2);
        _playerDao.AddPlayer(player3);

        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetDistinctPlayerArchetypes();

        // Assert
        Assert.AreEqual(2, result.Count);
    }

    [TestMethod]
    public void GetDistinctPlayerArchetypes_ReturnsEmptyListWhenNoPlayersExist()
    {
        // Act
        var resultList = _playerDao.GetDistinctPlayerArchetypes();

        // Assert
        Assert.IsNotNull(resultList);
        Assert.AreEqual(0, resultList.Count);
    }

    [TestMethod]
    public void GetPlayersByArchetypeId_ReturnsMatchingPlayers()
    {
        // Arrange
        var warrior = CreateArchetype("Warrior", ArchetypeType.Martial);
        var mage = CreateArchetype("Mage", ArchetypeType.Magical);

        var player1 = CreatePlayer("PlayerOne", warrior, CreateInventory(100));
        var player2 = CreatePlayer("PlayerTwo", warrior, CreateInventory(200));
        var player3 = CreatePlayer("PlayerThree", mage, CreateInventory(300));

        _playerDao.AddPlayer(player1);
        _playerDao.AddPlayer(player2);
        _playerDao.AddPlayer(player3);

        var warriorId = warrior.Id;
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayersByArchetypeId(warriorId);

        // Assert
        Assert.AreEqual(2, result.Count);

        Assert.IsTrue(result.Any(p => p.Name == "PlayerOne"));
        Assert.IsTrue(result.Any(p => p.Name == "PlayerTwo"));
        Assert.IsFalse(result.Any(p => p.Name == "PlayerThree"));
    }

    [TestMethod]
    public void GetPlayersByArchetypeId_ReturnsEmptyListWhenNoMatchesExist()
    {
        // Act
        var resultList = _playerDao.GetPlayersByArchetypeId(999);

        // Assert
        Assert.IsNotNull(resultList);
        Assert.AreEqual(0, resultList.Count);
    }

    [TestMethod]
    public void GetPlayersByLevel_ReturnsMatchingPlayers()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);

        var player1 = CreatePlayer("PlayerOne", archetype, CreateInventory(100));
        var player2 = CreatePlayer("PlayerTwo", archetype, CreateInventory(200));
        var player3 = CreatePlayer("PlayerThree", archetype, CreateInventory(300));

        player1.Level = 5;
        player2.Level = 5;
        player3.Level = 10;

        _playerDao.AddPlayer(player1);
        _playerDao.AddPlayer(player2);
        _playerDao.AddPlayer(player3);

        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayersByLevel(5);

        // Assert
        Assert.AreEqual(2, result.Count);

        Assert.IsTrue(result.Any(p => p.Name == "PlayerOne"));
        Assert.IsTrue(result.Any(p => p.Name == "PlayerTwo"));
        Assert.IsFalse(result.Any(p => p.Name == "PlayerThree"));
    }

    [TestMethod]
    public void GetPlayersByLevel_ReturnsEmptyListWhenNoMatchesExist()
    {
        // Act
        var resultList = _playerDao.GetPlayersByLevel(5);

        // Assert
        Assert.IsNotNull(resultList);
        Assert.AreEqual(0, resultList.Count);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    public void DetachedArchetype_ReconstructsProgressionWithoutChangingDatabase(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = CreateArchetype("Test Archetype", archetypeType);
        var player = CreatePlayer(
            "TestPlayer", archetype, CreateInventory(150));

        player.Level = 5;
        player.MaxHealth = 150;

        // Calculate expected progression independently of the DAO.
        var expectedArchetype = archetype.Clone();

        for (var level = 2; level <= player.Level; level++)
        {
            expectedArchetype.LevelUp(level);
        }

        _playerDao.AddPlayer(player);

        var playerId = player.Id;
        var archetypeId = archetype.Id;

        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(result);

        // Persisted player progression must remain unchanged.
        Assert.AreEqual(5, result.Level);
        Assert.AreEqual(150, result.MaxHealth);
        Assert.AreEqual(150M, result.Inventory.Gold);

        // The runtime archetype must be independent.
        Assert.AreNotSame(archetype, result.Archetype);
        Assert.AreEqual(archetypeId, result.ArchetypeId);
        Assert.AreEqual(archetypeId, result.Archetype.Id);

        // Verify exact cumulative archetype progression.
        Assert.AreEqual(
            expectedArchetype.AttackBonus,
            result.Archetype.AttackBonus);

        Assert.AreEqual(
            expectedArchetype.MagicBonus,
            result.Archetype.MagicBonus);

        Assert.AreEqual(
            expectedArchetype.DefenseBonus,
            result.Archetype.DefenseBonus);

        Assert.AreEqual(
            expectedArchetype.ResistanceBonus,
            result.Archetype.ResistanceBonus);

        Assert.AreEqual(
            expectedArchetype.Speed,
            result.Archetype.Speed);

        Assert.AreEqual(
            expectedArchetype.MaxResource,
            result.Archetype.MaxResource);

        Assert.AreEqual(
            expectedArchetype.RecoveryRate,
            result.Archetype.RecoveryRate);

        Assert.AreEqual(
            result.Archetype.MaxResource,
            result.Archetype.CurrentResource);

        // Simulate an unrelated database save.
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var savedArchetype = _context.Archetypes
            .AsNoTracking()
            .Single(a => a.Id == archetypeId);

        // The original database definition must remain unchanged.
        Assert.AreEqual(
            archetype.AttackBonus,
            savedArchetype.AttackBonus);

        Assert.AreEqual(
            archetype.MagicBonus,
            savedArchetype.MagicBonus);

        Assert.AreEqual(
            archetype.DefenseBonus,
            savedArchetype.DefenseBonus);

        Assert.AreEqual(
            archetype.ResistanceBonus,
            savedArchetype.ResistanceBonus);

        Assert.AreEqual(
            archetype.Speed,
            savedArchetype.Speed);

        Assert.AreEqual(
            archetype.MaxResource,
            savedArchetype.MaxResource);

        Assert.AreEqual(
            archetype.RecoveryRate,
            savedArchetype.RecoveryRate);
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_PreservesPersistedPlayerLevelAndMaxHealth()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var player = CreatePlayer("TestPlayer", archetype, CreateInventory(150));

        player.Level = 10;
        player.MaxHealth = 250;

        _playerDao.AddPlayer(player);

        var playerId = player.Id;
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(10, result.Level);
        Assert.AreEqual(250, result.MaxHealth);
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_PreservesEquippedWeaponAndArmor()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(150);

        var equippedWeapon = (Weapon)CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        equippedWeapon.Equip();

        var unequippedWeapon = CreateItem("Wooden Bow", 1, 5, TestItemType.Weapon);

        var equippedArmor = (Armor)CreateItem("Iron Armor", 1, 8, TestItemType.Armor);
        equippedArmor.Equip();

        inventory.Items.Add(equippedWeapon);
        inventory.Items.Add(unequippedWeapon);
        inventory.Items.Add(equippedArmor);

        var player = CreatePlayer("TestPlayer", archetype, inventory);
        _playerDao.AddPlayer(player);

        var playerId = player.Id;
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(result);

        var equippableWeapons = result.Inventory.Items.OfType<Weapon>().ToList();
        var weapon = equippableWeapons.Single(i => i.Name == "Iron Sword");
        var unequipped = equippableWeapons.Single(i => i.Name == "Wooden Bow");

        var armor = result.Inventory.Items.OfType<Armor>()
            .Single(i => i.Name == "Iron Armor");

        Assert.IsTrue(weapon.IsEquipped());
        Assert.IsTrue(armor.IsEquipped());
        Assert.IsFalse(unequipped.IsEquipped());
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_DoesNotModifyDatabaseWhenGameplayStateChanges()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(150);
        var weapon = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);

        inventory.Items.Add(weapon);

        var player = CreatePlayer("TestPlayer", archetype, inventory);
        player.Level = 5;
        player.MaxHealth = 150;

        _playerDao.AddPlayer(player);

        var playerId = player.Id;
        var weaponId = weapon.Id;

        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        Assert.IsNotNull(result);

        // Modify gameplay state
        result.Level = 6;
        result.MaxHealth = 200;
        result.CurrentHealth = 50;
        result.Inventory.Gold = 500;

        var loadedWeapon = result.Inventory.Items
            .Single(i => i.Id == weaponId);

        loadedWeapon.Name = "Legendary Sword";

        // Assert: database remains unchanged
        _context.ChangeTracker.Clear();

        var savedPlayer = _context.Players
            .AsNoTracking()
            .Include(p => p.Inventory)
            .ThenInclude(i => i.Items)
            .Single(p => p.Id == playerId);

        Assert.AreEqual(5, savedPlayer.Level);
        Assert.AreEqual(150, savedPlayer.MaxHealth);
        Assert.AreEqual(150, savedPlayer.AvailableGold());

        var savedWeapon = savedPlayer.Inventory.Items
            .Single(i => i.Id == weaponId);

        Assert.AreEqual("Iron Sword", savedWeapon.Name);
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_LoadsInventoryRunesWithDefinitions()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(150);

        var player = CreatePlayer("TestPlayer", archetype, inventory);
        _playerDao.AddPlayer(player);

        var rune = CreateRune("Flame Rune", 10, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);

        _context.Runes.Add(rune);
        _context.SaveChanges();

        var inventoryRune = new InventoryRune
        {
            InventoryId = inventory.Id,
            RuneId = rune.Id,
            Tier = 2,
            Quantity = 3
        };

        _context.InventoryRunes.Add(inventoryRune);
        _context.SaveChanges();

        var playerId = player.Id;
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(1, result.Inventory.Runes.Count);

        var ownedRune = result.Inventory.Runes.Single();

        Assert.AreEqual(2, ownedRune.Tier);
        Assert.AreEqual(3, ownedRune.Quantity);
        Assert.AreEqual("Flame Rune", ownedRune.Rune.Name);
        Assert.AreEqual(ElementType.Fire, ownedRune.Rune.Element);
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_LoadsInventoryIngredientsWithDefinitions()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(150);

        var player = CreatePlayer("TestPlayer", archetype, inventory);
        _playerDao.AddPlayer(player);

        var ingredient = CreateIngredient("Fire Crystal", ComponentType.Core);

        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();

        var inventoryIngredient = new InventoryIngredient
        {
            InventoryId = inventory.Id,
            IngredientId = ingredient.Id,
            Quantity = 3
        };

        _context.InventoryIngredients.Add(inventoryIngredient);
        _context.SaveChanges();

        var playerId = player.Id;
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(1, result.Inventory.Ingredients.Count);

        var ownedIngredient = result.Inventory.Ingredients.Single();

        Assert.AreEqual(3, ownedIngredient.Quantity);
        Assert.IsNotNull(ownedIngredient.Ingredient);
        Assert.AreEqual("Fire Crystal", ownedIngredient.Ingredient.Name);
        Assert.AreEqual(ComponentType.Core, ownedIngredient.Ingredient.ComponentType);
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_LoadsCompleteInventory()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(500);
        inventory.Capacity = 20;

        var weapon = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        var armor = CreateItem("Iron Armor", 1, 8, TestItemType.Armor);

        inventory.Items.Add(weapon);
        inventory.Items.Add(armor);

        var player = CreatePlayer("TestPlayer", archetype, inventory);
        _playerDao.AddPlayer(player);

        var rune = CreateRune("Flame Rune", 10, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        var ingredient = CreateIngredient("Fire Crystal", ComponentType.Core);

        _context.Runes.Add(rune);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();

        _context.InventoryRunes.Add(new InventoryRune
        {
            InventoryId = inventory.Id,
            RuneId = rune.Id,
            Tier = 2,
            Quantity = 3
        });

        _context.InventoryIngredients.Add(new InventoryIngredient
        {
            InventoryId = inventory.Id,
            IngredientId = ingredient.Id,
            Quantity = 5
        });

        _context.SaveChanges();

        var playerId = player.Id;
        _context.ChangeTracker.Clear();

        // Act
        var result = _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsNotNull(result.Inventory);

        // Gold and capacity
        Assert.AreEqual(500, result.Inventory.Gold);
        Assert.AreEqual(20, result.Inventory.Capacity);

        // Items
        Assert.AreEqual(2, result.Inventory.Items.Count);
        Assert.IsTrue(result.Inventory.Items.Any(i => i.Name == "Iron Sword"));
        Assert.IsTrue(result.Inventory.Items.Any(i => i.Name == "Iron Armor"));

        // Runes
        Assert.AreEqual(1, result.Inventory.Runes.Count);
        Assert.AreEqual("Flame Rune", result.Inventory.Runes.Single().Rune.Name);
        Assert.AreEqual(3, result.Inventory.Runes.Single().Quantity);

        // Ingredients
        Assert.AreEqual(1, result.Inventory.Ingredients.Count);
        Assert.AreEqual("Fire Crystal", result.Inventory.Ingredients.Single().Ingredient.Name);
        Assert.AreEqual(5, result.Inventory.Ingredients.Single().Quantity);
    }

    [TestMethod]
    public void DeletePlayer_DetachedPlayer_PreservesOtherPlayersSharingArchetype()
    {
        // Arrange
        var archetype = CreateArchetype(
            "Shared Warrior", ArchetypeType.Martial);

        var firstPlayer = CreatePlayer(
            "First Player", archetype, CreateInventory(100));

        var secondPlayer = CreatePlayer(
            "Second Player", archetype, CreateInventory(200));

        _playerDao.AddPlayer(firstPlayer);
        _playerDao.AddPlayer(secondPlayer);

        var firstPlayerId = firstPlayer.Id;
        var secondPlayerId = secondPlayer.Id;
        var archetypeId = archetype.Id;

        Assert.AreNotSame(
            firstPlayer.Archetype,
            secondPlayer.Archetype);

        // Act
        _playerDao.DeletePlayer(firstPlayer);

        _context.ChangeTracker.Clear();

        // Assert
        Assert.IsFalse(_context.Players
            .Any(p => p.Id == firstPlayerId));

        var remainingPlayer = _context.Players
            .Include(p => p.Inventory)
            .Include(p => p.Archetype)
            .Single(p => p.Id == secondPlayerId);

        Assert.AreEqual(
            archetypeId,
            remainingPlayer.ArchetypeId);

        Assert.AreEqual(
            200M,
            remainingPlayer.Inventory.Gold);

        Assert.IsTrue(_context.Archetypes
            .Any(a => a.Id == archetypeId));
    }

    [TestMethod]
    public void DeletePlayer_MissingPlayer_ThrowsInvalidOperationException()
    {
        // Arrange
        var archetype = CreateArchetype(
            "Warrior", ArchetypeType.Martial);

        var player = CreatePlayer(
            "Missing Player", archetype, CreateInventory(100));

        player.Id = 999;

        // Act
        var ex = Assert.ThrowsException<InvalidOperationException>(() => _playerDao.DeletePlayer(player));

        // Assert
        StringAssert.Contains(ex.Message, "999");

        Assert.AreEqual(0, _context.Players.Count());
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void DeletePlayer_InvalidPlayerId_ThrowsArgumentOutOfRangeException(
        int playerId)
    {
        // Arrange
        var archetype = CreateArchetype(
            "Warrior", ArchetypeType.Martial);

        var player = CreatePlayer(
            "Invalid Player", archetype, CreateInventory(100));

        player.Id = playerId;

        // Act and Assert
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _playerDao.DeletePlayer(player));

        Assert.AreEqual(0, _context.Players.Count());
    }

    private Archetype SeedArchetypeWithSkills()
    {
        var archetype = CreateArchetype(
            "Core Test Warrior",
            ArchetypeType.Martial);

        archetype.IsCore = true;

        archetype.Skills.Add(
            CreateSkill(
                "Power Strike",
                TestSkillType.Martial));

        archetype.Skills.Add(
            CreateSkill(
                "Arcane Strike",
                TestSkillType.Magical));

        var supportSkill = (SupportSkill)CreateSkill(
            "Battle Focus",
            TestSkillType.Support);

        supportSkill.Duration = 2;

        archetype.Skills.Add(supportSkill);

        archetype.Skills.Add(
            CreateSkill(
                "Divine Cataclysm",
                TestSkillType.Ultimate));

        foreach (var skill in archetype.Skills)
        {
            skill.IsCore = true;
        }

        _context.Archetypes.Add(archetype);
        _context.SaveChanges();

        return archetype;
    }

    private Player CreateRuntimeCharacter(
        string name,
        Archetype definition)
    {
        var player = new Player
        {
            Name = name,
            ArchetypeId = definition.Id,
            Archetype = definition.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        return player;
    }

    [TestMethod]
    public void AddPlayer_ExistingArchetype_DoesNotInsertDuplicateArchetype()
    {
        // Arrange
        var archetype = SeedArchetypeWithSkills();
        var archetypeId = archetype.Id;

        var originalArchetypeCount =
            _context.Archetypes.Count();

        var firstPlayer = CreateRuntimeCharacter(
            "First Warrior", archetype);

        var secondPlayer = CreateRuntimeCharacter(
            "Second Warrior", archetype);

        var thirdPlayer = CreateRuntimeCharacter(
            "Third Warrior", archetype);

        // Act
        _playerDao.AddPlayer(firstPlayer);
        _playerDao.AddPlayer(secondPlayer);
        _playerDao.AddPlayer(thirdPlayer);

        _context.ChangeTracker.Clear();

        // Assert
        Assert.AreEqual(
            originalArchetypeCount,
            _context.Archetypes.Count());

        Assert.AreEqual(
            3,
            _context.Players.Count(p => p.ArchetypeId == archetypeId));

        var persistedArchetype = _context.Archetypes
            .AsNoTracking()
            .Single(a => a.Id == archetypeId);

        Assert.IsTrue(persistedArchetype.IsCore);

        Assert.AreEqual(
            archetypeId,
            firstPlayer.ArchetypeId);

        Assert.AreEqual(
            archetypeId,
            secondPlayer.ArchetypeId);

        Assert.AreEqual(
            archetypeId,
            thirdPlayer.ArchetypeId);

        Assert.AreNotSame(
            firstPlayer.Archetype,
            secondPlayer.Archetype);

        Assert.AreNotSame(
            firstPlayer.Archetype,
            thirdPlayer.Archetype);

        Assert.AreNotSame(
            secondPlayer.Archetype,
            thirdPlayer.Archetype);
    }

    [TestMethod]
    public void AddPlayer_ExistingArchetype_DoesNotInsertDuplicateSkills()
    {
        // Arrange
        var archetype = SeedArchetypeWithSkills();
        var archetypeId = archetype.Id;

        var originalSkillCount = _context.Skills.Count();

        var originalSkillIds = archetype.Skills
            .Select(s => s.Id)
            .OrderBy(id => id)
            .ToArray();

        var firstPlayer = CreateRuntimeCharacter(
            "First Warrior", archetype);

        var secondPlayer = CreateRuntimeCharacter(
            "Second Warrior", archetype);

        // Act
        _playerDao.AddPlayer(firstPlayer);
        _playerDao.AddPlayer(secondPlayer);

        _context.ChangeTracker.Clear();

        // Assert
        Assert.AreEqual(
            originalSkillCount,
            _context.Skills.Count());

        var persistedSkills = _context.Skills
            .AsNoTracking()
            .Where(s => s.ArchetypeId == archetypeId)
            .ToList();

        Assert.AreEqual(4, persistedSkills.Count);

        CollectionAssert.AreEqual(
            originalSkillIds,
            persistedSkills
                .Select(s => s.Id)
                .OrderBy(id => id)
                .ToArray());

        foreach (var runtimeSkill in firstPlayer.Archetype.Skills)
        {
            Assert.AreEqual(
                0,
                runtimeSkill.Id,
                "A runtime skill was assigned a database identity.");
        }

        foreach (var runtimeSkill in secondPlayer.Archetype.Skills)
        {
            Assert.AreEqual(0, runtimeSkill.Id);
        }

        Assert.IsTrue(persistedSkills.All(s => s.IsCore));
    }

    [TestMethod]
    public void AddPlayer_RuntimeArchetypeAndSkills_AreNotTracked()
    {
        // Arrange
        var archetype = SeedArchetypeWithSkills();

        var player = CreateRuntimeCharacter(
            "Runtime Warrior", archetype);

        var runtimeArchetype = player.Archetype;

        var runtimeSkills = runtimeArchetype.Skills.ToList();

        // Act
        _playerDao.AddPlayer(player);

        _context.ChangeTracker.DetectChanges();

        // Assert
        Assert.AreSame(runtimeArchetype, player.Archetype);
        Assert.AreNotSame(archetype, runtimeArchetype);

        Assert.AreEqual(
            EntityState.Detached,
            _context.Entry(player).State);

        Assert.AreEqual(
            EntityState.Detached,
            _context.Entry(player.Inventory).State);

        // Check by reference to avoid attaching runtime clones.
        Assert.IsFalse(
            _context.ChangeTracker
                .Entries<Archetype>()
                .Any(entry => ReferenceEquals(
                    entry.Entity,
                    runtimeArchetype)));

        foreach (var runtimeSkill in runtimeSkills)
        {
            Assert.IsFalse(
                _context.ChangeTracker
                    .Entries<Skill>()
                    .Any(entry => ReferenceEquals(
                        entry.Entity,
                        runtimeSkill)));
        }

        // The actual database archetype remains tracked.
        Assert.AreEqual(
            EntityState.Unchanged,
            _context.Entry(archetype).State);

        foreach (var definitionSkill in archetype.Skills)
        {
            Assert.AreEqual(
                EntityState.Unchanged,
                _context.Entry(definitionSkill).State);
        }
    }

    [TestMethod]
    public void SavePlayerState_RuntimeSkillChanges_DoNotModifySkillDefinitions()
    {
        // Arrange
        var archetype = SeedArchetypeWithSkills();
        var archetypeId = archetype.Id;

        var originalSkillCount = _context.Skills.Count();

        var originalSkillDefinitions = archetype.Skills
            .ToDictionary(
                s => s.Id,
                s => (
                    s.Power,
                    s.Cooldown,
                    s.Cost,
                    s.RequiredLevel,
                    s.Name));

        var player = CreateRuntimeCharacter(
            "Campaign Warrior", archetype);

        _playerDao.AddPlayer(player);

        for (var level = 2; level <= 20; level++)
        {
            player.LevelUp();
        }

        foreach (var runtimeSkill in player.Archetype.Skills)
        {
            // Simulate mutable runtime skill state.
            runtimeSkill.Power += 100;
            runtimeSkill.Cooldown += 10;
            runtimeSkill.Reset();
        }

        // Act
        _playerDao.SavePlayerState(player);

        _context.ChangeTracker.Clear();

        // Assert
        Assert.AreEqual(
            originalSkillCount,
            _context.Skills.Count());

        var savedSkills = _context.Skills
            .AsNoTracking()
            .Where(s => s.ArchetypeId == archetypeId)
            .ToList();

        Assert.AreEqual(
            originalSkillDefinitions.Count,
            savedSkills.Count);

        foreach (var savedSkill in savedSkills)
        {
            var expected =
                originalSkillDefinitions[savedSkill.Id];

            Assert.AreEqual(expected.Power, savedSkill.Power);
            Assert.AreEqual(expected.Cooldown, savedSkill.Cooldown);
            Assert.AreEqual(expected.Cost, savedSkill.Cost);

            Assert.AreEqual(
                expected.RequiredLevel,
                savedSkill.RequiredLevel);

            Assert.AreEqual(expected.Name, savedSkill.Name);
        }

        var savedPlayer = _context.Players
            .AsNoTracking()
            .Single(p => p.Id == player.Id);

        Assert.AreEqual(20, savedPlayer.Level);
        Assert.AreEqual(archetypeId, savedPlayer.ArchetypeId);
    }

    [TestMethod]
    public void SavePlayerState_RepeatedLoadAndSave_DoesNotDuplicateDefinitions()
    {
        // Arrange
        var archetype = SeedArchetypeWithSkills();
        var archetypeId = archetype.Id;

        var originalArchetypeCount =
            _context.Archetypes.Count();

        var originalSkillCount =
            _context.Skills.Count();

        var player = CreateRuntimeCharacter(
            "Persistent Warrior", archetype);

        _playerDao.AddPlayer(player);

        var playerId = player.Id;

        // Act
        for (var expectedLevel = 2;
             expectedLevel <= 10;
             expectedLevel++)
        {
            _context.ChangeTracker.Clear();

            var runtimePlayer =
                _playerDao.GetPlayerByIdNoTracking(playerId);

            Assert.IsNotNull(runtimePlayer);

            Assert.AreEqual(
                expectedLevel - 1,
                runtimePlayer.Level);

            Assert.AreEqual(
                4,
                runtimePlayer.Archetype.Skills.Count);

            runtimePlayer.LevelUp();

            _playerDao.SavePlayerState(runtimePlayer);

            // Verify database integrity after every save.
            Assert.AreEqual(
                originalArchetypeCount,
                _context.Archetypes.Count());

            Assert.AreEqual(
                originalSkillCount,
                _context.Skills.Count());
        }

        _context.ChangeTracker.Clear();

        var finalPlayer =
            _playerDao.GetPlayerByIdNoTracking(playerId);

        // Assert
        Assert.IsNotNull(finalPlayer);
        Assert.AreEqual(10, finalPlayer.Level);
        Assert.AreEqual(archetypeId, finalPlayer.ArchetypeId);

        Assert.AreEqual(
            4,
            finalPlayer.Archetype.Skills.Count);

        Assert.AreEqual(
            originalArchetypeCount,
            _context.Archetypes.Count());

        Assert.AreEqual(
            originalSkillCount,
            _context.Skills.Count());
    }

    [DataTestMethod]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(20)]
    public void InitializePlayer_RepeatedLoads_PreservesUltimateScaling(
        int playerLevel)
    {
        // Arrange
        var archetype = SeedArchetypeWithSkills();
        var archetypeId = archetype.Id;

        var definitionUltimate =
            archetype.Skills.OfType<UltimateSkill>().Single();

        var originalUltimateId = definitionUltimate.Id;
        var originalPower = definitionUltimate.Power;
        var originalCooldown = definitionUltimate.Cooldown;

        var originalSkillCount = _context.Skills.Count();

        var player = CreateRuntimeCharacter(
            "Ultimate Warrior", archetype);

        _playerDao.AddPlayer(player);

        for (var level = 2; level <= playerLevel; level++)
        {
            player.LevelUp();
        }

        _playerDao.SavePlayerState(player);

        var playerId = player.Id;
        var expectedGold = player.Inventory.Gold;
        var expectedHealth = player.MaxHealth;
        var expectedCapacity = player.Inventory.Capacity;

        // Calculate expected values from a fresh definition.
        var expectedUltimate = definitionUltimate.Clone();

        expectedUltimate.InitializeSkill(playerLevel);

        var input = new Mock<IInputManager>();
        var output = new Mock<IOutputManager>();

        input.Setup(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>>()))
            .Returns((
                    List<Player> players,
                    Func<Player, string> _,
                    string _,
                    Func<Player, ConsoleColor> _) =>
                players.Single(p => p.Id == playerId));

        var helper = new PlayerHelper(
            input.Object,
            output.Object,
            _playerDao,
            new ArchetypeDao(_context), NullLogger<PlayerHelper>.Instance);

        UltimateSkill? previousRuntimeUltimate = null;

        // Act and Assert
        for (var attempt = 0; attempt < 3; attempt++)
        {
            _context.ChangeTracker.Clear();

            var loadedPlayer =
                helper.InitializePlayer(campaign: false);

            Assert.IsNotNull(loadedPlayer);

            var runtimeUltimate = loadedPlayer.Archetype.Skills
                .OfType<UltimateSkill>()
                .Single();

            Assert.AreNotSame(
                definitionUltimate,
                runtimeUltimate);

            if (previousRuntimeUltimate != null)
            {
                Assert.AreNotSame(
                    previousRuntimeUltimate,
                    runtimeUltimate);
            }

            Assert.AreEqual(
                expectedUltimate.Power,
                runtimeUltimate.Power,
                $"Incorrect ultimate power on load {attempt + 1}.");

            Assert.AreEqual(
                expectedUltimate.Cooldown,
                runtimeUltimate.Cooldown,
                $"Incorrect cooldown on load {attempt + 1}.");

            Assert.AreEqual(0, runtimeUltimate.ElapsedTime);
            Assert.IsFalse(runtimeUltimate.IsReady);

            Assert.AreEqual(playerLevel, loadedPlayer.Level);

            Assert.AreEqual(
                expectedGold,
                loadedPlayer.Inventory.Gold);

            Assert.AreEqual(
                expectedHealth,
                loadedPlayer.MaxHealth);

            Assert.AreEqual(
                expectedCapacity,
                loadedPlayer.Inventory.Capacity);

            // Simulate runtime changes before the next load.
            runtimeUltimate.Power += 100;
            runtimeUltimate.ElapsedTime =
                runtimeUltimate.Cooldown + 1;

            previousRuntimeUltimate = runtimeUltimate;

            // An unrelated save must not persist runtime changes.
            _context.SaveChanges();
        }

        _context.ChangeTracker.Clear();

        // Verify the original database skill remains intact.
        var savedUltimate = _context.Skills
            .AsNoTracking()
            .OfType<UltimateSkill>()
            .Single(s => s.Id == originalUltimateId);

        Assert.AreEqual(originalPower, savedUltimate.Power);
        Assert.AreEqual(originalCooldown, savedUltimate.Cooldown);
        Assert.AreEqual(archetypeId, savedUltimate.ArchetypeId);

        Assert.AreEqual(
            originalSkillCount,
            _context.Skills.Count());
    }

    [TestMethod]
    public void InitializePlayer_Campaign_LoadsAllSkillsFromPersistedArchetype()
    {
        // Arrange
        var archetype = SeedArchetypeWithSkills();
        var archetypeId = archetype.Id;

        var originalArchetypeCount = _context.Archetypes.Count();
        var originalSkillCount = _context.Skills.Count();

        var expectedSkillNames = archetype.Skills
            .Select(s => s.Name)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        _context.ChangeTracker.Clear();

        var input = new Mock<IInputManager>(MockBehavior.Strict);
        var output = new Mock<IOutputManager>();

        input.Setup(x => x.ReadOptionalString("\nWhat is the name of your character?", null))
            .Returns("New Campaign Warrior");

        input.Setup(x => x.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                "Select the archetype of New Campaign Warrior",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> archetypes, Func<Archetype, string> _, string _,
                    Func<Archetype, ConsoleColor>? _) =>
                archetypes.Single(a => a.Id == archetypeId));

        var helper = new PlayerHelper(input.Object, output.Object, _playerDao,
            new ArchetypeDao(_context), NullLogger<PlayerHelper>.Instance);

        // Act
        var player = helper.InitializePlayer(campaign: true);

        // Assert
        Assert.IsNotNull(player);
        Assert.AreEqual("New Campaign Warrior", player.Name);
        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(archetypeId, player.Archetype.Id);

        Assert.IsTrue(player.Id > 0);
        Assert.IsTrue(player.Inventory.Id > 0);

        Assert.AreNotSame(archetype, player.Archetype);
        Assert.AreNotSame(archetype.Skills, player.Archetype.Skills);

        CollectionAssert.AreEqual(
            expectedSkillNames,
            player.Archetype.Skills
                .Select(s => s.Name)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray());

        foreach (var skill in player.Archetype.Skills)
        {
            Assert.AreEqual(0, skill.Id, "Runtime skills must not receive database identities.");

            if (skill is UltimateSkill ultimate)
            {
                Assert.AreEqual(0, ultimate.ElapsedTime);
                Assert.IsFalse(ultimate.IsReady);
            }
            else
            {
                Assert.IsFalse(skill.IsOnCooldown);
            }
        }

        // Verify initialized runtime state.
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreSame(player, player.Inventory.Player);

        // Verify database persistence.
        _context.ChangeTracker.Clear();

        var persisted = _context.Players
            .AsNoTracking()
            .Include(p => p.Inventory)
            .Single(p => p.Id == player.Id);

        Assert.AreEqual(player.Name, persisted.Name);
        Assert.AreEqual(player.Level, persisted.Level);
        Assert.AreEqual(player.MaxHealth, persisted.MaxHealth);
        Assert.AreEqual(archetypeId, persisted.ArchetypeId);
        Assert.AreEqual(player.Inventory.Id, persisted.Inventory.Id);
        Assert.AreEqual(player.Id, persisted.Inventory.PlayerId);

        // Character creation must not duplicate shared definitions.
        Assert.AreEqual(originalArchetypeCount, _context.Archetypes.Count());
        Assert.AreEqual(originalSkillCount, _context.Skills.Count());
        Assert.AreEqual(1, _context.Players.Count());
        Assert.AreEqual(1, _context.Inventories.Count());

        input.Verify(x => x.ReadOptionalString("\nWhat is the name of your character?", null), Times.Once);

        input.Verify(x => x.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            "Select the archetype of New Campaign Warrior",
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Once);

        input.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BrowsePlayers_LoadsInventoryItemsAndReturnsDetachedEntities(bool searchByName)
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        inventory.Capacity = 30M;

        var weapon = CreateItem("Iron Sword", 1, 10, TestItemType.Weapon);
        weapon.Weight = 8M;

        var armor = CreateItem("Iron Armor", 1, 8, TestItemType.Armor);
        armor.Weight = 12M;

        inventory.AddItem(weapon);
        inventory.AddItem(armor);

        var player = CreatePlayer("Test Warrior", archetype, inventory);
        _playerDao.AddPlayer(player);

        _context.ChangeTracker.Clear();

        // Act
        var players = searchByName
            ? _playerDao.GetAllPlayers("Warrior")
            : _playerDao.GetAllPlayers();

        // Assert
        Assert.AreEqual(1, players.Count);

        var result = players.Single();

        Assert.AreEqual(player.Id, result.Id);
        Assert.AreEqual(2, result.Inventory.Items.Count);
        Assert.AreEqual(20M, result.Inventory.GetCarryingWeight());
        Assert.AreEqual(30M, result.Inventory.Capacity);

        Assert.AreEqual(EntityState.Detached, _context.Entry(result).State);
        Assert.AreEqual(EntityState.Detached, _context.Entry(result.Inventory).State);
        Assert.AreEqual(EntityState.Detached, _context.Entry(result.Archetype).State);

        foreach (var item in result.Inventory.Items)
        {
            Assert.AreEqual(EntityState.Detached, _context.Entry(item).State);
        }
    }
}