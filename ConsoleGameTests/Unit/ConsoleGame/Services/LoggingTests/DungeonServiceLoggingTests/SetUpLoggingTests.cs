using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests.DungeonServiceLoggingTests;

[TestClass]
public class SetUpLoggingTests
{
    private ScriptedInput _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _players = null!;
    private Mock<IArchetypeDao> _archetypes = null!;
    private Mock<IMonsterScalingProfileService> _scaling = null!;
    private Mock<IDungeonFactory> _factory = null!;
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
    private const string Menu = "Dungeon configuration menu selection: {MenuChoice}";
    private const string Standard = "Creating standard dungeon configuration at level {DungeonLevel}.";
    private const string StandardTheme = "Selected standard dungeon theme. Mythos: {Mythos}, Creature family: {CreatureFamily}";
    private const string Custom = "Creating custom dungeon configuration at level {DungeonLevel}.";
    private const string CustomCancelled = "Custom dungeon theme selection cancelled.";
    private const string CustomTheme = "Selected custom dungeon theme. Mythos: {Mythos}, Creature family: {CreatureFamily}";
    private const string CustomCreated = "Created custom dungeon configuration. Level: {DungeonLevel}, Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}";
    private const string Eligibility = "Retrieved eligible dungeon themes for level {DungeonLevel}. Mythos count: {MythosCount}, Creature family count: {FamilyCount}";
    private const string NoThemes = "No eligible dungeon themes are available for level {DungeonLevel}.";
    private const string Confirmation = "Dungeon configuration confirmation result: {Confirmed}";
    private const string Entered = "Entering initialized dungeon session.";

    [TestInitialize]
    public void Setup()
    {
        _input = new ScriptedInput();
        _output = new Mock<IOutputManager>();
        _players = new Mock<IPlayerDao>(MockBehavior.Strict);
        _archetypes = new Mock<IArchetypeDao>(MockBehavior.Strict);
        _scaling = new Mock<IMonsterScalingProfileService>(MockBehavior.Strict);
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        _logger = new Mock<ILogger<DungeonService>>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        _player = NewPlayer();
        _players.Setup(d => d.GetAllPlayers()).Returns([_player]);
        _players.Setup(d => d.GetPlayerByIdNoTracking(_player.Id)).Returns(_player);

        var helper = new PlayerHelper(_input, _output.Object, _players.Object, _archetypes.Object,
            NullLogger<PlayerHelper>.Instance);

        _service = new DungeonService(_input, _output.Object, helper, _scaling.Object, _factory.Object, _logger.Object);
    }

    #region Initialization logs

