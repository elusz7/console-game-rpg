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
public class NavigationLoggingTests
{
    private const int Level = 10;
    private const string DeathMessage = "You have died! Your dungeon expedition is over.";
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
    private DungeonService _service = null!;
    private Player _player = null!;
    private Dungeon _dungeon = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Room _east = null!;
    private DungeonSession? _observedSession;
    private readonly List<Room> _displayedRooms = [];

    private record Move(string Direction, bool Succeeded = true);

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

        var playerHelper = new PlayerHelper(_input.Object, _output.Object, _players.Object, _archetypes.Object,
            NullLogger<PlayerHelper>.Instance);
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
        _service = new DungeonService(io.Object, playerHelper, _scaling.Object, _factory.Object,
            _configuration.Object, _navigation.Object, _helper.Object, merchantHelper, craftingHelper, equipmentHelper, combat, Mock.Of<ILootHelper>(), _logger.Object);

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
        var remote = new Room("Remote Chamber", "A hostile chamber beyond the navigation route.");
        _east.North = remote;
        remote.South = _east;
        _dungeon.Rooms = [_entrance, _north, _east, remote];

        var monster = new Monster
        {
            Name = "Dungeon Test Monster",
            Level = level,
            MaxHealth = 50,
            CurrentHealth = 50,
            Room = remote
        };

