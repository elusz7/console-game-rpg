
using System.Reflection;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class AdventureServiceTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;
    private Mock<IFloorFactory> _floorFactory = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IMapManager> _mapManager = null!;

    private PlayerHelper _playerHelper = null!;
    private CampaignService _campaignService = null!;
    private FloorProgressionService _floorProgressionService = null!;
    private RoomNavigationService _roomNavigationService = null!;
    private AdventureService _service = null!;

    private Archetype _archetype = null!;
    private Player? _createdPlayer;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>();
        _output = new Mock<IOutputManager>();
        _playerDao = new Mock<IPlayerDao>();
        _archetypeDao = new Mock<IArchetypeDao>();
        _floorFactory = new Mock<IFloorFactory>();
        _itemFactory = new Mock<IItemFactory>();
        _random = new Mock<IRandomProvider>();
        _mapManager = new Mock<IMapManager>();

        _archetype = new Archetype
        {
            Id = 1,
            Name = "Warrior",
            HealthBase = 100,
            Skills = []
        };

        _archetypeDao
            .Setup(d => d.GetAllArchetypes())
            .Returns([_archetype]);

        _input
            .Setup(i => i.ReadString(
                It.IsAny<string>(),
                It.IsAny<string[]?>()))
            .Returns("Test Hero");

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>>()))
            .Returns(_archetype);

        _playerDao
            .Setup(d => d.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(p =>
            {
                p.Id = 1;
                p.Inventory.Id = 1;
                _createdPlayer = p;
            });

        _random
            .Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns(15);

        _random
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        _playerHelper = new PlayerHelper(
            _input.Object,
            _output.Object,
            _playerDao.Object,
            _archetypeDao.Object);

        _campaignService = new CampaignService(_playerHelper);

        _floorProgressionService = new FloorProgressionService(
            _floorFactory.Object,
            Mock.Of<ILootService>());

        _roomNavigationService = new RoomNavigationService();

        _service = new AdventureService(
            _output.Object,
            _input.Object,
            _playerHelper,
            _mapManager.Object,
            null!, // CombatHelper - not exercised by these tests
            null!, // MerchantHelper - first meeting bypassed
            null!, // EquipmentHelper - not exercised
            _floorFactory.Object,
            _floorProgressionService,
            _roomNavigationService,
            Mock.Of<ILootService>(),
            _campaignService,
            null!); // CraftMenu - not exercised
    }

    private Floor CreateFloor(
        int level = 1,
        bool hasEntrance = true)
    {
        var floor = new Floor(
            _itemFactory.Object,
            _random.Object)
        {
            Level = level,
            HasMetMerchant = true
        };

        if (hasEntrance)
        {
            floor.Rooms.Add(
                new Room("Entrance", "The dungeon entrance."));
        }

        return floor;
    }

    private static Monster CreateMonster(
        string name,
        int health)
    {
        return new Monster
        {
            Name = name,
            CurrentHealth = health,
            MaxHealth = Math.Max(1, health)
        };
    }

    private void ConfigureCampaignSetup(Floor floor)
    {
        _floorFactory
            .Setup(f => f.CreateFloor(1, true, false))
            .Returns(floor);
    }

    private GameSession StartCampaign(Floor floor)
    {
        ConfigureCampaignSetup(floor);

        Assert.IsTrue(_service.SetUpCampaign());

        return GetSession()
            ?? throw new AssertFailedException(
                "Campaign setup did not create a session.");
    }

    private GameSession? GetSession()
    {
        var field = typeof(AdventureService).GetField(
            "_session",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        return (GameSession?)field.GetValue(_service);
    }
    
    
    [TestMethod]
    public void SetUpAdventure_PlayerInitializationFails_DoesNotCreateSession()
    {
        // Arrange
        _playerDao
            .Setup(d => d.GetAllPlayers())
            .Returns([]);

        // No player selected: Selector<Player> returns null.

        // Act
        var result = _service.SetUpAdventure();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());

        _floorFactory.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                It.IsAny<bool>(),
                It.IsAny<bool>()),
            Times.Never);
    }

    [TestMethod]
    public void SetUpCampaign_FloorGenerationThrows_DoesNotCreateSession()
    {
        // Arrange
        _floorFactory
            .Setup(f => f.CreateFloor(1, true, false))
            .Throws(new InvalidOperationException(
                "Floor generation failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _service.SetUpCampaign());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Floor generation failed");

        Assert.IsNull(GetSession());
        Assert.IsNotNull(_createdPlayer);
        Assert.IsNull(_createdPlayer.CurrentRoom);

        _floorFactory.Verify(
            f => f.CreateFloor(1, true, false),
            Times.Once);
    }

    [TestMethod]
    public void SetUpCampaign_MissingEntrance_DoesNotCreateSession()
    {
        // Arrange
        var invalidFloor = CreateFloor(hasEntrance: false);

        ConfigureCampaignSetup(invalidFloor);

        // Act
        Assert.ThrowsException<InvalidOperationException>(
            () => _service.SetUpCampaign());

        // Assert
        Assert.IsNull(GetSession());

        Assert.IsNotNull(_createdPlayer);
        Assert.IsNull(_createdPlayer.CurrentRoom);
    }

    
    [TestMethod]
    public void Adventure_WithoutActiveSession_ThrowsInvalidOperationException()
    {
        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _service.Adventure());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "No active game session");

        Assert.IsNull(GetSession());

        _floorFactory.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                It.IsAny<bool>(),
                It.IsAny<bool>()),
            Times.Never);
    }

    
    [TestMethod]
    public void Adventure_RestCheckpointThrows_PropagatesException()
    {
        // Arrange
        var floor = CreateFloor();
        floor.Monsters.Add(CreateMonster("Goblin", 20));

        var session = StartCampaign(floor);
        var player = session.Player;

        player.CurrentHealth = player.MaxHealth - 10;

        var originalInventory = player.Inventory;
        var originalRoom = player.CurrentRoom;

        // Rest is the first menu option at the entrance.
        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns(1);

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Checkpoint failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _service.Adventure());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Checkpoint failed");

        // Rest heals before saving.
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);

        Assert.AreSame(player, session.Player);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreEqual(AdventureStatus.Running, session.Status);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);
    }


    [TestMethod]
    public void Adventure_QuitSaveThrows_PropagatesException()
    {
        // Arrange
        var floor = CreateFloor();
        floor.Monsters.Add(CreateMonster("Goblin", 20));

        var session = StartCampaign(floor);
        var player = session.Player;
        var originalInventory = player.Inventory;

        // Entrance options:
        // 1 Rest
        // 2 Merchant
        // 3 Equipment
        // 4 Craft
        // 5 Quit
        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns(5);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Campaign save failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _service.Adventure());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Campaign save failed");

        Assert.AreEqual(AdventureStatus.Quit, session.Status);

        Assert.AreSame(player, session.Player);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(floor, session.CurrentFloor);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);
    }

    
    [TestMethod]
    public void Adventure_PlayerDeathSaveThrows_PropagatesException()
    {
        // Arrange
        var floor = CreateFloor();
        var entrance = floor.GetEntrance();

        var deadMonster = CreateMonster("Dead Goblin", 0);
        var livingMonster = CreateMonster("Living Goblin", 20);

        entrance.Monsters.Add(deadMonster);
        floor.Monsters.Add(deadMonster);
        floor.Monsters.Add(livingMonster);

        var session = StartCampaign(floor);
        var player = session.Player;

        player.CurrentHealth = 0;

        // Examine is the first available option.
        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns(1);

        // Cancel monster selection.
        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns((Monster?)null);

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Death save failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _service.Adventure());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Death save failed");

        Assert.AreEqual(
            AdventureStatus.PlayerDead,
            session.Status);

        Assert.AreEqual(0, player.CurrentHealth);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);
    }

    
    [TestMethod]
    public void Adventure_RoomNavigationThrows_DoesNotAdvanceRoom()
    {
        // Arrange
        var floor = CreateFloor();
        var entrance = floor.GetEntrance();
        var northRoom = new Room(
            "North Room",
            "A room north of the entrance.");

        entrance.North = northRoom;
        floor.Rooms.Add(northRoom);

        floor.Monsters.Add(CreateMonster("Goblin", 20));

        var session = StartCampaign(floor);
        var player = session.Player;

        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        // Entrance options:
        // Rest, Merchant, Equipment, Craft, Go North, Quit.
        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns(5);

        // Leaving the entrance invokes UpdateMerchantItems().
        _itemFactory
            .Setup(f => f.CreateMerchantItems(floor.Level))
            .Throws(new InvalidOperationException(
                "Merchant refresh failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _service.Adventure());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Merchant refresh failed");

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(entrance, player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(
            AdventureStatus.Running,
            session.Status);

        _itemFactory.Verify(
            f => f.CreateMerchantItems(floor.Level),
            Times.Once);
    }

    
    [TestMethod]
    public void Adventure_FloorProgressionThrows_DoesNotContinueToNewFloor()
    {
        // Arrange
        var currentFloor = CreateFloor(level: 1);

        // No living monsters means the floor is cleared.
        var session = StartCampaign(currentFloor);
        var player = session.Player;

        var originalLevel = player.Level;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Throws(new InvalidOperationException(
                "Next floor generation failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _service.Adventure());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Next floor generation failed");

        Assert.AreEqual(originalLevel, player.Level);

        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(
            AdventureStatus.Running,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Once);
    }

    
}
