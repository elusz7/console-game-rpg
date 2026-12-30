using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests.DungeonServiceLoggingTests;

[TestClass]
public class CompletionLoggingTests
{
    private const int Level = 10;
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string ExitLabel = "Exit Dungeon";
    private const string Cleared = "You have cleared the dungeon of monsters. Congratulations!";
    private const string ReturnToEntrance = "Return to the entrance when you are ready to exit the dungeon.";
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
    private Mock<ILogger<PlayerHelper>> _playerLogger = null!;
    private DungeonService _service = null!;
    private Player _player = null!;
    private Dungeon _dungeon = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Room _east = null!;
    private DungeonSession? _observedSession;
    private readonly List<Room> _displayedRooms = [];
    private readonly Queue<string> _actions = new();
    private readonly List<string[]> _roomMenus = [];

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
        _logger = new Mock<ILogger<DungeonService>>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        _playerLogger = new Mock<ILogger<PlayerHelper>>();
        _playerLogger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var playerHelper = new PlayerHelper(_input.Object, _output.Object, _players.Object, _archetypes.Object, _playerLogger.Object);
        var recipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        var merchant = new MerchantHelper(_input.Object, _output.Object, Mock.Of<IRandomProvider>(), recipes.Object, NullLogger<MerchantHelper>.Instance);
        var recipeMenu = new RecipeMenu(recipes.Object, _input.Object, _output.Object);
        var crafting = new CraftingHelper(_output.Object, _input.Object, recipes.Object, new Mock<ICraftingService>(MockBehavior.Strict).Object, recipeMenu);
        var equipment = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);
        var consumableHelper = new CombatConsumableHelper(
    _input.Object, _output.Object, NullLogger<CombatConsumableHelper>.Instance);

