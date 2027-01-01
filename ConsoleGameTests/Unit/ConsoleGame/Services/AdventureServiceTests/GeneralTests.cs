using System.Reflection;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Enums;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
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
    private CraftingHelper _craftingHelper = null!;

    private AdventureService _service = null!;
    private Archetype _archetype = null!;
    private Player? _createdPlayer;

    private const string QuitCampaignPrompt = "ending the campaign and saving your character's progress";
    private const string QuitAdventurePrompt = "ending the adventure and discarding this session's progress";

    private const string AdvanceFloorPrompt = "advancing to the next floor";
    private const string CompleteCampaignPrompt = "completing the campaign";

    private const string AdvanceWithTreasurePrompt =
        "leaving the remaining treasure behind and advancing to the next floor";

    private const string CompleteWithTreasurePrompt =
        "leaving the remaining treasure behind and completing the campaign";

    private const string ReturnToMainMenu = "Return to Main Menu";

    private readonly Queue<int> _floorMapChoices = new();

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
        _scalingService.Setup(s => s.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()))
            .Returns(_nextFloorProfile);

        _floorMapChoices.Clear();

        _input.Setup(i => i.ConfirmAction(QuitCampaignPrompt)).Returns(true);
        _input.Setup(i => i.ConfirmAction(QuitAdventurePrompt)).Returns(true);

        _input.Setup(i => i.ConfirmAction(AdvanceFloorPrompt)).Returns(true);
        _input.Setup(i => i.ConfirmAction(CompleteCampaignPrompt)).Returns(true);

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

        _input.Setup(i => i.ReadOptionalString("\nWhat is the name of your character?", null))
            .Returns("Test Hero");

        _input.Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                "Select the archetype of Test Hero",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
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
        _floorProgressionService = new FloorProgressionService(_floorFactory.Object, _lootService.Object,
            NullLogger<FloorProgressionService>.Instance, _scalingService.Object);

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
                new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance),
                NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance),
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
            recipeDao,
            _input.Object,
            _output.Object);

        _craftingHelper = new CraftingHelper(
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
            _craftingHelper,
            _scalingService.Object,
            NullLogger<AdventureService>.Instance);
    }

    private Floor CreateFloor(
        int level = 1,
        bool hasEntrance = true)
    {
        var merchant = new Merchant(_itemFactory.Object)
        {
            HasMetMerchant = true
        };
        var floor = new Floor(_random.Object, merchant)
        {
            Level = level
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
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([player]);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns(player);

        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns(player);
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
            ExplorationStatus.Running,
            session.Status);

        Assert.AreSame(
            floor,
            session.CurrentFloor);

        Assert.AreSame(
            floor.GetEntrance(),
            session.Player.CurrentRoom);

        _scalingService.Verify(s => s.CreateProfile(It.Is<Player>(p => ReferenceEquals(p, session.Player))),
            Times.Once());

        return session;
    }

    private void AssertNoProjectedScalingCalls() =>
        _scalingService.Verify(s => s.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()), Times.Never());

    private void AssertProjectedScalingCalls(Player player, int targetLevel, Times times) =>
        _scalingService.Verify(s => s.CreateProfileAtLevel(player, targetLevel), times);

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
    var selectingFloorMap = false;

    // Detect the next-floor map selection menu.
    _output.Setup(o => o.WriteLine("\n=== Next Floor Map ===", ConsoleColor.Cyan))
        .Callback(() =>
        {
            selectingFloorMap = true;
            displayedOptions.Clear();
        });

    // Capture numbered adventure and combat menu options.
    _output.Setup(o => o.WriteLine(It.IsAny<string>(), ConsoleColor.Yellow))
        .Callback<string, ConsoleColor>((message, _) =>
        {
            if (selectingFloorMap)
                return;

            var separator = message.IndexOf(". ", StringComparison.Ordinal);

            if (separator <= 0)
                return;

            if (!int.TryParse(message[..separator], out var index))
                return;

            if (index < 0)
                return;

            if (index == 1)
                displayedOptions.Clear();

            displayedOptions[message[(separator + 2)..]] = index;
        });

    _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
        .Returns((int maximum, bool allowBack) =>
        {
            // Floor map selection uses its own independent input queue.
            if (selectingFloorMap)
            {
                Assert.AreEqual(2, maximum, "Expected two map options.");
                Assert.IsTrue(allowBack, "Map selection must allow cancellation.");

                if (_floorMapChoices.Count == 0)
                {
                    throw new AssertFailedException(
                        "Unexpected next-floor map selection request.");
                }

                var mapChoice = _floorMapChoices.Dequeue();

                Assert.IsTrue(mapChoice >= 0 && mapChoice <= maximum);

                selectingFloorMap = false;
                displayedOptions.Clear();

                return mapChoice;
            }

            // Normal adventure or combat menu selection.
            if (pending.Count == 0)
            {
                throw new AssertFailedException(
                    $"Unexpected menu request. Maximum: {maximum}, Allow back: {allowBack}. " +
                    $"Displayed options: {string.Join(", ", displayedOptions.Keys)}");
            }

            var action = pending.Peek();

            Assert.IsTrue(
                displayedOptions.TryGetValue(action, out var index),
                $"Expected menu action '{action}' was unavailable. " +
                $"Available options: {string.Join(", ", displayedOptions.Keys)}");

            Assert.IsTrue(index >= (allowBack ? 0 : 1));
            Assert.IsTrue(index <= maximum);

            pending.Dequeue();
            displayedOptions.Clear();

            return index;
        });
}

    private void QueueFloorMapChoices(params int[] choices)
    {
        foreach (var choice in choices)
        {
            Assert.IsTrue(choice is >= 0 and <= 2, $"Invalid map choice: {choice}");

            _floorMapChoices.Enqueue(choice);
        }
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
    public void SetUpAdventure_NoSavedCharacters_DisplaysGuidanceWithoutCreatingSession()
    {
        // Arrange
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        // Act
        var result = _service.SetUpAdventure();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());

        _output.Verify(o => o.WriteLine(
            "No saved characters are available. Start a Campaign to create your first character.",
            ConsoleColor.Yellow), Times.Once);

        _output.Verify(o => o.WriteLine("No player selected.", ConsoleColor.Red), Times.Never);

        _input.Verify(i => i.Selector(
            It.IsAny<List<Player>>(),
            It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Never);

        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);
        _playerDao.VerifyNoOtherCalls();

        _archetypeDao.VerifyNoOtherCalls();
        _floorFactory.VerifyNoOtherCalls();
        _scalingService.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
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
    [DataRow("craftingHelper")]
    [DataRow("monsterScalingProfileService")]
    [DataRow("logger")]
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
                dependency == "craftingHelper" ? null! : _craftingHelper,
                dependency == "monsterScalingProfileService" ? null! : _scalingService.Object,
                dependency == "logger" ? null! : NullLogger<AdventureService>.Instance));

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
            ExplorationStatus.Running,
            session.Status);

        _floorFactory.Verify(
            f => f.CreateFloor(1, true, false, _initialProfile),
            Times.Once);

        _floorFactory.VerifyNoOtherCalls();

        // Campaign setup does not request a map selection.
        _input.Verify(
            i => i.ReadMenuChoice(2, true),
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
            .Setup(i => i.ReadMenuChoice(2, true))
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
            ExplorationStatus.Running,
            session.Status);

        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreSame(
            floor.GetEntrance(),
            session.Player.CurrentRoom);

        _playerDao.Verify(
            d => d.GetPlayerByIdNoTracking(existingPlayer.Id),
            Times.Once);

        _input.Verify(
            i => i.ReadMenuChoice(2, true),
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
    public void SetUpCampaign_NoArchetypes_DisplaysGuidanceWithoutCreatingSession()
    {
        // Arrange
        _archetypeDao.Setup(d => d.GetAllArchetypes()).Returns([]);

        // Act
        var result = _service.SetUpCampaign();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());
        Assert.IsNull(_createdPlayer);

        _output.Verify(o => o.WriteLine(
            "No archetypes are available. Character creation is currently unavailable.",
            ConsoleColor.Yellow), Times.Once);

        _output.Verify(o => o.WriteLine("No player selected.", ConsoleColor.Red), Times.Never);

        _input.VerifyNoOtherCalls();

        _archetypeDao.Verify(d => d.GetAllArchetypes(), Times.Once);
        _archetypeDao.VerifyNoOtherCalls();

        _playerDao.VerifyNoOtherCalls();
        _floorFactory.VerifyNoOtherCalls();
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
            .Setup(i => i.ReadMenuChoice(2, true))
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
            i => i.ReadMenuChoice(2, true),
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
            .Setup(i => i.ReadMenuChoice(2, true))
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
            i => i.ReadMenuChoice(2, true),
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

        firstSession.End(ExplorationStatus.Quit);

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
            ExplorationStatus.Running,
            secondSession.Status);

        Assert.AreEqual(
            ExplorationStatus.Quit,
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

        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        // Act
        var result = _service.SetUpAdventure();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());

        Assert.AreEqual(ExplorationStatus.Running, previousSession.Status);

        _output.Verify(o => o.WriteLine(
            "No saved characters are available. Start a Campaign to create your first character.",
            ConsoleColor.Yellow), Times.Once);

        _input.Verify(i => i.Selector(
            It.IsAny<List<Player>>(),
            It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Never);

        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);

        _floorFactory.Verify(f => f.CreateFloor(
            It.IsAny<int>(), false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()), Times.Never);

        Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure());

        _scalingService.Verify(s => s.CreateProfile(previousSession.Player), Times.Once);
        AssertNoProjectedScalingCalls();

        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
        _lootService.VerifyNoOtherCalls();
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
            ExplorationStatus.Running,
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
        _scalingService.Verify(s => s.CreateProfile(It.Is<Player>(p => ReferenceEquals(p, _createdPlayer))),
            Times.Once());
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
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(mapChoice);

        var expectedException = new InvalidOperationException("Adventure scaling profile creation failed.");
        _scalingService.Setup(s => s.CreateProfile(player)).Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpAdventure());

        Assert.AreSame(expectedException, exception);
        Assert.IsNull(GetSession());
        Assert.AreEqual(ExplorationStatus.Running, previousSession.Status);
        _scalingService.Verify(s => s.CreateProfile(player), Times.Exactly(2));
        AssertNoProjectedScalingCalls();
        _scalingService.VerifyNoOtherCalls();
        _floorFactory.Verify(
            f => f.CreateFloor(It.IsAny<int>(), false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never());
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpAdventure_SelectedPlayerNoLongerExists_DoesNotCreateSessionOrRequestMap()
    {
        // Arrange
        var previous = StartCampaign(CreateFloor());
        var player = previous.Player;

        ConfigureAdventurePlayerSelection(player);

        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns((Player?)null);

        // Act
        var result = _service.SetUpAdventure();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());

        _output.Verify(o => o.WriteLine(
            $"Character [{player.Name}] is no longer available. Select Adventure again to choose another character.",
            ConsoleColor.Yellow), Times.Once);

        _output.Verify(o => o.WriteLine("No player selected.", ConsoleColor.Red), Times.Never);

        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);

        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(player.Id), Times.Once);
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);

        _scalingService.Verify(s => s.CreateProfile(player), Times.Once);
        AssertNoProjectedScalingCalls();

        _floorFactory.Verify(f => f.CreateFloor(
            It.IsAny<int>(), false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()), Times.Never);

        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpCampaign_UnexpectedPlayerInitializationFailure_PropagatesAndClearsSession()
    {
        var previous = StartCampaign(CreateFloor());
        var error = new NotSupportedException("Unexpected initialization failure.");
        _archetypeDao.Setup(d => d.GetAllArchetypes()).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<NotSupportedException>(() => _service.SetUpCampaign()));

        Assert.IsNull(GetSession());
        Assert.AreEqual(ExplorationStatus.Running, previous.Status);
        _floorFactory.Verify(f => f.CreateFloor(1, true, false, _initialProfile), Times.Once());
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void SetUpCampaign_CharacterNameCancelled_DoesNotCreateSessionOrPersistPlayer()
    {
        // Arrange
        _input.Setup(i => i.ReadOptionalString("\nWhat is the name of your character?", null))
            .Returns((string?)null);

        // Act
        var result = _service.SetUpCampaign();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());
        Assert.IsNull(_createdPlayer);

        _output.Verify(o => o.WriteLine(
            "Character creation cancelled. Returning to the main menu.",
            ConsoleColor.Yellow), Times.Once);

        _output.Verify(o => o.WriteLine("No player selected.", ConsoleColor.Red), Times.Never);

        _input.Verify(i => i.ReadOptionalString("\nWhat is the name of your character?", null), Times.Once);

        _input.Verify(i => i.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Never);

        _input.VerifyNoOtherCalls();
        _playerDao.VerifyNoOtherCalls();
        _floorFactory.VerifyNoOtherCalls();
        _scalingService.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpCampaign_ArchetypeSelectionCancelled_DoesNotCreateSessionOrPersistPlayer()
    {
        // Arrange
        _input.Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                "Select the archetype of Test Hero",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((Archetype?)null);

        // Act
        var result = _service.SetUpCampaign();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());
        Assert.IsNull(_createdPlayer);

        _output.Verify(o => o.WriteLine(
            "Character creation cancelled. Returning to the main menu.",
            ConsoleColor.Yellow), Times.Once);

        _output.Verify(o => o.WriteLine("No player selected.", ConsoleColor.Red), Times.Never);

        _input.Verify(i => i.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            "Select the archetype of Test Hero",
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Once);

        _playerDao.VerifyNoOtherCalls();
        _floorFactory.VerifyNoOtherCalls();
        _scalingService.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpAdventure_CharacterSelectionCancelled_DoesNotLoadPlayerOrRequestMap()
    {
        // Arrange
        var player = new Player
        {
            Id = 10,
            Name = "Existing Hero",
            ArchetypeId = _archetype.Id,
            Archetype = _archetype.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        ConfigureAdventurePlayerSelection(player);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((Player?)null);

        // Act
        var result = _service.SetUpAdventure();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());

        _output.Verify(o => o.WriteLine(
            "Character selection cancelled. Returning to the main menu.",
            ConsoleColor.Yellow), Times.Once);

        _output.Verify(o => o.WriteLine("No player selected.", ConsoleColor.Red), Times.Never);

        _input.Verify(i => i.Selector(
            It.IsAny<List<Player>>(),
            It.IsAny<Func<Player, string>>(),
            "Select a character to play with",
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Once);

        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);
        _playerDao.VerifyNoOtherCalls();

        _input.VerifyNoOtherCalls();
        _archetypeDao.VerifyNoOtherCalls();
        _floorFactory.VerifyNoOtherCalls();
        _scalingService.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpCampaign_CancelledThenRetried_CreatesNewSessionSuccessfully()
    {
        // Arrange
        var floor = CreateFloor();
        ConfigureCampaignSetup(floor);

        _input.SetupSequence(i => i.ReadOptionalString("\nWhat is the name of your character?", null))
            .Returns((string?)null)
            .Returns("Test Hero")
            .Throws(new InvalidOperationException("Unexpected additional character name input."));

        // Act and Assert: first attempt is canceled.
        Assert.IsFalse(_service.SetUpCampaign());
        Assert.IsNull(GetSession());
        Assert.IsNull(_createdPlayer);

        _playerDao.VerifyNoOtherCalls();
        _floorFactory.VerifyNoOtherCalls();
        _scalingService.VerifyNoOtherCalls();

        // Act: retry character creation.
        Assert.IsTrue(_service.SetUpCampaign());

        // Assert
        var session = GetSession();

        Assert.IsNotNull(session);
        Assert.IsNotNull(_createdPlayer);
        Assert.AreSame(_createdPlayer, session.Player);
        Assert.AreEqual("Test Hero", session.Player.Name);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        Assert.IsTrue(session.IsCampaign);

        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Once);
        _floorFactory.Verify(f => f.CreateFloor(1, true, false, _initialProfile), Times.Once);
        _scalingService.Verify(s => s.CreateProfile(session.Player), Times.Once);

        _input.Verify(i => i.ReadOptionalString("\nWhat is the name of your character?", null), Times.Exactly(2));

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpAdventure_NoSavedCharacters_ThenCampaign_CreatesFirstCharacterSuccessfully()
    {
        // Arrange
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        var floor = CreateFloor();
        ConfigureCampaignSetup(floor);

        // Act and Assert: Adventure is initially unavailable.
        Assert.IsFalse(_service.SetUpAdventure());
        Assert.IsNull(GetSession());

        _output.Verify(o => o.WriteLine(
            "No saved characters are available. Start a Campaign to create your first character.",
            ConsoleColor.Yellow), Times.Once);

        _floorFactory.VerifyNoOtherCalls();
        _scalingService.VerifyNoOtherCalls();

        // Act: follow the displayed guidance.
        Assert.IsTrue(_service.SetUpCampaign());

        // Assert
        var session = GetSession();

        Assert.IsNotNull(session);
        Assert.IsNotNull(_createdPlayer);
        Assert.AreSame(_createdPlayer, session.Player);
        Assert.IsTrue(session.IsCampaign);
        Assert.AreEqual(1, session.Player.Level);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        Assert.AreSame(floor.GetEntrance(), session.Player.CurrentRoom);

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);
        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Once);

        _floorFactory.Verify(f => f.CreateFloor(1, true, false, _initialProfile), Times.Once);
        _scalingService.Verify(s => s.CreateProfile(session.Player), Times.Once);

        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpAdventure_UnavailableCharacterThenRetry_LoadsAvailableCharacterSuccessfully()
    {
        // Arrange
        var missingPlayer = new Player
        {
            Id = 10,
            Name = "Unavailable Hero",
            ArchetypeId = _archetype.Id,
            Archetype = _archetype.CreateRuntimeArchetype(1)
        };

        missingPlayer.Initialize();

        var availablePlayer = new Player
        {
            Id = 20,
            Name = "Available Hero",
            ArchetypeId = _archetype.Id,
            Archetype = _archetype.CreateRuntimeArchetype(1)
        };

        availablePlayer.Initialize();

        _playerDao.SetupSequence(d => d.GetAllPlayers())
            .Returns([missingPlayer, availablePlayer])
            .Returns([availablePlayer])
            .Throws(new InvalidOperationException("Unexpected additional player query."));

        _input.SetupSequence(i => i.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns(missingPlayer)
            .Returns(availablePlayer)
            .Throws(new InvalidOperationException("Unexpected additional player selection."));

        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(missingPlayer.Id)).Returns((Player?)null);
        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(availablePlayer.Id)).Returns(availablePlayer);

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(1);

        var floor = CreateFloor(availablePlayer.Level);

        _floorFactory.Setup(f => f.CreateFloor(
            availablePlayer.Level, false, false, _initialProfile)).Returns(floor);

        // Act and Assert: first character is unavailable.
        Assert.IsFalse(_service.SetUpAdventure());
        Assert.IsNull(GetSession());

        _output.Verify(o => o.WriteLine(
            $"Character [{missingPlayer.Name}] is no longer available. Select Adventure again to choose another character.",
            ConsoleColor.Yellow), Times.Once);

        _floorFactory.VerifyNoOtherCalls();
        _scalingService.VerifyNoOtherCalls();

        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);

        // Act: select the remaining character.
        Assert.IsTrue(_service.SetUpAdventure());

        // Assert
        var session = GetSession();

        Assert.IsNotNull(session);
        Assert.AreSame(availablePlayer, session.Player);
        Assert.IsFalse(session.IsCampaign);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), session.Player.CurrentRoom);

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Exactly(2));
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(missingPlayer.Id), Times.Once);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(availablePlayer.Id), Times.Once);

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);

        _scalingService.Verify(s => s.CreateProfile(availablePlayer), Times.Once);
        _scalingService.Verify(s => s.CreateProfile(missingPlayer), Times.Never);

        _floorFactory.Verify(f => f.CreateFloor(
            availablePlayer.Level, false, false, _initialProfile), Times.Once);

        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    #region Adventure Map Selection

    [TestMethod]
    public void SetUpAdventure_MapSelectionCancelled_DoesNotCreateSession()
    {
        // Arrange
        var player = new Player
        {
            Id = 10,
            Name = "Existing Hero",
            ArchetypeId = _archetype.Id,
            Archetype = _archetype.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        ConfigureAdventurePlayerSelection(player);

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        // Act
        var result = _service.SetUpAdventure();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());
        Assert.IsNull(player.CurrentRoom);

        _output.Verify(o => o.WriteLine(
            "Map selection cancelled. Returning to the main menu.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once());

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once());
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(player.Id), Times.Once());
        _playerDao.VerifyNoOtherCalls();

        _floorFactory.VerifyNoOtherCalls();
        _scalingService.VerifyNoOtherCalls();
        _lootService.VerifyNoOtherCalls();
        _mapManager.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpAdventure_MapSelectionCancelled_ClearsPreviousSessionWithoutMovingPlayer()
    {
        // Arrange
        var previousSession = StartCampaign(CreateFloor());
        var player = previousSession.Player;
        var previousRoom = player.CurrentRoom;

        ConfigureAdventurePlayerSelection(player);

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        // Act
        var result = _service.SetUpAdventure();

        // Assert
        Assert.IsFalse(result);
        Assert.IsNull(GetSession());

        Assert.AreSame(previousRoom, player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, previousSession.Status);

        _floorFactory.Verify(f => f.CreateFloor(
                It.IsAny<int>(), false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        _scalingService.Verify(s => s.CreateProfile(player), Times.Once());
        AssertNoProjectedScalingCalls();
        _scalingService.VerifyNoOtherCalls();

        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());

        _lootService.VerifyNoOtherCalls();
        _mapManager.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(2, true)]
    public void SetUpAdventure_MapSelectionCancelledThenRetried_CreatesSessionSuccessfully(
        int mapChoice, bool generateRandomMap)
    {
        // Arrange
        var player = new Player
        {
            Id = 10,
            Name = "Returning Hero",
            ArchetypeId = _archetype.Id,
            Archetype = _archetype.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        ConfigureAdventurePlayerSelection(player);

        _input.SetupSequence(i => i.ReadMenuChoice(2, true))
            .Returns(0)
            .Returns(mapChoice)
            .Throws(new AssertFailedException("Unexpected additional map selection."));

        var floor = CreateFloor(player.Level);

        _floorFactory.Setup(f => f.CreateFloor(
                player.Level, false, generateRandomMap, _initialProfile))
            .Returns(floor);

        // Act and Assert: cancel initial map selection.
        Assert.IsFalse(_service.SetUpAdventure());

        Assert.IsNull(GetSession());
        Assert.IsNull(player.CurrentRoom);

        _floorFactory.VerifyNoOtherCalls();
        _scalingService.VerifyNoOtherCalls();

        // Act: retry.
        Assert.IsTrue(_service.SetUpAdventure());

        // Assert
        var session = GetSession();

        Assert.IsNotNull(session);
        Assert.AreSame(player, session.Player);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(floor.GetEntrance(), player.CurrentRoom);
        Assert.IsFalse(session.IsCampaign);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Exactly(2));

        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(player.Id), Times.Exactly(2));
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());

        _floorFactory.Verify(f => f.CreateFloor(
            player.Level, false, generateRandomMap, _initialProfile), Times.Once());

        _floorFactory.VerifyNoOtherCalls();

        _scalingService.Verify(s => s.CreateProfile(player), Times.Once());
        AssertNoProjectedScalingCalls();
        _scalingService.VerifyNoOtherCalls();

        _lootService.VerifyNoOtherCalls();
    }

    #endregion

    private static Room ConnectRoomToEntrance(Floor floor)
    {
        var entrance = floor.GetEntrance();

        var room = new Room("Eastern Chamber", "A quiet chamber east of the entrance.");

        entrance.East = room;
        room.West = entrance;

        floor.Rooms.Add(room);

        return room;
    }

    private void ConfigureDirectionSelection(string? direction)
    {
        _input.Setup(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                "Select a direction to move",
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns(direction);
    }

    #region Room Navigation

    [TestMethod]
    public void Adventure_MoveSelectionCancelled_RemainsInCurrentRoom()
    {
        // Arrange
        var floor = CreateFloor();

        var destination = ConnectRoomToEntrance(floor);
        var entrance = floor.GetEntrance();

        var session = StartCampaign(floor);

        ConfigureDirectionSelection(null);

        QueueMenuActions(
            "Move to Another Room",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        Assert.AreEqual(1, session.Player.Level);

        _output.Verify(o => o.WriteLine(
            $"Movement cancelled. You remain in {entrance.Name}.",
            ConsoleColor.Yellow), Times.Once());

        _mapManager.Verify(m => m.UpdateCurrentRoom(entrance), Times.Once());
        _mapManager.Verify(m => m.UpdateCurrentRoom(destination), Times.Never());

        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_MoveSelectionCancelled_DoesNotResetRestAvailability()
    {
        // Arrange
        var floor = CreateFloor();

        ConnectRoomToEntrance(floor);

        var entrance = floor.GetEntrance();

        var session = StartCampaign(floor);
        session.Player.CurrentHealth -= 10;

        ConfigureDirectionSelection(null);

        QueueMenuActions(
            "Rest",
            "Move to Another Room",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreEqual(session.Player.MaxHealth, session.Player.CurrentHealth);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _output.Verify(o => o.WriteLine(
            "1. Rest", ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You wake up feeling refreshed and ready to take on the world!",
            ConsoleColor.Green), Times.Once());

        // One rest checkpoint and one confirmed exit.
        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Exactly(2));

        AssertNoProjectedScalingCalls();
    }

    [TestMethod]
    public void Adventure_MoveSelectionValid_ChangesRoomAndUpdatesMap()
    {
        // Arrange
        var floor = CreateFloor();

        var entrance = floor.GetEntrance();
        var destination = ConnectRoomToEntrance(floor);

        var session = StartCampaign(floor);

        _input.Setup(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                "Select a direction to move",
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> directions, Func<string, string> display, string _, Func<string, ConsoleColor>? _) =>
            {
                CollectionAssert.AreEquivalent(new[] { "East" }, directions.ToArray());

                Assert.AreEqual("East - ???", display("East"));

                return "East";
            });

        QueueMenuActions(
            "Move to Another Room",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(destination, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        Assert.AreEqual(1, session.Player.Level);

        _mapManager.Verify(m => m.UpdateCurrentRoom(entrance), Times.Once());
        _mapManager.Verify(m => m.UpdateCurrentRoom(destination), Times.Once());

        _output.Verify(o => o.WriteLine(
            $"You are now in {destination.Name}.",
            ConsoleColor.Cyan), Times.Once());

        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_MoveSelectionUnavailable_DoesNotMovePlayer()
    {
        // Arrange
        var floor = CreateFloor();

        ConnectRoomToEntrance(floor);

        var entrance = floor.GetEntrance();
        var session = StartCampaign(floor);

        // Simulate a selection that is not among the available directions.
        ConfigureDirectionSelection("North");

        QueueMenuActions(
            "Move to Another Room",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _output.Verify(o => o.WriteLine(
            "The selected direction (North) is no longer available.",
            ConsoleColor.Yellow), Times.Once());

        _mapManager.Verify(m => m.UpdateCurrentRoom(entrance), Times.Once());

        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_MoveConnectionRemovedDuringSelection_DoesNotMovePlayer()
    {
        // Arrange
        var floor = CreateFloor();

        var entrance = floor.GetEntrance();
        var destination = ConnectRoomToEntrance(floor);

        var session = StartCampaign(floor);

        _input.Setup(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                "Select a direction to move",
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns(() =>
            {
                // Simulate the available connection becoming stale.
                entrance.East = null;

                return "East";
            });

        QueueMenuActions(
            "Move to Another Room",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _output.Verify(o => o.WriteLine(
            "The selected direction (East) is no longer available.",
            ConsoleColor.Yellow), Times.Once());

        _mapManager.Verify(m => m.UpdateCurrentRoom(destination), Times.Never());

        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_NoConnectedRooms_DoesNotOfferMovement()
    {
        // Arrange
        var floor = CreateFloor();

        var session = StartCampaign(floor);

        QueueMenuActions(ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(floor.GetEntrance(), session.Player.CurrentRoom);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.EndsWith(
                ". Move to Another Room", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Never());

        _input.Verify(i => i.Selector(
            It.IsAny<List<string>>(),
            It.IsAny<Func<string, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<string, ConsoleColor>?>()), Times.Never());

        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
    }

    [TestMethod]
    public void Adventure_MoveToAnotherRoomAndReturn_ResetsRestAvailability()
    {
        // Arrange
        var floor = CreateFloor();

        var entrance = floor.GetEntrance();
        var destination = ConnectRoomToEntrance(floor);

        var session = StartCampaign(floor);

        _input.SetupSequence(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                "Select a direction to move",
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns("East")
            .Returns("West")
            .Throws(new AssertFailedException("Unexpected additional movement selection."));

        QueueMenuActions(
            "Rest",
            "Move to Another Room",
            "Move to Another Room",
            "Rest",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _mapManager.Verify(m => m.UpdateCurrentRoom(entrance), Times.Exactly(2));
        _mapManager.Verify(m => m.UpdateCurrentRoom(destination), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You wake up feeling refreshed and ready to take on the world!",
            ConsoleColor.Green), Times.Exactly(2));

        // Two rest checkpoints and one confirmed exit.
        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Exactly(3));

        AssertNoProjectedScalingCalls();
    }

    #endregion

    #region Map Browsing

    [TestMethod]
    public void Adventure_ViewMap_ReturnsToOriginalRoomWithoutMovingPlayer()
    {
        // Arrange
        var floor = CreateFloor();

        var entrance = floor.GetEntrance();
        var destination = ConnectRoomToEntrance(floor);

        var session = StartCampaign(floor);

        _mapManager.Setup(m => m.TraverseMap(entrance))
            .Callback(() =>
            {
                Assert.AreSame(entrance, session.Player.CurrentRoom);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);

                _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());

                _lootService.VerifyNoOtherCalls();
            });

        QueueMenuActions(
            "View Map",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);

        Assert.AreEqual(1, session.Player.Level);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _mapManager.Verify(m => m.TraverseMap(entrance), Times.Once());

        // Initial room rendering and restoration after browsing.
        _mapManager.Verify(m => m.UpdateCurrentRoom(entrance), Times.Exactly(2));
        _mapManager.Verify(m => m.UpdateCurrentRoom(destination), Times.Never());

        _output.Verify(o => o.WriteLine(
            $"You are in {entrance.Name}.",
            ConsoleColor.Cyan), Times.Once());

        // Only the confirmed campaign exit saves the player.
        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Once());

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_ViewMapAfterRest_DoesNotResetRestAvailability()
    {
        // Arrange
        var floor = CreateFloor();

        var entrance = floor.GetEntrance();
        var session = StartCampaign(floor);

        QueueMenuActions(
            "Rest",
            "View Map",
            ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _mapManager.Verify(m => m.TraverseMap(entrance), Times.Once());

        _output.Verify(o => o.WriteLine(
            "1. Rest", ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You wake up feeling refreshed and ready to take on the world!",
            ConsoleColor.Green), Times.Once());

        _playerDao.Verify(d => d.SavePlayerState(session.Player), Times.Exactly(2));

        AssertNoProjectedScalingCalls();
        _lootService.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Adventure_LivingMonstersPresent_HidesMapAndMovementOptions()
    {
        // Arrange
        var floor = CreateFloor();

        var entrance = floor.GetEntrance();

        ConnectRoomToEntrance(floor);

        AddMonsterToFloor(floor, entrance, "Goblin", 10);

        var session = StartCampaign(floor);

        QueueMenuActions(ReturnToMainMenu);

        // Act
        _service.Adventure();

        // Assert
        _output.Verify(o => o.WriteLine(
            "1. Fight Monsters", ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.EndsWith(
                ". View Map", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Never());

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.EndsWith(
                ". Move to Another Room", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Never());

        _mapManager.Verify(m => m.TraverseMap(It.IsAny<Room>()), Times.Never());

        _input.Verify(i => i.Selector(
            It.IsAny<List<string>>(),
            It.IsAny<Func<string, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<string, ConsoleColor>?>()), Times.Never());

        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);

        _lootService.VerifyNoOtherCalls();
    }

    #endregion
}