using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Services.DungeonServiceTests;

// Integration boundary: real PlayerHelper, SQLite DAOs, scaling, DungeonService,
// RoomNavigationHelper, RoomNavigationService, and MapManager. A fixed dungeon
// and confirmed configuration replace procedural generation and its menus,
// which are exercised by the setup/factory integration suites.
// MerchantHelper is supplied as a real dependency, but merchant interactions
// are exercised separately by the merchant integration suite.
[TestClass]
public class NavigationIntegrationTests
{
    private const int Level = 10;
    private const string DirectionPrompt = "Select a direction to move";
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string Fountain = "\tThere is a water fountain with a patch of moss next to it.";

    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IRecipeDao> _recipes = null!;
    private PlayerHelper _playerHelper = null!;
    private DungeonService _service = null!;
    private Player _runtimePlayer = null!;
    private int _savedPlayerId;
    private int _archetypeId;
    private Dungeon _dungeon = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Room _east = null!;
    private Room _west = null!;

    private readonly List<string[]> _offeredDirections = [];
    private readonly List<string[]> _offeredLabels = [];
    private readonly Queue<MenuOptions> _menus = new();
    private readonly Queue<Func<List<string>, string?>> _selections = new();

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();

        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        _configuration = new Mock<IDungeonConfigurationHelper>(MockBehavior.Strict);
        _itemFactory = new Mock<IItemFactory>();
        _random = new Mock<IRandomProvider>();
        _recipes = new Mock<IRecipeDao>(MockBehavior.Strict);

        var io = new Mock<IIoManager>(MockBehavior.Strict);
        io.SetupGet(i => i.InputManager).Returns(_input.Object);
        io.SetupGet(i => i.OutputManager).Returns(_output.Object);

        var archetypeDao = new ArchetypeDao(_context);

        _playerHelper = new PlayerHelper(_input.Object, _output.Object, new PlayerDao(_context),
            archetypeDao, NullLogger<PlayerHelper>.Instance);

        var scaling = new MonsterScalingProfileService(archetypeDao, new(0M));
        var map = new MapManager(_output.Object, _input.Object);
        var navigation = new RoomNavigationService(NullLogger<RoomNavigationService>.Instance);
        var navigationHelper = new RoomNavigationHelper(io.Object, map);

        var merchantHelper = new MerchantHelper(
            _input.Object, _output.Object, _random.Object, _recipes.Object,
            NullLogger<MerchantHelper>.Instance);
        
        var craftingRecipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        var craftingService = new Mock<ICraftingService>(MockBehavior.Strict);

        var recipeMenu = new RecipeMenu(
            craftingRecipes.Object, _input.Object, _output.Object);

        var crafting = new CraftingHelper(
            _output.Object, _input.Object, craftingRecipes.Object,
            craftingService.Object, recipeMenu);
        
        var merchant = new MerchantHelper(_input.Object, _output.Object, _random.Object, _recipes.Object, NullLogger<MerchantHelper>.Instance);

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
        _service = new DungeonService(io.Object, _playerHelper, scaling, _factory.Object,
            _configuration.Object, navigation, navigationHelper, merchant, crafting, equipmentHelper, combat, Mock.Of<ILootHelper>(), NullLogger<DungeonService>.Instance);

        

        SeedCharacter();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Fixtures

    private GameContext NewContext()
        => new(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);

