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
using ConsoleGameEntities.Models.Rules;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class NavigationTests
{
    private const int Level = 10;
    private const string NavigationMenu = "\n=== Room Actions ===";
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
    
    private Monster AddLivingMonster(Room room)
    {
        var monster = MonsterDefinitionRules.Create(ThreatLevel.Low);
        monster.CurrentHealth = 50;
        monster.Room = room;

        room.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);

        return monster;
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

            var menuStart = Array.FindLastIndex(lines, line => line == NavigationMenu);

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

    private void VerifyRoomSequence(params Room[] rooms)
    {
        CollectionAssert.AreEqual(rooms, _displayedRooms.ToArray());
    }

    private void VerifyMenuCount(int count)
    {
        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true), Times.Exactly(count));
        _output.Verify(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan), Times.Exactly(count));

        _output.Verify(o => o.WriteLine(
            It.Is<string>(line => line.EndsWith(". Move to Another Room", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Exactly(count));

        _output.Verify(o => o.WriteLine("0. Return to Main Menu", ConsoleColor.Yellow), Times.Exactly(count));
    }

    private void VerifyEntranceCount(int count)
        => _helper.Verify(h => h.DisplayEntrance(_dungeon.Merchant.GetMerchantName()), Times.Exactly(count));

    private void VerifyMoveCount(int count)
        => _helper.Verify(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()), Times.Exactly(count));

    #region Entry and quit

    [TestMethod]
    public void EnterDungeon_BeforeSuccessfulSetup_ThrowsWithoutInteraction()
    {
        var error = Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon());

        Assert.AreEqual("A dungeon session must be initialized before entering the dungeon.", error.Message);
        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _helper.VerifyNoOtherCalls();
        _navigation.VerifyNoOtherCalls();
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    [DataRow(false, 10, "Olympian")]
    [DataRow(true, 15, "Beast")]
    public void EnterDungeon_UsesActualDungeonLevelAndTheme(bool familyTheme, int level, string theme)
    {
        StartSession(familyTheme, level);
        AddLivingMonster(_north);
        QueueMenu(MenuOptions.Quit);

        _service.EnterDungeon();

        _output.Verify(o => o.WriteLine(
            $"\nYou have successfully entered the level {level} {theme} dungeon!",
            ConsoleColor.Green), Times.Once);

        _output.Verify(o => o.Display(), Times.Once);

        VerifyRoomSequence(_entrance);
        VerifyEntranceCount(1);
        VerifyMenuCount(1);
        VerifyMoveCount(0);

        _navigation.VerifyNoOtherCalls();
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_ImmediateQuit_DoesNotMoveClearOrSave()
    {
        StartSession();
        QueueMenu(MenuOptions.Quit);

        var inventory = _player.Inventory;
        var health = _player.CurrentHealth;
        var gold = inventory.Gold;

        _service.EnterDungeon();

        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreSame(inventory, _player.Inventory);
        Assert.AreEqual(health, _player.CurrentHealth);
        Assert.AreEqual(gold, inventory.Gold);
        VerifyRoomSequence(_entrance);
        VerifyMenuCount(1);
        VerifyMoveCount(0);
        _output.Verify(o => o.Clear(), Times.Never);
        _input.VerifyNoOtherCalls();
        _navigation.VerifyNoOtherCalls();
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_EntryMessageDisplayedBeforeRoomAndMenu()
    {
        StartSession();
        AddLivingMonster(_north);

        var events = new List<string>();

        _output.Setup(o => o.WriteLine("\nYou have successfully entered the level 10 Olympian dungeon!", ConsoleColor.Green))
            .Callback(() => events.Add("Entry"));

        _output.Setup(o => o.Display()).Callback(() => events.Add("Display"));
        _helper.Setup(h => h.DisplayCurrentRoom(_entrance)).Callback(() => events.Add("Room"));
        _helper.Setup(h => h.DisplayEntrance(It.IsAny<string>())).Callback(() => events.Add("Entrance"));
        _output.Setup(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan)).Callback(() => events.Add("Menu"));

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns(() =>
            {
                events.Add("Input");
                return 0;
            });

        _service.EnterDungeon();

        CollectionAssert.AreEqual(
            new[] { "Entry", "Display", "Room", "Entrance", "Menu", "Input" },
            events);
    }

    #endregion

    #region Movement loop

    [TestMethod]
    public void EnterDungeon_MoveThenQuit_DelegatesMovementAndRedisplaysNewRoom()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North"));

        _service.EnterDungeon();

        Assert.AreSame(_north, _player.CurrentRoom);
        Assert.IsNotNull(_observedSession);
        Assert.AreEqual(ExplorationStatus.Quit, _observedSession.Status);
        VerifyRoomSequence(_entrance, _north);
        VerifyEntranceCount(1);
        VerifyMenuCount(2);
        VerifyMoveCount(1);
        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Once);
        _navigation.VerifyNoOtherCalls();
        _output.Verify(o => o.Clear(), Times.Once);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_MultipleMoves_UsesSameSessionAndLatestRoom()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Move, MenuOptions.Move, MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North"), new Move("East"), new Move("West"), new Move("South"));

        _service.EnterDungeon();

        VerifyRoomSequence(_entrance, _north, _east, _north, _entrance);
        VerifyEntranceCount(2);
        VerifyMenuCount(5);
        VerifyMoveCount(4);
        foreach (var direction in new[] { "North", "East", "West", "South" })
            _navigation.Verify(n => n.ChangeCurrentRoom(_observedSession!, direction), Times.Once);
        _navigation.VerifyNoOtherCalls();
        _output.Verify(o => o.Clear(), Times.Exactly(4));
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, _observedSession!.Status);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_MovementCancelled_RedisplaysSameRoomWithoutClearing()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Quit);
        _helper.Setup(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>())).Returns(false);

        _service.EnterDungeon();

        VerifyRoomSequence(_entrance, _entrance);
        VerifyEntranceCount(2);
        VerifyMenuCount(2);
        VerifyMoveCount(1);
        _navigation.VerifyNoOtherCalls();
        _output.Verify(o => o.Clear(), Times.Never);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_MovementRejected_RedisplaysSameRoomWithoutClearing()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North", false));

        _service.EnterDungeon();

        VerifyRoomSequence(_entrance, _entrance);
        VerifyMenuCount(2);
        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Once);
        _output.Verify(o => o.Clear(), Times.Never);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, _observedSession!.Status);
        VerifyNoSetupOrPersistence();
        
        VerifyEntranceCount(2);
        VerifyMoveCount(1);
        _navigation.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_RejectedMoveThenSuccessfulMove_ClearsOnlyOnSuccess()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North", false), new Move("North"));

        _service.EnterDungeon();

        VerifyRoomSequence(_entrance, _entrance, _north);
        VerifyMenuCount(3);
        VerifyMoveCount(2);
        _output.Verify(o => o.Clear(), Times.Once);
        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Exactly(2));
        Assert.AreSame(_north, _player.CurrentRoom);
    }

    [TestMethod]
    public void EnterDungeon_SuccessfulMovement_ClearsBeforeDisplayingDestination()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North"));

        var events = new List<string>();
        _helper.Setup(h => h.DisplayCurrentRoom(It.IsAny<Room>()))
            .Callback<Room>(r => events.Add(r.Name));
        _output.Setup(o => o.Clear()).Callback(() => events.Add("Clear"));

        _service.EnterDungeon();

        CollectionAssert.AreEqual(new[] { "Entrance", "Clear", "North Room" }, events);
    }

    [TestMethod]
    public void EnterDungeon_LivingMonstersInOtherRooms_DoesNotPreventMovement()
    {
        StartSession();
        var monster = AddLivingMonster(_east);
        QueueMenu(MenuOptions.Move, MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North"), new Move("South"));

        _service.EnterDungeon();

        VerifyRoomSequence(_entrance, _north, _entrance);
        VerifyMenuCount(3);
        VerifyMoveCount(2);
        VerifyEntranceCount(2);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreEqual(50, monster.CurrentHealth);
        Assert.AreSame(monster, _east.Monsters.Single());
        Assert.AreSame(monster, _dungeon.Monsters.Single());
        Assert.AreEqual(ExplorationStatus.Quit, _observedSession!.Status);
        _navigation.Verify(n => n.CleanUpDeadMonsters(It.IsAny<DungeonSession>()), Times.Never);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_MoveIntoHostileRoom_RestrictsMenuToAttackAndQuit()
    {
        StartSession();
        var monster = AddLivingMonster(_north);
        ArrangeMoves(new Move("North"));
        var menus = 0;
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) =>
        {
            var lines = _output.Invocations
                .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
                .Select(i => i.Arguments[0]).OfType<string>().ToArray();
            var menu = lines.Skip(Array.FindLastIndex(lines, line => line == NavigationMenu) + 1).ToArray();
            if (++menus == 1)
            {
                Assert.AreSame(_entrance, _player.CurrentRoom);
                return Enumerable.Range(1, count).Single(i => menu.Contains($"{i}. Move to Another Room"));
            }

            Assert.AreEqual(2, menus);
            Assert.AreSame(_north, _player.CurrentRoom);
            Assert.AreEqual(1, count);
            CollectionAssert.AreEqual(new[] { "1. Fight Monsters", "0. Return to Main Menu" }, menu);
            return 0;
        });

        _service.EnterDungeon();

        Assert.AreEqual(2, menus);
        VerifyRoomSequence(_entrance, _north);
        VerifyMoveCount(1);
        VerifyEntranceCount(1);
        Assert.AreEqual(50, monster.CurrentHealth);
        Assert.AreEqual(ExplorationStatus.Quit, _observedSession!.Status);
        _navigation.Verify(n => n.ChangeCurrentRoom(_observedSession, "North"), Times.Once);
        _navigation.VerifyNoOtherCalls();
        VerifyNoSetupOrPersistence();
    }

    #endregion

    #region Death and failures

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void EnterDungeon_DeadPlayer_EndsBeforeDisplayingNavigation(int health)
    {
        StartSession();
        _player.CurrentHealth = health;
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

        _service.EnterDungeon();

        VerifyRoomSequence();
        VerifyMenuCount(0);
        VerifyMoveCount(0);
        _helper.VerifyNoOtherCalls();
        _navigation.VerifyNoOtherCalls();
        VerifyDeath();
        _output.Verify(o => o.Display(), Times.Exactly(2));
        _output.Verify(o => o.Clear(), Times.Once);
    }

    [TestMethod]
    public void EnterDungeon_PlayerDiesDuringMovement_EndsBeforeNextRoomDisplay()
    {
        StartSession();
        QueueMenu(MenuOptions.Move);
        ArrangeMoves(new Move("North"));
        _navigation.Setup(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"))
            .Returns((DungeonSession session, string _) =>
            {
                _observedSession = session;
                session.Player.CurrentRoom = _north;
                session.Player.CurrentHealth = 0;
                return true;
            });
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

        _service.EnterDungeon();

        VerifyRoomSequence(_entrance);
        VerifyMenuCount(1);
        Assert.AreEqual(ExplorationStatus.PlayerDead, _observedSession!.Status);
        VerifyDeath();
        _output.Verify(o => o.Clear(), Times.Exactly(2));
        
        VerifyMoveCount(1);

        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Once);
        _navigation.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_MissingCurrentRoom_ThrowsBeforeNavigation()
    {
        StartSession();
        _player.CurrentRoom = null;

        var error = Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon());

        Assert.AreEqual("Current room is null.", error.Message);
        VerifyRoomSequence();
        _input.VerifyNoOtherCalls();
        _helper.VerifyNoOtherCalls();
        _navigation.VerifyNoOtherCalls();
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_RoomDisplayThrows_PropagatesWithoutRequestingInput()
    {
        StartSession();
        var error = new InvalidOperationException("Unable to display room.");
        _helper.Setup(h => h.DisplayCurrentRoom(_entrance)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        _input.VerifyNoOtherCalls();
        VerifyMoveCount(0);
        _navigation.VerifyNoOtherCalls();
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_NavigationInputThrows_PropagatesWithoutMoving()
    {
        StartSession();
        var error = new InvalidOperationException("Input unavailable.");

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        VerifyRoomSequence(_entrance);
        VerifyMoveCount(0);
        _navigation.VerifyNoOtherCalls();
        _output.Verify(o => o.Clear(), Times.Never);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_MovementThrows_PropagatesWithoutClearingOrSaving()
    {
        StartSession();
        QueueMenu(MenuOptions.Move);
        ArrangeMoves(new Move("North"));
        var error = new InvalidOperationException("Unable to resolve room.");
        _navigation.Setup(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North")).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        VerifyRoomSequence(_entrance);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        _output.Verify(o => o.Clear(), Times.Never);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_NewSetupAfterQuit_StartsAtNewEntrance()
    {
        StartSession();
        QueueMenu(MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North"));

        _service.EnterDungeon();

        var oldPlayer = _player;
        var oldRoom = _north;
        var oldSession = _observedSession;

        StartSession(familyTheme: true, level: 15, playerId: 43);
        QueueMenu(MenuOptions.Quit);
        _service.EnterDungeon();

        Assert.AreNotSame(oldPlayer, _player);
        Assert.AreSame(oldRoom, oldPlayer.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, oldSession!.Status);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        VerifyRoomSequence(_entrance);
        VerifyNoSetupOrPersistence();
    }

    private void VerifyDeath()
    {
        _output.Verify(o => o.WriteLine(DeathMessage, ConsoleColor.Red), Times.Once);
        _output.Verify(o => o.WriteLine("Press any key to continue...", ConsoleColor.Gray), Times.Once);
        _input.Verify(i => i.ReadKey(), Times.Once);
        VerifyNoSetupOrPersistence();
    }

    #endregion
    
    [TestMethod]
    public void EnterDungeon_ClearedDungeon_DisplaysCompletionNoticeOnlyOnce()
    {
        StartSession();

        QueueMenu(MenuOptions.Move, MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North"), new Move("South"));

        _service.EnterDungeon();

        _output.Verify(o => o.WriteLine(
            "You have cleared the dungeon of monsters. Congratulations!",
            ConsoleColor.Green), Times.Once);

        _output.Verify(o => o.WriteLine(
            "Return to the entrance when you are ready to exit the dungeon.",
            ConsoleColor.Cyan), Times.Once);

        _output.Verify(o => o.Display(), Times.Exactly(2));

        Assert.IsNotNull(_observedSession);
        Assert.IsTrue(_observedSession.DungeonCompletionNotice);
        Assert.AreEqual(ExplorationStatus.Quit, _observedSession.Status);

        VerifyRoomSequence(_entrance, _north, _entrance);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_LivingMonstersRemain_DoesNotDisplayCompletionNotice()
    {
        StartSession();
        AddLivingMonster(_north);

        QueueMenu(MenuOptions.Move, MenuOptions.Quit);
        ArrangeMoves(new Move("North"));

        _service.EnterDungeon();

        _output.Verify(o => o.WriteLine(
            "You have cleared the dungeon of monsters. Congratulations!",
            ConsoleColor.Green), Times.Never);

        _output.Verify(o => o.WriteLine(
            "Return to the entrance when you are ready to exit the dungeon.",
            ConsoleColor.Cyan), Times.Never);

        Assert.IsNotNull(_observedSession);
        Assert.IsFalse(_observedSession.DungeonCompletionNotice);

        VerifyRoomSequence(_entrance, _north);
        VerifyNoSetupOrPersistence();
    }

    #region Map browsing and terminal re-entry

    private DungeonSession ActiveSession() =>
        (DungeonSession)typeof(DungeonService).GetField("_session",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(_service)!;

    [TestMethod]
    public void EnterDungeon_ViewMap_DelegatesCurrentRoomToNavigationHelper()
    {
        StartSession();
        AddLivingMonster(_east);
        ArrangeMoves(new Move("North"));
        QueueMenu(MenuOptions.Move, MenuOptions.ViewMap, MenuOptions.Quit);
        _helper.Setup(h => h.BrowseMap(_north));

        _service.EnterDungeon();

        _helper.Verify(h => h.BrowseMap(_north), Times.Once);
        _helper.Verify(h => h.BrowseMap(It.IsAny<Room>()), Times.Once);
        VerifyRoomSequence(_entrance, _north, _north);
        VerifyMoveCount(1);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_ViewMap_ReturnsToSameRoomAndSession()
    {
        StartSession();
        AddLivingMonster(_east);
        var session = ActiveSession();
        _helper.Setup(h => h.BrowseMap(_entrance)).Callback(() =>
        {
            Assert.AreSame(session, ActiveSession());
            Assert.AreEqual(ExplorationStatus.Running, session.Status);
            Assert.AreSame(_entrance, _player.CurrentRoom);
        });
        QueueMenu(MenuOptions.ViewMap, MenuOptions.Quit);

        _service.EnterDungeon();

        Assert.AreSame(session, ActiveSession());
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, session.Status);
        VerifyRoomSequence(_entrance, _entrance);
        VerifyMenuCount(2);
        _helper.Verify(h => h.BrowseMap(_entrance), Times.Once);
    }

    [TestMethod]
    public void EnterDungeon_ViewMap_DoesNotResetRestStatus()
    {
        StartSession();
        AddLivingMonster(_east);
        var session = ActiveSession();
        var allowance = session.MaxRestCount;
        _player.CurrentHealth = 1;
        _helper.Setup(h => h.BrowseMap(_entrance)).Callback(() =>
        {
            Assert.IsTrue(session.HasRested);
            Assert.AreEqual(1, session.RestCount);
        });
        QueueMenu(MenuOptions.Rest, MenuOptions.ViewMap, MenuOptions.Quit);

        _service.EnterDungeon();

        Assert.IsTrue(session.HasRested);
        Assert.AreEqual(1, session.RestCount);
        Assert.AreEqual(allowance, session.MaxRestCount);
        Assert.AreEqual(_player.MaxHealth, _player.CurrentHealth);
        _output.Verify(o => o.WriteLine(It.Is<string>(line => line.EndsWith(". Rest", StringComparison.Ordinal)), ConsoleColor.Yellow), Times.Once);
        _helper.Verify(h => h.BrowseMap(_entrance), Times.Once);
    }

    [TestMethod]
    public void EnterDungeon_ViewMap_DoesNotMovePlayerOrSave()
    {
        StartSession();
        AddLivingMonster(_east);
        var gold = _player.Inventory.Gold;
        var health = _player.CurrentHealth;
        var level = _player.Level;
        var inventory = _player.Inventory;
        _helper.Setup(h => h.BrowseMap(_entrance));
        QueueMenu(MenuOptions.ViewMap, MenuOptions.Quit);

        _service.EnterDungeon();

        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreSame(inventory, _player.Inventory);
        Assert.AreEqual(gold, inventory.Gold);
        Assert.AreEqual(health, _player.CurrentHealth);
        Assert.AreEqual(level, _player.Level);
        VerifyMoveCount(0);
        _navigation.VerifyNoOtherCalls();
        _helper.Verify(h => h.BrowseMap(_entrance), Times.Once);
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_ViewMapThrows_PropagatesWithoutEndingSession()
    {
        StartSession();
        AddLivingMonster(_east);
        var session = ActiveSession();
        var error = new InvalidOperationException("Map browsing failed.");
        _helper.Setup(h => h.BrowseMap(_entrance)).Throws(error);
        QueueMenu(MenuOptions.ViewMap);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        Assert.AreSame(session, ActiveSession());
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        VerifyRoomSequence(_entrance);
        VerifyMenuCount(1);
        VerifyMoveCount(0);
        _helper.Verify(h => h.BrowseMap(_entrance), Times.Once);
        _navigation.VerifyNoOtherCalls();
        VerifyNoSetupOrPersistence();
    }

    [TestMethod]
    public void EnterDungeon_AfterQuit_DoesNotRestartSession()
    {
        StartSession();
        AddLivingMonster(_east);
        QueueMenu(MenuOptions.Quit);
        _service.EnterDungeon();
        AssertTerminalReentryIsSilent(ExplorationStatus.Quit);
    }

    [TestMethod]
    public void EnterDungeon_AfterPlayerDeath_DoesNotRestartSession()
    {
        StartSession();
        _player.CurrentHealth = 0;
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));
        _service.EnterDungeon();
        AssertTerminalReentryIsSilent(ExplorationStatus.PlayerDead);
    }

    private void AssertTerminalReentryIsSilent(ExplorationStatus status)
    {
        var session = ActiveSession();
        var room = _player.CurrentRoom;
        Assert.AreEqual(status, session.Status);
        var counts = new[] { _input.Invocations.Count, _output.Invocations.Count, _helper.Invocations.Count,
            _navigation.Invocations.Count, _logger.Invocations.Count };

        _service.EnterDungeon();

        Assert.AreSame(session, ActiveSession());
        Assert.AreSame(room, _player.CurrentRoom);
        Assert.AreEqual(status, session.Status);
        CollectionAssert.AreEqual(counts, new[] { _input.Invocations.Count, _output.Invocations.Count,
            _helper.Invocations.Count, _navigation.Invocations.Count, _logger.Invocations.Count });
        VerifyNoSetupOrPersistence();
    }

    #endregion

}