using System.Reflection;
using ConsoleGame.Factories.Interfaces;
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
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class RestTests
{
    private const int Level = 10;
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string Wake = "You wake up feeling refreshed and ready to take on the world!";
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerHelper> _players = null!;
    private Mock<IRoomNavigationHelper> _helper = null!;
    private Mock<IRoomNavigationService> _navigation = null!;
    private Mock<ILootHelper> _loot = null!;
    private DungeonService _service = null!;
    private DungeonSession _session = null!;
    private Player _player = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Dungeon _dungeon = null!;
    private readonly List<Room> _displayed = [];
    private readonly List<string[]> _menus = [];

    [TestInitialize]
    public void Initialize()
    {
        _input = new(MockBehavior.Strict);
        _output = new();
        _players = new(MockBehavior.Strict);
        _helper = new(MockBehavior.Strict);
        _navigation = new(MockBehavior.Strict);
        _loot = new(MockBehavior.Strict);
        var io = new Mock<IIoManager>(MockBehavior.Strict);
        io.SetupGet(i => i.InputManager).Returns(_input.Object);
        io.SetupGet(i => i.OutputManager).Returns(_output.Object);
        var scaling = new Mock<IMonsterScalingProfileService>(MockBehavior.Strict);
        var factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        var config = new Mock<IDungeonConfigurationHelper>(MockBehavior.Strict);

        var definition = CreateArchetype("Dungeon Warrior", ArchetypeType.Martial, 30);
        definition.Id = 7;
        definition.IsCore = true;
        _player = new Player
        {
            Id = 42,
            Name = "Dungeon Hero",
            ArchetypeId = definition.Id,
            Archetype = definition.CreateRuntimeArchetype(1)
        };
        _player.Initialize();
        while (_player.Level < Level)
            _player.LevelUp();

        _entrance = new Room("Entrance", "The dungeon entrance.");
        _north = new Room("North Room", "A room to the north.");
        var east = new Room("East Room", "A room to the east.");
        _entrance.North = _north;
        _north.South = _entrance;
        _north.East = east;
        east.West = _north;

        var configuration = new DungeonConfiguration(Level, MythosType.Olympian, null, DungeonSize.Small, DungeonBalance.Balanced);
        _dungeon = new Dungeon(Mock.Of<IRandomProvider>());
        _dungeon.SetParameters(configuration.Level, configuration.Size, configuration.Balance, configuration.Mythos, configuration.Family);
        _dungeon.Rooms = [_entrance, _north, east]; // Three rooms provide one rest.
        var monster = MonsterDefinitionRules.Create(ThreatLevel.Low);
        monster.CurrentHealth = 50;
        monster.Room = east;
        east.Monsters.Add(monster);
        _dungeon.Monsters = [monster];
        _dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());
        var profile = new MonsterScalingProfile(20M, 60);

        _players.Setup(p => p.InitializeDungeonPlayer()).Returns(_player);
        config.Setup(c => c.EstablishDungeonConfiguration(_player)).Returns(configuration);
        config.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Returns(true);
        scaling.Setup(s => s.CreateProfile(_player)).Returns(profile);
        factory.Setup(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            profile, It.IsAny<ArchetypeType>(), configuration.Mythos, configuration.Family)).Returns(_dungeon);

        _service = new DungeonService(io.Object, _players.Object, scaling.Object, factory.Object, config.Object,
            _navigation.Object, _helper.Object, new Mock<IMerchantHelper>(MockBehavior.Strict).Object,
            new Mock<ICraftingHelper>(MockBehavior.Strict).Object, new Mock<IEquipmentHelper>(MockBehavior.Strict).Object,
            new Mock<ICombatHelper>(MockBehavior.Strict).Object, _loot.Object, NullLogger<DungeonService>.Instance);

        _displayed.Clear();
        _menus.Clear();
        _helper.Setup(h => h.DisplayCurrentRoom(It.IsAny<Room>())).Callback<Room>(room => _displayed.Add(room));
        _helper.Setup(h => h.DisplayEntrance(It.IsAny<string>()));
        Assert.IsTrue(_service.SetUpDungeon());
        _session = (DungeonSession)typeof(DungeonService).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_service)!;
        Assert.AreEqual(1, _session.MaxRestCount);
        _player.CurrentHealth = 1;
        _players.Invocations.Clear();
        _output.Invocations.Clear();
    }

    private void QueueActions(Action<string>? beforeAction, params string[] actions)
    {
        var queue = new Queue<string>(actions);
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) =>
        {
            var lines = _output.Invocations
                .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
                .Select(i => i.Arguments[0]).OfType<string>().ToArray();
            var start = Array.FindLastIndex(lines, line => line == NavigationMenu);
            Assert.IsTrue(start >= 0);
            var menu = lines.Skip(start + 1).ToArray();
            _menus.Add(menu);
            Assert.IsTrue(queue.Count > 0, "Unexpected additional menu.");
            var action = queue.Dequeue();
            var selection = action == "Quit" ? 0 : Enumerable.Range(1, count).Single(i => menu.Contains($"{i}. {action}"));
            if (action == "Quit")
                CollectionAssert.Contains(menu, "0. Return to Main Menu");
            beforeAction?.Invoke(action);
            return selection;
        });
    }

    private void QueueActions(params string[] actions) => QueueActions(null, actions);

    private static bool OffersRest(string[] menu) => menu.Any(line => line.EndsWith(". Rest", StringComparison.Ordinal));

    private void VerifyNoPersistence()
    {
        _players.VerifyNoOtherCalls();
        _loot.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_Rest_HealsPlayerAndConsumesOneRest()
    {
        QueueActions(action =>
        {
            if (action != "Quit") return;
            Assert.AreEqual(_player.MaxHealth, _player.CurrentHealth);
            Assert.IsTrue(_session.HasRested);
            Assert.AreEqual(1, _session.RestCount);
            Assert.IsFalse(_session.CanRest());
        }, "Rest", "Quit");

        _service.EnterDungeon();

        Assert.AreEqual(_player.MaxHealth, _player.CurrentHealth);
        Assert.AreEqual(1, _session.RestCount);
        Assert.AreEqual(1, _session.MaxRestCount);
        _output.Verify(o => o.WriteLine(Wake, ConsoleColor.Green), Times.Once);
        _output.Verify(o => o.WriteLine("Rests remaining: 0/1", ConsoleColor.Cyan), Times.Once);
        VerifyNoPersistence();
    }

    [TestMethod]
    public void EnterDungeon_Rest_ResumesAtSameEntrance()
    {
        QueueActions("Rest", "Quit");

        _service.EnterDungeon();

        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Quit, _session.Status);
        CollectionAssert.AreEqual(new[] { _entrance, _entrance }, _displayed.ToArray());
        _helper.Verify(h => h.TryMoveRoom(It.IsAny<IPlayer>(), It.IsAny<Func<string, bool>>()), Times.Never);
        _navigation.VerifyNoOtherCalls();
        Assert.AreEqual(2, _menus.Count);
        Assert.IsTrue(OffersRest(_menus[0]));
        Assert.IsFalse(OffersRest(_menus[1]));
    }

    [TestMethod]
    public void EnterDungeon_Rest_DoesNotPersistRuntimeProgress()
    {
        var inventory = _player.Inventory;
        var gold = inventory.Gold;
        QueueActions("Rest", "Quit");

        _service.EnterDungeon();

        Assert.AreEqual(_player.MaxHealth, _player.CurrentHealth);
        Assert.AreEqual(Level, _player.Level);
        Assert.AreSame(inventory, _player.Inventory);
        Assert.AreEqual(gold, inventory.Gold);
        VerifyNoPersistence();
    }

    [TestMethod]
    public void EnterDungeon_MoveAfterRest_ResetsRoomRestRestrictionWithoutRestoringAllowance()
    {
        var directions = new Queue<string>(["North", "South"]);
        _helper.Setup(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()))
            .Returns((IPlayer _, Func<string, bool> move) => move(directions.Dequeue()));
        _navigation.Setup(n => n.ChangeCurrentRoom(_session, It.IsAny<string>()))
            .Returns((DungeonSession session, string direction) =>
            {
                if (direction == "North")
                    Assert.IsTrue(session.HasRested);
                else
                    Assert.IsFalse(session.HasRested);
                session.Player.CurrentRoom = session.Player.CurrentRoom!.GetConnections()[direction];
                return true;
            });
        QueueActions("Rest", "Move to Another Room", "Move to Another Room", "Quit");

        _service.EnterDungeon();

        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.IsFalse(_session.HasRested);
        Assert.AreEqual(1, _session.RestCount);
        Assert.AreEqual(1, _session.MaxRestCount);
        Assert.AreEqual(0, directions.Count);
        CollectionAssert.AreEqual(new[] { _entrance, _entrance, _north, _entrance }, _displayed.ToArray());
        Assert.IsFalse(OffersRest(_menus[^1]));
        _navigation.Verify(n => n.ChangeCurrentRoom(_session, "North"), Times.Once);
        _navigation.Verify(n => n.ChangeCurrentRoom(_session, "South"), Times.Once);
        VerifyNoPersistence();
    }

    [TestMethod]
    public void EnterDungeon_ExhaustedRestAllowance_DoesNotOfferRest()
    {
        _session.Rest();
        _session.ResetRestStatus();
        _player.CurrentHealth = 1;
        Assert.IsFalse(_session.HasRested);
        Assert.AreEqual(_session.MaxRestCount, _session.RestCount);
        Assert.IsFalse(_session.CanRest());
        QueueActions("Quit");

        _service.EnterDungeon();

        Assert.IsFalse(OffersRest(_menus.Single()));
        Assert.AreEqual(1, _player.CurrentHealth);
        Assert.AreEqual(1, _session.RestCount);
        _output.Verify(o => o.WriteLine(Wake, ConsoleColor.Green), Times.Never);
        VerifyNoPersistence();
    }

    [TestMethod]
    public void EnterDungeon_StaleRestSelection_RejectsUnavailableRest()
    {
        QueueActions(action =>
        {
            if (action != "Rest") return;
            // The selected menu action becomes stale before the service dispatches it.
            _session.Rest();
            _player.CurrentHealth = 1;
            Assert.IsFalse(_session.CanRest());
        }, "Rest", "Quit");

        _service.EnterDungeon();

        Assert.AreEqual(1, _session.RestCount);
        Assert.AreEqual(1, _player.CurrentHealth);
        Assert.AreEqual(ExplorationStatus.Quit, _session.Status);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.IsTrue(OffersRest(_menus[0]));
        Assert.IsFalse(OffersRest(_menus[1]));
        _output.Verify(o => o.WriteLine("The selected action is no longer available.", ConsoleColor.Yellow), Times.Once);
        _output.Verify(o => o.WriteLine(Wake, ConsoleColor.Green), Times.Never);
        _output.Verify(o => o.Clear(), Times.Never);
        VerifyNoPersistence();
    }
}
