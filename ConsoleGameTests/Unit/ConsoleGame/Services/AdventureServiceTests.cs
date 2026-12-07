using System.Reflection;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging.Abstractions;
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
    private Mock<ILootService> _lootService = null!;
    private PlayerHelper _playerHelper = null!;
    private CampaignService _campaignService = null!;
    private RoomNavigationService _navigationService = null!;
    private FloorProgressionService _floorProgressionService = null!;
    private CombatHelper _combatHelper = null!;
    private MerchantHelper _merchantHelper = null!;
    private EquipmentHelper _equipmentHelper = null!;
    private CombatConsumableHelper _consumableHelper = null!;
    private CombatItemHelper _itemHelper = null!;
    private CraftMenu _craftMenu = null!;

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
        _navigationService = new RoomNavigationService(NullLogger<RoomNavigationService>.Instance);
        _lootService = new Mock<ILootService>();

        _createdPlayer = null;

        _archetype = new Archetype
        {
            Id = 1,
            Name = "Warrior",
            HealthBase = 100,
            ArchetypeType = ModelEnums.ArchetypeType.Martial,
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
            .Setup(r => r.Next(
                It.IsAny<int>(),
                It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _random
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        _itemFactory
            .Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(new List<Item>());

        _playerHelper = new PlayerHelper(
            _input.Object,
            _output.Object,
            _playerDao.Object,
            _archetypeDao.Object, NullLogger<PlayerHelper>.Instance);

        _campaignService = new CampaignService(_playerHelper, NullLogger<CampaignService>.Instance);
        _floorProgressionService = new FloorProgressionService(_floorFactory.Object, _lootService.Object, NullLogger<FloorProgressionService>.Instance);

        _service = CreateAdventureService(
            _playerHelper,
            _floorProgressionService,
            _lootService.Object,
            _campaignService);
    }

    private AdventureService CreateAdventureService(
        PlayerHelper playerHelper,
        FloorProgressionService progressionService,
        ILootService lootService,
        CampaignService campaignService)
    {
        var recipeDao = Mock.Of<IRecipeDao>();
        var ingredientDao = Mock.Of<IIngredientDao>();

        _equipmentHelper = new EquipmentHelper(
            _input.Object,
            _output.Object, NullLogger<EquipmentHelper>.Instance);
        _consumableHelper = new CombatConsumableHelper(_input.Object,
            _output.Object, NullLogger<CombatConsumableHelper>.Instance);
        _itemHelper = new CombatItemHelper(_equipmentHelper, _consumableHelper);

        _combatHelper = new CombatHelper(
            _input.Object,
            _output.Object,
            _itemHelper,
            new CombatRoundCoordinator(
                new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance), NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance),
            new CombatDisplayHelper(
                new CombatActionDisplayHelper(_output.Object),
                new CombatMenuDisplayHelper(_output.Object)),
            new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance),
            NullLogger<CombatHelper>.Instance);

        _merchantHelper = new MerchantHelper(
            _input.Object,
            _output.Object,
            _random.Object,
            recipeDao, NullLogger<MerchantHelper>.Instance);

        var recipeMenu = new RecipeMenu(
            ingredientDao,
            recipeDao,
            _input.Object,
            _output.Object);

        _craftMenu = new CraftMenu(
            _output.Object,
            _input.Object,
            recipeDao,
            Mock.Of<ICraftingService>(),
            recipeMenu);

        return new AdventureService(
            _output.Object,
            _input.Object,
            playerHelper,
            _mapManager.Object,
            _navigationService,
            _combatHelper,
            _merchantHelper,
            _equipmentHelper,
            _floorFactory.Object,
            progressionService,
            lootService,
            campaignService,
            _craftMenu);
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

    private void ConfigureAdventurePlayerSelection(Player player)
    {
        _playerDao
            .Setup(d => d.GetAllPlayers())
            .Returns([player]);

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>>()))
            .Returns(player);

        _playerDao
            .Setup(d => d.GetPlayerByIdNoTracking(player.Id))
            .Returns(player);
    }

    private GameSession StartCampaign(Floor floor)
    {
        ConfigureCampaignSetup(floor);

        Assert.IsTrue(
            _service.SetUpCampaign(),
            "Campaign setup must succeed.");

        var session = GetSession()
                      ?? throw new AssertFailedException(
                          "Campaign setup did not create a session.");

        Assert.IsTrue(session.IsCampaign);

        Assert.AreEqual(
            AdventureStatus.Running,
            session.Status);

        Assert.AreSame(
            floor,
            session.CurrentFloor);

        Assert.AreSame(
            floor.GetEntrance(),
            session.Player.CurrentRoom);

        return session;
    }

    private GameSession? GetSession()
    {
        var field = typeof(AdventureService).GetField(
            "_session",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        return (GameSession?)field.GetValue(_service);
    }

    private void QueueMenuActions(params string[] actions)
    {
        var pending = new Queue<string>(actions);
        var displayedOptions = new Dictionary<string, int>();

        _output
            .Setup(o => o.WriteLine(
                It.IsAny<string>(),
                ConsoleColor.Yellow))
            .Callback<string, ConsoleColor>((message, _) =>
            {
                var separator = message.IndexOf(". ", StringComparison.Ordinal);

                if (separator <= 0)
                    return;

                if (!int.TryParse(message[..separator], out var index))
                    return;

                Assert.IsTrue(index >= 1);

                if (index == 1)
                    displayedOptions.Clear();

                displayedOptions[message[(separator + 2)..]] = index;
            });

        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns((string prompt, int? maximum, bool _) =>
            {
                if (pending.Count == 0)
                {
                    throw new AssertFailedException(
                        $"Unexpected menu request: {prompt}");
                }

                var action = pending.Dequeue();

                Assert.IsTrue(
                    displayedOptions.TryGetValue(action, out var index),
                    $"Expected menu action '{action}' was unavailable. " +
                    $"Available options: {string.Join(", ", displayedOptions.Keys)}");

                if (maximum.HasValue)
                {
                    Assert.IsTrue(index <= maximum.Value);
                }

                displayedOptions.Clear();

                return index;
            });
    }

    private static Monster AddMonsterToFloor(
        Floor floor,
        Room room,
        string name,
        int health)
    {
        var monster = CreateMonster(name, health);

        monster.Room = room;

        room.Monsters.Add(monster);
        floor.Monsters.Add(monster);

        return monster;
    }

    private static void AddDistantMonster(Floor floor)
    {
        var room = new Room(
            "Distant Chamber",
            "A chamber containing an undefeated monster.");

        floor.Rooms.Add(room);

        AddMonsterToFloor(
            floor,
            room,
            "Distant Goblin",
            10);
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
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpCampaign());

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
        Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpCampaign());

        // Assert
        Assert.IsNull(GetSession());

        Assert.IsNotNull(_createdPlayer);
        Assert.IsNull(_createdPlayer.CurrentRoom);
    }


    [TestMethod]
    public void Adventure_WithoutActiveSession_ThrowsInvalidOperationException()
    {
        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure());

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
        AddDistantMonster(floor);

        var session = StartCampaign(floor);
        var player = session.Player;

        player.CurrentHealth = player.MaxHealth - 10;

        var originalInventory = player.Inventory;
        var originalRoom = player.CurrentRoom;

        // Rest is the first menu option at the entrance.
        QueueMenuActions("Rest");

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Checkpoint failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure());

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
        AddDistantMonster(floor);

        var session = StartCampaign(floor);
        var player = session.Player;
        var originalInventory = player.Inventory;

        // Entrance options:
        // 1 Rest
        // 2 Merchant
        // 3 Equipment
        // 4 Craft
        // 5 Quit
        QueueMenuActions("Quit Campaigning");

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Throws(new InvalidOperationException(
                "Campaign save failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure());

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

        var session = StartCampaign(floor);
        var player = session.Player;

        player.CurrentHealth = 0;

        var originalInventory = player.Inventory;
        var originalLevel = player.Level;
        var originalGold = player.Inventory.Gold;

        var expectedException = new InvalidOperationException(
            "Death save failed.");

        _playerDao
            .Setup(d => d.SavePlayerState(player))
            .Throws(expectedException);

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure());

        // Assert
        Assert.AreSame(expectedException, exception);

        Assert.AreEqual(
            AdventureStatus.PlayerDead,
            session.Status);

        Assert.AreEqual(0, player.CurrentHealth);
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalGold, player.Inventory.Gold);

        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(entrance, player.CurrentRoom);

        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);

        // A defeated player cannot interact with the menu.
        _input.Verify(
            i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(It.IsAny<Room>()),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        // Saving failed before the continue prompt was read.
        _input.Verify(
            i => i.ReadKey(),
            Times.Never);
    }

    [TestMethod]
    public void Adventure_FloorProgressionThrows_RemainsOnCurrentFloorAndCanQuit()
    {
        // Arrange
        var currentFloor = CreateFloor(level: 1);

        var session = StartCampaign(currentFloor);
        var player = session.Player;

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        _floorFactory
            .Setup(f => f.CreateFloor(
                2,
                true,
                false))
            .Throws(new InvalidOperationException(
                "Next floor generation failed."));

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        Assert.IsTrue(session.IsFloorCleared);

        // Cleared entrance:
        // 1. Rest
        // 2. Speak To Merchant
        // 3. Manage Equipment
        // 4. Craft Runes
        // 5. Progress To Next Floor
        // 6. Quit Campaigning
        //
        // First select advancement.
        // Generation fails.
        // Then quit from the same floor.

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert - failed advancement did not modify player state.
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);

        Assert.IsTrue(session.IsFloorCleared);

        // Gameplay continued and the player successfully quit.
        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(3, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        // The failure was communicated to the player.
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Unable to advance") &&
                    message.Contains("Next floor generation failed")),
                ConsoleColor.Red),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                "You may continue exploring or attempt advancement again.",
                ConsoleColor.Cyan),
            Times.Once);

        // Floor clearance announcement was not repeated
        // following the failed advancement.
        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Once);

        // Failed advancement must not display a success message.
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("You have advanced to Floor")),
                It.IsAny<ConsoleColor>()),
            Times.Never);

        // The advancement continue prompt is not displayed.
        _input.Verify(
            i => i.ReadKey(),
            Times.Never);

        // The player did not re-enter the room.
        _mapManager.Verify(
            m => m.UpdateCurrentRoom(
                currentFloor.GetEntrance()),
            Times.Once);

        // Quit is the only save operation.
        _playerDao.Verify(
            d => d.SavePlayerState(player),
            Times.Once);
    }

    #region Constructor Validation

    [DataTestMethod]
    [DataRow("outputManager")]
    [DataRow("inputManager")]
    [DataRow("playerHelper")]
    [DataRow("mapManager")]
    [DataRow("roomNavigationService")]
    [DataRow("combatHelper")]
    [DataRow("merchantHelper")]
    [DataRow("equipmentHelper")]
    [DataRow("floorFactory")]
    [DataRow("floorProgressionService")]
    [DataRow("lootService")]
    [DataRow("campaignService")]
    [DataRow("craftMenu")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string dependency)
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new AdventureService(
                dependency == "outputManager" ? null! : _output.Object,
                dependency == "inputManager" ? null! : _input.Object,
                dependency == "playerHelper" ? null! : _playerHelper,
                dependency == "mapManager" ? null! : _mapManager.Object,
                dependency == "roomNavigationService" ? null! : _navigationService,
                dependency == "combatHelper" ? null! : _combatHelper,
                dependency == "merchantHelper" ? null! : _merchantHelper,
                dependency == "equipmentHelper" ? null! : _equipmentHelper,
                dependency == "floorFactory" ? null! : _floorFactory.Object,
                dependency == "floorProgressionService" ? null! : _floorProgressionService,
                dependency == "lootService" ? null! : _lootService.Object,
                dependency == "campaignService" ? null! : _campaignService,
                dependency == "craftMenu" ? null! : _craftMenu));

        // Assert
        Assert.AreEqual(dependency, exception.ParamName);
    }

    #endregion

    #region Session Initialization

    [TestMethod]
    public void SetUpCampaign_Success_CreatesRunningCampaignSession()
    {
        // Arrange
        var floor = CreateFloor();

        ConfigureCampaignSetup(floor);

        // Act
        var result = _service.SetUpCampaign();

        // Assert
        Assert.IsTrue(result);

        var session = GetSession();

        Assert.IsNotNull(session);
        Assert.IsNotNull(_createdPlayer);

        Assert.AreSame(_createdPlayer, session.Player);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), session.Player.CurrentRoom);

        Assert.AreEqual(1, session.Player.Level);
        Assert.IsTrue(session.IsCampaign);

        Assert.AreEqual(
            AdventureStatus.Running,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(1, true, false),
            Times.Once);

        _floorFactory.VerifyNoOtherCalls();

        // Campaign setup does not request a map selection.
        _input.Verify(
            i => i.ReadMenuKey(2),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(2, true)]
    public void SetUpAdventure_Success_CreatesRunningAdventureSession(
        int mapChoice,
        bool generateRandomMap)
    {
        // Arrange
        var campaign = StartCampaign(CreateFloor());
        var existingPlayer = campaign.Player;

        ConfigureAdventurePlayerSelection(existingPlayer);

        _input
            .Setup(i => i.ReadMenuKey(2))
            .Returns(mapChoice);

        var floor = CreateFloor(existingPlayer.Level);

        _floorFactory
            .Setup(f => f.CreateFloor(
                existingPlayer.Level,
                false,
                generateRandomMap))
            .Returns(floor);

        // Act
        var result = _service.SetUpAdventure();

        // Assert
        Assert.IsTrue(result);

        var session = GetSession();

        Assert.IsNotNull(session);
        Assert.AreNotSame(campaign, session);

        Assert.AreSame(existingPlayer, session.Player);
        Assert.IsFalse(session.IsCampaign);

        Assert.AreEqual(
            AdventureStatus.Running,
            session.Status);

        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreSame(
            floor.GetEntrance(),
            session.Player.CurrentRoom);

        _playerDao.Verify(
            d => d.GetPlayerByIdNoTracking(existingPlayer.Id),
            Times.Once);

        _input.Verify(
            i => i.ReadMenuKey(2),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(
                existingPlayer.Level,
                false,
                generateRandomMap),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(
                existingPlayer.Level,
                false,
                !generateRandomMap),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpCampaign_PlayerInitializationFails_DoesNotCreateSession()
    {
        // Arrange
        _archetypeDao
            .Setup(d => d.GetAllArchetypes())
            .Returns([]);

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>>()))
            .Returns((Archetype?)null);

        // Act
        var result = _service.SetUpCampaign();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());

        _floorFactory.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                It.IsAny<bool>(),
                It.IsAny<bool>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(2, true)]
    public void SetUpAdventure_FloorGenerationThrows_DoesNotCreateSession(
        int mapChoice,
        bool generateRandomMap)
    {
        // Arrange
        var previousSession = StartCampaign(CreateFloor());
        var player = previousSession.Player;

        ConfigureAdventurePlayerSelection(player);

        _input
            .Setup(i => i.ReadMenuKey(2))
            .Returns(mapChoice);

        var expectedException = new InvalidOperationException(
            "Adventure floor generation failed.");

        _floorFactory
            .Setup(f => f.CreateFloor(
                player.Level,
                false,
                generateRandomMap))
            .Throws(expectedException);

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.SetUpAdventure());

        // Assert
        Assert.AreSame(expectedException, exception);
        Assert.IsNull(GetSession());

        _playerDao.Verify(
            d => d.GetPlayerByIdNoTracking(player.Id),
            Times.Once);

        _input.Verify(
            i => i.ReadMenuKey(2),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(
                player.Level,
                false,
                generateRandomMap),
            Times.Once);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(2, true)]
    public void SetUpAdventure_MissingEntrance_DoesNotCreateSession(
        int mapChoice,
        bool generateRandomMap)
    {
        // Arrange
        var previousSession = StartCampaign(CreateFloor());
        var player = previousSession.Player;

        ConfigureAdventurePlayerSelection(player);

        _input
            .Setup(i => i.ReadMenuKey(2))
            .Returns(mapChoice);

        var invalidFloor = CreateFloor(
            player.Level,
            hasEntrance: false);

        _floorFactory
            .Setup(f => f.CreateFloor(
                player.Level,
                false,
                generateRandomMap))
            .Returns(invalidFloor);

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _service.SetUpAdventure());

        // Assert
        Assert.IsNull(GetSession());

        _playerDao.Verify(
            d => d.GetPlayerByIdNoTracking(player.Id),
            Times.Once);

        _input.Verify(
            i => i.ReadMenuKey(2),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(
                player.Level,
                false,
                generateRandomMap),
            Times.Once);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUp_NewSession_ReplacesPreviousSession()
    {
        // Arrange
        var firstFloor = CreateFloor();
        var firstSession = StartCampaign(firstFloor);

        firstSession.End(AdventureStatus.Quit);

        var secondFloor = CreateFloor();

        ConfigureCampaignSetup(secondFloor);

        // Act
        var result = _service.SetUpCampaign();

        // Assert
        Assert.IsTrue(result);

        var secondSession = GetSession();

        Assert.IsNotNull(secondSession);
        Assert.AreNotSame(firstSession, secondSession);

        Assert.AreSame(secondFloor, secondSession.CurrentFloor);
        Assert.AreSame(
            secondFloor.GetEntrance(),
            secondSession.Player.CurrentRoom);

        Assert.AreEqual(
            AdventureStatus.Running,
            secondSession.Status);

        Assert.AreEqual(
            AdventureStatus.Quit,
            firstSession.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(1, true, false),
            Times.Exactly(2));
    }

    [TestMethod]
    public void SetUp_FailedInitialization_ClearsPreviousSession()
    {
        // Arrange
        var previousSession = StartCampaign(CreateFloor());

        _playerDao
            .Setup(d => d.GetAllPlayers())
            .Returns([]);

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>>()))
            .Returns((Player?)null);

        // Act
        var result = _service.SetUpAdventure();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());

        Assert.AreEqual(
            AdventureStatus.Running,
            previousSession.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                false,
                It.IsAny<bool>()),
            Times.Never);

        Assert.ThrowsException<InvalidOperationException>(() =>
            _service.Adventure());
    }

    [TestMethod]
    public void SetUp_FailedFloorGeneration_ClearsPreviousSession()
    {
        // Arrange
        var previousSession = StartCampaign(CreateFloor());

        _floorFactory
            .Setup(f => f.CreateFloor(1, true, false))
            .Throws(new InvalidOperationException(
                "New session floor generation failed."));

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.SetUpCampaign());

        // Assert
        Assert.AreEqual(
            "New session floor generation failed.",
            exception.Message);

        Assert.IsNull(GetSession());

        Assert.AreEqual(
            AdventureStatus.Running,
            previousSession.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(1, true, false),
            Times.Exactly(2));

        _lootService.VerifyNoOtherCalls();
    }

    #endregion

    #region Menu Availability

    [TestMethod]
    public void Adventure_UnclearedFloorAtEntrance_HidesAdvancement()
    {
        // Arrange
        var floor = CreateFloor();

        AddDistantMonster(floor);

        var session = StartCampaign(floor);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions("Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains(". Progress To Next Floor") ||
                    message.Contains(". Complete Campaign")),
                ConsoleColor.Yellow),
            Times.Never);

        Assert.IsFalse(session.IsFloorCleared);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_ClearedFloorOutsideEntrance_HidesAdvancement()
    {
        // Arrange
        var floor = CreateFloor();

        var room = new Room(
            "Battle Room",
            "A cleared battle room.");

        floor.Rooms.Add(room);

        var session = StartCampaign(floor);

        session.Player.CurrentRoom = room;

        Assert.IsTrue(session.IsFloorCleared);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions("Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains(". Progress To Next Floor") ||
                    message.Contains(". Complete Campaign")),
                ConsoleColor.Yellow),
            Times.Never);

        Assert.AreSame(room, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreEqual(1, session.Player.Level);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_DifferentEntranceInstance_HidesAdvancement()
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);

        var otherEntrance = new Room(
            "Entrance",
            "This is not the actual floor entrance.");

        session.Player.CurrentRoom = otherEntrance;

        Assert.IsTrue(session.IsFloorCleared);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions("Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains(". Progress To Next Floor") ||
                    message.Contains(". Complete Campaign")),
                ConsoleColor.Yellow),
            Times.Never);

        Assert.AreSame(
            otherEntrance,
            session.Player.CurrentRoom);

        Assert.AreSame(floor, session.CurrentFloor);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);
    }

    [TestMethod]
    public void Adventure_LivingMonstersInCurrentRoom_HidesNonCombatActions()
    {
        // Arrange
        var floor = CreateFloor();

        AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Living Goblin",
            20);

        var session = StartCampaign(floor);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions("Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "1. Fight Monsters",
                ConsoleColor.Yellow),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                "2. Quit Campaigning",
                ConsoleColor.Yellow),
            Times.Once);

        foreach (var option in new[]
                 {
                     "Rest",
                     "Speak To Merchant",
                     "Manage Equipment",
                     "Craft Runes",
                     "Examine Monsters",
                     "Progress To Next Floor",
                     "Complete Campaign"
                 })
        {
            _output.Verify(
                o => o.WriteLine(
                    It.Is<string>(message =>
                        message.EndsWith(". " + option)),
                    ConsoleColor.Yellow),
                Times.Never);
        }

        Assert.IsFalse(session.IsFloorCleared);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    #endregion

    #region Advancement Cancellation

    [TestMethod]
    public void Adventure_UncollectedTreasure_DeclinedAdvancement_PreservesState()
    {
        // Arrange
        var floor = CreateFloor();

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        var treasure = new Weapon
        {
            Name = "Goblin Sword",
            Weight = 5M,
            Value = 10M
        };

        monster.SetLoot(treasure);

        var session = StartCampaign(floor);
        var player = session.Player;

        var originalLevel = player.Level;
        var originalGold = player.Inventory.Gold;
        var originalHealth = player.CurrentHealth;
        var originalCapacity = player.Inventory.Capacity;
        var originalInventory = player.Inventory;

        _input
            .Setup(i => i.ConfirmAction(
                "Leave the remaining treasure behind and advance to the next floor?"))
            .Returns(false);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

        Assert.AreSame(treasure, monster.Treasure);
        Assert.AreSame(monster, treasure.Monster);

        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);

        Assert.IsTrue(floor.Monsters.Contains(monster));
        Assert.IsTrue(floor.GetEntrance().Monsters.Contains(monster));

        _input.Verify(
            i => i.ConfirmAction(
                "Leave the remaining treasure behind and advance to the next floor?"),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _input.Verify(i => i.ReadKey(), Times.Never);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);
    }

    [TestMethod]
    public void Adventure_FinalCampaignTreasure_DeclinedCompletion_PreservesState()
    {
        // Arrange
        var floor = CreateFloor(level: 20);

        var session = StartCampaign(floor);

        session.Player.Level = 20;

        var boss = new BossMonster
        {
            Name = "Final Boss",
            Level = 20,
            CurrentHealth = 0,
            Room = floor.GetEntrance()
        };

        floor.Monsters.Add(boss);
        floor.GetEntrance().Monsters.Add(boss);

        var treasure = new Valuable
        {
            Name = "Final Boss Ruby",
            Value = 500M
        };

        boss.SetLoot(treasure);

        var originalGold = session.Player.Inventory.Gold;

        _input
            .Setup(i => i.ConfirmAction(
                "Leave the remaining treasure behind and complete the campaign?"))
            .Returns(false);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions(
            "Complete Campaign",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        Assert.AreEqual(20, session.Player.Level);

        Assert.AreEqual(
            originalGold,
            session.Player.Inventory.Gold);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(treasure, boss.Treasure);

        Assert.IsFalse(boss.GoldLooted);
        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(boss.TreasureLooted);

        _lootService.VerifyNoOtherCalls();

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(
                "Leave the remaining treasure behind and complete the campaign?"),
            Times.Once);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);
    }

    [TestMethod]
    public void Adventure_DeclinedAdvancement_DoesNotResetFloorNotice()
    {
        // Arrange
        var floor = CreateFloor();

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        monster.SetLoot(new Valuable
        {
            Name = "Ruby",
            Value = 25M
        });

        StartCampaign(floor);

        _input
            .Setup(i => i.ConfirmAction(
                "Leave the remaining treasure behind and advance to the next floor?"))
            .Returns(false);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                "You have cleared the floor of monsters. Congratulations!",
                ConsoleColor.Green),
            Times.Once);

        _input.Verify(
            i => i.ConfirmAction(
                "Leave the remaining treasure behind and advance to the next floor?"),
            Times.Exactly(2));

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    #endregion

    #region Advancement Failure Recovery

    [TestMethod]
    public void Adventure_AdvancementMissingEntrance_RemainsOnCurrentFloor()
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);
        var player = session.Player;

        var originalLevel = player.Level;

        var invalidFloor = CreateFloor(
            level: 2,
            hasEntrance: false);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(invalidFloor);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Unable to advance")),
                ConsoleColor.Red),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        _input.Verify(i => i.ReadKey(), Times.Never);

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);
    }

    [TestMethod]
    public void Adventure_AdvancementOverflow_RemainsOnCurrentFloor()
    {
        // Arrange
        var floor = CreateFloor(level: int.MaxValue);
        var session = StartCampaign(floor);

        var player = session.Player;

        player.Level = int.MaxValue;

        // Campaign mode would complete at this level.
        // Use an adventure session to exercise level overflow.
        var adventure = new GameSession(
            player,
            floor,
            false);

        var field = typeof(AdventureService).GetField(
            "_session",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(_service, adventure);

        _input
            .Setup(i => i.ReadMenuKey(2))
            .Returns(1);

        _input
            .Setup(i => i.ConfirmAction("Quit Adventure"))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Adventuring");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(int.MaxValue, player.Level);
        Assert.AreSame(floor, adventure.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Unable to advance")),
                ConsoleColor.Red),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                false,
                It.IsAny<bool>()),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        Assert.AreEqual(
            AdventureStatus.Quit,
            adventure.Status);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Adventure_RewardCollectionThrows_PreservesCurrentFloor(
        bool throwTreasureException)
    {
        // Arrange
        var floor = CreateFloor();

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        var session = StartCampaign(floor);

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(CreateFloor(2));

        Exception failure = throwTreasureException
            ? new TreasureException("Reward collection failed.")
            : new InvalidOperationException("Reward collection failed.");

        _lootService
            .Setup(l => l.LootMonster(
                session,
                monster,
                false))
            .Throws(failure);

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(1, session.Player.Level);

        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreSame(
            floor.GetEntrance(),
            session.Player.CurrentRoom);

        Assert.IsTrue(floor.Monsters.Contains(monster));
        Assert.IsFalse(monster.IngredientsLooted);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Unable to advance") &&
                    message.Contains("Reward collection failed.")),
                ConsoleColor.Red),
            Times.Once);

        _lootService.Verify(
            l => l.LootMonster(session, monster, false),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);
    }

    [TestMethod]
    public void Adventure_FailedAdvancement_DoesNotResetRestAvailability()
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);

        session.Player.CurrentHealth--;

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Throws(new InvalidOperationException(
                "Next floor generation failed."));

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions(
            "Rest",
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        // Rest appears on the initial menu only.
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.EndsWith(". Rest")),
                ConsoleColor.Yellow),
            Times.Once);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        Assert.AreEqual(
            session.Player.MaxHealth,
            session.Player.CurrentHealth);

        // One checkpoint and one quit save.
        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Exactly(2));

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Once);
    }

    [TestMethod]
    public void Adventure_FinalCampaignRewardFailure_DoesNotCompleteCampaign()
    {
        // Arrange
        var floor = CreateFloor(level: 20);

        var session = StartCampaign(floor);

        session.Player.Level = 20;

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Final Defeated Monster",
            0);

        _lootService
            .Setup(l => l.LootMonster(
                session,
                monster,
                false))
            .Throws(new InvalidOperationException(
                "Final reward collection failed."));

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Callback(() =>
            {
                Assert.AreEqual(
                    AdventureStatus.Running,
                    session.Status);
            })
            .Returns(true);

        QueueMenuActions(
            "Complete Campaign",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(20, session.Player.Level);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("has successfully completed the campaign")),
                ConsoleColor.Magenta),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false),
            Times.Never);

        _lootService.Verify(
            l => l.LootMonster(session, monster, false),
            Times.Once);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);
    }

    [TestMethod]
    public void Adventure_PartialRewardFailure_DisplaysSuccessfulRewardMessages()
    {
        // Arrange
        var floor = CreateFloor();

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        var session = StartCampaign(floor);
        var player = session.Player;

        player.ClearActionItems();

        var originalGold = player.Inventory.Gold;

        _floorFactory
            .Setup(f => f.CreateFloor(2, true, false))
            .Returns(CreateFloor(2));

        _lootService
            .Setup(l => l.LootMonster(session, monster, false))
            .Callback(() =>
            {
                player.Inventory.Gold += 25M;
                player.AddActionItem("Collected 25 gold!");

                throw new InvalidOperationException(
                    "Ingredient collection failed.");
            });

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions(
            "Progress To Next Floor",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            originalGold + 25M,
            player.Inventory.Gold);

        Assert.AreEqual(1, player.Level);
        Assert.AreSame(floor, session.CurrentFloor);

        _output.Verify(
            o => o.WriteLine(
                "Collected 25 gold!",
                ConsoleColor.Magenta),
            Times.Once);

        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Ingredient collection failed.")),
                ConsoleColor.Red),
            Times.Once);

        Assert.AreEqual(0, player.ActionItems.Count);

        _lootService.Verify(
            l => l.LootMonster(session, monster, false),
            Times.Once);
    }

    #endregion

    #region Death and Persistence Failures

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void Adventure_PlayerAlreadyDead_DoesNotDisplayGameplayMenu(
        int currentHealth)
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);

        session.Player.CurrentHealth = currentHealth;

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(
            AdventureStatus.PlayerDead,
            session.Status);

        Assert.AreEqual(
            currentHealth,
            session.Player.CurrentHealth);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        _input.Verify(
            i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(It.IsAny<Room>()),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);

        _input.Verify(i => i.ReadKey(), Times.Once);
    }

    [DataTestMethod]
    [DataRow(AdventureStatus.Quit)]
    [DataRow(AdventureStatus.Completed)]
    [DataRow(AdventureStatus.PlayerDead)]
    public void Adventure_EndedSession_DoesNotRestartGameplay(
        AdventureStatus status)
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);

        session.End(status);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(status, session.Status);

        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(1, session.Player.Level);

        _input.Verify(
            i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()),
            Times.Never);

        _input.Verify(
            i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never);

        _mapManager.Verify(
            m => m.UpdateCurrentRoom(It.IsAny<Room>()),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        _floorFactory.Verify(
            f => f.CreateFloor(2, true, false),
            Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_CompletedCampaignSaveThrows_PropagatesException()
    {
        // Arrange
        var floor = CreateFloor(level: 20);

        var session = StartCampaign(floor);

        session.Player.Level = 20;

        var expectedException = new InvalidOperationException(
            "Final campaign save failed.");

        _playerDao
            .Setup(d => d.SavePlayerState(session.Player))
            .Throws(expectedException);

        QueueMenuActions("Complete Campaign");

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() =>
                _service.Adventure());

        // Assert
        Assert.AreSame(expectedException, exception);

        Assert.AreEqual(
            AdventureStatus.Completed,
            session.Status);

        Assert.AreEqual(20, session.Player.Level);

        Assert.AreSame(floor, session.CurrentFloor);

        _floorFactory.Verify(
            f => f.CreateFloor(21, true, false),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(session.Player),
            Times.Once);

        _input.Verify(i => i.ReadKey(), Times.Never);
    }

    [TestMethod]
    public void Adventure_ExamineTreasureException_DisplaysErrorAndContinues()
    {
        // Arrange
        var floor = CreateFloor();

        var monster = AddMonsterToFloor(
            floor,
            floor.GetEntrance(),
            "Defeated Goblin",
            0);

        var treasure = new Weapon
        {
            Name = "Heavy Sword",
            Weight = 1000M,
            Value = 25M
        };

        monster.SetLoot(treasure);

        AddDistantMonster(floor);

        var session = StartCampaign(floor);

        _input
            .Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns(monster);

        _lootService
            .Setup(l => l.LootMonster(session, monster, true))
            .Throws(new TreasureException(
                "Will exceed carrying capacity."));

        _input
            .Setup(i => i.ConfirmAction("Quit Campaign"))
            .Returns(true);

        QueueMenuActions(
            "Examine Monsters",
            "Quit Campaigning");

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.Contains("Will exceed carrying capacity.")),
                ConsoleColor.Red),
            Times.Once);

        Assert.AreSame(treasure, monster.Treasure);
        Assert.IsFalse(monster.TreasureLooted);

        Assert.IsTrue(floor.Monsters.Contains(monster));

        _lootService.Verify(
            l => l.LootMonster(session, monster, true),
            Times.Once);

        _lootService.VerifyNoOtherCalls();

        Assert.AreEqual(
            AdventureStatus.Quit,
            session.Status);
    }

    #endregion
}