        remote.Monsters.Add(monster);
        _dungeon.Monsters = [monster];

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
        _helper.Invocations.Clear();
        _navigation.Invocations.Clear();
        _displayedRooms.Clear();
        _observedSession = null;
    }

    private void QueueMenu(params MenuOptions[] choices)
    {
        var queue = new Queue<MenuOptions>(choices);

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int optionCount, bool _) =>
            {
                Assert.IsTrue(queue.Count > 0, "Unexpected additional navigation menu.");

                var choice = queue.Dequeue();

                var lines = _output.Invocations
                    .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
                    .Select(i => i.Arguments[0])
                    .OfType<string>()
                    .ToArray();

                var menuStart = Array.FindLastIndex(lines, line => line == "\n=== Room Actions ===");

                Assert.IsTrue(menuStart >= 0, "No navigation menu was displayed.");

                var menuLines = lines.Skip(menuStart + 1).ToArray();

                if (choice == MenuOptions.Quit)
                {
                    CollectionAssert.Contains(menuLines, "0. Return to Main Menu");
                    return 0;
                }

                var label = choice switch
                {
                    MenuOptions.Move => "Move to Another Room",
                    MenuOptions.Rest => "Rest",
                    MenuOptions.Attack => "Fight Monsters",
                    MenuOptions.Examine => "Examine Monsters",
                    MenuOptions.Merchant => "Speak To Merchant",
                    MenuOptions.Equipment => "Manage Equipment",
                    MenuOptions.Craft => "Craft Runes",
                    MenuOptions.ViewMap => "View Map",
                    MenuOptions.CompleteDungeon => "Exit Dungeon",
                    _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, "Unsupported menu action.")
                };

                var matchingSelections = Enumerable.Range(1, optionCount)
                    .Where(index => menuLines.Contains($"{index}. {label}"))
                    .ToArray();

                Assert.AreEqual(1, matchingSelections.Length,
                    $"Expected exactly one available menu option for {choice}.");

                return matchingSelections.Single();
            });
    }

    private void ArrangeMoves(params Move[] moves)
    {
        var queue = new Queue<Move>(moves);
        _helper.Setup(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()))
            .Returns((IPlayer player, Func<string, bool> changeRoom) =>
            {
                Assert.AreSame(_player, player);
                Assert.IsTrue(queue.Count > 0, "Unexpected additional movement request.");
                return changeRoom(queue.Dequeue().Direction);
            });
        // Each callback exercises the real service-to-service wiring, but the
        // navigation dependency itself is mocked in these unit tests.
        var results = new Queue<Move>(moves);
        _navigation.Setup(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), It.IsAny<string>()))
            .Returns((DungeonSession session, string direction) =>
            {
                Assert.AreSame(_player, session.Player);
                Assert.AreSame(_dungeon, session.Dungeon);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.IsTrue(results.Count > 0);
                var move = results.Dequeue();
                Assert.AreEqual(move.Direction, direction);
                _observedSession = session;

                if (move.Succeeded)
                    session.Player.CurrentRoom = session.Player.CurrentRoom!.GetConnections()[direction];

                return move.Succeeded;
            });
    }

    private void VerifyNoSetupOrPersistence()
    {
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
        _configuration.VerifyNoOtherCalls();
        _scaling.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
    }

    private const string Entered = "Entering initialized dungeon session.";

    private const string Ended =
        "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Session status: {SessionStatus}, Dungeon: {DungeonLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";

    private const string Created =
        "Dungeon session created for player {PlayerName}. Player ID: {PlayerId}, Dungeon level: {DungeonLevel}, Rooms: {RoomCount}, Monsters: {MonsterCount}";

    private const string Requested = "Dungeon setup requested.";

    [TestMethod]
    public void EnterDungeon_NoSession_DoesNotLogEntryOrEnd()
    {
        Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon());

        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    [DataRow(false, 10)]
    [DataRow(true, 15)]
    public void EnterDungeon_ImmediateQuit_LogsEntryThenTerminalStatus(bool familyTheme, int level)
    {
        StartSession(familyTheme, level);
        QueueMenu(MenuOptions.Quit);

        _service.EnterDungeon();

        CheckEntry();
        CheckEnd(ExplorationStatus.Quit);
        AssertSequence(Entered, Ended);
    }

    [TestMethod]
    public void EnterDungeon_MoveThenQuit_LogsSingleEntryAndSingleEnd()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North"), new Move("East"));

        _service.EnterDungeon();
        
        _helper.Verify(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()), Times.Exactly(2));

        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Once);

        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "East"), Times.Once);

        Assert.AreSame(_east, _player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, _observedSession!.Status);
        CheckEntry();
        CheckEnd(ExplorationStatus.Quit);
        AssertSequence(Entered, Ended);
    }

    [TestMethod]
    public void EnterDungeon_CancelledMovement_DoesNotLogPrematureSessionEnd()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Quit);
        _helper.Setup(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()))
            .Returns(() =>
            {
                CheckEntry();
                Absent(Ended);
                return false;
            });

        _service.EnterDungeon();
        
        _helper.Verify(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()), Times.Once);

        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), It.IsAny<string>()), Times.Never);

        Assert.AreSame(_entrance, _player.CurrentRoom);

        CheckEnd(ExplorationStatus.Quit);
        AssertSequence(Entered, Ended);
    }

    [TestMethod]
    public void EnterDungeon_RejectedMovement_DoesNotLogPrematureSessionEnd()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North", false));

        _service.EnterDungeon();
        
        _helper.Verify(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()), Times.Once);

        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Once);
        
        CheckEntry();
        CheckEnd(ExplorationStatus.Quit);
        AssertSequence(Entered, Ended);
        Assert.AreSame(_entrance, _player.CurrentRoom);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void EnterDungeon_DeadPlayer_LogsPlayerDeadWithActualHealth(int health)
    {
        StartSession();
        _player.CurrentHealth = health;
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

        _service.EnterDungeon();

        CheckEntry();
        CheckEnd(ExplorationStatus.PlayerDead);
        AssertSequence(Entered, Ended);
        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_DeathDuringMovement_LogsTerminalStateBeforeDeathFeedback()
    {
        StartSession();
        QueueMenu(MenuOptions.Move);
        ArrangeMoves(new Move("North"));
        _navigation.Setup(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"))
            .Returns((DungeonSession session, string _) =>
            {
                Absent(Ended);
                _observedSession = session;
                session.Player.CurrentRoom = _north;
                session.Player.CurrentHealth = 0;
                return true;
            });

        _output.Setup(o => o.WriteLine(DeathMessage, ConsoleColor.Red)).Callback(() =>
        {
            Assert.AreEqual(ExplorationStatus.PlayerDead, _observedSession!.Status);
            CheckEnd(ExplorationStatus.PlayerDead);
        });
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

        _service.EnterDungeon();

        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Once);

        _output.Verify(o => o.WriteLine(DeathMessage, ConsoleColor.Red), Times.Once);
        
        CheckEntry();
        CheckEnd(ExplorationStatus.PlayerDead);
        AssertSequence(Entered, Ended);
    }

    [TestMethod]
    public void EnterDungeon_EntryLogOccursBeforeConsoleFeedback()
    {
        StartSession();
        QueueMenu(MenuOptions.Quit);
        _output.Setup(o =>
                o.WriteLine("\nYou have successfully entered the level 10 Olympian dungeon!", ConsoleColor.Green))
            .Callback(() =>
            {
                CheckEntry();
                Absent(Ended);
            });

        _service.EnterDungeon();

        _output.Verify(o => o.WriteLine("\nYou have successfully entered the level 10 Olympian dungeon!", ConsoleColor.Green), Times.Once);
        
        AssertSequence(Entered, Ended);
    }

    [TestMethod]
    public void EnterDungeon_CurrentRoomMissing_LogsEntryButNotSuccessfulEnd()
    {
        StartSession();
        _player.CurrentRoom = null;

        Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon());

        CheckEntry();
        AssertSequence(Entered);
        Absent(Ended, Requested, Created);
    }

    [TestMethod]
    [DataRow("room")]
    [DataRow("menu")]
    [DataRow("movement")]
    public void EnterDungeon_UnexpectedFailure_PropagatesWithoutLoggingTerminalStatus(string failure)
    {
        StartSession();
        var error = new InvalidOperationException("Unexpected navigation failure.");

        switch (failure)
        {
            case "room":
                _helper.Setup(h => h.DisplayCurrentRoom(_entrance)).Throws(error);
                break;
            case "menu":
                _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Throws(error);
                break;
            case "movement":
                QueueMenu(MenuOptions.Move);
                ArrangeMoves(new Move("North"));
                _navigation.Setup(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North")).Throws(error);
                break;
        }

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        CheckEntry();
        AssertSequence(Entered);
        Absent(Ended);
        Assert.IsFalse(Logs().Any(l => l.Exception != null));
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_NewSetupAfterQuit_LogsNewPlayerSessionContext()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North"));

        _service.EnterDungeon();

        CheckEnd(ExplorationStatus.Quit);
        AssertSequence(Entered, Ended);

        StartSession(familyTheme: true, level: 15, playerId: 43);
        QueueMenu(MenuOptions.Quit);
        _service.EnterDungeon();

        CheckEntry();
        CheckEnd(ExplorationStatus.Quit);
        AssertSequence(Entered, Ended);
    }

    #region Structured log assertions

    private sealed record LogEntry(
        LogLevel Level,
        string Template,
        Dictionary<string, object?> Properties,
        Exception? Exception);

    private List<LogEntry> Logs() => _logger.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i =>
        {
            var state = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2])
                .ToDictionary(p => p.Key, p => p.Value);
            var template = (string)state["{OriginalFormat}"]!;
            state.Remove("{OriginalFormat}");
            return new LogEntry((LogLevel)i.Arguments[0], template, state, i.Arguments[3] as Exception);
        }).ToList();

    private void Check(string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        var matching = Logs().Where(l => l.Template == template).ToArray();
        Assert.AreEqual(1, matching.Length, $"Expected one log: {template}");
        var log = matching.Single();

        Assert.AreEqual(level, log.Level);
        Assert.IsNull(log.Exception);
        Assert.AreEqual(properties.Length, log.Properties.Count);

        foreach (var (key, expected) in properties)
        {
            Assert.IsTrue(log.Properties.TryGetValue(key, out var actual), $"Missing log property: {key}");
            Assert.AreEqual(expected, actual, key);
        }
    }

    private void CheckEntry() => Check(Entered, LogLevel.Information);

    private void CheckEnd(ExplorationStatus status)
        => Check(Ended, LogLevel.Information,
            ("PlayerName", _player.Name),
            ("PlayerId", _player.Id),
            ("SessionStatus", status),
            ("DungeonLevel", _dungeon.Level),
            ("PlayerLevel", _player.Level),
            ("CurrentHealth", _player.CurrentHealth));

    private void AssertSequence(params string[] templates)
        => CollectionAssert.AreEqual(templates, Logs().Select(l => l.Template).ToArray());

    private void Absent(params string[] templates)
    {
        foreach (var template in templates)
            Assert.IsFalse(Logs().Any(l => l.Template == template), $"Unexpected log: {template}");
    }

    #endregion

    [TestMethod]
    public void EnterDungeon_ViewMap_DoesNotDuplicateEntryOrTerminationLogs()
    {
        StartSession();
        QueueMenu(MenuOptions.ViewMap, MenuOptions.ViewMap, MenuOptions.Quit);
        _helper.Setup(h => h.BrowseMap(_entrance)).Callback(() => AssertSequence(Entered));

        _service.EnterDungeon();

        _helper.Verify(h => h.BrowseMap(_entrance), Times.Exactly(2));
        CheckEntry();
        CheckEnd(ExplorationStatus.Quit);
        AssertSequence(Entered, Ended);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_ViewMapFailure_DoesNotLogSuccessfulTermination()
    {
        StartSession();
        var error = new InvalidOperationException("Map browsing failed.");
        QueueMenu(MenuOptions.ViewMap);
        _helper.Setup(h => h.BrowseMap(_entrance)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        CheckEntry();
        Absent(Ended);
        AssertSequence(Entered);
        _helper.Verify(h => h.BrowseMap(_entrance), Times.Once);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EnterDungeon_RepeatedTerminalInvocation_DoesNotDuplicateLogs(bool dead)
    {
        StartSession();
        if (dead)
        {
            _player.CurrentHealth = 0;
            _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));
        }
        else
            QueueMenu(MenuOptions.Quit);

        _service.EnterDungeon();
        _service.EnterDungeon();
        _service.EnterDungeon();

        CheckEntry();
        CheckEnd(dead ? ExplorationStatus.PlayerDead : ExplorationStatus.Quit);
        AssertSequence(Entered, Ended);
        VerifyNoSetupOrPersistence();
    }

}