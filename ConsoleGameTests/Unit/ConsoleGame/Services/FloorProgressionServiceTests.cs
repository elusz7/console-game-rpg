using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class FloorProgressionServiceTests
{
    // Mock the floor factory so tests don't depend on actual map generation.
    private readonly Mock<IFloorFactory> _floorFactoryMock = new();
    private readonly Mock<IItemFactory> _itemFactory = new();
    private readonly Mock<ILootService> _lootService = new();
    private readonly Mock<IRandomProvider> _randomProvider = new();
    private readonly Mock<ILogger<FloorProgressionService>> _floorProgressionLoggerMock = new();
    private readonly Mock<ILogger<LootService>> _lootLoggerMock = new();

    private readonly Mock<IMonsterScalingProfileService> _scalingServiceMock = new();
    private readonly MonsterScalingProfile _scalingProfile = new(15, 65);

    private readonly FloorProgressionService _service;

    public FloorProgressionServiceTests()
    {
        _scalingServiceMock.Setup(s => s.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()))
            .Returns(_scalingProfile);

        _service = new FloorProgressionService(
            _floorFactoryMock.Object,
            _lootService.Object, _floorProgressionLoggerMock.Object, _scalingServiceMock.Object);
    }

    // Creates a player with the dependencies required by Player.LevelUp().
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

        // Initialize health, inventory, and starting level.
        player.Initialize();

        return player;
    }

    // Creates a floor containing the entrance room required by GetEntrance().
    private Floor CreateFloor(int level = 1)
    {
        return new Floor(_randomProvider.Object, new Merchant(_itemFactory.Object))
        {
            Level = level,
            Rooms =
            [
                new Room(
                    "Entrance",
                    "The entrance to the floor.")
            ]
        };
    }

    private static GameSession CreateSession(
        Player player,
        Floor floor,
        bool isCampaign = false)
    {
        player.CurrentRoom = floor.GetEntrance();

        return new GameSession(
            player,
            floor,
            isCampaign);
    }

    private static Monster AddDefeatedMonster(
        Floor floor,
        string name = "Goblin",
        Item? treasure = null)
    {
        var room = floor.GetEntrance();

        var monster = new Monster
        {
            Name = name,
            CurrentHealth = 0,
            Treasure = treasure,
            Room = room
        };

        room.Monsters.Add(monster);
        floor.Monsters.Add(monster);

        return monster;
    }

    private void VerifyNoProgressionCalls()
    {
        _scalingServiceMock.VerifyNoOtherCalls();
        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                It.IsAny<bool>(),
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                It.IsAny<bool>()),
            Times.Never);

        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(5, false)]
    [DataRow(10, false)]
    [DataRow(19, false)]
    [DataRow(1, true)]
    [DataRow(5, true)]
    [DataRow(10, true)]
    [DataRow(19, true)]
    public void AdvanceToNextFloor_IncreasesPlayerLevel(
        int startingLevel,
        bool isCampaign)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = startingLevel;

        var currentFloor = CreateFloor(startingLevel);
        var nextFloor = CreateFloor(startingLevel + 1);

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        var originalRoom = player.CurrentRoom;

        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                startingLevel + 1,
                isCampaign,
                false, _scalingProfile))
            .Callback(() =>
            {
                // Floor generation must occur before
                // committing player progression.
                Assert.AreEqual(startingLevel, player.Level);

                Assert.AreSame(
                    currentFloor,
                    session.CurrentFloor);

                Assert.AreSame(
                    originalRoom,
                    player.CurrentRoom);

                Assert.AreEqual(
                    ExplorationStatus.Running,
                    session.Status);
            })
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.AreEqual(
            startingLevel + 1,
            player.Level);

        Assert.AreEqual(
            startingLevel + 1,
            session.CurrentFloor.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        _floorFactoryMock.Verify(
            factory => factory.CreateFloor(
                startingLevel + 1,
                isCampaign,
                false, _scalingProfile),
            Times.Once);

        _floorFactoryMock.VerifyNoOtherCalls();

        // The current floor has no outstanding monsters.
        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, startingLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_MovesPlayerToNewFloorEntrance(
        bool isCampaign)
    {
        // Arrange
        var player = CreatePlayer();
        var originalLevel = player.Level;

        var currentFloor = CreateFloor(originalLevel);
        var originalEntrance = currentFloor.GetEntrance();

        var newEntrance = new Room(
            "Entrance",
            "The entrance to the next floor.");

        var battleRoom = new Room(
            "Battle Room",
            "A dangerous room.");

        var emptyRoom = new Room(
            "Empty Room",
            "An empty room.");

        var nextFloor = new Floor(_randomProvider.Object, new Merchant(_itemFactory.Object))
        {
            Level = originalLevel + 1,
            Rooms =
            [
                battleRoom,
                emptyRoom,
                newEntrance
            ]
        };

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                originalLevel + 1,
                isCampaign,
                false, _scalingProfile))
            .Returns(nextFloor);

        Assert.AreSame(
            originalEntrance,
            player.CurrentRoom);

        Assert.AreNotSame(
            newEntrance,
            nextFloor.Rooms[0]);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.AreSame(
            newEntrance,
            player.CurrentRoom);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        Assert.AreNotSame(
            originalEntrance,
            player.CurrentRoom);

        Assert.AreNotSame(
            battleRoom,
            player.CurrentRoom);

        Assert.AreNotSame(
            emptyRoom,
            player.CurrentRoom);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.IsTrue(
            nextFloor.Rooms.Contains(player.CurrentRoom!));

        Assert.AreEqual(
            originalLevel + 1,
            player.Level);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                originalLevel + 1,
                isCampaign,
                false, _scalingProfile),
            Times.Once);

        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_DelegatesMonsterLootToLootService()
    {
        // Arrange
        var player = CreatePlayer();
        var originalLevel = player.Level;

        var currentFloor = CreateFloor(originalLevel);
        var nextFloor = CreateFloor(originalLevel + 1);

        var treasure = new Weapon
        {
            Name = "Test Sword",
            Weight = 5M,
            Value = 10M
        };

        var monster = AddDefeatedMonster(
            currentFloor,
            "Goblin",
            treasure);

        var session = CreateSession(player, currentFloor);

        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile))
            .Returns(nextFloor);

        var originalItemCount = player.Inventory.Items.Count;

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert - only non-physical rewards requested.
        _lootService.Verify(
            service => service.LootMonster(
                session,
                monster,
                false),
            Times.Once);

        _lootService.Verify(
            service => service.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                true),
            Times.Never);

        // Physical treasure was not collected.
        Assert.AreSame(treasure, monster.Treasure);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsFalse(
            player.Inventory.Items.Contains(treasure));

        // Progression completed successfully.
        Assert.AreEqual(originalLevel + 1, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_WhenNoMonstersHaveTreasure_StillCollectsRewards()
    {
        // Arrange
        var player = CreatePlayer();
        var originalLevel = player.Level;

        var currentFloor = CreateFloor(originalLevel);
        var nextFloor = CreateFloor(originalLevel + 1);

        var firstMonster = AddDefeatedMonster(
            currentFloor);

        var secondMonster = AddDefeatedMonster(
            currentFloor,
            "Orc");

        var thirdMonster = AddDefeatedMonster(
            currentFloor,
            "Skeleton");

        var session = CreateSession(player, currentFloor);

        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile))
            .Returns(nextFloor);

        Assert.IsTrue(session.IsFloorCleared);
        Assert.IsTrue(
            currentFloor.Monsters.All(m => m.Treasure is null));

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert - every monster receives reward processing,
        // regardless of whether physical treasure exists.
        foreach (var monster in new[]
                 {
                     firstMonster,
                     secondMonster,
                     thirdMonster
                 })
        {
            _lootService.Verify(
                service => service.LootMonster(
                    session,
                    monster,
                    false),
                Times.Once);
        }

        _lootService.Verify(
            service => service.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                true),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        Assert.AreEqual(originalLevel + 1, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_PreservesMerchantProgressWhenMerchantWasMet()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor(player.Level + 1);

        // Mark the merchant as already encountered on the current floor.
        currentFloor.Merchant.HasMetMerchant = true;
        nextFloor.Merchant.HasMetMerchant = false;

        var session = CreateSession(player, currentFloor);

        // Return the prepared next floor.
        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                player.Level + 1,
                false,
                false, _scalingProfile))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.IsTrue(nextFloor.Merchant.HasMetMerchant);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 2), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_PreservesMerchantProgressWhenMerchantWasNotMet()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor(player.Level + 1);

        // Explicitly confirm the merchant hasn't been encountered.
        currentFloor.Merchant.HasMetMerchant = false;
        nextFloor.Merchant.HasMetMerchant = true;

        var session = CreateSession(player, currentFloor);

        // Return the prepared next floor.
        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                player.Level + 1,
                false,
                false, _scalingProfile))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.IsFalse(nextFloor.Merchant.HasMetMerchant);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 2), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_WhenLootRemovesMonsters_DoesNotThrow()
    {
        // Arrange
        var player = CreatePlayer();
        var originalLevel = player.Level;

        var currentFloor = CreateFloor(originalLevel);
        var nextFloor = CreateFloor(originalLevel + 1);

        var monsters = new[]
        {
            AddDefeatedMonster(currentFloor),
            AddDefeatedMonster(currentFloor, "Orc"),
            AddDefeatedMonster(currentFloor, "Skeleton")
        };

        var originalEntrance = currentFloor.GetEntrance();

        var session = CreateSession(player, currentFloor);

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile))
            .Returns(nextFloor);

        _lootService
            .Setup(l => l.LootMonster(
                session,
                It.IsAny<IMonster>(),
                false))
            .Callback<GameSession, IMonster, bool>((currentSession, monster, _) =>
            {
                monster.IngredientsLooted = true;
                monster.TreasureLooted = true;

                monster.Room?.Monsters.RemoveAll(m => ReferenceEquals(m, monster));

                currentSession.CurrentFloor.Monsters.RemoveAll(m => ReferenceEquals(m, monster));
            });

        Assert.AreEqual(3, currentFloor.Monsters.Count);
        Assert.AreEqual(3, originalEntrance.Monsters.Count);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert - all monsters were successfully processed.
        Assert.AreEqual(0, currentFloor.Monsters.Count);
        Assert.AreEqual(0, originalEntrance.Monsters.Count);

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);

        Assert.AreEqual(originalLevel + 1, player.Level);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        foreach (var monster in monsters)
        {
            Assert.IsTrue(monster.IngredientsLooted);
            Assert.IsTrue(monster.TreasureLooted);

            _lootService.Verify(
                l => l.LootMonster(
                    session,
                    monster,
                    false),
                Times.Once);
        }

        _lootService.Verify(
            l => l.LootMonster(
                session,
                It.IsAny<IMonster>(),
                false),
            Times.Exactly(3));

        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_NullSession_ThrowsArgumentNullException(
        bool generateRandomMap)
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() => _service.AdvanceToNextFloor(
                null!,
                generateRandomMap));

        // Assert
        Assert.AreEqual("session", exception.ParamName);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                It.IsAny<bool>(),
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                It.IsAny<bool>()),
            Times.Never);

        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_FloorGenerationThrows_DoesNotModifyPlayerOrSession()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var session = CreateSession(player, currentFloor);

        var monster = AddDefeatedMonster(currentFloor);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile))
            .Throws(new InvalidOperationException(
                "Simulated floor generation failure."));

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated floor generation failure");

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(player, session.Player);

        Assert.AreEqual(1, currentFloor.Monsters.Count);
        Assert.AreSame(monster, currentFloor.Monsters[0]);

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                It.IsAny<bool>()),
            Times.Never);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile),
            Times.Once);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        Assert.IsTrue(
            currentFloor.GetEntrance().Monsters.Contains(monster));

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_MissingEntrance_DoesNotModifyPlayerOrSession()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();

        var invalidFloor = new Floor(_randomProvider.Object, new Merchant(_itemFactory.Object))
        {
            Rooms =
            [
                new Room("Battle Room", "No entrance here.")
            ]
        };

        var monster = AddDefeatedMonster(currentFloor);
        var session = CreateSession(player, currentFloor);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalRoom = player.CurrentRoom;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile))
            .Returns(invalidFloor);

        // Act
        Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        // Assert
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(player, session.Player);

        Assert.IsTrue(currentFloor.Monsters.Contains(monster));

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                It.IsAny<bool>()),
            Times.Never);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile),
            Times.Once);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_LevelOverflow_DoesNotModifyPlayerOrSession()
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = int.MaxValue;

        var currentFloor = CreateFloor(player.Level);

        var session = CreateSession(
            player,
            currentFloor);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalRoom = player.CurrentRoom;

        // Act
        Assert.ThrowsException<OverflowException>(() => _service.AdvanceToNextFloor(session, false));

        // Assert
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                It.IsAny<bool>(),
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                It.IsAny<bool>()),
            Times.Never);

        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_LootThrows_DoesNotChangeCurrentFloor()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor(player.Level + 1);

        var monster = AddDefeatedMonster(currentFloor);

        var session = CreateSession(player, currentFloor);

        var originalLevel = player.Level;
        var originalRoom = player.CurrentRoom;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile))
            .Returns(nextFloor);

        _lootService
            .Setup(l => l.LootMonster(
                session,
                monster,
                false))
            .Throws(new InvalidOperationException(
                "Simulated loot failure."));

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated loot failure");

        // The floor transition was not committed.
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);

        // The monster remains on the previous floor.
        Assert.IsTrue(currentFloor.Monsters.Contains(monster));

        // Leveling must not occur when reward collection fails.
        Assert.AreEqual(originalLevel, player.Level);

        _lootService.Verify(
            l => l.LootMonster(session, monster, false),
            Times.Once);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile),
            Times.Once);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_Success_PreservesPlayerAndInventoryReferences()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor(player.Level + 1);

        var session = CreateSession(player, currentFloor);

        var originalPlayer = session.Player;
        var originalInventory = session.Player.Inventory;
        var originalItems = originalInventory.Items;
        var originalRunes = originalInventory.Runes;
        var originalIngredients = originalInventory.Ingredients;
        var originalLevel = player.Level;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert - same player and inventory instances.
        Assert.AreSame(originalPlayer, session.Player);
        Assert.AreSame(originalInventory, session.Player.Inventory);

        Assert.AreSame(originalItems, session.Player.Inventory.Items);
        Assert.AreSame(originalRunes, session.Player.Inventory.Runes);
        Assert.AreSame(
            originalIngredients,
            session.Player.Inventory.Ingredients);

        // Floor progression still completes normally.
        Assert.AreEqual(originalLevel + 1, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_LootFailureThenRetry_LevelsPlayerOnlyOnce()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor(player.Level + 1);

        var monster = AddDefeatedMonster(currentFloor);
        var session = CreateSession(player, currentFloor);

        var originalLevel = player.Level;
        var originalFloor = session.CurrentFloor;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile))
            .Returns(nextFloor);

        var lootAttempts = 0;

        _lootService
            .Setup(l => l.LootMonster(
                session,
                monster,
                false))
            .Callback(() =>
            {
                lootAttempts++;

                if (lootAttempts == 1)
                {
                    throw new InvalidOperationException(
                        "Simulated loot failure.");
                }
            });

        // Act - first attempt fails during reward collection.
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual(
            "Simulated loot failure.",
            exception.Message);

        Assert.AreEqual(1, lootAttempts);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        // Assert - the player was not leveled up.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.IsTrue(currentFloor.Monsters.Contains(monster));

        // Act - retry after the loot failure.
        _service.AdvanceToNextFloor(session, false);

        // Assert - exactly one level was awarded.
        Assert.AreEqual(originalLevel + 1, player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);

        Assert.AreSame(player, session.Player);
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(2, lootAttempts);

        _lootService.Verify(
            l => l.LootMonster(
                session,
                monster,
                false),
            Times.Exactly(2));

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                originalLevel + 1,
                false,
                false, _scalingProfile),
            Times.Exactly(2));

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Exactly(2));
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_CampaignLevel20_CompletesWithoutLevelingPlayer(
        bool generateRandomMap)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 20;

        var currentFloor = CreateFloor(20);

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign: true);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        Assert.IsTrue(session.IsFloorCleared);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        // Act
        _service.AdvanceToNextFloor(
            session,
            generateRandomMap);

        // Assert - campaign completed successfully.
        Assert.AreEqual(
            ExplorationStatus.Completed,
            session.Status);

        // Player remains at level 20.
        Assert.AreEqual(20, player.Level);
        Assert.AreEqual(originalLevel, player.Level);

        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());

        Assert.AreEqual(
            originalCapacity,
            player.Inventory.Capacity);

        // No floor transition occurred.
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);

        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(player, session.Player);

        // Floor 21 must never be generated.
        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                It.IsAny<bool>(),
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        // No monsters remain, so no loot calls are necessary.
        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                It.IsAny<bool>()),
            Times.Never);

        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Constructor_NullFloorFactory_ThrowsArgumentNullException()
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() =>
                new FloorProgressionService(
                    null!,
                    _lootService.Object, _floorProgressionLoggerMock.Object, _scalingServiceMock.Object));

        // Assert
        Assert.AreEqual(
            "floorFactory",
            exception.ParamName);

        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Constructor_NullLootService_ThrowsArgumentNullException()
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() =>
                new FloorProgressionService(
                    _floorFactoryMock.Object,
                    null!, _floorProgressionLoggerMock.Object, _scalingServiceMock.Object));

        // Assert
        Assert.AreEqual(
            "lootService",
            exception.ParamName);

        _floorFactoryMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_CompletedSession_ThrowsInvalidOperationException(
        bool generateRandomMap)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 20;

        var currentFloor = CreateFloor(20);

        var treasure = new Weapon
        {
            Name = "Uncollected Sword",
            Weight = 5M,
            Value = 100M
        };

        var monster = AddDefeatedMonster(
            currentFloor,
            "Defeated Goblin",
            treasure);

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign: true);

        session.End(ExplorationStatus.Completed);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;
        var originalItemCount = player.Inventory.Items.Count;

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.AdvanceToNextFloor(
                    session,
                    generateRandomMap));

        // Assert
        Assert.AreEqual(
            "The adventure is no longer running.",
            exception.Message);

        // Session remains completed.
        Assert.AreEqual(
            ExplorationStatus.Completed,
            session.Status);

        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(player, session.Player);

        // Player state remains unchanged.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        // Outstanding loot was not processed.
        Assert.IsTrue(currentFloor.Monsters.Contains(monster));

        Assert.IsTrue(
            currentFloor.GetEntrance().Monsters.Contains(monster));

        Assert.AreSame(treasure, monster.Treasure);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        VerifyNoProgressionCalls();
    }

    [DataTestMethod]
    [DataRow(ExplorationStatus.PlayerDead, true)]
    [DataRow(ExplorationStatus.PlayerDead, false)]
    [DataRow(ExplorationStatus.Quit, true)]
    [DataRow(ExplorationStatus.Quit, false)]
    public void AdvanceToNextFloor_NonRunningSession_ThrowsInvalidOperationException(
        ExplorationStatus status,
        bool isCampaign)
    {
        // Arrange
        var player = CreatePlayer();

        var currentFloor = CreateFloor(player.Level);

        var monster = AddDefeatedMonster(currentFloor);

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        session.End(status);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.AdvanceToNextFloor(
                    session,
                    false));

        // Assert
        Assert.AreEqual(
            "The adventure is no longer running.",
            exception.Message);

        Assert.AreEqual(status, session.Status);

        // Player progression remains unchanged.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(originalRoom, player.CurrentRoom);

        // Session and floor remain unchanged.
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(player, session.Player);

        Assert.IsTrue(currentFloor.Monsters.Contains(monster));

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        VerifyNoProgressionCalls();
    }

    [DataTestMethod]
    [DataRow(0, true)]
    [DataRow(0, false)]
    [DataRow(-1, true)]
    [DataRow(-1, false)]
    [DataRow(-100, true)]
    [DataRow(-100, false)]
    public void AdvanceToNextFloor_DefeatedPlayer_ThrowsInvalidOperationException(
        int currentHealth,
        bool isCampaign)
    {
        // Arrange
        var player = CreatePlayer();
        player.CurrentHealth = currentHealth;

        var currentFloor = CreateFloor(player.Level);

        var monster = AddDefeatedMonster(
            currentFloor,
            "Defeated Goblin",
            new Weapon
            {
                Name = "Uncollected Sword",
                Weight = 5M,
                Value = 10M
            });

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalRoom = player.CurrentRoom;
        var originalTreasure = monster.Treasure;

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        Assert.IsTrue(session.IsFloorCleared);
        Assert.IsTrue(player.CurrentHealth <= 0);

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.AdvanceToNextFloor(
                    session,
                    false));

        // Assert
        Assert.AreEqual(
            "A defeated player cannot advance.",
            exception.Message);

        // No player progression occurred.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);

        // The progression service does not end the session itself.
        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        // No outstanding rewards were collected.
        Assert.AreSame(originalTreasure, monster.Treasure);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        Assert.IsTrue(currentFloor.Monsters.Contains(monster));

        VerifyNoProgressionCalls();
    }

    [DataTestMethod]
    [DataRow(1, 1, false)]
    [DataRow(1, 100, false)]
    [DataRow(10, 1, false)]
    [DataRow(20, 1, false)]
    [DataRow(1, 1, true)]
    [DataRow(19, 100, true)]
    [DataRow(20, 1, true)]
    [DataRow(20, 100, true)]
    public void AdvanceToNextFloor_LivingMonstersRemain_ThrowsInvalidOperationException(
        int floorLevel,
        int monsterHealth,
        bool isCampaign)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = floorLevel;

        var currentFloor = CreateFloor(floorLevel);

        var defeatedMonster = AddDefeatedMonster(
            currentFloor,
            "Defeated Goblin",
            new Weapon
            {
                Name = "Goblin Sword",
                Weight = 5M,
                Value = 10M
            });

        var livingMonster = AddDefeatedMonster(
            currentFloor,
            "Living Goblin");

        livingMonster.CurrentHealth = monsterHealth;

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalRoom = player.CurrentRoom;
        var originalTreasure = defeatedMonster.Treasure;

        Assert.IsFalse(session.IsFloorCleared);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.AdvanceToNextFloor(
                    session,
                    false));

        // Assert
        Assert.AreEqual(
            "All monsters must be defeated before advancing.",
            exception.Message);

        // Player state remains unchanged.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);

        // Campaign must not be completed prematurely.
        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        // Both monsters remain present.
        Assert.AreEqual(2, currentFloor.Monsters.Count);

        Assert.AreEqual(
            2,
            currentFloor.GetEntrance().Monsters.Count);

        Assert.IsTrue(
            currentFloor.Monsters.Contains(defeatedMonster));

        Assert.IsTrue(
            currentFloor.Monsters.Contains(livingMonster));

        Assert.AreEqual(
            monsterHealth,
            livingMonster.CurrentHealth);

        // Even defeated monsters must not be automatically
        // looted during an invalid advancement request.
        Assert.AreSame(
            originalTreasure,
            defeatedMonster.Treasure);

        Assert.IsFalse(defeatedMonster.IngredientsLooted);
        Assert.IsFalse(defeatedMonster.TreasureLooted);

        Assert.IsFalse(livingMonster.IngredientsLooted);
        Assert.IsFalse(livingMonster.TreasureLooted);

        Assert.IsFalse(session.IsFloorCleared);

        VerifyNoProgressionCalls();
    }

    [DataTestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AdvanceToNextFloor_PlayerNotAtEntrance_ThrowsInvalidOperationException(
        bool isCampaign,
        bool useDifferentEntranceInstance)
    {
        // Arrange
        var player = CreatePlayer();

        var floorLevel = isCampaign ? 20 : player.Level;
        player.Level = floorLevel;

        var currentFloor = CreateFloor(floorLevel);
        var entrance = currentFloor.GetEntrance();

        var monster = AddDefeatedMonster(
            currentFloor,
            "Defeated Goblin",
            new Weapon
            {
                Name = "Goblin Sword",
                Weight = 5M,
                Value = 10M
            });

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        var otherRoom = new Room(
            useDifferentEntranceInstance
                ? "Entrance"
                : "Battle Room",
            "A room other than the actual entrance.");

        if (!useDifferentEntranceInstance)
        {
            currentFloor.Rooms.Add(otherRoom);
        }

        player.CurrentRoom = otherRoom;

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalTreasure = monster.Treasure;

        Assert.IsTrue(session.IsFloorCleared);

        Assert.AreNotSame(
            entrance,
            player.CurrentRoom);

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.AdvanceToNextFloor(
                    session,
                    false));

        // Assert
        Assert.AreEqual(
            "You must return to the entrance before advancing.",
            exception.Message);

        // Player remains in the original room.
        Assert.AreSame(otherRoom, player.CurrentRoom);

        Assert.AreSame(currentFloor, session.CurrentFloor);

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        // Even campaign floor 20 cannot be completed
        // from an incorrect room.
        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        // Monster and outstanding treasure remain available.
        Assert.IsTrue(currentFloor.Monsters.Contains(monster));
        Assert.IsTrue(entrance.Monsters.Contains(monster));

        Assert.AreSame(originalTreasure, monster.Treasure);

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        Assert.IsTrue(session.IsFloorCleared);

        VerifyNoProgressionCalls();
    }

    [DataTestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AdvanceToNextFloor_PlayerHasNoCurrentRoom_ThrowsInvalidOperationException(
        bool isCampaign,
        bool generateRandomMap)
    {
        // Arrange
        var player = CreatePlayer();

        var floorLevel = isCampaign ? 20 : player.Level;
        player.Level = floorLevel;

        var currentFloor = CreateFloor(floorLevel);

        var monster = AddDefeatedMonster(
            currentFloor,
            "Defeated Goblin");

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        player.CurrentRoom = null;

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalInventory = player.Inventory;

        Assert.IsNull(player.CurrentRoom);
        Assert.IsTrue(session.IsFloorCleared);

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.AdvanceToNextFloor(
                    session,
                    generateRandomMap));

        // Assert
        Assert.AreEqual(
            "You must return to the entrance before advancing.",
            exception.Message);

        // Player state remains unchanged.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalInventory, player.Inventory);

        Assert.IsNull(player.CurrentRoom);

        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(player, session.Player);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        // No monsters were removed or looted.
        Assert.AreEqual(1, currentFloor.Monsters.Count);

        Assert.IsTrue(
            currentFloor.Monsters.Contains(monster));

        Assert.IsTrue(
            currentFloor.GetEntrance().Monsters.Contains(monster));

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);

        VerifyNoProgressionCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_CampaignLevel19_AdvancesToLevel20(
        bool generateRandomMap)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 19;

        var currentFloor = CreateFloor(19);
        var nextFloor = CreateFloor(20);

        var monster = AddDefeatedMonster(
            currentFloor,
            "Floor 19 Goblin",
            new Weapon
            {
                Name = "Goblin Sword",
                Weight = 5M,
                Value = 50M
            });

        var originalTreasure = monster.Treasure;

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign: true);

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                20,
                true,
                generateRandomMap, _scalingProfile))
            .Returns(nextFloor);

        Assert.IsTrue(session.IsFloorCleared);

        // Act
        _service.AdvanceToNextFloor(
            session,
            generateRandomMap);

        // Assert
        Assert.AreEqual(20, player.Level);
        Assert.AreEqual(20, session.CurrentFloor.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        Assert.IsTrue(session.IsCampaign);

        // Reaching floor 20 does not complete the campaign.
        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        // Outstanding rewards from floor 19 were processed.
        _lootService.Verify(
            l => l.LootMonster(
                session,
                monster,
                false),
            Times.Once);

        // Physical treasure was left behind.
        Assert.AreSame(
            originalTreasure,
            monster.Treasure);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                20,
                true,
                generateRandomMap, _scalingProfile),
            Times.Once);

        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 20), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_CampaignLevel20_CollectsRemainingRewards(
        bool generateRandomMap)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 20;

        player.Inventory.Gold = 100M;

        var currentFloor = CreateFloor(20);
        var entrance = currentFloor.GetEntrance();

        var treasure = new Weapon
        {
            Name = "Final Boss Sword",
            Weight = 5M,
            Value = 200M
        };

        var boss = new BossMonster
        {
            Name = "Final Boss",
            Level = 20,
            CurrentHealth = 0,
            Treasure = treasure,
            Room = entrance
        };

        currentFloor.Monsters.Add(boss);
        entrance.Monsters.Add(boss);

        var monster = AddDefeatedMonster(
            currentFloor,
            "Final Floor Goblin");

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign: true);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalInventory = player.Inventory;
        var originalItemCount = player.Inventory.Items.Count;

        const decimal simulatedBossReward = 500M;

        _lootService
            .Setup(l => l.LootMonster(
                session,
                boss,
                false))
            .Callback(() =>
            {
                // Rewards must be collected before
                // the campaign is marked completed.
                Assert.AreEqual(
                    ExplorationStatus.Running,
                    session.Status);

                Assert.AreSame(
                    currentFloor,
                    session.CurrentFloor);

                Assert.AreEqual(20, player.Level);

                player.Inventory.Gold += simulatedBossReward;

                boss.GoldLooted = true;
                boss.IngredientsLooted = true;
            });

        _lootService
            .Setup(l => l.LootMonster(
                session,
                monster,
                false))
            .Callback(() =>
            {
                Assert.AreEqual(
                    ExplorationStatus.Running,
                    session.Status);

                monster.IngredientsLooted = true;
                monster.TreasureLooted = true;

                entrance.Monsters.Remove(monster);
                currentFloor.Monsters.Remove(monster);
            });

        // Act
        _service.AdvanceToNextFloor(
            session,
            generateRandomMap);

        // Assert - campaign completed.
        Assert.AreEqual(
            ExplorationStatus.Completed,
            session.Status);

        // The simulated boss reward was retained.
        Assert.AreEqual(
            originalGold + simulatedBossReward,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);

        // Physical treasure was not collected.
        Assert.IsFalse(boss.TreasureLooted);
        Assert.AreSame(treasure, boss.Treasure);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.IsFalse(
            player.Inventory.Items.Contains(treasure));

        // Completing the campaign does not level up the player.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        // Original floor and player instances are retained.
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);
        Assert.AreSame(player, session.Player);
        Assert.AreSame(originalInventory, player.Inventory);

        _lootService.Verify(
            l => l.LootMonster(
                session,
                boss,
                false),
            Times.Once);

        _lootService.Verify(
            l => l.LootMonster(
                session,
                monster,
                false),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        // Completing the campaign never generates floor 21.
        _floorFactoryMock.VerifyNoOtherCalls();

        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_AdventureLevel20_AdvancesToLevel21(
        bool generateRandomMap)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 20;

        var currentFloor = CreateFloor(20);
        var nextFloor = CreateFloor(21);

        var monster = AddDefeatedMonster(
            currentFloor,
            "Floor 20 Goblin");

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign: false);

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                21,
                false,
                generateRandomMap, _scalingProfile))
            .Returns(nextFloor);

        Assert.IsTrue(session.IsFloorCleared);
        Assert.IsFalse(session.IsCampaign);

        // Act
        _service.AdvanceToNextFloor(
            session,
            generateRandomMap);

        // Assert
        Assert.AreEqual(21, player.Level);
        Assert.AreEqual(21, session.CurrentFloor.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        // Adventure mode must continue beyond level 20.
        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        Assert.IsFalse(session.IsCampaign);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                21,
                false,
                generateRandomMap, _scalingProfile),
            Times.Once);

        _lootService.Verify(
            l => l.LootMonster(
                session,
                monster,
                false),
            Times.Once);

        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 21), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(21)]
    [DataRow(25)]
    [DataRow(50)]
    [DataRow(100)]
    public void AdvanceToNextFloor_AdventureBeyondLevel20_ContinuesProgression(
        int startingLevel)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = startingLevel;

        var originalFloor = CreateFloor(startingLevel);

        var session = CreateSession(
            player,
            originalFloor,
            isCampaign: false);

        var originalInventory = player.Inventory;

        const int numberOfAdvancements = 3;

        var generatedFloors = new Dictionary<int, Floor>();

        for (int offset = 1;
             offset <= numberOfAdvancements;
             offset++)
        {
            var nextLevel = startingLevel + offset;
            var nextFloor = CreateFloor(nextLevel);

            generatedFloors.Add(nextLevel, nextFloor);

            _floorFactoryMock
                .Setup(f => f.CreateFloor(
                    nextLevel,
                    false,
                    false, _scalingProfile))
                .Returns(nextFloor);
        }

        // Act
        for (int offset = 1;
             offset <= numberOfAdvancements;
             offset++)
        {
            var expectedLevel = startingLevel + offset;
            var previousFloor = session.CurrentFloor;

            _service.AdvanceToNextFloor(session, false);

            // Assert each individual transition.
            Assert.AreEqual(
                expectedLevel,
                player.Level);

            Assert.AreEqual(
                expectedLevel,
                session.CurrentFloor.Level);

            Assert.AreSame(
                generatedFloors[expectedLevel],
                session.CurrentFloor);

            Assert.AreNotSame(
                previousFloor,
                session.CurrentFloor);

            Assert.AreSame(
                session.CurrentFloor.GetEntrance(),
                player.CurrentRoom);

            Assert.AreEqual(
                ExplorationStatus.Running,
                session.Status);

            Assert.IsFalse(session.IsCampaign);

            Assert.AreSame(player, session.Player);

            Assert.AreSame(
                originalInventory,
                player.Inventory);
        }

        // Assert final progression.
        Assert.AreEqual(
            startingLevel + numberOfAdvancements,
            player.Level);

        foreach (var level in generatedFloors.Keys)
        {
            _floorFactoryMock.Verify(
                f => f.CreateFloor(
                    level,
                    false,
                    false, _scalingProfile),
                Times.Once);
        }

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                false,
                false, _scalingProfile),
            Times.Exactly(numberOfAdvancements));

        _floorFactoryMock.VerifyNoOtherCalls();

        // All test floors were empty.
        _lootService.VerifyNoOtherCalls();

        foreach (var level in generatedFloors.Keys)
            _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, level), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AdvanceToNextFloor_PreservesStarterPackStatus(
        bool hasReceivedStarterPack,
        bool isCampaign)
    {
        // Arrange
        var player = CreatePlayer();
        var originalLevel = player.Level;

        var currentFloor = CreateFloor(originalLevel);
        var nextFloor = CreateFloor(originalLevel + 1);

        currentFloor.Merchant.HasReceivedStarterPack =
            hasReceivedStarterPack;

        // Deliberately use the opposite value to prove
        // progression overwrites the generated floor's flag.
        nextFloor.Merchant.HasReceivedStarterPack =
            !hasReceivedStarterPack;

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                isCampaign,
                false, _scalingProfile))
            .Returns(nextFloor);

        Assert.AreNotEqual(
            currentFloor.Merchant.HasReceivedStarterPack,
            nextFloor.Merchant.HasReceivedStarterPack);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.AreEqual(
            hasReceivedStarterPack,
            nextFloor.Merchant.HasReceivedStarterPack);

        Assert.AreEqual(
            hasReceivedStarterPack,
            session.CurrentFloor.Merchant.HasReceivedStarterPack);

        // The previous floor's flag was not modified.
        Assert.AreEqual(
            hasReceivedStarterPack,
            currentFloor.Merchant.HasReceivedStarterPack);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreEqual(
            originalLevel + 1,
            player.Level);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                originalLevel + 1,
                isCampaign,
                false, _scalingProfile),
            Times.Once);

        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, originalLevel + 1), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AdvanceToNextFloor_PassesRandomMapPreferenceToFactory(
        bool isCampaign,
        bool generateRandomMap)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 5;

        var currentFloor = CreateFloor(5);
        var nextFloor = CreateFloor(6);

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                6,
                isCampaign,
                generateRandomMap, _scalingProfile))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(
            session,
            generateRandomMap);

        // Assert - exact requested parameters.
        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                6,
                isCampaign,
                generateRandomMap, _scalingProfile),
            Times.Once);

        // The map preference must not be inverted.
        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                6,
                isCampaign,
                !generateRandomMap, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        // The campaign flag must not be inverted.
        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                6,
                !isCampaign,
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _floorFactoryMock.VerifyNoOtherCalls();

        Assert.AreEqual(6, player.Level);
        Assert.AreEqual(6, session.CurrentFloor.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        Assert.AreEqual(
            isCampaign,
            session.IsCampaign);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 6), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AdvanceToNextFloor_CollectsRewardsBeforeLevelingPlayer(
        bool isCampaign)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 5;

        var currentFloor = CreateFloor(5);
        var nextFloor = CreateFloor(6);

        var firstMonster = AddDefeatedMonster(
            currentFloor);

        var secondMonster = AddDefeatedMonster(
            currentFloor,
            "Orc");

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalCapacity = player.Inventory.Capacity;

        var floorGenerated = false;
        var monstersProcessed = 0;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                isCampaign,
                false, _scalingProfile))
            .Callback(() =>
            {
                Assert.AreEqual(originalLevel, player.Level);

                floorGenerated = true;
            })
            .Returns(nextFloor);

        _lootService
            .Setup(l => l.LootMonster(
                session,
                It.IsAny<IMonster>(),
                false))
            .Callback<GameSession, IMonster, bool>((currentSession, _, _) =>
            {
                // Floor generation must already be complete.
                Assert.IsTrue(floorGenerated);

                // Player progression must not have occurred.
                Assert.AreEqual(
                    originalLevel,
                    player.Level);

                Assert.AreEqual(
                    originalHealth,
                    player.CurrentHealth);

                Assert.AreEqual(
                    originalMaxHealth,
                    player.MaxHealth);

                Assert.AreEqual(
                    originalCapacity,
                    player.Inventory.Capacity);

                Assert.AreEqual(
                    ExplorationStatus.Running,
                    currentSession.Status);

                monstersProcessed++;
            });

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.IsTrue(floorGenerated);
        Assert.AreEqual(2, monstersProcessed);

        Assert.AreEqual(
            originalLevel + 1,
            player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        _lootService.Verify(
            l => l.LootMonster(
                session,
                firstMonster,
                false),
            Times.Once);

        _lootService.Verify(
            l => l.LootMonster(
                session,
                secondMonster,
                false),
            Times.Once);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                originalLevel + 1,
                isCampaign,
                false, _scalingProfile),
            Times.Once);

        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 6), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_CollectsRewardsBeforeChangingCurrentFloor(
        bool currentFloorIsBossOnly)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 10;

        var currentFloor = new Floor(_randomProvider.Object, new Merchant(_itemFactory.Object))
        {
            Level = 10,
            IsBossOnlyFloor = currentFloorIsBossOnly,
            Rooms =
            [
                new Room(
                    "Entrance",
                    "Current floor entrance.")
            ]
        };

        var nextFloor = new Floor(_randomProvider.Object, new Merchant(_itemFactory.Object))
        {
            Level = 11,
            IsBossOnlyFloor = !currentFloorIsBossOnly,
            Rooms =
            [
                new Room(
                    "Entrance",
                    "Next floor entrance.")
            ]
        };

        var originalEntrance = currentFloor.GetEntrance();

        var boss = new BossMonster
        {
            Name = "Defeated Boss",
            Level = 10,
            CurrentHealth = 0,
            Room = originalEntrance
        };

        currentFloor.Monsters.Add(boss);
        originalEntrance.Monsters.Add(boss);

        var session = CreateSession(
            player,
            currentFloor);

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                11,
                false,
                false, _scalingProfile))
            .Returns(nextFloor);

        var rewardCollected = false;

        _lootService
            .Setup(l => l.LootMonster(
                session,
                boss,
                false))
            .Callback(() =>
            {
                // Loot must use the previous floor.
                Assert.AreSame(
                    currentFloor,
                    session.CurrentFloor);

                Assert.AreSame(
                    originalEntrance,
                    player.CurrentRoom);

                Assert.AreEqual(
                    currentFloorIsBossOnly,
                    session.CurrentFloor.IsBossOnlyFloor);

                Assert.AreEqual(
                    10,
                    session.CurrentFloor.Level);

                Assert.IsTrue(
                    session.CurrentFloor.Monsters.Contains(boss));

                rewardCollected = true;
            });

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.IsTrue(rewardCollected);

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreNotSame(currentFloor.Merchant, nextFloor.Merchant);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        Assert.AreEqual(
            !currentFloorIsBossOnly,
            session.CurrentFloor.IsBossOnlyFloor);

        Assert.AreEqual(11, player.Level);
        Assert.AreEqual(11, session.CurrentFloor.Level);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        _lootService.Verify(
            l => l.LootMonster(
                session,
                boss,
                false),
            Times.Once);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                11,
                false,
                false, _scalingProfile),
            Times.Once);

        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 11), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_MultipleMonsters_CollectsAllRewardsExactlyOnce(
        bool isCampaign)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 10;

        var currentFloor = CreateFloor(10);
        var nextFloor = CreateFloor(11);


        var battleRoom = new Room(
            "Battle Room",
            "Contains defeated monsters.");

        var bossRoom = new Room(
            "Boss Room",
            "Contains the defeated boss.");

        currentFloor.Rooms.Add(battleRoom);
        currentFloor.Rooms.Add(bossRoom);

        AddDefeatedMonster(currentFloor);

        var orc = new Monster
        {
            Name = "Orc",
            CurrentHealth = 0,
            Room = battleRoom,
            Treasure = new Weapon
            {
                Name = "Orc Sword",
                Weight = 5M,
                Value = 50M
            }
        };

        var elite = new EliteMonster
        {
            Name = "Elite Skeleton",
            CurrentHealth = 0,
            Room = battleRoom,
            Treasure = new Armor
            {
                Name = "Skeleton Armor",
                Weight = 5M,
                Value = 75M
            }
        };

        var boss = new BossMonster
        {
            Name = "Dungeon Boss",
            Level = 10,
            CurrentHealth = 0,
            Room = bossRoom,
            Treasure = new Valuable
            {
                Name = "Boss Ruby",
                Weight = 1M,
                Value = 100M
            }
        };

        battleRoom.Monsters.Add(orc);
        battleRoom.Monsters.Add(elite);
        bossRoom.Monsters.Add(boss);

        currentFloor.Monsters.Add(orc);
        currentFloor.Monsters.Add(elite);
        currentFloor.Monsters.Add(boss);

        // The next floor contains a living monster.
        var nextFloorMonster = AddDefeatedMonster(
            nextFloor,
            "Next Floor Goblin");

        nextFloorMonster.CurrentHealth = 100;

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        var originalMonsters = currentFloor.Monsters.ToList();

        var originalItemCount = player.Inventory.Items.Count;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                11,
                isCampaign,
                false, _scalingProfile))
            .Returns(nextFloor);

        Assert.IsTrue(session.IsFloorCleared);
        Assert.AreEqual(4, originalMonsters.Count);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert - every previous-floor monster was processed.
        foreach (var monster in originalMonsters)
        {
            _lootService.Verify(
                l => l.LootMonster(
                    session,
                    monster,
                    false),
                Times.Once);
        }

        // Physical treasure must never be automatically collected.
        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>(),
                true),
            Times.Never);

        // Next-floor monsters must not be processed.
        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                nextFloorMonster,
                It.IsAny<bool>()),
            Times.Never);

        _lootService.Verify(
            l => l.LootMonster(
                session,
                It.IsAny<IMonster>(),
                false),
            Times.Exactly(4));

        _lootService.VerifyNoOtherCalls();

        // Player progressed to the next floor.
        Assert.AreEqual(11, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreNotSame(currentFloor.Merchant, nextFloor.Merchant);

        Assert.AreSame(
            nextFloor.GetEntrance(),
            player.CurrentRoom);

        // The next floor remains uncleared.
        Assert.IsFalse(session.IsFloorCleared);

        Assert.AreEqual(
            100,
            nextFloorMonster.CurrentHealth);

        Assert.IsFalse(nextFloorMonster.IngredientsLooted);
        Assert.IsFalse(nextFloorMonster.TreasureLooted);

        Assert.IsTrue(
            nextFloor.Monsters.Contains(nextFloorMonster));

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                11,
                isCampaign,
                false, _scalingProfile),
            Times.Once);

        _floorFactoryMock.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 11), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_PartialRewardFailure_PreservesCurrentFloorAndUncollectedTreasure(
        bool isCampaign)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 10;
        player.Inventory.Gold = 100.75M;

        var currentFloor = CreateFloor(10);
        var nextFloor = CreateFloor(11);

        var entrance = currentFloor.GetEntrance();

        var battleRoom = new Room(
            "Battle Room",
            "Contains defeated monsters.");

        currentFloor.Rooms.Add(battleRoom);

        var bossTreasure = new Weapon
        {
            Name = "Boss Sword",
            Weight = 5M,
            Value = 100M
        };

        var boss = new BossMonster
        {
            Name = "Defeated Boss",
            Level = 10,
            CurrentHealth = 0,
            Affinity = ElementType.Ice,
            ThreatLevel = ThreatLevel.Boss,
            AttackElement = null,
            Treasure = bossTreasure,
            Room = battleRoom
        };

        var secondTreasure = new Armor
        {
            Name = "Goblin Armor",
            Weight = 5M,
            Value = 50M
        };

        var secondMonster = new Monster
        {
            Name = "Fire Goblin",
            Level = 10,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Low,
            Treasure = secondTreasure,
            Room = battleRoom
        };

        var thirdTreasure = new Valuable
        {
            Name = "Ice Ruby",
            Weight = 1M,
            Value = 25M
        };

        var thirdMonster = new Monster
        {
            Name = "Ice Goblin",
            Level = 10,
            CurrentHealth = 0,
            Affinity = ElementType.Ice,
            AttackElement = ElementType.Ice,
            ThreatLevel = ThreatLevel.Low,
            Treasure = thirdTreasure,
            Room = battleRoom
        };

        var monsters = new[]
        {
            boss,
            secondMonster,
            thirdMonster
        };

        battleRoom.Monsters.AddRange(monsters);
        currentFloor.Monsters.AddRange(monsters);

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign);

        var monsterDropDao = new Mock<IMonsterDropDao>();
        monsterDropDao.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Ice, ThreatLevel.Boss)).Returns([]);

        var lootService = new LootService(
            monsterDropDao.Object,
            _randomProvider.Object, _lootLoggerMock.Object);

        var service = new FloorProgressionService(
            _floorFactoryMock.Object,
            lootService, _floorProgressionLoggerMock.Object, _scalingServiceMock.Object);

        var expectedException = new InvalidOperationException(
            "Simulated ingredient lookup failure.");

        monsterDropDao
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low))
            .Throws(expectedException);

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                11,
                isCampaign,
                false, _scalingProfile))
            .Returns(nextFloor);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalCapacity = player.Inventory.Capacity;
        var originalGold = player.Inventory.Gold;
        var originalInventory = player.Inventory;
        var originalItemCount = player.Inventory.Items.Count;
        var originalIngredientCount =
            player.Inventory.Ingredients.Count;

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                service.AdvanceToNextFloor(
                    session,
                    false));

        // Assert - the original failure is propagated.
        Assert.AreSame(expectedException, exception);

        // The first monster's gold reward was committed.
        Assert.AreEqual(
            originalGold + 150M,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        // Physical treasure was not discarded.
        Assert.AreSame(bossTreasure, boss.Treasure);
        Assert.AreSame(secondTreasure, secondMonster.Treasure);
        Assert.AreSame(thirdTreasure, thirdMonster.Treasure);

        // Second monster's reward processing failed.
        Assert.IsFalse(secondMonster.IngredientsLooted);
        Assert.IsFalse(secondMonster.TreasureLooted);

        // Third monster was never processed.
        Assert.IsFalse(thirdMonster.IngredientsLooted);
        Assert.IsFalse(thirdMonster.TreasureLooted);

        // Player progression remains unchanged.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        Assert.AreEqual(
            originalIngredientCount,
            player.Inventory.Ingredients.Count);

        // The old floor remains active and accessible.
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);

        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        Assert.IsTrue(session.IsFloorCleared);

        Assert.AreEqual(3, currentFloor.Monsters.Count);
        Assert.AreEqual(3, battleRoom.Monsters.Count);

        foreach (var monster in monsters)
        {
            Assert.IsTrue(
                currentFloor.Monsters.Contains(monster));

            Assert.IsTrue(
                battleRoom.Monsters.Contains(monster));
        }

        // The first boss lookup succeeded, the second failed, and the third was never reached.
        monsterDropDao.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Ice, ThreatLevel.Boss),
            Times.Once());
        monsterDropDao.Verify(
            d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Low),
            Times.Once);

        monsterDropDao.VerifyNoOtherCalls();

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                11,
                isCampaign,
                false, _scalingProfile),
            Times.Once);

        _floorFactoryMock.VerifyNoOtherCalls();

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 11), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_FinalCampaignRewardCollectionFails_DoesNotCompleteSession(
        bool generateRandomMap)
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 20;

        var currentFloor = CreateFloor(20);
        var entrance = currentFloor.GetEntrance();

        var treasure = new Weapon
        {
            Name = "Final Boss Sword",
            Weight = 5M,
            Value = 200M
        };

        var boss = new BossMonster
        {
            Name = "Final Boss",
            Level = 20,
            CurrentHealth = 0,
            Treasure = treasure,
            Room = entrance
        };

        currentFloor.Monsters.Add(boss);
        entrance.Monsters.Add(boss);

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign: true);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalCapacity = player.Inventory.Capacity;
        var originalGold = player.Inventory.Gold;
        var originalInventory = player.Inventory;
        var originalItemCount = player.Inventory.Items.Count;

        var expectedException = new InvalidOperationException(
            "Simulated final campaign reward failure.");

        _lootService
            .Setup(l => l.LootMonster(
                session,
                boss,
                false))
            .Throws(expectedException);

        Assert.IsTrue(session.IsFloorCleared);

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.AdvanceToNextFloor(
                    session,
                    generateRandomMap));

        // Assert
        Assert.AreSame(expectedException, exception);

        // Campaign must remain retryable.
        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        Assert.IsTrue(session.IsCampaign);
        Assert.IsTrue(session.IsFloorCleared);

        // Player state remains unchanged.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);
        Assert.AreEqual(originalGold, player.Inventory.Gold);

        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        // No floor or room transition occurred.
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);

        // Boss and treasure remain available.
        Assert.IsTrue(currentFloor.Monsters.Contains(boss));
        Assert.IsTrue(entrance.Monsters.Contains(boss));

        Assert.AreSame(treasure, boss.Treasure);

        Assert.IsFalse(boss.GoldLooted);
        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        _lootService.Verify(
            l => l.LootMonster(
                session,
                boss,
                false),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        // Neither successful nor failed campaign completion
        // should attempt to generate floor 21.
        _floorFactoryMock.VerifyNoOtherCalls();

        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AdvanceToNextFloor_FinalCampaignRewardFailureThenRetry_CompletesSuccessfully(
        bool generateRandomMap)
    {
        // Arrange
        var player = CreatePlayer();

        player.Level = 20;
        player.Inventory.Gold = 100.75M;

        var currentFloor = CreateFloor(20);
        var entrance = currentFloor.GetEntrance();

        var bossRoom = new Room(
            "Boss Room",
            "The final boss's chamber.");

        currentFloor.Rooms.Add(bossRoom);

        var treasure = new Weapon
        {
            Name = "Final Boss Sword",
            Weight = 5M,
            Value = 200M
        };

        var boss = new BossMonster
        {
            Name = "Final Boss",
            Level = 20,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Treasure = treasure,
            Room = bossRoom
        };

        currentFloor.Monsters.Add(boss);
        bossRoom.Monsters.Add(boss);

        var session = CreateSession(
            player,
            currentFloor,
            isCampaign: true);

        var ingredient = new Ingredient
        {
            Id = 100,
            Name = "Final Boss Core",
            ComponentType = ComponentType.Core
        };

        var drop = new MonsterDrop
        {
            Element = ElementType.Fire,
            ThreatLevel = ThreatLevel.Boss,
            Ingredient = ingredient,
            IngredientId = ingredient.Id,
            DropRate = 100M
        };

        var monsterDropDao = new Mock<IMonsterDropDao>();

        monsterDropDao
            .SetupSequence(d =>
                d.GetDropsByElementTypeAndThreatLevel(
                    ElementType.Fire,
                    ThreatLevel.Boss))
            .Throws(new InvalidOperationException(
                "Simulated final boss ingredient failure."))
            .Returns([drop]);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.0);

        _randomProvider.Invocations.Clear();

        var lootService = new LootService(
            monsterDropDao.Object,
            _randomProvider.Object, _lootLoggerMock.Object);

        var service = new FloorProgressionService(
            _floorFactoryMock.Object,
            lootService, _floorProgressionLoggerMock.Object, _scalingServiceMock.Object);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalCapacity = player.Inventory.Capacity;
        var originalGold = player.Inventory.Gold;
        var originalInventory = player.Inventory;
        var originalItemCount = player.Inventory.Items.Count;

        const decimal expectedGoldReward = 500M;

        // First attempt - gold succeeds, ingredients fail.
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                service.AdvanceToNextFloor(
                    session,
                    generateRandomMap));

        StringAssert.Contains(
            exception.Message,
            "Simulated final boss ingredient failure.");

        // Gold was awarded exactly once.
        Assert.AreEqual(
            originalGold + expectedGoldReward,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);

        // Ingredient and physical treasure processing
        // remain incomplete.
        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);

        Assert.IsFalse(
            player.Inventory.Ingredients.Any(i => i.IngredientId == ingredient.Id));

        // Campaign remains running.
        Assert.AreEqual(
            ExplorationStatus.Running,
            session.Status);

        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);

        Assert.IsTrue(currentFloor.Monsters.Contains(boss));
        Assert.IsTrue(bossRoom.Monsters.Contains(boss));

        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Never);

        // Act - retry campaign completion.
        service.AdvanceToNextFloor(
            session,
            generateRandomMap);

        // Assert - campaign completed successfully.
        Assert.AreEqual(
            ExplorationStatus.Completed,
            session.Status);

        Assert.IsTrue(session.IsCampaign);
        Assert.IsTrue(session.IsFloorCleared);

        // Gold must not be duplicated.
        Assert.AreEqual(
            originalGold + expectedGoldReward,
            player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);

        // Ingredient was awarded exactly once.
        var inventoryIngredient = player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredient.Id);

        Assert.AreEqual(
            1,
            inventoryIngredient.Quantity);

        Assert.IsTrue(boss.IngredientsLooted);

        // Physical treasure was not automatically collected.
        Assert.IsFalse(boss.TreasureLooted);

        Assert.AreSame(treasure, boss.Treasure);

        Assert.IsFalse(
            player.Inventory.Items.Contains(treasure));

        Assert.AreEqual(
            originalItemCount,
            player.Inventory.Items.Count);

        // Player did not level up or change floors.
        Assert.AreEqual(20, player.Level);
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        // The completed session cannot be advanced again.
        var completedException =
            Assert.ThrowsException<InvalidOperationException>(() =>
                service.AdvanceToNextFloor(
                    session,
                    generateRandomMap));

        Assert.AreEqual(
            "The adventure is no longer running.",
            completedException.Message);

        // No duplicate rewards after the rejected request.
        Assert.AreEqual(
            originalGold + expectedGoldReward,
            player.Inventory.Gold);

        Assert.AreEqual(
            1,
            inventoryIngredient.Quantity);

        Assert.AreEqual(
            ExplorationStatus.Completed,
            session.Status);

        // One failed lookup and one successful lookup.
        monsterDropDao.Verify(
            d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire,
                ThreatLevel.Boss),
            Times.Exactly(2));

        monsterDropDao.VerifyNoOtherCalls();

        // Only the successful lookup generated a drop roll.
        _randomProvider.Verify(
            r => r.NextDouble(),
            Times.Once);

        // Floor 21 was never requested.
        _floorFactoryMock.VerifyNoOtherCalls();

        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Constructor_NullScalingService_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new FloorProgressionService(_floorFactoryMock.Object, _lootService.Object,
                _floorProgressionLoggerMock.Object, null!));
        Assert.AreEqual("monsterScalingProfileService", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new FloorProgressionService(_floorFactoryMock.Object, _lootService.Object, null!,
                _scalingServiceMock.Object));
        Assert.AreEqual("logger", exception.ParamName);
    }

    [TestMethod]
    public void AdvanceToNextFloor_ScalingFailureThenRetry_PreservesStateAndAdvancesOnce()
    {
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor(2);
        var monster = AddDefeatedMonster(currentFloor);
        var session = CreateSession(player, currentFloor);
        var originalInventory = player.Inventory;
        var originalRoom = player.CurrentRoom;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var failure = new InvalidOperationException("Scaling profile creation failed.");

        _scalingServiceMock.SetupSequence(s => s.CreateProfileAtLevel(player, 2)).Throws(failure)
            .Returns(_scalingProfile);
        _floorFactoryMock.Setup(f => f.CreateFloor(2, false, false, _scalingProfile)).Returns(nextFloor);

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreSame(failure, exception);
        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        Assert.IsTrue(currentFloor.Monsters.Contains(monster));
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 2), Times.Once());

        _service.AdvanceToNextFloor(session, false);

        Assert.AreEqual(2, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 2), Times.Exactly(2));
        _floorFactoryMock.Verify(f => f.CreateFloor(2, false, false, _scalingProfile), Times.Once());
        _lootService.Verify(l => l.LootMonster(session, monster, false), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AdvanceToNextFloor_ConsecutiveAdvancements_UsesProjectedProfileForEachLevel(bool isCampaign,
        bool randomMap)
    {
        var player = CreatePlayer();
        var firstFloor = CreateFloor();
        var secondFloor = CreateFloor(2);
        var thirdFloor = CreateFloor(3);
        var session = CreateSession(player, firstFloor, isCampaign);
        var secondProfile = new MonsterScalingProfile(20, 70);
        var thirdProfile = new MonsterScalingProfile(30, 90);

        _scalingServiceMock.Setup(s => s.CreateProfileAtLevel(player, 2)).Returns(() =>
        {
            Assert.AreEqual(1, player.Level);
            Assert.AreSame(firstFloor, session.CurrentFloor);
            return secondProfile;
        });
        _scalingServiceMock.Setup(s => s.CreateProfileAtLevel(player, 3)).Returns(() =>
        {
            Assert.AreEqual(2, player.Level);
            Assert.AreSame(secondFloor, session.CurrentFloor);
            return thirdProfile;
        });
        _floorFactoryMock.Setup(f => f.CreateFloor(2, isCampaign, randomMap, secondProfile)).Returns(secondFloor);
        _floorFactoryMock.Setup(f => f.CreateFloor(3, isCampaign, randomMap, thirdProfile)).Returns(thirdFloor);

        _service.AdvanceToNextFloor(session, randomMap);
        Assert.AreEqual(2, player.Level);
        Assert.AreSame(secondFloor, session.CurrentFloor);
        _service.AdvanceToNextFloor(session, randomMap);

        Assert.AreEqual(3, player.Level);
        Assert.AreSame(thirdFloor, session.CurrentFloor);
        Assert.AreSame(thirdFloor.GetEntrance(), player.CurrentRoom);
        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 2), Times.Once());
        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 3), Times.Once());
        _floorFactoryMock.Verify(f => f.CreateFloor(2, isCampaign, randomMap, secondProfile), Times.Once());
        _floorFactoryMock.Verify(f => f.CreateFloor(3, isCampaign, randomMap, thirdProfile), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }

    // Additional progression boundary and exception-safety tests.

    [TestMethod]
    public void AdvanceToNextFloor_SameNamedEntranceFromAnotherFloor_IsRejected()
    {
        var player = CreatePlayer();
        var floor = CreateFloor();
        var session = CreateSession(player, floor);
        var foreignEntrance = CreateFloor().GetEntrance();
        player.CurrentRoom = foreignEntrance;

        var error = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual("You must return to the entrance before advancing.", error.Message);
        Assert.AreSame(foreignEntrance, player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, player.Level);
        VerifyNoProgressionCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_PlayerAndFloorLevelsDiffer_UsesPlayerLevelForNextFloor()
    {
        var player = CreatePlayer();
        player.Level = 5;
        var floor = CreateFloor(3);
        var session = CreateSession(player, floor);
        var nextFloor = CreateFloor(6);
        _floorFactoryMock.Setup(f => f.CreateFloor(6, false, true, _scalingProfile)).Returns(nextFloor);

        _service.AdvanceToNextFloor(session, true);

        Assert.AreEqual(6, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 6), Times.Once());
        _floorFactoryMock.Verify(f => f.CreateFloor(6, false, true, _scalingProfile), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_CampaignBeyondFinalFloor_CompletesWithoutGeneratingAnotherFloor()
    {
        var player = CreatePlayer();
        player.Level = 21;
        var floor = CreateFloor(21);
        var monster = AddDefeatedMonster(floor);
        var session = CreateSession(player, floor, true);

        _service.AdvanceToNextFloor(session, true);

        Assert.AreEqual(ExplorationStatus.Completed, session.Status);
        Assert.AreEqual(21, player.Level);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);
        _lootService.Verify(l => l.LootMonster(session, monster, false), Times.Once());
        _lootService.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_LevelUpThrowsAfterRewards_DoesNotCommitFloorOrIncreaseLevel()
    {
        var player = CreatePlayer();
        player.MaxHealth = int.MaxValue;
        var floor = CreateFloor();
        var monster = AddDefeatedMonster(floor);
        var session = CreateSession(player, floor);
        var entrance = floor.GetEntrance();
        var nextFloor = CreateFloor(2);
        var originalHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        _floorFactoryMock.Setup(f => f.CreateFloor(2, false, false, _scalingProfile)).Returns(nextFloor);

        Assert.ThrowsException<OverflowException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(int.MaxValue, player.MaxHealth);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 2), Times.Once());
        _floorFactoryMock.Verify(f => f.CreateFloor(2, false, false, _scalingProfile), Times.Once());
        _lootService.Verify(l => l.LootMonster(session, monster, false), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_PreservesMerchantProgressWithoutSharingStockOrRefreshPrice()
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 5;

        var currentFloor = CreateFloor(5);
        var nextFloor = CreateFloor(6);

        var currentMerchant = currentFloor.Merchant;
        var nextMerchant = nextFloor.Merchant;

        var currentItem = new Weapon
        {
            Name = "Current Floor Sword"
        };

        var nextItem = new Weapon
        {
            Name = "Next Floor Sword"
        };

        _itemFactory.Setup(f => f.CreateMerchantItems(5)).Returns([currentItem]);
        _itemFactory.Setup(f => f.CreateMerchantItems(6)).Returns([nextItem]);

        currentMerchant.HasMetMerchant = true;
        currentMerchant.HasReceivedStarterPack = true;

        currentMerchant.UpdateMerchantItems(currentFloor.Level);
        currentMerchant.RefreshMerchantStock(currentFloor.Level);
        currentMerchant.RefreshMerchantStock(currentFloor.Level);

        nextMerchant.UpdateMerchantItems(nextFloor.Level);

        var session = CreateSession(player, currentFloor);

        _floorFactoryMock.Setup(f => f.CreateFloor(6, false, false, _scalingProfile)).Returns(nextFloor);

        Assert.AreNotSame(currentMerchant, nextMerchant);
        Assert.AreEqual(60, currentMerchant.StockRefreshPrice(currentFloor.Level));
        Assert.AreEqual(17, nextMerchant.StockRefreshPrice(nextFloor.Level));

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert - persistent merchant state was transferred.
        Assert.IsTrue(nextMerchant.HasMetMerchant);
        Assert.IsTrue(nextMerchant.HasReceivedStarterPack);

        // Merchant instances remain independent.
        Assert.AreNotSame(currentMerchant, nextMerchant);

        // Refresh price remains specific to each floor.
        Assert.AreEqual(60, currentMerchant.StockRefreshPrice(currentFloor.Level));
        Assert.AreEqual(17, nextMerchant.StockRefreshPrice(nextFloor.Level));

        // Merchant stock remains specific to each floor.
        Assert.AreEqual(1, currentMerchant.GetMerchantItems().Count);
        Assert.AreEqual(1, nextMerchant.GetMerchantItems().Count);

        Assert.AreSame(currentItem, currentMerchant.GetMerchantItems().Single());
        Assert.AreSame(nextItem, nextMerchant.GetMerchantItems().Single());

        Assert.IsFalse(nextMerchant.GetMerchantItems().Contains(currentItem));
        Assert.IsFalse(currentMerchant.GetMerchantItems().Contains(nextItem));

        // Progression completed normally.
        Assert.AreEqual(6, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(player, 6), Times.Once());
        _floorFactoryMock.Verify(f => f.CreateFloor(6, false, false, _scalingProfile), Times.Once());

        _scalingServiceMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }
}