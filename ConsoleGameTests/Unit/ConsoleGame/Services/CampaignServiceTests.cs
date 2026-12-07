using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class CampaignServiceTests
{
    // Mock the DAO so tests can verify persistence without a database.
    private readonly Mock<IPlayerDao> _playerDaoMock = new();

    private readonly Mock<IItemFactory> _itemFactory = new();
    private readonly Mock<IRandomProvider> _randomProvider = new();
    private readonly Mock<ILogger<CampaignService>> _loggerMock = new();

    // The service being tested.
    private readonly CampaignService _service;

    public CampaignServiceTests()
    {
        // PlayerHelper is real because its SavePlayer method is not virtual.
        // Its dependencies are mocked so the tests remain isolated.
        var playerHelper = new PlayerHelper(
            new Mock<IInputManager>().Object,
            new Mock<IOutputManager>().Object,
            _playerDaoMock.Object,
            new Mock<IArchetypeDao>().Object, NullLogger<PlayerHelper>.Instance);

        _service = new CampaignService(playerHelper, _loggerMock.Object);
    }

    // Creates an initialized player with the dependencies required by Initialize().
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

        // Initialize the player's health, inventory, and starting level.
        player.Initialize();

        return player;
    }

    [TestMethod]
    public void SaveIfCampaign_CampaignQuit_SavesPlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        session.End(AdventureStatus.Quit);

        // Act
        _service.SaveIfCampaign(session);

        // Assert
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);
    }

    [TestMethod]
    public void SaveIfCampaign_CampaignPlayerDies_SavesPlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        session.End(AdventureStatus.PlayerDead);

        // Act
        _service.SaveIfCampaign(session);

        // Assert
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);
    }

    [TestMethod]
    public void SaveIfCampaign_AdventureQuit_DoesNotSavePlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, false);

        // Indicate that the player chose to quit the adventure.
        session.End(AdventureStatus.Quit);

        // Act
        _service.SaveIfCampaign(session);

        // Assert
        // A regular adventure should not access the persistence layer.
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void SaveIfCampaign_AdventurePlayerDies_DoesNotSavePlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, false);

        // Indicate that the player died during the adventure.
        session.End(AdventureStatus.PlayerDead);

        // Act
        _service.SaveIfCampaign(session);

        // Assert
        // A regular adventure should never trigger a database operation.
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void SaveIfCampaign_ActiveCampaign_DoesNotSavePlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        // Act: the campaign has not ended.
        _service.SaveIfCampaign(session);

        // Assert: no persistence operations should occur.
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }


    // --------------------------------------------------
    // Checkpoint tests
    // --------------------------------------------------

    [TestMethod]
    public void Checkpoint_ActiveCampaign_SavesPlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        // Act
        _service.Checkpoint(session);

        // Assert
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);
    }

    [TestMethod]
    public void Checkpoint_ActiveAdventure_DoesNotSavePlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, false);

        // Act
        _service.Checkpoint(session);

        // Assert
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void Checkpoint_QuitCampaign_DoesNotSavePlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        session.End(AdventureStatus.Quit);

        // Act
        _service.Checkpoint(session);

        // Assert
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void Checkpoint_PlayerDead_DoesNotSavePlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        session.End(AdventureStatus.PlayerDead);

        // Act
        _service.Checkpoint(session);

        // Assert
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void Checkpoint_NullSession_ThrowsArgumentNullException()
    {
        // Act & Assert
        Assert.ThrowsException<ArgumentNullException>(() => _service.Checkpoint(null!));

        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void SaveIfCampaign_NullSession_ThrowsArgumentNullException()
    {
        // Act
        Assert.ThrowsException<ArgumentNullException>(() => _service.SaveIfCampaign(null!));

        // Assert
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void SaveIfCampaign_CompletedCampaign_SavesPlayer()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        session.End(AdventureStatus.Completed);

        // Act
        _service.SaveIfCampaign(session);

        // Assert
        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);

        Assert.AreEqual(AdventureStatus.Completed, session.Status);
    }

    [TestMethod]
    public void SaveIfCampaign_SaveThrows_PropagatesException()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        session.End(AdventureStatus.Quit);

        _playerDaoMock
            .Setup(dao => dao.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Simulated database save failure."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.SaveIfCampaign(session));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated database save failure");

        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);

        Assert.AreEqual(AdventureStatus.Quit, session.Status);
    }

    [TestMethod]
    public void Checkpoint_SaveThrows_PropagatesException()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        _playerDaoMock
            .Setup(dao => dao.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Simulated checkpoint failure."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.Checkpoint(session));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated checkpoint failure");

        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);

        Assert.AreEqual(AdventureStatus.Running, session.Status);
    }

    [TestMethod]
    public void SaveIfCampaign_SaveThrows_PreservesSessionAndInventory()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        session.End(AdventureStatus.Quit);

        player.Inventory.Gold = 250;

        var originalPlayer = session.Player;
        var originalInventory = player.Inventory;
        var originalFloor = session.CurrentFloor;
        var originalRoom = player.CurrentRoom;
        var originalStatus = session.Status;
        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;

        var originalItems = player.Inventory.Items;
        var originalRunes = player.Inventory.Runes;
        var originalIngredients = player.Inventory.Ingredients;

        _playerDaoMock
            .Setup(dao => dao.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Simulated database failure."));

        // Act
        Assert.ThrowsException<InvalidOperationException>(() => _service.SaveIfCampaign(session));

        // Assert - session unchanged.
        Assert.AreSame(originalPlayer, session.Player);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreEqual(originalStatus, session.Status);

        // Player values unchanged.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);

        // Inventory remains the authoritative in-memory instance.
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(originalGold, player.AvailableGold());
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalItems, player.Inventory.Items);
        Assert.AreSame(originalRunes, player.Inventory.Runes);
        Assert.AreSame(originalIngredients, player.Inventory.Ingredients);

        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);
    }

    [TestMethod]
    public void Checkpoint_SaveThrows_PreservesSessionAndInventory()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = new Floor(_itemFactory.Object, _randomProvider.Object);
        var session = new GameSession(player, floor, true);

        player.Inventory.Gold = 500;

        var originalPlayer = session.Player;
        var originalInventory = player.Inventory;
        var originalFloor = session.CurrentFloor;
        var originalRoom = player.CurrentRoom;
        var originalStatus = session.Status;
        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;

        var originalItems = player.Inventory.Items;
        var originalRunes = player.Inventory.Runes;
        var originalIngredients = player.Inventory.Ingredients;

        _playerDaoMock
            .Setup(dao => dao.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Simulated checkpoint failure."));

        // Act
        Assert.ThrowsException<InvalidOperationException>(() => _service.Checkpoint(session));

        // Assert - active session is preserved.
        Assert.AreSame(originalPlayer, session.Player);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreEqual(originalStatus, session.Status);

        Assert.AreEqual(AdventureStatus.Running, session.Status);

        // Player values unchanged.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);

        // Inventory references and values unchanged.
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(originalGold, player.AvailableGold());
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalItems, player.Inventory.Items);
        Assert.AreSame(originalRunes, player.Inventory.Runes);
        Assert.AreSame(originalIngredients, player.Inventory.Ingredients);

        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);
    }
}