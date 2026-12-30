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
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests.DungeonServiceLoggingTests;

[TestClass]
public class EquipmentLoggingTests
{
    private const int Level = 10;
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string EquipmentMenu = "\n=== Equipment Management ===";
    private const string EquipmentAction = "Manage Equipment";
    private const string MoveAction = "Move to Another Room";
    private const string QuitRoom = "0. Return to Main Menu";
    private const string QuitEquipment = "0. Back";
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
    private Mock<ILogger<EquipmentHelper>> _equipmentLogger = null!;
    private Mock<ICraftingService> _crafting = null!;
    private Mock<IRecipeDao> _craftingRecipes = null!;
    private Mock<IRecipeDao> _recipes = null!;
    private Mock<IItemFactory> _items = null!;
    private Mock<IRandomProvider> _random = null!;
    private DungeonService _service = null!;
    private Player _player = null!;
    private Dungeon _dungeon = null!;
    private Room _entrance = null!;
    private Room _north = null!;

    private readonly List<Room> _displayedRooms = [];
    private readonly Queue<(string Menu, string Label)> _actions = new();
    private readonly List<string> _entranceNames = [];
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
        _equipmentLogger = new Mock<ILogger<EquipmentHelper>>();
        _equipmentLogger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        _crafting = new Mock<ICraftingService>(MockBehavior.Strict);
        _craftingRecipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        _recipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        _items = new Mock<IItemFactory>(MockBehavior.Strict);
        _random = new Mock<IRandomProvider>();
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _recipes.Setup(r => r.GetAllRecipes()).Returns([]);
        _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Returns([]);
        _items.Setup(f => f.CreateMerchantItems(It.IsAny<int>())).Returns(() => new List<Item>());
        var merchantHelper = new MerchantHelper(_input.Object, _output.Object, _random.Object, _recipes.Object, NullLogger<MerchantHelper>.Instance);
        var recipeMenu = new RecipeMenu(_craftingRecipes.Object, _input.Object, _output.Object);
        var craftingHelper = new CraftingHelper(_output.Object, _input.Object, _craftingRecipes.Object, _crafting.Object, recipeMenu);

