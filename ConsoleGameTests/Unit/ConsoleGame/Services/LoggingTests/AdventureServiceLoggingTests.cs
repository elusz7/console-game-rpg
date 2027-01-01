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
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class AdventureServiceLoggingTests
{
    private Mock<IInputManager> _inputManagerMock = null!;
    private Mock<IOutputManager> _outputManagerMock = null!;
    private Mock<IPlayerDao> _playerDaoMock = null!;
    private Mock<IArchetypeDao> _archetypeDaoMock = null!;
    private Mock<IFloorFactory> _floorFactoryMock = null!;
    private Mock<IItemFactory> _itemFactoryMock = null!;
    private Mock<ILootService> _lootServiceMock = null!;
    private Mock<IMonsterScalingProfileService> _scalingProfileMock = null!;
    private Mock<IRandomProvider> _randomProviderMock = null!;
    private Mock<ILogger<AdventureService>> _loggerMock = null!;

    private readonly MonsterScalingProfile _profile = new(10M, 30);
    private readonly Queue<Func<int, int>> _menuChoices = new();

    private AdventureService _service = null!;
    private Player _existingPlayer = null!;
    private Player? _createdCampaignPlayer;
    private Archetype _archetype = null!;
    private Floor _floor = null!;

    private readonly Queue<int> _floorMapChoices = new();
    private int _initialMapChoice;

    private const int ExistingPlayerId = 42;
    private const int CampaignPlayerId = 43;
    private const string InitializationRequested = "Game session initialization requested. Campaign mode: {IsCampaign}";

    private const string InitializationStopped =
        "Game session initialization stopped because no player was selected or available. Campaign mode: {IsCampaign}";

    private const string InitializationFailed =
        "Game session initialization failed during player initialization. Campaign mode: {IsCampaign}";

    private const string SessionInitialized =
        "Game session initialized for player {PlayerName}. Player ID: {PlayerId}, Campaign mode: {IsCampaign}, Floor: {FloorLevel}, Player level: {PlayerLevel}, Random map: {RandomMap}";

    private const string SessionEnded =
        "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Campaign mode: {IsCampaign}, Session status: {SessionStatus}, Floor: {FloorLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";

    private const string TreasureCollectionFailed =
        "Treasure collection failed for player {PlayerName}. Player ID: {PlayerId}, Floor: {FloorLevel}, Room: {RoomName}, Monster: {MonsterName}";

    private const string FloorAdvancementFailed =
        "Floor advancement failed for player {PlayerName}. Player ID: {PlayerId}, Current floor: {FloorLevel}, Campaign mode: {IsCampaign}, Completing campaign: {CompletingCampaign}, Random map: {RandomMap}";

    private const string InitializationMapCancelled =
        "Adventure initialization cancelled during map selection for player {PlayerName}. Player ID: {PlayerId}";

    private const string QuitCampaignPrompt = "ending the campaign and saving your character's progress";
    private const string QuitAdventurePrompt = "ending the adventure and discarding this session's progress";

    private const string AdvanceFloorPrompt = "advancing to the next floor";
    private const string CompleteCampaignPrompt = "completing the campaign";

    [TestInitialize]
    public void Setup()
    {
        _inputManagerMock = new Mock<IInputManager>(MockBehavior.Strict);
        _outputManagerMock = new Mock<IOutputManager>();
        _playerDaoMock = new Mock<IPlayerDao>();
        _archetypeDaoMock = new Mock<IArchetypeDao>();
        _floorFactoryMock = new Mock<IFloorFactory>();
        _itemFactoryMock = new Mock<IItemFactory>();
        _lootServiceMock = new Mock<ILootService>();
        _scalingProfileMock = new Mock<IMonsterScalingProfileService>();
        _randomProviderMock = new Mock<IRandomProvider>();
        _loggerMock = new Mock<ILogger<AdventureService>>();

        _loggerMock.Setup(logger => logger.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _randomProviderMock.Setup(random => random.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);
        _randomProviderMock.Setup(random => random.NextDouble()).Returns(0.5);

        _menuChoices.Clear();
        _floorMapChoices.Clear();
        _initialMapChoice = 1;
        _createdCampaignPlayer = null;

        _archetype = CreateArchetype();
        _existingPlayer = CreateExistingPlayer();
        _floor = CreateFloor(1);

        ConfigureInput();
        ConfigurePersistence();

        _scalingProfileMock.Setup(service => service.CreateProfile(It.IsAny<Player>())).Returns(_profile);
        _scalingProfileMock.Setup(service => service.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()))
            .Returns(_profile);
        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(),
                It.IsAny<MonsterScalingProfile>())).Returns(() => _floor);

        _service = CreateService(_loggerMock.Object);
    }

    #region Session Initialization

    [TestMethod]
    public void SetUpAdventure_LogsSessionInitializationRequest()
    {
        Assert.IsTrue(_service.SetUpAdventure());

        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", false));
    }

    [TestMethod]
    public void SetUpCampaign_LogsSessionInitializationRequest()
    {
        Assert.IsTrue(_service.SetUpCampaign());

        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", true));
    }

    [TestMethod]
    public void SetUpAdventure_CharacterSelectionCancelled_LogsCancellation()
    {
        // Arrange
        _inputManagerMock.Setup(input => input.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((Player?)null);

        // Act
        Assert.IsFalse(_service.SetUpAdventure());

        // Assert
        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", false));
        AssertLog(LogLevel.Debug, InitializationStopped, null, ("IsCampaign", false));

        AssertNoLog(SessionInitialized);
        AssertNoLog(InitializationFailed);
        AssertNoLog(SessionEnded);
        AssertNoWarningOrError();

        AssertSequence(InitializationRequested, InitializationStopped);

        _outputManagerMock.Verify(output => output.WriteLine(
            "Character selection cancelled. Returning to the main menu.",
            ConsoleColor.Yellow), Times.Once);

        _outputManagerMock.Verify(output => output.WriteLine(
            "No player selected.", ConsoleColor.Red), Times.Never);

        _playerDaoMock.Verify(dao => dao.GetAllPlayers(), Times.Once);
        _playerDaoMock.VerifyNoOtherCalls();

        _inputManagerMock.Verify(input => input.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);

        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingProfileMock.VerifyNoOtherCalls();
        _lootServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpCampaign_ArchetypeSelectionCancelled_LogsCancellation()
    {
        // Arrange
        _inputManagerMock.Setup(input => input.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                "Select the archetype of Test Campaign Player",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((Archetype?)null);

        // Act
        Assert.IsFalse(_service.SetUpCampaign());

        // Assert
        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", true));
        AssertLog(LogLevel.Debug, InitializationStopped, null, ("IsCampaign", true));

        AssertNoLog(SessionInitialized);
        AssertNoLog(InitializationFailed);
        AssertNoLog(SessionEnded);
        AssertNoWarningOrError();

        AssertSequence(InitializationRequested, InitializationStopped);

        _outputManagerMock.Verify(output => output.WriteLine(
            "Character creation cancelled. Returning to the main menu.",
            ConsoleColor.Yellow), Times.Once);

        _outputManagerMock.Verify(output => output.WriteLine(
            "No player selected.", ConsoleColor.Red), Times.Never);

        Assert.IsNull(_createdCampaignPlayer);

        _playerDaoMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingProfileMock.VerifyNoOtherCalls();
        _lootServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUp_PlayerInitializationFails_LogsWarning(bool isCampaign)
    {
        var exception = new InvalidOperationException("Unable to initialize player.");

        if (isCampaign)
            _archetypeDaoMock.Setup(dao => dao.GetAllArchetypes()).Throws(exception);
        else
            _playerDaoMock.Setup(dao => dao.GetAllPlayers()).Throws(exception);

        var result = isCampaign ? _service.SetUpCampaign() : _service.SetUpAdventure();

        Assert.IsFalse(result);
        AssertLog(LogLevel.Warning, InitializationFailed, exception, ("IsCampaign", isCampaign));
        AssertNoLog(SessionInitialized);
        AssertNoLog(InitializationStopped);
        _outputManagerMock.Verify(output => output.WriteLine(exception.Message, ConsoleColor.Red), Times.Once);
        _floorFactoryMock.Verify(
            factory => factory.CreateFloor(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(),
                It.IsAny<MonsterScalingProfile>()), Times.Never);
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(2, true)]
    public void SetUpAdventure_SuccessfulInitialization_LogsSessionDetails(int mapChoice, bool randomMap)
    {
        _initialMapChoice = mapChoice;

        Assert.IsTrue(_service.SetUpAdventure());

        AssertInitialized(_existingPlayer, false, randomMap);
        Assert.AreSame(_floor.GetEntrance(), _existingPlayer.CurrentRoom);
        _floorFactoryMock.Verify(factory => factory.CreateFloor(_existingPlayer.Level, false, randomMap, _profile),
            Times.Once);
        AssertNoWarningOrError();
    }

    [TestMethod]
    public void SetUpCampaign_SuccessfulInitialization_LogsSessionDetails()
    {
        Assert.IsTrue(_service.SetUpCampaign());

        var player = GetCreatedCampaignPlayer();
        AssertInitialized(player, true, false);
        Assert.AreSame(_floor.GetEntrance(), player.CurrentRoom);
        _floorFactoryMock.Verify(factory => factory.CreateFloor(player.Level, true, false, _profile), Times.Once);
        _inputManagerMock.Verify(input => input.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        AssertNoWarningOrError();
    }

    #endregion

    #region Recoverable Operation Failures

    [TestMethod]
    public void Examine_TreasureCollectionFails_LogsWarning()
    {
        var room = new Room("Vault", "A quiet vault.");
        var monster = new Monster(_randomProviderMock.Object)
        {
            Id = 7,
            Name = "Defeated Monster",
            CurrentHealth = 0,
            MaxHealth = 20,
            Room = room
        };
        room.Monsters.Add(monster);
        _floor.Rooms.Add(room);
        _floor.Monsters.Add(monster);

        var exception = new TreasureException("Treasure could not be collected.");
        _lootServiceMock.Setup(service => service.LootMonster(It.IsAny<GameSession>(), monster, true))
            .Throws(exception);
        _inputManagerMock.Setup(input => input.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(),
            "Select a monster to examine", It.IsAny<Func<Monster, ConsoleColor>?>())).Returns(monster);

        Assert.IsTrue(_service.SetUpAdventure());

        // Arrange a player in a room containing only a defeated monster.
        _existingPlayer.CurrentRoom = room;

        // Examine the defeated monster, then return to the main menu.
        QueueMenuChoices(_ => 1, _ => 0);
        ConfirmQuit(false);

        _service.Adventure();

        AssertLog(LogLevel.Warning, TreasureCollectionFailed, exception,
            ("PlayerName", _existingPlayer.Name),
            ("PlayerId", _existingPlayer.Id),
            ("FloorLevel", _floor.Level),
            ("RoomName", room.Name),
            ("MonsterName", monster.Name));
        _lootServiceMock.Verify(service => service.LootMonster(It.IsAny<GameSession>(), monster, true), Times.Once);
        _outputManagerMock.Verify(output => output.WriteLine($"\n{exception.Message}", ConsoleColor.Red), Times.Once);
        AssertEnded(_existingPlayer, false, ExplorationStatus.Quit);
        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
    public void TryAdvanceFloor_InvalidOperationFailure_LogsWarning()
    {
        AssertAdvancementFailure(new InvalidOperationException("Unable to prepare the next floor."));
    }

    [TestMethod]
    public void TryAdvanceFloor_OverflowFailure_LogsWarning()
    {
        AssertAdvancementFailure(new OverflowException("Floor progression overflowed."));
    }

    [TestMethod]
    public void TryAdvanceFloor_TreasureFailure_LogsWarning()
    {
        AssertAdvancementFailure(new TreasureException("Unable to collect remaining rewards."),
            failDuringRewardCollection: true);
    }

    #endregion

    #region Session Termination

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Adventure_PlayerQuits_LogsTerminalSessionStatus(bool isCampaign)
    {
        var player = StartSession(isCampaign);
        QueueMenuChoices(_ => 0);
        ConfirmQuit(isCampaign);

        _service.Adventure();

        AssertEnded(player, isCampaign, ExplorationStatus.Quit);
        _playerDaoMock.Verify(dao => dao.SavePlayerState(player), isCampaign ? Times.Once() : Times.Never());
        AssertNoWarningOrError();
        AssertAllMenuChoicesUsed();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Adventure_PlayerDies_LogsTerminalSessionStatus(bool isCampaign)
    {
        var player = StartSession(isCampaign);
        player.CurrentHealth = 0;

        // The gameplay loop recognizes defeat before requesting menu input.
        _service.Adventure();

        AssertEnded(player, isCampaign, ExplorationStatus.PlayerDead);
        _playerDaoMock.Verify(dao => dao.SavePlayerState(player), isCampaign ? Times.Once() : Times.Never());
        _outputManagerMock.Verify(output => output.WriteLine(
            "\n=== Room Actions ===",
            ConsoleColor.Cyan), Times.Never());

        _inputManagerMock.Verify(
            input => input.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()),
            isCampaign ? Times.Never() : Times.Once());
        AssertNoWarningOrError();
    }

    [TestMethod]
    public void Adventure_CampaignCompleted_LogsTerminalSessionStatus()
    {
        // Model the final cleared campaign floor without playing the first 19 floors.
        _floor = CreateFloor(20);
        var player = StartSession(true);
        player.Level = 20;

        // Complete Campaign is the last positive menu option.
        QueueMenuChoices(max => max);

        _service.Adventure();

        AssertEnded(player, true, ExplorationStatus.Completed);
        _playerDaoMock.Verify(dao => dao.SavePlayerState(player), Times.Once);
        _floorFactoryMock.Verify(
            factory => factory.CreateFloor(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(),
                It.IsAny<MonsterScalingProfile>()), Times.Once);
        _scalingProfileMock.Verify(service => service.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()),
            Times.Never);
        AssertNoWarningOrError();
        AssertAllMenuChoicesUsed();
    }

    #endregion

    #region Fixture Helpers

    private AdventureService CreateService(ILogger<AdventureService> logger)
    {
        var input = _inputManagerMock.Object;
        var output = _outputManagerMock.Object;
        var random = _randomProviderMock.Object;
        var recipeDao = new Mock<IRecipeDao>().Object;

        // These concrete helpers are non-virtual. Use real instances with
        // mocked external dependencies and silent loggers to isolate the SUT.
        var playerHelper = new PlayerHelper(input, output, _playerDaoMock.Object, _archetypeDaoMock.Object,
            NullLogger<PlayerHelper>.Instance);
        var equipmentHelper = new EquipmentHelper(input, output, NullLogger<EquipmentHelper>.Instance);
        var consumableHelper = new CombatConsumableHelper(input, output, NullLogger<CombatConsumableHelper>.Instance);
        var combatItemHelper = new CombatItemHelper(equipmentHelper, consumableHelper);
        var turnScheduler = new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance);
        var roundCoordinator = new CombatRoundCoordinator(turnScheduler, NullLogger<CombatRoundCoordinator>.Instance,
            NullLogger<DamageResolver>.Instance);
        var combatDisplayHelper =
            new CombatDisplayHelper(new CombatActionDisplayHelper(output), new CombatMenuDisplayHelper(output));
        var combatSkillHelper = new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance);
        var combatHelper = new CombatHelper(input, output, combatItemHelper, roundCoordinator, combatDisplayHelper,
            combatSkillHelper, NullLogger<CombatHelper>.Instance);
        var merchantHelper = new MerchantHelper(input, output, random, recipeDao, NullLogger<MerchantHelper>.Instance);
        var recipeMenu = new RecipeMenu(recipeDao, input, output);
        var craftMenu = new CraftingHelper(output, input, recipeDao, new Mock<ICraftingService>().Object, recipeMenu);
        var campaignService = new CampaignService(playerHelper, NullLogger<CampaignService>.Instance);
        var floorProgressionService = new FloorProgressionService(_floorFactoryMock.Object, _lootServiceMock.Object,
            NullLogger<FloorProgressionService>.Instance, _scalingProfileMock.Object);

        return new AdventureService(output, input, playerHelper, new Mock<IMapManager>().Object,
            new Mock<IRoomNavigationService>().Object, combatHelper,
            merchantHelper, equipmentHelper, _floorFactoryMock.Object, floorProgressionService, _lootServiceMock.Object,
            campaignService, craftMenu, _scalingProfileMock.Object, logger);
    }

    private Archetype CreateArchetype()
    {
        var archetype = new Archetype(_randomProviderMock.Object)
        {
            Id = 1,
            Name = "Warrior",
            Description = "Test archetype",
            ArchetypeType = ArchetypeType.Martial,
            HealthBase = 20,
            AttackBonus = 10M,
            MagicBonus = 5M,
            DefenseBonus = 5M,
            ResistanceBonus = 5M,
            Speed = 5M,
            ResourceName = "Stamina"
        };

        archetype.SetMaxResource(10);
        archetype.SetRecoveryRate(2);

        return archetype;
    }

    private Player CreateExistingPlayer()
    {
        var player = new Player(_randomProviderMock.Object)
        {
            Id = ExistingPlayerId,
            Name = "Test Adventurer",
            ArchetypeId = _archetype.Id,
            Archetype = _archetype.CreateRuntimeArchetype(1)
        };

        player.Initialize();
        player.Inventory.Id = 70;
        player.Inventory.PlayerId = player.Id;

        return player;
    }

    private Floor CreateFloor(int level)
    {
        var merchant = new Merchant(_itemFactoryMock.Object)
        {
            HasMetMerchant = true,
            HasReceivedStarterPack = true
        };
        return new Floor(_randomProviderMock.Object, merchant)
        {
            Level = level,
            Rooms = [new Room("Entrance", "Test entrance")]
        };
    }

    private void ConfigurePersistence()
    {
        _playerDaoMock.Setup(dao => dao.GetAllPlayers()).Returns([_existingPlayer]);
        _playerDaoMock.Setup(dao => dao.GetPlayerByIdNoTracking(_existingPlayer.Id)).Returns(_existingPlayer);
        _archetypeDaoMock.Setup(dao => dao.GetAllArchetypes()).Returns([_archetype]);

        // Reproduce the ID assignment normally performed by persistence.
        _playerDaoMock.Setup(dao => dao.AddPlayer(It.IsAny<Player>())).Callback<Player>(player =>
        {
            player.Id = CampaignPlayerId;
            player.Inventory.Id = 71;
            player.Inventory.PlayerId = player.Id;
            _createdCampaignPlayer = player;
        });
    }

    private void ConfigureInput()
    {
        _inputManagerMock.Setup(input => input.ReadOptionalString(
                "\nWhat is the name of your character?", null))
            .Returns("Test Campaign Player");

        _inputManagerMock.Setup(input => input.ReadKey())
            .Returns(default(ConsoleKeyInfo));

        _inputManagerMock.Setup(input => input.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns(_existingPlayer);

        _inputManagerMock.Setup(input => input.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                "Select the archetype of Test Campaign Player",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns(_archetype);

        // Ordinary advancement and completion are confirmed by default.
        _inputManagerMock.Setup(input => input.ConfirmAction(AdvanceFloorPrompt))
            .Returns(true);

        _inputManagerMock.Setup(input => input.ConfirmAction(CompleteCampaignPrompt))
            .Returns(true);

        string? activeMenu = null;

        _outputManagerMock.Setup(output => output.WriteLine(
                "\n=== Adventure Map ===", ConsoleColor.Cyan))
            .Callback(() => activeMenu = "InitialMap");

        _outputManagerMock.Setup(output => output.WriteLine(
                "\n=== Next Floor Map ===", ConsoleColor.Cyan))
            .Callback(() => activeMenu = "NextFloorMap");

        _outputManagerMock.Setup(output => output.WriteLine(
                "\n=== Room Actions ===", ConsoleColor.Cyan))
            .Callback(() => activeMenu = "RoomActions");

        _inputManagerMock.Setup(input => input.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int maximum, bool allowBack) =>
            {
                Assert.IsTrue(allowBack);

                var menu = activeMenu;
                activeMenu = null;

                int selection;

                switch (menu)
                {
                    case "InitialMap":
                        Assert.AreEqual(2, maximum);

                        selection = _initialMapChoice;
                        break;

                    case "NextFloorMap":
                        Assert.AreEqual(2, maximum);

                        Assert.IsTrue(
                            _floorMapChoices.Count > 0,
                            "Unexpected next-floor map selection.");

                        selection = _floorMapChoices.Dequeue();
                        break;

                    case "RoomActions":
                        Assert.IsTrue(
                            _menuChoices.Count > 0,
                            "Unexpected additional room action menu.");

                        selection = _menuChoices.Dequeue()(maximum);
                        break;

                    default:
                        throw new AssertFailedException(
                            "Menu input was requested without a recognized menu heading.");
                }

                Assert.IsTrue(
                    selection >= 0 && selection <= maximum,
                    $"Invalid scripted selection {selection} for menu '{menu}'.");

                return selection;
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

    private void QueueMenuChoices(params Func<int, int>[] choices)
    {
        foreach (var choice in choices)
            _menuChoices.Enqueue(choice);
    }

    private void ConfirmQuit(bool isCampaign)
    {
        _inputManagerMock.Setup(input => input.ConfirmAction(
                isCampaign ? QuitCampaignPrompt : QuitAdventurePrompt))
            .Returns(true);
    }

    private void AssertAllMenuChoicesUsed()
    {
        Assert.AreEqual(0, _menuChoices.Count, "Not all scripted room actions were used.");
        Assert.AreEqual(0, _floorMapChoices.Count, "Not all scripted floor-map choices were used.");
    }

    private Player StartSession(bool isCampaign)
    {
        Assert.IsTrue(isCampaign ? _service.SetUpCampaign() : _service.SetUpAdventure());

        return isCampaign ? GetCreatedCampaignPlayer() : _existingPlayer;
    }

    private Player GetCreatedCampaignPlayer()
    {
        Assert.IsNotNull(_createdCampaignPlayer, "The campaign player was not created.");

        return _createdCampaignPlayer;
    }

    private void AssertAdvancementFailure(Exception exception, bool failDuringRewardCollection = false)
{
    Assert.IsTrue(_service.SetUpAdventure());

    var originalRoom = _existingPlayer.CurrentRoom;
    var originalInventory = _existingPlayer.Inventory;
    var originalLevel = _existingPlayer.Level;

    if (failDuringRewardCollection)
    {
        var entrance = _floor.GetEntrance();

        var monster = new Monster(_randomProviderMock.Object)
        {
            Id = 8,
            Name = "Defeated Monster",
            CurrentHealth = 0,
            MaxHealth = 20,
            Room = entrance
        };

        _floor.Monsters.Add(monster);
        entrance.Monsters.Add(monster);

        _floorFactoryMock.Setup(factory => factory.CreateFloor(2, false, false, _profile))
            .Returns(CreateFloor(2));

        _lootServiceMock.Setup(service => service.CollectRemainingRewards(It.IsAny<GameSession>()))
            .Callback<GameSession>(session =>
            {
                Assert.AreSame(_floor, session.CurrentFloor);
                Assert.AreSame(_existingPlayer, session.Player);
                Assert.AreSame(originalRoom, session.Player.CurrentRoom);

                Assert.AreEqual(originalLevel, session.Player.Level);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);

                AssertNoLog(FloorAdvancementFailed);
                AssertNoLog(SessionEnded);

                throw exception;
            });
    }
    else
    {
        _floorFactoryMock.Setup(factory => factory.CreateFloor(2, false, false, _profile))
            .Throws(exception);
    }

    // Attempt advancement using the configured map, then exit.
    QueueFloorMapChoices(1);
    QueueMenuChoices(max => max, _ => 0);

    ConfirmQuit(false);

    // Act
    _service.Adventure();

    // Assert
    AssertLog(LogLevel.Warning, FloorAdvancementFailed, exception,
        ("PlayerName", _existingPlayer.Name),
        ("PlayerId", _existingPlayer.Id),
        ("FloorLevel", 1),
        ("IsCampaign", false),
        ("CompletingCampaign", false),
        ("RandomMap", false));

    _floorFactoryMock.Verify(
        factory => factory.CreateFloor(2, false, false, _profile), Times.Once());

    _lootServiceMock.Verify(
        service => service.CollectRemainingRewards(It.IsAny<GameSession>()),
        failDuringRewardCollection ? Times.Once() : Times.Never());

    _lootServiceMock.VerifyNoOtherCalls();

    Assert.AreEqual(originalLevel, _existingPlayer.Level);
    Assert.AreSame(originalRoom, _existingPlayer.CurrentRoom);
    Assert.AreSame(originalInventory, _existingPlayer.Inventory);

    _outputManagerMock.Verify(output => output.WriteLine(
        $"\nUnable to advance: {exception.Message}", ConsoleColor.Red), Times.Once());

    _inputManagerMock.Verify(
        input => input.ConfirmAction(AdvanceFloorPrompt), Times.Once());

    _inputManagerMock.Verify(
        input => input.ConfirmAction(QuitAdventurePrompt), Times.Once());

    _scalingProfileMock.Verify(
        service => service.CreateProfileAtLevel(_existingPlayer, 2), Times.Once());

    _playerDaoMock.Verify(
        dao => dao.SavePlayerState(It.IsAny<Player>()), Times.Never());

    AssertEnded(_existingPlayer, false, ExplorationStatus.Quit);

    AssertSequence(
        InitializationRequested,
        SessionInitialized,
        FloorAdvancementFailed,
        SessionEnded);

    AssertAllMenuChoicesUsed();
}
    
    #endregion

    #region Structured Logging Assertions

    private void AssertInitialized(Player player, bool isCampaign, bool randomMap)
    {
        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", isCampaign));
        AssertLog(LogLevel.Information, SessionInitialized, null,
            ("PlayerName", player.Name),
            ("PlayerId", player.Id),
            ("IsCampaign", isCampaign),
            ("FloorLevel", _floor.Level),
            ("PlayerLevel", player.Level),
            ("RandomMap", randomMap));
        AssertOrder(InitializationRequested, SessionInitialized);
    }

    private void AssertEnded(Player player, bool isCampaign, ExplorationStatus status)
    {
        AssertLog(LogLevel.Information, SessionEnded, null,
            ("PlayerName", player.Name),
            ("PlayerId", player.Id),
            ("IsCampaign", isCampaign),
            ("SessionStatus", status),
            ("FloorLevel", _floor.Level),
            ("PlayerLevel", player.Level),
            ("CurrentHealth", player.CurrentHealth));
        AssertOrder(SessionInitialized, SessionEnded);
    }

    private void AssertLog(LogLevel level, string template, Exception? expectedException,
        params (string Key, object? Value)[] properties)
    {
        // Match the original message template rather than rendered text,
        // then verify severity, exception identity and structured values.
        var matches = GetLogs().Where(log => string.Equals(log.Template, template, StringComparison.Ordinal)).ToList();

        Assert.AreEqual(1, matches.Count, $"Expected exactly one log with template '{template}'.");
        var match = matches[0];

        Assert.AreEqual(level, match.Level, $"Incorrect severity for '{template}'.");
        Assert.AreSame(expectedException, match.Exception, $"Incorrect exception for '{template}'.");

        foreach (var (key, expectedValue) in properties)
        {
            Assert.IsTrue(match.Properties.TryGetValue(key, out var actualValue),
                $"Missing structured property '{key}'.");
            Assert.AreEqual(expectedValue, actualValue, $"Incorrect structured property '{key}' for '{template}'.");
        }
    }

    private void AssertOrder(params string[] templates)
    {
        var logs = GetLogs().ToList();
        var previous = -1;
        foreach (var template in templates)
        {
            var index = logs.FindIndex(previous + 1, log => log.Template == template);
            Assert.IsTrue(index > previous, $"Missing or out-of-order event: {template}");
            previous = index;
        }
    }

    private void AssertSequence(params string[] templates) =>
        CollectionAssert.AreEqual(templates, GetLogs().Select(l => l.Template).ToArray());

    private void AssertNoLog(string template)
    {
        Assert.IsFalse(GetLogs().Any(log => string.Equals(log.Template, template, StringComparison.Ordinal)),
            $"Unexpected log with template '{template}'.");
    }

    private void AssertNoWarningOrError()
    {
        Assert.IsFalse(GetLogs().Any(log => log.Level is LogLevel.Warning or LogLevel.Error or LogLevel.Critical),
            "Expected no warning, error or critical log.");
    }

    private IReadOnlyList<LoggedEntry> GetLogs()
    {
        var result = new List<LoggedEntry>();

        // ILogger extension methods write through ILogger.Log<TState>.
        foreach (var invocation in _loggerMock.Invocations.Where(invocation =>
                     invocation.Method.Name == nameof(ILogger.Log)))
        {
            Assert.IsTrue(invocation.Arguments[2] is IEnumerable<KeyValuePair<string, object?>>,
                "Expected structured logging state.");
            var state = (IEnumerable<KeyValuePair<string, object?>>)invocation.Arguments[2];
            var properties = state.ToDictionary(pair => pair.Key, pair => pair.Value);

            Assert.IsTrue(properties.TryGetValue("{OriginalFormat}", out var template),
                "Missing original log message template.");
            Assert.IsTrue(template is string, "Expected a string message template.");

            result.Add(new LoggedEntry((LogLevel)invocation.Arguments[0], (string)template,
                invocation.Arguments[3] as Exception, properties));
        }

        return result;
    }

    private sealed record LoggedEntry(
        LogLevel Level,
        string Template,
        Exception? Exception,
        IReadOnlyDictionary<string, object?> Properties);

    #endregion

    #region Additional Logging Lifecycle Coverage

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUp_ScalingProfileFails_LogsRequestWithoutInitializationSuccess(bool isCampaign)
    {
        var error = new InvalidOperationException("Initial scaling profile failed.");
        _scalingProfileMock.Setup(s => s.CreateProfile(It.IsAny<Player>())).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() =>
        {
            if (isCampaign) _service.SetUpCampaign();
            else _service.SetUpAdventure();
        }));

        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", isCampaign));
        AssertSequence(InitializationRequested);
        _floorFactoryMock.Verify(
            f => f.CreateFloor(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never());
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUp_FloorGenerationFails_DoesNotLogSuccessfulInitialization(bool isCampaign)
    {
        var error = new InvalidOperationException("Initial floor generation failed.");
        _floorFactoryMock.Setup(f =>
                f.CreateFloor(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()))
            .Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() =>
        {
            if (isCampaign) _service.SetUpCampaign();
            else _service.SetUpAdventure();
        }));

        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", isCampaign));
        AssertSequence(InitializationRequested);
    }

    [TestMethod]
    public void SetUp_FloorMissingEntrance_DoesNotLogSuccessfulInitialization()
    {
        _floor.Rooms.Clear();

        Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpCampaign());

        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", true));
        AssertSequence(InitializationRequested);
    }

    [TestMethod]
    public void Adventure_CancelledQuit_DoesNotLogSessionEndUntilConfirmed()
    {
        var player = StartSession(true);
        QueueMenuChoices(_ => 0, _ => 0);
        var confirmations = 0;
        _inputManagerMock.Setup(i => i.ConfirmAction(QuitCampaignPrompt)).Returns(() =>
        {
            AssertNoLog(SessionEnded);
            return ++confirmations == 2;
        });

        _service.Adventure();

        Assert.AreEqual(2, confirmations);
        AssertEnded(player, true, ExplorationStatus.Quit);
        AssertSequence(InitializationRequested, SessionInitialized, SessionEnded);
        _playerDaoMock.Verify(d => d.SavePlayerState(player), Times.Once());
        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
    public void Adventure_TerminatedSessionRepeatedCall_DoesNotLogEndAgain()
    {
        var player = StartSession(true);
        QueueMenuChoices(_ => 0);
        ConfirmQuit(true);

        _service.Adventure();
        _service.Adventure();

        AssertEnded(player, true, ExplorationStatus.Quit);
        AssertSequence(InitializationRequested, SessionInitialized, SessionEnded);
        _playerDaoMock.Verify(d => d.SavePlayerState(player), Times.Once());
        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
    public void Adventure_TerminalSaveFails_SessionEndAlreadyLoggedAndExceptionPropagates()
    {
        var player = StartSession(true);
        var error = new InvalidOperationException("Terminal save failed.");
        _playerDaoMock.Setup(d => d.SavePlayerState(player)).Callback(() =>
        {
            AssertEnded(player, true, ExplorationStatus.Quit);
            throw error;
        });
        QueueMenuChoices(_ => 0);
        ConfirmQuit(true);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.Adventure()));

        AssertEnded(player, true, ExplorationStatus.Quit);
        AssertSequence(InitializationRequested, SessionInitialized, SessionEnded);
        _playerDaoMock.Verify(d => d.SavePlayerState(player), Times.Once());
        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
    public void TryAdvanceFloor_RandomMapFailure_LogsActualMapPreference()
    {
        var player = StartSession(false);
        QueueFloorMapChoices(2);
        var error = new InvalidOperationException("Random map failed.");
        _floorFactoryMock.Setup(f => f.CreateFloor(2, false, true, _profile)).Throws(error);
        QueueMenuChoices(max => max, _ => 0);
        ConfirmQuit(false);

        _service.Adventure();

        AssertLog(LogLevel.Warning, FloorAdvancementFailed, error,
            ("PlayerName", player.Name), ("PlayerId", player.Id), ("FloorLevel", 1),
            ("IsCampaign", false), ("CompletingCampaign", false), ("RandomMap", true));
        AssertEnded(player, false, ExplorationStatus.Quit);
        AssertSequence(InitializationRequested, SessionInitialized, FloorAdvancementFailed, SessionEnded);
        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
public void TryAdvanceFloor_FinalCampaignRewardFailureThenRetry_LogsWarningBeforeSuccessfulSessionEnd()
{
    // Arrange
    _floor = CreateFloor(20);

    var player = StartSession(true);
    player.Level = 20;

    var entrance = _floor.GetEntrance();

    var monster = new Monster(_randomProviderMock.Object)
    {
        Name = "Defeated Boss",
        CurrentHealth = 0,
        MaxHealth = 20,
        Room = entrance
    };

    _floor.Monsters.Add(monster);
    entrance.Monsters.Add(monster);

    var error = new TreasureException("Final reward failed.");
    var calls = 0;

    GameSession? originalSession = null;

    _lootServiceMock.Setup(l => l.CollectRemainingRewards(It.IsAny<GameSession>()))
        .Callback<GameSession>(session =>
        {
            originalSession ??= session;

            Assert.AreSame(originalSession, session);
            Assert.AreSame(player, session.Player);
            Assert.AreSame(_floor, session.CurrentFloor);
            Assert.AreSame(entrance, player.CurrentRoom);

            Assert.AreEqual(20, player.Level);
            Assert.AreEqual(ExplorationStatus.Running, session.Status);

            AssertNoLog(SessionEnded);

            _playerDaoMock.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());

            if (++calls == 1)
            {
                AssertNoLog(FloorAdvancementFailed);
                throw error;
            }

            AssertLog(LogLevel.Warning, FloorAdvancementFailed, error,
                ("PlayerName", player.Name),
                ("PlayerId", player.Id),
                ("FloorLevel", 20),
                ("IsCampaign", true),
                ("CompletingCampaign", true),
                ("RandomMap", false));
        });

    QueueMenuChoices(max => max, max => max);

    // Act
    _service.Adventure();

    // Assert
    Assert.AreEqual(2, calls);

    AssertLog(LogLevel.Warning, FloorAdvancementFailed, error,
        ("PlayerName", player.Name),
        ("PlayerId", player.Id),
        ("FloorLevel", 20),
        ("IsCampaign", true),
        ("CompletingCampaign", true),
        ("RandomMap", false));

    AssertEnded(player, true, ExplorationStatus.Completed);

    AssertSequence(
        InitializationRequested,
        SessionInitialized,
        FloorAdvancementFailed,
        SessionEnded);

    Assert.AreEqual(20, player.Level);
    Assert.AreSame(entrance, player.CurrentRoom);

    _lootServiceMock.Verify(l => l.CollectRemainingRewards(
        It.Is<GameSession>(s => ReferenceEquals(s, originalSession))), Times.Exactly(2));

    _lootServiceMock.VerifyNoOtherCalls();

    _playerDaoMock.Verify(d => d.SavePlayerState(player), Times.Once());

    _scalingProfileMock.Verify(s => s.CreateProfileAtLevel(
        It.IsAny<Player>(), It.IsAny<int>()), Times.Never());

    _floorFactoryMock.Verify(f => f.CreateFloor(
        It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(),
        It.IsAny<MonsterScalingProfile>()), Times.Once());

    _inputManagerMock.Verify(i => i.ConfirmAction(CompleteCampaignPrompt), Times.Exactly(2));

    _outputManagerMock.Verify(o => o.WriteLine(
        $"\nUnable to advance: {error.Message}", ConsoleColor.Red), Times.Once());

    AssertAllMenuChoicesUsed();
}
    
    [TestMethod]
    public void Adventure_AdvancesThenQuits_LogsFinalFloorAndPlayerLevel()
    {
        var player = StartSession(true);
        var nextFloor = CreateFloor(2);
        _floorFactoryMock.Setup(f => f.CreateFloor(2, true, false, _profile)).Returns(nextFloor);
        QueueMenuChoices(max => max, _ => 0);
        ConfirmQuit(true);

        _service.Adventure();

        AssertLog(LogLevel.Information, SessionEnded, null,
            ("PlayerName", player.Name), ("PlayerId", player.Id), ("IsCampaign", true),
            ("SessionStatus", ExplorationStatus.Quit), ("FloorLevel", 2), ("PlayerLevel", 2),
            ("CurrentHealth", player.CurrentHealth));
        AssertSequence(InitializationRequested, SessionInitialized, SessionEnded);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        _playerDaoMock.Verify(d => d.SavePlayerState(player), Times.Once());
        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
    public void TryAdvanceFloor_UnexpectedException_PropagatesWithoutRecoverableWarningOrSessionEnd()
    {
        StartSession(true);
        var error = new NotSupportedException("Unexpected progression error.");
        _floorFactoryMock.Setup(f => f.CreateFloor(2, true, false, _profile)).Throws(error);
        QueueMenuChoices(max => max);

        Assert.AreSame(error, Assert.ThrowsException<NotSupportedException>(() => _service.Adventure()));

        AssertSequence(InitializationRequested, SessionInitialized);
        _playerDaoMock.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never());
        AssertAllMenuChoicesUsed();
    }

    #endregion

    [TestMethod]
    public void SetUpAdventure_NoSavedCharacters_LogsInitializationStopped()
    {
        // Arrange
        _playerDaoMock.Setup(dao => dao.GetAllPlayers()).Returns([]);

        // Act
        Assert.IsFalse(_service.SetUpAdventure());

        // Assert
        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", false));
        AssertLog(LogLevel.Debug, InitializationStopped, null, ("IsCampaign", false));

        AssertSequence(InitializationRequested, InitializationStopped);
        AssertNoWarningOrError();

        _outputManagerMock.Verify(output => output.WriteLine(
            "No saved characters are available. Start a Campaign to create your first character.",
            ConsoleColor.Yellow), Times.Once);

        _outputManagerMock.Verify(output => output.WriteLine(
            "No player selected.", ConsoleColor.Red), Times.Never);

        _playerDaoMock.Verify(dao => dao.GetAllPlayers(), Times.Once);
        _playerDaoMock.VerifyNoOtherCalls();

        _inputManagerMock.VerifyNoOtherCalls();
        _archetypeDaoMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingProfileMock.VerifyNoOtherCalls();
        _lootServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpCampaign_NoArchetypes_LogsInitializationStopped()
    {
        // Arrange
        _archetypeDaoMock.Setup(dao => dao.GetAllArchetypes()).Returns([]);

        // Act
        Assert.IsFalse(_service.SetUpCampaign());

        // Assert
        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", true));
        AssertLog(LogLevel.Debug, InitializationStopped, null, ("IsCampaign", true));

        AssertSequence(InitializationRequested, InitializationStopped);
        AssertNoWarningOrError();

        _outputManagerMock.Verify(output => output.WriteLine(
            "No archetypes are available. Character creation is currently unavailable.",
            ConsoleColor.Yellow), Times.Once);

        _outputManagerMock.Verify(output => output.WriteLine(
            "No player selected.", ConsoleColor.Red), Times.Never);

        Assert.IsNull(_createdCampaignPlayer);

        _archetypeDaoMock.Verify(dao => dao.GetAllArchetypes(), Times.Once);
        _archetypeDaoMock.VerifyNoOtherCalls();

        _inputManagerMock.VerifyNoOtherCalls();
        _playerDaoMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingProfileMock.VerifyNoOtherCalls();
        _lootServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpCampaign_CharacterNameCancelled_LogsInitializationStopped()
    {
        // Arrange
        _inputManagerMock.Setup(input => input.ReadOptionalString(
                "\nWhat is the name of your character?", null))
            .Returns((string?)null);

        // Act
        Assert.IsFalse(_service.SetUpCampaign());

        // Assert
        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", true));
        AssertLog(LogLevel.Debug, InitializationStopped, null, ("IsCampaign", true));

        AssertSequence(InitializationRequested, InitializationStopped);
        AssertNoWarningOrError();

        _outputManagerMock.Verify(output => output.WriteLine(
            "Character creation cancelled. Returning to the main menu.",
            ConsoleColor.Yellow), Times.Once);

        _outputManagerMock.Verify(output => output.WriteLine(
            "No player selected.", ConsoleColor.Red), Times.Never);

        _inputManagerMock.Verify(input => input.ReadOptionalString(
            "\nWhat is the name of your character?", null), Times.Once);

        _inputManagerMock.VerifyNoOtherCalls();

        Assert.IsNull(_createdCampaignPlayer);

        _playerDaoMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingProfileMock.VerifyNoOtherCalls();
        _lootServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpAdventure_SelectedCharacterUnavailable_LogsInitializationStopped()
    {
        // Arrange
        _playerDaoMock.Setup(dao => dao.GetPlayerByIdNoTracking(_existingPlayer.Id))
            .Returns((Player?)null);

        // Act
        Assert.IsFalse(_service.SetUpAdventure());

        // Assert
        AssertLog(LogLevel.Debug, InitializationRequested, null, ("IsCampaign", false));
        AssertLog(LogLevel.Debug, InitializationStopped, null, ("IsCampaign", false));

        AssertSequence(InitializationRequested, InitializationStopped);
        AssertNoWarningOrError();

        _outputManagerMock.Verify(output => output.WriteLine(
            $"Character [{_existingPlayer.Name}] is no longer available. Select Adventure again to choose another character.",
            ConsoleColor.Yellow), Times.Once);

        _outputManagerMock.Verify(output => output.WriteLine(
            "No player selected.", ConsoleColor.Red), Times.Never);

        _playerDaoMock.Verify(dao => dao.GetAllPlayers(), Times.Once);
        _playerDaoMock.Verify(dao => dao.GetPlayerByIdNoTracking(_existingPlayer.Id), Times.Once);
        _playerDaoMock.VerifyNoOtherCalls();

        _inputManagerMock.Verify(input => input.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);

        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingProfileMock.VerifyNoOtherCalls();
        _lootServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpAdventure_SelectionCancelledThenRetry_LogsStoppedAndSuccessfulInitializationInOrder()
    {
        // Arrange
        _inputManagerMock.SetupSequence(input => input.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((Player?)null)
            .Returns(_existingPlayer)
            .Throws(new InvalidOperationException("Unexpected additional character selection."));

        // Act: first attempt is cancelled.
        Assert.IsFalse(_service.SetUpAdventure());

        // Assert the unsuccessful attempt.
        AssertSequence(InitializationRequested, InitializationStopped);

        AssertLog(LogLevel.Debug, InitializationStopped, null, ("IsCampaign", false));

        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingProfileMock.VerifyNoOtherCalls();

        // Act: retry with a valid character.
        Assert.IsTrue(_service.SetUpAdventure());

        // Assert the complete event sequence.
        AssertSequence(
            InitializationRequested,
            InitializationStopped,
            InitializationRequested,
            SessionInitialized);

        var requests = GetLogs()
            .Where(log => log.Template == InitializationRequested)
            .ToList();

        Assert.AreEqual(2, requests.Count);

        foreach (var request in requests)
        {
            Assert.AreEqual(LogLevel.Debug, request.Level);
            Assert.AreEqual(false, request.Properties["IsCampaign"]);
            Assert.IsNull(request.Exception);
        }

        AssertLog(LogLevel.Information, SessionInitialized, null,
            ("PlayerName", _existingPlayer.Name),
            ("PlayerId", _existingPlayer.Id),
            ("IsCampaign", false),
            ("FloorLevel", _floor.Level),
            ("PlayerLevel", _existingPlayer.Level),
            ("RandomMap", false));

        AssertNoLog(InitializationFailed);
        AssertNoLog(SessionEnded);
        AssertNoWarningOrError();

        Assert.AreSame(_floor.GetEntrance(), _existingPlayer.CurrentRoom);

        _playerDaoMock.Verify(dao => dao.GetAllPlayers(), Times.Exactly(2));

        _playerDaoMock.Verify(dao => dao.GetPlayerByIdNoTracking(_existingPlayer.Id), Times.Once);

        _scalingProfileMock.Verify(service => service.CreateProfile(_existingPlayer), Times.Once);

        _floorFactoryMock.Verify(factory => factory.CreateFloor(
            _existingPlayer.Level, false, false, _profile), Times.Once);

        _inputManagerMock.Verify(input => input.ReadMenuChoice(2, true), Times.Once());

        _playerDaoMock.Verify(dao => dao.SavePlayerState(It.IsAny<Player>()), Times.Never);
        _playerDaoMock.Verify(dao => dao.AddPlayer(It.IsAny<Player>()), Times.Never);
    }

    [TestMethod]
    public void SetUpAdventure_MapSelectionCancelled_LogsCancellationWithoutInitializationSuccess()
    {
        // Arrange
        _initialMapChoice = 0;

        // Act
        Assert.IsFalse(_service.SetUpAdventure());

        // Assert
        AssertLog(LogLevel.Debug, InitializationRequested, null,
            ("IsCampaign", false));

        AssertLog(LogLevel.Debug, InitializationMapCancelled, null,
            ("PlayerName", _existingPlayer.Name),
            ("PlayerId", _existingPlayer.Id));

        AssertSequence(
            InitializationRequested,
            InitializationMapCancelled);

        AssertNoLog(InitializationStopped);
        AssertNoLog(InitializationFailed);
        AssertNoLog(SessionInitialized);
        AssertNoLog(SessionEnded);
        AssertNoWarningOrError();

        Assert.IsNull(_existingPlayer.CurrentRoom);

        _outputManagerMock.Verify(output => output.WriteLine(
            "Map selection cancelled. Returning to the main menu.",
            ConsoleColor.Yellow), Times.Once());

        _inputManagerMock.Verify(input => input.ReadMenuChoice(2, true), Times.Once());

        _playerDaoMock.Verify(dao => dao.GetAllPlayers(), Times.Once());
        _playerDaoMock.Verify(dao => dao.GetPlayerByIdNoTracking(_existingPlayer.Id), Times.Once());

        _playerDaoMock.VerifyNoOtherCalls();
        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingProfileMock.VerifyNoOtherCalls();
        _lootServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(2, true)]
    public void SetUpAdventure_MapSelectionCancelledThenRetried_LogsEventsInOrder(
        int mapChoice,
        bool randomMap)
    {
        // Arrange
        _initialMapChoice = 0;

        // Act: cancel the first map selection.
        Assert.IsFalse(_service.SetUpAdventure());

        // Assert
        AssertSequence(
            InitializationRequested,
            InitializationMapCancelled);

        AssertNoLog(SessionInitialized);

        _floorFactoryMock.VerifyNoOtherCalls();
        _scalingProfileMock.VerifyNoOtherCalls();

        // Act: retry Adventure initialization.
        _initialMapChoice = mapChoice;

        Assert.IsTrue(_service.SetUpAdventure());

        // Assert
        AssertSequence(
            InitializationRequested,
            InitializationMapCancelled,
            InitializationRequested,
            SessionInitialized);

        AssertLog(LogLevel.Debug, InitializationMapCancelled, null,
            ("PlayerName", _existingPlayer.Name),
            ("PlayerId", _existingPlayer.Id));

        AssertLog(LogLevel.Information, SessionInitialized, null,
            ("PlayerName", _existingPlayer.Name),
            ("PlayerId", _existingPlayer.Id),
            ("IsCampaign", false),
            ("FloorLevel", _floor.Level),
            ("PlayerLevel", _existingPlayer.Level),
            ("RandomMap", randomMap));

        var requests = GetLogs()
            .Where(log => log.Template == InitializationRequested)
            .ToList();

        Assert.AreEqual(2, requests.Count);

        foreach (var request in requests)
        {
            Assert.AreEqual(LogLevel.Debug, request.Level);
            Assert.AreEqual(false, request.Properties["IsCampaign"]);
            Assert.IsNull(request.Exception);
        }

        AssertNoLog(InitializationStopped);
        AssertNoLog(InitializationFailed);
        AssertNoLog(SessionEnded);
        AssertNoWarningOrError();

        Assert.AreSame(_floor.GetEntrance(), _existingPlayer.CurrentRoom);

        _inputManagerMock.Verify(input => input.ReadMenuChoice(2, true), Times.Exactly(2));

        _playerDaoMock.Verify(dao => dao.GetAllPlayers(), Times.Exactly(2));
        _playerDaoMock.Verify(dao => dao.GetPlayerByIdNoTracking(_existingPlayer.Id), Times.Exactly(2));

        _scalingProfileMock.Verify(service => service.CreateProfile(_existingPlayer), Times.Once());

        _floorFactoryMock.Verify(factory => factory.CreateFloor(
            _existingPlayer.Level, false, randomMap, _profile), Times.Once());

        _playerDaoMock.Verify(dao => dao.SavePlayerState(It.IsAny<Player>()), Times.Never());
        _lootServiceMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TryAdvanceFloor_ConfirmationDeclined_DoesNotLogFailureOrSessionEnd(bool isCampaign)
    {
        // Arrange
        var player = StartSession(isCampaign);

        _inputManagerMock.Setup(i => i.ConfirmAction(AdvanceFloorPrompt))
            .Returns(() =>
            {
                AssertSequence(InitializationRequested, SessionInitialized);

                return false;
            });

        _inputManagerMock.Setup(i => i.ConfirmAction(
                isCampaign ? QuitCampaignPrompt : QuitAdventurePrompt))
            .Returns(() =>
            {
                // Declining advancement must not have logged a failure or termination.
                AssertSequence(InitializationRequested, SessionInitialized);

                return true;
            });

        QueueMenuChoices(max => max, _ => 0);

        // Act
        _service.Adventure();

        // Assert
        AssertEnded(player, isCampaign, ExplorationStatus.Quit);

        AssertNoLog(FloorAdvancementFailed);
        AssertNoWarningOrError();

        AssertSequence(
            InitializationRequested,
            SessionInitialized,
            SessionEnded);

        Assert.AreEqual(1, player.Level);
        Assert.AreSame(_floor.GetEntrance(), player.CurrentRoom);

        _outputManagerMock.Verify(output => output.WriteLine(
            "You may continue exploring the current floor.",
            ConsoleColor.Cyan), Times.Once());

        _inputManagerMock.Verify(i => i.ConfirmAction(AdvanceFloorPrompt), Times.Once());

        _outputManagerMock.Verify(output => output.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Never());

        _floorFactoryMock.Verify(factory => factory.CreateFloor(
                2, It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        _scalingProfileMock.Verify(service => service.CreateProfileAtLevel(
            It.IsAny<Player>(), It.IsAny<int>()), Times.Never());

        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            isCampaign ? Times.Once() : Times.Never());

        _lootServiceMock.VerifyNoOtherCalls();

        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
    public void TryAdvanceFloor_MapSelectionCancelled_DoesNotLogFailureOrSessionEnd()
    {
        // Arrange
        var player = StartSession(false);

        QueueFloorMapChoices(0);

        QueueMenuChoices(max => max, _ => 0);

        _inputManagerMock.Setup(i => i.ConfirmAction(QuitAdventurePrompt))
            .Returns(() =>
            {
                AssertSequence(InitializationRequested, SessionInitialized);

                return true;
            });

        // Act
        _service.Adventure();

        // Assert
        AssertEnded(player, false, ExplorationStatus.Quit);

        AssertNoLog(FloorAdvancementFailed);
        AssertNoLog(InitializationMapCancelled);
        AssertNoWarningOrError();

        AssertSequence(
            InitializationRequested,
            SessionInitialized,
            SessionEnded);

        Assert.AreEqual(1, player.Level);
        Assert.AreSame(_floor.GetEntrance(), player.CurrentRoom);

        _outputManagerMock.Verify(output => output.WriteLine(
            "Map selection cancelled. You remain on the current floor.",
            ConsoleColor.Yellow), Times.Once());

        _outputManagerMock.Verify(output => output.WriteLine(
            "\n=== Next Floor Map ===",
            ConsoleColor.Cyan), Times.Once());

        _floorFactoryMock.Verify(factory => factory.CreateFloor(
                2, false, It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        _scalingProfileMock.Verify(service => service.CreateProfileAtLevel(
            It.IsAny<Player>(), It.IsAny<int>()), Times.Never());

        _playerDaoMock.Verify(dao => dao.SavePlayerState(It.IsAny<Player>()), Times.Never());

        _lootServiceMock.VerifyNoOtherCalls();

        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
    public void Adventure_CampaignCompletionCancelledThenConfirmed_LogsSessionEndOnlyOnce()
    {
        // Arrange
        _floor = CreateFloor(20);

        var player = StartSession(true);
        player.Level = 20;

        var confirmations = 0;

        _inputManagerMock.Setup(i => i.ConfirmAction(CompleteCampaignPrompt))
            .Returns(() =>
            {
                AssertSequence(InitializationRequested, SessionInitialized);
                AssertNoLog(SessionEnded);

                _playerDaoMock.Verify(
                    dao => dao.SavePlayerState(It.IsAny<Player>()),
                    Times.Never());

                return ++confirmations == 2;
            });

        QueueMenuChoices(max => max, max => max);

        // Act
        _service.Adventure();

        // Assert
        Assert.AreEqual(2, confirmations);

        AssertEnded(player, true, ExplorationStatus.Completed);

        AssertNoLog(FloorAdvancementFailed);
        AssertNoWarningOrError();

        AssertSequence(
            InitializationRequested,
            SessionInitialized,
            SessionEnded);

        _outputManagerMock.Verify(output => output.WriteLine(
            "You may continue exploring the current floor.",
            ConsoleColor.Cyan), Times.Once());

        _outputManagerMock.Verify(output => output.WriteLine(
            $"{player.Name} has successfully completed the campaign!",
            ConsoleColor.Magenta), Times.Once());

        _inputManagerMock.Verify(
            i => i.ConfirmAction(CompleteCampaignPrompt),
            Times.Exactly(2));

        _inputManagerMock.Verify(
            i => i.ConfirmAction(QuitCampaignPrompt),
            Times.Never());

        _playerDaoMock.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once());

        _floorFactoryMock.Verify(factory => factory.CreateFloor(
                21, true, false, It.IsAny<MonsterScalingProfile>()),
            Times.Never());

        _scalingProfileMock.Verify(service => service.CreateProfileAtLevel(
            It.IsAny<Player>(), It.IsAny<int>()), Times.Never());

        _lootServiceMock.Verify(l => l.CollectRemainingRewards(It.IsAny<GameSession>()), Times.Once());
        _lootServiceMock.VerifyNoOtherCalls();

        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
    public void Examine_MonsterSelectionCancelled_DoesNotLogTreasureFailure()
    {
        // Arrange
        var room = new Room("Vault", "A quiet vault.");

        var monster = new Monster(_randomProviderMock.Object)
        {
            Id = 7,
            Name = "Defeated Monster",
            CurrentHealth = 0,
            MaxHealth = 20,
            Room = room
        };

        room.Monsters.Add(monster);
        _floor.Rooms.Add(room);
        _floor.Monsters.Add(monster);

        var player = StartSession(false);
        player.CurrentRoom = room;

        _inputManagerMock.Setup(input => input.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to examine",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((Monster?)null);

        QueueMenuChoices(_ => 1, _ => 0);

        _inputManagerMock.Setup(i => i.ConfirmAction(QuitAdventurePrompt))
            .Returns(() =>
            {
                AssertSequence(InitializationRequested, SessionInitialized);

                return true;
            });

        // Act
        _service.Adventure();

        // Assert
        AssertEnded(player, false, ExplorationStatus.Quit);

        AssertNoLog(TreasureCollectionFailed);
        AssertNoWarningOrError();

        AssertSequence(
            InitializationRequested,
            SessionInitialized,
            SessionEnded);

        Assert.AreSame(room, player.CurrentRoom);

        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);

        _outputManagerMock.Verify(output => output.WriteLine(
            "\nMonster inspection cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _lootServiceMock.VerifyNoOtherCalls();

        _playerDaoMock.Verify(dao => dao.SavePlayerState(It.IsAny<Player>()), Times.Never());

        AssertAllMenuChoicesUsed();
    }

    [TestMethod]
    public void Adventure_MovementCancelled_DoesNotLogFailureOrSessionEnd()
    {
        // Arrange
        var entrance = _floor.GetEntrance();

        var room = new Room("Northern Chamber", "An empty chamber.");

        entrance.North = room;
        room.South = entrance;

        _floor.Rooms.Add(room);

        var player = StartSession(false);
        player.CurrentRoom = room;

        _inputManagerMock.Setup(input => input.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                "Select a direction to move",
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((string?)null);

        // A cleared non-entrance room offers View Map and Move to Another Room.
        QueueMenuChoices(max => max, _ => 0);

        _inputManagerMock.Setup(i => i.ConfirmAction(QuitAdventurePrompt))
            .Returns(() =>
            {
                AssertSequence(InitializationRequested, SessionInitialized);

                return true;
            });

        // Act
        _service.Adventure();

        // Assert
        AssertEnded(player, false, ExplorationStatus.Quit);

        AssertNoWarningOrError();

        AssertSequence(
            InitializationRequested,
            SessionInitialized,
            SessionEnded);

        Assert.AreSame(room, player.CurrentRoom);

        _outputManagerMock.Verify(output => output.WriteLine(
            $"Movement cancelled. You remain in {room.Name}.",
            ConsoleColor.Yellow), Times.Once());

        _inputManagerMock.Verify(input => input.Selector(
            It.IsAny<List<string>>(),
            It.IsAny<Func<string, string>>(),
            "Select a direction to move",
            It.IsAny<Func<string, ConsoleColor>?>()), Times.Once());

        _playerDaoMock.Verify(dao => dao.SavePlayerState(It.IsAny<Player>()), Times.Never());

        _lootServiceMock.VerifyNoOtherCalls();

        AssertAllMenuChoicesUsed();
    }
}