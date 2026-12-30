using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Services.DungeonServiceTests;

// Real SQLite persistence, crafting and recipe helpers, merchant, navigation and map rendering.
// Dungeon generation and introductory physical gifts use controlled fixtures.
// Rune, ingredient and recipe definitions are seeded in SQLite.
[TestClass]
public class CraftingIntegrationTests
{
    private const int Level = 10;
    private const string DirectionPrompt = "Select a direction to move";
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string MerchantMenu = "\n=== Merchant ===";
    private const string CraftingMenu = "\n=== Crafting Table ===";
    private const string CraftingAction = "Craft Runes";
    private const string QuitCrafting = "0. Back";
    private const string MerchantAction = "Speak To Merchant";
    private const string MoveAction = "Move to Another Room";
    private const string QuitRoom = "0. Return to Main Menu";
    private const string QuitMerchant = "0. Leave Merchant";

    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private Mock<IRandomProvider> _random = null!;
    private int _commonRuneId;
    private int _rareRuneId;
    private int _commonEssenceId;
    private int _uncommonEssenceId;
    private int _rareEssenceId;
    private int _commonRecipeId;
    private int _rareRecipeId;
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

        var recipeDao = new RecipeDao(_context);
        var merchant = new MerchantHelper(_input.Object, _output.Object, _random.Object, recipeDao, NullLogger<MerchantHelper>.Instance);
        var craftingService = new CraftingService(new RuneDao(_context), new IngredientDao(_context), recipeDao, NullLogger<CraftingService>.Instance);
        var recipeMenu = new RecipeMenu(recipeDao, _input.Object, _output.Object);
        var crafting = new CraftingHelper(_output.Object, _input.Object, recipeDao, craftingService, recipeMenu);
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
        SeedCraftingDefinitions();
        SeedCharacter();
        SeedSavedResources();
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

        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Crafting Integration Hero");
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
        Assert.AreEqual(EntityState.Detached, _context.Entry(_runtimePlayer).State);

        _input.Reset();
        _output.Invocations.Clear();
        _factory.Invocations.Clear();
        _configuration.Invocations.Clear();
        _random.Invocations.Clear();
        _itemFactory.Invocations.Clear();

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
        var start = Array.FindLastIndex(lines, line => line == NavigationMenu || line == MerchantMenu || line == CraftingMenu);
        Assert.IsTrue(start >= 0, "No action menu displayed.");
        var options = lines.Skip(start + 1).ToArray();
        if (lines[start] == NavigationMenu)
            _roomMenus.Add(options);

        Assert.IsTrue(_actions.Count > 0, "Unexpected additional menu.");
        var action = _actions.Dequeue();
        Assert.AreEqual(action.Menu, lines[start]);
        if (action.Label == QuitRoom || action.Label == QuitMerchant || action.Label == QuitCrafting)
        {
            CollectionAssert.Contains(options, action.Label);
            return 0;
        }

