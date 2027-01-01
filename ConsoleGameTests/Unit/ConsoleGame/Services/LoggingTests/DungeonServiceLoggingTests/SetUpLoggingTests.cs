using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests.DungeonServiceLoggingTests;

[TestClass]
public class SetUpLoggingTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IIoManager> _io = null!;
    private Mock<IRoomNavigationService> _navigationService = null!;
    private Mock<IRoomNavigationHelper> _navigationHelper = null!;
    private Mock<IPlayerDao> _players = null!;
    private Mock<IArchetypeDao> _archetypes = null!;
    private Mock<IMonsterScalingProfileService> _scaling = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<ILogger<DungeonService>> _logger = null!;
    private DungeonService _service = null!;
    private Player _player = null!;
    private readonly MonsterScalingProfile _profile = new(20M, 60);

    private const int Level = 10;
    private const string Requested = "Dungeon setup requested.";
    private const string PlayerCancelled = "Dungeon setup cancelled during player initialization.";
    private const string PlayerIneligible = "Player {PlayerName} is not eligible for dungeon entry. Player level: {PlayerLevel}, Minimum level: {MinimumDungeonLevel}";
    private const string Initialized = "Initialized player {PlayerName} for dungeon setup. Player ID: {PlayerId}, Player level: {PlayerLevel}";
    private const string ConfigurationCancelled = "Dungeon configuration cancelled for player {PlayerName}.";
    private const string Declined = "Dungeon configuration confirmation declined by player {PlayerName}.";
    private const string Confirmed = "Player {PlayerName} confirmed dungeon configuration. Level: {DungeonLevel}, Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}";
    private const string Created = "Dungeon session created for player {PlayerName}. Player ID: {PlayerId}, Dungeon level: {DungeonLevel}, Rooms: {RoomCount}, Monsters: {MonsterCount}";
    private const string GenerationFailed = "Unable to generate monsters for dungeon requested by player {PlayerName}. Dungeon level: {DungeonLevel}, Mythos: {Mythos}, Creature family: {CreatureFamily}";
    private const string Entered = "Entering initialized dungeon session.";

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();

        _io = new Mock<IIoManager>();
        _io.SetupGet(i => i.InputManager).Returns(_input.Object);
        _io.SetupGet(i => i.OutputManager).Returns(_output.Object);

        _players = new Mock<IPlayerDao>(MockBehavior.Strict);
        _archetypes = new Mock<IArchetypeDao>(MockBehavior.Strict);
        _scaling = new Mock<IMonsterScalingProfileService>(MockBehavior.Strict);
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        _configuration = new Mock<IDungeonConfigurationHelper>(MockBehavior.Strict);
        _navigationService = new Mock<IRoomNavigationService>(MockBehavior.Strict);
        _navigationHelper = new Mock<IRoomNavigationHelper>(MockBehavior.Strict);

        _logger = new Mock<ILogger<DungeonService>>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        _player = NewPlayer();
        _players.Setup(d => d.GetAllPlayers()).Returns([_player]);
        _players.Setup(d => d.GetPlayerByIdNoTracking(_player.Id)).Returns(_player);

        var helper = new PlayerHelper(_input.Object, _output.Object, _players.Object,
            _archetypes.Object, NullLogger<PlayerHelper>.Instance);
        var merchantHelper = new MerchantHelper(
            _input.Object,
            _output.Object,
            Mock.Of<IRandomProvider>(),
            new Mock<IRecipeDao>(MockBehavior.Strict).Object,
            NullLogger<MerchantHelper>.Instance);
        
        var craftingRecipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        var craftingService = new Mock<ICraftingService>(MockBehavior.Strict);

        var recipeMenu = new RecipeMenu(
            craftingRecipes.Object, _input.Object, _output.Object);

        var craftingHelper = new CraftingHelper(
            _output.Object, _input.Object, craftingRecipes.Object,
            craftingService.Object, recipeMenu);
        
        var equipmentHelper = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);
        var consumableHelper = new CombatConsumableHelper(
    _input.Object, _output.Object, NullLogger<CombatConsumableHelper>.Instance);

var combatItemHelper = new CombatItemHelper(equipmentHelper, consumableHelper);

var turnScheduler = new CombatTurnScheduler(
    NullLogger<CombatTurnScheduler>.Instance);

