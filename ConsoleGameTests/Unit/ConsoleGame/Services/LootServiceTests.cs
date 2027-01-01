using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class LootServiceTests
{
    // The service being tested.
    private readonly Mock<IMonsterDropDao> _monsterDropDaoMock = new();
    private readonly Mock<IItemFactory> _itemFactory = new();
    private readonly Mock<IRandomProvider> _randomProvider = new();
    private readonly Mock<ILogger<LootService>> _loggerMock = new();
    private Merchant _merchant = null!;

    private LootService _service = null!;

    [TestInitialize]
    public void SetUp()
    {
        _monsterDropDaoMock.Reset();
        _itemFactory.Reset();
        _randomProvider.Reset();
        _loggerMock.Reset();
        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(It.IsAny<ElementType>(), It.IsAny<ThreatLevel>()))
            .Returns(() => new List<MonsterDrop>());

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        _merchant = new Merchant(_itemFactory.Object);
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

        var floor = new Floor(_randomProvider.Object, _merchant)
        {
            Rooms = [room],
            Monsters = [monster],
            Level = 1,
            IsBossOnlyFloor = bossOnlyFloor
        };

        player.CurrentRoom = room;

        return new GameSession(player, floor, false);
    }

    private GameSession CreateAdventureSession(Player player, Monster monster)
        => CreateSession(player, monster);

    private DungeonSession CreateDungeonSession(Player player, Monster monster, int dungeonLevel = 10)
    {
        var entrance = new Room("Entrance", "The dungeon entrance.");
        var combatRoom = new Room("Combat Room", "Room containing defeated monsters.");

        entrance.North = combatRoom;
        combatRoom.South = entrance;

        monster.Room = combatRoom;
        combatRoom.Monsters.Add(monster);

        var dungeon = new Dungeon(_randomProvider.Object);

        dungeon.SetParameters(dungeonLevel, DungeonSize.Small,
            DungeonBalance.Balanced, MythosType.Olympian);

        dungeon.Rooms = [entrance, combatRoom];
        dungeon.Monsters = [monster];
        dungeon.Merchant = _merchant;

        player.CurrentRoom = combatRoom;

        return new DungeonSession(player, dungeon);
    }

    private static void AssertDungeonMonsterPresent(DungeonSession session, Monster monster)
    {
        Assert.IsTrue(monster.Room!.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsTrue(session.Dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private static void AssertDungeonMonsterRemoved(DungeonSession session, Monster monster)
    {
        Assert.IsFalse(monster.Room!.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(session.Dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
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
    [DataRow(true, 0.2667)]
    [DataRow(false, 0.2667)]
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
    public void LootMonster_WhenMonsterHasNoAttackElement_UsesAffinityAndThreat(ElementType affinity,
        ThreatLevel threat)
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
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low),
            Times.Once);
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
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.LootMonster((GameSession)null!, monster, collectTreasure));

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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(boss.Affinity, boss.ThreatLevel),
            Times.Once);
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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(boss.Affinity, boss.ThreatLevel),
            Times.Once);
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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(boss.Affinity, boss.ThreatLevel),
            Times.Once);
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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(monster.Affinity, monster.ThreatLevel),
            Times.Once);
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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(monster.Affinity, monster.ThreatLevel),
            Times.Once);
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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(monster.Affinity, monster.ThreatLevel),
            Times.Once);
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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(boss.Affinity, boss.ThreatLevel),
            Times.Once);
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
    public void LootMonster_IngredientRollAtExactThreshold_DoesNotAwardIngredient(int baseDropRate, int monsterLevel,
        double randomRoll)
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
    public void LootMonster_InvalidDropRateOrMonsterLevel_RejectsWithoutCollectingLoot(int baseDropRate,
        int monsterLevel, string parameter)
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        monster.Level = monsterLevel;
        var treasure = monster.Treasure;
        var session = CreateSession(player, monster);
        var ingredient = new Ingredient { Id = 43, Name = "Fire Essence", ComponentType = ComponentType.Essence };
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, baseDropRate)]);

        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.LootMonster(session, monster));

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

        // Base rate of 40% + level bonus of 5 / 3.0 = approximately 41.67%.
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

        var floor = new Floor(_randomProvider.Object, _merchant)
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

        var floor = new Floor(_randomProvider.Object, _merchant)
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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(monster.Affinity, monster.ThreatLevel),
            Times.Once);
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

        var floor = new Floor(_randomProvider.Object, _merchant)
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

        _monsterDropDaoMock.Verify(
            d => d.GetDropsByElementTypeAndThreatLevel(targetMonster.Affinity, targetMonster.ThreatLevel), Times.Once);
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

        // Base rate of 25% + level bonus of 5 / 3.0 = approximately 26.67%.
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
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new LootService(_monsterDropDaoMock.Object, _randomProvider.Object, null!));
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

        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.LootMonster(session, monster));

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

        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.LootMonster(session, monster));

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

    #region Dungeon loot collection

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_NullDungeonSession_ThrowsArgumentNullException(bool collectTreasure)
    {
        var monster = CreateElementalMonster();
        var treasure = monster.Treasure;

        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.LootMonster((DungeonSession)null!, monster, collectTreasure));

        Assert.AreEqual("session", exception.ParamName);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(treasure, monster.Treasure);

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_DungeonNullMonster_ThrowsArgumentNullException(bool collectTreasure)
    {
        var player = CreatePlayer();
        var existingMonster = CreateMonster();
        var session = CreateDungeonSession(player, existingMonster);

        var originalGold = player.Inventory.Gold;
        var originalItems = player.Inventory.Items.ToArray();
        var originalIngredients = player.Inventory.Ingredients.ToArray();

        _randomProvider.Invocations.Clear();

        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.LootMonster(session, null!, collectTreasure));

        Assert.AreEqual("monster", exception.ParamName);

        Assert.AreEqual(originalGold, player.Inventory.Gold);
        CollectionAssert.AreEqual(originalItems, player.Inventory.Items.ToArray());
        CollectionAssert.AreEqual(originalIngredients, player.Inventory.Ingredients.ToArray());

        AssertDungeonMonsterPresent(session, existingMonster);

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void LootMonster_DungeonLivingMonster_RejectsWithoutAwardingRewards(
        bool isBoss, bool collectTreasure)
    {
        var player = CreatePlayer();

        Monster monster = isBoss ? new BossMonster() : CreateMonster();

        monster.Name = "Living Dungeon Monster";
        monster.CurrentHealth = 50;
        monster.Level = 10;

        var session = CreateDungeonSession(player, monster);

        var treasure = monster.Treasure;
        var originalGold = player.Inventory.Gold;
        var originalItemCount = player.Inventory.Items.Count;
        var originalIngredientCount = player.Inventory.Ingredients.Count;

        _randomProvider.Invocations.Clear();

        Assert.ThrowsException<TreasureException>(() =>
            _service.LootMonster(session, monster, collectTreasure));

        Assert.AreEqual(50, monster.CurrentHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalItemCount, player.Inventory.Items.Count);
        Assert.AreEqual(originalIngredientCount, player.Inventory.Ingredients.Count);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(treasure, monster.Treasure);

        if (monster is BossMonster boss)
            Assert.IsFalse(boss.GoldLooted);

        AssertDungeonMonsterPresent(session, monster);

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_DungeonWithTreasure_TransfersItemAndRemovesMonster()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        var session = CreateDungeonSession(player, monster);

        var treasure = monster.Treasure!;

        _service.LootMonster(session, monster);

        Assert.IsTrue(player.Inventory.Items.Any(i => ReferenceEquals(i, treasure)));
        Assert.IsNull(monster.Treasure);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        AssertDungeonMonsterRemoved(session, monster);

        Assert.AreEqual(0, session.Dungeon.Monsters.Count);
        Assert.AreEqual(0, monster.Room!.Monsters.Count);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_DungeonWithoutTreasure_AwardsIngredientsAndRemovesMonster(bool collectTreasure)
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();

        monster.Treasure = null;

        var session = CreateDungeonSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 101,
            Name = "Dungeon Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100M)]);

        _service.LootMonster(session, monster, collectTreasure);

        Assert.AreEqual(1, player.Inventory.Ingredients.Single(i =>
            i.IngredientId == ingredient.Id).Quantity);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        AssertDungeonMonsterRemoved(session, monster);

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
            ElementType.Fire, ThreatLevel.Low), Times.Once);
    }

    [TestMethod]
    [DataRow(true, 0.10, true)]
    [DataRow(true, 0.90, false)]
    [DataRow(false, 0.10, true)]
    [DataRow(false, 0.90, false)]
    public void LootMonster_DungeonIngredientRoll_UsesSharedDropRules(
        bool collectTreasure, double roll, bool expectedDrop)
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateDungeonSession(player, monster);

        var treasure = monster.Treasure;

        var ingredient = new Ingredient
        {
            Id = 102,
            Name = "Dungeon Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 25M)]);

        _randomProvider.Setup(r => r.NextDouble()).Returns(roll);
        _randomProvider.Invocations.Clear();

        _service.LootMonster(session, monster, collectTreasure);

        Assert.AreEqual(expectedDrop ? 1 : 0, player.Inventory.Ingredients.Count);

        if (expectedDrop)
        {
            Assert.AreEqual(1, player.Inventory.Ingredients.Single(i =>
                i.IngredientId == ingredient.Id).Quantity);
        }

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(collectTreasure, monster.TreasureLooted);

        if (collectTreasure)
        {
            Assert.IsNull(monster.Treasure);
            AssertDungeonMonsterRemoved(session, monster);
        }
        else
        {
            Assert.AreSame(treasure, monster.Treasure);
            AssertDungeonMonsterPresent(session, monster);
        }

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
            ElementType.Fire, ThreatLevel.Low), Times.Once);

        _randomProvider.Verify(r => r.NextDouble(), Times.Once);
    }

    [TestMethod]
    public void LootMonster_DungeonTreasureCollectionFailureThenRetry_DoesNotDuplicateIngredients()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateDungeonSession(player, monster);

        var treasure = monster.Treasure!;

        var ingredient = new Ingredient
        {
            Id = 103,
            Name = "Dungeon Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 100M)]);

        player.Inventory.Capacity = 1M;

        _randomProvider.Invocations.Clear();

        // First attempt: ingredients succeed, treasure fails.
        Assert.ThrowsException<TreasureException>(() =>
            _service.LootMonster(session, monster));

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(treasure, monster.Treasure);

        Assert.AreEqual(1, player.Inventory.Ingredients.Single().Quantity);

        AssertDungeonMonsterPresent(session, monster);

        // Retry after freeing inventory space.
        player.Inventory.Capacity = 100M;

        _service.LootMonster(session, monster);

        Assert.AreEqual(1, player.Inventory.Ingredients.Single().Quantity);

        Assert.AreEqual(1, player.Inventory.Items.Count(i =>
            ReferenceEquals(i, treasure)));

        Assert.IsNull(monster.Treasure);
        Assert.IsTrue(monster.TreasureLooted);

        AssertDungeonMonsterRemoved(session, monster);

        // Subsequent calls remain harmless.
        _service.LootMonster(session, monster);

        Assert.AreEqual(1, player.Inventory.Ingredients.Single().Quantity);
        Assert.AreEqual(1, player.Inventory.Items.Count(i =>
            ReferenceEquals(i, treasure)));

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
            ElementType.Fire, ThreatLevel.Low), Times.Once);

        _randomProvider.Verify(r => r.NextDouble(), Times.Once);
    }

    [TestMethod]
    public void LootMonster_DungeonFailedIngredientRoll_DoesNotRerollDuringLaterExamination()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateDungeonSession(player, monster);

        var ingredient = new Ingredient
        {
            Id = 104,
            Name = "Dungeon Fire Essence",
            ComponentType = ComponentType.Essence
        };

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Returns([CreateDrop(ingredient, 25M)]);

        _randomProvider.Setup(r => r.NextDouble()).Returns(0.90);
        _randomProvider.Invocations.Clear();

        _service.LootMonster(session, monster, collectTreasure: false);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreEqual(0, player.Inventory.Ingredients.Count);

        // A second roll would succeed, but must never happen.
        _randomProvider.Setup(r => r.NextDouble()).Returns(0.0);

        _service.LootMonster(session, monster);

        Assert.AreEqual(0, player.Inventory.Ingredients.Count);
        Assert.IsTrue(monster.TreasureLooted);

        AssertDungeonMonsterRemoved(session, monster);

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
            ElementType.Fire, ThreatLevel.Low), Times.Once);

        _randomProvider.Verify(r => r.NextDouble(), Times.Once);
    }

    [TestMethod]
    [DataRow(10, 150)]
    [DataRow(15, 300)]
    [DataRow(20, 500)]
    [DataRow(25, 750)]
    [DataRow(50, 2750)]
    public void LootMonster_DungeonBoss_AwardsStandardGoldWithoutBossOnlyFloorBonus(
        int bossLevel, int expectedReward)
    {
        var player = CreatePlayer();
        player.Inventory.Gold = 100.75M;

        var boss = new BossMonster
        {
            Name = "Dungeon Boss",
            Level = bossLevel,
            ThreatLevel = ThreatLevel.Boss,
            CurrentHealth = 0,
            Treasure = null
        };

        var session = CreateDungeonSession(player, boss);
        var originalGold = player.Inventory.Gold;

        _service.LootMonster(session, boss);

        Assert.AreEqual(originalGold + expectedReward, player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsTrue(boss.TreasureLooted);

        AssertDungeonMonsterRemoved(session, boss);

        // Repeated calls must not award gold again.
        _service.LootMonster(session, boss);

        Assert.AreEqual(originalGold + expectedReward, player.Inventory.Gold);

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
            boss.Affinity, boss.ThreatLevel), Times.Once);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LootMonster_DungeonRegularOrElite_DoesNotAwardGold(bool isElite)
    {
        var player = CreatePlayer();
        player.Inventory.Gold = 123.45M;

        Monster monster = isElite ? new EliteMonster() : new Monster();

        monster.Name = "Dungeon Monster";
        monster.Level = 10;
        monster.CurrentHealth = 0;
        monster.ThreatLevel = isElite ? ThreatLevel.Elite : ThreatLevel.Low;
        monster.Treasure = null;

        var session = CreateDungeonSession(player, monster);

        _service.LootMonster(session, monster);

        Assert.AreEqual(123.45M, player.Inventory.Gold);
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        AssertDungeonMonsterRemoved(session, monster);
    }

    [TestMethod]
    public void LootMonster_DungeonBossRewardOnlyThenManualCollection_DoesNotDuplicateRewards()
    {
        var player = CreatePlayer();

        var treasure = new Weapon
        {
            Name = "Dungeon Boss Sword",
            Weight = 5M,
            Value = 100M,
            DamageType = DamageType.Martial
        };

        var boss = new BossMonster
        {
            Name = "Dungeon Fire Boss",
            Level = 10,
            ThreatLevel = ThreatLevel.Boss,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            Treasure = treasure
        };

        var session = CreateDungeonSession(player, boss);

        var ingredient = new Ingredient
        {
            Id = 105,
            Name = "Dungeon Fire Core",
            ComponentType = ComponentType.Core
        };

        var drop = CreateDrop(ingredient, 100M);
        drop.ThreatLevel = ThreatLevel.Boss;

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Boss))
            .Returns([drop]);

        var originalGold = player.Inventory.Gold;

        _randomProvider.Invocations.Clear();

        // Collect mandatory rewards without physical treasure.
        _service.LootMonster(session, boss, collectTreasure: false);

        Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
        Assert.AreEqual(1, player.Inventory.Ingredients.Single().Quantity);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);
        AssertDungeonMonsterPresent(session, boss);

        // Manually collect outstanding treasure.
        _service.LootMonster(session, boss);

        Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
        Assert.AreEqual(1, player.Inventory.Ingredients.Single().Quantity);

        Assert.AreSame(treasure, player.Inventory.Items.Single());
        Assert.IsNull(boss.Treasure);
        Assert.IsTrue(boss.TreasureLooted);

        AssertDungeonMonsterRemoved(session, boss);

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
            ElementType.Fire, ThreatLevel.Boss), Times.Once);

        _randomProvider.Verify(r => r.NextDouble(), Times.Once);
    }

    [TestMethod]
    public void LootMonster_DungeonBossGoldOverflow_PreservesOutstandingRewards()
    {
        var player = CreatePlayer();
        player.Inventory.Gold = decimal.MaxValue;

        var boss = new BossMonster
        {
            Name = "Dungeon Boss",
            Level = 10,
            CurrentHealth = 0,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = CreateMonster().Treasure
        };

        var session = CreateDungeonSession(player, boss);
        var treasure = boss.Treasure;

        _randomProvider.Invocations.Clear();

        Assert.ThrowsException<OverflowException>(() =>
            _service.LootMonster(session, boss));

        Assert.AreEqual(decimal.MaxValue, player.Inventory.Gold);

        Assert.IsFalse(boss.GoldLooted);
        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);

        AssertDungeonMonsterPresent(session, boss);

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_DungeonMonsterInDifferentRoom_RemovesFromActualMonsterRoom()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();

        monster.Treasure = null;

        var session = CreateDungeonSession(player, monster);
        var combatRoom = monster.Room!;
        var entrance = session.Dungeon.GetEntrance();

        player.CurrentRoom = entrance;

        var unrelated = CreateMonster();
        unrelated.Room = entrance;

        entrance.Monsters.Add(unrelated);
        session.Dungeon.Monsters.Add(unrelated);

        // This supports collecting remaining rewards at dungeon completion.
        _service.LootMonster(session, monster, collectTreasure: false);

        AssertDungeonMonsterRemoved(session, monster);
        AssertDungeonMonsterPresent(session, unrelated);

        Assert.AreEqual(0, combatRoom.Monsters.Count);
        Assert.AreSame(unrelated, entrance.Monsters.Single());
        Assert.AreSame(unrelated, session.Dungeon.Monsters.Single());

        Assert.AreSame(entrance, player.CurrentRoom);

        Assert.IsFalse(unrelated.IngredientsLooted);
        Assert.IsFalse(unrelated.TreasureLooted);
    }

    [TestMethod]
    public void LootMonster_DungeonMonsterWithoutRoom_RemovesFromDungeonCollection()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        monster.Treasure = null;

        var session = CreateDungeonSession(player, monster);

        monster.Room!.Monsters.Clear();
        monster.Room = null;

        _service.LootMonster(session, monster);

        Assert.IsNull(monster.Room);
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        Assert.AreEqual(0, session.Dungeon.Monsters.Count);
    }

    [TestMethod]
    public void LootMonster_DungeonDuplicateReferences_RemovesOnlyTargetInstance()
    {
        var player = CreatePlayer();
        var monster = CreateElementalMonster();
        var session = CreateDungeonSession(player, monster);
        var room = monster.Room!;

        var other = CreateElementalMonster();
        other.Name = monster.Name;
        other.Id = monster.Id;
        other.Room = room;

        room.Monsters.Add(monster);
        room.Monsters.Add(other);

        session.Dungeon.Monsters.Add(monster);
        session.Dungeon.Monsters.Add(other);

        _service.LootMonster(session, monster);

        AssertDungeonMonsterRemoved(session, monster);
        AssertDungeonMonsterPresent(session, other);

        Assert.AreSame(other, room.Monsters.Single());
        Assert.AreSame(other, session.Dungeon.Monsters.Single());

        Assert.IsFalse(other.IngredientsLooted);
        Assert.IsFalse(other.TreasureLooted);
    }

    [TestMethod]
    public void LootMonster_DungeonDoesNotAffectAnotherDungeonSession()
    {
        var firstPlayer = CreatePlayer();
        var secondPlayer = CreatePlayer();

        var firstMonster = CreateMonster();
        var secondMonster = CreateMonster();

        firstMonster.Id = secondMonster.Id = 17;

        var first = CreateDungeonSession(firstPlayer, firstMonster);
        var second = CreateDungeonSession(secondPlayer, secondMonster);

        var secondTreasure = secondMonster.Treasure;
        var secondGold = secondPlayer.Inventory.Gold;

        _service.LootMonster(first, firstMonster);

        AssertDungeonMonsterRemoved(first, firstMonster);
        AssertDungeonMonsterPresent(second, secondMonster);

        Assert.AreEqual(secondGold, secondPlayer.Inventory.Gold);
        Assert.AreEqual(0, secondPlayer.Inventory.Items.Count);

        Assert.AreSame(secondTreasure, secondMonster.Treasure);
        Assert.IsFalse(secondMonster.IngredientsLooted);
        Assert.IsFalse(secondMonster.TreasureLooted);
    }

    [TestMethod]
    public void LootMonster_DungeonAndAdventure_OperateOnIndependentCollections()
    {
        var dungeonPlayer = CreatePlayer();
        var adventurePlayer = CreatePlayer();

        var dungeonMonster = CreateMonster();
        var adventureMonster = CreateMonster();

        var dungeon = CreateDungeonSession(dungeonPlayer, dungeonMonster);
        var adventure = CreateAdventureSession(adventurePlayer, adventureMonster);

        var dungeonTreasure = dungeonMonster.Treasure!;
        var adventureTreasure = adventureMonster.Treasure!;

        _service.LootMonster(dungeon, dungeonMonster);

        AssertDungeonMonsterRemoved(dungeon, dungeonMonster);

        Assert.IsTrue(adventure.CurrentFloor.Monsters.Any(m =>
            ReferenceEquals(m, adventureMonster)));

        Assert.IsFalse(adventureMonster.IngredientsLooted);
        Assert.IsFalse(adventureMonster.TreasureLooted);

        Assert.AreSame(dungeonTreasure, dungeonPlayer.Inventory.Items.Single());
        Assert.AreEqual(0, adventurePlayer.Inventory.Items.Count);

        // Existing Adventure behavior remains intact.
        _service.LootMonster(adventure, adventureMonster);

        Assert.AreEqual(0, adventure.CurrentFloor.Monsters.Count);

        Assert.AreSame(dungeonTreasure, dungeonPlayer.Inventory.Items.Single());
        Assert.AreSame(adventureTreasure, adventurePlayer.Inventory.Items.Single());
    }

    #endregion
    
    private (List<Monster> Monsters, Action Collect, Action<Monster> Examine)
        CreateRemainingRewardsSession(Player player, Monster monster, bool isDungeon, bool bossOnlyFloor = false)
    {
        if (isDungeon)
        {
            var session = CreateDungeonSession(player, monster);

            return (
                session.Dungeon.Monsters,
                () => _service.CollectRemainingRewards(session),
                target => _service.LootMonster(session, target));
        }

        var adventure = CreateSession(player, monster, bossOnlyFloor);

        return (
            adventure.CurrentFloor.Monsters,
            () => _service.CollectRemainingRewards(adventure),
            target => _service.LootMonster(adventure, target));
    }

    private static BossMonster CreateRewardBoss(bool hasTreasure = true)
    {
        return new BossMonster
        {
            Name = "Fire Boss",
            Level = 10,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = hasTreasure
                ? new Weapon
                {
                    Name = "Boss Sword",
                    Weight = 5M,
                    Value = 100M,
                    DamageType = DamageType.Martial
                }
                : null
        };
    }

    private static void AddRewardMonster(List<Monster> monsters, Room room, Monster monster)
    {
        monster.Room = room;
        room.Monsters.Add(monster);
        monsters.Add(monster);
    }

    private static int IngredientQuantity(Player player, int ingredientId)
    {
        return player.Inventory.Ingredients
            .SingleOrDefault(i => i.IngredientId == ingredientId)?.Quantity ?? 0;
    }

    private void VerifyNoRewardGeneration()
    {
        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProvider.Verify(r => r.NextDouble(), Times.Never());
    }
    
    #region Remaining reward collection

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_NullSession_ThrowsArgumentNullException(bool isDungeon)
{
    Action collect = isDungeon
        ? () => _service.CollectRemainingRewards((DungeonSession)null!)
        : () => _service.CollectRemainingRewards((GameSession)null!);

    var exception = Assert.ThrowsException<ArgumentNullException>(collect);

    Assert.AreEqual("session", exception.ParamName);

    VerifyNoRewardGeneration();
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_EmptyMonsterCollection_DoesNotModifyPlayer(bool isDungeon)
{
    var player = CreatePlayer();
    var monster = CreateMonster();
    var session = CreateRemainingRewardsSession(player, monster, isDungeon);

    monster.Room!.Monsters.Clear();
    session.Monsters.Clear();

    var originalGold = player.Inventory.Gold;
    var originalItems = player.Inventory.Items.ToArray();
    var originalIngredients = player.Inventory.Ingredients.ToArray();

    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.AreEqual(originalGold, player.Inventory.Gold);
    CollectionAssert.AreEqual(originalItems, player.Inventory.Items.ToArray());
    CollectionAssert.AreEqual(originalIngredients, player.Inventory.Ingredients.ToArray());

    Assert.AreEqual(0, session.Monsters.Count);
    Assert.AreEqual(0, monster.Room.Monsters.Count);

    VerifyNoRewardGeneration();
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_MultipleDefeatedMonsters_CollectsAllOutstandingIngredients(bool isDungeon)
{
    var player = CreatePlayer();

    var first = CreateElementalMonster();
    var second = CreateElementalMonster();
    var third = CreateElementalMonster();

    first.Treasure = null;
    second.Treasure = null;
    third.Treasure = null;

    var session = CreateRemainingRewardsSession(player, first, isDungeon);
    var room = first.Room!;

    AddRewardMonster(session.Monsters, room, second);
    AddRewardMonster(session.Monsters, room, third);

    var ingredient = new Ingredient
    {
        Id = 201,
        Name = "Fire Essence",
        ComponentType = ComponentType.Essence
    };

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
        .Returns([CreateDrop(ingredient, 100M)]);

    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.AreEqual(3, IngredientQuantity(player, ingredient.Id));
    Assert.AreEqual(1, player.Inventory.Ingredients.Count);

    foreach (var monster in new[] { first, second, third })
    {
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);
        Assert.IsNull(monster.Treasure);
    }

    // Removing monsters during collection must not invalidate enumeration.
    Assert.AreEqual(0, room.Monsters.Count);
    Assert.AreEqual(0, session.Monsters.Count);

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Low), Times.Exactly(3));

    _randomProvider.Verify(r => r.NextDouble(), Times.Exactly(3));
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_MixedTreasureAvailability_RemovesOnlyFullyLootedMonsters(bool isDungeon)
{
    var player = CreatePlayer();

    var first = CreateElementalMonster();
    var second = CreateElementalMonster();
    var third = CreateElementalMonster();

    first.Treasure = null;
    third.Treasure = null;

    var treasure = second.Treasure!;

    var session = CreateRemainingRewardsSession(player, first, isDungeon);
    var room = first.Room!;

    AddRewardMonster(session.Monsters, room, second);
    AddRewardMonster(session.Monsters, room, third);

    var ingredient = new Ingredient
    {
        Id = 202,
        Name = "Fire Essence",
        ComponentType = ComponentType.Essence
    };

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
        .Returns([CreateDrop(ingredient, 100M)]);

    var originalItemCount = player.Inventory.Items.Count;

    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.AreEqual(3, IngredientQuantity(player, ingredient.Id));

    Assert.IsTrue(first.IngredientsLooted);
    Assert.IsTrue(first.TreasureLooted);

    Assert.IsTrue(second.IngredientsLooted);
    Assert.IsFalse(second.TreasureLooted);
    Assert.AreSame(treasure, second.Treasure);

    Assert.IsTrue(third.IngredientsLooted);
    Assert.IsTrue(third.TreasureLooted);

    Assert.AreSame(second, room.Monsters.Single());
    Assert.AreSame(second, session.Monsters.Single());

    Assert.AreEqual(originalItemCount, player.Inventory.Items.Count);
    Assert.IsFalse(player.Inventory.Items.Any(i => ReferenceEquals(i, treasure)));

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Low), Times.Exactly(3));

    _randomProvider.Verify(r => r.NextDouble(), Times.Exactly(3));
}