    private void SeedCharacter()
    {
        var definition = CreateArchetype("Integration Warrior", ArchetypeType.Martial, 30);
        definition.IsCore = true;
        definition.AttackBonus = 10m;
        definition.DefenseBonus = 5m;
        definition.ResistanceBonus = 4m;
        definition.Speed = 3m;
        definition.Skills.Add(CreateSkill("Warrior Strike", TestSkillType.Martial));
        var ultimate = CreateSkill("Warrior Ultimate", TestSkillType.Ultimate);
        ultimate.RequiredLevel = 3;
        definition.Skills.Add(ultimate);

        _context.Archetypes.Add(definition);
        _context.SaveChanges();
        _archetypeId = definition.Id;

        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Navigation Hero");
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> choices, Func<Archetype, string> display, string prompt,
                Func<Archetype, ConsoleColor>? color) => choices.Single(a => a.Id == _archetypeId));

        // Persist an existing character using the real player initialization and save path.
        var player = _playerHelper.InitializePlayer(true)
            ?? throw new AssertFailedException("Unable to initialize saved player fixture.");

        while (player.Level < Level)
            player.LevelUp();

        _playerHelper.SavePlayer(player);
        _savedPlayerId = player.Id;
        _context.ChangeTracker.Clear();
        _input.Reset();
    }

    private void StartSession(bool familyTheme = false)
    {
        _input.Reset();
        _configuration.Reset();
        _factory.Reset();

        var configuration = new DungeonConfiguration(Level, familyTheme ? null : MythosType.Olympian,
            familyTheme ? CreatureFamily.Beast : null, DungeonSize.Small, DungeonBalance.Balanced);

        _entrance = new Room("Entrance", "The dungeon entrance.");
        _north = new Room("North Room", "A room north of the entrance.");
        _east = new Room("East Room", "A room east of the north room.");
        _west = new Room("West Room", "A room west of the entrance.");

        _entrance.North = _north;
        _north.South = _entrance;
        _north.East = _east;
        _east.West = _north;
        _entrance.West = _west;
        _west.East = _entrance;

        _dungeon = new Dungeon(_random.Object);
        _dungeon.SetParameters(configuration.Level, configuration.Size, configuration.Balance,
            configuration.Mythos, configuration.Family);
        _dungeon.Rooms = [_entrance, _north, _east, _west];
        _dungeon.Monsters = [];
        _dungeon.Merchant = new Merchant(_itemFactory.Object);

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> choices, Func<Player, string> display, string prompt,
                Func<Player, ConsoleColor>? color) => choices.Single(p => p.Id == _savedPlayerId));

        _configuration.Setup(c => c.EstablishDungeonConfiguration(It.IsAny<IPlayer>()))
            .Returns((IPlayer player) =>
            {
                Assert.IsInstanceOfType<Player>(player);
                _runtimePlayer = (Player)player;
                Assert.AreEqual(_savedPlayerId, player.Id);
                Assert.AreEqual(Level, player.Level);
                return configuration;
            });
        _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Returns(true);

        _factory.Setup(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            It.IsAny<MonsterScalingProfile>(), configuration.Mythos, configuration.Family)).Returns(_dungeon);

        Assert.IsTrue(_service.SetUpDungeon());
        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        Assert.IsTrue(_entrance.Visited());

        Assert.IsFalse(_north.Visited());
        Assert.IsFalse(_east.Visited());
        Assert.IsFalse(_west.Visited());

        Assert.AreEqual(1, _dungeon.Rooms.Count(r => r.Visited()));
        Assert.AreEqual(EntityState.Detached, _context.Entry(_runtimePlayer).State);

        _input.Reset();
        _output.Invocations.Clear();
        _factory.Invocations.Clear();
        _configuration.Invocations.Clear();
        _random.Invocations.Clear();
        _itemFactory.Invocations.Clear();
        _recipes.Invocations.Clear();

        _offeredDirections.Clear();
        _offeredLabels.Clear();
        _menus.Clear();
        _selections.Clear();

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int optionCount, bool _) =>
            {
                Assert.IsTrue(_menus.Count > 0, "Unexpected additional navigation menu.");

                return ResolveMenuSelection(_menus.Dequeue(), optionCount);
            });

        _input.Setup(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                DirectionPrompt,
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> options, Func<string, string> display, string prompt,
                Func<string, ConsoleColor>? color) =>
            {
                var room = _runtimePlayer.CurrentRoom!;
                var connections = room.GetConnections();
                var labels = options.Select(display).ToArray();

                CollectionAssert.AreEquivalent(connections.Keys.ToArray(), options.ToArray());

                CollectionAssert.AreEquivalent(
                    connections.Select(c => $"{c.Key} - {(c.Value.Visited() ? c.Value.Name : "???")}").ToArray(),
                    labels);

                _offeredDirections.Add(options.ToArray());
                _offeredLabels.Add(labels);

                Assert.IsTrue(_selections.Count > 0, "Unexpected direction selection.");

                return _selections.Dequeue()(options);
            });
    }
    
    private int ResolveMenuSelection(MenuOptions choice, int optionCount)
    {
        var messages = WrittenLines();

        var menuStart = messages.FindLastIndex(message =>
            message.Text == NavigationMenu && message.Color == ConsoleColor.Cyan);

        Assert.IsTrue(menuStart >= 0, "No navigation menu was displayed.");

        var menuLines = messages.Skip(menuStart + 1)
            .Where(message => message.Color == ConsoleColor.Yellow)
            .Select(message => message.Text)
            .ToArray();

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
    }
    
    private List<string[]> RenderedMapRoomCells()
    {
        var frames = new List<string[]>();
        var pending = new List<string>();

        foreach (var invocation in _output.Invocations)
        {
            if (invocation.Arguments.Count == 0 ||
                invocation.Arguments[0] is not string text)
            {
                continue;
            }

            if (invocation.Method.Name == nameof(IOutputManager.Write) &&
                text.StartsWith("[", StringComparison.Ordinal))
            {
                pending.Add(text);
            }

            if (invocation.Method.Name == nameof(IOutputManager.WriteLine) &&
                text.StartsWith("* Current room: ", StringComparison.Ordinal))
            {
                frames.Add(pending.ToArray());
                pending.Clear();
            }
        }

        return frames;
    }

    private void QueueRoute(params string?[] directions)
    {
        foreach (var direction in directions)
        {
            _menus.Enqueue(MenuOptions.Move);
            _selections.Enqueue(_ => direction);
        }

        _menus.Enqueue(MenuOptions.Quit);
    }

    private void EnterAndAssertInputConsumed()
    {
        _service.EnterDungeon();

        Assert.AreEqual(0, _menus.Count, "Expected menu choices were not consumed.");
        Assert.AreEqual(0, _selections.Count, "Expected direction choices were not consumed.");

        _factory.VerifyNoOtherCalls();
        _configuration.VerifyNoOtherCalls();
        _itemFactory.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
        _recipes.VerifyNoOtherCalls();
    }

    private void AssertDisplayedRooms(params Room[] expected)
    {
        var messages = WrittenLines();
        var roomDescriptions = messages.Where(m => m.Color == ConsoleColor.Cyan &&
            m.Text.StartsWith("You are now in ", StringComparison.Ordinal)).Select(m => m.Text).ToArray();
        var mapLegends = messages.Where(m => m.Color == ConsoleColor.Green &&
            m.Text.StartsWith("* Current room: ", StringComparison.Ordinal)).Select(m => m.Text).ToArray();

        CollectionAssert.AreEqual(expected.Select(r => $"You are now in {r.Name}.").ToArray(), roomDescriptions);
        CollectionAssert.AreEqual(expected.Select(r => $"* Current room: {r.Name}").ToArray(), mapLegends);

        // Every map legend must precede the corresponding textual room description.
        var orderedRoomEvents = messages.Where(m =>
            (m.Color == ConsoleColor.Green && m.Text.StartsWith("* Current room: ", StringComparison.Ordinal)) ||
            (m.Color == ConsoleColor.Cyan && m.Text.StartsWith("You are now in ", StringComparison.Ordinal)))
            .Select(m => m.Text).ToArray();
        var expectedEvents = expected.SelectMany(r => new[] { $"* Current room: {r.Name}", $"You are now in {r.Name}." }).ToArray();
        CollectionAssert.AreEqual(expectedEvents, orderedRoomEvents);
    }

    private sealed record WrittenLine(string Text, ConsoleColor Color);

    private List<WrittenLine> WrittenLines() => _output.Invocations
        .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count == 2 &&
            i.Arguments[0] is string && i.Arguments[1] is ConsoleColor)
        .Select(i => new WrittenLine((string)i.Arguments[0], (ConsoleColor)i.Arguments[1]))
        .ToList();

    private void AssertEntranceDisplays(int count)
    {
        _output.Verify(o => o.WriteLine(Fountain, ConsoleColor.Cyan), Times.Exactly(count));
        _output.Verify(o => o.WriteLine(
            $"\t{_dungeon.Merchant.GetMerchantName()} is sitting across the fountain, examining something shiny.",
            ConsoleColor.Cyan), Times.Exactly(count));
    }

    private void AssertMenuCount(int count)
    {
        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true), Times.Exactly(count));
        _output.Verify(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan), Times.Exactly(count));
        _output.Verify(o => o.WriteLine("0. Return to Main Menu", ConsoleColor.Yellow), Times.Exactly(count));
    }

    private Monster AddMonster(Room room, string name, int health, bool fullyLooted)
    {
        var monster = MonsterDefinitionRules.Create(ThreatLevel.Low);
        monster.Name = name;
        monster.CurrentHealth = health;
        monster.IngredientsLooted = fullyLooted;
        monster.TreasureLooted = fullyLooted;
        monster.Room = room;

        room.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);

        return monster;
    }

    private record SavedState(int Id, string Name, int Level, int MaxHealth, int InventoryId,
        decimal Gold, int ItemCount);

    private SavedState ReadSavedState()
    {
        using var db = NewContext();
        var player = db.Players.AsNoTracking().Include(p => p.Inventory).ThenInclude(i => i.Items)
            .Single(p => p.Id == _savedPlayerId);

        return new SavedState(player.Id, player.Name, player.Level, player.MaxHealth,
            player.Inventory.Id, player.Inventory.Gold, player.Inventory.Items.Count);
    }

    #endregion

    #region Integration scenarios

    [TestMethod]
    [DataRow(false, "Olympian")]
    [DataRow(true, "Beast")]
    public void EnterDungeon_ImmediateQuit_DisplaysCorrectThemeEntranceAndMap(bool familyTheme, string theme)
    {
        StartSession(familyTheme);
        QueueRoute();

        EnterAndAssertInputConsumed();

        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        AssertDisplayedRooms(_entrance);
        AssertEntranceDisplays(1);
        AssertMenuCount(1);
        Assert.AreEqual(0, _offeredDirections.Count);
        _output.Verify(o => o.WriteLine($"\nYou have successfully entered the level {Level} {theme} dungeon!",
            ConsoleColor.Green), Times.Once);
    }

    [TestMethod]
    public void EnterDungeon_RoundTripThroughConnectedRooms_UpdatesPlayerAndMapEachTime()
    {
        StartSession();
        QueueRoute("North", "East", "West", "South", "West", "East");

        EnterAndAssertInputConsumed();

        AssertDisplayedRooms(_entrance, _north, _east, _north, _entrance, _west, _entrance);
        AssertEntranceDisplays(3);
        AssertMenuCount(7);
        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);

        CollectionAssert.AreEquivalent(new[] { "North", "West" }, _offeredDirections[0]);
        CollectionAssert.AreEquivalent(new[] { "South", "East" }, _offeredDirections[1]);
        CollectionAssert.AreEquivalent(new[] { "West" }, _offeredDirections[2]);
        CollectionAssert.AreEquivalent(new[] { "East" }, _offeredDirections[5]);
        Assert.AreEqual(6, _offeredDirections.Count);
        
        Assert.IsTrue(_dungeon.Rooms.All(r => r.Visited()));
    }

    [TestMethod]
    public void EnterDungeon_CancelDirectionThenMove_RedisplaysOriginThenDestination()
    {
        StartSession();
        QueueRoute(null, "North");

        EnterAndAssertInputConsumed();

        Assert.AreSame(_north, _runtimePlayer.CurrentRoom);
        AssertDisplayedRooms(_entrance, _entrance, _north);
        AssertEntranceDisplays(2);
        AssertMenuCount(3);

        _output.Verify(o => o.WriteLine("Movement cancelled. You remain in Entrance.", ConsoleColor.Yellow), Times.Once);
    }

    [TestMethod]
    public void EnterDungeon_DisconnectedRoom_OmitsMovementOptionAndAllowsQuit()
    {
        StartSession();

        // Intentionally disconnect the entrance before the room is displayed.
        _entrance.North = null;
        _entrance.West = null;
        _north.South = null;
        _west.East = null;

        QueueRoute();

        EnterAndAssertInputConsumed();

        AssertDisplayedRooms(_entrance);
        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        Assert.AreEqual(0, _entrance.GetConnections().Count);

        AssertMenuCount(1);
        AssertEntranceDisplays(1);
        Assert.AreEqual(0, _offeredDirections.Count);
        Assert.AreEqual(0, _offeredLabels.Count);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(line => line.EndsWith(". Move to Another Room", StringComparison.Ordinal)),
            ConsoleColor.Yellow), Times.Never);

        _output.Verify(o => o.Clear(), Times.Never);

        Assert.AreEqual(1, _dungeon.Rooms.Count(r => r.Visited()));
    }

    [TestMethod]
    public void EnterDungeon_StaleSelection_RejectsMovementAndAllowsRetry()
    {
        StartSession();

        _menus.Enqueue(MenuOptions.Move);
        _menus.Enqueue(MenuOptions.Move);
        _menus.Enqueue(MenuOptions.Quit);

        _selections.Enqueue(_ =>
        {
            _entrance.North = null;
            _north.South = null;
            return "North";
        });

        _selections.Enqueue(options =>
        {
            CollectionAssert.AreEqual(new[] { "West" }, options.ToArray());
            return "West";
        });

        EnterAndAssertInputConsumed();

        Assert.AreSame(_west, _runtimePlayer.CurrentRoom);
        AssertDisplayedRooms(_entrance, _entrance, _west);
        AssertMenuCount(3);

        _output.Verify(o => o.WriteLine("The selected direction (North) is no longer available.",
            ConsoleColor.Yellow), Times.Once);

        Assert.IsTrue(_entrance.Visited());
        Assert.IsTrue(_west.Visited());

        Assert.IsFalse(_north.Visited());
        Assert.IsFalse(_east.Visited());
    }

    [TestMethod]
    public void EnterDungeon_MonstersAndLootFlagsRemainUnchangedDuringExploration()
    {
        StartSession();
        var living = AddMonster(_north, "Living Goblin", 50, fullyLooted: false);
        var defeated = AddMonster(_north, "Defeated Goblin", 0, fullyLooted: true);

        var health = _runtimePlayer.CurrentHealth;
        var gold = _runtimePlayer.Inventory.Gold;
        var inventory = _runtimePlayer.Inventory;

        QueueRoute("North");

        EnterAndAssertInputConsumed();

        AssertDisplayedRooms(_entrance, _north);
        Assert.AreSame(_north, _runtimePlayer.CurrentRoom);
        Assert.AreSame(inventory, _runtimePlayer.Inventory);
        Assert.AreEqual(health, _runtimePlayer.CurrentHealth);
        Assert.AreEqual(gold, inventory.Gold);

        Assert.AreEqual(2, _north.Monsters.Count);
        Assert.AreEqual(2, _dungeon.Monsters.Count);
        Assert.AreSame(living, _north.Monsters[0]);
        Assert.AreSame(defeated, _north.Monsters[1]);
        Assert.AreSame(living, _dungeon.Monsters[0]);
        Assert.AreSame(defeated, _dungeon.Monsters[1]);
        Assert.AreEqual(50, living.CurrentHealth);
        Assert.AreEqual(0, defeated.CurrentHealth);
        Assert.IsFalse(living.IngredientsLooted);
        Assert.IsFalse(living.TreasureLooted);
        Assert.IsTrue(defeated.IngredientsLooted);
        Assert.IsTrue(defeated.TreasureLooted);
    }

    [TestMethod]
    public void EnterDungeon_QuitFromNonEntranceRoom_DoesNotPersistRuntimeChanges()
    {
        var before = ReadSavedState();
        StartSession();
        QueueRoute("North");

        // Introduce an unsaved runtime-only change to prove quitting does not
        // write the detached dungeon character back to the SQLite database.
        _runtimePlayer.Name = "Unsaved Dungeon Name";

        EnterAndAssertInputConsumed();

        Assert.AreSame(_north, _runtimePlayer.CurrentRoom);
        Assert.AreEqual("Unsaved Dungeon Name", _runtimePlayer.Name);
        Assert.AreEqual(before, ReadSavedState());
        Assert.AreEqual(EntityState.Detached, _context.Entry(_runtimePlayer).State);
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
        
        Assert.IsTrue(_entrance.Visited());
        Assert.IsTrue(_north.Visited());
        Assert.IsFalse(_east.Visited());
        Assert.IsFalse(_west.Visited());
    }

    [TestMethod]
    public void EnterDungeon_DeadPlayer_DoesNotRenderMapRequestMovementOrPersist()
    {
        var before = ReadSavedState();
        StartSession();
        _runtimePlayer.Name = "Unsaved Dead Hero";
        _runtimePlayer.CurrentHealth = 0;
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

        EnterAndAssertInputConsumed();

        AssertDisplayedRooms();
        AssertMenuCount(0);
        _input.Verify(i => i.ReadKey(), Times.Once);
        _output.Verify(o => o.WriteLine("You have died! Your dungeon expedition is over.", ConsoleColor.Red), Times.Once);
        Assert.AreEqual(before, ReadSavedState());
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
        
        Assert.AreEqual(1, _dungeon.Rooms.Count(r => r.Visited()));
    }

    [TestMethod]
    public void EnterDungeon_NewSessionAfterQuit_UsesFreshDetachedPlayerAndRoomGraph()
    {
        var before = ReadSavedState();
        StartSession();
        QueueRoute("North", "East");

        EnterAndAssertInputConsumed();

        var firstPlayer = _runtimePlayer;
        var firstDungeon = _dungeon;
        var firstRoom = _east;

        StartSession(familyTheme: true);
        QueueRoute("West");

        Assert.AreNotSame(firstPlayer, _runtimePlayer);
        Assert.AreNotSame(firstDungeon, _dungeon);
        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);

        EnterAndAssertInputConsumed();

        AssertDisplayedRooms(_entrance, _west);
        Assert.AreSame(firstRoom, firstPlayer.CurrentRoom);
        Assert.AreSame(_west, _runtimePlayer.CurrentRoom);
        Assert.AreEqual(before, ReadSavedState());
    }

    #endregion
    
    #region Room Discovery Integration

