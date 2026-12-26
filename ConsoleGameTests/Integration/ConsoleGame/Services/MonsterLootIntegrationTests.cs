using ConsoleGame.Factories;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ConsoleGameTests.Integration.ConsoleGame.Services;

[TestClass]
public class MonsterLootIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    private IMonsterDropDao _monsterDropDao = null!;

    private IMonsterDao _monsterDao = null!;
    private ISkillDao _skillDao = null!;
    private IMonsterSkillSelector _skillSelector = null!;
    private readonly Mock<IRandomProvider> _randomProviderMock = new();

    private ILootService _lootService = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private IMonsterFactory _monsterFactory = null!;
    
    private const int TestRoomCount = 10;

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

        //Set Up Monster Factory
        _skillSelector = new MonsterSkillSelector();
        _monsterDao = new MonsterDao(_context);
        _skillDao = new SkillDao(_context);
        
        var elementIndex = 0;

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => elementIndex++ % max);

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);
        
        var skillAssignment = new MonsterSkillAssignmentService(_randomProviderMock.Object,
            NullLogger<MonsterSkillAssignmentService>.Instance);

        _itemFactory = new Mock<IItemFactory>();
        _monsterFactory = new MonsterFactory(_monsterDao, _skillDao, skillAssignment, _skillSelector, _randomProviderMock.Object, NullLogger<MonsterFactory>.Instance);

        //Set Up Loot Service
        _monsterDropDao = new MonsterDropDao(_context);
        _lootService = new LootService(_monsterDropDao, _randomProviderMock.Object, NullLogger<LootService>.Instance);
    }

    [TestCleanup]
    public void Cleanup()
    {
        // Dispose the context before closing its database connection.
        _context.Dispose();
        _connection.Dispose();
    }
    
    private static Monster CreateMonsterTemplate(string name, ThreatLevel threat, DamageType damage, int level = 1)
    {
        return new Monster
        {
            Name = name,
            Description = $"Test template for {name}.",
            MonsterType = "Monster",
            Level = level,
            ThreatLevel = threat,
            DamageType = damage,
            IsCore = false
        };
    }
    
    private void SeedMonsterTemplates()
    {
        _context.Monsters.AddRange(
            CreateMonsterTemplate("Test Low Monster", ThreatLevel.Low, DamageType.Magical),
            CreateMonsterTemplate("Test Medium Monster", ThreatLevel.Medium, DamageType.Magical),
            CreateMonsterTemplate("Test High Monster", ThreatLevel.High, DamageType.Magical));
    }
    
    private List<Monster> GenerateCampaignMonsters(int level)
    {
        var profile = new MonsterScalingProfile(
            BaseDamage: 10 + level * 3,
            MaxHealth: 25 + level * 5);

        return _monsterFactory.GenerateMonsters(level, true, TestRoomCount, profile).ToList();
    }
    
    private Floor CreateFloor(int level)
    {
        return new Floor(_itemFactory.Object, _randomProviderMock.Object)
        {
            Level = level,
            Rooms = [],
            Monsters = [],
            Loot = []
        };
    }
    
    private static GameSession CreateSession(Player player, Floor floor, bool isCampaign)
    {
        return new GameSession(player, floor, isCampaign);
    }

    private static void AddMonsterToFloor(GameSession session, Monster monster)
    {
        session.CurrentFloor.Monsters.Add(monster);
    }
    
    [TestMethod]
    public void MonsterFactoryAndLootService_GeneratedMonsterDropsIngredient()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);
        
        var ingredient = CreateIngredient("Test Ingredient", ComponentType.Core);
        var drop = CreateMonsterDrop(campaignMonster.Affinity, campaignMonster.ThreatLevel, ingredient, 100.0M);
        
        _context.MonsterDrops.Add(drop);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        _context.ChangeTracker.Clear();
        
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);
    }
    
    [TestMethod]