[TestMethod]
[DataRow(false, false, 150)]
[DataRow(false, true, 225)]
[DataRow(true, false, 150)]
public void CollectRemainingRewards_DefeatedBoss_AwardsCorrectGoldAndIngredients(
    bool isDungeon, bool bossOnlyFloor, int expectedGoldReward)
{
    var player = CreatePlayer();
    var boss = CreateRewardBoss();

    var treasure = boss.Treasure!;
    var session = CreateRemainingRewardsSession(player, boss, isDungeon, bossOnlyFloor);

    var ingredient = new Ingredient
    {
        Id = 203,
        Name = "Fire Core",
        ComponentType = ComponentType.Core
    };

    var drop = CreateDrop(ingredient, 100M);
    drop.ThreatLevel = ThreatLevel.Boss;

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
        .Returns([drop]);

    var originalGold = player.Inventory.Gold;
    var originalItemCount = player.Inventory.Items.Count;

    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.AreEqual(originalGold + expectedGoldReward, player.Inventory.Gold);
    Assert.AreEqual(1, IngredientQuantity(player, ingredient.Id));

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.AreSame(treasure, boss.Treasure);
    Assert.AreEqual(originalItemCount, player.Inventory.Items.Count);

    Assert.AreSame(boss, session.Monsters.Single());
    Assert.AreSame(boss, boss.Room!.Monsters.Single());

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Boss), Times.Once());

    _randomProvider.Verify(r => r.NextDouble(), Times.Once());
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_FullInventory_StillCollectsMandatoryRewards(bool isDungeon)
{
    var player = CreatePlayer();

    player.Inventory.Capacity = 1M;

    var existingItem = new Weapon
    {
        Name = "Existing Sword",
        Weight = 1M,
        Value = 10M
    };

    player.Inventory.AddItem(existingItem);

    var boss = CreateRewardBoss();
    var treasure = boss.Treasure!;
    var session = CreateRemainingRewardsSession(player, boss, isDungeon);

    var ingredient = new Ingredient
    {
        Id = 204,
        Name = "Fire Core",
        ComponentType = ComponentType.Core
    };

    var drop = CreateDrop(ingredient, 100M);
    drop.ThreatLevel = ThreatLevel.Boss;

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
        .Returns([drop]);

    var originalGold = player.Inventory.Gold;

    Assert.AreEqual(player.Inventory.Capacity, player.Inventory.GetCarryingWeight());

    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(1, IngredientQuantity(player, ingredient.Id));

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.AreSame(treasure, boss.Treasure);
    Assert.AreSame(existingItem, player.Inventory.Items.Single());

    Assert.AreEqual(1M, player.Inventory.GetCarryingWeight());

    Assert.AreSame(boss, session.Monsters.Single());
    Assert.AreSame(boss, boss.Room!.Monsters.Single());
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_RepeatedCalls_DoNotDuplicateRewards(bool isDungeon)
{
    var player = CreatePlayer();
    var boss = CreateRewardBoss();

    var session = CreateRemainingRewardsSession(player, boss, isDungeon);
    var treasure = boss.Treasure!;

    var ingredient = new Ingredient
    {
        Id = 205,
        Name = "Fire Core",
        ComponentType = ComponentType.Core
    };

    var drop = CreateDrop(ingredient, 100M);
    drop.ThreatLevel = ThreatLevel.Boss;

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
        .Returns([drop]);

    var originalGold = player.Inventory.Gold;
    var originalItemCount = player.Inventory.Items.Count;

    _randomProvider.Invocations.Clear();

    for (var attempt = 0; attempt < 5; attempt++)
    {
        session.Collect();

        Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
        Assert.AreEqual(1, IngredientQuantity(player, ingredient.Id));
        Assert.AreEqual(originalItemCount, player.Inventory.Items.Count);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);
        Assert.AreSame(boss, session.Monsters.Single());
    }

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Boss), Times.Once());

    _randomProvider.Verify(r => r.NextDouble(), Times.Once());
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_PreviouslyExaminedMonster_DoesNotDuplicateRewards(bool isDungeon)
{
    var player = CreatePlayer();

    var examinedBoss = CreateRewardBoss();
    var remainingMonster = CreateElementalMonster();

    var session = CreateRemainingRewardsSession(player, examinedBoss, isDungeon);

    var room = examinedBoss.Room!;
    var bossTreasure = examinedBoss.Treasure!;

    AddRewardMonster(session.Monsters, room, remainingMonster);

    var bossIngredient = new Ingredient
    {
        Id = 206,
        Name = "Fire Core",
        ComponentType = ComponentType.Core
    };

    var regularIngredient = new Ingredient
    {
        Id = 207,
        Name = "Fire Essence",
        ComponentType = ComponentType.Essence
    };

    var bossDrop = CreateDrop(bossIngredient, 100M);
    bossDrop.ThreatLevel = ThreatLevel.Boss;

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
        .Returns([bossDrop]);

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
        .Returns([CreateDrop(regularIngredient, 100M)]);

    var originalGold = player.Inventory.Gold;

    _randomProvider.Invocations.Clear();

    // The player manually examined the boss before completing exploration.
    session.Examine(examinedBoss);

    Assert.IsTrue(examinedBoss.GoldLooted);
    Assert.IsTrue(examinedBoss.IngredientsLooted);
    Assert.IsTrue(examinedBoss.TreasureLooted);

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(1, IngredientQuantity(player, bossIngredient.Id));

    Assert.AreSame(remainingMonster, session.Monsters.Single());

    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);

    Assert.AreEqual(1, IngredientQuantity(player, bossIngredient.Id));
    Assert.AreEqual(1, IngredientQuantity(player, regularIngredient.Id));

    Assert.AreSame(bossTreasure, player.Inventory.Items.Single());

    Assert.IsTrue(remainingMonster.IngredientsLooted);
    Assert.IsFalse(remainingMonster.TreasureLooted);

    Assert.AreSame(remainingMonster, session.Monsters.Single());

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Boss), Times.Once());

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Low), Times.Once());

    _randomProvider.Verify(r => r.NextDouble(), Times.Exactly(2));
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_FollowedByExamination_CollectsTreasureWithoutDuplicateRewards(bool isDungeon)
{
    var player = CreatePlayer();
    var boss = CreateRewardBoss();

    var session = CreateRemainingRewardsSession(player, boss, isDungeon);
    var treasure = boss.Treasure!;
    var room = boss.Room!;

    var ingredient = new Ingredient
    {
        Id = 208,
        Name = "Fire Core",
        ComponentType = ComponentType.Core
    };

    var drop = CreateDrop(ingredient, 100M);
    drop.ThreatLevel = ThreatLevel.Boss;

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
        .Returns([drop]);

    var originalGold = player.Inventory.Gold;
    var originalItemCount = player.Inventory.Items.Count;

    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(1, IngredientQuantity(player, ingredient.Id));

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.AreSame(treasure, boss.Treasure);
    Assert.AreSame(boss, session.Monsters.Single());

    // Manually collect the outstanding treasure.
    session.Examine(boss);

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(1, IngredientQuantity(player, ingredient.Id));

    Assert.AreEqual(originalItemCount + 1, player.Inventory.Items.Count);
    Assert.AreEqual(1, player.Inventory.Items.Count(i => ReferenceEquals(i, treasure)));

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsTrue(boss.TreasureLooted);
    Assert.IsNull(boss.Treasure);

    Assert.AreEqual(0, session.Monsters.Count);
    Assert.AreEqual(0, room.Monsters.Count);

    // Another automatic collection remains harmless.
    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(1, IngredientQuantity(player, ingredient.Id));

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Boss), Times.Once());

    _randomProvider.Verify(r => r.NextDouble(), Times.Once());
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_AlreadyFullyLootedMonsters_RemovesStaleReferences(bool isDungeon)
{
    var player = CreatePlayer();

    var monster = CreateMonster();
    monster.Treasure = null;
    monster.IngredientsLooted = true;
    monster.TreasureLooted = true;

    var boss = CreateRewardBoss(hasTreasure: false);
    boss.GoldLooted = true;
    boss.IngredientsLooted = true;
    boss.TreasureLooted = true;

    var session = CreateRemainingRewardsSession(player, monster, isDungeon);
    var room = monster.Room!;

    AddRewardMonster(session.Monsters, room, boss);

    var originalGold = player.Inventory.Gold;
    var originalItemCount = player.Inventory.Items.Count;
    var originalIngredientCount = player.Inventory.Ingredients.Count;

    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.AreEqual(originalGold, player.Inventory.Gold);
    Assert.AreEqual(originalItemCount, player.Inventory.Items.Count);
    Assert.AreEqual(originalIngredientCount, player.Inventory.Ingredients.Count);

    Assert.AreEqual(0, session.Monsters.Count);
    Assert.AreEqual(0, room.Monsters.Count);

    VerifyNoRewardGeneration();
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_BossWithOnlyGoldOutstanding_AwardsGoldAndRemovesBoss(bool isDungeon)
{
    var player = CreatePlayer();

    var boss = CreateRewardBoss(hasTreasure: false);
    boss.IngredientsLooted = true;
    boss.TreasureLooted = true;

    var session = CreateRemainingRewardsSession(player, boss, isDungeon);
    var room = boss.Room!;

    var originalGold = player.Inventory.Gold;

    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsTrue(boss.TreasureLooted);

    Assert.AreEqual(0, session.Monsters.Count);
    Assert.AreEqual(0, room.Monsters.Count);

    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);

    VerifyNoRewardGeneration();
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_PreviouslyFailedIngredientRoll_DoesNotReroll(bool isDungeon)
{
    var player = CreatePlayer();
    var monster = CreateElementalMonster();

    var treasure = monster.Treasure;
    var session = CreateRemainingRewardsSession(player, monster, isDungeon);

    var ingredient = new Ingredient
    {
        Id = 209,
        Name = "Fire Essence",
        ComponentType = ComponentType.Essence
    };

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
        .Returns([CreateDrop(ingredient, 25M)]);

    _randomProvider.Setup(r => r.NextDouble()).Returns(0.90);
    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.IsTrue(monster.IngredientsLooted);
    Assert.AreEqual(0, IngredientQuantity(player, ingredient.Id));

    // Subsequent rolls would succeed if incorrectly generated.
    _randomProvider.Setup(r => r.NextDouble()).Returns(0.0);

    session.Collect();
    session.Collect();

    Assert.AreEqual(0, IngredientQuantity(player, ingredient.Id));

    Assert.IsTrue(monster.IngredientsLooted);
    Assert.IsFalse(monster.TreasureLooted);
    Assert.AreSame(treasure, monster.Treasure);

    Assert.AreSame(monster, session.Monsters.Single());

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Low), Times.Once());

    _randomProvider.Verify(r => r.NextDouble(), Times.Once());
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_DuplicateMonsterReferences_DoesNotDuplicateRewards(bool isDungeon)
{
    var player = CreatePlayer();

    var boss = CreateRewardBoss(hasTreasure: false);
    var session = CreateRemainingRewardsSession(player, boss, isDungeon);
    var room = boss.Room!;

    session.Monsters.Add(boss);
    session.Monsters.Add(boss);

    room.Monsters.Add(boss);
    room.Monsters.Add(boss);

    var ingredient = new Ingredient
    {
        Id = 210,
        Name = "Fire Core",
        ComponentType = ComponentType.Core
    };

    var drop = CreateDrop(ingredient, 100M);
    drop.ThreatLevel = ThreatLevel.Boss;

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
        .Returns([drop]);

    var originalGold = player.Inventory.Gold;

    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(1, IngredientQuantity(player, ingredient.Id));

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsTrue(boss.TreasureLooted);

    Assert.AreEqual(0, session.Monsters.Count);
    Assert.AreEqual(0, room.Monsters.Count);

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Boss), Times.Once());

    _randomProvider.Verify(r => r.NextDouble(), Times.Once());
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_DistinctMonstersWithSameIdentity_CollectsRewardsFromEachInstance(bool isDungeon)
{
    var player = CreatePlayer();

    var first = CreateElementalMonster();
    var second = CreateElementalMonster();

    first.Id = second.Id = 42;
    first.Name = second.Name = "Identical Goblin";

    first.Treasure = null;
    second.Treasure = null;

    var session = CreateRemainingRewardsSession(player, first, isDungeon);
    var room = first.Room!;

    AddRewardMonster(session.Monsters, room, second);

    var ingredient = new Ingredient
    {
        Id = 211,
        Name = "Fire Essence",
        ComponentType = ComponentType.Essence
    };

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
        .Returns([CreateDrop(ingredient, 100M)]);

    _randomProvider.Invocations.Clear();

    session.Collect();

    Assert.AreEqual(2, IngredientQuantity(player, ingredient.Id));

    Assert.IsTrue(first.IngredientsLooted);
    Assert.IsTrue(first.TreasureLooted);

    Assert.IsTrue(second.IngredientsLooted);
    Assert.IsTrue(second.TreasureLooted);

    Assert.AreEqual(0, session.Monsters.Count);
    Assert.AreEqual(0, room.Monsters.Count);

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Low), Times.Exactly(2));

    _randomProvider.Verify(r => r.NextDouble(), Times.Exactly(2));
}