var roundCoordinator = new CombatRoundCoordinator(
    turnScheduler, NullLogger<CombatRoundCoordinator>.Instance,
    NullLogger<DamageResolver>.Instance);

var combatDisplayHelper = new CombatDisplayHelper(
    new CombatActionDisplayHelper(_output.Object),
    new CombatMenuDisplayHelper(_output.Object));

var combatSkillHelper = new CombatSkillHelper(
    NullLogger<CombatSkillHelper>.Instance);

var combat = new CombatHelper(
    _input.Object, _output.Object, combatItemHelper, roundCoordinator,
    combatDisplayHelper, combatSkillHelper, NullLogger<CombatHelper>.Instance);
        _service = new DungeonService(
            _io.Object,
            helper,
            _scaling.Object,
            _factory.Object,
            _configuration.Object,
            _navigationService.Object,
            _navigationHelper.Object,
            merchantHelper,
            craftingHelper,
            equipmentHelper, combat, Mock.Of<ILootHelper>(),
            _logger.Object);
    }

    #region Initialization logs

    [TestMethod]
    public void SetUpDungeon_PlayerMenuCancelled_LogsRequestAndCancellationOnly()
    {
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckPlayerCancellation();
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpDungeon_NoSavedPlayers_LogsPlayerInitializationCancellation()
    {
        _players.Setup(d => d.GetAllPlayers()).Returns([]);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckPlayerCancellation();
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpDungeon_PlayerSelectionCancelled_LogsPlayerInitializationCancellation()
    {
        SelectPlayer(null);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckPlayerCancellation();
        _players.Verify(d => d.GetPlayerByIdNoTracking(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void SetUpDungeon_ReloadedPlayerBelowMinimum_LogsPlayerInitializationCancellation()
    {
        SelectPlayer(_player);
        var lowerLevelPlayer = NewPlayer(Level - 1);
        _players.Setup(d => d.GetPlayerByIdNoTracking(_player.Id)).Returns(lowerLevelPlayer);

        Assert.IsFalse(_service.SetUpDungeon());

        // PlayerHelper rejects the reloaded character before the service guard.
        CheckPlayerCancellation();
    }

    [TestMethod]
    public void SetUpDungeon_NewCharacter_LogsPersistedIdentityAndDungeonStartingLevel()
    {
        var definition = CreateArchetype("Dungeon Warrior", ArchetypeType.Martial, 30);
        definition.Id = 7;
        definition.IsCore = true;

        _archetypes.Setup(d => d.GetAllArchetypes()).Returns([definition]);
        _players.Setup(d => d.AddPlayer(It.IsAny<Player>())).Callback<Player>(player =>
        {
            player.Id = 43;
            player.Inventory.Id = 35;
        });

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(1);
        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("New Dungeon Hero");
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>())).Returns(definition);

        _configuration.Setup(c => c.EstablishDungeonConfiguration(It.IsAny<IPlayer>()))
            .Returns((DungeonConfiguration?)null);

        Assert.IsFalse(_service.SetUpDungeon());

        Check(Requested, LogLevel.Debug);
        Check(Initialized, LogLevel.Debug, ("PlayerName", "New Dungeon Hero"), ("PlayerId", 43), ("PlayerLevel", Level));
        Check(ConfigurationCancelled, LogLevel.Debug, ("PlayerName", "New Dungeon Hero"));
        Order(Requested, Initialized, ConfigurationCancelled);
        Absent(PlayerCancelled, PlayerIneligible, Declined, Confirmed, Created, GenerationFailed, Entered);
        _configuration.Verify(c => c.EstablishDungeonConfiguration(It.Is<IPlayer>(p => p.Id == 43 && p.Level == Level)), Times.Once);
        _configuration.VerifyNoOtherCalls();
        VerifyNoGeneration();
    }

    #endregion

    #region Configuration and generation logs

    [TestMethod]
    public void SetUpDungeon_ConfigurationCancelled_LogsInitializedPlayerAndCancellation()
    {
        SelectPlayer(_player);
        _configuration.Setup(c => c.EstablishDungeonConfiguration(_player)).Returns((DungeonConfiguration?)null);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckInitialized();
        Check(ConfigurationCancelled, LogLevel.Debug, ("PlayerName", _player.Name));
        Order(Requested, Initialized, ConfigurationCancelled);
        Absent(PlayerCancelled, PlayerIneligible, Declined, Confirmed, Created, GenerationFailed, Entered);
        _configuration.Verify(c => c.EstablishDungeonConfiguration(_player), Times.Once);
        _configuration.VerifyNoOtherCalls();
        VerifyNoGeneration();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_ConfirmationDeclined_LogsDeclineWithoutGeneration(bool familyTheme)
    {
        var configuration = ArrangeConfiguration(familyTheme, confirm: false);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckInitialized();
        Check(Declined, LogLevel.Debug, ("PlayerName", _player.Name));
        Order(Requested, Initialized, Declined);
        Absent(ConfigurationCancelled, Confirmed, Created, GenerationFailed, Entered);
        VerifyConfiguration(configuration);
        VerifyNoGeneration();
    }

    [TestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced, false)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced, true)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun, false)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun, true)]
    public void SetUpDungeon_Success_LogsConfirmedConfigurationAndCreatedSession(
        DungeonSize size, DungeonBalance balance, bool familyTheme)
    {
        var configuration = ArrangeConfiguration(familyTheme, size, balance);
        Generate(configuration);

        Assert.IsTrue(_service.SetUpDungeon());

        CheckInitialized();
        CheckConfirmed(configuration);
        CheckCreated(configuration);
        Order(Requested, Initialized, Confirmed, Created);
        Absent(PlayerCancelled, PlayerIneligible, ConfigurationCancelled, Declined, GenerationFailed, Entered);
        VerifyConfiguration(configuration);
        _scaling.Verify(s => s.CreateProfile(_player), Times.Once);
        _factory.Verify(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            _profile, It.IsAny<ArchetypeType>(), configuration.Mythos, configuration.Family), Times.Once);
        _factory.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_MonsterGenerationException_LogsWarningWithOriginalExceptionAndConfiguration(bool familyTheme)
    {
        var configuration = ArrangeConfiguration(familyTheme);
        var error = new MonsterGenerationException("No eligible boss templates.");

        _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
        _factory.Setup(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            _profile, It.IsAny<ArchetypeType>(), configuration.Mythos, configuration.Family)).Throws(error);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckInitialized();
        CheckConfirmed(configuration);
        CheckGenerationFailed(configuration, error);
        Order(Requested, Initialized, Confirmed, GenerationFailed);
        Absent(Created, Declined, ConfigurationCancelled, Entered);
    }

    [TestMethod]
    public void SetUpDungeon_ProfileThrowsMonsterGenerationException_LogsSameRecoverableWarning()
    {
        var configuration = ArrangeConfiguration();
        var error = new MonsterGenerationException("Cannot calculate monster scaling.");

        _scaling.Setup(s => s.CreateProfile(_player)).Throws(error);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckConfirmed(configuration);
        CheckGenerationFailed(configuration, error);
        Order(Confirmed, GenerationFailed);
        Absent(Created, Entered);
        _factory.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SetUpDungeon_UnexpectedGenerationOrScalingFailure_DoesNotLogRecoverableWarningOrSuccess(bool failScaling)
    {
        var configuration = ArrangeConfiguration();
        var error = new InvalidOperationException("Unexpected failure.");

        if (failScaling)
            _scaling.Setup(s => s.CreateProfile(_player)).Throws(error);
        else
        {
            _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
            _factory.Setup(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
                _profile, It.IsAny<ArchetypeType>(), configuration.Mythos, configuration.Family)).Throws(error);
        }

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon()));

        CheckInitialized();
        CheckConfirmed(configuration);
        Order(Requested, Initialized, Confirmed);
        Absent(GenerationFailed, Created, Entered);
        Assert.IsFalse(Logs().Any(l => l.Exception != null));

        if (failScaling)
            _factory.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_ConfigurationException_PropagatesWithoutGenerationLogs(bool failConfirmation)
    {
        SelectPlayer(_player);
        var configuration = NewConfiguration();
        var error = new InvalidOperationException("Configuration failed.");

        if (failConfirmation)
        {
            _configuration.Setup(c => c.EstablishDungeonConfiguration(_player)).Returns(configuration);
            _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Throws(error);
        }
        else
            _configuration.Setup(c => c.EstablishDungeonConfiguration(_player)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon()));

        CheckInitialized();
        Order(Requested, Initialized);
        Absent(ConfigurationCancelled, Declined, Confirmed, GenerationFailed, Created, Entered);
        VerifyNoGeneration();
    }

    [TestMethod]
    public void SetUpDungeon_GenerationFailureThenRetry_LogsWarningOnlyForFailedAttemptAndSuccessOnlyForRetry()
    {
        var configuration = ArrangeConfiguration();
        var error = new MonsterGenerationException("Missing templates.");

        _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
        _factory.SetupSequence(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            _profile, It.IsAny<ArchetypeType>(), configuration.Mythos, configuration.Family))
            .Throws(error)
            .Returns(NewDungeon(configuration));

        Assert.IsFalse(_service.SetUpDungeon());
        CheckGenerationFailed(configuration, error);
        Absent(Created, Entered);

        Assert.IsTrue(_service.SetUpDungeon());

        Assert.AreEqual(2, Logs().Count(l => l.Template == Requested));
        Assert.AreEqual(2, Logs().Count(l => l.Template == Initialized));
        Assert.AreEqual(2, Logs().Count(l => l.Template == Confirmed));
        CheckGenerationFailed(configuration, error);
        CheckCreated(configuration);
        Order(Requested, Initialized, Confirmed, GenerationFailed, Requested, Initialized, Confirmed, Created);
        Absent(Entered);
    }

    [TestMethod]
    public void SetUpDungeon_Success_DoesNotLogDungeonEntry()
    {
        var configuration = ArrangeConfiguration();
        Generate(configuration);

        Assert.IsTrue(_service.SetUpDungeon());

        CheckCreated(configuration);
        Absent(Entered);

        _navigationService.VerifyNoOtherCalls();
        _navigationHelper.VerifyNoOtherCalls();
    }
    #endregion

    #region Fixtures

    private static Player NewPlayer(int level = Level)
    {
        var definition = CreateArchetype("Dungeon Warrior", ArchetypeType.Martial, 30);
        definition.Id = 7;
        definition.IsCore = true;

        var player = new Player
        {
            Id = 42,
            Name = "Dungeon Hero",
            ArchetypeId = definition.Id,
            Archetype = definition.CreateRuntimeArchetype(1)
        };

        player.Initialize();
        while (player.Level < level)
            player.LevelUp();

        player.Inventory.Id = 34;
        return player;
    }

    private static DungeonConfiguration NewConfiguration(bool familyTheme = false,
        DungeonSize size = DungeonSize.Small, DungeonBalance balance = DungeonBalance.Balanced)
        => new(Level, familyTheme ? null : MythosType.Olympian,
            familyTheme ? CreatureFamily.Beast : null, size, balance);

    private static Dungeon NewDungeon(DungeonConfiguration configuration)
    {
        var dungeon = new Dungeon(Mock.Of<IRandomProvider>());
        dungeon.SetParameters(configuration.Level, configuration.Size, configuration.Balance,
            configuration.Mythos, configuration.Family);

        // Fixed population: verify actual factory-result counts rather than population formulas.
        dungeon.Rooms = [CreateRoom("Entrance"), .. Enumerable.Range(1, (int)configuration.Size).Select(i => CreateRoom($"Room {i}"))];
        dungeon.Monsters = [MonsterDefinitionRules.Create(ThreatLevel.Low), MonsterDefinitionRules.Create(ThreatLevel.Boss)];
        dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());
        return dungeon;
    }

    private void SelectPlayer(Player? player)
    {
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns(player);
    }

    private DungeonConfiguration ArrangeConfiguration(bool familyTheme = false,
        DungeonSize size = DungeonSize.Small, DungeonBalance balance = DungeonBalance.Balanced, bool confirm = true)
    {
        SelectPlayer(_player);

        var configuration = NewConfiguration(familyTheme, size, balance);
        _configuration.Setup(c => c.EstablishDungeonConfiguration(_player)).Returns(configuration);
        _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Returns(confirm);
        return configuration;
    }

    private void Generate(DungeonConfiguration configuration)
    {
        _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
        _factory.Setup(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            _profile, It.IsAny<ArchetypeType>(), configuration.Mythos, configuration.Family)).Returns(() => NewDungeon(configuration));
    }

    private void VerifyConfiguration(DungeonConfiguration configuration)
    {
        _configuration.Verify(c => c.EstablishDungeonConfiguration(_player), Times.Once);
        _configuration.Verify(c => c.ConfirmDungeonConfiguration(configuration), Times.Once);
        _configuration.VerifyNoOtherCalls();
    }

    private void VerifyNoGeneration()
    {
        _scaling.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
    }

    #endregion

    #region Log assertions

    private void CheckPlayerCancellation()
    {
        Check(Requested, LogLevel.Debug);
        Check(PlayerCancelled, LogLevel.Debug);
        Order(Requested, PlayerCancelled);
        Absent(Initialized, PlayerIneligible, ConfigurationCancelled, Declined, Confirmed, Created, GenerationFailed, Entered);
        _configuration.VerifyNoOtherCalls();
        VerifyNoGeneration();
    }

    private void CheckInitialized()
    {
        Check(Requested, LogLevel.Debug);
        Check(Initialized, LogLevel.Debug, ("PlayerName", _player.Name), ("PlayerId", _player.Id), ("PlayerLevel", _player.Level));
    }

    private void CheckConfirmed(DungeonConfiguration configuration)
    {
        Check(Confirmed, LogLevel.Debug, ("PlayerName", _player.Name), ("DungeonLevel", configuration.Level),
            ("DungeonSize", configuration.Size), ("DungeonBalance", configuration.Balance),
            ("Mythos", configuration.Mythos), ("CreatureFamily", configuration.Family));
    }

    private void CheckCreated(DungeonConfiguration configuration)
    {
        Check(Created, LogLevel.Information, ("PlayerName", _player.Name), ("PlayerId", _player.Id),
            ("DungeonLevel", configuration.Level), ("RoomCount", (int)configuration.Size + 1), ("MonsterCount", 2));
    }

    private void CheckGenerationFailed(DungeonConfiguration configuration, Exception error)
    {
        CheckLog(GenerationFailed, LogLevel.Warning, error, ("PlayerName", _player.Name),
            ("DungeonLevel", configuration.Level), ("Mythos", configuration.Mythos), ("CreatureFamily", configuration.Family));
    }

    private sealed record LogEntry(LogLevel LogLevel, string Template, Dictionary<string, object?> Properties, Exception? Exception);

    private List<LogEntry> Logs()
    {
        return _logger.Invocations
            .Where(i => i.Method.Name == nameof(ILogger.Log))
            .Select(i =>
            {
                var properties = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2])
                    .ToDictionary(p => p.Key, p => p.Value);
                var template = (string)properties["{OriginalFormat}"]!;
                properties.Remove("{OriginalFormat}");

                return new LogEntry((LogLevel)i.Arguments[0], template, properties, i.Arguments[3] as Exception);
            })
            .ToList();
    }

    private void Check(string template, LogLevel level, params (string Key, object? Value)[] properties)
        => CheckLog(template, level, null, properties);

    private void CheckLog(string template, LogLevel level, Exception? exception,
        params (string Key, object? Value)[] properties)
    {
        var matching = Logs().Where(l => l.Template == template).ToList();
        Assert.AreEqual(1, matching.Count, $"Expected exactly one log with template: {template}");

        var log = matching.Single();
        Assert.AreEqual(level, log.LogLevel, template);
        Assert.AreSame(exception, log.Exception, $"Incorrect exception for: {template}");
        Assert.AreEqual(properties.Length, log.Properties.Count, $"Incorrect property count: {template}");

        foreach (var (key, expected) in properties)
        {
            Assert.IsTrue(log.Properties.TryGetValue(key, out var actual), $"Missing property {key}: {template}");
            Assert.AreEqual(expected, actual, $"Incorrect value for {key}: {template}");
        }
    }

    private void Absent(params string[] templates)
    {
        var logs = Logs();
        foreach (var template in templates)
            Assert.IsFalse(logs.Any(l => l.Template == template), $"Unexpected log: {template}");
    }

    private void Order(params string[] templates)
    {
        var logs = Logs();
        var previous = -1;

        foreach (var template in templates)
        {
            var next = logs.FindIndex(previous + 1, l => l.Template == template);
            Assert.IsTrue(next > previous, $"Missing or out-of-order log: {template}");
            previous = next;
        }
    }

    #endregion
}
