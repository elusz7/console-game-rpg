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
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGame.Models.Results.Crafting.CraftingResults;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class CraftingTests
{
    private const int Level = 10;
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string CraftingMenu = "\n=== Crafting Table ===";
    private const string CraftingAction = "Craft Runes";
    private const string MoveAction = "Move to Another Room";
    private const string QuitRoom = "0. Return to Main Menu";
    private const string QuitCrafting = "0. Back";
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
        var start = Array.FindLastIndex(lines, line => line == NavigationMenu || line == CraftingMenu);
        Assert.IsTrue(start >= 0, "No action menu was displayed.");
        var menu = lines[start];
        var options = lines.Skip(start + 1).ToArray();
        if (menu == NavigationMenu)
            _roomMenus.Add(options);

        Assert.IsTrue(_actions.Count > 0, "Unexpected additional menu.");
        var action = _actions.Dequeue();
        Assert.AreEqual(action.Menu, menu, "Unexpected menu context.");
        if (action.Label == QuitRoom || action.Label == QuitCrafting)
        {
            CollectionAssert.Contains(options, action.Label);
            return 0;
        }

        var matching = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {action.Label}")).ToArray();
        Assert.AreEqual(1, matching.Length, $"Expected one option for {action.Label}.");
        return matching.Single();
    }

    private void RoomAction(string label) => _actions.Enqueue((NavigationMenu, label));
    private void CraftingActionSelect(string label) => _actions.Enqueue((CraftingMenu, label));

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

    private static Recipe TestRecipe()
    {
        var rune = new WeaponRune { Id = 31, Name = "Common Fire Rune", RuneType = "WeaponRune",
            Rarity = RarityLevel.Common, Element = ElementType.Fire, Power = 2, Duration = 3 };
        var ingredient = new Ingredient { Id = 41, Name = "Common Fire Essence", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Common };
        var recipe = new Recipe { Id = 51, Name = "Common Fire Recipe", RuneId = rune.Id, Rune = rune };
        recipe.Ingredients.Add(new RecipeIngredient { Id = 61, RecipeId = recipe.Id, Recipe = recipe,
            IngredientId = ingredient.Id, Ingredient = ingredient, Quantity = 2 });
        return recipe;
    }


    private Recipe ArrangeCraft(bool confirmed = true)
    {
        var recipe = TestRecipe();
        var ingredient = recipe.Ingredients.Single().Ingredient;
        _player.AddIngredient(ingredient, 6);
        _craftingRecipes.Setup(r => r.GetAllRecipes()).Returns([recipe]);
        _input.Setup(i => i.Selector(It.IsAny<List<Recipe>>(), It.IsAny<Func<Recipe, string>>(),
            "Select a rune to craft", It.IsAny<Func<Recipe, ConsoleColor>?>()))
            .Returns((List<Recipe> options, Func<Recipe, string> _, string _, Func<Recipe, ConsoleColor>? _) =>
            {
                Assert.AreSame(recipe, options.Single(r => r.Id == recipe.Id));
                return recipe;
            });
        _input.Setup(i => i.ConfirmAction($"crafting {recipe.Rune.Name} (Tier 1)")).Returns(confirmed);
        return recipe;
    }

    private void OpenAndCloseCrafting()
    {
        RoomAction(CraftingAction);
        CraftingActionSelect(QuitCrafting);
    }

    [TestMethod]
    public void EnterDungeon_EntranceOffersCraftingWithoutOpeningTable()
    {
        StartSession();
        RoomAction(QuitRoom);

        Enter();

        Assert.IsTrue(HasOption(_roomMenus.Single(), CraftingAction));
        _output.Verify(o => o.WriteLine(CraftingMenu, ConsoleColor.Cyan), Times.Never);
        _craftingRecipes.VerifyNoOtherCalls();
        _crafting.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_NonEntranceRoomDoesNotOfferCrafting()
    {
        StartSession();
        ArrangeMoveNorth();
        RoomAction(MoveAction);
        RoomAction(QuitRoom);

        Enter();

        Assert.IsTrue(HasOption(_roomMenus[0], CraftingAction));
        Assert.IsFalse(HasOption(_roomMenus[1], CraftingAction));
        VerifyRooms(_entrance, _north);
        _craftingRecipes.VerifyNoOtherCalls();
        _crafting.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_SelectCrafting_OpensTableAndReturnsToSameRoomExactlyOnce()
    {
        StartSession();
        var gold = _player.AvailableGold();
        var health = _player.CurrentHealth;
        var inventory = _player.Inventory;
        OpenAndCloseCrafting();
        RoomAction(QuitRoom);

        Enter();

        _output.Verify(o => o.WriteLine(CraftingMenu, ConsoleColor.Cyan), Times.Once);
        _output.Verify(o => o.WriteLine(QuitCrafting, ConsoleColor.Yellow), Times.Once);
        _output.Verify(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan), Times.Exactly(2));
        VerifyRooms(_entrance, _entrance);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreSame(inventory, _player.Inventory);
        Assert.AreEqual(gold, _player.AvailableGold());
        Assert.AreEqual(health, _player.CurrentHealth);
        _input.Verify(i => i.ReadKey(), Times.Never);
        _navigation.VerifyNoOtherCalls();
        _crafting.VerifyNoOtherCalls();
        _recipes.VerifyNoOtherCalls();
        _items.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_CraftingThenMove_ContinuesExploringCurrentDungeon()
    {
        StartSession();
        ArrangeMoveNorth();
        OpenAndCloseCrafting();
        RoomAction(MoveAction);
        RoomAction(QuitRoom);

        Enter();

        VerifyRooms(_entrance, _entrance, _north);
        Assert.AreSame(_north, _player.CurrentRoom);
        _navigation.Verify(n => n.ChangeCurrentRoom(It.IsAny<DungeonSession>(), "North"), Times.Once);
        _navigation.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_RepeatedCraftingInteractions_DelegateToSameRuntimePlayer()
    {
        StartSession();
        var recipe = ArrangeCraft();
        var ingredient = recipe.Ingredients.Single().Ingredient;
        _crafting.Setup(c => c.CraftRune(_player, recipe.Id)).Returns(() =>
        {
            Assert.AreSame(_entrance, _player.CurrentRoom);
            return new CraftRuneResult(recipe.Rune, [new IngredientChange(ingredient, 2)]);
        });

        for (var i = 0; i < 2; i++)
        {
            RoomAction(CraftingAction);
            CraftingActionSelect("Craft Rune");
            CraftingActionSelect(QuitCrafting);
        }
        RoomAction(QuitRoom);

        Enter();

        VerifyRooms(_entrance, _entrance, _entrance);
        _crafting.Verify(c => c.CraftRune(_player, recipe.Id), Times.Exactly(2));
        _crafting.VerifyNoOtherCalls();
        _craftingRecipes.Verify(r => r.GetAllRecipes(), Times.Exactly(2));
        _output.Verify(o => o.WriteLine($"\nSuccessfully crafted {recipe.Rune.Name} (Tier 1)!", ConsoleColor.Green), Times.Exactly(2));
    }

    [TestMethod]
    public void EnterDungeon_DeclinedCraftingConfirmation_ResumesWithoutExecutingService()
    {
        StartSession();
        var recipe = ArrangeCraft(false);
        RoomAction(CraftingAction);
        CraftingActionSelect("Craft Rune");
        CraftingActionSelect(QuitCrafting);
        RoomAction(QuitRoom);

        Enter();

        VerifyRooms(_entrance, _entrance);
        _input.Verify(i => i.ConfirmAction($"crafting {recipe.Rune.Name} (Tier 1)"), Times.Once);
        _output.Verify(o => o.WriteLine("\nRune crafting cancelled.", ConsoleColor.Yellow), Times.Once);
        _crafting.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_CraftingMenuInputThrows_PropagatesWithoutRedisplay()
    {
        StartSession();
        var error = new InvalidOperationException("Crafting menu input failed.");
        RoomAction(CraftingAction);
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int count, bool _) =>
            {
                if (_actions.Count == 0)
                    throw error;
                return ResolveSelection(count);
            });

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        VerifyRooms(_entrance);
        _output.Verify(o => o.WriteLine(CraftingMenu, ConsoleColor.Cyan), Times.Once);
        _crafting.VerifyNoOtherCalls();
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EnterDungeon_UnexpectedCraftingServiceException_PropagatesWithoutReturningToExploration()
    {
        StartSession();
        var recipe = ArrangeCraft();
        var error = new InvalidOperationException("Unexpected crafting failure.");
        _crafting.Setup(c => c.CraftRune(_player, recipe.Id)).Throws(error);
        RoomAction(CraftingAction);
        CraftingActionSelect("Craft Rune");

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        VerifyRooms(_entrance);
        _crafting.Verify(c => c.CraftRune(_player, recipe.Id), Times.Once);
        _players.VerifyNoOtherCalls();
        _navigation.VerifyNoOtherCalls();
    }
    
}