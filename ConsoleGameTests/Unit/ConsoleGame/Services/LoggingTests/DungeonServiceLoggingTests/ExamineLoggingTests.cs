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
public class ExamineLoggingTests
{
    private const string RoomMenu = "\n=== Room Actions ===";
    private const string ExamineAction = "Examine Monsters";
    private const string MoveAction = "Move to Another Room";
    private const string QuitAction = "Return to Main Menu";
    private readonly Queue<(string Label, Action? Before)> _actions = new();
    private readonly List<string[]> _menus = [];

    private void QueueAction(string label, Action? before = null) => _actions.Enqueue((label, before));

    private void QueueActions(params string[] labels)
    {
        foreach (var label in labels)
            QueueAction(label);
    }

    private int ReadRoomAction(int count)
    {
        var lines = _output.Invocations.Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
            .Select(i => i.Arguments[0]).OfType<string>().ToArray();
        var start = Array.FindLastIndex(lines, line => line == RoomMenu);
        Assert.IsTrue(start >= 0, "No room actions menu was displayed.");
        var options = lines.Skip(start + 1).ToArray();
        CollectionAssert.Contains(options, $"0. {QuitAction}");
        _menus.Add(options);
        Assert.IsTrue(_actions.Count > 0, "Unexpected additional room menu.");
        var (label, before) = _actions.Dequeue();

        if (label == QuitAction)
        {
            before?.Invoke();
            return 0;
        }

        var matching = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {label}")).ToArray();
        Assert.AreEqual(1, matching.Length, $"Expected exactly one menu option for {label}.");
        before?.Invoke();
        return matching.Single();
    }

    private static bool HasOption(string[] options, string label)
        => options.Any(line => line.EndsWith($". {label}", StringComparison.Ordinal));

    private void CheckMenu(int index, string label, bool available)
        => Assert.AreEqual(available, HasOption(_menus[index], label), $"Unexpected availability of {label} in menu {index + 1}.");

