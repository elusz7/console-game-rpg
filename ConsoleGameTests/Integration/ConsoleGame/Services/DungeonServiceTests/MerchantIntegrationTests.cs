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
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Services.DungeonServiceTests;

// Real player persistence, scaling, DungeonService, MerchantHelper, navigation and map rendering.
// Dungeon generation, merchant item templates, and recipe definitions are controlled fixtures;
// the separate factory and DAO suites cover their retrieval and generation.
[TestClass]
public class MerchantIntegrationTests
{
    private const int Level = 10;
    private const string DirectionPrompt = "Select a direction to move";
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string MerchantMenu = "\n=== Merchant ===";
    private const string MerchantAction = "Speak To Merchant";
    private const string MoveAction = "Move to Another Room";
    private const string QuitRoom = "0. Return to Main Menu";
    private const string QuitMerchant = "0. Leave Merchant";
    
    private string CurrentMerchantLabel =>
        _dungeon.Merchant.HasMetMerchant
            ? "Speak to Senmothis [Merchant]"
            : "Speak to A Mysterious Stranger";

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

    private readonly Queue<(string Menu, string Label)> _actions = new();
    private readonly Queue<string> _directions = new();
    private readonly List<string[]> _roomMenus = [];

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
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _recipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        _recipes.Setup(r => r.GetAllRecipes()).Returns([]);
        _itemFactory.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>())).Returns([]);
        _itemFactory.Setup(f => f.CreateMerchantItems(It.IsAny<int>())).Returns(() => new List<Item>());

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

        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Merchant Integration Hero");
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> choices, Func<Archetype, string> _, string _,
                Func<Archetype, ConsoleColor>? _) => choices.Single(a => a.Id == _archetypeId));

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
            .Returns((List<Player> choices, Func<Player, string> _, string _,
                Func<Player, ConsoleColor>? _) => choices.Single(p => p.Id == _savedPlayerId));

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
            It.IsAny<MonsterScalingProfile>(), It.IsAny<ArchetypeType>(), configuration.Mythos, configuration.Family)).Returns(_dungeon);

        Assert.IsTrue(_service.SetUpDungeon());
        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        Assert.AreEqual(EntityState.Detached, _context.Entry(_runtimePlayer).State);

        _input.Reset();
        _output.Invocations.Clear();
        _factory.Invocations.Clear();
        _configuration.Invocations.Clear();
        _random.Invocations.Clear();
        _itemFactory.Invocations.Clear();

        _recipes.Invocations.Clear();
        _actions.Clear();
        _directions.Clear();
        _roomMenus.Clear();

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) => ResolveSelection(count));
        _input.Setup(i => i.Selector(It.IsAny<List<string>>(), It.IsAny<Func<string, string>>(),
            DirectionPrompt, It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> options, Func<string, string> _, string _, Func<string, ConsoleColor>? _) =>
            {
                Assert.IsTrue(_directions.Count > 0, "Unexpected movement selection.");
                var selected = _directions.Dequeue();
                CollectionAssert.Contains(options, selected);
                return selected;
            });
    }

    private int ResolveSelection(int count)
    {
        var lines = Lines();
        var start = Array.FindLastIndex(lines, line => line == NavigationMenu || line == MerchantMenu);
        Assert.IsTrue(start >= 0, "No action menu displayed.");
        var options = lines.Skip(start + 1).ToArray();

        if (lines[start] == NavigationMenu)
            _roomMenus.Add(options);

        Assert.IsTrue(_actions.Count > 0, "Unexpected additional menu.");
        var action = _actions.Dequeue();
        Assert.AreEqual(action.Menu, lines[start]);

        if (action.Label == QuitRoom || action.Label == QuitMerchant)
        {
            CollectionAssert.Contains(options, action.Label);
            return 0;
        }

        var label = action.Label == MerchantAction
            ? CurrentMerchantLabel
            : action.Label;

        var matches = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {label}")).ToArray();
        Assert.AreEqual(1, matches.Length, $"Expected one option for {label}.");
        return matches.Single();
    }

    private string[] Lines() => _output.Invocations.Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
        .Select(i => i.Arguments[0]).OfType<string>().ToArray();

    private void RoomAction(string label) => _actions.Enqueue((NavigationMenu, label));
    private void MerchantActionSelect(string label) => _actions.Enqueue((MerchantMenu, label));
    private void Move(string direction) { RoomAction(MoveAction); _directions.Enqueue(direction); }

    private void AllowPause()
        => _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

    private void Enter()
    {
        _service.EnterDungeon();
        Assert.AreEqual(0, _actions.Count);
        Assert.AreEqual(0, _directions.Count);
        _factory.VerifyNoOtherCalls();
        _configuration.VerifyNoOtherCalls();
    }

    private static Recipe RareRecipe()
    {
        var rune = new WeaponRune { Id = 901, Name = "Rare Dungeon Fire Rune", RuneType = "WeaponRune",
            Rarity = RarityLevel.Rare, Element = ElementType.Fire, Power = 2, Duration = 3 };
        var ingredient = new Ingredient { Id = 902, Name = "Rare Dungeon Fire Essence",
            ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Rare };
        var recipe = new Recipe { Id = 903, Name = "Rare Dungeon Recipe", RuneId = rune.Id, Rune = rune };
        recipe.Ingredients.Add(new RecipeIngredient { Id = 904, RecipeId = recipe.Id, Recipe = recipe,
            IngredientId = ingredient.Id, Ingredient = ingredient, Quantity = 2 });
        return recipe;
    }

    private static Weapon StockWeapon(string name) => new()
    {
        Name = name, Description = "A test merchant weapon.", RequiredLevel = 1,
        DamageType = DamageType.Martial, AttackPower = 8, Value = 20m, Weight = 1m, Durability = 20
    };

    private void Stock(params Item[] items)
    {
        _itemFactory.Setup(f => f.CreateMerchantItems(It.IsAny<int>())).Returns(items.ToList);
        _dungeon.Merchant.UpdateMerchantItems(_dungeon.Level);
    }

    private sealed record SavedState(int PlayerId, int SavedLevel, decimal Gold, int ItemCount, int TotalItems, int InventoryRunes, int InventoryIngredients);
    private SavedState ReadSavedState()
    {
        using var db = NewContext();
        var player = db.Players.AsNoTracking().Include(p => p.Inventory).ThenInclude(i => i.Items).Single(p => p.Id == _savedPlayerId);
        return new SavedState(player.Id, player.Level, player.Inventory.Gold, player.Inventory.Items.Count,
            db.Items.Count(), db.Set<InventoryRune>().Count(), db.Set<InventoryIngredient>().Count());
    }

    private void AssertNoPersistence(SavedState before)
    {
        Assert.AreEqual(EntityState.Detached, _context.Entry(_runtimePlayer).State);
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.HasChanges(), "Dungeon merchant operations must not leave tracked changes.");
        _context.SaveChanges();
        Assert.AreEqual(before, ReadSavedState());
    }

    private void AssertRooms(params Room[] rooms)
    {
        var lines = Lines();
        CollectionAssert.AreEqual(rooms.Select(r => $"You are now in {r.Name}.").ToArray(),
            lines.Where(l => l.StartsWith("You are now in ", StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEqual(rooms.Select(r => $"* Current room: {r.Name}").ToArray(),
            lines.Where(l => l.StartsWith("* Current room: ", StringComparison.Ordinal)).ToArray());
    }

    [TestMethod]
    public void EnterDungeon_FirstMerchantVisit_AwardsRuntimeRewardsWithoutPersisting()
    {
        var before = ReadSavedState();
        StartSession();
        _runtimePlayer.Inventory.Gold = 0m;
        var recipe = RareRecipe();
        _recipes.Setup(r => r.GetAllRecipes()).Returns([recipe]);
        var expectedGold = Math.Max(0m, 100m - _runtimePlayer.Inventory.Items.Sum(i => i.Value));
        AllowPause();
        RoomAction(MerchantAction);
        RoomAction(QuitRoom);

        Enter();

        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        Assert.IsTrue(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(expectedGold, _runtimePlayer.AvailableGold());
        Assert.AreEqual(1, _runtimePlayer.Inventory.Runes.Single(r => r.RuneId == recipe.RuneId).Quantity);
        Assert.AreEqual(1, _runtimePlayer.Inventory.Ingredients.Single(i => i.IngredientId == recipe.Ingredients.Single().IngredientId).Quantity);
        AssertRooms(_entrance, _entrance);
        _input.Verify(i => i.ReadKey(), Times.Once);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_ReturningMerchantPurchase_ModifiesOnlyRuntimeInventoryAndStock()
    {
        var before = ReadSavedState();
        StartSession();
        _dungeon.Merchant.HasMetMerchant = true;
        _runtimePlayer.Inventory.Gold = 1000m;
        var item = StockWeapon("Runtime Purchase");
        var initialCount = _runtimePlayer.Inventory.Items.Count;
        var price = item.GetBuyPrice();
        Stock(item);
        _itemFactory.Setup(f => f.TargetedStockRefresh(item, Level)).Returns((Item?)null);
        _input.Setup(i => i.SelectItem("Select an item to purchase", It.IsAny<List<Item>>(), "buy"))
            .Returns((string _, List<Item> offered, string? _) =>
            {
                CollectionAssert.Contains(offered, item);
                return item;
            });
        _input.Setup(i => i.ConfirmAction($"purchasing {item.Name} for {price:F2} gold")).Returns(true);

        RoomAction(MerchantAction);
        MerchantActionSelect("Buy Items");
        MerchantActionSelect(QuitMerchant);
        RoomAction(QuitRoom);

        Enter();

        Assert.AreEqual(initialCount + 1, _runtimePlayer.Inventory.Items.Count);
        Assert.IsTrue(_runtimePlayer.Inventory.Items.Any(i => ReferenceEquals(i, item)));
        Assert.AreEqual(1000m - price, _runtimePlayer.AvailableGold());
        Assert.IsFalse(_dungeon.Merchant.GetMerchantItems().Any(i => ReferenceEquals(i, item)));
        _itemFactory.Verify(f => f.TargetedStockRefresh(item, Level), Times.Once);
        _input.Verify(i => i.ReadKey(), Times.Never);
        AssertRooms(_entrance, _entrance);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_ReturnToEntrance_PreservesMerchantStateWithoutRepeatingGifts()
    {
        var before = ReadSavedState();
        StartSession();
        _dungeon.Merchant.HasMetMerchant = false;
        var recipe = RareRecipe();
        _recipes.Setup(r => r.GetAllRecipes()).Returns([recipe]);
        var stock = StockWeapon("Retained Stock");
        Stock(stock);
        AllowPause();
        RoomAction(MerchantAction);
        Move("North");
        Move("South");
        RoomAction(MerchantAction);
        MerchantActionSelect(QuitMerchant);
        RoomAction(QuitRoom);

        Enter();

        AssertRooms(_entrance, _entrance, _north, _entrance, _entrance);
        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        Assert.IsTrue(_north.Visited());
        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        Assert.IsTrue(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.AreSame(stock, _dungeon.Merchant.GetMerchantItems().Single());
        Assert.AreEqual(1, _runtimePlayer.Inventory.Runes.Single().Quantity);
        _recipes.Verify(r => r.GetAllRecipes(), Times.Once);
        _input.Verify(i => i.ReadKey(), Times.Once);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_MerchantUnavailableOutsideEntrance()
    {
        var before = ReadSavedState();
        StartSession();
        Move("North");
        RoomAction(QuitRoom);

        Enter();

        Assert.AreEqual(2, _roomMenus.Count);
        Assert.IsTrue(_roomMenus[0].Any(l =>
            l.EndsWith(". Speak to A Mysterious Stranger", StringComparison.Ordinal)));

        Assert.IsFalse(_roomMenus[1].Any(l =>
            l.EndsWith(". Speak to A Mysterious Stranger", StringComparison.Ordinal)));

        Assert.IsFalse(_roomMenus[1].Any(l =>
            l.EndsWith($". Speak to {Merchant.MerchantName} [Merchant]", StringComparison.Ordinal)));
        Assert.IsFalse(_dungeon.Merchant.HasMetMerchant);
        _recipes.VerifyNoOtherCalls();
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_NewSessionAfterMerchantVisit_UsesIndependentRuntimeMerchantAndPlayer()
    {
        var before = ReadSavedState();
        StartSession();
        var firstRecipe = RareRecipe();
        _recipes.Setup(r => r.GetAllRecipes()).Returns([firstRecipe]);
        var firstStock = StockWeapon("First Stock");
        Stock(firstStock);
        AllowPause();
        RoomAction(MerchantAction);
        RoomAction(QuitRoom);
        Enter();
        AssertNoPersistence(before);
        var firstDungeon = _dungeon;
        var firstPlayer = _runtimePlayer;
        var firstRune = firstPlayer.Inventory.Runes.Single();

        StartSession(familyTheme: true);
        Assert.AreNotSame(firstDungeon.Merchant, _dungeon.Merchant);
        Assert.AreNotSame(firstPlayer, _runtimePlayer);
        Assert.IsFalse(_dungeon.Merchant.HasMetMerchant);
        Assert.IsFalse(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.IsFalse(_runtimePlayer.Inventory.Runes.Any(r => r.RuneId == firstRecipe.RuneId));

        _recipes.Setup(r => r.GetAllRecipes()).Returns([RareRecipe()]);
        var secondStock = StockWeapon("Second Stock");
        Stock(secondStock);
        AllowPause();
        RoomAction(MerchantAction);
        RoomAction(QuitRoom);
        Enter();

        Assert.IsTrue(firstDungeon.Merchant.HasMetMerchant);
        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        Assert.AreSame(firstStock, firstDungeon.Merchant.GetMerchantItems().Single());
        Assert.AreSame(secondStock, _dungeon.Merchant.GetMerchantItems().Single());
        Assert.AreNotSame(firstRune, _runtimePlayer.Inventory.Runes.Single());
        Assert.AreEqual(1, firstRune.Quantity);
        Assert.AreEqual(1, _runtimePlayer.Inventory.Runes.Single().Quantity);
        AssertNoPersistence(before);
    }
    #endregion
}