#endregion

#region Remaining reward collection transaction regressions

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_LivingMonsterExists_RejectsBeforeAwardingAnyRewards(bool isDungeon)
{
    var player = CreatePlayer();

    var defeatedBoss = CreateRewardBoss();
    var defeatedMonster = CreateElementalMonster();
    var livingMonster = CreateElementalMonster();

    livingMonster.CurrentHealth = 10;

    // Put defeated monsters before the living monster to ensure
    // validation takes place before any reward processing.
    var session = CreateRemainingRewardsSession(player, defeatedBoss, isDungeon);
    var room = defeatedBoss.Room!;

    AddRewardMonster(session.Monsters, room, defeatedMonster);
    AddRewardMonster(session.Monsters, room, livingMonster);

    var originalGold = player.Inventory.Gold;
    var originalItems = player.Inventory.Items.ToArray();
    var originalIngredients = player.Inventory.Ingredients.ToArray();
    var originalMonsters = session.Monsters.ToArray();

    var bossTreasure = defeatedBoss.Treasure;
    var defeatedTreasure = defeatedMonster.Treasure;
    var livingTreasure = livingMonster.Treasure;

    _randomProvider.Invocations.Clear();

    Assert.ThrowsException<InvalidOperationException>(session.Collect);

    Assert.AreEqual(originalGold, player.Inventory.Gold);
    CollectionAssert.AreEqual(originalItems, player.Inventory.Items.ToArray());
    CollectionAssert.AreEqual(originalIngredients, player.Inventory.Ingredients.ToArray());

    Assert.IsFalse(defeatedBoss.GoldLooted);

    foreach (var monster in originalMonsters)
    {
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
    }

    Assert.AreSame(bossTreasure, defeatedBoss.Treasure);
    Assert.AreSame(defeatedTreasure, defeatedMonster.Treasure);
    Assert.AreSame(livingTreasure, livingMonster.Treasure);

    Assert.AreEqual(10, livingMonster.CurrentHealth);

    CollectionAssert.AreEqual(originalMonsters, session.Monsters.ToArray());
    CollectionAssert.AreEqual(originalMonsters, room.Monsters.ToArray());

    VerifyNoRewardGeneration();
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_LivingBoss_RejectsWithoutAwardingGold(bool isDungeon)
{
    var player = CreatePlayer();

    var boss = CreateRewardBoss();
    boss.CurrentHealth = 10;

    var session = CreateRemainingRewardsSession(player, boss, isDungeon);

    var originalGold = player.Inventory.Gold;
    var treasure = boss.Treasure;

    _randomProvider.Invocations.Clear();

    Assert.ThrowsException<InvalidOperationException>(session.Collect);

    Assert.AreEqual(originalGold, player.Inventory.Gold);
    Assert.AreEqual(0, player.Inventory.Ingredients.Count);

    Assert.IsFalse(boss.GoldLooted);
    Assert.IsFalse(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.AreSame(treasure, boss.Treasure);
    Assert.AreSame(boss, session.Monsters.Single());

    VerifyNoRewardGeneration();
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_BossGoldOverflow_PreservesOutstandingRewards(bool isDungeon)
{
    var player = CreatePlayer();
    player.Inventory.Gold = decimal.MaxValue;

    var boss = CreateRewardBoss();
    var session = CreateRemainingRewardsSession(player, boss, isDungeon);

    var treasure = boss.Treasure;

    _randomProvider.Invocations.Clear();

    Assert.ThrowsException<OverflowException>(session.Collect);

    Assert.AreEqual(decimal.MaxValue, player.Inventory.Gold);

    Assert.IsFalse(boss.GoldLooted);
    Assert.IsFalse(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.AreSame(treasure, boss.Treasure);

    Assert.AreSame(boss, session.Monsters.Single());
    Assert.AreSame(boss, boss.Room!.Monsters.Single());

    VerifyNoRewardGeneration();

    // Resolve the overflow and retry.
    player.Inventory.Gold = 20M;

    session.Collect();

    Assert.AreEqual(170M, player.Inventory.Gold);
    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.AreSame(treasure, boss.Treasure);
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_IngredientOverflowThenRetry_DoesNotDuplicateBossGold(bool isDungeon)
{
    var player = CreatePlayer();

    var boss = CreateRewardBoss();
    var session = CreateRemainingRewardsSession(player, boss, isDungeon);

    var treasure = boss.Treasure!;

    var ingredient = new Ingredient
    {
        Id = 212,
        Name = "Fire Core",
        ComponentType = ComponentType.Core
    };

    player.AddIngredient(ingredient, 1);

    var stack = player.Inventory.Ingredients.Single();
    stack.Quantity = int.MaxValue;

    var drop = CreateDrop(ingredient, 100M);
    drop.ThreatLevel = ThreatLevel.Boss;

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
        .Returns([drop]);

    var originalGold = player.Inventory.Gold;

    _randomProvider.Invocations.Clear();

    // Gold succeeds, but the ingredient award overflows.
    Assert.ThrowsException<OverflowException>(session.Collect);

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(int.MaxValue, stack.Quantity);

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsFalse(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.AreSame(treasure, boss.Treasure);
    Assert.AreSame(boss, session.Monsters.Single());

    // Resolve the overflow.
    stack.Quantity = 5;

    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(6, stack.Quantity);

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.AreSame(treasure, boss.Treasure);

    // Additional collection attempts must remain harmless.
    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(6, stack.Quantity);

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Boss), Times.Exactly(2));

    _randomProvider.Verify(r => r.NextDouble(), Times.Exactly(2));
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_LaterMonsterFails_PreservesEarlierRewardsAndAllowsRetry(bool isDungeon)
{
    var player = CreatePlayer();

    var first = CreateElementalMonster();
    first.Treasure = null;

    var boss = CreateRewardBoss();

    var last = CreateElementalMonster();
    last.Treasure = null;

    var session = CreateRemainingRewardsSession(player, first, isDungeon);
    var room = first.Room!;

    AddRewardMonster(session.Monsters, room, boss);
    AddRewardMonster(session.Monsters, room, last);

    var essence = new Ingredient
    {
        Id = 213,
        Name = "Fire Essence",
        ComponentType = ComponentType.Essence
    };

    var core = new Ingredient
    {
        Id = 214,
        Name = "Fire Core",
        ComponentType = ComponentType.Core
    };

    var bossDrop = CreateDrop(core, 100M);
    bossDrop.ThreatLevel = ThreatLevel.Boss;

    var expectedException = new InvalidOperationException("Boss drop retrieval failed.");

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
        .Returns([CreateDrop(essence, 100M)]);

    _monsterDropDaoMock.SetupSequence(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
        .Throws(expectedException)
        .Returns(new List<MonsterDrop> { bossDrop });

    var originalGold = player.Inventory.Gold;
    var bossTreasure = boss.Treasure;

    _randomProvider.Invocations.Clear();

    // First monster succeeds, boss gold succeeds,
    // but the boss ingredient lookup fails.
    var exception = Assert.ThrowsException<InvalidOperationException>(session.Collect);

    Assert.AreSame(expectedException, exception);

    Assert.AreEqual(1, IngredientQuantity(player, essence.Id));
    Assert.AreEqual(0, IngredientQuantity(player, core.Id));

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);

    Assert.IsTrue(first.IngredientsLooted);
    Assert.IsTrue(first.TreasureLooted);

    Assert.IsFalse(session.Monsters.Any(m => ReferenceEquals(m, first)));
    Assert.IsFalse(room.Monsters.Any(m => ReferenceEquals(m, first)));

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsFalse(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);
    Assert.AreSame(bossTreasure, boss.Treasure);

    // Processing must stop when a collection failure occurs.
    Assert.IsFalse(last.IngredientsLooted);
    Assert.IsFalse(last.TreasureLooted);

    CollectionAssert.AreEqual(new Monster[] { boss, last }, session.Monsters.ToArray());
    CollectionAssert.AreEqual(new Monster[] { boss, last }, room.Monsters.ToArray());

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Low), Times.Once());

    _randomProvider.Verify(r => r.NextDouble(), Times.Once());

    // Retry processes only the outstanding rewards.
    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(2, IngredientQuantity(player, essence.Id));
    Assert.AreEqual(1, IngredientQuantity(player, core.Id));

    Assert.IsTrue(boss.GoldLooted);
    Assert.IsTrue(boss.IngredientsLooted);
    Assert.IsFalse(boss.TreasureLooted);

    Assert.IsTrue(last.IngredientsLooted);
    Assert.IsTrue(last.TreasureLooted);

    Assert.AreSame(boss, session.Monsters.Single());
    Assert.AreSame(boss, room.Monsters.Single());

    Assert.AreSame(bossTreasure, boss.Treasure);

    // No previously successful rolls should be repeated.
    session.Collect();

    Assert.AreEqual(originalGold + 150M, player.Inventory.Gold);
    Assert.AreEqual(2, IngredientQuantity(player, essence.Id));
    Assert.AreEqual(1, IngredientQuantity(player, core.Id));

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Low), Times.Exactly(2));

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Boss), Times.Exactly(2));

    _randomProvider.Verify(r => r.NextDouble(), Times.Exactly(3));
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_MonstersInDifferentRooms_CollectsRewardsWithoutMovingPlayer(bool isDungeon)
{
    var player = CreatePlayer();

    var first = CreateElementalMonster();
    var second = CreateElementalMonster();

    first.Treasure = null;
    second.Treasure = null;

    var remoteRoom = new Room("Remote Room", "Contains an unexamined monster.");

    List<Monster> monsters;
    Action collect;

    if (isDungeon)
    {
        var session = CreateDungeonSession(player, first);

        session.Dungeon.Rooms.Add(remoteRoom);

        monsters = session.Dungeon.Monsters;
        collect = () => _service.CollectRemainingRewards(session);
    }
    else
    {
        var session = CreateSession(player, first);

        session.CurrentFloor.Rooms.Add(remoteRoom);

        monsters = session.CurrentFloor.Monsters;
        collect = () => _service.CollectRemainingRewards(session);
    }

    AddRewardMonster(monsters, remoteRoom, second);

    var firstRoom = first.Room!;

    firstRoom.East = remoteRoom;
    remoteRoom.West = firstRoom;

    var originalRoom = player.CurrentRoom;

    var ingredient = new Ingredient
    {
        Id = 215,
        Name = "Fire Essence",
        ComponentType = ComponentType.Essence
    };

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
        .Returns([CreateDrop(ingredient, 100M)]);

    _randomProvider.Invocations.Clear();

    collect();

    Assert.AreEqual(2, IngredientQuantity(player, ingredient.Id));

    Assert.AreSame(originalRoom, player.CurrentRoom);

    Assert.IsTrue(first.IngredientsLooted);
    Assert.IsTrue(first.TreasureLooted);

    Assert.IsTrue(second.IngredientsLooted);
    Assert.IsTrue(second.TreasureLooted);

    Assert.AreEqual(0, firstRoom.Monsters.Count);
    Assert.AreEqual(0, remoteRoom.Monsters.Count);
    Assert.AreEqual(0, monsters.Count);

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Low), Times.Exactly(2));

    _randomProvider.Verify(r => r.NextDouble(), Times.Exactly(2));
}