public void MonsterFactoryAndLootService_UsesGeneratedAffinityAndThreatLevelForDrops()
{
    SeedMonsterTemplates();

    var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
    var inventory = CreateInventory(100);
    var player = CreatePlayer("Test Player", archetype, inventory);

    _context.Players.Add(player);
    _context.SaveChanges();
    _context.ChangeTracker.Clear();

    var floor = CreateFloor(5);
    var session = CreateSession(player, floor, true);

    var campaignMonsters = GenerateCampaignMonsters(5);

    var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.High);

    Assert.IsTrue(campaignMonster.Vulnerability.HasValue);
    Assert.AreNotEqual(campaignMonster.Affinity, campaignMonster.Vulnerability);

    AddMonsterToFloor(session, campaignMonster);

    var ingredient1 = CreateIngredient("Matching Ingredient", ComponentType.Core);
    var ingredient2 = CreateIngredient("Wrong Affinity Ingredient", ComponentType.Essence);
    var ingredient3 = CreateIngredient("Wrong Threat Ingredient", ComponentType.MonsterPart);

    var drop1 = CreateMonsterDrop(campaignMonster.Affinity, campaignMonster.ThreatLevel, ingredient1, 100.0M);

    var drop2 = CreateMonsterDrop(campaignMonster.Vulnerability.Value, campaignMonster.ThreatLevel, ingredient2, 100.0M);

    var drop3 = CreateMonsterDrop(campaignMonster.Affinity, ThreatLevel.Boss, ingredient3, 100.0M);

    _context.MonsterDrops.AddRange(drop1, drop2, drop3);
    _context.SaveChanges();
    _context.ChangeTracker.Clear();

    campaignMonster.CurrentHealth = 0;

    _lootService.LootMonster(session, campaignMonster);

    Assert.IsTrue(campaignMonster.IngredientsLooted);

    Assert.AreEqual(1, player.Inventory.Ingredients.Count);

    var inventoryIngredient = player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient1.Id);

    Assert.AreEqual(1, inventoryIngredient.Quantity);

    Assert.IsFalse(player.Inventory.Ingredients.Any(i => i.IngredientId == ingredient2.Id));

    Assert.IsFalse(player.Inventory.Ingredients.Any(i => i.IngredientId == ingredient3.Id));
}
    
    [TestMethod]
    public void MonsterFactoryAndLootService_DoesNotDropIngredientsForDifferentThreatLevel()
    {
        SeedMonsterTemplates();

        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);

        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);

        var campaignMonsters = GenerateCampaignMonsters(3);

        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);

        AddMonsterToFloor(session, campaignMonster);

        var ingredient = CreateIngredient("Test Ingredient", ComponentType.Core);

        var drop = CreateMonsterDrop(campaignMonster.Affinity, ThreatLevel.High, ingredient, 100.0M);

        _context.MonsterDrops.Add(drop);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        campaignMonster.CurrentHealth = 0;

        _lootService.LootMonster(session, campaignMonster);

        Assert.IsTrue(campaignMonster.IngredientsLooted);
        Assert.AreEqual(0, player.Inventory.Ingredients.Count);
    }
    
    [TestMethod]
    public void MonsterFactoryAndLootService_DoesNotDropIngredientsForDifferentAffinity()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 5 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(5);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(5);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a High threat monster (has Vulnerability)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.High);
        AddMonsterToFloor(session, campaignMonster);
        
        var ingredient = CreateIngredient("Test Ingredient 1", ComponentType.Core);
        
        var drop1 = CreateMonsterDrop(campaignMonster.Vulnerability!.Value,  campaignMonster.ThreatLevel, ingredient, 100.0M);

        _context.MonsterDrops.Add(drop1);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        _context.ChangeTracker.Clear();
        
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        
        Assert.AreEqual(0, player.Inventory.Ingredients.Count);
    }
    
    [TestMethod]
    public void LootService_CollectsMultipleIngredientDrops()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);
        
        var ingredient1 = CreateIngredient("Test Ingredient 1", ComponentType.Core);
        var ingredient2 = CreateIngredient("Test Ingredient 2", ComponentType.Essence);
        var ingredient3 = CreateIngredient("Test Ingredient 3", ComponentType.MonsterPart);
        
        var drop1 = CreateMonsterDrop(campaignMonster.Affinity,  campaignMonster.ThreatLevel, ingredient1, 100.0M); 
        var drop2 = CreateMonsterDrop(campaignMonster.Affinity, campaignMonster.ThreatLevel, ingredient2, 100.0M); 
        var drop3 = CreateMonsterDrop(campaignMonster.Affinity, campaignMonster.ThreatLevel, ingredient3, 100.0M); 

        _context.MonsterDrops.AddRange(drop1, drop2, drop3);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        _context.ChangeTracker.Clear();
        
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        
        var inventoryIngredient1 = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient1.Id);
        Assert.AreEqual(1, inventoryIngredient1.Quantity);

        var inventoryIngredient2 = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient2.Id);
        Assert.AreEqual(1, inventoryIngredient2.Quantity);
       
        var inventoryIngredient3 = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient3.Id);

        Assert.AreEqual(1, inventoryIngredient3.Quantity);
    }
    
    [TestMethod]
    public void LootService_IncrementsExistingIngredientQuantity()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);
        
        var ingredient1 = CreateIngredient("Test Ingredient 1", ComponentType.Core);
        
        var drop1 = CreateMonsterDrop(campaignMonster.Affinity,  campaignMonster.ThreatLevel, ingredient1, 100.0M); 

        _context.MonsterDrops.Add(drop1);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        player.AddIngredient(ingredient1, 1);
        
        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        Assert.IsTrue(campaignMonster.IngredientsLooted);

        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient1.Id);

        Assert.AreEqual(2, inventoryIngredient.Quantity);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);
    }
    
    [TestMethod]
    public void LootService_DoesNotDuplicateIngredientsWhenLootingTwice()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);
        
        var ingredient1 = CreateIngredient("Test Ingredient 1", ComponentType.Core);
        var drop1 = CreateMonsterDrop(campaignMonster.Affinity,  campaignMonster.ThreatLevel, ingredient1, 100.0M); 

        _context.MonsterDrops.Add(drop1);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        _context.ChangeTracker.Clear();
        
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient1.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);
    }
    
    [TestMethod]
    public void LootService_DoesNotAwardIngredientsWhenNoMatchingDropsExist()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);

        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        _context.ChangeTracker.Clear();
        
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        
        Assert.AreEqual(0, player.Inventory.Ingredients.Count);
    }
    
    [TestMethod]
    public void LootService_CollectsTreasureAndIngredientsTogether()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);
        
        var ingredient1 = CreateIngredient("Test Ingredient 1", ComponentType.Core);
        var drop1 = CreateMonsterDrop(campaignMonster.Affinity,  campaignMonster.ThreatLevel, ingredient1, 100.0M); 

        _context.MonsterDrops.Add(drop1);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var treasure = CreateItem("Test Treasure", 1, 3, TestItemType.Armor);
        treasure.Weight = 1M; //make sure the weight is under capacity
        campaignMonster.Treasure = treasure; //assign treasure to monster
        //persist item here if needed -- not currently needed because loot transfer only happens in game run memory 

        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        Assert.IsTrue(campaignMonster.TreasureLooted);

        // Verify ingredient was added to memory.
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient1.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        // Verify treasure was added to memory.
        Assert.AreEqual(1, player.Inventory.Items.Count);
        Assert.AreSame(treasure, player.Inventory.Items[0]);
    }
    
    [TestMethod]
    public void LootService_RemovesMonsterAfterAllLootIsCollected()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        var room = CreateRoom();
        player.CurrentRoom = room;
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);
        campaignMonster.Room = player.CurrentRoom;
        player.CurrentRoom.Monsters.Add(campaignMonster);
        
        var ingredient1 = CreateIngredient("Test Ingredient 1", ComponentType.Core);
        var drop1 = CreateMonsterDrop(campaignMonster.Affinity,  campaignMonster.ThreatLevel, ingredient1, 100.0M); 

        _context.MonsterDrops.Add(drop1);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var treasure = CreateItem("Test Treasure", 1, 3, TestItemType.Armor);
        treasure.Weight = 1M; //make sure the weight is under capacity
        campaignMonster.Treasure = treasure; //assign treasure to monster
        //persist item here if needed -- not currently needed because loot transfer only happens in game run memory 

        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        _context.ChangeTracker.Clear();
        
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        Assert.IsTrue(campaignMonster.TreasureLooted);
        
        Assert.IsFalse(session.CurrentFloor.Monsters.Contains(campaignMonster));
        Assert.IsFalse(player.CurrentRoom.Monsters.Contains(campaignMonster));
    }
    
    [TestMethod]
    public void LootService_KeepsMonsterAvailableWhenTreasureLootingFails()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        var room = CreateRoom();
        player.CurrentRoom = room;
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);
        player.CurrentRoom.Monsters.Add(campaignMonster);
        
        var treasure = CreateItem("Test Treasure", 1, 3, TestItemType.Armor);
        treasure.Weight = 100M; //make sure the weight is over capacity
        campaignMonster.Treasure = treasure; //assign treasure to monster
        //persist item here if needed -- not currently needed because loot transfer only happens in game run memory 

        // Act
        campaignMonster.CurrentHealth = 0;
        Assert.ThrowsException<TreasureException>(() => _lootService.LootMonster(session, campaignMonster));

        // Assert
        _context.ChangeTracker.Clear();
        
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        Assert.IsFalse(campaignMonster.TreasureLooted);
        
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(campaignMonster));
        Assert.IsTrue(player.CurrentRoom.Monsters.Contains(campaignMonster));
    }
    
    [TestMethod]
    public void LootService_AllowsIngredientLootWhenTreasureWasAlreadyLooted()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        var room = CreateRoom();
        player.CurrentRoom = room;
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);
        campaignMonster.Room = player.CurrentRoom;
        player.CurrentRoom.Monsters.Add(campaignMonster);

        campaignMonster.TreasureLooted = true;
        
        var ingredient1 = CreateIngredient("Test Ingredient 1", ComponentType.Core);
        var drop1 = CreateMonsterDrop(campaignMonster.Affinity,  campaignMonster.ThreatLevel, ingredient1, 100.0M); 

        _context.MonsterDrops.Add(drop1);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        _context.ChangeTracker.Clear();
        
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        Assert.IsTrue(campaignMonster.TreasureLooted);
        
        Assert.IsFalse(session.CurrentFloor.Monsters.Contains(campaignMonster));
        Assert.IsFalse(player.CurrentRoom.Monsters.Contains(campaignMonster));
        
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient1.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);
    }
    
    [TestMethod]
    public void LootService_AllowsTreasureLootWhenIngredientsWereAlreadyLooted()
    {
        // Arrange: Seed Low, Medium, and High monsters so campaign mode at level 3 generates all three
        SeedMonsterTemplates();
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var inventory = CreateInventory(100);
        var player = CreatePlayer("Test Player", archetype, inventory);
        var room = CreateRoom();
        player.CurrentRoom = room;
        
        
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);
        
        var campaignMonsters = GenerateCampaignMonsters(3);
        Assert.IsTrue(campaignMonsters.Any());

        // Pick a monster with AttackElement (Medium+ threat)
        var campaignMonster = campaignMonsters.First(m => m.ThreatLevel == ThreatLevel.Medium);
        AddMonsterToFloor(session, campaignMonster);
        campaignMonster.Room = player.CurrentRoom;
        player.CurrentRoom.Monsters.Add(campaignMonster);
        
        var treasure = CreateItem("Test Treasure", 1, 3, TestItemType.Armor);
        treasure.Weight = 1M; //make sure the weight is under capacity
        campaignMonster.Treasure = treasure; //assign treasure to monster
        //persist item here if needed -- not currently needed because loot transfer only happens in game run memory 

        campaignMonster.IngredientsLooted = true;

        // Act
        campaignMonster.CurrentHealth = 0;
        _lootService.LootMonster(session, campaignMonster);

        // Assert
        _context.ChangeTracker.Clear();
        
        Assert.IsTrue(campaignMonster.IngredientsLooted);
        Assert.IsTrue(campaignMonster.TreasureLooted);
        
        
        var items = player.Inventory.Items;
        Assert.AreEqual(1, items.Count);

        var loot = items[0];
        Assert.AreEqual(treasure.Name, loot.Name);
        
        Assert.IsFalse(session.CurrentFloor.Monsters.Contains(campaignMonster));
        Assert.IsFalse(player.CurrentRoom.Monsters.Contains(campaignMonster));
    }
    
    [TestMethod]
    public void MonsterFactoryAndLootService_LowThreatMonsterWithAffinity_DropsIngredientsWithoutAttackElement()
    {
        SeedMonsterTemplates();

        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var player = CreatePlayer("Test Player", archetype, CreateInventory(100));

        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);

        var monsters = GenerateCampaignMonsters(3);
        var monster = monsters.First(m => m.ThreatLevel == ThreatLevel.Low);

        Assert.IsNull(monster.AttackElement);

        AddMonsterToFloor(session, monster);

        var ingredient = CreateIngredient("Low Threat Trophy", ComponentType.MonsterPart);
        var drop = CreateMonsterDrop(monster.Affinity, monster.ThreatLevel, ingredient, 100.0M);

        _context.MonsterDrops.Add(drop);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        monster.CurrentHealth = 0;

        _lootService.LootMonster(session, monster);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);

        var collected = player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, collected.Quantity);
    }
    
    [TestMethod]
    public void LootService_DifferentAffinityAndAttackElement_UsesAffinityForIngredientDrops()
    {
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var player = CreatePlayer("Test Player", archetype, CreateInventory(100));

        _context.Players.Add(player);

        var affinityIngredient = CreateIngredient("Affinity Ingredient", ComponentType.Core);
        var attackIngredient = CreateIngredient("Attack Element Ingredient", ComponentType.Core);

        _context.MonsterDrops.AddRange(
            CreateMonsterDrop(ElementType.Fire, ThreatLevel.Medium, affinityIngredient, 100.0M),
            CreateMonsterDrop(ElementType.Ice, ThreatLevel.Medium, attackIngredient, 100.0M));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);

        var monster = new Monster
        {
            Name = "Affinity Test Monster",
            Level = 3,
            ThreatLevel = ThreatLevel.Medium,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Ice,
            CurrentHealth = 0
        };

        AddMonsterToFloor(session, monster);

        _lootService.LootMonster(session, monster);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);

        Assert.AreEqual(1, player.Inventory.Ingredients.Single(i => i.IngredientId == affinityIngredient.Id).Quantity);

        Assert.IsFalse(player.Inventory.Ingredients.Any(i => i.IngredientId == attackIngredient.Id));
    }
    
    [TestMethod]
    public void LootService_MatchingAffinityAndAttackElement_DropsIngredientOnlyOnce()
    {
        // Arrange
        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var player = CreatePlayer("Test Player", archetype, CreateInventory(100));

        _context.Players.Add(player);

        var ingredient = CreateIngredient("Fire Ingredient", ComponentType.Core);

        _context.MonsterDrops.Add(CreateMonsterDrop(ElementType.Fire, ThreatLevel.Medium, ingredient, 100.0M));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var floor = CreateFloor(3);
        var session = CreateSession(player, floor, true);

        var monster = new Monster
        {
            Name = "Matching Affinity Monster",
            Level = 3,
            ThreatLevel = ThreatLevel.Medium,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            CurrentHealth = 0
        };

        AddMonsterToFloor(session, monster);

        // Act
        _lootService.LootMonster(session, monster);

        // Assert
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);

        var collected = player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, collected.Quantity);
    }
    
    [TestMethod]
    public void MonsterFactoryAndLootService_GeneratedMonsterLevel_DeterminesIngredientDropBonus()
    {
        SeedMonsterTemplates();

        var archetype = CreateArchetype("Test Archetype", ArchetypeType.Martial);
        var player = CreatePlayer("Test Player", archetype, CreateInventory(100));

        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        const int level = 5;

        var floor = CreateFloor(level);
        var session = CreateSession(player, floor, true);

        var monsters = GenerateCampaignMonsters(level);
        var monster = monsters.First(m => m.ThreatLevel == ThreatLevel.Low);

        Assert.AreEqual(level, monster.Level);

        AddMonsterToFloor(session, monster);

        var ingredient = CreateIngredient("Level Bonus Ingredient", ComponentType.MonsterPart);

        _context.MonsterDrops.Add(CreateMonsterDrop(monster.Affinity, monster.ThreatLevel, ingredient, 20.0M));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Level 1 template: 20.333% chance, roll fails.
        // Level 5 generated monster: 21.667% chance, roll succeeds.
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.215);

        monster.CurrentHealth = 0;

        _lootService.LootMonster(session, monster);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);

        var collected = player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, collected.Quantity);
    }
}