        var playerHelper = new PlayerHelper(_input.Object, _output.Object, _players.Object, _archetypes.Object,
            NullLogger<PlayerHelper>.Instance);
        var equipment = new EquipmentHelper(_input.Object, _output.Object, _equipmentLogger.Object);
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
            _configuration.Object, _navigation.Object, _helper.Object, merchantHelper, craftingHelper, equipment, combat, Mock.Of<ILootHelper>(), _logger.Object);

        _displayedRooms.Clear();
        _actions.Clear();
        _entranceNames.Clear();
        _roomMenus.Clear();

        _helper.Setup(h => h.DisplayCurrentRoom(It.IsAny<Room>()))
            .Callback<Room>(room => _displayedRooms.Add(room));
        _helper.Setup(h => h.DisplayEntrance(It.IsAny<string>())).Callback<string>(name => _entranceNames.Add(name));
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
        _player.Inventory.Gold = 10m;
        _player.Inventory.Capacity = 100m;

        _entrance = new Room("Entrance", "The dungeon entrance.");
        _north = new Room("North Room", "A room to the north.");
        _entrance.North = _north;
        _north.South = _entrance;
        var east = new Room("East Room", "A room east of the north room.");
        _north.East = east;
        east.West = _north;

        var configuration = new DungeonConfiguration(level, familyTheme ? null : MythosType.Olympian,
            familyTheme ? CreatureFamily.Beast : null, DungeonSize.Small, DungeonBalance.Balanced);

        _dungeon = new Dungeon(_random.Object);
        _dungeon.SetParameters(configuration.Level, configuration.Size, configuration.Balance,
            configuration.Mythos, configuration.Family);
        _dungeon.Rooms = [_entrance, _north, east];
        _dungeon.Monsters = [];
        _dungeon.Merchant = new Merchant(_items.Object);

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
        _equipmentLogger.Invocations.Clear();
        _crafting.Invocations.Clear();
        _craftingRecipes.Invocations.Clear();
        _items.Invocations.Clear();
        _recipes.Invocations.Clear();
        _random.Invocations.Clear();
        _helper.Invocations.Clear();
        _navigation.Invocations.Clear();
        _displayedRooms.Clear();
        _actions.Clear();
        _entranceNames.Clear();
        _roomMenus.Clear();

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) => ResolveSelection(count));
    }


    private int ResolveSelection(int count)
    {
        var lines = _output.Invocations.Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
            .Select(i => i.Arguments[0]).OfType<string>().ToArray();
        var start = Array.FindLastIndex(lines, line => line == NavigationMenu || line == EquipmentMenu);
        Assert.IsTrue(start >= 0, "No action menu was displayed.");
        var menu = lines[start];
        var options = lines.Skip(start + 1).ToArray();
        if (menu == NavigationMenu)
            _roomMenus.Add(options);

        Assert.IsTrue(_actions.Count > 0, "Unexpected additional menu.");
        var action = _actions.Dequeue();
        Assert.AreEqual(action.Menu, menu, "Unexpected menu context.");
        if (action.Label == QuitRoom || action.Label == QuitEquipment)
        {
            CollectionAssert.Contains(options, action.Label);
            return 0;
        }

        var matching = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {action.Label}")).ToArray();
        Assert.AreEqual(1, matching.Length, $"Expected one option for {action.Label}.");
        return matching.Single();
    }

    private void RoomAction(string label) => _actions.Enqueue((NavigationMenu, label));
    private void EquipmentActionSelect(string label) => _actions.Enqueue((EquipmentMenu, label));

    private void ArrangeMoveNorth()
    {
        _helper.Setup(h => h.TryMoveRoom(_player, It.IsAny<Func<string, bool>>()))
            .Returns((IPlayer _, Func<string, bool> changeRoom) => changeRoom("North"));
        _navigation.Setup(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"))
            .Returns((DungeonSession session, string _) =>
            {
                Assert.AreSame(_dungeon, session.Dungeon);
                Assert.AreSame(_player, session.Player);
                session.Player.CurrentRoom = _north;
                return true;
            });
    }

    private void Enter()
    {
        _service.EnterDungeon();
        Assert.AreEqual(0, _actions.Count, "Not all scripted menu choices were consumed.");
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
        _configuration.VerifyNoOtherCalls();
        _scaling.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
        _crafting.VerifyNoOtherCalls();
        _craftingRecipes.VerifyNoOtherCalls();
    }

    private static bool HasOption(string[] options, string label)
        => options.Any(line => line.EndsWith($". {label}", StringComparison.Ordinal));

    private void VerifyRooms(params Room[] rooms)
        => CollectionAssert.AreEqual(rooms, _displayedRooms.ToArray());

    private Weapon GiveWeapon(string name = "Dungeon Sword", bool cursed = false)
    {
        var weapon = new Weapon
        {
            Id = 81, Name = name, RequiredLevel = 1, Durability = 20,
            DamageType = DamageType.Martial, AttackPower = 10, Weight = 1m, Value = 20m
        };
        if (cursed)
            weapon.Curse();
        _player.Inventory.AddItem(weapon);
        return weapon;
    }

    private void SelectItem(string prompt, Item item)
    {
        _input.Setup(i => i.SelectItem(prompt, It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns((string _, List<Item> offered, string? _) =>
            {
                Assert.IsTrue(offered.Any(candidate => ReferenceEquals(candidate, item)));
                Assert.IsTrue(_player.Inventory.Items.Any(candidate => ReferenceEquals(candidate, item)));
                Assert.AreSame(_entrance, _player.CurrentRoom);
                return item;
            });
    }

    private void OpenAndCloseEquipment()
    {
        RoomAction(EquipmentAction);
        EquipmentActionSelect(QuitEquipment);
    }

    private Weapon ArrangeFatalCurse()
    {
        var weapon = GiveWeapon("Cursed Dungeon Sword", cursed: true);
        _player.CurrentHealth = 1;
        SelectItem("Select an item to equip", weapon);
        RoomAction(EquipmentAction);
        EquipmentActionSelect("Equip Item");
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));
        return weapon;
    }

    private const string Entered = "Entering initialized dungeon session.";
    private const string Ended = "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Session status: {SessionStatus}, Dungeon: {DungeonLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";

    private sealed record LogEntry(LogLevel Level, string Template, Dictionary<string, object?> Properties, Exception? Exception);

    private static List<LogEntry> Logs<T>(Mock<ILogger<T>> logger)
        => logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log)).Select(i =>
        {
            var properties = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value);
            var template = (string)properties["{OriginalFormat}"]!;
            properties.Remove("{OriginalFormat}");
            return new LogEntry((LogLevel)i.Arguments[0], template, properties, i.Arguments[3] as Exception);
        }).ToList();

    private static void Check(List<LogEntry> logs, string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        var matching = logs.Where(l => l.Template == template).ToArray();
        Assert.AreEqual(1, matching.Length, template);
        var entry = matching.Single();
        Assert.AreEqual(level, entry.Level);
        Assert.IsNull(entry.Exception);
        foreach (var (key, expected) in properties)
        {
            Assert.IsTrue(entry.Properties.TryGetValue(key, out var actual), key);
            Assert.AreEqual(expected, actual, key);
        }
    }

    private void CheckTerminalLog(ExplorationStatus status = ExplorationStatus.Quit)
    {
        Check(Logs(_logger), Ended, LogLevel.Information,
            ("PlayerName", _player.Name), ("PlayerId", _player.Id), ("SessionStatus", status),
            ("DungeonLevel", _dungeon.Level), ("PlayerLevel", _player.Level), ("CurrentHealth", _player.CurrentHealth));
        var lifecycle = Logs(_logger).Where(l => l.Template == Entered || l.Template == Ended).Select(l => l.Template).ToArray();
        CollectionAssert.AreEqual(new[] { Entered, Ended }, lifecycle);
    }


    private const string Opened = "Player {PlayerName} opened equipment management. Equipped items: {EquippedItemCount}";
    private const string Closed = "Player {PlayerName} exited equipment management. Equipped items: {EquippedItemCount}";
    private const string Equipped = "Player {PlayerName} equipped item {ItemName}. Item ID: {ItemId}, Durability: {Durability}, Equipped items: {EquippedItemCount}";

    private void CheckActiveSession()
    {
        Check(Logs(_logger), Entered, LogLevel.Information);
        Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));
    }

    [TestMethod]
    public void EnterDungeon_EquipmentMenuDisplayed_EntryAndEquipmentOpenAlreadyLogged()
    {
        StartSession();
        OpenAndCloseEquipment();
        RoomAction(QuitRoom);
        _output.Setup(o => o.WriteLine(EquipmentMenu, ConsoleColor.Cyan)).Callback(() =>
        {
            CheckActiveSession();
            Check(Logs(_equipmentLogger), Opened, LogLevel.Debug, ("PlayerName", _player.Name), ("EquippedItemCount", _player.Equipment.Count));
            Assert.IsFalse(Logs(_equipmentLogger).Any(l => l.Template == Closed));
        });

        Enter();

        CheckTerminalLog();
        Check(Logs(_equipmentLogger), Closed, LogLevel.Debug, ("PlayerName", _player.Name), ("EquippedItemCount", _player.Equipment.Count));
    }

    [TestMethod]
    public void EnterDungeon_EquipmentTransaction_LogsSuccessWithoutEndingSession()
    {
        StartSession();
        var weapon = GiveWeapon();
        SelectItem("Select an item to equip", weapon);
        RoomAction(EquipmentAction);
        EquipmentActionSelect("Equip Item");
        EquipmentActionSelect(QuitEquipment);
        RoomAction(QuitRoom);
        _output.Setup(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan)).Callback(() =>
        {
            CheckActiveSession();
        });

        Enter();

        CheckTerminalLog();
        Check(Logs(_equipmentLogger), Equipped, LogLevel.Debug, ("PlayerName", _player.Name),
            ("ItemName", weapon.Name), ("ItemId", weapon.Id), ("EquippedItemCount", _player.Equipment.Count));
        Check(Logs(_equipmentLogger), Closed, LogLevel.Debug, ("EquippedItemCount", _player.Equipment.Count));
        Assert.IsTrue(weapon.IsEquipped());
    }

    [TestMethod]
    public void EnterDungeon_MultipleEquipmentInteractions_OnlyOneDungeonTermination()
    {
        StartSession();
        for (var i = 0; i < 3; i++)
            OpenAndCloseEquipment();
        RoomAction(QuitRoom);

        Enter();

        CheckTerminalLog();
        var encounters = Logs(_equipmentLogger).Where(l => l.Template == Opened || l.Template == Closed).ToArray();
        CollectionAssert.AreEqual(new[] { Opened, Closed, Opened, Closed, Opened, Closed }, encounters.Select(l => l.Template).ToArray());
        Assert.IsTrue(encounters.All(l => l.Level == LogLevel.Debug && Equals(l.Properties["PlayerName"], _player.Name)));
    }

    [TestMethod]
    public void EnterDungeon_LethalEquipmentCurse_LogsPlayerDeathExactlyOnceBeforePause()
    {
        StartSession();
        var weapon = ArrangeFatalCurse();
        _input.Setup(i => i.ReadKey()).Returns(() =>
        {
            CheckTerminalLog(ExplorationStatus.PlayerDead);
            Assert.IsTrue(_player.CurrentHealth <= 0);
            return new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false);
        });

        Enter();

        CheckTerminalLog(ExplorationStatus.PlayerDead);
        Check(Logs(_equipmentLogger), Opened, LogLevel.Debug, ("PlayerName", _player.Name));
        Assert.IsFalse(Logs(_equipmentLogger).Any(l => l.Template == Closed || l.Template == Equipped));
        Assert.IsTrue(weapon.IsEquipped());
        _input.Verify(i => i.ReadKey(), Times.Once());
        VerifyRooms(_entrance);
    }

    [TestMethod]
    public void EnterDungeon_UnexpectedEquipmentException_LogsEntryButNotSessionTermination()
    {
        StartSession();
        GiveWeapon();
        var error = new InvalidOperationException("Unexpected equipment failure.");
        _input.Setup(i => i.SelectItem("Select an item to equip", It.IsAny<List<Item>>(), It.IsAny<string?>())).Throws(error);
        RoomAction(EquipmentAction);
        EquipmentActionSelect("Equip Item");

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        CheckActiveSession();
        Check(Logs(_equipmentLogger), Opened, LogLevel.Debug, ("PlayerName", _player.Name));
        Assert.IsFalse(Logs(_equipmentLogger).Any(l => l.Template == Closed || l.Template == Equipped));
        VerifyRooms(_entrance);
    }
}