[TestMethod]
public void SetUpDungeon_Success_OnlyEntranceIsDiscovered()
{
    StartSession();

    Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);

    Assert.IsTrue(_entrance.Visited());
    Assert.IsFalse(_north.Visited());
    Assert.IsFalse(_east.Visited());
    Assert.IsFalse(_west.Visited());

    Assert.AreEqual(1, _dungeon.Rooms.Count(r => r.Visited()));
}

[TestMethod]
public void EnterDungeon_InitialMap_ConcealsAllUnvisitedRoomNames()
{
    StartSession();
    QueueRoute();

    EnterAndAssertInputConsumed();

    var frames = RenderedMapRoomCells();

    Assert.AreEqual(1, frames.Count);

    CollectionAssert.AreEquivalent(new[]
    {
        "[Entra]*",
        "[?    ] ",
        "[?    ] ",
        "[?    ] "
    }, frames[0]);

    AssertDisplayedRooms(_entrance);
    Assert.AreEqual(1, _dungeon.Rooms.Count(r => r.Visited()));
}

[TestMethod]
public void EnterDungeon_SuccessfulMovement_DiscoversOnlyEnteredRoom()
{
    StartSession();
    QueueRoute("North");

    EnterAndAssertInputConsumed();

    Assert.AreSame(_north, _runtimePlayer.CurrentRoom);

    Assert.IsTrue(_entrance.Visited());
    Assert.IsTrue(_north.Visited());
    Assert.IsFalse(_east.Visited());
    Assert.IsFalse(_west.Visited());

    Assert.AreEqual(2, _dungeon.Rooms.Count(r => r.Visited()));

    var frames = RenderedMapRoomCells();

    Assert.AreEqual(2, frames.Count);

    CollectionAssert.AreEquivalent(new[]
    {
        "[Entra]*",
        "[?    ] ",
        "[?    ] ",
        "[?    ] "
    }, frames[0]);

    CollectionAssert.AreEquivalent(new[]
    {
        "[Entra] ",
        "[North]*",
        "[?    ] ",
        "[?    ] "
    }, frames[1]);
}

