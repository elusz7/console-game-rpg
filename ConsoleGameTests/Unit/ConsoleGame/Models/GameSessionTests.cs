using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Enums;
using ConsoleGameEntities.Models.Monsters;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Models;

[TestClass]
public class GameSessionTests
{
    private readonly Mock<IItemFactory> _itemFactory = new();
    private readonly Mock<IRandomProvider> _randomProvider = new();
    private Merchant _merchant = null!;

    [TestInitialize]
    public void Setup()
    {
        _merchant = new Merchant(_itemFactory.Object);
    }

    // Creates a player with the dependencies required by Player.Initialize().
    private static Player CreatePlayer()
    {
        var player = new Player
        {
            Name = "Test Player",
            Archetype = new Archetype
            {
                Name = "Warrior",
                HealthBase = 10,
                ArchetypeType = ModelEnums.ArchetypeType.Martial
            }
        };

        // Initialize the player's health and inventory.
        player.Initialize();

        return player;
    }

    [TestMethod]
    public void IsFloorCleared_WhenLivingMonsterExists_ReturnsFalse()
    {
        // Arrange
        var floor = new Floor(_randomProvider.Object, _merchant);

        // Add a living monster to the floor.
        floor.Monsters.Add(new Monster
        {
            Name = "Goblin",
            CurrentHealth = 10
        });

        var session = new GameSession(CreatePlayer(), floor, false);

        // Act
        var isFloorCleared = session.IsFloorCleared;

        // Assert
        Assert.IsFalse(isFloorCleared);
    }

    [TestMethod]
    public void IsFloorCleared_WhenNoLivingMonstersExist_ReturnsTrue()
    {
        // Arrange
        var floor = new Floor(_randomProvider.Object, _merchant);

        // Add a defeated monster to confirm dead monsters don't prevent completion.
        floor.Monsters.Add(new Monster
        {
            Name = "Goblin",
            CurrentHealth = 0
        });

        var session = new GameSession(CreatePlayer(), floor, false);

        // Act
        var isFloorCleared = session.IsFloorCleared;

        // Assert
        Assert.IsTrue(isFloorCleared);
    }


    [TestMethod]
    public void Constructor_SetsInitialStatusToRunning()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_randomProvider.Object, _merchant);

        // Act
        var session = new GameSession(player, floor, false);

        // Assert
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
    }

    [TestMethod]
    public void End_WithQuit_SetsStatusToQuit()
    {
        // Arrange
        var floor = new Floor(_randomProvider.Object, _merchant);
        var session = new GameSession(CreatePlayer(), floor, false);

        // Act
        session.End(ExplorationStatus.Quit);

        // Assert
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
    }

    [TestMethod]
    public void End_WithPlayerDead_SetsStatusToPlayerDead()
    {
        // Arrange
        var floor = new Floor(_randomProvider.Object, _merchant);
        var session = new GameSession(CreatePlayer(), floor, false);

        // Act
        session.End(ExplorationStatus.PlayerDead);

        // Assert
        Assert.AreEqual(ExplorationStatus.PlayerDead, session.Status);
    }

    [TestMethod]
    public void End_WithRunningOrNotStartedOrInvalidEnum_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var floor = new Floor(_randomProvider.Object, _merchant);
        var session = new GameSession(CreatePlayer(), floor, false);

        // Act and Assert
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => session.End(ExplorationStatus.Running));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => session.End(ExplorationStatus.NotStarted));

        Assert.AreEqual(ExplorationStatus.Running, session.Status);
    }

    [TestMethod]
    public void Constructor_NullPlayer_ThrowsArgumentNullException()
    {
        var floor = new Floor(_randomProvider.Object, _merchant);

        Assert.ThrowsException<ArgumentNullException>(
            () => new GameSession(null!, floor, false));
    }

    [TestMethod]
    public void Constructor_NullFloor_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(
            () => new GameSession(CreatePlayer(), null!, false));
    }

    [TestMethod]
    public void SetCurrentFloor_NullFloor_ThrowsWithoutModification()
    {
        var originalFloor = new Floor(
            _randomProvider.Object, _merchant);

        var session = new GameSession(
            CreatePlayer(), originalFloor, false);

        Assert.ThrowsException<ArgumentNullException>(
            () => session.SetCurrentFloor(null!));

        Assert.AreSame(originalFloor, session.CurrentFloor);
    }

    [TestMethod]
    public void SetCurrentFloor_ValidFloor_UpdatesCurrentFloor()
    {
        var originalFloor = new Floor(_randomProvider.Object, _merchant);
        var newFloor = new Floor(_randomProvider.Object, _merchant);

        var session = new GameSession(
            CreatePlayer(), originalFloor, false);

        session.SetCurrentFloor(newFloor);

        Assert.AreSame(newFloor, session.CurrentFloor);
    }

    [TestMethod]
    public void End_InvalidStatus_DoesNotModifyStatus()
    {
        var floor = new Floor(_randomProvider.Object, _merchant);

        var session = new GameSession(
            CreatePlayer(), floor, false);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => session.End((ExplorationStatus)999));

        Assert.AreEqual(ExplorationStatus.Running, session.Status);
    }

    [TestMethod]
    public void End_CompletedStatus_ModifiesStatus()
    {
        var floor = new Floor(_randomProvider.Object, _merchant);

        var session = new GameSession(
            CreatePlayer(), floor, false);

        session.End(ExplorationStatus.Completed);

        Assert.AreEqual(ExplorationStatus.Completed, session.Status);
    }
}