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
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests.DungeonServiceLoggingTests;

[TestClass]
public class MerchantLoggingTests
{
    private const int Level = 10;
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string MerchantMenu = "\n=== Merchant ===";
    private const string MerchantAction = "Speak To Merchant";
    private const string MoveAction = "Move to Another Room";
    private const string QuitRoom = "0. Return to Main Menu";
    private const string QuitMerchant = "0. Leave Merchant";
    private const string Pause = "Press any key to continue...";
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
    private Mock<ILogger<MerchantHelper>> _merchantLogger = null!;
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

        _merchantLogger = new Mock<ILogger<MerchantHelper>>();
        _merchantLogger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _recipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        _items = new Mock<IItemFactory>(MockBehavior.Strict);
        _random = new Mock<IRandomProvider>();
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _recipes.Setup(r => r.GetAllRecipes()).Returns([]);
        _items.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Returns([]);
        _items.Setup(f => f.CreateMerchantItems(It.IsAny<int>())).Returns(() => new List<Item>());
        var merchantHelper = new MerchantHelper(_input.Object, _output.Object, _random.Object, _recipes.Object, _merchantLogger.Object);

        var playerHelper = new PlayerHelper(_input.Object, _output.Object, _players.Object, _archetypes.Object,
            NullLogger<PlayerHelper>.Instance);
        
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

        var monster = new Monster
        {
            Name = "Dungeon Test Monster",
            Level = level,
            MaxHealth = 50,
            CurrentHealth = 50,
            Room = _north
        };

        _north.Monsters.Add(monster);
        _dungeon.Monsters = [monster];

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
        _merchantLogger.Invocations.Clear();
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
        var start = Array.FindLastIndex(lines, line => line == NavigationMenu || line == MerchantMenu);
        Assert.IsTrue(start >= 0, "No action menu was displayed.");
        var menu = lines[start];
        var options = lines.Skip(start + 1).ToArray();
        if (menu == NavigationMenu)
            _roomMenus.Add(options);

        Assert.IsTrue(_actions.Count > 0, "Unexpected additional menu.");
        var action = _actions.Dequeue();
        Assert.AreEqual(action.Menu, menu, "Unexpected menu context.");
        if (action.Label == QuitRoom || action.Label == QuitMerchant)
        {
            CollectionAssert.Contains(options, action.Label);
            return 0;
        }