        var matches = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {action.Label}")).ToArray();
        Assert.AreEqual(1, matches.Length, $"Expected one option for {action.Label}.");
        return matches.Single();
    }

    private string[] Lines() => _output.Invocations.Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
        .Select(i => i.Arguments[0]).OfType<string>().ToArray();

    private void RoomAction(string label) => _actions.Enqueue((NavigationMenu, label));
    private void CraftingActionSelect(string label) => _actions.Enqueue((CraftingMenu, label));
    private void Craft(string operation)
    {
        RoomAction(CraftingAction);
        CraftingActionSelect(operation);
        CraftingActionSelect(QuitCrafting);
    }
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


    private void SeedCraftingDefinitions()
    {
        var common = new Ingredient { Name = "Dungeon Common Essence", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Common };
        var uncommon = new Ingredient { Name = "Dungeon Uncommon Essence", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Uncommon };
        var rare = new Ingredient { Name = "Dungeon Rare Essence", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Rare };
        var commonRune = new WeaponRune
        {
            Name = "Dungeon Common Fire Rune", RuneType = "WeaponRune", Element = ElementType.Fire,
            Rarity = RarityLevel.Common, Power = 2, Duration = 3
        };
        var rareRune = new WeaponRune
        {
            Name = "Dungeon Rare Fire Rune", RuneType = "WeaponRune", Element = ElementType.Fire,
            Rarity = RarityLevel.Rare, Power = 4, Duration = 3
        };

        _context.Ingredients.AddRange(common, uncommon, rare);
        _context.Runes.AddRange(commonRune, rareRune);
        _context.SaveChanges();

        var commonRecipe = new Recipe
        {
            Name = "Dungeon Common Fire Recipe", RuneId = commonRune.Id,
            Ingredients = [new RecipeIngredient { IngredientId = common.Id, Quantity = 3 }]
        };
        // A one-ingredient Rare recipe makes the single merchant-gifted
        // copy sufficient to craft a second Rare rune during this test.
        var rareRecipe = new Recipe
        {
            Name = "Dungeon Rare Fire Recipe", RuneId = rareRune.Id,
            Ingredients = [new RecipeIngredient { IngredientId = rare.Id, Quantity = 1 }]
        };
        _context.Recipes.AddRange(commonRecipe, rareRecipe);
        _context.SaveChanges();

        _commonRuneId = commonRune.Id;
        _rareRuneId = rareRune.Id;
        _commonEssenceId = common.Id;
        _uncommonEssenceId = uncommon.Id;
        _rareEssenceId = rare.Id;
        _commonRecipeId = commonRecipe.Id;
        _rareRecipeId = rareRecipe.Id;
        _context.ChangeTracker.Clear();
    }

    private void SeedSavedResources()
    {
        var player = new PlayerDao(_context).GetPlayerByIdNoTracking(_savedPlayerId)
            ?? throw new AssertFailedException("Unable to load fixture player.");
        var rune = _context.Runes.AsNoTracking().Single(r => r.Id == _commonRuneId);
        var common = _context.Ingredients.AsNoTracking().Single(i => i.Id == _commonEssenceId);
        var uncommon = _context.Ingredients.AsNoTracking().Single(i => i.Id == _uncommonEssenceId);
        player.AddIngredient(common, 8);
        player.AddIngredient(uncommon, 2);
        for (var i = 0; i < 4; i++)
            player.AddRune(rune, 1);
        player.AddRune(rune, 2);
        _playerHelper.SavePlayer(player);
        _context.ChangeTracker.Clear();

        var saved = new PlayerDao(_context).GetPlayerByIdNoTracking(_savedPlayerId)!;
        Assert.AreEqual(8, IngredientQuantity(saved, _commonEssenceId));
        Assert.AreEqual(2, IngredientQuantity(saved, _uncommonEssenceId));
        Assert.AreEqual(4, RuneQuantity(saved, _commonRuneId, 1));
        Assert.AreEqual(1, RuneQuantity(saved, _commonRuneId, 2));
        Assert.AreEqual(0, RuneQuantity(saved, _rareRuneId, 1));
        Assert.AreEqual(0, IngredientQuantity(saved, _rareEssenceId));
        _context.ChangeTracker.Clear();
    }

    private static int RuneQuantity(Player player, int runeId, int tier)
        => player.Inventory.Runes.SingleOrDefault(r => r.RuneId == runeId && r.Tier == tier)?.Quantity ?? 0;

    private static int IngredientQuantity(Player player, int id)
        => player.Inventory.Ingredients.SingleOrDefault(i => i.IngredientId == id)?.Quantity ?? 0;

    private void SelectRecipe(int id, bool confirm = true)
    {
        _input.Setup(i => i.Selector(It.IsAny<List<Recipe>>(), It.IsAny<Func<Recipe, string>>(),
            "Select a rune to craft", It.IsAny<Func<Recipe, ConsoleColor>?>()))
            .Returns((List<Recipe> choices, Func<Recipe, string> _, string _, Func<Recipe, ConsoleColor>? _) =>
                choices.Single(r => r.Id == id));
        var name = _context.Recipes.AsNoTracking().Where(r => r.Id == id).Select(r => r.Rune.Name).Single();
        _input.Setup(i => i.ConfirmAction($"crafting {name} (Tier 1)")).Returns(confirm);
    }

    private void SelectRune(int tier, string prompt, string action)
    {
        _input.Setup(i => i.Selector(It.IsAny<List<InventoryRune>>(), It.IsAny<Func<InventoryRune, string>>(),
            prompt, It.IsAny<Func<InventoryRune, ConsoleColor>?>()))
            .Returns((List<InventoryRune> choices, Func<InventoryRune, string> _, string _, Func<InventoryRune, ConsoleColor>? _) =>
                choices.Single(r => r.RuneId == _commonRuneId && r.Tier == tier));
        _input.Setup(i => i.ConfirmAction(action)).Returns(true);
    }

    private string CommonRuneName => _context.Runes.AsNoTracking().Where(r => r.Id == _commonRuneId).Select(r => r.Name).Single();
    private string CommonEssenceName => _context.Ingredients.AsNoTracking().Where(i => i.Id == _commonEssenceId).Select(i => i.Name).Single();

    private sealed record SavedState(int PlayerId, int Level, decimal Gold, int ItemCount, int TotalItems,
        string RuneQuantities, string IngredientQuantities);

    private SavedState ReadSavedState()
    {
        using var db = NewContext();
        var player = db.Players.AsNoTracking().Include(p => p.Inventory).ThenInclude(i => i.Items).Single(p => p.Id == _savedPlayerId);
        var inventoryId = player.Inventory.Id;
        var runes = db.InventoryRunes.AsNoTracking().Where(r => r.InventoryId == inventoryId)
            .OrderBy(r => r.RuneId).ThenBy(r => r.Tier)
            .Select(r => new { r.RuneId, r.Tier, r.Quantity }).ToList();
        var ingredients = db.InventoryIngredients.AsNoTracking().Where(i => i.InventoryId == inventoryId)
            .OrderBy(i => i.IngredientId).Select(i => new { i.IngredientId, i.Quantity }).ToList();
        return new SavedState(player.Id, player.Level, player.Inventory.Gold, player.Inventory.Items.Count, db.Items.Count(),
            string.Join(";", runes.Select(r => $"{r.RuneId}:{r.Tier}:{r.Quantity}")),
            string.Join(";", ingredients.Select(i => $"{i.IngredientId}:{i.Quantity}")));
    }

    private void AssertNoPersistence(SavedState before)
    {
        Assert.AreEqual(EntityState.Detached, _context.Entry(_runtimePlayer).State);
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.HasChanges(), "Crafting must not leave pending database changes.");
        _context.SaveChanges();
        Assert.AreEqual(before, ReadSavedState());
    }

    private void VerifySuccess(string text)
        => _output.Verify(o => o.WriteLine(It.Is<string>(message => message.Trim() == text), ConsoleColor.Green), Times.Once);

    #endregion
    
    [TestMethod]
    public void EnterDungeon_CraftRune_ConsumesRuntimeIngredientsAndAwardsRuneWithoutPersistence()
    {
        var before = ReadSavedState();
        StartSession();
        SelectRecipe(_commonRecipeId);
        Craft("Craft Rune");
        RoomAction(QuitRoom);

        Enter();

        Assert.AreEqual(5, IngredientQuantity(_runtimePlayer, _commonEssenceId));
        Assert.AreEqual(5, RuneQuantity(_runtimePlayer, _commonRuneId, 1));
        Assert.AreEqual(1, RuneQuantity(_runtimePlayer, _commonRuneId, 2));
        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        VerifySuccess($"Successfully crafted {CommonRuneName} (Tier 1)!");
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_FuseRunes_ConsumesThreeCopiesAndAwardsHigherTierWithoutPersistence()
    {
        var before = ReadSavedState();
        StartSession();
        SelectRune(1, "Select a rune to fuse", $"fusing 3 unequipped copies of {CommonRuneName} (Tier 1)");
        Craft("Fuse Runes");
        RoomAction(QuitRoom);

        Enter();

        Assert.AreEqual(1, RuneQuantity(_runtimePlayer, _commonRuneId, 1));
        Assert.AreEqual(2, RuneQuantity(_runtimePlayer, _commonRuneId, 2));
        Assert.AreEqual(8, IngredientQuantity(_runtimePlayer, _commonEssenceId));
        VerifySuccess("Rune fusion successful!");
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_DestroyRune_ReturnsIngredientsWithoutPersistence()
    {
        var before = ReadSavedState();
        StartSession();
        SelectRune(2, "Select a rune to destroy", $"destroying 1 unequipped copy of {CommonRuneName} (Tier 2)");
        Craft("Destroy Rune");
        RoomAction(QuitRoom);

        Enter();

        Assert.AreEqual(0, RuneQuantity(_runtimePlayer, _commonRuneId, 2));
        Assert.AreEqual(4, RuneQuantity(_runtimePlayer, _commonRuneId, 1));
        Assert.AreEqual(10, IngredientQuantity(_runtimePlayer, _commonEssenceId));
        VerifySuccess($"Successfully destroyed {CommonRuneName} (Tier 2)!");
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_TransmuteEssence_ConsumesFiveAndAwardsNextRarityWithoutPersistence()
    {
        var before = ReadSavedState();
        StartSession();
        _input.Setup(i => i.Selector(It.IsAny<List<InventoryIngredient>>(), It.IsAny<Func<InventoryIngredient, string>>(),
            "Select an essence to transmute", It.IsAny<Func<InventoryIngredient, ConsoleColor>?>()))
            .Returns((List<InventoryIngredient> choices, Func<InventoryIngredient, string> _, string _, Func<InventoryIngredient, ConsoleColor>? _) =>
                choices.Single(i => i.IngredientId == _commonEssenceId));
        _input.Setup(i => i.ConfirmAction($"transmuting 5 copies of {CommonEssenceName}")).Returns(true);
        Craft("Transmute Essence");
        RoomAction(QuitRoom);

        Enter();

        Assert.AreEqual(3, IngredientQuantity(_runtimePlayer, _commonEssenceId));
        Assert.AreEqual(3, IngredientQuantity(_runtimePlayer, _uncommonEssenceId));
        Assert.AreEqual(0, IngredientQuantity(_runtimePlayer, _rareEssenceId));
        VerifySuccess($"Successfully transmuted {CommonEssenceName}!");
        AssertNoPersistence(before);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EnterDungeon_CancelCrafting_SelectorOrConfirmationLeavesInventoryUnchanged(bool cancelSelector)
    {
        var before = ReadSavedState();
        StartSession();
        if (cancelSelector)
            _input.Setup(i => i.Selector(It.IsAny<List<Recipe>>(), It.IsAny<Func<Recipe, string>>(),
                "Select a rune to craft", It.IsAny<Func<Recipe, ConsoleColor>?>())).Returns((Recipe?)null);
        else
            SelectRecipe(_commonRecipeId, confirm: false);
        Craft("Craft Rune");
        RoomAction(QuitRoom);

        Enter();

        Assert.AreEqual(8, IngredientQuantity(_runtimePlayer, _commonEssenceId));
        Assert.AreEqual(2, IngredientQuantity(_runtimePlayer, _uncommonEssenceId));
        Assert.AreEqual(4, RuneQuantity(_runtimePlayer, _commonRuneId, 1));
        Assert.AreEqual(1, RuneQuantity(_runtimePlayer, _commonRuneId, 2));
        Assert.AreEqual(before.Gold, _runtimePlayer.AvailableGold());
        _output.Verify(o => o.WriteLine("\nRune crafting cancelled.", ConsoleColor.Yellow), Times.Once);
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), cancelSelector ? Times.Never() : Times.Once());
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_NewSessionAfterCrafting_ReloadsOriginalSavedResources()
    {
        var before = ReadSavedState();
        StartSession();
        SelectRecipe(_commonRecipeId);
        Craft("Craft Rune");
        RoomAction(QuitRoom);
        Enter();
        var firstPlayer = _runtimePlayer;
        Assert.AreEqual(5, IngredientQuantity(firstPlayer, _commonEssenceId));
        Assert.AreEqual(5, RuneQuantity(firstPlayer, _commonRuneId, 1));
        AssertNoPersistence(before);

        StartSession(familyTheme: true);

        Assert.AreNotSame(firstPlayer, _runtimePlayer);
        Assert.AreEqual(8, IngredientQuantity(_runtimePlayer, _commonEssenceId));
        Assert.AreEqual(4, RuneQuantity(_runtimePlayer, _commonRuneId, 1));
        Assert.AreEqual(1, RuneQuantity(_runtimePlayer, _commonRuneId, 2));
        Assert.AreEqual(5, IngredientQuantity(firstPlayer, _commonEssenceId));
        Assert.AreEqual(5, RuneQuantity(firstPlayer, _commonRuneId, 1));
        RoomAction(QuitRoom);
        Enter();
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_MerchantGiftedIngredient_CanCraftAdditionalRareRuneWithoutPersistence()
    {
        var before = ReadSavedState();
        StartSession();
        Assert.AreEqual(0, IngredientQuantity(_runtimePlayer, _rareEssenceId));
        Assert.AreEqual(0, RuneQuantity(_runtimePlayer, _rareRuneId, 1));

        _input.Setup(i => i.ReadKey()).Returns(() =>
        {
            Assert.IsTrue(_dungeon.Merchant.HasReceivedStarterPack);
            Assert.AreEqual(1, IngredientQuantity(_runtimePlayer, _rareEssenceId));
            Assert.AreEqual(1, RuneQuantity(_runtimePlayer, _rareRuneId, 1));
            return new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false);
        });
        SelectRecipe(_rareRecipeId);
        RoomAction(MerchantAction);
        Craft("Craft Rune");
        RoomAction(QuitRoom);

        Enter();

        Assert.IsTrue(_dungeon.Merchant.HasMetMerchant);
        Assert.IsTrue(_dungeon.Merchant.HasReceivedStarterPack);
        Assert.AreEqual(0, IngredientQuantity(_runtimePlayer, _rareEssenceId));
        Assert.AreEqual(2, RuneQuantity(_runtimePlayer, _rareRuneId, 1));
        _input.Verify(i => i.ReadKey(), Times.Once);
        _output.Verify(o => o.WriteLine(CraftingMenu, ConsoleColor.Cyan), Times.Exactly(2));
        AssertNoPersistence(before);
    }
}