[TestMethod]
public void EnterDungeon_ReturningThroughDiscoveredRooms_PreservesDiscoveryState()
{
    StartSession();

    QueueRoute("North", "East", "West", "South");

    EnterAndAssertInputConsumed();

    Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);

    Assert.IsTrue(_entrance.Visited());
    Assert.IsTrue(_north.Visited());
    Assert.IsTrue(_east.Visited());
    Assert.IsFalse(_west.Visited());

    Assert.AreEqual(3, _dungeon.Rooms.Count(r => r.Visited()));

    var frames = RenderedMapRoomCells();

    Assert.AreEqual(5, frames.Count);

    CollectionAssert.AreEquivalent(new[]
    {
        "[Entra]*",
        "[North] ",
        "[East ] ",
        "[?    ] "
    }, frames[^1]);

    AssertDisplayedRooms(_entrance, _north, _east, _north, _entrance);
}

[TestMethod]
public void EnterDungeon_FullyExploredDungeon_RevealsAllRoomNames()
{
    StartSession();

    QueueRoute("North", "East", "West", "South", "West", "East");

    EnterAndAssertInputConsumed();

    Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
    Assert.IsTrue(_dungeon.Rooms.All(r => r.Visited()));

    var frames = RenderedMapRoomCells();

    Assert.AreEqual(7, frames.Count);

    CollectionAssert.AreEquivalent(new[]
    {
        "[Entra]*",
        "[North] ",
        "[East ] ",
        "[West ] "
    }, frames[^1]);

    Assert.IsFalse(frames[^1].Any(cell => cell.Contains('?')));
}

