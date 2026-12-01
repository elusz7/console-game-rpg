using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class LootServiceTests
{
    // The service being tested.
    private readonly Mock<IMonsterDropDao> _monsterDropDaoMock = new();

    private readonly Mock<IItemFactory> _itemFactory = new();
    private readonly Mock<IRandomProvider> _randomProvider = new();

    private LootService _service;

    [TestInitialize]
    public void SetUp()
    {
        _monsterDropDaoMock.Reset();

        _service = new LootService(_monsterDropDaoMock.Object);
    }

    // Creates a player with an initialized inventory.
    private static Player CreatePlayer()
    {
        var player = new Player
        {
            Name = "Test Player",
            Archetype = new Archetype
            {
                Name = "Warrior",
                HealthBase = 10,
                ArchetypeType = ArchetypeType.Martial
            }
        };

        player.Initialize();
        return player;
    }

    // Creates a monster carrying a weapon as treasure.
    private static Monster CreateMonster()
    {
        return new Monster
        {
            Name = "Test Goblin",
            CurrentHealth = 0,
            Treasure = new Weapon
            {
                Name = "Goblin Sword",
                Weight = 5,
                Value = 10
            }
        };
    }

    private static Monster CreateElementalMonster()
    {
        var monster = CreateMonster();

        monster.AttackElement = ElementType.Fire;
        monster.ThreatLevel = ThreatLevel.Low;
        monster.Level = 5;

        return monster;
    }

    private static MonsterDrop CreateDrop(
        Ingredient ingredient,
        decimal dropRate = 5m)
    {
        return new MonsterDrop
        {
            Element = ElementType.Fire,
            ThreatLevel = ThreatLevel.Low,
            Ingredient = ingredient,
            IngredientId = ingredient.Id,
            DropRate = dropRate
        };
    }

    // Creates a session with the monster in both monster collections.
    private GameSession CreateSession(
        Player player,
        Monster monster)
    {
        var room = new Room("Entrance", "The entrance room.");
        room.Monsters.Add(monster);

        var floor = new Floor(_itemFactory.Object, _randomProvider.Object)
        {
            Rooms = [room],
            Monsters = [monster],
            Level = 1
        };

        player.CurrentRoom = room;

        return new GameSession(player, floor, false);
    }

    [TestMethod]
    public void LootMonster_WithTreasure_AddsItemAndRemovesMonster()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateMonster();
        var session = CreateSession(player, monster);
        // Capture the treasure and assert it exists before testing collection.
        var treasure = monster.Treasure
                       ?? throw new InvalidOperationException("Test monster should have treasure.");

        // Act
        _service.LootMonster(session, monster);

        // Assert
        Assert.IsTrue(player.Inventory.Items.Contains(treasure));
        Assert.IsNull(monster.Treasure);
        Assert.AreEqual(0, player.CurrentRoom!.Monsters.Count);
        Assert.AreEqual(0, session.CurrentFloor.Monsters.Count);
    }

    [TestMethod]
    public void LootMonster_WithoutTreasure_MarksLootCompleteAndRemovesMonster()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = new Monster
        {
            Name = "Empty Goblin",
            CurrentHealth = 0,
            Treasure = null
        };

        var session = CreateSession(player, monster);

        // Act & Assert
        _service.LootMonster(session, monster);

        // The monster is removed even though no treasure was collected.
        Assert.IsTrue(monster.TreasureLooted);
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(0, player.CurrentRoom!.Monsters.Count);
        Assert.AreEqual(0, session.CurrentFloor.Monsters.Count);
    }

    [TestMethod]
    public void LootMonster_WhenInventoryIsFull_RestoresTreasureAndRetainsMonster()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateMonster();
        var session = CreateSession(player, monster);
        // Capture the treasure and assert it exists before testing collection.
        var treasure = monster.Treasure
                       ?? throw new InvalidOperationException("Test monster should have treasure.");

        // Set capacity below the treasure's weight to force inventory insertion to fail.
        player.Inventory.Capacity = 1;

        // Act & Assert
        Assert.ThrowsException<TreasureException>(() => _service.LootMonster(session, monster));

        // Treasure is restored so it can be collected later.
        Assert.AreSame(treasure, monster.Treasure);

        // Ingredient processing is complete, but treasure processing isn't.
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        // Monster remains available for another attempt.
        Assert.AreEqual(1, player.CurrentRoom!.Monsters.Count);
        Assert.AreEqual(1, session.CurrentFloor.Monsters.Count);
    }

    [TestMethod]
    public void LootMonster_WhenIngredientDropSucceeds_AwardsIngredient()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 1,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100m)]);

        _service.LootMonster(session, monster);

        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire, ThreatLevel.Low),
            Times.Once);
    }

    [TestMethod]
    public void LootMonster_WhenIngredientDropFails_DoesNotAwardIngredient()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        monster.Level = 0;
        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 2,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 0m)]);

        _service.LootMonster(session, monster);

        Assert.IsFalse(player.Inventory.Ingredients
            .Any(i => i.IngredientId == ingredient.Id));

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire, ThreatLevel.Low),
            Times.Once);
    }

    [TestMethod]
    public void LootMonster_WithoutTreasure_StillAwardsIngredients()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        monster.Treasure = null;

        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 3,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100m)]);

        // Act
        _service.LootMonster(session, monster);

        // Assert
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire, ThreatLevel.Low),
            Times.Once);

        Assert.IsTrue(monster.TreasureLooted);
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(0, player.CurrentRoom!.Monsters.Count);
        Assert.AreEqual(0, session.CurrentFloor.Monsters.Count);
    }

    [TestMethod]
    public void LootMonster_WhenCalledTwice_DoesNotAwardIngredientsTwice()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 4,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100m)]);

        // Act
        _service.LootMonster(session, monster);
        _service.LootMonster(session, monster);

        // Assert
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire, ThreatLevel.Low),
            Times.Once);
    }

    [TestMethod]
    public void LootMonster_WhenMonsterHasNoAttackElement_SkipsDropLookup()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        var session = CreateSession(player, monster);

        monster.AttackElement = null;

        _service.LootMonster(session, monster);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    It.IsAny<ElementType>(),
                    It.IsAny<ThreatLevel>()),
            Times.Never);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);
    }

    [TestMethod]
    public void LootMonster_WhenNoMatchingDropsExist_MarksIngredientsLooted()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([]);

        _service.LootMonster(session, monster);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire, ThreatLevel.Low),
            Times.Once);
    }

    [TestMethod]
    public void LootMonster_WhenMonsterIsAlive_DoesNotLoot()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        monster.CurrentHealth = 10;

        var session = CreateSession(player, monster);

        Assert.ThrowsException<TreasureException>(() => _service.LootMonster(session, monster));

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    It.IsAny<ElementType>(), It.IsAny<ThreatLevel>()),
            Times.Never);

        Assert.AreEqual(1, player.CurrentRoom!.Monsters.Count);
        Assert.AreEqual(1, session.CurrentFloor.Monsters.Count);
    }

    [TestMethod]
    public void LootMonster_WhenTreasureRetrySucceeds_DoesNotAwardIngredientsAgain()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 5,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        var treasure = monster.Treasure
                       ?? throw new InvalidOperationException(
                           "Test monster should have treasure.");

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100m)]);

        // Force the first treasure transfer to fail.
        player.Inventory.Capacity = 1;

        // First attempt: ingredients succeed, treasure fails.
        Assert.ThrowsException<TreasureException>(() => _service.LootMonster(session, monster));

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(treasure, monster.Treasure);

        // Restore inventory capacity for the retry.
        player.Inventory.Capacity = 100;

        // Second attempt: treasure succeeds.
        _service.LootMonster(session, monster);

        // Assert
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire, ThreatLevel.Low),
            Times.Once);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsTrue(player.Inventory.Items.Contains(treasure));
        Assert.IsNull(monster.Treasure);

        Assert.AreEqual(0, player.CurrentRoom!.Monsters.Count);
        Assert.AreEqual(0, session.CurrentFloor.Monsters.Count);
    }

    [TestMethod]
    public void LootMonster_WithNullSession_ThrowsArgumentNullException()
    {
        var monster = CreateMonster();

        Assert.ThrowsException<ArgumentNullException>(() => _service.LootMonster(null!, monster));
    }

    [TestMethod]
    public void LootMonster_WithNullMonster_ThrowsArgumentNullException()
    {
        var player = CreatePlayer();
        var session = CreateSession(player, CreateMonster());

        Assert.ThrowsException<ArgumentNullException>(() => _service.LootMonster(session, null!));
    }

    [TestMethod]
    public void LootMonster_WithMultipleIngredientDrops_AwardsAllIngredients()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var fireEssence = new Ingredient
        {
            Id = 7,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        var fireCrystal = new Ingredient
        {
            Id = 8,
            Name = "Fire Crystal",
            ComponentType = ComponentType.Core
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([
                CreateDrop(fireEssence, 100m),
                CreateDrop(fireCrystal, 100m)
            ]);

        // Act
        _service.LootMonster(session, monster);

        // Assert
        var essence = player.Inventory.Ingredients
            .Single(i => i.IngredientId == fireEssence.Id);

        var crystal = player.Inventory.Ingredients
            .Single(i => i.IngredientId == fireCrystal.Id);

        Assert.AreEqual(1, essence.Quantity);
        Assert.AreEqual(1, crystal.Quantity);
        Assert.AreEqual(2, player.Inventory.Ingredients.Count);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);
    }

    [TestMethod]
    public void LootMonster_WhenTreasureAlreadyLooted_StillAwardsIngredients()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        monster.TreasureLooted = true;

        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 9,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100m)]);

        // Act
        _service.LootMonster(session, monster);

        // Assert
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.AreEqual(0, player.CurrentRoom!.Monsters.Count);
        Assert.AreEqual(0, session.CurrentFloor.Monsters.Count);
    }

    [TestMethod]
    public void LootMonster_IngredientQuantityOverflow_PreservesInventoryAndMonster()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 20,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        player.AddIngredient(ingredient, 1);

        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        inventoryIngredient.Quantity = int.MaxValue;

        var originalQuantity = inventoryIngredient.Quantity;
        var originalIngredientCount = player.Inventory.Ingredients.Count;
        var originalTreasure = monster.Treasure;

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100m)]);

        // Act
        Assert.ThrowsException<OverflowException>(() => _service.LootMonster(session, monster));

        // Assert - inventory unchanged.
        Assert.AreEqual(originalQuantity, inventoryIngredient.Quantity);
        Assert.AreEqual(originalIngredientCount, player.Inventory.Ingredients.Count);

        // Loot attempt did not complete.
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(originalTreasure, monster.Treasure);

        // Monster remains available for another attempt.
        Assert.IsTrue(player.CurrentRoom!.Monsters.Contains(monster));
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire, ThreatLevel.Low),
            Times.Once);
    }

    [TestMethod]
    public void LootMonster_SecondIngredientOverflow_DoesNotAwardFirstIngredient()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var firstIngredient = new Ingredient
        {
            Id = 21,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        var secondIngredient = new Ingredient
        {
            Id = 22,
            Name = "Fire Core",
            ComponentType = ComponentType.Core
        };

        player.AddIngredient(firstIngredient, 10);
        player.AddIngredient(secondIngredient, 1);

        var firstStack = player.Inventory.Ingredients
            .Single(i => i.IngredientId == firstIngredient.Id);

        var secondStack = player.Inventory.Ingredients
            .Single(i => i.IngredientId == secondIngredient.Id);

        secondStack.Quantity = int.MaxValue;

        var originalFirstQuantity = firstStack.Quantity;
        var originalSecondQuantity = secondStack.Quantity;
        var originalIngredientCount = player.Inventory.Ingredients.Count;

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([
                CreateDrop(firstIngredient, 100m),
                CreateDrop(secondIngredient, 100m)
            ]);

        // Act
        Assert.ThrowsException<OverflowException>(() => _service.LootMonster(session, monster));

        // Assert - neither award was applied.
        Assert.AreEqual(originalFirstQuantity, firstStack.Quantity);
        Assert.AreEqual(originalSecondQuantity, secondStack.Quantity);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        Assert.IsTrue(player.CurrentRoom!.Monsters.Contains(monster));
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
    }

    [TestMethod]
    public void LootMonster_AfterFailedIngredientAward_CanRetryWithoutDuplicates()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var firstIngredient = new Ingredient
        {
            Id = 23,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        var secondIngredient = new Ingredient
        {
            Id = 24,
            Name = "Fire Core",
            ComponentType = ComponentType.Core
        };

        player.AddIngredient(firstIngredient, 5);
        player.AddIngredient(secondIngredient, 1);

        var firstStack = player.Inventory.Ingredients
            .Single(i => i.IngredientId == firstIngredient.Id);

        var secondStack = player.Inventory.Ingredients
            .Single(i => i.IngredientId == secondIngredient.Id);

        secondStack.Quantity = int.MaxValue;

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([
                CreateDrop(firstIngredient, 100m),
                CreateDrop(secondIngredient, 100m)
            ]);

        // First attempt fails.
        Assert.ThrowsException<OverflowException>(() => _service.LootMonster(session, monster));

        Assert.AreEqual(5, firstStack.Quantity);
        Assert.AreEqual(int.MaxValue, secondStack.Quantity);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        // Resolve the quantity overflow.
        secondStack.Quantity = 10;

        // Act - retry.
        _service.LootMonster(session, monster);

        // Assert - each ingredient awarded exactly once.
        Assert.AreEqual(6, firstStack.Quantity);
        Assert.AreEqual(11, secondStack.Quantity);

        Assert.AreEqual(2, player.Inventory.Ingredients.Count);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsNull(monster.Treasure);

        // Completed monster removed from both collections.
        Assert.IsFalse(player.CurrentRoom!.Monsters.Contains(monster));
        Assert.IsFalse(session.CurrentFloor.Monsters.Contains(monster));

        // Two attempts required two lookups.
        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire, ThreatLevel.Low),
            Times.Exactly(2));

        // An additional call must not award anything again.
        _service.LootMonster(session, monster);

        Assert.AreEqual(6, firstStack.Quantity);
        Assert.AreEqual(11, secondStack.Quantity);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire, ThreatLevel.Low),
            Times.Exactly(2));
    }

    [TestMethod]
    public void LootMonster_DuplicateDropDefinitions_PrevalidatesTotalQuantity()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 25,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        player.AddIngredient(ingredient, 1);

        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        inventoryIngredient.Quantity = int.MaxValue - 1;

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([
                CreateDrop(ingredient, 100m),
                CreateDrop(ingredient, 100m)
            ]);

        var originalQuantity = inventoryIngredient.Quantity;
        var originalIngredientCount = player.Inventory.Ingredients.Count;

        // Act
        Assert.ThrowsException<OverflowException>(() => _service.LootMonster(session, monster));

        // Assert - both awards must be prevalidated together.
        Assert.AreEqual(originalQuantity, inventoryIngredient.Quantity);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        Assert.IsTrue(player.CurrentRoom!.Monsters.Contains(monster));
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
    }
    
    [TestMethod]
    public void LootMonster_DefeatedBoss_AwardsGold()
    {
        var player = CreatePlayer();

        var boss = new BossMonster
        {
            Name = "Test Boss",
            Level = 10,
            CurrentHealth = 0
        };

        var session = CreateSession(player, boss);
        var originalGold = player.Inventory.Gold;

        _service.LootMonster(session, boss);

        Assert.AreEqual(
            originalGold + 150,
            player.AvailableGold());

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsTrue(boss.TreasureLooted);

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(boss));
    }
    
    [TestMethod]
    public void LootMonster_LivingBoss_DoesNotAwardGold()
    {
        var player = CreatePlayer();

        var boss = new BossMonster
        {
            Name = "Test Boss",
            Level = 10,
            CurrentHealth = 100
        };

        var session = CreateSession(player, boss);
        var originalGold = player.Inventory.Gold;

        Assert.ThrowsException<TreasureException>(
            () => _service.LootMonster(session, boss));

        Assert.AreEqual(
            originalGold,
            player.AvailableGold());

        Assert.IsFalse(boss.GoldLooted);

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(boss));
    }
    
    [TestMethod]
    public void LootMonster_BossAlreadyLooted_DoesNotAwardGoldAgain()
    {
        var player = CreatePlayer();

        var boss = new BossMonster
        {
            Name = "Test Boss",
            Level = 10,
            CurrentHealth = 0
        };

        var session = CreateSession(player, boss);
        var originalGold = player.Inventory.Gold;

        _service.LootMonster(session, boss);
        _service.LootMonster(session, boss);

        Assert.AreEqual(
            originalGold + 150,
            player.AvailableGold());

        Assert.IsTrue(boss.GoldLooted);
    }
}