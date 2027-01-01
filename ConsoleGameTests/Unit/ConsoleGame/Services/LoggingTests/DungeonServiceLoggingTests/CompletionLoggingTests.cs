using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Rules;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests.DungeonServiceLoggingTests;

[TestClass]
public class CompletionLoggingTests
{
    private const int Level = 10;
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string ExitLabel = "Exit Dungeon";
    private const string Cleared = "You have cleared the dungeon of monsters. Congratulations!";
    private const string Success = "\nYou have successfully completed the dungeon!";
    private const string Saved = "Your character progress has been saved.";
    private readonly MonsterScalingProfile _profile = new(20M, 60);

    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _players = null!;
    private Mock<IArchetypeDao> _archetypes = null!;
    private Mock<IMonsterScalingProfileService> _scaling = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<IRoomNavigationService> _navigation = null!;
    private Mock<IRoomNavigationHelper> _helper = null!;
    private Mock<ILogger<DungeonService>> _logger = null!;
    private Mock<ILootHelper> _lootHelper = null!;
    private Mock<ILogger<PlayerHelper>> _playerLogger = null!;
    private DungeonService _service = null!;
    private Player _player = null!;
    private Dungeon _dungeon = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Room _east = null!;
    private DungeonSession? _observedSession;
    private readonly Queue<string> _actions = new();

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();

        var io = new Mock<IIoManager>(MockBehavior.Strict);
        io.SetupGet(i => i.InputManager).Returns(_input.Object);
        io.SetupGet(i => i.OutputManager).Returns(_output.Object);

        _players = new Mock<IPlayerDao>(MockBehavior.Strict);
        _archetypes = new Mock<IArchetypeDao>(MockBehavior.Strict);
        _scaling = new Mock<IMonsterScalingProfileService>(MockBehavior.Strict);
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        _configuration = new Mock<IDungeonConfigurationHelper>(MockBehavior.Strict);
        _navigation = new Mock<IRoomNavigationService>(MockBehavior.Strict);
        _helper = new Mock<IRoomNavigationHelper>(MockBehavior.Strict);
        _lootHelper = new Mock<ILootHelper>(MockBehavior.Strict);

        _logger = new Mock<ILogger<DungeonService>>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        _playerLogger = new Mock<ILogger<PlayerHelper>>();
        _playerLogger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        var playerHelper = new PlayerHelper(
            _input.Object, _output.Object, _players.Object,
            _archetypes.Object, _playerLogger.Object);

        _service = new DungeonService(
            io.Object,
            playerHelper,
            _scaling.Object,
            _factory.Object,
            _configuration.Object,
            _navigation.Object,
            _helper.Object,
            new Mock<IMerchantHelper>(MockBehavior.Strict).Object,
            new Mock<ICraftingHelper>(MockBehavior.Strict).Object,
            new Mock<IEquipmentHelper>(MockBehavior.Strict).Object,
            new Mock<ICombatHelper>(MockBehavior.Strict).Object,
            _lootHelper.Object,
            _logger.Object);

        _observedSession = null;