[TestMethod]
public void EnterDungeon_DirectionLabels_UpdateAsRoomsAreDiscovered()
{
    StartSession();

    QueueRoute("North", "East", "West", "South", "West", "East");

    EnterAndAssertInputConsumed();

    Assert.AreEqual(6, _offeredLabels.Count);

    // Entrance: neither adjacent destination has been visited.
    CollectionAssert.AreEquivalent(new[]
    {
        "North - ???",
        "West - ???"
    }, _offeredLabels[0]);

    // North: entrance is known, east is unknown.
    CollectionAssert.AreEquivalent(new[]
    {
        "South - Entrance",
        "East - ???"
    }, _offeredLabels[1]);

    // East: north has already been discovered.
    CollectionAssert.AreEquivalent(new[]
    {
        "West - North Room"
    }, _offeredLabels[2]);

    // North again: both destinations are now known.
    CollectionAssert.AreEquivalent(new[]
    {
        "South - Entrance",
        "East - East Room"
    }, _offeredLabels[3]);

    // Entrance again: north is known, west is still unknown.
    CollectionAssert.AreEquivalent(new[]
    {
        "North - North Room",
        "West - ???"
    }, _offeredLabels[4]);

    // West: the entrance remains known.
    CollectionAssert.AreEquivalent(new[]
    {
        "East - Entrance"
    }, _offeredLabels[5]);
}