    [TestMethod]
    public void SetUpDungeon_PlayerMenuCancelled_LogsRequestAndCancellationOnly()
    {
        _input.EnqueueMenu(2, 0);

        Assert.IsFalse(_service.SetUpDungeon());

        Check(Requested, LogLevel.Debug);
        Check(PlayerCancelled, LogLevel.Debug);
        Order(Requested, PlayerCancelled);
        Absent(Initialized, PlayerIneligible, Menu, Eligibility, Confirmed, Created, GenerationFailed, Entered);
        _factory.VerifyNoOtherCalls();
        _scaling.VerifyNoOtherCalls();
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_NoSavedPlayers_LogsPlayerInitializationCancellation()
    {
        _players.Setup(d => d.GetAllPlayers()).Returns([]);
        _input.EnqueueMenu(2, 2);

        Assert.IsFalse(_service.SetUpDungeon());

        Check(Requested, LogLevel.Debug);
        Check(PlayerCancelled, LogLevel.Debug);
        Order(Requested, PlayerCancelled);
        Absent(Initialized, PlayerIneligible, ConfigurationCancelled, Created, GenerationFailed, Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_PlayerSelectionCancelled_LogsPlayerInitializationCancellation()
    {
        _input.EnqueueMenu(2, 2);
        _input.EnqueuePlayer(null);

        Assert.IsFalse(_service.SetUpDungeon());

        Check(Requested, LogLevel.Debug);
        Check(PlayerCancelled, LogLevel.Debug);
        Order(Requested, PlayerCancelled);
        Absent(Initialized, Menu, Confirmed, Created, GenerationFailed, Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_ReloadedPlayerBelowMinimum_LogsCancellationWithoutSessionCreation()
    {
        // The real PlayerHelper may reject the reloaded player before the service
        // reaches its defensive level guard. Both rejection paths are safe.
        var lowerLevelPlayer = NewPlayer(4);
        _players.Setup(d => d.GetPlayerByIdNoTracking(_player.Id)).Returns(lowerLevelPlayer);
        QueuePlayer();

        Assert.IsFalse(_service.SetUpDungeon());

        Check(Requested, LogLevel.Debug);

        if (Logs().Any(l => l.Template == PlayerIneligible))
        {
            Check(PlayerIneligible, LogLevel.Warning, ("PlayerName", lowerLevelPlayer.Name),
                ("PlayerLevel", 4), ("MinimumDungeonLevel", 5));
            Order(Requested, PlayerIneligible);
            Absent(PlayerCancelled);
        }
        else
        {
            Check(PlayerCancelled, LogLevel.Debug);
            Order(Requested, PlayerCancelled);
            Absent(PlayerIneligible);
        }

        Absent(Initialized, Menu, Eligibility, Confirmed, Created, GenerationFailed, Entered);
        _factory.VerifyNoOtherCalls();
        _scaling.VerifyNoOtherCalls();
        _input.Complete();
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

        _input.EnqueueMenu(2, 1);
        _input.EnqueueName("New Dungeon Hero");
        _input.EnqueueArchetype(0);
        _input.EnqueueMenu(2, 0);

        Assert.IsFalse(_service.SetUpDungeon());

        Check(Requested, LogLevel.Debug);
        Check(Initialized, LogLevel.Debug, ("PlayerName", "New Dungeon Hero"), ("PlayerId", 43), ("PlayerLevel", 10));
        Check(Menu, LogLevel.Trace, ("MenuChoice", 0));
        Check(ConfigurationCancelled, LogLevel.Debug, ("PlayerName", "New Dungeon Hero"));
        Order(Requested, Initialized, Menu, ConfigurationCancelled);
        Absent(PlayerCancelled, PlayerIneligible, Eligibility, Created, GenerationFailed, Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_ConfigurationMenuCancelled_LogsInitializedPlayerAndCancellation()
    {
        QueuePlayer();
        _input.EnqueueMenu(2, 0);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckInitialized();
        Check(Menu, LogLevel.Trace, ("MenuChoice", 0));
        Check(ConfigurationCancelled, LogLevel.Debug, ("PlayerName", _player.Name));

        Order(Requested, Initialized, Menu, ConfigurationCancelled);
        Absent(PlayerCancelled, Standard, Custom, Eligibility, Confirmation, Confirmed, Created, GenerationFailed, Entered);
        _input.Complete();
    }

    #endregion

    #region Standard configuration logs

    [TestMethod]
    public void SetUpDungeon_StandardOlympian_LogsFullSuccessfulConfiguration()
    {
        QueueStandard();
        Eligible([MythosType.Primordial, MythosType.Olympian, MythosType.Sunborn], [CreatureFamily.Beast]);
        Generate(DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);

        Assert.IsTrue(_service.SetUpDungeon());

        CheckInitialized();
        CheckStandardSelection(MythosType.Olympian, null, mythosCount: 3, familyCount: 1);
        CheckConfirmation(true);
        CheckConfirmed(DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        CheckCreated(DungeonSize.Small);

        Order(Requested, Initialized, Menu, Standard, Eligibility, StandardTheme, Confirmation, Confirmed, Created);
        Absent(PlayerCancelled, ConfigurationCancelled, Declined, Custom, NoThemes, GenerationFailed, Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_StandardOlympianUnavailable_LogsSelectedFallbackMythos()
    {
        var options = new[] { MythosType.Sunborn, MythosType.Primordial };
        var expected = options.OrderBy(m => m).First();

        QueueStandard();
        Eligible(options.Reverse().ToList(), [CreatureFamily.Beast]);
        Generate(DungeonSize.Small, DungeonBalance.Balanced, expected, null);

        Assert.IsTrue(_service.SetUpDungeon());

        CheckStandardSelection(expected, null, 2, 1);
        CheckConfirmed(DungeonSize.Small, DungeonBalance.Balanced, expected, null);
        CheckCreated(DungeonSize.Small);
        Order(Standard, Eligibility, StandardTheme, Confirmation, Confirmed, Created);
        Absent(NoThemes, GenerationFailed, Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_StandardFamilyFallback_LogsNullMythosAndSelectedFamily()
    {
        QueueStandard();
        Eligible([], [CreatureFamily.Beast]);
        Generate(DungeonSize.Small, DungeonBalance.Balanced, null, CreatureFamily.Beast);

        Assert.IsTrue(_service.SetUpDungeon());

        CheckStandardSelection(null, CreatureFamily.Beast, 0, 1);
        CheckConfirmed(DungeonSize.Small, DungeonBalance.Balanced, null, CreatureFamily.Beast);
        CheckCreated(DungeonSize.Small);
        Order(Standard, Eligibility, StandardTheme, Confirmation, Confirmed, Created);
        Absent(NoThemes, GenerationFailed, Entered);
        _input.Complete();
    }

    #endregion

    #region Custom configuration logs

    [DataTestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun)]
    public void SetUpDungeon_CustomMythos_LogsRequestedSizeBalanceAndTheme(DungeonSize size, DungeonBalance balance)
    {
        QueueCustom("Mythos: Sunborn", size, balance);
        Eligible([MythosType.Olympian, MythosType.Sunborn], [CreatureFamily.Beast]);
        Generate(size, balance, MythosType.Sunborn, null);

        Assert.IsTrue(_service.SetUpDungeon());

        CheckInitialized();
        CheckCustomSelection(size, balance, MythosType.Sunborn, null, 2, 1);
        CheckConfirmation(true);
        CheckConfirmed(size, balance, MythosType.Sunborn, null);
        CheckCreated(size);

        Order(Requested, Initialized, Menu, Custom, Eligibility, CustomTheme, CustomCreated, Confirmation, Confirmed, Created);
        Absent(Standard, StandardTheme, CustomCancelled, NoThemes, Declined, GenerationFailed, Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_CustomFamily_LogsNullMythosAndSelectedFamily()
    {
        QueueCustom("Creature Family: Beast", DungeonSize.Large, DungeonBalance.Overrun);
        Eligible([MythosType.Olympian], [CreatureFamily.Beast]);
        Generate(DungeonSize.Large, DungeonBalance.Overrun, null, CreatureFamily.Beast);

        Assert.IsTrue(_service.SetUpDungeon());

        CheckCustomSelection(DungeonSize.Large, DungeonBalance.Overrun, null, CreatureFamily.Beast, 1, 1);
        CheckConfirmed(DungeonSize.Large, DungeonBalance.Overrun, null, CreatureFamily.Beast);
        CheckCreated(DungeonSize.Large);
        Order(Custom, Eligibility, CustomTheme, CustomCreated, Confirmation, Confirmed, Created);
        Absent(StandardTheme, GenerationFailed, Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_DuplicateEligibilityResults_LogsRawCountsBeforeDeduplication()
    {
        QueueCustom("Mythos: Olympian", DungeonSize.Small, DungeonBalance.Balanced);
        Eligible([MythosType.Olympian, MythosType.Olympian], [CreatureFamily.Beast, CreatureFamily.Beast]);
        Generate(DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);

        Assert.IsTrue(_service.SetUpDungeon());

        Check(Eligibility, LogLevel.Trace, ("DungeonLevel", Level), ("MythosCount", 2), ("FamilyCount", 2));
        Check(CustomTheme, LogLevel.Trace, ("Mythos", MythosType.Olympian), ("CreatureFamily", null));
        CheckCreated(DungeonSize.Small);
        Order(Eligibility, CustomTheme, CustomCreated, Confirmation, Confirmed, Created);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_CustomThemeCancelled_LogsCancellationWithoutConfirmationOrCreation()
    {
        QueuePlayer();
        _input.EnqueueMenu(2, 2);
        _input.EnqueueTheme(null);
        Eligible([MythosType.Olympian], [CreatureFamily.Beast]);

        Assert.IsFalse(_service.SetUpDungeon());

        Check(Menu, LogLevel.Trace, ("MenuChoice", 2));
        Check(Custom, LogLevel.Debug, ("DungeonLevel", Level));
        Check(Eligibility, LogLevel.Trace, ("DungeonLevel", Level), ("MythosCount", 1), ("FamilyCount", 1));
        Check(CustomCancelled, LogLevel.Debug);
        Check(ConfigurationCancelled, LogLevel.Debug, ("PlayerName", _player.Name));

        Order(Requested, Initialized, Menu, Custom, Eligibility, CustomCancelled, ConfigurationCancelled);
        Absent(CustomTheme, CustomCreated, Confirmation, Confirmed, Declined, Created, NoThemes, GenerationFailed, Entered);
        _scaling.VerifyNoOtherCalls();
        _input.Complete();
    }

    #endregion

    #region Eligibility and confirmation logs

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void SetUpDungeon_NoEligibleThemes_LogsWarningBeforeConfigurationCancellation(int menuChoice)
    {
        QueuePlayer();
        _input.EnqueueMenu(2, menuChoice);
        Eligible([], []);

        Assert.IsFalse(_service.SetUpDungeon());

        Check(Menu, LogLevel.Trace, ("MenuChoice", menuChoice));
        var configuration = menuChoice == 1 ? Standard : Custom;
        Check(configuration, LogLevel.Debug, ("DungeonLevel", Level));
        Check(Eligibility, LogLevel.Trace, ("DungeonLevel", Level), ("MythosCount", 0), ("FamilyCount", 0));
        Check(NoThemes, LogLevel.Warning, ("DungeonLevel", Level));
        Check(ConfigurationCancelled, LogLevel.Debug, ("PlayerName", _player.Name));

        Order(Requested, Initialized, Menu, configuration, Eligibility, NoThemes, ConfigurationCancelled);
        Absent(StandardTheme, CustomTheme, CustomCreated, CustomCancelled, Confirmation, Confirmed, Declined, Created, GenerationFailed, Entered);
        _scaling.VerifyNoOtherCalls();
        _input.Complete();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_ConfirmationDeclined_LogsDeclineWithoutGeneration(bool custom)
    {
        Eligible([MythosType.Olympian], [CreatureFamily.Beast]);

        if (custom)
            QueueCustom("Creature Family: Beast", DungeonSize.Medium, DungeonBalance.Overrun, confirm: false);
        else
            QueueStandard(confirm: false);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckConfirmation(false);
        Check(Declined, LogLevel.Debug, ("PlayerName", _player.Name));
        Order(custom ? CustomCreated : StandardTheme, Confirmation, Declined);
        Absent(Confirmed, ConfigurationCancelled, Created, GenerationFailed, Entered);
        _scaling.VerifyNoOtherCalls();
        _input.Complete();
    }

    #endregion

    #region Generation and exception logs

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_MonsterGenerationException_LogsWarningWithOriginalExceptionAndConfiguration(bool familyTheme)
    {
        var mythos = familyTheme ? (MythosType?)null : MythosType.Olympian;
        var family = familyTheme ? (CreatureFamily?)CreatureFamily.Beast : null;

        QueueStandard();
        Eligible(familyTheme ? [] : [MythosType.Olympian], familyTheme ? [CreatureFamily.Beast] : []);
        _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
        var error = new MonsterGenerationException("No eligible boss templates.");

        _factory.Setup(f => f.CreateDungeon(Level, DungeonSize.Small, DungeonBalance.Balanced, _profile, mythos, family))
            .Throws(error);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckConfirmed(DungeonSize.Small, DungeonBalance.Balanced, mythos, family);
        CheckException(GenerationFailed, LogLevel.Warning, error,
            ("PlayerName", _player.Name), ("DungeonLevel", Level), ("Mythos", mythos), ("CreatureFamily", family));
        Order(Confirmation, Confirmed, GenerationFailed);
        Absent(Created, Declined, ConfigurationCancelled, Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_ProfileThrowsMonsterGenerationException_LogsSameRecoverableWarning()
    {
        QueueStandard();
        Eligible([MythosType.Olympian], []);
        var error = new MonsterGenerationException("Cannot calculate monster scaling.");
        _scaling.Setup(s => s.CreateProfile(_player)).Throws(error);

        Assert.IsFalse(_service.SetUpDungeon());

        CheckConfirmed(DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        CheckException(GenerationFailed, LogLevel.Warning, error,
            ("PlayerName", _player.Name), ("DungeonLevel", Level), ("Mythos", MythosType.Olympian), ("CreatureFamily", null));
        Order(Confirmed, GenerationFailed);
        Absent(Created, Entered);
        _factory.Verify(f => f.CreateDungeon(It.IsAny<int>(), It.IsAny<DungeonSize>(), It.IsAny<DungeonBalance>(),
            It.IsAny<MonsterScalingProfile>(), It.IsAny<MythosType?>(), It.IsAny<CreatureFamily?>()), Times.Never);
        _input.Complete();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SetUpDungeon_UnexpectedGenerationOrScalingFailure_DoesNotLogRecoverableWarningOrSuccess(bool failScaling)
    {
        QueueStandard();
        Eligible([MythosType.Olympian], []);
        var error = new InvalidOperationException("Unexpected failure.");

        if (failScaling)
            _scaling.Setup(s => s.CreateProfile(_player)).Throws(error);
        else
        {
            _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
            _factory.Setup(f => f.CreateDungeon(Level, DungeonSize.Small, DungeonBalance.Balanced, _profile, MythosType.Olympian, null))
                .Throws(error);
        }

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon()));

        CheckConfirmed(DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        Order(Requested, Initialized, Confirmation, Confirmed);
        Absent(GenerationFailed, Created, NoThemes, Entered);
        Assert.IsFalse(Logs().Any(l => l.Exception != null), "Unexpected exceptions are propagated, not logged by this method.");
        _input.Complete();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SetUpDungeon_EligibilityLookupFailure_DoesNotLogCompletedEligibilityOrSession(bool failMythos)
    {
        QueuePlayer();
        _input.EnqueueMenu(2, 1);

        var error = new InvalidOperationException("Eligibility lookup failed.");

        if (failMythos)
            _factory.Setup(f => f.GetEligibleDungeonMythos(Level)).Throws(error);
        else
        {
            _factory.Setup(f => f.GetEligibleDungeonMythos(Level)).Returns([MythosType.Olympian]);
            _factory.Setup(f => f.GetEligibleDungeonFamilies(Level)).Throws(error);
        }

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon()));

        Check(Standard, LogLevel.Debug, ("DungeonLevel", Level));
        Order(Requested, Initialized, Menu, Standard);
        Absent(Eligibility, NoThemes, StandardTheme, Confirmation, Confirmed, ConfigurationCancelled, GenerationFailed, Created, Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_GenerationFailureThenRetry_LogsWarningOnlyForFailedAttemptAndSuccessOnlyForRetry()
    {
        QueueStandard();
        Eligible([MythosType.Olympian], []);
        _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
        var error = new MonsterGenerationException("Missing templates.");

        _factory.SetupSequence(f => f.CreateDungeon(Level, DungeonSize.Small, DungeonBalance.Balanced, _profile, MythosType.Olympian, null))
            .Throws(error)
            .Returns(NewDungeon(DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null));

        Assert.IsFalse(_service.SetUpDungeon());
        CheckException(GenerationFailed, LogLevel.Warning, error,
            ("PlayerName", _player.Name), ("DungeonLevel", Level), ("Mythos", MythosType.Olympian), ("CreatureFamily", null));
        Absent(Created);

        QueueStandard();

        Assert.IsTrue(_service.SetUpDungeon());

        var logs = Logs();
        Assert.AreEqual(2, logs.Count(l => l.Template == Requested));
        Assert.AreEqual(2, logs.Count(l => l.Template == Confirmed));
        CheckException(GenerationFailed, LogLevel.Warning, error,
            ("PlayerName", _player.Name), ("DungeonLevel", Level), ("Mythos", MythosType.Olympian), ("CreatureFamily", null));
        CheckCreated(DungeonSize.Small);
        Order(GenerationFailed, Created);
        Absent(Entered);
        _input.Complete();
    }

    [TestMethod]
    public void SetUpDungeon_Success_DoesNotLogDungeonEntry()
    {
        QueueStandard();
        Eligible([MythosType.Olympian], []);
        Generate(DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);

        Assert.IsTrue(_service.SetUpDungeon());

        CheckCreated(DungeonSize.Small);
        Absent(Entered);
        _input.Complete();
    }

    #endregion

    #region Fixture helpers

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

    private static Dungeon NewDungeon(DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family)
    {
        var dungeon = new Dungeon(Mock.Of<IRandomProvider>());
        dungeon.SetParameters(Level, size, balance, mythos, family);

        // Intentionally use a fixed two-monster fixture so this tests the actual
        // count logged from the factory result, not population calculations.
        dungeon.Rooms = [CreateRoom("Entrance"), .. Enumerable.Range(1, (int)size).Select(i => CreateRoom($"Room {i}"))];
        dungeon.Monsters = [MonsterDefinitionRules.Create(ThreatLevel.Low), MonsterDefinitionRules.Create(ThreatLevel.Boss)];
        dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());
        return dungeon;
    }

    private void QueuePlayer()
    {
        _input.EnqueueMenu(2, 2);
        _input.EnqueuePlayer(0);
    }

    private void QueueStandard(bool confirm = true)
    {
        QueuePlayer();
        _input.EnqueueMenu(2, 1);
        _input.EnqueueMenu(1, confirm ? 1 : 0);
    }

    private void QueueCustom(string theme, DungeonSize size, DungeonBalance balance, bool confirm = true)
    {
        QueuePlayer();
        _input.EnqueueMenu(2, 2);
        _input.EnqueueTheme(theme);
        _input.EnqueueEnum("What size dungeon would you like to challenge?", size);
        _input.EnqueueEnum("How would you like your dungeon balanced?", balance);
        _input.EnqueueMenu(1, confirm ? 1 : 0);
    }

    private void Eligible(List<MythosType> mythos, List<CreatureFamily> families)
    {
        _factory.Setup(f => f.GetEligibleDungeonMythos(Level)).Returns(mythos);
        _factory.Setup(f => f.GetEligibleDungeonFamilies(Level)).Returns(families);
    }

    private void Generate(DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family)
    {
        _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
        _factory.Setup(f => f.CreateDungeon(Level, size, balance, _profile, mythos, family))
            .Returns(() => NewDungeon(size, balance, mythos, family));
    }

    #endregion

    #region Log assertions

    private sealed record LogEntry(LogLevel Level, string Template, Dictionary<string, object?> Properties, Exception? Exception);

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

    private LogEntry Find(string template)
    {
        var matching = Logs().Where(l => l.Template == template).ToList();
        Assert.AreEqual(1, matching.Count, $"Expected exactly one log with template: {template}");
        return matching.Single();
    }

    private void Check(string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        CheckLog(template, level, null, properties);
    }

    private void CheckException(string template, LogLevel level, Exception exception, params (string Key, object? Value)[] properties)
    {
        CheckLog(template, level, exception, properties);
    }

    private void CheckLog(string template, LogLevel level, Exception? exception, (string Key, object? Value)[] properties)
    {
        var log = Find(template);
        Assert.AreEqual(level, log.Level, template);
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

    private void CheckInitialized()
    {
        Check(Requested, LogLevel.Debug);
        Check(Initialized, LogLevel.Debug, ("PlayerName", _player.Name), ("PlayerId", _player.Id), ("PlayerLevel", _player.Level));
    }

    private void CheckStandardSelection(MythosType? mythos, CreatureFamily? family, int mythosCount, int familyCount)
    {
        Check(Menu, LogLevel.Trace, ("MenuChoice", 1));
        Check(Standard, LogLevel.Debug, ("DungeonLevel", Level));
        Check(Eligibility, LogLevel.Trace, ("DungeonLevel", Level), ("MythosCount", mythosCount), ("FamilyCount", familyCount));
        Check(StandardTheme, LogLevel.Trace, ("Mythos", mythos), ("CreatureFamily", family));
    }

    private void CheckCustomSelection(DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family, int mythosCount, int familyCount)
    {
        Check(Menu, LogLevel.Trace, ("MenuChoice", 2));
        Check(Custom, LogLevel.Debug, ("DungeonLevel", Level));
        Check(Eligibility, LogLevel.Trace, ("DungeonLevel", Level), ("MythosCount", mythosCount), ("FamilyCount", familyCount));
        Check(CustomTheme, LogLevel.Trace, ("Mythos", mythos), ("CreatureFamily", family));
        Check(CustomCreated, LogLevel.Debug, ("DungeonLevel", Level), ("DungeonSize", size), ("DungeonBalance", balance),
            ("Mythos", mythos), ("CreatureFamily", family));
    }

    private void CheckConfirmation(bool confirmed) => Check(Confirmation, LogLevel.Trace, ("Confirmed", confirmed));

    private void CheckConfirmed(DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family)
    {
        Check(Confirmed, LogLevel.Debug, ("PlayerName", _player.Name), ("DungeonLevel", Level), ("DungeonSize", size),
            ("DungeonBalance", balance), ("Mythos", mythos), ("CreatureFamily", family));
    }

    private void CheckCreated(DungeonSize size)
    {
        Check(Created, LogLevel.Information, ("PlayerName", _player.Name), ("PlayerId", _player.Id),
            ("DungeonLevel", Level), ("RoomCount", (int)size + 1), ("MonsterCount", 2));
    }

    #endregion

    #region Scripted input

    // A generic implementation can select the real private DungeonTheme using
    // its display delegate, without reflection or changing production visibility.
    private sealed class ScriptedInput : IInputManager
    {
        private readonly Queue<(string Operation, object? Answer)> _steps = new();

        public void EnqueueMenu(int max, int choice) => _steps.Enqueue(($"Menu:{max}:True", choice));
        public void EnqueuePlayer(int? index) => _steps.Enqueue(("Player", index));
        public void EnqueueName(string? name) => _steps.Enqueue(("Name", name));
        public void EnqueueArchetype(int? index) => _steps.Enqueue(("Archetype", index));
        public void EnqueueTheme(string? label) => _steps.Enqueue(("Theme", label));
        public void EnqueueEnum<T>(string prompt, T value) where T : Enum => _steps.Enqueue(($"Enum:{typeof(T).Name}:{prompt}", value));

        public void Complete() => Assert.AreEqual(0, _steps.Count, "Expected input was not consumed.");

        private object? Take(string operation)
        {
            Assert.IsTrue(_steps.Count > 0, $"Unexpected input: {operation}");
            var step = _steps.Dequeue();
            Assert.AreEqual(step.Operation, operation, "Unexpected input order.");
            return step.Answer;
        }

        public int ReadMenuChoice(int maxValue, bool allowBack = false) => (int)Take($"Menu:{maxValue}:{allowBack}")!;
        public T GetEnumChoice<T>(string prompt) where T : Enum => (T)Take($"Enum:{typeof(T).Name}:{prompt}")!;

        public T? Selector<T>(List<T> items, Func<T, string> displayTextSelector, string prompt, Func<T, ConsoleColor>? colorSelector = null)
        {
            if (typeof(T) == typeof(Player) || typeof(T) == typeof(Archetype))
            {
                var index = (int?)Take(typeof(T).Name);
                return index.HasValue ? items[index.Value] : default;
            }

            Assert.AreEqual("Select the dungeon theme", prompt);
            var label = (string?)Take("Theme");
            if (label == null)
                return default;

            return items.Single(item => displayTextSelector(item) == label);
        }

        public ConsoleKeyInfo ReadKey() => throw Unexpected(nameof(ReadKey));
        public string ReadString(string prompt, string[]? validation = null) => throw Unexpected(nameof(ReadString));
        public string? ReadOptionalString(string prompt, string[]? validation = null) => (string?)Take("Name");
        public int ReadBoundedInt(string prompt, int min, int max = int.MaxValue) => throw Unexpected(nameof(ReadBoundedInt));
        public decimal ReadBoundedDecimal(string prompt, decimal min, decimal max = decimal.MaxValue) => throw Unexpected(nameof(ReadBoundedDecimal));
        public int? ReadSelection(string prompt, int count) => throw Unexpected(nameof(ReadSelection));
        public T? GetOptionalEnumChoice<T>(string prompt) where T : struct, Enum => throw Unexpected(nameof(GetOptionalEnumChoice));
        public T? Viewer<T>(List<T> items, Func<T, string> displayTextSelector, string prompt, Func<T, ConsoleColor>? colorSelector = null)
            => throw Unexpected(nameof(Viewer));
        public Item? SelectItem(string prompt, List<Item> items, string? purpose = null) => throw Unexpected(nameof(SelectItem));
        public bool LoopAgain(string action) => throw Unexpected(nameof(LoopAgain));
        public bool ConfirmAction(string action) => throw Unexpected(nameof(ConfirmAction));
        public int DisplayEditMenu(List<string> properties) => throw Unexpected(nameof(DisplayEditMenu));
        private static AssertFailedException Unexpected(string operation) => new($"Unexpected input operation: {operation}");
    }

    #endregion
}
