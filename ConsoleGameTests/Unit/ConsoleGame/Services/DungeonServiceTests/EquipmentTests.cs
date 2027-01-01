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
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class EquipmentTests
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
        var merchantHelper = new MerchantHelper(_input.Object, _output.Object, _random.Object, _recipes.Object,
            NullLogger<MerchantHelper>.Instance);
        var recipeMenu = new RecipeMenu(_craftingRecipes.Object, _input.Object, _output.Object);
        var craftingHelper = new CraftingHelper(_output.Object, _input.Object, _craftingRecipes.Object,
            _crafting.Object, recipeMenu);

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
            _configuration.Object, _navigation.Object, _helper.Object, merchantHelper, craftingHelper, equipment,
            combat, Mock.Of<ILootHelper>(), _logger.Object);

        _displayedRooms.Clear();
        _actions.Clear();
        _roomMenus.Clear();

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
        _roomMenus.Clear();

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int count, bool _) => ResolveSelection(count));
    }


    private int ResolveSelection(int count)
    {
        var lines = _output.Invocations
            .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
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

    [TestMethod]
    public void EnterDungeon_EntranceOffersEquipmentWithoutOpeningMenu()
    {
        StartSession();
        RoomAction(QuitRoom);

        Enter();

        Assert.IsTrue(HasOption(_roomMenus.Single(), EquipmentAction));
        _output.Verify(o => o.WriteLine(EquipmentMenu, ConsoleColor.Cyan), Times.Never());
    }

    [TestMethod]
    public void EnterDungeon_NonEntranceRoomDoesNotOfferEquipment()
    {
        StartSession();
        ArrangeMoveNorth();
        RoomAction(MoveAction);
        RoomAction(QuitRoom);

        Enter();

        Assert.IsTrue(HasOption(_roomMenus[0], EquipmentAction));
        Assert.IsFalse(HasOption(_roomMenus[1], EquipmentAction));
        VerifyRooms(_entrance, _north);
    }

    [TestMethod]
    public void EnterDungeon_SelectEquipment_OpensMenuAndRedisplaysSameRoomExactlyOnce()
    {
        StartSession();
        var health = _player.CurrentHealth;
        var gold = _player.AvailableGold();
        var inventory = _player.Inventory;
        OpenAndCloseEquipment();
        RoomAction(QuitRoom);

        Enter();

        _output.Verify(o => o.WriteLine(EquipmentMenu, ConsoleColor.Cyan), Times.Once());
        _output.Verify(o => o.WriteLine(QuitEquipment, ConsoleColor.Yellow), Times.Once());
        _output.Verify(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan), Times.Exactly(2));
        VerifyRooms(_entrance, _entrance);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreSame(inventory, _player.Inventory);
        Assert.AreEqual(health, _player.CurrentHealth);
        Assert.AreEqual(gold, _player.AvailableGold());
        _input.Verify(i => i.ReadKey(), Times.Never());
        _navigation.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_EquipmentThenMove_ContinuesExploringSameDungeon()
    {
        StartSession();
        ArrangeMoveNorth();
        OpenAndCloseEquipment();
        RoomAction(MoveAction);
        RoomAction(QuitRoom);

        Enter();

        VerifyRooms(_entrance, _entrance, _north);
        Assert.AreSame(_north, _player.CurrentRoom);
        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Once());
    }

    [TestMethod]
    public void EnterDungeon_RepeatedEquipmentInteractions_UseSameRuntimePlayerAndItem()
    {
        StartSession();
        var weapon = GiveWeapon();
        SelectItem("Select an item to equip", weapon);
        _input.Setup(i => i.SelectItem("Select an item to unequip", It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns((string _, List<Item> offered, string? _) =>
            {
                Assert.IsTrue(weapon.IsEquipped());
                Assert.AreSame(weapon, offered.Single(i => i.Id == weapon.Id));
                Assert.IsTrue(_player.Equipment.Contains(weapon));
                return weapon;
            });
        RoomAction(EquipmentAction);
        EquipmentActionSelect("Equip Item");
        EquipmentActionSelect(QuitEquipment);
        RoomAction(EquipmentAction);
        EquipmentActionSelect("Unequip Item");
        EquipmentActionSelect(QuitEquipment);
        RoomAction(QuitRoom);

        Enter();

        VerifyRooms(_entrance, _entrance, _entrance);
        Assert.IsFalse(weapon.IsEquipped());
        Assert.IsFalse(_player.Equipment.Contains(weapon));
        Assert.IsTrue(_player.Inventory.Items.Contains(weapon));
        _input.Verify(i => i.SelectItem("Select an item to equip", It.IsAny<List<Item>>(), It.IsAny<string?>()),
            Times.Once());
        _input.Verify(i => i.SelectItem("Select an item to unequip", It.IsAny<List<Item>>(), It.IsAny<string?>()),
            Times.Once());
    }

    [TestMethod]
    public void EnterDungeon_EquipmentMenu_ClearsBeforeOpeningAndBeforeRedisplay()
    {
        StartSession();
        OpenAndCloseEquipment();
        RoomAction(QuitRoom);

        Enter();

        var calls = _output.Invocations.ToList();
        var clears = calls.Select((call, index) => (call, index))
            .Where(x => x.call.Method.Name == nameof(IOutputManager.Clear)).Select(x => x.index).ToArray();
        var equipment = calls.FindIndex(i =>
            i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0 &&
            Equals(i.Arguments[0], EquipmentMenu));
        var roomMenus = calls.Select((call, index) => (call, index))
            .Where(x => x.call.Method.Name == nameof(IOutputManager.WriteLine) && x.call.Arguments.Count > 0 &&
                        Equals(x.call.Arguments[0], NavigationMenu))
            .Select(x => x.index).ToArray();
        Assert.AreEqual(2, roomMenus.Length);
        Assert.AreEqual(2, clears.Length);
        Assert.IsTrue(roomMenus[0] < clears[0] && clears[0] < equipment, "Clear before equipment management.");
        Assert.IsTrue(equipment < clears[1] && clears[1] < roomMenus[1], "Clear before returning to exploration.");
    }

    [TestMethod]
    public void EnterDungeon_EquipSelectionCancelled_ReturnsWithoutChangingEquipment()
    {
        StartSession();
        var weapon = GiveWeapon();
        _input.Setup(i => i.SelectItem("Select an item to equip", It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns((Item?)null);
        RoomAction(EquipmentAction);
        EquipmentActionSelect("Equip Item");
        EquipmentActionSelect(QuitEquipment);
        RoomAction(QuitRoom);

        Enter();

        Assert.IsFalse(weapon.IsEquipped());
        _output.Verify(o => o.WriteLine("\nEquipment selection cancelled.", ConsoleColor.Yellow), Times.Once());
        VerifyRooms(_entrance, _entrance);
    }

    [TestMethod]
    public void EnterDungeon_LethalEquipmentCurse_HandlesDeathWithoutRedisplayingRoom()
    {
        StartSession();
        var weapon = ArrangeFatalCurse();

        Enter();

        Assert.IsTrue(_player.CurrentHealth <= 0);
        Assert.IsTrue(weapon.IsEquipped());
        Assert.IsFalse(weapon.IsCursed());
        VerifyRooms(_entrance);
        _output.Verify(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan), Times.Once());
        _output.Verify(o => o.WriteLine(EquipmentMenu, ConsoleColor.Cyan), Times.Once());
        _output.Verify(o => o.WriteLine("You have died! Your dungeon expedition is over.", ConsoleColor.Red),
            Times.Once());
        _output.Verify(o => o.WriteLine("Press any key to continue...", ConsoleColor.Gray), Times.Once());
        _input.Verify(i => i.ReadKey(), Times.Once());
        Assert.AreSame(_entrance, _player.CurrentRoom);
    }

    [TestMethod]
    public void EnterDungeon_UnexpectedEquipmentException_PropagatesWithoutRedisplay()
    {
        StartSession();
        GiveWeapon();
        var error = new InvalidOperationException("Unexpected equipment selection failure.");
        _input.Setup(i => i.SelectItem("Select an item to equip", It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Throws(error);
        RoomAction(EquipmentAction);
        EquipmentActionSelect("Equip Item");

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        VerifyRooms(_entrance);
        _input.Verify(i => i.ReadKey(), Times.Never());
        _players.VerifyNoOtherCalls();
        _navigation.VerifyNoOtherCalls();
    }
}