[TestMethod]
public void EnterDungeon_CancelledMovement_DoesNotDiscoverDestination()
{
    StartSession();
    QueueRoute((string?)null);

    EnterAndAssertInputConsumed();

    Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);

    Assert.IsTrue(_entrance.Visited());
    Assert.IsFalse(_north.Visited());
    Assert.IsFalse(_east.Visited());
    Assert.IsFalse(_west.Visited());

    Assert.AreEqual(1, _dungeon.Rooms.Count(r => r.Visited()));

    var frames = RenderedMapRoomCells();

    Assert.AreEqual(2, frames.Count);

    CollectionAssert.AreEqual(frames[0], frames[1]);
}

[TestMethod]
public void EnterDungeon_RejectedMovement_DoesNotDiscoverInvalidDestination()
{
    StartSession();

    QueueRoute("South");

    EnterAndAssertInputConsumed();

    Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
    Assert.AreEqual(1, _dungeon.Rooms.Count(r => r.Visited()));

    Assert.IsFalse(_north.Visited());
    Assert.IsFalse(_east.Visited());
    Assert.IsFalse(_west.Visited());

    _output.Verify(o => o.WriteLine(
        "The selected direction (South) is no longer available.",
        ConsoleColor.Yellow), Times.Once);
}

[TestMethod]
public void EnterDungeon_NewSession_ResetsAllPreviousExplorationProgress()
{
    StartSession();

    QueueRoute("North", "East", "West", "South", "West", "East");

    EnterAndAssertInputConsumed();

    var firstDungeon = _dungeon;
    var firstRooms = firstDungeon.Rooms.ToArray();

    Assert.IsTrue(firstRooms.All(r => r.Visited()));

    StartSession();

    Assert.AreNotSame(firstDungeon, _dungeon);

    Assert.IsTrue(_entrance.Visited());
    Assert.IsFalse(_north.Visited());
    Assert.IsFalse(_east.Visited());
    Assert.IsFalse(_west.Visited());

    Assert.AreEqual(1, _dungeon.Rooms.Count(r => r.Visited()));

    // Starting a new session must not mutate the old session's room state.
    Assert.IsTrue(firstRooms.All(r => r.Visited()));

    QueueRoute();

    EnterAndAssertInputConsumed();

    var frames = RenderedMapRoomCells();

    Assert.AreEqual(1, frames.Count);

    CollectionAssert.AreEquivalent(new[]
    {
        "[Entra]*",
        "[?    ] ",
        "[?    ] ",
        "[?    ] "
    }, frames[0]);
}