        var matching = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {action.Label}")).ToArray();
        Assert.AreEqual(1, matching.Length, $"Expected one option for {action.Label}.");
        return matching.Single();
    }

    private void RoomAction(string label) => _actions.Enqueue((NavigationMenu, label));
    private void MerchantActionSelect(string label) => _actions.Enqueue((MerchantMenu, label));

    private void AllowPause()
        => _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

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
    }

    private static bool HasOption(string[] options, string label)
        => options.Any(line => line.EndsWith($". {label}", StringComparison.Ordinal));

    private void VerifyRooms(params Room[] rooms)
        => CollectionAssert.AreEqual(rooms, _displayedRooms.ToArray());

    private static Recipe RareRecipe()
    {
        var rune = new WeaponRune { Id = 31, Name = "Rare Fire Rune", RuneType = "WeaponRune",
            Rarity = RarityLevel.Rare, Element = ElementType.Fire, Power = 2, Duration = 3 };
        var ingredient = new Ingredient { Id = 41, Name = "Rare Fire Essence", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Rare };
        var recipe = new Recipe { Id = 51, Name = "Rare Fire Recipe", RuneId = rune.Id, Rune = rune };
        recipe.Ingredients.Add(new RecipeIngredient { Id = 61, RecipeId = recipe.Id, Recipe = recipe,
            IngredientId = ingredient.Id, Ingredient = ingredient, Quantity = 2 });
        return recipe;
    }

    private const string Entered = "Entering initialized dungeon session.";
    private const string Ended = "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Session status: {SessionStatus}, Dungeon: {DungeonLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";
    private const string MerchantStart = "Player {PlayerName} entered merchant encounter with {MerchantName}. First meeting: {IsFirstMeeting}, Current gold: {CurrentGold}, Player level: {PlayerLevel}";
    private const string MerchantEnd = "Player {PlayerName} completed merchant encounter with {MerchantName}. Remaining gold: {CurrentGold}";
    private const string FirstDungeonEnd = "Player {PlayerName} completed their first dungeon meeting with merchant {MerchantName}. Dungeon level: {DungeonLevel}, Target inventory value: {TargetInventoryValue}, Existing inventory value: {ExistingInventoryValue}, Gold awarded: {GoldAwarded}, Starter pack marked received: {HasReceivedStarterPack}";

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

    private void CheckTerminalLog()
    {
        Check(Logs(_logger), Ended, LogLevel.Information,
            ("PlayerName", _player.Name), ("PlayerId", _player.Id), ("SessionStatus", ExplorationStatus.Quit),
            ("DungeonLevel", _dungeon.Level), ("PlayerLevel", _player.Level), ("CurrentHealth", _player.CurrentHealth));
        CollectionAssert.AreEqual(new[] { Entered, Ended }, Logs(_logger).Select(l => l.Template).ToArray());
    }

    [TestMethod]
    public void EnterDungeon_ImmediateQuit_LogsNoMerchantEvents()
    {
        StartSession();
        RoomAction(QuitRoom);

        Enter();

        CheckTerminalLog();
        Assert.AreEqual(0, Logs(_merchantLogger).Count);
    }

    [TestMethod]
    public void EnterDungeon_FirstMerchantVisit_LogsEntryBeforeMerchantAndTerminalStatusOnlyAfterQuit()
    {
        StartSession();
        _recipes.Setup(r => r.GetAllRecipes()).Returns([RareRecipe()]);
        RoomAction(MerchantAction);
        RoomAction(QuitRoom);
        _input.Setup(i => i.ReadKey()).Returns(() =>
        {
            Check(Logs(_logger), Entered, LogLevel.Information);
            Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));
            Check(Logs(_merchantLogger), MerchantStart, LogLevel.Debug,
                ("PlayerName", _player.Name), ("IsFirstMeeting", true), ("PlayerLevel", _player.Level));
            Check(Logs(_merchantLogger), FirstDungeonEnd, LogLevel.Information,
                ("DungeonLevel", _dungeon.Level), ("HasReceivedStarterPack", true));
            Check(Logs(_merchantLogger), MerchantEnd, LogLevel.Debug, ("CurrentGold", _player.AvailableGold()));
            return new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false);
        });

        Enter();

        CheckTerminalLog();
        _input.Verify(i => i.ReadKey(), Times.Once);
    }

    [TestMethod]
    public void EnterDungeon_ReturningMerchantVisit_LogsNormalEncounterWithoutFirstVisitOrPrematureEnd()
    {
        StartSession();
        _dungeon.Merchant.HasMetMerchant = true;
        RoomAction(MerchantAction);
        MerchantActionSelect(QuitMerchant);
        RoomAction(QuitRoom);
        _output.Setup(o => o.WriteLine($"\nA pleasure as always, {_player.Name}\n", ConsoleColor.White))
            .Callback(() =>
            {
                Check(Logs(_logger), Entered, LogLevel.Information);
                Assert.IsFalse(Logs(_logger).Any(l => l.Template == Ended));
            });

        Enter();

        CheckTerminalLog();
        Check(Logs(_merchantLogger), MerchantStart, LogLevel.Debug, ("IsFirstMeeting", false));
        Check(Logs(_merchantLogger), MerchantEnd, LogLevel.Debug, ("CurrentGold", _player.AvailableGold()));
        Assert.IsFalse(Logs(_merchantLogger).Any(l => l.Template == FirstDungeonEnd));
        _output.Verify(o => o.WriteLine($"\nA pleasure as always, {_player.Name}\n", ConsoleColor.White), Times.Once);
    }

    [TestMethod]
    public void EnterDungeon_TwoMerchantVisits_LogTwoEncountersButOnlyOneDungeonEnd()
    {
        StartSession();
        _recipes.Setup(r => r.GetAllRecipes()).Returns([RareRecipe()]);
        AllowPause();
        RoomAction(MerchantAction);
        RoomAction(MerchantAction);
        MerchantActionSelect(QuitMerchant);
        RoomAction(QuitRoom);

        Enter();

        CheckTerminalLog();
        var logs = Logs(_merchantLogger);
        CollectionAssert.AreEqual(new[] { true, false }, logs.Where(l => l.Template == MerchantStart)
            .Select(l => (bool)l.Properties["IsFirstMeeting"]!).ToArray());
        Assert.AreEqual(2, logs.Count(l => l.Template == MerchantEnd));
        Assert.AreEqual(1, logs.Count(l => l.Template == FirstDungeonEnd));
    }

    [TestMethod]
    public void EnterDungeon_MerchantFailure_PropagatesWithoutLoggingEncounterOrSessionCompletion()
    {
        StartSession();
        var error = new InvalidOperationException("Recipe lookup failed.");
        _recipes.Setup(r => r.GetAllRecipes()).Throws(error);
        RoomAction(MerchantAction);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        Check(Logs(_logger), Entered, LogLevel.Information);
        CollectionAssert.AreEqual(new[] { Entered }, Logs(_logger).Select(l => l.Template).ToArray());
        Check(Logs(_merchantLogger), MerchantStart, LogLevel.Debug, ("IsFirstMeeting", true));
        Assert.IsFalse(Logs(_merchantLogger).Any(l => l.Template == MerchantEnd || l.Template == FirstDungeonEnd));
    }

    [TestMethod]
    public void EnterDungeon_NewSessionAfterMerchantVisit_LogsNewPlayerContext()
    {
        StartSession();
        AllowPause();
        RoomAction(MerchantAction);
        RoomAction(QuitRoom);
        Enter();
        CheckTerminalLog();

        StartSession(familyTheme: true, level: 15, playerId: 43);
        AllowPause();
        RoomAction(MerchantAction);
        RoomAction(QuitRoom);
        Enter();

        CheckTerminalLog();
        Check(Logs(_merchantLogger), MerchantStart, LogLevel.Debug,
            ("PlayerName", "Dungeon Hero 43"), ("PlayerLevel", 15), ("IsFirstMeeting", true));
        Check(Logs(_merchantLogger), FirstDungeonEnd, LogLevel.Information, ("DungeonLevel", 15));
    }
}