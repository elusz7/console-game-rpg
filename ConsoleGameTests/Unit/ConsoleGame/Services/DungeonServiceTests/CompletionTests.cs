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

namespace ConsoleGameTests.Unit.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class CompletionTests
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
    private Mock<ILootHelper> _lootHelper = null!;
    private Mock<ICombatHelper> _combat = null!;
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
        _lootHelper = new Mock<ILootHelper>(MockBehavior.Strict);

        _logger = new Mock<ILogger<DungeonService>>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        _playerLogger = new Mock<ILogger<PlayerHelper>>();
        _playerLogger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        var playerHelper = new PlayerHelper(
            _input.Object, _output.Object, _players.Object,
            _archetypes.Object, _playerLogger.Object);

        _combat = new Mock<ICombatHelper>(MockBehavior.Strict);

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
            _combat.Object,
            _lootHelper.Object,
            _logger.Object);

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
        _displayedRooms.Clear();
        _observedSession = null;
        _actions.Clear();
        _roomMenus.Clear();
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
        _lootHelper.Verify(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()), Times.Once());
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

    [TestMethod]
    public void EnterDungeon_ClearedEntrance_OffersExitButQuitDoesNotSave()
    {
        StartSession();
        Queue("0. Return to Main Menu");

        Enter();

        Assert.IsTrue(OffersExit(_roomMenus.Single()));
        Assert.AreEqual(Level, _player.Level);
        _output.Verify(o => o.WriteLine(Cleared, ConsoleColor.Green), Times.Once());
        _output.Verify(o => o.WriteLine(ReturnToEntrance, ConsoleColor.Cyan), Times.Once());
        VerifyNotSaved();
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void EnterDungeon_LivingMonsterRemains_DoesNotOfferExit()
    {
        StartSession();
        AddMonster();
        Queue("0. Return to Main Menu");

        Enter();

        Assert.IsFalse(OffersExit(_roomMenus.Single()));
        _output.Verify(o => o.WriteLine(Cleared, ConsoleColor.Green), Times.Never());
        VerifyNotSaved();
    }

    [TestMethod]
    public void EnterDungeon_ClearedDungeon_ExitOnlyAvailableAtEntrance()
    {
        StartSession();
        ArrangeMoves("North", "South");
        Queue("Move to Another Room", "Move to Another Room", ExitLabel);

        Enter();

        Assert.AreEqual(3, _roomMenus.Count);
        Assert.IsTrue(OffersExit(_roomMenus[0]));
        Assert.IsFalse(OffersExit(_roomMenus[1]));
        Assert.IsTrue(OffersExit(_roomMenus[2]));
        CollectionAssert.AreEqual(new[] { _entrance, _north, _entrance }, _displayedRooms.ToArray());
        Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);
        Assert.AreEqual(Level + 1, _player.Level);
        _output.Verify(o => o.WriteLine(Cleared, ConsoleColor.Green), Times.Once());
        _output.Verify(o => o.WriteLine(ReturnToEntrance, ConsoleColor.Cyan), Times.Once());
        VerifySavedOnce();
    }

    [TestMethod]
    public void EnterDungeon_LastMonsterDefeated_NoticeAppearsOnceAndExitBecomesAvailable()
    {
        // Arrange
        StartSession();

        var monster = AddMonster();

        ArrangeMoves("North", "South");

        _combat.Setup(c => c.CombatRunner(_player, It.IsAny<List<Monster>>()))
            .Callback<IPlayer, List<Monster>>((player, monsters) =>
            {
                Assert.AreSame(_player, player);
                Assert.AreSame(_north, player.CurrentRoom);

                Assert.AreEqual(1, monsters.Count);
                Assert.AreSame(monster, monsters.Single());
                Assert.IsTrue(monster.CurrentHealth > 0);

                // Simulate successful combat.
                monster.CurrentHealth = 0;
            });

        _navigation.Setup(n => n.CleanUpDeadMonsters(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                Assert.AreSame(_player, session.Player);
                Assert.AreSame(_dungeon, session.Dungeon);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);

                Assert.IsTrue(session.IsDungeonCleared);
                Assert.AreEqual(0, monster.CurrentHealth);
            });

        _input.Setup(i => i.ReadKey())
            .Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

        Queue(
            "Move to Another Room",
            "Fight Monsters",
            "Move to Another Room",
            ExitLabel);

        // Act
        Enter();

        // Assert
        Assert.AreEqual(4, _roomMenus.Count);

        // Initial entrance: dungeon has not been cleared.
        Assert.IsFalse(OffersExit(_roomMenus[0]));

        // Hostile room: only combat and quitting are available.
        CollectionAssert.AreEqual(
            new[]
            {
                "1. Fight Monsters",
                "0. Return to Main Menu"
            },
            _roomMenus[1]);

        // Cleared northern room: completion still requires the entrance.
        Assert.IsFalse(OffersExit(_roomMenus[2]));

        Assert.IsTrue(_roomMenus[2].Any(line =>
            line.EndsWith(". Move to Another Room", StringComparison.Ordinal)));

        Assert.IsFalse(_roomMenus[2].Any(line =>
            line.EndsWith(". Fight Monsters", StringComparison.Ordinal)));

        // Returned to the cleared dungeon entrance.
        Assert.IsTrue(OffersExit(_roomMenus[3]));

        CollectionAssert.AreEqual(
            new[] { _entrance, _north, _north, _entrance },
            _displayedRooms.ToArray());

        Assert.AreEqual(0, monster.CurrentHealth);
        Assert.AreEqual(Level + 1, _player.Level);
        Assert.AreSame(_entrance, _player.CurrentRoom);

        Assert.IsNotNull(_observedSession);
        Assert.IsTrue(_observedSession.IsDungeonCleared);
        Assert.IsTrue(_observedSession.DungeonCompletionNotice);
        Assert.AreEqual(ExplorationStatus.Completed, _observedSession.Status);

        _combat.Verify(c => c.CombatRunner(
                _player,
                It.Is<List<Monster>>(monsters =>
                    monsters.Count == 1 &&
                    ReferenceEquals(monsters[0], monster))),
            Times.Once());

        _combat.VerifyNoOtherCalls();

        _navigation.Verify(n => n.CleanUpDeadMonsters(_observedSession), Times.Once());

        _navigation.Verify(n => n.ChangeCurrentRoom(_observedSession, "North"), Times.Once());
        _navigation.Verify(n => n.ChangeCurrentRoom(_observedSession, "South"), Times.Once());
        _navigation.VerifyNoOtherCalls();

        _output.Verify(o => o.WriteLine(Cleared, ConsoleColor.Green), Times.Once());
        _output.Verify(o => o.WriteLine(ReturnToEntrance, ConsoleColor.Cyan), Times.Once());
        _output.Verify(o => o.WriteLine(Success, ConsoleColor.Green), Times.Once());
        _output.Verify(o => o.WriteLine(Saved, ConsoleColor.Cyan), Times.Once());

        _input.Verify(i => i.ReadKey(), Times.Once());

        VerifySavedOnce();
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(25)]
    public void EnterDungeon_ExitDungeon_LevelsUpAndSavesExactlyOnce(int level)
    {
        StartSession(level: level);
        AddMonster(alive: false);
        var savedLevel = 0;
        var inventory = _player.Inventory;
        _players.Setup(p => p.SavePlayerState(_player)).Callback<Player>(p =>
        {
            savedLevel = p.Level;
            Assert.AreSame(inventory, p.Inventory);
            Assert.AreSame(_entrance, p.CurrentRoom);
        });
        Queue(ExitLabel);

        Enter();

        Assert.AreEqual(level + 1, savedLevel);
        Assert.AreEqual(level + 1, _player.Level);
        Assert.AreSame(inventory, _player.Inventory);
        CollectionAssert.AreEqual(new[] { _entrance }, _displayedRooms.ToArray());
        _output.Verify(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan), Times.Once());
        _output.Verify(o => o.WriteLine(Success, ConsoleColor.Green), Times.Once());
        _output.Verify(o => o.WriteLine($"You have advanced to level {level + 1}!", ConsoleColor.Green), Times.Once());
        _output.Verify(o => o.WriteLine(Saved, ConsoleColor.Cyan), Times.Once());
        _input.Verify(i => i.ReadKey(), Times.Never());
        VerifySavedOnce();
    }

    [TestMethod]
    public void CompleteDungeon_BeforeSetup_RejectsWithoutPersistence()
    {
        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        VerifyNotSaved();
        VerifyNoSuccessFeedback();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CompleteDungeon_UnclearedDungeon_RejectsWithoutProgression()
    {
        StartSession();
        AddMonster();

        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        Assert.AreEqual(Level, _player.Level);
        VerifyNotSaved();
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void CompleteDungeon_OutsideEntrance_RejectsWithoutProgression()
    {
        StartSession();
        _player.CurrentRoom = _north;

        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        Assert.AreEqual(Level, _player.Level);
        VerifyNotSaved();
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void CompleteDungeon_DeadPlayer_RejectsWithoutProgression()
    {
        StartSession();
        _player.CurrentHealth = 0;

        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        Assert.AreEqual(Level, _player.Level);
        VerifyNotSaved();
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void CompleteDungeon_AfterQuit_RejectsWithoutPersistence()
    {
        StartSession();
        Queue("0. Return to Main Menu");
        Enter();

        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        Assert.AreEqual(Level, _player.Level);
        VerifyNotSaved();
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void CompleteDungeon_AfterCompletion_DoesNotDuplicateProgression()
    {
        StartSession();
        _service.CompleteDungeon();

        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        Assert.AreEqual(Level + 1, _player.Level);
        VerifySavedOnce();
        _output.Verify(o => o.WriteLine(Success, ConsoleColor.Green), Times.Once());
    }

    [TestMethod]
    public void EnterDungeon_ExitBecomesInvalidDuringSelection_RejectsStaleExit()
    {
        StartSession();
        Queue(ExitLabel, "0. Return to Main Menu");
        var menus = 0;
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) =>
        {
            var choice = ResolveMenu(count);
            if (++menus == 1)
                AddMonster();
            return choice;
        });

        Enter();

        Assert.AreEqual(2, menus);
        Assert.IsTrue(OffersExit(_roomMenus[0]));
        Assert.IsFalse(OffersExit(_roomMenus[1]));
        Assert.AreEqual(Level, _player.Level);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        _output.Verify(o => o.WriteLine("The selected action is no longer available.", ConsoleColor.Yellow),
            Times.Once);
        VerifyNotSaved();
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void EnterDungeon_PersistenceFailure_PropagatesAndRejectsRetryWithoutSuccessFeedback()
    {
        StartSession();
        var error = new InvalidOperationException("Database save failed.");
        _players.Setup(p => p.SavePlayerState(_player)).Throws(error);
        Queue(ExitLabel);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        // Completion precedes saving, and LevelUp precedes the DAO call.
        Assert.AreEqual(Level + 1, _player.Level);
        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());
        VerifySavedOnce();
        VerifyNoSuccessFeedback();
        CollectionAssert.AreEqual(new[] { _entrance }, _displayedRooms.ToArray());
    }

    [TestMethod]
    public void CompleteDungeon_CollectsRemainingRewardsBeforeLevelUpAndPersistence()
    {
        StartSession();

        var originalLevel = _player.Level;
        var originalGold = _player.Inventory.Gold;
        var rewardsCollected = false;

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                Assert.AreSame(_player, session.Player);
                Assert.AreSame(_dungeon, session.Dungeon);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(originalLevel, session.Player.Level);
                Assert.AreSame(_entrance, session.Player.CurrentRoom);

                _players.Verify(p => p.SavePlayerState(It.IsAny<Player>()), Times.Never());

                session.Player.Inventory.Gold += 150M;

                rewardsCollected = true;
                _observedSession = session;
            });

        _players.Setup(p => p.SavePlayerState(_player)).Callback<Player>(player =>
        {
            Assert.IsTrue(rewardsCollected);
            Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);
            Assert.AreEqual(originalLevel + 1, player.Level);
            Assert.IsTrue(player.Inventory.Gold > originalGold + 150M);
        });

        _service.CompleteDungeon();

        Assert.IsTrue(rewardsCollected);
        Assert.AreEqual(originalLevel + 1, _player.Level);
        Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);

        VerifySavedOnce();
    }

    [TestMethod]
    public void CompleteDungeon_EmptyMonsterCollection_StillDelegatesRemainingRewardCollection()
    {
        StartSession();

        Assert.AreEqual(0, _dungeon.Monsters.Count);

        _service.CompleteDungeon();

        Assert.AreEqual(Level + 1, _player.Level);
        Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);

        VerifySavedOnce();
    }

    [TestMethod]
    public void CompleteDungeon_DefeatedMonstersWithOutstandingRewards_PassesEntireDungeonSession()
    {
        StartSession();

        var first = AddMonster(alive: false);
        first.IngredientsLooted = false;
        first.TreasureLooted = false;

        var second = AddMonster(alive: false);
        second.IngredientsLooted = false;
        second.TreasureLooted = false;

        _north.Monsters.RemoveAll(m => ReferenceEquals(m, second));
        second.Room = _east;
        _east.Monsters.Add(second);

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                Assert.AreSame(_player, session.Player);
                Assert.AreSame(_dungeon, session.Dungeon);
                Assert.AreSame(_entrance, session.Player.CurrentRoom);
                Assert.IsTrue(session.IsDungeonCleared);

                Assert.AreEqual(2, session.Dungeon.Monsters.Count);
                Assert.IsTrue(session.Dungeon.Monsters.Any(m => ReferenceEquals(m, first)));
                Assert.IsTrue(session.Dungeon.Monsters.Any(m => ReferenceEquals(m, second)));

                _observedSession = session;
            });

        _service.CompleteDungeon();

        VerifySavedOnce();
    }

    [TestMethod]
    public void CompleteDungeon_RewardCollectionFails_LeavesSessionRunningWithoutProgression()
    {
        StartSession();

        var originalLevel = _player.Level;
        var originalGold = _player.Inventory.Gold;
        var originalHealth = _player.CurrentHealth;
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
        Assert.AreEqual(originalLevel, _player.Level);
        Assert.AreEqual(originalGold, _player.Inventory.Gold);
        Assert.AreEqual(originalHealth, _player.CurrentHealth);
        Assert.AreSame(_entrance, _player.CurrentRoom);

        VerifyNotSaved(expectedRewardCollections: 1);
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void CompleteDungeon_RewardCollectionFailsThenSucceeds_AllowsCompletionRetry()
    {
        StartSession();

        var attempts = 0;
        var originalLevel = _player.Level;
        var error = new InvalidOperationException("Temporary reward collection failure.");

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                attempts++;

                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(originalLevel, session.Player.Level);

                _observedSession = session;

                if (attempts == 1)
                    throw error;
            });

        // First attempt fails before completion.
        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon()));

        Assert.AreEqual(ExplorationStatus.Running, _observedSession!.Status);
        Assert.AreEqual(originalLevel, _player.Level);

        VerifyNotSaved(expectedRewardCollections: 1);
        VerifyNoSuccessFeedback();

        // Second attempt succeeds.
        _service.CompleteDungeon();

        Assert.AreEqual(2, attempts);
        Assert.AreEqual(ExplorationStatus.Completed, _observedSession.Status);
        Assert.AreEqual(originalLevel + 1, _player.Level);

        _lootHelper.Verify(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()), Times.Exactly(2));
        _lootHelper.VerifyNoOtherCalls();

        _players.Verify(p => p.SavePlayerState(_player), Times.Once());
        _players.VerifyNoOtherCalls();

        _output.Verify(o => o.WriteLine(Success, ConsoleColor.Green), Times.Once());
        _output.Verify(o => o.WriteLine(Saved, ConsoleColor.Cyan), Times.Once());
    }

    [TestMethod]
    public void CompleteDungeon_RepeatedCompletion_DoesNotCollectRewardsAgain()
    {
        StartSession();

        _service.CompleteDungeon();

        var completedLevel = _player.Level;
        var completedGold = _player.Inventory.Gold;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());
        }

        Assert.AreEqual(completedLevel, _player.Level);
        Assert.AreEqual(completedGold, _player.Inventory.Gold);
        Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);

        VerifySavedOnce();
    }

    [TestMethod]
    public void EnterDungeon_ExitRewardCollectionFails_PropagatesWithoutEndingSession()
    {
        StartSession();

        var error = new InvalidOperationException("Reward collection failed.");

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                _observedSession = session;
                throw error;
            });

        Queue(ExitLabel);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        Assert.AreEqual(ExplorationStatus.Running, _observedSession!.Status);
        Assert.AreEqual(Level, _player.Level);
        Assert.AreEqual(0, _actions.Count);

        CollectionAssert.AreEqual(new[] { _entrance }, _displayedRooms.ToArray());

        VerifyNotSaved(expectedRewardCollections: 1);
        VerifyNoSuccessFeedback();
    }

    [TestMethod]
    public void EnterDungeon_AfterCompletion_DoesNotRestartSession()
    {
        StartSession();
        Queue(ExitLabel);
        Enter();

        var session = _observedSession!;
        Assert.AreEqual(ExplorationStatus.Completed, session.Status);
        var counts = new[]
        {
            _input.Invocations.Count, _output.Invocations.Count, _helper.Invocations.Count,
            _navigation.Invocations.Count, _logger.Invocations.Count
        };

        _service.EnterDungeon();
        _service.EnterDungeon();

        Assert.AreEqual(ExplorationStatus.Completed, session.Status);
        Assert.AreEqual(Level + 1, _player.Level);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        CollectionAssert.AreEqual(counts, new[]
        {
            _input.Invocations.Count, _output.Invocations.Count,
            _helper.Invocations.Count, _navigation.Invocations.Count, _logger.Invocations.Count
        });
        VerifySavedOnce();
    }

    [TestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    public void CompleteDungeon_CollectedEquipment_IsIncludedInPersistedInventory(TestItemType type)
    {
        StartSession();

        var inventory = _player.Inventory;
        inventory.Capacity = 1000M;

        var originalLevel = _player.Level;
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
                Assert.AreEqual(originalLevel, session.Player.Level);

                Assert.IsFalse(inventory.Items.Any(i => ReferenceEquals(i, reward)));

                _players.Verify(p => p.SavePlayerState(It.IsAny<Player>()), Times.Never());

                session.Player.Inventory.AddItem(reward);

                rewardsCollected = true;
                _observedSession = session;
            });

        _players.Setup(p => p.SavePlayerState(_player)).Callback<Player>(player =>
        {
            Assert.IsTrue(rewardsCollected);
            Assert.AreSame(inventory, player.Inventory);

            Assert.AreEqual(originalLevel + 1, player.Level);
            Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);

            Assert.AreEqual(originalItemCount + 1, player.Inventory.Items.Count);

            Assert.AreSame(reward, player.Inventory.Items.Single(i => ReferenceEquals(i, reward)));

            Assert.AreEqual(player.Level, reward.RequiredLevel);
            Assert.IsFalse(reward.IsCore);

            saveObserved = true;
        });

        _service.CompleteDungeon();

        Assert.IsTrue(rewardsCollected);
        Assert.IsTrue(saveObserved);
        Assert.AreEqual(originalLevel + 1, _player.Level);
        Assert.AreSame(inventory, _player.Inventory);

        Assert.AreEqual(originalItemCount + 1, inventory.Items.Count);
        Assert.AreEqual(1, inventory.Items.Count(i => ReferenceEquals(i, reward)));

        VerifySavedOnce();
    }

    [TestMethod]
    public void CompleteDungeon_PreviouslyCollectedEquipment_IsPreservedWithoutDuplication()
    {
        StartSession();

        var inventory = _player.Inventory;
        inventory.Capacity = 1000M;

        var previouslyCollected = CreateItem(
            "Previously Collected Sword", Level, 20, TestItemType.Weapon);

        previouslyCollected.Weight = 1M;
        previouslyCollected.IsCore = false;

        var remainingReward = CreateItem(
            "Dungeon Boss Armor", Level + 1, 30, TestItemType.Armor);

        remainingReward.Weight = 1M;
        remainingReward.IsCore = false;

        inventory.AddItem(previouslyCollected);

        var originalItemCount = inventory.Items.Count;
        var saveObserved = false;

        _lootHelper.Setup(h => h.CollectRemainingRewards(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                Assert.AreSame(inventory, session.Player.Inventory);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);

                Assert.AreEqual(1, inventory.Items.Count(i => ReferenceEquals(i, previouslyCollected)));

                Assert.IsFalse(inventory.Items.Any(i => ReferenceEquals(i, remainingReward)));

                session.Player.Inventory.AddItem(remainingReward);

                _observedSession = session;
            });

        _players.Setup(p => p.SavePlayerState(_player)).Callback<Player>(player =>
        {
            Assert.AreSame(inventory, player.Inventory);
            Assert.AreEqual(Level + 1, player.Level);
            Assert.AreEqual(ExplorationStatus.Completed, _observedSession!.Status);

            Assert.AreEqual(originalItemCount + 1, player.Inventory.Items.Count);

            Assert.AreEqual(1, player.Inventory.Items.Count(i => ReferenceEquals(i, previouslyCollected)));

            Assert.AreEqual(1, player.Inventory.Items.Count(i => ReferenceEquals(i, remainingReward)));

            saveObserved = true;
        });

        _service.CompleteDungeon();

        Assert.IsTrue(saveObserved);
        Assert.AreEqual(originalItemCount + 1, inventory.Items.Count);

        // Repeated completion must not duplicate either reward.
        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        Assert.AreEqual(originalItemCount + 1, inventory.Items.Count);

        Assert.AreEqual(1, inventory.Items.Count(i => ReferenceEquals(i, previouslyCollected)));

        Assert.AreEqual(1, inventory.Items.Count(i => ReferenceEquals(i, remainingReward)));

        Assert.AreEqual(Level + 1, _player.Level);

        VerifySavedOnce();
    }
}