        _helper.Setup(h => h.DisplayEntrance(It.IsAny<string>()));
        _helper.Setup(h => h.DisplayCurrentRoom(It.IsAny<Room>()));
    }

    private void StartSession(bool familyTheme = false, int level = Level, int playerId = 42)
    {
        var definition = CreateArchetype("Dungeon Warrior", ArchetypeType.Martial, 30);
        definition.Id = 7;
        definition.IsCore = true;

        _player = new Player
        {
            Id = playerId,
            Name = $"Dungeon Hero {playerId}",
            ArchetypeId = definition.Id,
            Archetype = definition.CreateRuntimeArchetype(1)
        };

        _player.Initialize();
        while (_player.Level < level)
            _player.LevelUp();
        _player.Inventory.Id = 34;

        _entrance = new Room("Entrance", "The dungeon entrance.");
        _north = new Room("North Room", "A room to the north.");
        _east = new Room("East Room", "A room east of the north room.");
        _entrance.North = _north;
        _north.South = _entrance;
        _north.East = _east;
        _east.West = _north;

        var configuration = new DungeonConfiguration(level, familyTheme ? null : MythosType.Olympian,
            familyTheme ? CreatureFamily.Beast : null, DungeonSize.Small, DungeonBalance.Balanced);

        _dungeon = new Dungeon(Mock.Of<IRandomProvider>());
        _dungeon.SetParameters(configuration.Level, configuration.Size, configuration.Balance,
            configuration.Mythos, configuration.Family);
        _dungeon.Rooms = [_entrance, _north, _east];
        _dungeon.Monsters = [];
        _dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());

        _players.Setup(d => d.GetAllPlayers()).Returns([_player]);
        _players.Setup(d => d.GetPlayerByIdNoTracking(_player.Id)).Returns(_player);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns(_player);
        _configuration.Setup(c => c.EstablishDungeonConfiguration(_player)).Returns(configuration);
        _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Returns(true);
        _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
        _factory.Setup(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            _profile, It.IsAny<ArchetypeType>(), configuration.Mythos, configuration.Family)).Returns(_dungeon);

        _lootHelper.Invocations.Clear();

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                Assert.AreSame(_player, session.Player);
                Assert.AreSame(_dungeon, session.Dungeon);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.IsTrue(session.IsDungeonCleared);
                Assert.AreSame(_entrance, session.Player.CurrentRoom);

                NoSaveLogs();

                Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));

                _observedSession = session;
            });

        Assert.IsTrue(_service.SetUpDungeon());
        Assert.AreSame(_entrance, _player.CurrentRoom);

        // Isolate exploration from setup invocations, including its console output.
        _input.Reset();
        _output.Invocations.Clear();
        _players.Invocations.Clear();
        _archetypes.Invocations.Clear();
        _factory.Invocations.Clear();
        _configuration.Invocations.Clear();
        _scaling.Invocations.Clear();
        _logger.Invocations.Clear();
        _playerLogger.Invocations.Clear();
        _helper.Invocations.Clear();
        _navigation.Invocations.Clear();
        _observedSession = null;
        _actions.Clear();
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) => ResolveMenu(count));
        _players.Setup(p => p.SavePlayerState(_player));
    }

    private int ResolveMenu(int count)
    {
        var lines = _output.Invocations
            .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
            .Select(i => i.Arguments[0]).OfType<string>().ToArray();
        var start = Array.FindLastIndex(lines, line => line == NavigationMenu);
        Assert.IsTrue(start >= 0, "No room menu displayed.");
        var options = lines.Skip(start + 1).ToArray();
        Assert.IsTrue(_actions.Count > 0, "Unexpected room menu after terminal action.");
        var action = _actions.Dequeue();
        if (action == "0. Return to Main Menu")
        {
            CollectionAssert.Contains(options, action);
            return 0;
        }

        var matches = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {action}")).ToArray();
        Assert.AreEqual(1, matches.Length, $"Expected one menu option for {action}.");
        return matches.Single();
    }

    private void Queue(params string[] actions)
    {
        foreach (var action in actions)
            _actions.Enqueue(action);
    }

    private void AddMonster(bool alive = true)
    {
        var monster = MonsterDefinitionRules.Create(ThreatLevel.Low);
        monster.CurrentHealth = alive ? 50 : 0;
        monster.IngredientsLooted = !alive;
        monster.TreasureLooted = !alive;
        monster.Room = _north;
        _north.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);
    }

    private void Enter()
    {
        _service.EnterDungeon();
        Assert.AreEqual(0, _actions.Count, "Not all scripted actions were consumed.");
    }

    private void VerifySavedOnce(int expectedRewardCollections = 1)
    {
        _lootHelper.Verify(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()),
            Times.Exactly(expectedRewardCollections));

        _lootHelper.VerifyNoOtherCalls();

        _players.Verify(p => p.SavePlayerState(_player), Times.Once());
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    private void VerifyNotSaved(int expectedRewardCollections = 0)
    {
        _lootHelper.Verify(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()),
            Times.Exactly(expectedRewardCollections));

        _lootHelper.VerifyNoOtherCalls();

        _players.Verify(p => p.SavePlayerState(It.IsAny<Player>()), Times.Never());
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    private void VerifyNoSuccessFeedback()
    {
        _output.Verify(o => o.WriteLine(Success, ConsoleColor.Green), Times.Never());
        _output.Verify(o => o.WriteLine(Saved, ConsoleColor.Cyan), Times.Never());
    }

    private const string Entered = "Entering initialized dungeon session.";

    private const string Ended =
        "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Session status: {SessionStatus}, Dungeon: {DungeonLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";

    private const string SavingCompletion = "Saving completed dungeon for player {PlayerName}.";
    private const string SavedCompletion = "Saved completed dungeon for player {PlayerName}.";

    private const string SavingPlayer =
        "Saving player state for {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}, Gold: {CurrentGold}, Inventory items: {ItemCount}";

    private const string SavedPlayer = "Successfully saved player state for {PlayerName}. Player ID: {PlayerId}";
    private const string Skipped = "Skipping dungeon save: Session status {SessionStatus} is not completed.";

    private const string DungeonCleared =
        "Player {PlayerName} cleared dungeon {DungeonLevel} of all monsters. Player ID: {PlayerId}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";

    private sealed record Entry(
        LogLevel LogLevel,
        string Template,
        Dictionary<string, object?> State,
        Exception? Exception);

    private static List<Entry> Logs<T>(Mock<ILogger<T>> logger)
        => logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log)).Select(i =>
        {
            var state = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key,
                p => p.Value);
            return new Entry((LogLevel)i.Arguments[0], (string)state["{OriginalFormat}"]!, state,
                i.Arguments[3] as Exception);
        }).ToList();

    private static void Check(List<Entry> logs, string template, LogLevel level,
        params (string Key, object? Value)[] expected)
    {
        var matches = logs.Where(l => l.Template == template).ToArray();
        Assert.AreEqual(1, matches.Length, template);
        var entry = matches.Single();
        Assert.AreEqual(level, entry.LogLevel);
        Assert.IsNull(entry.Exception);
        foreach (var (key, value) in expected)
        {
            Assert.IsTrue(entry.State.ContainsKey(key), key);
            Assert.AreEqual(value, entry.State[key], key);
        }
    }

    private void CheckEnd(ExplorationStatus status)
        => Check(Logs(_logger), Ended, LogLevel.Information, ("PlayerName", _player.Name), ("PlayerId", _player.Id),
            ("SessionStatus", status), ("DungeonLevel", _dungeon.Level), ("PlayerLevel", _player.Level),
            ("CurrentHealth", _player.CurrentHealth));

    private void NoSaveLogs()
    {
        Assert.IsFalse(Logs(_playerLogger).Any(l => l.Template == SavingCompletion || l.Template == SavedCompletion ||
                                                    l.Template == SavingPlayer || l.Template == SavedPlayer));
    }

    [TestMethod]
    public void EnterDungeon_Completion_LogsEntrySaveAndCompletedStatusWithUpdatedLevel()
    {
        StartSession();
        Queue(ExitLabel);

        Enter();

        Check(Logs(_logger), Entered, LogLevel.Information);
        CheckEnd(ExplorationStatus.Completed);
        Assert.AreEqual(Level + 1, _player.Level);
        Check(Logs(_playerLogger), SavingCompletion, LogLevel.Debug, ("PlayerName", _player.Name));
        Check(Logs(_playerLogger), SavingPlayer, LogLevel.Debug, ("PlayerName", _player.Name),
            ("PlayerId", _player.Id), ("PlayerLevel", Level + 1), ("CurrentGold", _player.Inventory.Gold),
            ("ItemCount", _player.Inventory.Items.Count));
        Check(Logs(_playerLogger), SavedPlayer, LogLevel.Debug, ("PlayerName", _player.Name), ("PlayerId", _player.Id));
        Check(Logs(_playerLogger), SavedCompletion, LogLevel.Information, ("PlayerName", _player.Name));
        Assert.IsFalse(Logs(_playerLogger).Any(l => l.Template == Skipped));
        CollectionAssert.AreEqual(new[] { Entered, Ended },
            Logs(_logger).Where(l => l.Template == Entered || l.Template == Ended).Select(l => l.Template).ToArray());
        CollectionAssert.AreEqual(new[] { SavingCompletion, SavingPlayer, SavedPlayer, SavedCompletion },
            Logs(_playerLogger)
                .Where(l => l.Template == SavingCompletion || l.Template == SavingPlayer || l.Template == SavedPlayer ||
                            l.Template == SavedCompletion).Select(l => l.Template).ToArray());
        VerifySavedOnce();
    }

    [TestMethod]
    public void EnterDungeon_SavingCompletion_SessionTerminationAndSuccessFeedbackOccurAfterSave()
    {
        StartSession();
        Queue(ExitLabel);

        _players.Setup(p => p.SavePlayerState(_player)).Callback<Player>(_ =>
        {
            Check(Logs(_logger), Entered, LogLevel.Information);
            Check(Logs(_playerLogger), SavingCompletion, LogLevel.Debug);
            Check(Logs(_playerLogger), SavingPlayer, LogLevel.Debug, ("PlayerLevel", Level + 1));
            Assert.IsFalse(Logs(_playerLogger).Any(l => l.Template == SavedPlayer || l.Template == SavedCompletion));
            Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));
            VerifyNoSuccessFeedback();
        });

        _output.Setup(o => o.WriteLine(Success, ConsoleColor.Green)).Callback(() =>
        {
            Check(Logs(_playerLogger), SavedCompletion, LogLevel.Information);
            CheckEnd(ExplorationStatus.Completed);
            _players.Verify(p => p.SavePlayerState(_player), Times.Once());
        });

        Enter();

        CheckEnd(ExplorationStatus.Completed);
        _output.Verify(o => o.WriteLine(Success, ConsoleColor.Green), Times.Once());
        VerifySavedOnce();
    }

    [TestMethod]
    public void EnterDungeon_ClearedButQuit_LogsQuitWithoutCompletionSave()
    {
        StartSession();
        Queue("0. Return to Main Menu");

        Enter();

        Check(Logs(_logger), Entered, LogLevel.Information);
        CheckEnd(ExplorationStatus.Quit);
        Assert.AreEqual(Level, _player.Level);
        NoSaveLogs();
        VerifyNotSaved();
    }

    [TestMethod]
    public void EnterDungeon_DeadPlayerInClearedDungeon_LogsDeathNotCompletion()
    {
        StartSession();
        _player.CurrentHealth = 0;
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

        Enter();

        CheckEnd(ExplorationStatus.PlayerDead);
        NoSaveLogs();
        VerifyNotSaved();
        _output.Verify(o => o.WriteLine(Cleared, ConsoleColor.Green), Times.Never());
    }

    [TestMethod]
    public void CompleteDungeon_InvalidCompletion_DoesNotLogSaveOrSessionEnd()
    {
        StartSession();
        AddMonster();

        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));
        NoSaveLogs();
        VerifyNotSaved();
    }

    [TestMethod]
    public void CompleteDungeon_DuplicateCompletion_OnlyOneSaveAndTerminationLog()
    {
        StartSession();
        _service.CompleteDungeon();

        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        CheckEnd(ExplorationStatus.Completed);
        Check(Logs(_playerLogger), SavedCompletion, LogLevel.Information);
        Assert.AreEqual(Level + 1, _player.Level);
        VerifySavedOnce();
    }

    [TestMethod]
    public void EnterDungeon_PersistenceFailure_LogsAttemptButNeverSuccessfulSaveOrTermination()
    {
        StartSession();
        Queue(ExitLabel);
        var error = new InvalidOperationException("Completion persistence failed.");
        _players.Setup(p => p.SavePlayerState(_player)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        Check(Logs(_logger), Entered, LogLevel.Information);
        Check(Logs(_playerLogger), SavingCompletion, LogLevel.Debug);
        Check(Logs(_playerLogger), SavingPlayer, LogLevel.Debug, ("PlayerLevel", Level + 1));
        Assert.IsFalse(Logs(_playerLogger).Any(l => l.Template == SavedPlayer || l.Template == SavedCompletion));
        Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));
        VerifyNoSuccessFeedback();
        VerifySavedOnce();
    }

    [TestMethod]
    public void EnterDungeon_CollectRemainingRewards_EntryAndClearanceLoggedBeforeCollection()
    {
        StartSession();
        Queue(ExitLabel);

        var collectionObserved = false;

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                Check(Logs(_logger), Entered, LogLevel.Information);

                Check(Logs(_logger), DungeonCleared, LogLevel.Information,
                    ("PlayerName", _player.Name),
                    ("DungeonLevel", _dungeon.Level),
                    ("PlayerId", _player.Id),
                    ("PlayerLevel", Level),
                    ("CurrentHealth", _player.CurrentHealth));

                NoSaveLogs();

                Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));

                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(Level, session.Player.Level);

                _observedSession = session;
                collectionObserved = true;
            });

        Enter();

        Assert.IsTrue(collectionObserved);

        Check(Logs(_playerLogger), SavingCompletion, LogLevel.Debug);
        Check(Logs(_playerLogger), SavedCompletion, LogLevel.Information);

        CheckEnd(ExplorationStatus.Completed);

        CollectionAssert.AreEqual(
            new[] { Entered, DungeonCleared, Ended },
            Logs(_logger).Select(l => l.Template).ToArray());

        VerifySavedOnce();
    }

    [TestMethod]
    public void CompleteDungeon_RemainingRewardsCollected_SavingLogIncludesUpdatedGold()
    {
        StartSession();

        var originalGold = _player.Inventory.Gold;
        const decimal reward = 150M;

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                Assert.AreEqual(Level, session.Player.Level);

                NoSaveLogs();

                session.Player.Inventory.Gold += reward;
                _observedSession = session;
            });

        _players.Setup(p => p.SavePlayerState(_player)).Callback<Player>(player =>
        {
            Assert.IsTrue(player.Inventory.Gold > originalGold + reward);

            Check(Logs(_playerLogger), SavingPlayer, LogLevel.Debug,
                ("PlayerName", player.Name),
                ("PlayerId", player.Id),
                ("PlayerLevel", Level + 1),
                ("CurrentGold", player.Inventory.Gold),
                ("ItemCount", player.Inventory.Items.Count));

            Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);
            Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));
        });

        _service.CompleteDungeon();

        Check(Logs(_playerLogger), SavedCompletion, LogLevel.Information);
        CheckEnd(ExplorationStatus.Completed);

        VerifySavedOnce();
    }

    [TestMethod]
    public void CompleteDungeon_RemainingRewardCollectionFails_DoesNotLogSaveOrTermination()
    {
        StartSession();

        var error = new InvalidOperationException("Remaining reward collection failed.");

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                _observedSession = session;
                throw error;
            });

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon()));

        Assert.AreEqual(ExplorationStatus.Running, _observedSession!.Status);
        Assert.AreEqual(Level, _player.Level);

        NoSaveLogs();

        Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));

        // Direct completion does not generate an entry or clearance log.
        Assert.AreEqual(0, Logs(_logger).Count);
        Assert.AreEqual(0, Logs(_playerLogger).Count);

        VerifyNotSaved(expectedRewardCollections: 1);
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void EnterDungeon_RemainingRewardCollectionFails_LogsEntryAndClearanceButNoTermination()
    {
        StartSession();
        Queue(ExitLabel);

        var error = new InvalidOperationException("Remaining reward collection failed.");

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                _observedSession = session;
                throw error;
            });

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        Check(Logs(_logger), Entered, LogLevel.Information);

        Check(Logs(_logger), DungeonCleared, LogLevel.Information,
            ("PlayerName", _player.Name),
            ("DungeonLevel", _dungeon.Level),
            ("PlayerId", _player.Id),
            ("PlayerLevel", Level),
            ("CurrentHealth", _player.CurrentHealth));

        CollectionAssert.AreEqual(
            new[] { Entered, DungeonCleared },
            Logs(_logger).Select(l => l.Template).ToArray());

        Assert.AreEqual(ExplorationStatus.Running, _observedSession!.Status);
        Assert.AreEqual(Level, _player.Level);

        NoSaveLogs();

        VerifyNotSaved(expectedRewardCollections: 1);
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void CompleteDungeon_RewardCollectionFailureThenRetry_LogsOnlySuccessfulCompletion()
    {
        StartSession();

        var attempts = 0;
        var error = new InvalidOperationException("Temporary reward collection failure.");

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                attempts++;

                _observedSession = session;

                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(Level, session.Player.Level);

                NoSaveLogs();

                Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));

                if (attempts == 1)
                    throw error;
            });

        // First attempt fails.
        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon()));

        NoSaveLogs();

        Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));

        VerifyNotSaved(expectedRewardCollections: 1);
        VerifyNoSuccessFeedback();

        // Second attempt succeeds.
        _service.CompleteDungeon();

        Assert.AreEqual(2, attempts);
        Assert.AreEqual(Level + 1, _player.Level);
        Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);

        Check(Logs(_playerLogger), SavingCompletion, LogLevel.Debug);
        Check(Logs(_playerLogger), SavingPlayer, LogLevel.Debug);
        Check(Logs(_playerLogger), SavedPlayer, LogLevel.Debug);
        Check(Logs(_playerLogger), SavedCompletion, LogLevel.Information);

        CheckEnd(ExplorationStatus.Completed);

        CollectionAssert.AreEqual(
            new[] { SavingCompletion, SavingPlayer, SavedPlayer, SavedCompletion },
            Logs(_playerLogger).Select(l => l.Template).ToArray());

        CollectionAssert.AreEqual(
            new[] { Ended },
            Logs(_logger).Select(l => l.Template).ToArray());

        VerifySavedOnce(expectedRewardCollections: 2);
    }

    [TestMethod]
    public void CompleteDungeon_PersistenceFailsAfterRewardCollection_LogsSaveAttemptWithoutSuccess()
    {
        StartSession();

        var rewardsCollected = false;
        var error = new InvalidOperationException("Database save failed.");

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                NoSaveLogs();

                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(Level, session.Player.Level);

                rewardsCollected = true;
                _observedSession = session;
            });

        _players.Setup(p => p.SavePlayerState(_player)).Callback<Player>(player =>
        {
            Assert.IsTrue(rewardsCollected);
            Assert.AreEqual(Level + 1, player.Level);
            Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);

            Check(Logs(_playerLogger), SavingCompletion, LogLevel.Debug);
            Check(Logs(_playerLogger), SavingPlayer, LogLevel.Debug);

            throw error;
        });

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon()));

        Assert.IsTrue(rewardsCollected);

        CollectionAssert.AreEqual(
            new[] { SavingCompletion, SavingPlayer },
            Logs(_playerLogger).Select(l => l.Template).ToArray());

        Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));

        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        VerifySavedOnce();
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    public void CompleteDungeon_RemainingEquipmentCollected_SavingLogIncludesUpdatedItemCount(TestItemType type)
    {
        StartSession();

        var inventory = _player.Inventory;
        inventory.Capacity = 1000M;

        var originalItemCount = inventory.Items.Count;

        var reward = CreateItem("Dungeon Boss Reward", Level + 1, 30, type);
        reward.Weight = 1M;
        reward.IsCore = false;

        var rewardsCollected = false;
        var saveObserved = false;

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                Assert.AreSame(_player, session.Player);
                Assert.AreSame(_dungeon, session.Dungeon);
                Assert.AreSame(inventory, session.Player.Inventory);

                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(Level, session.Player.Level);

                NoSaveLogs();

                Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));

                session.Player.Inventory.AddItem(reward);

                Assert.AreEqual(originalItemCount + 1, inventory.Items.Count);

                rewardsCollected = true;
                _observedSession = session;
            });

        _players.Setup(p => p.SavePlayerState(_player)).Callback<Player>(player =>
        {
            Assert.IsTrue(rewardsCollected);
            Assert.AreSame(inventory, player.Inventory);
            Assert.AreEqual(Level + 1, player.Level);

            Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);

            Assert.AreEqual(originalItemCount + 1, player.Inventory.Items.Count);

            Assert.IsTrue(player.Inventory.Items.Any(item => ReferenceEquals(item, reward)));

            Check(Logs(_playerLogger), SavingCompletion, LogLevel.Debug,
                ("PlayerName", player.Name));

            Check(Logs(_playerLogger), SavingPlayer, LogLevel.Debug,
                ("PlayerName", player.Name),
                ("PlayerId", player.Id),
                ("PlayerLevel", Level + 1),
                ("CurrentGold", player.Inventory.Gold),
                ("ItemCount", originalItemCount + 1));

            Assert.IsFalse(Logs(_playerLogger).Any(l =>
                l.Template == SavedPlayer || l.Template == SavedCompletion));

            Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));

            VerifyNoSuccessFeedback();

            saveObserved = true;
        });

        _service.CompleteDungeon();

        Assert.IsTrue(rewardsCollected);
        Assert.IsTrue(saveObserved);

        Assert.AreEqual(originalItemCount + 1, inventory.Items.Count);
        Assert.AreEqual(Level + 1, _player.Level);

        Check(Logs(_playerLogger), SavedPlayer, LogLevel.Debug,
            ("PlayerName", _player.Name),
            ("PlayerId", _player.Id));

        Check(Logs(_playerLogger), SavedCompletion, LogLevel.Information,
            ("PlayerName", _player.Name));

        CheckEnd(ExplorationStatus.Completed);

        CollectionAssert.AreEqual(
            new[] { SavingCompletion, SavingPlayer, SavedPlayer, SavedCompletion },
            Logs(_playerLogger).Select(l => l.Template).ToArray());

        CollectionAssert.AreEqual(
            new[] { Ended },
            Logs(_logger).Select(l => l.Template).ToArray());

        VerifySavedOnce();
    }
}