    private const int Level = 10;
    private readonly MonsterScalingProfile _profile = new(20M, 60);
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _players = null!;
    private Mock<IArchetypeDao> _archetypes = null!;
    private Mock<IMonsterScalingProfileService> _scaling = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<IRoomNavigationService> _navigation = null!;
    private Mock<IRoomNavigationHelper> _navigationHelper = null!;
    private Mock<ILootHelper> _loot = null!;
    private Mock<ILogger<DungeonService>> _logger = null!;
    private DungeonService _service = null!;
    private Player _player = null!;
    private Dungeon _dungeon = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Room _east = null!;
    private DungeonSession? _observed;
    private readonly List<Room> _displayedRooms = [];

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
        _navigationHelper = new Mock<IRoomNavigationHelper>(MockBehavior.Strict);
        _loot = new Mock<ILootHelper>(MockBehavior.Strict);
        _logger = new Mock<ILogger<DungeonService>>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        var playerHelper = new PlayerHelper(_input.Object, _output.Object, _players.Object, _archetypes.Object, NullLogger<PlayerHelper>.Instance);
        var equipment = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);
        var consumables = new CombatConsumableHelper(_input.Object, _output.Object, NullLogger<CombatConsumableHelper>.Instance);
        var combatItems = new CombatItemHelper(equipment, consumables);
        var scheduler = new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance);
        var coordinator = new CombatRoundCoordinator(scheduler, NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance);
        var combatDisplay = new CombatDisplayHelper(new CombatActionDisplayHelper(_output.Object), new CombatMenuDisplayHelper(_output.Object));
        var combatSkills = new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance);
        var combat = new CombatHelper(_input.Object, _output.Object, combatItems, coordinator, combatDisplay, combatSkills, NullLogger<CombatHelper>.Instance);
        var merchant = new MerchantHelper(_input.Object, _output.Object, Mock.Of<IRandomProvider>(), new Mock<IRecipeDao>(MockBehavior.Strict).Object, NullLogger<MerchantHelper>.Instance);
        var recipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        var recipeMenu = new RecipeMenu(recipes.Object, _input.Object, _output.Object);
        var crafting = new CraftingHelper(_output.Object, _input.Object, recipes.Object, new Mock<ICraftingService>(MockBehavior.Strict).Object, recipeMenu);

        _service = new DungeonService(io.Object, playerHelper, _scaling.Object, _factory.Object, _configuration.Object,
            _navigation.Object, _navigationHelper.Object, merchant, crafting, equipment, combat, _loot.Object, _logger.Object);

        _navigationHelper.Setup(h => h.DisplayCurrentRoom(It.IsAny<Room>())).Callback<Room>(room => _displayedRooms.Add(room));
        _navigationHelper.Setup(h => h.DisplayEntrance(It.IsAny<string>()));
    }

    private void Start(bool uncleared = true, int level = Level)
    {
        var definition = CreateArchetype("Dungeon Warrior", ArchetypeType.Martial, 30);
        definition.Id = 7;
        definition.IsCore = true;
        _player = new Player { Id = 42, Name = "Examination Hero", ArchetypeId = definition.Id, Archetype = definition.CreateRuntimeArchetype(1) };
        _player.Initialize();
        while (_player.Level < level)
            _player.LevelUp();
        _player.Inventory.Id = 34;
        _player.Inventory.Gold = 20M;

        _entrance = new Room("Entrance", "The dungeon entrance.");
        _north = new Room("North Room", "A room north of the entrance.");
        _east = new Room("East Room", "A room east of the north room.");
        _entrance.North = _north;
        _north.South = _entrance;
        _north.East = _east;
        _east.West = _north;
        var configuration = new DungeonConfiguration(level, MythosType.Olympian, null, DungeonSize.Small, DungeonBalance.Balanced);
        _dungeon = new Dungeon(Mock.Of<IRandomProvider>());
        _dungeon.SetParameters(level, configuration.Size, configuration.Balance, configuration.Mythos, configuration.Family);
        _dungeon.Rooms = [_entrance, _north, _east];
        _dungeon.Monsters = [];
        _dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());
        if (uncleared)
            AddMonster(_east, "Unrelated living monster", 10);

        _players.Setup(d => d.GetAllPlayers()).Returns([_player]);
        _players.Setup(d => d.GetPlayerByIdNoTracking(_player.Id)).Returns(_player);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns(_player);
        _configuration.Setup(c => c.EstablishDungeonConfiguration(_player)).Returns(configuration);
        _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Returns(true);
        _scaling.Setup(s => s.CreateProfile(_player)).Returns(_profile);
        _factory.Setup(f => f.CreateDungeon(level, configuration.Size, configuration.Balance, _profile, configuration.Mythos, configuration.Family)).Returns(_dungeon);

        Assert.IsTrue(_service.SetUpDungeon());
        Assert.AreSame(_entrance, _player.CurrentRoom);

        _input.Reset();
        _output.Invocations.Clear();
        _players.Invocations.Clear();
        _archetypes.Invocations.Clear();
        _scaling.Invocations.Clear();
        _factory.Invocations.Clear();
        _configuration.Invocations.Clear();
        _logger.Invocations.Clear();
        _navigation.Invocations.Clear();
        _navigationHelper.Invocations.Clear();
        _loot.Invocations.Clear();
        _displayedRooms.Clear();
        _actions.Clear();
        _menus.Clear();
        _observed = null;
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) => ReadRoomAction(count));
    }

    private Monster AddMonster(Room room, string name = "Defeated Goblin", int health = 0)
    {
        var monster = new Monster { Name = name, Level = 10, CurrentHealth = health, Room = room };
        room.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);
        return monster;
    }

    private void Remove(Monster monster)
    {
        monster.IngredientsLooted = true;
        monster.TreasureLooted = true;
        monster.Room!.Monsters.RemoveAll(m => ReferenceEquals(m, monster));
        _dungeon.Monsters.RemoveAll(m => ReferenceEquals(m, monster));
    }

    private void ArrangeExamination(Action<DungeonSession>? action = null)
    {
        _loot.Setup(l => l.Examine(It.IsAny<DungeonSession>())).Callback<DungeonSession>(session =>
        {
            Assert.AreSame(_player, session.Player);
            Assert.AreSame(_dungeon, session.Dungeon);
            Assert.AreEqual(ExplorationStatus.Running, session.Status);
            if (_observed is not null)
                Assert.AreSame(_observed, session);
            _observed = session;
            action?.Invoke(session);
        });
    }

    private void ArrangeMoveNorth()
    {
        _navigationHelper.Setup(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()))
            .Returns((IPlayer _, Func<string, bool> move) => move("North"));
        _navigation.Setup(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"))
            .Returns((DungeonSession session, string _) =>
            {
                Assert.AreSame(_player, session.Player);
                Assert.AreSame(_dungeon, session.Dungeon);
                _observed = session;
                session.Player.CurrentRoom = _north;
                return true;
            });
    }

    private void VerifyExaminations(int count)
    {
        _loot.Verify(l => l.Examine(It.IsAny<DungeonSession>()), Times.Exactly(count));
        _loot.VerifyNoOtherCalls();
    }

    private void VerifyNoSetupOrSave()
    {
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
        _scaling.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
        _configuration.VerifyNoOtherCalls();
    }

    private void Enter()
    {
        _service.EnterDungeon();
        Assert.AreEqual(0, _actions.Count, "Not all room actions were consumed.");
        VerifyNoSetupOrSave();
    }

    private const string Entered = "Entering initialized dungeon session.";
    private const string Cleared = "Player {PlayerName} cleared dungeon {DungeonLevel} of all monsters. Player ID: {PlayerId}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";
    private const string Ended = "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Session status: {SessionStatus}, Dungeon: {DungeonLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";

    private sealed record LogEntry(LogLevel Level, string Template, Dictionary<string, object?> Properties, Exception? Exception);

    private List<LogEntry> Logs() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log)).Select(i =>
    {
        var properties = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value);
        var template = (string)properties["{OriginalFormat}"]!;
        properties.Remove("{OriginalFormat}");
        return new LogEntry((LogLevel)i.Arguments[0], template, properties, i.Arguments[3] as Exception);
    }).ToList();

    private void Check(string template, params (string Key, object? Value)[] properties)
    {
        var log = Logs().Single(l => l.Template == template);
        Assert.AreEqual(LogLevel.Information, log.Level);
        Assert.IsNull(log.Exception);
        Assert.AreEqual(properties.Length, log.Properties.Count);
        foreach (var (key, expected) in properties)
        {
            Assert.IsTrue(log.Properties.TryGetValue(key, out var actual), key);
            Assert.AreEqual(expected, actual, key);
        }
    }

    private void Sequence(params string[] templates)
        => CollectionAssert.AreEqual(templates, Logs().Select(l => l.Template).ToArray());

    private void CheckEnd(ExplorationStatus status)
        => Check(Ended, ("PlayerName", _player.Name), ("PlayerId", _player.Id), ("SessionStatus", status),
            ("DungeonLevel", _dungeon.Level), ("PlayerLevel", _player.Level), ("CurrentHealth", _player.CurrentHealth));

    private void CheckCleared()
        => Check(Cleared, ("PlayerName", _player.Name), ("PlayerId", _player.Id), ("DungeonLevel", _dungeon.Level),
            ("PlayerLevel", _player.Level), ("CurrentHealth", _player.CurrentHealth));

    [TestMethod]
    public void EnterDungeon_ExamineInvoked_EntryAlreadyLoggedAndSessionNotEnded()
    {
        Start();
        AddMonster(_entrance);
        ArrangeExamination(_ =>
        {
            Check(Entered);
            Sequence(Entered);
        });
        QueueActions(ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(1);
        CheckEnd(ExplorationStatus.Quit);
        Sequence(Entered, Ended);
    }

    [TestMethod]
    public void EnterDungeon_ExaminationRepeated_DoesNotDuplicateEntryOrTerminalLogs()
    {
        Start();
        AddMonster(_entrance);
        ArrangeExamination(_ => Sequence(Entered));
        QueueActions(ExamineAction, ExamineAction, ExamineAction, QuitAction);

        Enter();

        Check(Entered);
        CheckEnd(ExplorationStatus.Quit);
        Sequence(Entered, Ended);
        VerifyExaminations(3);
    }

    [TestMethod]
    public void EnterDungeon_ExaminationWithNoStateChange_DoesNotLogClearanceOrEndUntilQuit()
    {
        Start();
        AddMonster(_entrance);
        // Covers helper cancellation or a handled failure: both return normally.
        ArrangeExamination(_ => Sequence(Entered));
        QueueAction(ExamineAction);
        QueueAction(QuitAction, () =>
        {
            Sequence(Entered);
            Assert.AreEqual(ExplorationStatus.Running, _observed!.Status);
        });

        Enter();

        VerifyExaminations(1);
        CheckEnd(ExplorationStatus.Quit);
        Sequence(Entered, Ended);
    }

    [DataTestMethod]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(25)]
    public void EnterDungeon_ClearedDungeon_LogsClearanceBeforeExaminationAndOnlyOnce(int level)
    {
        Start(uncleared: false, level: level);
        var corpse = AddMonster(_entrance);
        ArrangeExamination(session =>
        {
            Sequence(Entered, Cleared);
            CheckCleared();
            Assert.IsTrue(session.DungeonCompletionNotice);
            Remove(corpse);
        });
        QueueActions(ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(1);
        CheckCleared();
        CheckEnd(ExplorationStatus.Quit);
        Sequence(Entered, Cleared, Ended);
        Assert.AreEqual(0, _entrance.Monsters.Count);
    }

    [TestMethod]
    public void EnterDungeon_ClearedDungeonWithRepeatedExaminations_LogsSingleClearanceNotice()
    {
        Start(uncleared: false);
        AddMonster(_entrance);
        ArrangeExamination(_ => Sequence(Entered, Cleared));
        QueueActions(ExamineAction, ExamineAction, QuitAction);

        Enter();

        CheckCleared();
        CheckEnd(ExplorationStatus.Quit);
        Sequence(Entered, Cleared, Ended);
        VerifyExaminations(2);
    }

    [TestMethod]
    public void EnterDungeon_UnclearedDungeonAfterCorpseRemoval_DoesNotLogDungeonClearance()
    {
        Start();
        var corpse = AddMonster(_entrance);
        ArrangeExamination(_ => Remove(corpse));
        QueueActions(ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(1);
        Assert.IsFalse(_observed!.IsDungeonCleared);
        CheckEnd(ExplorationStatus.Quit);
        Sequence(Entered, Ended);
    }

    [TestMethod]
    public void EnterDungeon_UnexpectedExaminationException_LogsEntryButNoTerminalEvent()
    {
        Start();
        AddMonster(_entrance);
        var error = new InvalidOperationException("Unexpected loot failure.");
        ArrangeExamination(_ => throw error);
        QueueAction(ExamineAction);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        Check(Entered);
        Sequence(Entered);
        VerifyExaminations(1);
        VerifyNoSetupOrSave();
        Assert.AreEqual(ExplorationStatus.Running, _observed!.Status);
    }

    [TestMethod]
    public void EnterDungeon_ExaminationAfterMovement_OnlyLogsSessionLifecycleInDungeonService()
    {
        Start();
        AddMonster(_north);
        ArrangeMoveNorth();
        ArrangeExamination(session =>
        {
            Assert.AreSame(_north, session.Player.CurrentRoom);
            Sequence(Entered);
        });
        QueueActions(MoveAction, ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(1);
        CheckEnd(ExplorationStatus.Quit);
        Sequence(Entered, Ended);
    }
}