var combatItemHelper = new CombatItemHelper(equipment, consumableHelper);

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
        _service = new DungeonService(io.Object, playerHelper, _scaling.Object, _factory.Object,
            _configuration.Object, _navigation.Object, _helper.Object, merchant, crafting, equipment, combat, _logger.Object);

        _displayedRooms.Clear();
        _observedSession = null;

        _helper.Setup(h => h.DisplayCurrentRoom(It.IsAny<Room>()))
            .Callback<Room>(room => _displayedRooms.Add(room));
        _helper.Setup(h => h.DisplayEntrance(It.IsAny<string>()));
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
            _profile, configuration.Mythos, configuration.Family)).Returns(_dungeon);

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
        _displayedRooms.Clear();
        _observedSession = null;
        _actions.Clear();
        _roomMenus.Clear();
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) => ResolveMenu(count));
        _players.Setup(p => p.SavePlayerState(_player));
    }

    private int ResolveMenu(int count)
    {
        var lines = _output.Invocations.Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
            .Select(i => i.Arguments[0]).OfType<string>().ToArray();
        var start = Array.FindLastIndex(lines, line => line == NavigationMenu);
        Assert.IsTrue(start >= 0, "No room menu displayed.");
        var options = lines.Skip(start + 1).ToArray();
        _roomMenus.Add(options);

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

    private static bool OffersExit(string[] menu)
        => menu.Any(line => line.EndsWith(". Exit Dungeon", StringComparison.Ordinal));

    private Monster AddMonster(bool alive = true)
    {
        var monster = MonsterDefinitionRules.Create(ThreatLevel.Low);
        monster.CurrentHealth = alive ? 50 : 0;
        monster.IngredientsLooted = !alive;
        monster.TreasureLooted = !alive;
        monster.Room = _north;
        _north.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);
        return monster;
    }

    private void ArrangeMoves(params string[] directions)
    {
        var queue = new Queue<string>(directions);
        _helper.Setup(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()))
            .Returns((IPlayer player, Func<string, bool> changeRoom) =>
            {
                Assert.AreSame(_player, player);
                Assert.IsTrue(queue.Count > 0);
                return changeRoom(queue.Dequeue());
            });

        _navigation.Setup(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), It.IsAny<string>()))
            .Returns((DungeonSession session, string direction) =>
            {
                Assert.AreSame(_player, session.Player);
                Assert.AreSame(_dungeon, session.Dungeon);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                _observedSession = session;
                session.Player.CurrentRoom = session.Player.CurrentRoom!.GetConnections()[direction];
                return true;
            });
    }

    private void Enter()
    {
        _service.EnterDungeon();
        Assert.AreEqual(0, _actions.Count, "Not all scripted actions were consumed.");
    }

    private void VerifySavedOnce()
    {
        _players.Verify(p => p.SavePlayerState(_player), Times.Once());
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    private void VerifyNotSaved()
    {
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
    private const string Ended = "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Session status: {SessionStatus}, Dungeon: {DungeonLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";
    private const string SavingCompletion = "Saving completed dungeon for player {PlayerName}.";
    private const string SavedCompletion = "Saved completed dungeon for player {PlayerName}.";
    private const string SavingPlayer = "Saving player state for {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}, Gold: {CurrentGold}, Inventory items: {ItemCount}";
    private const string SavedPlayer = "Successfully saved player state for {PlayerName}. Player ID: {PlayerId}";
    private const string Skipped = "Skipping dungeon save: Session status {SessionStatus} is not completed.";

    private sealed record Entry(LogLevel Level, string Template, Dictionary<string, object?> State, Exception? Exception);

    private static List<Entry> Logs<T>(Mock<ILogger<T>> logger)
        => logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log)).Select(i =>
        {
            var state = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value);
            return new Entry((LogLevel)i.Arguments[0], (string)state["{OriginalFormat}"]!, state, i.Arguments[3] as Exception);
        }).ToList();

    private static void Check(List<Entry> logs, string template, LogLevel level, params (string Key, object? Value)[] expected)
    {
        var matches = logs.Where(l => l.Template == template).ToArray();
        Assert.AreEqual(1, matches.Length, template);
        var entry = matches.Single();
        Assert.AreEqual(level, entry.Level);
        Assert.IsNull(entry.Exception);
        foreach (var (key, value) in expected)
        {
            Assert.IsTrue(entry.State.ContainsKey(key), key);
            Assert.AreEqual(value, entry.State[key], key);
        }
    }

    private void CheckEnd(ExplorationStatus status)
        => Check(Logs(_logger), Ended, LogLevel.Information, ("PlayerName", _player.Name), ("PlayerId", _player.Id),
            ("SessionStatus", status), ("DungeonLevel", _dungeon.Level), ("PlayerLevel", _player.Level), ("CurrentHealth", _player.CurrentHealth));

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
            ("PlayerId", _player.Id), ("PlayerLevel", Level + 1), ("CurrentGold", _player.Inventory.Gold), ("ItemCount", _player.Inventory.Items.Count));
        Check(Logs(_playerLogger), SavedPlayer, LogLevel.Debug, ("PlayerName", _player.Name), ("PlayerId", _player.Id));
        Check(Logs(_playerLogger), SavedCompletion, LogLevel.Information, ("PlayerName", _player.Name));
        Assert.IsFalse(Logs(_playerLogger).Any(l => l.Template == Skipped));
        CollectionAssert.AreEqual(new[] { Entered, Ended }, Logs(_logger).Where(l => l.Template == Entered || l.Template == Ended).Select(l => l.Template).ToArray());
        CollectionAssert.AreEqual(new[] { SavingCompletion, SavingPlayer, SavedPlayer, SavedCompletion },
            Logs(_playerLogger).Where(l => l.Template == SavingCompletion || l.Template == SavingPlayer || l.Template == SavedPlayer || l.Template == SavedCompletion).Select(l => l.Template).ToArray());
        VerifySavedOnce();
    }

    [TestMethod]
    public void EnterDungeon_SavingCompletion_SessionTerminationAndSuccessFeedbackOccurAfterSave()
    {
        StartSession();
        Queue(ExitLabel);

        _players.Setup(p => p.SavePlayerState(_player)).Callback<Player>(p =>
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
}