#endregion

    #region Interactive map browsing

    [TestMethod]
    public void EnterDungeon_BrowsesMapThenMoves_PreservesActualLocationUntilMovement()
    {
        StartSession();
        var saved = ReadSavedState();
        ArrangeBrowseKeys();
        _menus.Enqueue(MenuOptions.ViewMap);
        _menus.Enqueue(MenuOptions.Move);
        _selections.Enqueue(_ =>
        {
            Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
            Assert.IsFalse(_north.Visited());
            Assert.IsFalse(_east.Visited());
            return "North";
        });
        _menus.Enqueue(MenuOptions.Quit);

        EnterAndAssertInputConsumed();

        Assert.AreSame(_north, _runtimePlayer.CurrentRoom);
        Assert.IsTrue(_north.Visited());
        Assert.IsFalse(_east.Visited());
        Assert.IsFalse(_west.Visited());
        Assert.AreEqual(saved, ReadSavedState());
        AssertMenuCount(3);
        _input.Verify(i => i.ReadKey(), Times.Exactly(3));
        CollectionAssert.AreEqual(new[] { "You are now in Entrance.", "You are now in Entrance.", "You are now in North Room." },
            WrittenLines().Where(l => l.Text.StartsWith("You are now in ", StringComparison.Ordinal)).Select(l => l.Text).ToArray());
        AssertHiddenBrowseLegends();
        _output.Verify(o => o.WriteLine("You are in Entrance.", ConsoleColor.Cyan), Times.Once);
        _output.Verify(o => o.WriteLine("* Current room: North Room", ConsoleColor.Green), Times.Once);
    }

    [TestMethod]
    public void EnterDungeon_BrowsesUnvisitedRooms_DoesNotRevealOrDiscoverRooms()
    {
        StartSession();
        var saved = ReadSavedState();
        ArrangeBrowseKeys();
        _menus.Enqueue(MenuOptions.ViewMap);
        _menus.Enqueue(MenuOptions.Quit);

        EnterAndAssertInputConsumed();

        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        Assert.IsTrue(_entrance.Visited());
        foreach (var room in new[] { _north, _east, _west })
        {
            Assert.IsFalse(room.Visited());
            Assert.IsFalse(WrittenLines().Any(l => l.Text.Contains(room.Name, StringComparison.Ordinal) ||
                l.Text.Contains(room.Description, StringComparison.Ordinal)));
            var prefix = room.Name[..5];
            _output.Verify(o => o.Write(It.Is<string>(cell => cell.StartsWith($"[{prefix}]", StringComparison.Ordinal)), It.IsAny<ConsoleColor>()), Times.Never);
        }

        AssertHiddenBrowseLegends();
        _output.Verify(o => o.Write("[?    ]*", ConsoleColor.Green), Times.Exactly(2));
        Assert.AreEqual(saved, ReadSavedState());
        AssertMenuCount(2);
        _input.Verify(i => i.ReadKey(), Times.Exactly(3));
    }

    private void ArrangeBrowseKeys()
    {
        var keys = new Queue<ConsoleKey>([ConsoleKey.UpArrow, ConsoleKey.RightArrow, ConsoleKey.Escape]);
        _input.Setup(i => i.ReadKey()).Returns(() =>
        {
            Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
            Assert.IsFalse(_north.Visited());
            Assert.IsFalse(_east.Visited());
            Assert.IsFalse(_west.Visited());
            Assert.IsTrue(keys.Count > 0, "Unexpected map input.");
            var key = keys.Dequeue();
            return new ConsoleKeyInfo(key == ConsoleKey.Escape ? '\u001b' : '\0', key, false, false, false);
        });
    }

    private void AssertHiddenBrowseLegends()
    {
        CollectionAssert.AreEqual(new[] { "* Viewed room: Entrance", "* Viewed room: ?", "* Viewed room: ?" },
            WrittenLines().Where(l => l.Text.StartsWith("* Viewed room: ", StringComparison.Ordinal)).Select(l => l.Text).ToArray());
    }

    #endregion

}