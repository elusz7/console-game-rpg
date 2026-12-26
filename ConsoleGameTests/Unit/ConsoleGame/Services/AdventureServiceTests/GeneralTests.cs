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
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.AdventureServiceTests;

[TestClass]
public partial class AdventureServiceTests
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
    private Mock<IMonsterScalingProfileService> _scalingService = null!;
    private readonly MonsterScalingProfile _initialProfile = new(10, 50);
    private readonly MonsterScalingProfile _nextFloorProfile = new(15, 65);
    private CombatHelper _combatHelper = null!;
    private MerchantHelper _merchantHelper = null!;
    private EquipmentHelper _equipmentHelper = null!;
    private CombatConsumableHelper _consumableHelper = null!;
    private CombatItemHelper _itemHelper = null!;
    private CraftMenu _craftMenu = null!;

    private global::ConsoleGame.Services.AdventureService _service = null!;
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
        _scalingService = new Mock<IMonsterScalingProfileService>();
        _scalingService.Setup(s => s.CreateProfile(It.IsAny<Player>())).Returns(_initialProfile);
        _scalingService.Setup(s => s.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>())).Returns(_nextFloorProfile);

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
        _floorProgressionService = new FloorProgressionService(_floorFactory.Object, _lootService.Object, NullLogger<FloorProgressionService>.Instance, _scalingService.Object);

        _service = CreateAdventureService(
            _playerHelper,
            _floorProgressionService,
            _lootService.Object,
            _campaignService);
    }

    private global::ConsoleGame.Services.AdventureService CreateAdventureService(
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

        return new global::ConsoleGame.Services.AdventureService(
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
            _craftMenu,
            _scalingService.Object,
            NullLogger<global::ConsoleGame.Services.AdventureService>.Instance);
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
            .Setup(f => f.CreateFloor(1, true, false, _initialProfile))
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

        _scalingService.Verify(s => s.CreateProfile(It.Is<Player>(p => ReferenceEquals(p, session.Player))), Times.Once());

        return session;
    }

    private void AssertNoProjectedScalingCalls() => _scalingService.Verify(s => s.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()), Times.Never());

    private void AssertProjectedScalingCalls(Player player, int targetLevel, Times times) => _scalingService.Verify(s => s.CreateProfileAtLevel(player, targetLevel), times);

    private GameSession? GetSession()
    {
        var field = typeof(global::ConsoleGame.Services.AdventureService).GetField(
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
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _scalingService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpCampaign_FloorGenerationThrows_DoesNotCreateSession()
    {
        // Arrange
        _floorFactory
            .Setup(f => f.CreateFloor(1, true, false, _initialProfile))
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
            f => f.CreateFloor(1, true, false, _initialProfile),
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
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _scalingService.VerifyNoOtherCalls();
    }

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
    [DataRow("monsterScalingProfileService")]
    [DataRow("logger")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string dependency)
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new global::ConsoleGame.Services.AdventureService(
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
                dependency == "craftMenu" ? null! : _craftMenu,
                dependency == "monsterScalingProfileService" ? null! : _scalingService.Object,
                dependency == "logger" ? null! : NullLogger<global::ConsoleGame.Services.AdventureService>.Instance));

        // Assert
        Assert.AreEqual(dependency, exception.ParamName);
    }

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
            f => f.CreateFloor(1, true, false, _initialProfile),
            Times.Once);

        _floorFactory.VerifyNoOtherCalls();

        // Campaign setup does not request a map selection.
        _input.Verify(
            i => i.ReadMenuKey(2),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _scalingService.Verify(s => s.CreateProfile(session.Player), Times.Once());
        AssertNoProjectedScalingCalls();
        _scalingService.VerifyNoOtherCalls();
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
                generateRandomMap, _initialProfile))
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
                generateRandomMap, _initialProfile),
            Times.Once);

        _floorFactory.Verify(
            f => f.CreateFloor(
                existingPlayer.Level,
                false,
                !generateRandomMap, It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _playerDao.Verify(
            d => d.SavePlayerState(It.IsAny<Player>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _scalingService.Verify(s => s.CreateProfile(existingPlayer), Times.Exactly(2));
        AssertNoProjectedScalingCalls();
        _scalingService.VerifyNoOtherCalls();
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
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        _lootService.VerifyNoOtherCalls();

        _scalingService.VerifyNoOtherCalls();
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
                generateRandomMap, _initialProfile))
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
                generateRandomMap, _initialProfile),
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
                generateRandomMap, _initialProfile))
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
                generateRandomMap, _initialProfile),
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
            f => f.CreateFloor(1, true, false, _initialProfile),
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
                It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never);

        Assert.ThrowsException<InvalidOperationException>(() =>
            _service.Adventure());

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void SetUp_FailedFloorGeneration_ClearsPreviousSession()
    {
        // Arrange
        var previousSession = StartCampaign(CreateFloor());

        _floorFactory
            .Setup(f => f.CreateFloor(1, true, false, _initialProfile))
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
            f => f.CreateFloor(1, true, false, _initialProfile),
            Times.Exactly(2));

        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpCampaign_ScalingProfileCreationThrows_DoesNotCreateSession()
    {
        var expectedException = new InvalidOperationException("Campaign scaling profile creation failed.");
        _scalingService.Setup(s => s.CreateProfile(It.IsAny<Player>())).Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpCampaign());

        Assert.AreSame(expectedException, exception);
        Assert.IsNull(GetSession());
        Assert.IsNotNull(_createdPlayer);
        Assert.IsNull(_createdPlayer.CurrentRoom);
        _scalingService.Verify(s => s.CreateProfile(It.Is<Player>(p => ReferenceEquals(p, _createdPlayer))), Times.Once());
        AssertNoProjectedScalingCalls();
        _scalingService.VerifyNoOtherCalls();
        _floorFactory.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void SetUpAdventure_ScalingProfileCreationThrows_ClearsPreviousSession(int mapChoice)
    {
        var previousSession = StartCampaign(CreateFloor());
        var player = previousSession.Player;
        ConfigureAdventurePlayerSelection(player);
        _input.Setup(i => i.ReadMenuKey(2)).Returns(mapChoice);

        var expectedException = new InvalidOperationException("Adventure scaling profile creation failed.");
        _scalingService.Setup(s => s.CreateProfile(player)).Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpAdventure());

        Assert.AreSame(expectedException, exception);
        Assert.IsNull(GetSession());
        Assert.AreEqual(AdventureStatus.Running, previousSession.Status);
        _scalingService.Verify(s => s.CreateProfile(player), Times.Exactly(2));
        AssertNoProjectedScalingCalls();
        _scalingService.VerifyNoOtherCalls();
        _floorFactory.Verify(f => f.CreateFloor(It.IsAny<int>(), false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()), Times.Never());
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpAdventure_SelectedPlayerNoLongerExists_DoesNotCreateSessionOrRequestMap()
    {
        var previous = StartCampaign(CreateFloor());
        var player = previous.Player;
        ConfigureAdventurePlayerSelection(player);
        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns((Player?)null);

        Assert.IsFalse(_service.SetUpAdventure());

        Assert.IsNull(GetSession());
        _input.Verify(i => i.ReadMenuKey(It.IsAny<int>()), Times.Never);
        _scalingService.Verify(s => s.CreateProfile(player), Times.Once());
        _floorFactory.Verify(f => f.CreateFloor(It.IsAny<int>(), false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()), Times.Never);
        _output.Verify(o => o.WriteLine("No player selected.", ConsoleColor.Red), Times.Once());
        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void SetUpCampaign_UnexpectedPlayerInitializationFailure_PropagatesAndClearsSession()
    {
        var previous = StartCampaign(CreateFloor());
        var error = new NotSupportedException("Unexpected initialization failure.");
        _archetypeDao.Setup(d => d.GetAllArchetypes()).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<NotSupportedException>(() => _service.SetUpCampaign()));

        Assert.IsNull(GetSession());
        Assert.AreEqual(AdventureStatus.Running, previous.Status);
        _floorFactory.Verify(f => f.CreateFloor(1, true, false, _initialProfile), Times.Once());
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
        AssertNoProjectedScalingCalls();
    }
}