[TestMethod]
[DataRow(false)]
[DataRow(true)]
public void CollectRemainingRewards_DoesNotAffectOtherExplorationSession(bool isDungeon)
{
    var firstPlayer = CreatePlayer();
    var secondPlayer = CreatePlayer();

    var firstBoss = CreateRewardBoss(hasTreasure: false);
    var secondBoss = CreateRewardBoss();

    firstBoss.Id = secondBoss.Id = 42;

    var first = CreateRemainingRewardsSession(firstPlayer, firstBoss, isDungeon);
    var second = CreateRemainingRewardsSession(secondPlayer, secondBoss, !isDungeon);

    var ingredient = new Ingredient
    {
        Id = 216,
        Name = "Fire Core",
        ComponentType = ComponentType.Core
    };

    var drop = CreateDrop(ingredient, 100M);
    drop.ThreatLevel = ThreatLevel.Boss;

    _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
        .Returns([drop]);

    var firstGold = firstPlayer.Inventory.Gold;
    var secondGold = secondPlayer.Inventory.Gold;

    var secondTreasure = secondBoss.Treasure;

    _randomProvider.Invocations.Clear();

    first.Collect();

    Assert.AreEqual(firstGold + 150M, firstPlayer.Inventory.Gold);
    Assert.AreEqual(1, IngredientQuantity(firstPlayer, ingredient.Id));

    Assert.IsTrue(firstBoss.GoldLooted);
    Assert.IsTrue(firstBoss.IngredientsLooted);
    Assert.IsTrue(firstBoss.TreasureLooted);

    Assert.AreEqual(0, first.Monsters.Count);

    // The other exploration session must remain untouched.
    Assert.AreEqual(secondGold, secondPlayer.Inventory.Gold);
    Assert.AreEqual(0, IngredientQuantity(secondPlayer, ingredient.Id));

    Assert.IsFalse(secondBoss.GoldLooted);
    Assert.IsFalse(secondBoss.IngredientsLooted);
    Assert.IsFalse(secondBoss.TreasureLooted);

    Assert.AreSame(secondTreasure, secondBoss.Treasure);
    Assert.AreSame(secondBoss, second.Monsters.Single());
    Assert.AreSame(secondBoss, secondBoss.Room!.Monsters.Single());

    _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
        ElementType.Fire, ThreatLevel.Boss), Times.Once());

    _randomProvider.Verify(r => r.NextDouble(), Times.Once());
}

#endregion
}