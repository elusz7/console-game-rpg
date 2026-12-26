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
using Microsoft.Extensions.Logging;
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
    private readonly Mock<ILogger<LootService>> _loggerMock = new();

    private LootService _service = null!;

    [TestInitialize]
    public void SetUp()
    {
        _monsterDropDaoMock.Reset();
        _itemFactory.Reset();
        _randomProvider.Reset();
        _loggerMock.Reset();
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(It.IsAny<ElementType>(), It.IsAny<ThreatLevel>())).Returns(() => new List<MonsterDrop>());

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        _service = new LootService(_monsterDropDaoMock.Object, _randomProvider.Object, _loggerMock.Object);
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
        player.Inventory.Gold = 20M;
        player.Inventory.Capacity = 20M;
        return player;
    }

    // Creates a monster carrying a weapon as treasure.
    private static Monster CreateMonster()
    {
        return new Monster
        {
            Name = "Test Goblin",
            Level = 5,
            Affinity = ElementType.Fire,
            ThreatLevel = ThreatLevel.Low,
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

        monster.Affinity = ElementType.Fire;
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
    private GameSession CreateSession(Player player, Monster monster, bool bossOnlyFloor = false)
    {
        var room = new Room("Entrance", "The entrance room.");

        monster.Room = room;
        room.Monsters.Add(monster);

        var floor = new Floor(
            _itemFactory.Object,
            _randomProvider.Object)
        {
            Rooms = [room],
            Monsters = [monster],
            Level = 1,
            IsBossOnlyFloor = bossOnlyFloor
        };

        player.CurrentRoom = room;

        return new GameSession(player, floor, false);
    }

    [TestMethod]
    public void Constructor_NullMonsterDropDao_ThrowsArgumentNullException()
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() =>
                new LootService(
                    null!,
                    _randomProvider.Object, _loggerMock.Object));

        // Assert
        Assert.AreEqual(
            "monsterDropDao",
            exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() =>
                new LootService(
                    _monsterDropDaoMock.Object,
                    null!, _loggerMock.Object));

        // Assert
        Assert.AreEqual(
            "randomProvider",
            exception.ParamName);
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

    [DataTestMethod]
    [DataRow(true, 0.00)]
    [DataRow(true, 0.10)]
    [DataRow(true, 0.25)]
    [DataRow(true, 0.2666)]
    [DataRow(false, 0.00)]
    [DataRow(false, 0.10)]
    [DataRow(false, 0.25)]
    [DataRow(false, 0.2666)]
    public void LootMonster_WhenIngredientDropSucceeds_AwardsIngredient(
        bool collectTreasure,
        double randomRoll)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var originalTreasure = monster.Treasure;

        var ingredient = new Ingredient
        {
            Id = 1,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 25M)]);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(randomRoll);

        _randomProvider.Invocations.Clear();

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure);

        // Assert
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(collectTreasure, monster.TreasureLooted);

        if (collectTreasure)
        {
            Assert.IsNull(monster.Treasure);

            Assert.IsTrue(
                player.Inventory.Items.Contains(originalTreasure!));

            Assert.IsFalse(
                monster.Room!.Monsters.Contains(monster));

            Assert.IsFalse(
                session.CurrentFloor.Monsters.Contains(monster));
        }
        else
        {
            Assert.AreSame(originalTreasure, monster.Treasure);

            Assert.IsFalse(
                player.Inventory.Items.Contains(originalTreasure!));

            Assert.IsTrue(
                monster.Room!.Monsters.Contains(monster));

            Assert.IsTrue(
                session.CurrentFloor.Monsters.Contains(monster));
        }

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(true, 0.3501)]
    [DataRow(true, 0.50)]
    [DataRow(true, 0.75)]
    [DataRow(true, 0.9999)]
    [DataRow(false, 0.3501)]
    [DataRow(false, 0.50)]
    [DataRow(false, 0.75)]
    [DataRow(false, 0.9999)]
    public void LootMonster_WhenIngredientDropFails_DoesNotAwardIngredient(
        bool collectTreasure,
        double randomRoll)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var originalTreasure = monster.Treasure;
        var originalIngredientCount =
            player.Inventory.Ingredients.Count;

        var ingredient = new Ingredient
        {
            Id = 2,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 25M)]);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(randomRoll);

        _randomProvider.Invocations.Clear();

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure);

        // Assert
        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        Assert.IsFalse(
            player.Inventory.Ingredients.Any(i => i.IngredientId == ingredient.Id));

        // A failed roll is still a completed loot attempt.
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(collectTreasure, monster.TreasureLooted);

        if (collectTreasure)
        {
            Assert.IsNull(monster.Treasure);

            Assert.IsFalse(
                monster.Room!.Monsters.Contains(monster));

            Assert.IsFalse(
                session.CurrentFloor.Monsters.Contains(monster));
        }
        else
        {
            Assert.AreSame(originalTreasure, monster.Treasure);

            Assert.IsTrue(
                monster.Room!.Monsters.Contains(monster));

            Assert.IsTrue(
                session.CurrentFloor.Monsters.Contains(monster));
        }

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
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

    [DataTestMethod]
    [DataRow(ElementType.Fire, ThreatLevel.Low)]
    [DataRow(ElementType.Ice, ThreatLevel.Medium)]
    [DataRow(ElementType.Nature, ThreatLevel.High)]
    [DataRow(ElementType.Radiance, ThreatLevel.Elite)]
    public void LootMonster_WhenMonsterHasNoAttackElement_UsesAffinityAndThreat(ElementType affinity, ThreatLevel threat)
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        monster.Affinity = affinity;
        monster.ThreatLevel = threat;
        monster.AttackElement = null;
        var session = CreateSession(player, monster);
        var ingredient = new Ingredient { Id = 1, Name = "Essence", ComponentType = ComponentType.Essence };
        var drop = CreateDrop(ingredient, 100M);
        drop.Element = affinity;
        drop.ThreatLevel = threat;
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(affinity, threat)).Returns([drop]);

        _service.LootMonster(session, monster);

        Assert.AreEqual(1, player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(affinity, threat), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_WhenAttackElementDiffersFromAffinity_UsesAffinityForDrops()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        monster.AttackElement = ElementType.Ice;
        var session = CreateSession(player, monster);
        var ingredient = new Ingredient { Id = 1, Name = "Fire Essence", ComponentType = ComponentType.Essence };
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100M)]);

        _service.LootMonster(session, monster);

        Assert.AreEqual(1, player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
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

    [DataTestMethod]
    [DataRow(true, 1)]
    [DataRow(true, 10)]
    [DataRow(true, 100)]
    [DataRow(true, int.MaxValue)]
    [DataRow(false, 1)]
    [DataRow(false, 10)]
    [DataRow(false, 100)]
    [DataRow(false, int.MaxValue)]
    public void LootMonster_WhenMonsterIsAlive_DoesNotLoot(
        bool collectTreasure,
        int currentHealth)
    {
        // Arrange
        var player = CreatePlayer();

        var monster = CreateElementalMonster();
        monster.CurrentHealth = currentHealth;

        var session = CreateSession(player, monster);

        var originalTreasure = monster.Treasure;
        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;
        var originalIngredientCount =
            player.Inventory.Ingredients.Count;

        _randomProvider.Invocations.Clear();

        // Act
        var exception =
            Assert.ThrowsException<TreasureException>(() =>
                _service.LootMonster(
                    session,
                    monster,
                    collectTreasure));

        // Assert
        StringAssert.Contains(
            exception.Message,
            monster.Name);

        StringAssert.Contains(
            exception.Message,
            "before trying to take its treasure");

        // Monster state remains unchanged.
        Assert.AreEqual(
            currentHealth,
            monster.CurrentHealth);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(originalTreasure, monster.Treasure);

        // Player inventory remains unchanged.
        Assert.AreEqual(
            originalGold,
            player.Inventory.Gold);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        // Monster remains in both collections.
        Assert.AreEqual(
            1,
            player.CurrentRoom!.Monsters.Count);

        Assert.AreEqual(
            1,
            session.CurrentFloor.Monsters.Count);

        Assert.AreSame(
            monster,
            player.CurrentRoom.Monsters.Single());

        Assert.AreSame(
            monster,
            session.CurrentFloor.Monsters.Single());

        // Validation must occur before reward generation.
        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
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

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_WithNullSession_ThrowsArgumentNullException(
        bool collectTreasure)
    {
        // Arrange
        var monster = CreateElementalMonster();
        var originalTreasure = monster.Treasure;

        // Act
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() =>
                _service.LootMonster(
                    null!,
                    monster,
                    collectTreasure));

        // Assert
        Assert.AreEqual("session", exception.ParamName);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(originalTreasure, monster.Treasure);

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_WithNullMonster_ThrowsArgumentNullException(
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();
        var existingMonster = CreateMonster();

        var session = CreateSession(
            player,
            existingMonster);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;
        var originalIngredientCount =
            player.Inventory.Ingredients.Count;

        _randomProvider.Invocations.Clear();

        // Act
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() =>
                _service.LootMonster(
                    session,
                    null!,
                    collectTreasure));

        // Assert
        Assert.AreEqual("monster", exception.ParamName);

        Assert.AreEqual(
            originalGold,
            player.Inventory.Gold);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        Assert.IsTrue(
            player.CurrentRoom!.Monsters.Contains(existingMonster));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(existingMonster));

        Assert.IsFalse(existingMonster.IngredientsLooted);
        Assert.IsFalse(existingMonster.TreasureLooted);

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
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

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_WhenTreasureAlreadyLooted_StillAwardsIngredients(
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();

        monster.TreasureLooted = true;
        monster.Treasure = null;

        var session = CreateSession(player, monster);
        var room = monster.Room!;

        var ingredient = new Ingredient
        {
            Id = 9,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100M)]);

        var originalItemCount = player.Inventory.Items.Count;
        var originalGold = player.Inventory.Gold;

        _randomProvider.Invocations.Clear();

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure);

        // Assert - ingredient was awarded.
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);

        // No additional physical treasure or gold.
        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.AreEqual(
            originalGold,
            player.Inventory.Gold);

        Assert.IsNull(monster.Treasure);

        // All loot processing is complete.
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        // Monster removed from both collections.
        Assert.IsFalse(room.Monsters.Contains(monster));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(monster));

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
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

    [DataTestMethod]
    [DataRow(1, 6, true)]
    [DataRow(5, 50, true)]
    [DataRow(10, 150, true)]
    [DataRow(15, 300, true)]
    [DataRow(20, 500, true)]
    [DataRow(25, 750, true)]
    [DataRow(50, 2750, true)]
    [DataRow(1, 6, false)]
    [DataRow(5, 50, false)]
    [DataRow(10, 150, false)]
    [DataRow(15, 300, false)]
    [DataRow(20, 500, false)]
    [DataRow(25, 750, false)]
    [DataRow(50, 2750, false)]
    public void LootMonster_DefeatedBoss_AwardsGold(
        int bossLevel,
        int expectedReward,
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();
        player.Inventory.Gold = 100.75M;

        var boss = new BossMonster
        {
            Name = "Test Boss",
            Level = bossLevel,
            ThreatLevel = ThreatLevel.Boss,
            CurrentHealth = 0,
            AttackElement = null,
            Treasure = null
        };

        var session = CreateSession(player, boss);
        var room = boss.Room!;

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        Assert.IsFalse(session.CurrentFloor.IsBossOnlyFloor);
        Assert.IsFalse(boss.GoldLooted);

        // Act
        _service.LootMonster(
            session,
            boss,
            collectTreasure);

        // Assert
        Assert.AreEqual(
            originalGold + expectedReward,
            player.AvailableGold());

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsTrue(boss.TreasureLooted);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsFalse(room.Monsters.Contains(boss));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(boss));

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(boss.Affinity, boss.ThreatLevel), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true, 1)]
    [DataRow(true, 100)]
    [DataRow(true, int.MaxValue)]
    [DataRow(false, 1)]
    [DataRow(false, 100)]
    [DataRow(false, int.MaxValue)]
    public void LootMonster_LivingBoss_DoesNotAwardGold(
        bool collectTreasure,
        int currentHealth)
    {
        // Arrange
        var player = CreatePlayer();

        var treasure = new Weapon
        {
            Name = "Boss Sword",
            Weight = 5M,
            Value = 100M
        };

        var boss = new BossMonster
        {
            Name = "Living Boss",
            Level = 10,
            CurrentHealth = currentHealth,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = treasure
        };

        var session = CreateSession(player, boss);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;
        var originalIngredientCount =
            player.Inventory.Ingredients.Count;

        _randomProvider.Invocations.Clear();

        // Act
        Assert.ThrowsException<TreasureException>(() =>
            _service.LootMonster(
                session,
                boss,
                collectTreasure));

        // Assert
        Assert.AreEqual(
            originalGold,
            player.AvailableGold());

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        Assert.AreEqual(currentHealth, boss.CurrentHealth);

        Assert.IsFalse(boss.GoldLooted);
        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);

        Assert.IsTrue(
            boss.Room!.Monsters.Contains(boss));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(boss));

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true, 2)]
    [DataRow(true, 5)]
    [DataRow(true, 10)]
    [DataRow(false, 2)]
    [DataRow(false, 5)]
    [DataRow(false, 10)]
    public void LootMonster_BossAlreadyLooted_DoesNotAwardGoldAgain(
        bool collectTreasure,
        int attemptCount)
    {
        // Arrange
        var player = CreatePlayer();

        player.Inventory.Gold = 50.25M;

        var boss = new BossMonster
        {
            Name = "Test Boss",
            Level = 10,
            ThreatLevel = ThreatLevel.Boss,
            CurrentHealth = 0,
            AttackElement = null,
            Treasure = null
        };

        var session = CreateSession(player, boss);

        const decimal expectedReward = 150M;

        var originalGold = player.Inventory.Gold;
        var expectedGold = originalGold + expectedReward;

        // Act
        for (int i = 0; i < attemptCount; i++)
        {
            _service.LootMonster(
                session,
                boss,
                collectTreasure);

            // The balance must remain unchanged
            // after the first successful award.
            Assert.AreEqual(
                expectedGold,
                player.AvailableGold(),
                $"Unexpected gold after attempt {i + 1}.");

            Assert.IsTrue(boss.GoldLooted);
        }

        // Assert
        Assert.AreEqual(expectedGold, player.AvailableGold());

        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsTrue(boss.TreasureLooted);

        Assert.IsFalse(
            boss.Room!.Monsters.Contains(boss));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(boss));

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(boss.Affinity, boss.ThreatLevel), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }


    [DataTestMethod]
    [DataRow(1, 9, true)]
    [DataRow(5, 75, true)]
    [DataRow(10, 225, true)]
    [DataRow(15, 450, true)]
    [DataRow(20, 750, true)]
    [DataRow(25, 1125, true)]
    [DataRow(1, 9, false)]
    [DataRow(5, 75, false)]
    [DataRow(10, 225, false)]
    [DataRow(15, 450, false)]
    [DataRow(20, 750, false)]
    [DataRow(25, 1125, false)]
    public void LootMonster_BossOnlyFloor_AwardsBonusGold(
        int bossLevel,
        int expectedReward,
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();
        player.Inventory.Gold = 100.75M;

        var boss = new BossMonster
        {
            Name = "Test Boss",
            Level = bossLevel,
            ThreatLevel = ThreatLevel.Boss,
            CurrentHealth = 0,
            AttackElement = null,
            Treasure = null
        };

        var session = CreateSession(
            player,
            boss,
            bossOnlyFloor: true);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        Assert.IsTrue(session.CurrentFloor.IsBossOnlyFloor);
        Assert.IsFalse(boss.GoldLooted);

        // Act
        _service.LootMonster(
            session,
            boss,
            collectTreasure);

        // Assert
        Assert.AreEqual(
            originalGold + expectedReward,
            player.AvailableGold());

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsTrue(boss.TreasureLooted);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsFalse(
            boss.Room!.Monsters.Contains(boss));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(boss));

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(boss.Affinity, boss.ThreatLevel), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false, false, true)]
    [DataRow(false, false, false)]
    [DataRow(false, true, true)]
    [DataRow(false, true, false)]
    [DataRow(true, false, true)]
    [DataRow(true, false, false)]
    [DataRow(true, true, true)]
    [DataRow(true, true, false)]
    public void LootMonster_RegularMonster_DoesNotAwardGold(
        bool isElite,
        bool bossOnlyFloor,
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();

        player.Inventory.Gold = 123.45M;

        Monster monster = isElite
            ? new EliteMonster()
            : new Monster();

        monster.Name = "Test Monster";
        monster.Level = 10;
        monster.ThreatLevel = isElite ? ThreatLevel.Elite : ThreatLevel.Low;
        monster.CurrentHealth = 0;
        monster.AttackElement = null;
        monster.Treasure = null;

        var session = CreateSession(
            player,
            monster,
            bossOnlyFloor);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure);

        // Assert
        Assert.AreEqual(
            originalGold,
            player.AvailableGold());

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsFalse(
            monster.Room!.Monsters.Contains(monster));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(monster));

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(monster.Affinity, monster.ThreatLevel), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public void LootMonster_BossGoldOverflow_PreservesGoldAndMonster(
        bool collectTreasure,
        bool bossOnlyFloor)
    {
        // Arrange
        var player = CreatePlayer();

        player.Inventory.Gold = decimal.MaxValue;

        var treasure = new Weapon
        {
            Name = "Boss Sword",
            Weight = 5M,
            Value = 100M
        };

        var boss = new BossMonster
        {
            Name = "Fire Boss",
            Level = 10,
            CurrentHealth = 0,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = treasure
        };

        var session = CreateSession(
            player,
            boss,
            bossOnlyFloor);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;
        var originalIngredientCount =
            player.Inventory.Ingredients.Count;

        _randomProvider.Invocations.Clear();

        // Act
        Assert.ThrowsException<OverflowException>(() =>
            _service.LootMonster(
                session,
                boss,
                collectTreasure));

        // Assert - no monetary changes.
        Assert.AreEqual(
            originalGold,
            player.AvailableGold());

        Assert.IsFalse(boss.GoldLooted);

        // Other rewards must not be processed.
        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        Assert.AreSame(treasure, boss.Treasure);

        // Boss remains available for another attempt.
        Assert.IsTrue(
            boss.Room!.Monsters.Contains(boss));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(boss));

        // Gold validation occurs before ingredient generation.
        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_BossGoldAwardSucceedsButIngredientCollectionFails_RetryDoesNotDuplicateGold(
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();

        player.Inventory.Gold = 100.75M;
        player.Inventory.Capacity = 100M;

        var treasure = new Weapon
        {
            Name = "Boss Sword",
            Weight = 5M,
            Value = 100M,
            DamageType = DamageType.Martial
        };

        var boss = new BossMonster
        {
            Name = "Fire Boss",
            Level = 10,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = treasure
        };

        var session = CreateSession(player, boss);
        var room = boss.Room!;

        var ingredient = new Ingredient
        {
            Id = 60,
            Name = "Fire Core",
            ComponentType = ComponentType.Core
        };

        player.AddIngredient(ingredient, 1);

        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        inventoryIngredient.Quantity = int.MaxValue;

        var drop = CreateDrop(ingredient, 100M);
        drop.ThreatLevel = ThreatLevel.Boss;

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Boss))
            .Returns([drop]);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        _randomProvider.Invocations.Clear();

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        const decimal expectedReward = 150M;

        // First attempt - gold succeeds, ingredients fail.
        Assert.ThrowsException<OverflowException>(() =>
            _service.LootMonster(
                session,
                boss,
                collectTreasure));

        // Gold was committed exactly once.
        Assert.AreEqual(
            originalGold + expectedReward,
            player.AvailableGold());

        Assert.IsTrue(boss.GoldLooted);

        // Ingredient and treasure collection did not finish.
        Assert.AreEqual(
            int.MaxValue,
            inventoryIngredient.Quantity);

        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsTrue(room.Monsters.Contains(boss));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(boss));

        // Resolve the ingredient overflow.
        inventoryIngredient.Quantity = 10;

        // Act - retry the loot operation.
        _service.LootMonster(
            session,
            boss,
            collectTreasure);

        // Assert - no duplicate gold.
        Assert.AreEqual(
            originalGold + expectedReward,
            player.AvailableGold());

        Assert.IsTrue(boss.GoldLooted);

        // Ingredients were awarded exactly once.
        Assert.AreEqual(
            11,
            inventoryIngredient.Quantity);

        Assert.AreEqual(
            1,
            player.Inventory.Ingredients.Count);

        Assert.IsTrue(boss.IngredientsLooted);

        if (collectTreasure)
        {
            Assert.IsTrue(boss.TreasureLooted);
            Assert.IsNull(boss.Treasure);

            Assert.IsTrue(
                player.Inventory.Items.Contains(treasure));

            Assert.AreEqual(
                originalItemCount + 1,
                player.Inventory.Items.Count);

            Assert.IsFalse(room.Monsters.Contains(boss));

            Assert.IsFalse(
                session.CurrentFloor.Monsters.Contains(boss));
        }
        else
        {
            Assert.IsFalse(boss.TreasureLooted);
            Assert.AreSame(treasure, boss.Treasure);

            Assert.AreEqual(
                originalItemCount,
                player.Inventory.Items.Count);

            Assert.IsTrue(room.Monsters.Contains(boss));

            Assert.IsTrue(
                session.CurrentFloor.Monsters.Contains(boss));
        }

        // Ingredient generation required two attempts.
        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Boss),
            Times.Exactly(2));

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Exactly(2));

        // Additional calls must not duplicate any rewards.
        _service.LootMonster(
            session,
            boss,
            collectTreasure);

        Assert.AreEqual(
            originalGold + expectedReward,
            player.AvailableGold());

        Assert.AreEqual(
            11,
            inventoryIngredient.Quantity);

        Assert.AreEqual(
            originalItemCount + (collectTreasure ? 1 : 0),
            player.Inventory.Items.Count);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Boss),
            Times.Exactly(2));

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Exactly(2));
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_BossGoldAwardSucceedsButTreasureCollectionFails_RetryDoesNotDuplicateGold(
        bool collectTreasureOnRetry)
    {
        // Arrange
        var player = CreatePlayer();

        player.Inventory.Gold = 100.75M;

        // Force treasure collection to fail.
        player.Inventory.Capacity = 1M;

        var treasure = new Weapon
        {
            Name = "Boss Sword",
            Weight = 5M,
            Value = 100M,
            DamageType = DamageType.Martial
        };

        var boss = new BossMonster
        {
            Name = "Fire Boss",
            Level = 10,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = treasure
        };

        var session = CreateSession(player, boss);
        var room = boss.Room!;

        var ingredient = new Ingredient
        {
            Id = 61,
            Name = "Fire Core",
            ComponentType = ComponentType.Core
        };

        var drop = CreateDrop(ingredient, 100M);
        drop.ThreatLevel = ThreatLevel.Boss;

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Boss))
            .Returns([drop]);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        _randomProvider.Invocations.Clear();

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        const decimal expectedReward = 150M;

        // First attempt - gold and ingredients succeed,
        // but physical treasure cannot be carried.
        Assert.ThrowsException<TreasureException>(() =>
            _service.LootMonster(
                session,
                boss,
                collectTreasure: true));

        // Gold was awarded.
        Assert.AreEqual(
            originalGold + expectedReward,
            player.AvailableGold());

        Assert.IsTrue(boss.GoldLooted);

        // Ingredients were awarded.
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);
        Assert.IsTrue(boss.IngredientsLooted);

        // Treasure remains uncollected.
        Assert.IsFalse(boss.TreasureLooted);
        Assert.AreSame(treasure, boss.Treasure);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsTrue(room.Monsters.Contains(boss));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(boss));

        // Only increase capacity if the player intends
        // to manually collect the treasure.
        if (collectTreasureOnRetry)
        {
            player.Inventory.Capacity = 100M;
        }

        // Act - retry with the selected collection mode.
        _service.LootMonster(
            session,
            boss,
            collectTreasureOnRetry);

        // Assert - gold was not duplicated.
        Assert.AreEqual(
            originalGold + expectedReward,
            player.AvailableGold());

        // Ingredients were not duplicated.
        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.AreEqual(
            1,
            player.Inventory.Ingredients.Count);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);

        if (collectTreasureOnRetry)
        {
            Assert.IsTrue(boss.TreasureLooted);
            Assert.IsNull(boss.Treasure);

            Assert.IsTrue(
                player.Inventory.Items.Contains(treasure));

            Assert.AreEqual(
                originalItemCount + 1,
                player.Inventory.Items.Count);

            Assert.IsFalse(room.Monsters.Contains(boss));

            Assert.IsFalse(
                session.CurrentFloor.Monsters.Contains(boss));
        }
        else
        {
            // Advancement succeeds without freeing inventory space.
            Assert.AreEqual(
                1M,
                player.Inventory.Capacity);

            Assert.IsFalse(boss.TreasureLooted);
            Assert.AreSame(treasure, boss.Treasure);

            Assert.AreEqual(
                originalItemCount,
                player.Inventory.Items.Count);

            Assert.IsFalse(
                player.Inventory.Items.Contains(treasure));

            Assert.IsTrue(room.Monsters.Contains(boss));

            Assert.IsTrue(
                session.CurrentFloor.Monsters.Contains(boss));
        }

        // Ingredient generation occurred only once.
        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Boss),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);

        // One more attempt must not duplicate rewards.
        _service.LootMonster(
            session,
            boss,
            collectTreasureOnRetry);

        Assert.AreEqual(
            originalGold + expectedReward,
            player.AvailableGold());

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.AreEqual(
            originalItemCount +
            (collectTreasureOnRetry ? 1 : 0),
            player.Inventory.Items.Count);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Boss),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    [DataRow(ItemType.Valuable)]
    public void LootMonster_RewardOnly_WithPhysicalTreasure_PreservesTreasure(
        ItemType itemType)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateMonster();

        Item treasure = itemType switch
        {
            ItemType.Weapon => new Weapon
            {
                DamageType = DamageType.Martial
            },

            ItemType.Armor => new Armor
            {
                ArmorType = ArmorType.Chest
            },

            ItemType.Consumable => new Consumable
            {
                ConsumableType = ConsumableType.Health
            },

            ItemType.Valuable => new Valuable(),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        treasure.Name = "Uncollected Treasure";
        treasure.Weight = 1M;
        treasure.Value = 25M;
        treasure.RequiredLevel = 1;
        treasure.Durability = 3;
        treasure.ItemType = itemType.ToString();

        monster.Treasure = treasure;
        monster.AttackElement = null;

        var session = CreateSession(player, monster);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure: false);

        // Assert
        Assert.AreEqual(
            originalGold,
            player.Inventory.Gold);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsFalse(
            player.Inventory.Items.Contains(treasure));

        Assert.AreSame(treasure, monster.Treasure);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        // The player can return later to collect the treasure.
        Assert.IsTrue(
            monster.Room!.Monsters.Contains(monster));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(monster));

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(monster.Affinity, monster.ThreatLevel), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_RewardOnly_WithoutTreasure_RemovesMonster()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateMonster();

        monster.Treasure = null;
        monster.AttackElement = null;

        var session = CreateSession(player, monster);
        var room = monster.Room!;

        var originalItemCount = player.Inventory.Items.Count;

        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure: false);

        // Assert
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsNull(monster.Treasure);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsFalse(room.Monsters.Contains(monster));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(monster));

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(monster.Affinity, monster.ThreatLevel), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_RewardOnly_DefeatedBoss_AwardsGold()
    {
        // Arrange
        var player = CreatePlayer();

        var treasure = new Weapon
        {
            Name = "Boss Sword",
            DamageType = DamageType.Martial,
            Weight = 5M,
            Value = 100M,
            RequiredLevel = 10,
            Durability = 8
        };

        var boss = new BossMonster
        {
            Name = "Test Boss",
            Level = 10,
            ThreatLevel = ThreatLevel.Boss,
            CurrentHealth = 0,
            AttackElement = null,
            Treasure = treasure
        };

        var session = CreateSession(player, boss);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        var expectedReward = boss.CalculateGoldReward(
            session.CurrentFloor.IsBossOnlyFloor);

        // Act
        _service.LootMonster(
            session,
            boss,
            collectTreasure: false);

        // Assert
        Assert.IsTrue(expectedReward > 0M);

        Assert.AreEqual(
            originalGold + expectedReward,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsFalse(
            player.Inventory.Items.Contains(treasure));

        Assert.IsTrue(
            boss.Room!.Monsters.Contains(boss));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(boss));

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(boss.Affinity, boss.ThreatLevel), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_RewardOnly_ElementalMonster_AwardsIngredients()
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var treasure = monster.Treasure;

        var ingredient = new Ingredient
        {
            Id = 30,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100M)]);

        var originalItemCount = player.Inventory.Items.Count;

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure: false);

        // Assert
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        Assert.AreSame(treasure, monster.Treasure);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsTrue(
            monster.Room!.Monsters.Contains(monster));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(monster));

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    [TestMethod]
    public void LootMonster_RewardOnly_FullInventory_StillCollectsRewards()
    {
        // Arrange
        var player = CreatePlayer();

        player.Inventory.Capacity = 1M;

        var existingWeapon = new Weapon
        {
            Name = "Existing Sword",
            Weight = 1M,
            Value = 10M
        };

        player.Inventory.AddItem(existingWeapon);

        var treasure = new Weapon
        {
            Name = "Boss Sword",
            Weight = 5M,
            Value = 100M
        };

        var boss = new BossMonster
        {
            Name = "Fire Boss",
            Level = 10,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = treasure
        };

        var session = CreateSession(player, boss);

        var ingredient = new Ingredient
        {
            Id = 31,
            Name = "Fire Core",
            ComponentType = ComponentType.Core
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Boss))
            .Returns([CreateDrop(ingredient, 100M)]);

        var originalGold = player.Inventory.Gold;

        var expectedReward = boss.CalculateGoldReward(
            session.CurrentFloor.IsBossOnlyFloor);

        Assert.AreEqual(
            player.Inventory.Capacity,
            player.Inventory.GetCarryingWeight());

        // Act
        _service.LootMonster(
            session,
            boss,
            collectTreasure: false);

        // Assert - gold was awarded.
        Assert.AreEqual(
            originalGold + expectedReward,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);

        // Ingredients were awarded.
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);
        Assert.IsTrue(boss.IngredientsLooted);

        // Physical inventory remains unchanged.
        Assert.AreEqual(1, player.Inventory.Items.Count);

        Assert.AreSame(
            existingWeapon,
            player.Inventory.Items.Single());

        Assert.AreEqual(
            1M,
            player.Inventory.GetCarryingWeight());

        // Treasure remains available.
        Assert.AreSame(treasure, boss.Treasure);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.IsTrue(
            boss.Room!.Monsters.Contains(boss));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(boss));
    }

    [DataTestMethod]
    [DataRow(ConsumableType.Health)]
    [DataRow(ConsumableType.Resource)]
    [DataRow(ConsumableType.Durability)]
    public void LootMonster_RewardOnly_FullConsumableInventory_StillCollectsRewards(
        ConsumableType consumableType)
    {
        // Arrange
        var player = CreatePlayer();

        player.Inventory.Capacity = 30M;

        for (int i = 1; i <= 3; i++)
        {
            var consumable = new Consumable
            {
                Name = $"Existing Consumable {i}",
                ConsumableType = consumableType,
                RequiredLevel = 1,
                Durability = 3,
                Power = 5,
                Value = 10M
            };

            player.Inventory.AddItem(consumable);
        }

        var monster = CreateElementalMonster();

        var treasure = new Consumable
        {
            Name = "Treasure Consumable",
            ConsumableType = consumableType,
            RequiredLevel = 1,
            Durability = 3,
            Power = 10,
            Value = 20M
        };

        monster.Treasure = treasure;

        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 32,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100M)]);

        Assert.AreEqual(
            3,
            player.Inventory.Items
                .OfType<Consumable>()
                .Count(c => c.ConsumableType == consumableType));

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure: false);

        // Assert - ingredient collected successfully.
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        // No additional consumable was inserted.
        Assert.AreEqual(
            3,
            player.Inventory.Items
                .OfType<Consumable>()
                .Count(c => c.ConsumableType == consumableType));

        Assert.IsFalse(
            player.Inventory.Items.Contains(treasure));

        Assert.AreSame(treasure, monster.Treasure);

        // Monster remains available for manual collection.
        Assert.IsTrue(
            monster.Room!.Monsters.Contains(monster));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(monster));
    }

    [DataTestMethod]
    [DataRow(2)]
    [DataRow(5)]
    [DataRow(10)]
    public void LootMonster_RewardOnly_RepeatedCalls_DoNotDuplicateRewards(
        int attemptCount)
    {
        // Arrange
        var player = CreatePlayer();

        var treasure = new Valuable
        {
            Name = "Boss Ruby",
            Value = 100M,
            Weight = 1M
        };

        var boss = new BossMonster
        {
            Name = "Fire Boss",
            Level = 10,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = treasure
        };

        var session = CreateSession(player, boss);

        var ingredient = new Ingredient
        {
            Id = 33,
            Name = "Fire Core",
            ComponentType = ComponentType.Core
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Boss))
            .Returns([CreateDrop(ingredient, 100M)]);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        var expectedReward = boss.CalculateGoldReward(
            session.CurrentFloor.IsBossOnlyFloor);

        // Act
        for (int i = 0; i < attemptCount; i++)
        {
            _service.LootMonster(
                session,
                boss,
                collectTreasure: false);

            // Rewards must remain unchanged after the first call.
            Assert.AreEqual(
                originalGold + expectedReward,
                player.Inventory.Gold);

            var inventoryIngredient = player.Inventory.Ingredients
                .Single(x => x.IngredientId == ingredient.Id);

            Assert.AreEqual(1, inventoryIngredient.Quantity);

            Assert.AreEqual(
                originalItemCount,
                player.Inventory.Items.Count);

            Assert.AreSame(treasure, boss.Treasure);
        }

        // Assert
        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreEqual(1, player.Inventory.Ingredients.Count);

        Assert.IsTrue(
            boss.Room!.Monsters.Contains(boss));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(boss));

        // Ingredients must only be generated once.
        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Boss),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    [TestMethod]
    public void LootMonster_RewardOnly_FollowedByManualLoot_CollectsTreasureWithoutDuplicateRewards()
    {
        // Arrange
        var player = CreatePlayer();
        player.Inventory.Capacity = 100M;

        var treasure = new Weapon
        {
            Name = "Boss Sword",
            Weight = 5M,
            Value = 100M,
            DamageType = DamageType.Martial,
            Durability = 8,
            RequiredLevel = 10
        };

        var boss = new BossMonster
        {
            Name = "Fire Boss",
            Level = 10,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = treasure
        };

        var session = CreateSession(player, boss);
        var room = boss.Room!;

        var ingredient = new Ingredient
        {
            Id = 34,
            Name = "Fire Core",
            ComponentType = ComponentType.Core
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Boss))
            .Returns([CreateDrop(ingredient, 100M)]);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        var expectedReward = boss.CalculateGoldReward(
            session.CurrentFloor.IsBossOnlyFloor);

        // First attempt - collect only outstanding rewards.
        _service.LootMonster(
            session,
            boss,
            collectTreasure: false);

        Assert.AreEqual(
            originalGold + expectedReward,
            player.Inventory.Gold);

        Assert.AreEqual(
            1,
            player.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredient.Id)
                .Quantity);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);
        Assert.IsTrue(room.Monsters.Contains(boss));

        // Act - manually collect the remaining treasure.
        _service.LootMonster(session, boss);

        // Assert - treasure was collected exactly once.
        Assert.AreEqual(
            originalItemCount + 1,
            player.Inventory.Items.Count);

        Assert.AreSame(
            treasure,
            player.Inventory.Items.Single(i => ReferenceEquals(i, treasure)));

        Assert.IsNull(boss.Treasure);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsTrue(boss.TreasureLooted);

        // Gold and ingredients were not awarded again.
        Assert.AreEqual(
            originalGold + expectedReward,
            player.Inventory.Gold);

        Assert.AreEqual(
            1,
            player.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredient.Id)
                .Quantity);

        // All loot has now been collected.
        Assert.IsFalse(room.Monsters.Contains(boss));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(boss));

        // The DAO and random provider were only used once.
        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Boss),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LootMonster_RewardOnly_AlreadyFullyLooted_RemovesMonster(
        bool isBoss)
    {
        // Arrange
        var player = CreatePlayer();

        Monster monster = isBoss
            ? new BossMonster
            {
                Name = "Looted Boss",
                Level = 10,
                GoldLooted = true
            }
            : CreateMonster();

        monster.CurrentHealth = 0;
        monster.AttackElement = ElementType.Fire;
        monster.Treasure = null;

        monster.IngredientsLooted = true;
        monster.TreasureLooted = true;

        var session = CreateSession(player, monster);
        var room = monster.Room!;

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;
        var originalIngredientCount =
            player.Inventory.Ingredients.Count;

        _randomProvider.Invocations.Clear();

        Assert.IsTrue(room.Monsters.Contains(monster));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(monster));

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure: false);

        // Assert - no duplicate rewards.
        Assert.AreEqual(
            originalGold,
            player.Inventory.Gold);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        if (monster is BossMonster boss)
        {
            Assert.IsTrue(boss.GoldLooted);
        }

        // Stale monster references are removed.
        Assert.IsFalse(room.Monsters.Contains(monster));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(monster));

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(5, false)]
    [DataRow(10, false)]
    [DataRow(15, false)]
    [DataRow(20, false)]
    [DataRow(40, false)]
    [DataRow(57, false)]
    [DataRow(58, true)]
    [DataRow(60, true)]
    public void LootMonster_IngredientDropChance_AccountsForMonsterLevel(
        int monsterLevel,
        bool expectedDrop)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();

        monster.Level = monsterLevel;
        monster.Treasure = null;

        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 40,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 20M)]);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.39);

        _randomProvider.Invocations.Clear();

        // Act
        _service.LootMonster(session, monster);

        // Assert
        Assert.AreEqual(
            expectedDrop,
            player.Inventory.Ingredients.Any(i => i.IngredientId == ingredient.Id));

        Assert.AreEqual(
            expectedDrop ? 1 : 0,
            player.Inventory.Ingredients.Count);

        if (expectedDrop)
        {
            Assert.AreEqual(
                1,
                player.Inventory.Ingredients
                    .Single(i => i.IngredientId == ingredient.Id)
                    .Quantity);
        }

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsFalse(
            monster.Room!.Monsters.Contains(monster));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(monster));

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(15, 3, 0.16)]
    [DataRow(40, 30, 0.50)]
    [DataRow(65, 30, 0.75)]
    public void LootMonster_IngredientRollAtExactThreshold_DoesNotAwardIngredient(int baseDropRate, int monsterLevel, double randomRoll)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();

        monster.Level = monsterLevel;
        monster.Treasure = null;

        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 41,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, baseDropRate)]);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(randomRoll);

        _randomProvider.Invocations.Clear();

        // Act
        _service.LootMonster(session, monster);

        // Assert
        Assert.AreEqual(
            0,
            player.Inventory.Ingredients.Count);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsFalse(
            monster.Room!.Monsters.Contains(monster));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(monster));

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(99, 5)]
    [DataRow(100, 5)]
    [DataRow(95, 15)]
    [DataRow(80, 60)]
    [DataRow(25, 225)]
    [DataRow(100, int.MaxValue)]
    public void LootMonster_IngredientDropChanceAboveOneHundred_ClampsToMaximum(
        int baseDropRate,
        int monsterLevel)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();

        monster.Level = monsterLevel;
        monster.Treasure = null;

        var session = CreateSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 42,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, baseDropRate)]);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(Math.BitDecrement(1.0));

        _randomProvider.Invocations.Clear();

        // Act
        _service.LootMonster(session, monster);

        // Assert
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);

        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(monster));

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(-100, 5, "baseDropRate")]
    [DataRow(-20, 5, "baseDropRate")]
    [DataRow(-11, 5, "baseDropRate")]
    [DataRow(-10, 5, "baseDropRate")]
    [DataRow(101, 5, "baseDropRate")]
    [DataRow(0, 0, "monsterLevel")]
    [DataRow(25, -1, "monsterLevel")]
    public void LootMonster_InvalidDropRateOrMonsterLevel_RejectsWithoutCollectingLoot(int baseDropRate, int monsterLevel, string parameter)
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        monster.Level = monsterLevel;
        var treasure = monster.Treasure;
        var session = CreateSession(player, monster);
        var ingredient = new Ingredient { Id = 43, Name = "Fire Essence", ComponentType = ComponentType.Essence };
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, baseDropRate)]);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.LootMonster(session, monster));

        Assert.AreEqual(parameter, exception.ParamName);
        Assert.AreEqual(0, player.Inventory.Ingredients.Count);
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(treasure, monster.Treasure);
        Assert.IsTrue(monster.Room!.Monsters.Contains(monster));
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
        _randomProvider.Verify(r => r.NextDouble(), Times.Once);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_MultipleIngredientDrops_OnlyAwardsSuccessfulRolls(
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        var originalTreasure = monster.Treasure;

        var fireEssence = new Ingredient
        {
            Id = 44,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        var fireCore = new Ingredient
        {
            Id = 45,
            Name = "Fire Core",
            ComponentType = ComponentType.Core
        };

        var emberFragment = new Ingredient
        {
            Id = 46,
            Name = "Ember Fragment",
            ComponentType = ComponentType.Essence
        };

        var flameCrystal = new Ingredient
        {
            Id = 47,
            Name = "Flame Crystal",
            ComponentType = ComponentType.Core
        };

        // Base rate of 40% + level bonus of 10% = 50%.
        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([
                CreateDrop(fireEssence, 40M),
                CreateDrop(fireCore, 40M),
                CreateDrop(emberFragment, 40M),
                CreateDrop(flameCrystal, 40M)
            ]);

        _randomProvider
            .SetupSequence(r => r.NextDouble())
            .Returns(0.10)
            .Returns(0.80)
            .Returns(0.30)
            .Returns(0.90);

        _randomProvider.Invocations.Clear();

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure);

        // Assert
        Assert.AreEqual(
            2,
            player.Inventory.Ingredients.Count);

        CollectionAssert.AreEquivalent(
            new List<int>
            {
                fireEssence.Id,
                emberFragment.Id
            },
            player.Inventory.Ingredients
                .Select(i => i.IngredientId)
                .ToList());

        Assert.IsTrue(
            player.Inventory.Ingredients.All(i => i.Quantity == 1));

        Assert.IsFalse(
            player.Inventory.Ingredients.Any(i => i.IngredientId == fireCore.Id));

        Assert.IsFalse(
            player.Inventory.Ingredients.Any(i => i.IngredientId == flameCrystal.Id));

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(collectTreasure, monster.TreasureLooted);

        if (collectTreasure)
        {
            Assert.IsNull(monster.Treasure);

            Assert.IsFalse(
                session.CurrentFloor.Monsters.Contains(monster));
        }
        else
        {
            Assert.AreSame(originalTreasure, monster.Treasure);

            Assert.IsTrue(
                session.CurrentFloor.Monsters.Contains(monster));
        }

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Exactly(4));
    }

    [DataTestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(5)]
    [DataRow(10)]
    public void LootMonster_DuplicateSuccessfulDrops_AggregatesIngredientQuantity(
        int successfulDropCount)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        monster.Treasure = null;

        const int ingredientId = 48;

        var drops = Enumerable
            .Range(1, successfulDropCount)
            .Select(_ => CreateDrop(
                new Ingredient
                {
                    Id = ingredientId,
                    Name = "Fire Essence",
                    ComponentType = ComponentType.Essence
                },
                100M))
            .ToList();

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns(drops);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        _randomProvider.Invocations.Clear();

        // Act
        _service.LootMonster(session, monster);

        // Assert - only one inventory stack should exist.
        Assert.AreEqual(
            1,
            player.Inventory.Ingredients.Count);

        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredientId);

        Assert.AreEqual(
            successfulDropCount,
            inventoryIngredient.Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsFalse(
            monster.Room!.Monsters.Contains(monster));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(monster));

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Exactly(successfulDropCount));
    }

    [DataTestMethod]
    [DataRow(1, 1)]
    [DataRow(5, 1)]
    [DataRow(5, 3)]
    [DataRow(100, 5)]
    [DataRow(int.MaxValue - 1, 1)]
    [DataRow(int.MaxValue - 5, 5)]
    public void LootMonster_ExistingIngredient_IncrementsQuantity(
        int startingQuantity,
        int successfulDropCount)
    {
        // Arrange
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);

        monster.Treasure = null;

        var ingredient = new Ingredient
        {
            Id = 49,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        var unrelatedIngredient = new Ingredient
        {
            Id = 50,
            Name = "Fire Core",
            ComponentType = ComponentType.Core
        };

        player.AddIngredient(
            ingredient,
            startingQuantity);

        player.AddIngredient(
            unrelatedIngredient,
            10);

        var originalStack = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        var unrelatedStack = player.Inventory.Ingredients
            .Single(i => i.IngredientId == unrelatedIngredient.Id);

        var drops = Enumerable
            .Range(1, successfulDropCount)
            .Select(_ => CreateDrop(
                ingredient,
                100M))
            .ToList();

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns(drops);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        _randomProvider.Invocations.Clear();

        var expectedQuantity = checked(
            startingQuantity + successfulDropCount);

        // Act
        _service.LootMonster(session, monster);

        // Assert
        Assert.AreEqual(
            2,
            player.Inventory.Ingredients.Count);

        var updatedStack = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        // Existing stack should be updated, not replaced.
        Assert.AreSame(originalStack, updatedStack);

        Assert.AreEqual(
            expectedQuantity,
            updatedStack.Quantity);

        // Unrelated ingredients remain unchanged.
        var persistedUnrelatedStack = player.Inventory.Ingredients
            .Single(i => i.IngredientId == unrelatedIngredient.Id);

        Assert.AreSame(
            unrelatedStack,
            persistedUnrelatedStack);

        Assert.AreEqual(
            10,
            persistedUnrelatedStack.Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsFalse(
            monster.Room!.Monsters.Contains(monster));

        Assert.IsFalse(
            session.CurrentFloor.Monsters.Contains(monster));

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Exactly(successfulDropCount));
    }

    [TestMethod]
    public void LootMonster_MonsterInDifferentRoom_RemovesFromCorrectRoom()
    {
        // Arrange
        var player = CreatePlayer();

        var monster = CreateElementalMonster();
        monster.Treasure = null;

        var entrance = new Room(
            "Entrance",
            "The entrance room.");

        var combatRoom = new Room(
            "Combat Room",
            "The defeated monster's room.");

        monster.Room = combatRoom;
        combatRoom.Monsters.Add(monster);

        // Add an unrelated monster to the entrance.
        var entranceMonster = new Monster
        {
            Name = "Entrance Monster",
            CurrentHealth = 0,
            Room = entrance
        };

        entrance.Monsters.Add(entranceMonster);

        var floor = new Floor(
            _itemFactory.Object,
            _randomProvider.Object)
        {
            Rooms = [entrance, combatRoom],
            Monsters = [monster, entranceMonster],
            Level = 1
        };

        player.CurrentRoom = entrance;

        var session = new GameSession(
            player,
            floor,
            false);

        var ingredient = new Ingredient
        {
            Id = 70,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100M)]);

        Assert.AreNotSame(
            player.CurrentRoom,
            monster.Room);

        Assert.IsTrue(combatRoom.Monsters.Contains(monster));

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure: false);

        // Assert - rewards collected.
        Assert.AreEqual(
            1,
            player.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredient.Id)
                .Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        // Monster removed from its actual room.
        Assert.AreEqual(0, combatRoom.Monsters.Count);

        // The player's current room remains unchanged.
        Assert.AreSame(entrance, player.CurrentRoom);

        Assert.AreEqual(1, entrance.Monsters.Count);

        Assert.AreSame(
            entranceMonster,
            entrance.Monsters.Single());

        // Only the looted monster was removed from the floor.
        Assert.AreEqual(1, floor.Monsters.Count);

        Assert.AreSame(
            entranceMonster,
            floor.Monsters.Single());

        // The unrelated monster was not processed.
        Assert.IsFalse(entranceMonster.IngredientsLooted);
        Assert.IsFalse(entranceMonster.TreasureLooted);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_MonsterHasNoRoom_RemovesFromFloor(
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();

        var monster = CreateMonster();

        monster.Treasure = null;
        monster.AttackElement = null;
        monster.Room = null;

        var entrance = new Room(
            "Entrance",
            "The entrance room.");

        var unrelatedMonster = new Monster
        {
            Name = "Unrelated Monster",
            CurrentHealth = 0,
            Room = entrance
        };

        entrance.Monsters.Add(unrelatedMonster);

        var floor = new Floor(
            _itemFactory.Object,
            _randomProvider.Object)
        {
            Rooms = [entrance],
            Monsters = [monster, unrelatedMonster],
            Level = 1
        };

        player.CurrentRoom = entrance;

        var session = new GameSession(
            player,
            floor,
            false);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;

        _randomProvider.Invocations.Clear();

        Assert.IsNull(monster.Room);

        // Act
        _service.LootMonster(
            session,
            monster,
            collectTreasure);

        // Assert
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.IsNull(monster.Room);

        Assert.IsFalse(
            floor.Monsters.Contains(monster));

        // Unrelated monster remains untouched.
        Assert.AreEqual(1, floor.Monsters.Count);

        Assert.AreSame(
            unrelatedMonster,
            floor.Monsters.Single());

        Assert.AreEqual(1, entrance.Monsters.Count);

        Assert.AreSame(
            unrelatedMonster,
            entrance.Monsters.Single());

        Assert.IsFalse(unrelatedMonster.IngredientsLooted);
        Assert.IsFalse(unrelatedMonster.TreasureLooted);

        Assert.AreSame(entrance, player.CurrentRoom);

        // No unexpected rewards.
        Assert.AreEqual(
            originalGold,
            player.Inventory.Gold);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(monster.Affinity, monster.ThreatLevel), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_MultipleMonstersInRoom_OnlyRemovesLootedMonster(
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();

        var targetMonster = CreateMonster();
        targetMonster.Name = "Identical Goblin";
        targetMonster.Treasure = null;
        targetMonster.AttackElement = null;

        var defeatedMonster = CreateMonster();
        defeatedMonster.Name = "Identical Goblin";

        var livingMonster = CreateMonster();
        livingMonster.Name = "Identical Goblin";
        livingMonster.CurrentHealth = 10;

        var defeatedMonsterTreasure = defeatedMonster.Treasure;
        var livingMonsterTreasure = livingMonster.Treasure;

        var room = new Room(
            "Entrance",
            "Room containing multiple monsters.");

        targetMonster.Room = room;
        defeatedMonster.Room = room;
        livingMonster.Room = room;

        room.Monsters.Add(targetMonster);
        room.Monsters.Add(defeatedMonster);
        room.Monsters.Add(livingMonster);

        var floor = new Floor(
            _itemFactory.Object,
            _randomProvider.Object)
        {
            Rooms = [room],
            Monsters =
            [
                targetMonster,
                defeatedMonster,
                livingMonster
            ],
            Level = 1
        };

        player.CurrentRoom = room;

        var session = new GameSession(
            player,
            floor,
            false);

        Assert.AreEqual(3, room.Monsters.Count);
        Assert.AreEqual(3, floor.Monsters.Count);

        // Act
        _service.LootMonster(
            session,
            targetMonster,
            collectTreasure);

        // Assert - target loot completed.
        Assert.IsTrue(targetMonster.IngredientsLooted);
        Assert.IsTrue(targetMonster.TreasureLooted);

        Assert.IsFalse(
            room.Monsters.Any(m =>
                ReferenceEquals(m, targetMonster)));

        Assert.IsFalse(
            floor.Monsters.Any(m =>
                ReferenceEquals(m, targetMonster)));

        // Exactly two monsters remain.
        Assert.AreEqual(2, room.Monsters.Count);
        Assert.AreEqual(2, floor.Monsters.Count);

        Assert.IsTrue(
            room.Monsters.Any(m =>
                ReferenceEquals(m, defeatedMonster)));

        Assert.IsTrue(
            room.Monsters.Any(m =>
                ReferenceEquals(m, livingMonster)));

        Assert.IsTrue(
            floor.Monsters.Any(m =>
                ReferenceEquals(m, defeatedMonster)));

        Assert.IsTrue(
            floor.Monsters.Any(m =>
                ReferenceEquals(m, livingMonster)));

        // Other monsters were not modified.
        Assert.IsFalse(defeatedMonster.IngredientsLooted);
        Assert.IsFalse(defeatedMonster.TreasureLooted);

        Assert.AreSame(
            defeatedMonsterTreasure,
            defeatedMonster.Treasure);

        Assert.IsFalse(livingMonster.IngredientsLooted);
        Assert.IsFalse(livingMonster.TreasureLooted);

        Assert.AreSame(
            livingMonsterTreasure,
            livingMonster.Treasure);

        Assert.AreEqual(10, livingMonster.CurrentHealth);

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(targetMonster.Affinity, targetMonster.ThreatLevel), Times.Once);
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_IngredientLookupFails_PreservesMonsterAndTreasure(
        bool collectTreasure)
    {
        // Arrange
        var player = CreatePlayer();
        player.Inventory.Capacity = 100M;

        var monster = CreateElementalMonster();

        var session = CreateSession(player, monster);
        var room = monster.Room!;

        var treasure = monster.Treasure
                       ?? throw new InvalidOperationException(
                           "Test monster should have treasure.");

        var ingredient = new Ingredient
        {
            Id = 71,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        var expectedException = new InvalidOperationException(
            "Ingredient lookup failed.");

        _monsterDropDaoMock
            .SetupSequence(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low))
            .Throws(expectedException)
            .Returns([CreateDrop(ingredient, 100M)]);

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;
        var originalIngredientCount =
            player.Inventory.Ingredients.Count;

        _randomProvider.Invocations.Clear();

        // First attempt - DAO lookup fails.
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.LootMonster(
                    session,
                    monster,
                    collectTreasure));

        Assert.AreSame(expectedException, exception);

        // No rewards were transferred.
        Assert.AreEqual(
            originalGold,
            player.Inventory.Gold);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        // Loot remains incomplete.
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        Assert.AreSame(treasure, monster.Treasure);

        Assert.IsTrue(room.Monsters.Contains(monster));

        Assert.IsTrue(
            session.CurrentFloor.Monsters.Contains(monster));

        // No drop roll should occur if the lookup fails.
        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Never);

        // Act - retry after the DAO becomes available.
        _service.LootMonster(
            session,
            monster,
            collectTreasure);

        // Assert - ingredient collection succeeds.
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.AreEqual(
            originalIngredientCount + 1,
            player.Inventory.Ingredients.Count);

        Assert.IsTrue(monster.IngredientsLooted);

        Assert.AreEqual(
            originalGold,
            player.Inventory.Gold);

        if (collectTreasure)
        {
            Assert.IsTrue(monster.TreasureLooted);
            Assert.IsNull(monster.Treasure);

            Assert.IsTrue(
                player.Inventory.Items.Contains(treasure));

            Assert.AreEqual(
                originalItemCount + 1,
                player.Inventory.Items.Count);

            Assert.IsFalse(room.Monsters.Contains(monster));

            Assert.IsFalse(
                session.CurrentFloor.Monsters.Contains(monster));
        }
        else
        {
            Assert.IsFalse(monster.TreasureLooted);

            Assert.AreSame(treasure, monster.Treasure);

            Assert.AreEqual(
                originalItemCount,
                player.Inventory.Items.Count);

            Assert.IsTrue(room.Monsters.Contains(monster));

            Assert.IsTrue(
                session.CurrentFloor.Monsters.Contains(monster));
        }

        // One failed lookup followed by one successful lookup.
        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Exactly(2));

        // Only the successful lookup generated a roll.
        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);

        // Additional requests must not duplicate rewards.
        _service.LootMonster(
            session,
            monster,
            collectTreasure);

        Assert.AreEqual(1, inventoryIngredient.Quantity);

        Assert.AreEqual(
            originalItemCount + (collectTreasure ? 1 : 0),
            player.Inventory.Items.Count);

        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Exactly(2));

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void LootMonster_FailedIngredientRoll_RepeatedLootDoesNotReroll(
        bool firstCollectTreasure,
        bool subsequentCollectTreasure)
    {
        // Arrange
        var player = CreatePlayer();
        player.Inventory.Capacity = 100M;

        var monster = CreateElementalMonster();

        var session = CreateSession(player, monster);
        var room = monster.Room!;

        var treasure = monster.Treasure
                       ?? throw new InvalidOperationException(
                           "Test monster should have treasure.");

        var ingredient = new Ingredient
        {
            Id = 72,
            Name = "Fire Essence",
            ComponentType = ComponentType.Essence
        };

        // Base rate 25% + level bonus 10% = 35%.
        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 25M)]);

        // The first roll fails.
        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.90);

        _randomProvider.Invocations.Clear();

        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;
        var originalIngredientCount =
            player.Inventory.Ingredients.Count;

        // First loot attempt.
        _service.LootMonster(
            session,
            monster,
            firstCollectTreasure);

        // Failed rolls still complete ingredient processing.
        Assert.IsTrue(monster.IngredientsLooted);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        Assert.IsFalse(
            player.Inventory.Ingredients.Any(i => i.IngredientId == ingredient.Id));

        Assert.AreEqual(
            firstCollectTreasure,
            monster.TreasureLooted);

        // Any additional roll would now succeed.
        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        // Act - repeatedly attempt to collect the same monster.
        for (int i = 0; i < 10; i++)
        {
            _service.LootMonster(
                session,
                monster,
                subsequentCollectTreasure);
        }

        // Assert - no ingredient was ever awarded.
        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        Assert.IsFalse(
            player.Inventory.Ingredients.Any(i => i.IngredientId == ingredient.Id));

        Assert.IsTrue(monster.IngredientsLooted);

        Assert.AreEqual(
            originalGold,
            player.Inventory.Gold);

        // Treasure is collected if either mode requested it.
        var expectedTreasureLooted =
            firstCollectTreasure ||
            subsequentCollectTreasure;

        Assert.AreEqual(
            expectedTreasureLooted,
            monster.TreasureLooted);

        if (expectedTreasureLooted)
        {
            Assert.IsNull(monster.Treasure);

            Assert.AreEqual(
                originalItemCount + 1,
                player.Inventory.Items.Count);

            Assert.AreEqual(
                1,
                player.Inventory.Items.Count(i =>
                    ReferenceEquals(i, treasure)));

            Assert.IsFalse(room.Monsters.Contains(monster));

            Assert.IsFalse(
                session.CurrentFloor.Monsters.Contains(monster));
        }
        else
        {
            Assert.AreSame(treasure, monster.Treasure);

            Assert.AreEqual(
                originalItemCount,
                player.Inventory.Items.Count);

            Assert.IsTrue(room.Monsters.Contains(monster));

            Assert.IsTrue(
                session.CurrentFloor.Monsters.Contains(monster));
        }

        // Exactly one ingredient lookup and one random roll.
        _monsterDropDaoMock.Verify(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Low),
            Times.Once);

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);
    }

    // ---------- Additional loot transaction regression tests ----------

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new LootService(_monsterDropDaoMock.Object, _randomProvider.Object, null!));
        Assert.AreEqual("logger", exception.ParamName);
    }

    [DataTestMethod]
    [DataRow(-0.01)]
    [DataRow(1.0)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void LootMonster_InvalidRandomRoll_PreservesIngredientAndTreasureState(double roll)
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);
        var treasure = monster.Treasure;
        var ingredient = new Ingredient { Id = 50, Name = "Fire Essence", ComponentType = ComponentType.Essence };
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100M)]);
        _randomProvider.Setup(r => r.NextDouble()).Returns(roll);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.LootMonster(session, monster));

        Assert.AreEqual("roll", exception.ParamName);
        Assert.AreEqual(0, player.Inventory.Ingredients.Count);
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(treasure, monster.Treasure);
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
        Assert.IsTrue(monster.Room!.Monsters.Contains(monster));
    }

    [TestMethod]
    public void LootMonster_InvalidLaterDropTemplate_DoesNotCommitEarlierSuccessfulRoll()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);
        var first = new Ingredient { Id = 50, Name = "First Essence", ComponentType = ComponentType.Essence };
        var second = new Ingredient { Id = 51, Name = "Second Essence", ComponentType = ComponentType.Essence };
        player.AddIngredient(first, 4);
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(first, 100M), CreateDrop(second, -1M)]);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.LootMonster(session, monster));

        Assert.AreEqual("baseDropRate", exception.ParamName);
        Assert.AreEqual(4, player.Inventory.Ingredients.Single().Quantity);
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
    }

    [TestMethod]
    public void LootMonster_DuplicateMonsterReferences_RemovesEveryReferenceToTargetOnly()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateSession(player, monster);
        var room = monster.Room!;
        var other = CreateMonster();
        other.Name = monster.Name;
        other.Id = monster.Id;
        other.Room = room;
        room.Monsters.Add(monster);
        room.Monsters.Add(other);
        session.CurrentFloor.Monsters.Add(monster);
        session.CurrentFloor.Monsters.Add(other);

        _service.LootMonster(session, monster);

        Assert.AreSame(other, room.Monsters.Single());
        Assert.AreSame(other, session.CurrentFloor.Monsters.Single());
        Assert.IsFalse(other.IngredientsLooted);
        Assert.IsFalse(other.TreasureLooted);
    }

    [TestMethod]
    public void LootMonster_AlreadyLootedIngredientsWithPendingTreasure_DoesNotQueryOrRollAgain()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        monster.IngredientsLooted = true;
        var treasure = monster.Treasure!;
        var session = CreateSession(player, monster);

        _service.LootMonster(session, monster);

        Assert.IsTrue(player.Inventory.Items.Contains(treasure));
        Assert.IsTrue(monster.TreasureLooted);
        Assert.IsFalse(session.CurrentFloor.Monsters.Contains(monster));
        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.Verify(r => r.NextDouble(), Times.Never);
    }

    [TestMethod]
    public void LootMonster_PendingBossGoldWithOtherRewardsComplete_AwardsGoldAndRemovesMonster()
    {
        var player = CreatePlayer();
        var boss = new BossMonster
        {
            Name = "Boss", Level = 10, ThreatLevel = ThreatLevel.Boss, CurrentHealth = 0,
            IngredientsLooted = true, TreasureLooted = true, GoldLooted = false
        };
        var session = CreateSession(player, boss);
        player.Inventory.Gold = 20M;

        _service.LootMonster(session, boss);

        Assert.AreEqual(170M, player.Inventory.Gold);
        Assert.IsTrue(boss.GoldLooted);
        Assert.IsFalse(session.CurrentFloor.Monsters.Contains(boss));
        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.Verify(r => r.NextDouble(), Times.Never);
    }

    [TestMethod]
    public void LootMonster_ZeroBaseRateAtPositiveLevel_AllowsLevelBonus()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        monster.Level = 3;
        var session = CreateSession(player, monster);
        var ingredient = new Ingredient { Id = 50, Name = "Fire Essence", ComponentType = ComponentType.Essence };
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 0M)]);
        _randomProvider.Setup(r => r.NextDouble()).Returns(0.005);

        _service.LootMonster(session, monster);

        Assert.AreEqual(1, player.Inventory.Ingredients.Single().Quantity);
        Assert.IsTrue(monster.IngredientsLooted);
    }
}