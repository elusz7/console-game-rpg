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
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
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
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class ExamineTests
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
        _factory.Setup(f => f.CreateDungeon(level, configuration.Size, configuration.Balance, _profile, It.IsAny<ArchetypeType>(), configuration.Mythos, configuration.Family)).Returns(_dungeon);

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

    [TestMethod]
    public void EnterDungeon_EmptyCurrentRoomWithDefeatedMonsterElsewhere_DoesNotOfferExamination()
    {
        Start();
        AddMonster(_north);
        QueueActions(QuitAction);

        Enter();

        CheckMenu(0, ExamineAction, false);
        VerifyExaminations(0);
        _navigation.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_OnlyLivingMonstersInCurrentRoom_DoesNotOfferExamination()
    {
        Start();
        AddMonster(_entrance, "Living Goblin", 10);
        QueueActions(QuitAction);

        Enter();

        CheckMenu(0, ExamineAction, false);
        CheckMenu(0, "Fight Monsters", true);
        VerifyExaminations(0);
    }

    [TestMethod]
    public void EnterDungeon_DefeatedMonsterInCurrentRoom_OffersExaminationWithoutAutomaticallyCollecting()
    {
        Start();
        var monster = AddMonster(_entrance);
        QueueActions(QuitAction);

        Enter();

        CheckMenu(0, ExamineAction, true);
        Assert.AreSame(monster, _entrance.Monsters.Single());
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        VerifyExaminations(0);
    }

    [TestMethod]
    public void EnterDungeon_ExamineSelected_DelegatesToCurrentSessionAndReturnsToMenu()
    {
        Start();
        AddMonster(_entrance);
        ArrangeExamination(session =>
        {
            Assert.AreSame(_entrance, session.Player.CurrentRoom);
            Assert.AreEqual(0, session.RestCount);
        });
        QueueActions(ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(1);
        Assert.AreEqual(2, _menus.Count);
        CheckMenu(0, ExamineAction, true);
        CheckMenu(1, ExamineAction, true);
        CollectionAssert.AreEqual(new[] { _entrance, _entrance }, _displayedRooms.ToArray());
        Assert.AreEqual(ExplorationStatus.Quit, _observed!.Status);
        _navigation.VerifyNoOtherCalls();
        _navigationHelper.Verify(h => h.TryMoveRoom(It.IsAny<IPlayer>(), It.IsAny<Func<string, bool>>()), Times.Never());
        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true), Times.Exactly(2));
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_ExamineRepeatedly_ReusesSameSessionWithoutLevelingOrSaving()
    {
        Start();
        AddMonster(_entrance);
        var initialLevel = _player.Level;
        var initialHealth = _player.CurrentHealth;
        var initialGold = _player.Inventory.Gold;
        var inventory = _player.Inventory;
        ArrangeExamination();
        QueueActions(ExamineAction, ExamineAction, ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(3);
        Assert.AreEqual(4, _menus.Count);
        Assert.AreEqual(initialLevel, _player.Level);
        Assert.AreEqual(initialHealth, _player.CurrentHealth);
        Assert.AreEqual(initialGold, inventory.Gold);
        Assert.AreSame(inventory, _player.Inventory);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, _observed!.Status);
    }

    [TestMethod]
    public void EnterDungeon_LastCorpseRemoved_ExamineDisappearsFromNextMenu()
    {
        Start();
        var monster = AddMonster(_entrance);
        ArrangeExamination(_ => Remove(monster));
        QueueActions(ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(1);
        CheckMenu(0, ExamineAction, true);
        CheckMenu(1, ExamineAction, false);
        Assert.AreEqual(0, _entrance.Monsters.Count);
        Assert.IsFalse(_dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(_observed!.IsDungeonCleared);
        _navigation.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_OneOfMultipleCorpsesRemoved_ExamineRemainsUntilLastRemoval()
    {
        Start();
        var first = AddMonster(_entrance, "First");
        var second = AddMonster(_entrance, "Second");
        var targets = new Queue<Monster>([first, second]);
        ArrangeExamination(_ => Remove(targets.Dequeue()));
        QueueActions(ExamineAction, ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(2);
        CheckMenu(0, ExamineAction, true);
        CheckMenu(1, ExamineAction, true);
        CheckMenu(2, ExamineAction, false);
        Assert.AreEqual(0, targets.Count);
        Assert.AreEqual(0, _entrance.Monsters.Count);
    }

    [TestMethod]
    public void EnterDungeon_MoveIntoRoomWithCorpse_ExaminationReceivesNewCurrentRoom()
    {
        Start();
        AddMonster(_north);
        ArrangeMoveNorth();
        ArrangeExamination(session => Assert.AreSame(_north, session.Player.CurrentRoom));
        QueueActions(MoveAction, ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(1);
        CheckMenu(0, ExamineAction, false);
        CheckMenu(1, ExamineAction, true);
        CollectionAssert.AreEqual(new[] { _entrance, _north, _north }, _displayedRooms.ToArray());
        Assert.AreSame(_north, _player.CurrentRoom);
        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Once());
        _navigation.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_ExamineAfterRest_PreservesRestCountAndRestRestriction()
    {
        Start();
        AddMonster(_entrance);
        _player.CurrentHealth = 1;
        ArrangeExamination(session =>
        {
            Assert.IsTrue(session.HasRested);
            Assert.AreEqual(1, session.RestCount);
            Assert.AreEqual(1, session.MaxRestCount);
            Assert.IsFalse(session.CanRest());
            Assert.AreEqual(_player.MaxHealth, _player.CurrentHealth);
        });
        QueueActions("Rest", ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(1);
        CheckMenu(0, "Rest", true);
        CheckMenu(1, "Rest", false);
        CheckMenu(2, "Rest", false);
        Assert.IsTrue(_observed!.HasRested);
        Assert.AreEqual(1, _observed.RestCount);
        _navigation.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_CorpseDisappearsAfterMenuDisplayed_RejectsBeforeDelegatingToHelper()
    {
        Start();
        var monster = AddMonster(_entrance);
        QueueAction(ExamineAction, () => Remove(monster));
        QueueAction(QuitAction);

        Enter();

        VerifyExaminations(0);
        CheckMenu(0, ExamineAction, true);
        CheckMenu(1, ExamineAction, false);
        _output.Verify(o => o.WriteLine("The selected action is no longer available.", ConsoleColor.Yellow), Times.Once);
    }

    [TestMethod]
    public void EnterDungeon_UnexpectedExamineFailure_PropagatesWithoutEndingOrSavingSession()
    {
        Start();
        AddMonster(_entrance);
        var error = new InvalidOperationException("Unexpected examination failure.");
        ArrangeExamination(_ => throw error);
        QueueAction(ExamineAction);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        Assert.AreEqual(ExplorationStatus.Running, _observed!.Status);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreEqual(1, _menus.Count);
        VerifyExaminations(1);
        VerifyNoSetupOrSave();
    }

    [TestMethod]
    public void EnterDungeon_ClearedDungeonWithOutstandingTreasure_ExamineAndExitBothAvailable()
    {
        Start(uncleared: false);
        var corpse = AddMonster(_entrance);
        ArrangeExamination(session =>
        {
            Assert.IsTrue(session.DungeonCompletionNotice);
            Assert.IsTrue(session.IsDungeonCleared);
            Assert.AreEqual(ExplorationStatus.Running, session.Status);
            Remove(corpse);
        });
        QueueActions(ExamineAction, QuitAction);

        Enter();

        VerifyExaminations(1);
        CheckMenu(0, ExamineAction, true);
        CheckMenu(0, "Exit Dungeon", true);
        CheckMenu(1, ExamineAction, false);
        CheckMenu(1, "Exit Dungeon", true);
        Assert.AreEqual(ExplorationStatus.Quit, _observed!.Status);
    }
}