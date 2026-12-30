using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.Menus;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using ConsoleGameEntities.Models.Entities.Inventories;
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
[TestClass]
public class CompletionIntegrationTests
{
    private const int Level = 10;
    private const string DirectionPrompt = "Select a direction to move";
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string MerchantMenu = "\n=== Merchant ===";
    private const string CraftingMenu = "\n=== Crafting Table ===";
    private const string EquipmentMenu = "\n=== Equipment Management ===";
    private const string ExitLabel = "Exit Dungeon";
    private const string Cleared = "You have cleared the dungeon of monsters. Congratulations!";
    private const string Success = "\nYou have successfully completed the dungeon!";
    private const string Saved = "Your character progress has been saved.";

    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private Mock<IRandomProvider> _random = null!;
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
    private int _ingredientId;
    private int _recipeId;
    private int _fireId;
    private int _iceId;
    private const string SwordName = "Saved Sword";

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
        var crafting = new CraftingHelper(_output.Object, _input.Object, recipeDao, craftingService, new RecipeMenu(recipeDao, _input.Object, _output.Object));
        var equipment = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);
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
        _service = new DungeonService(io.Object, _playerHelper, scaling, _factory.Object,
            _configuration.Object, navigation, navigationHelper, merchant, crafting, equipment, combat, NullLogger<DungeonService>.Instance);

        SeedCharacter();
        SeedInventory();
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

        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Completion Hero");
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

        var persistedLevel = _context.Players.AsNoTracking().Where(p => p.Id == _savedPlayerId).Select(p => p.Level).Single();
        var configuration = new DungeonConfiguration(persistedLevel, familyTheme ? null : MythosType.Olympian,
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
                Assert.AreEqual(persistedLevel, player.Level);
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
                Assert.IsTrue(_directions.Count > 0);
                var direction = _directions.Dequeue();
                CollectionAssert.Contains(options, direction);
                return direction;
            });
    }

    private int ResolveSelection(int count)
    {
        var lines = _output.Invocations.Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
            .Select(i => i.Arguments[0]).OfType<string>().ToArray();
        var start = Array.FindLastIndex(lines, line => line == NavigationMenu || line == MerchantMenu ||
            line == CraftingMenu || line == EquipmentMenu);
        Assert.IsTrue(start >= 0, "No action menu displayed.");
        var menu = lines[start];
        var options = lines.Skip(start + 1).ToArray();
        if (menu == NavigationMenu)
            _roomMenus.Add(options);

        Assert.IsTrue(_actions.Count > 0, "Unexpected additional menu.");
        var action = _actions.Dequeue();
        Assert.AreEqual(action.Menu, menu);
        if (action.Label.StartsWith("0. ", StringComparison.Ordinal))
        {
            CollectionAssert.Contains(options, action.Label);
            return 0;
        }

        var matches = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {action.Label}")).ToArray();
        Assert.AreEqual(1, matches.Length, $"Expected one option for {action.Label}.");
        return matches.Single();
    }

    private void RoomAction(string action) => _actions.Enqueue((NavigationMenu, action));
    private void Exit() => RoomAction(ExitLabel);
    private void Quit() => RoomAction("0. Return to Main Menu");
    private void Move(string direction) { RoomAction("Move to Another Room"); _directions.Enqueue(direction); }
    private void Equipment(string action)
    {
        RoomAction("Manage Equipment");
        _actions.Enqueue((EquipmentMenu, action));
        _actions.Enqueue((EquipmentMenu, "0. Back"));
    }

    private void Craft(string action)
    {
        RoomAction("Craft Runes");
        _actions.Enqueue((CraftingMenu, action));
        _actions.Enqueue((CraftingMenu, "0. Back"));
    }

    private void Enter()
    {
        _service.EnterDungeon();
        Assert.AreEqual(0, _actions.Count);
        Assert.AreEqual(0, _directions.Count);
        _factory.VerifyNoOtherCalls();
        _configuration.VerifyNoOtherCalls();
    }

    private static Weapon WeaponFixture(string name) => new()
    {
        Name = name, Description = $"Test weapon: {name}", ItemType = "Weapon",
        RequiredLevel = 1, AttackPower = 12, DamageType = DamageType.Martial,
        Durability = 20, Weight = 1m, Value = 20m
    };

    private void SeedInventory()
    {
        var ingredient = new Ingredient { Name = "Completion Essence", ComponentType = ComponentType.Essence, EssenceRarity = RarityLevel.Common };
        var fire = new WeaponRune { Name = "Completion Fire Rune", RuneType = "WeaponRune", Rarity = RarityLevel.Common,
            Element = ElementType.Fire, Power = 2, Duration = 3 };
        var ice = new WeaponRune { Name = "Completion Ice Rune", RuneType = "WeaponRune", Rarity = RarityLevel.Common,
            Element = ElementType.Ice, Power = 2, Duration = 3 };
        _context.Ingredients.Add(ingredient);
        _context.Runes.AddRange(fire, ice);
        _context.SaveChanges();
        var recipe = new Recipe
        {
            Name = "Completion Ice Recipe", RuneId = ice.Id,
            Ingredients = [new RecipeIngredient { IngredientId = ingredient.Id, Quantity = 2 }]
        };
        _context.Recipes.Add(recipe);
        _context.SaveChanges();
        _ingredientId = ingredient.Id;
        _fireId = fire.Id;
        _iceId = ice.Id;
        _recipeId = recipe.Id;
        _context.ChangeTracker.Clear();

        var dao = new PlayerDao(_context);
        var player = dao.GetPlayerByIdNoTracking(_savedPlayerId)!;
        var essence = _context.Ingredients.AsNoTracking().Single(i => i.Id == _ingredientId);
        var rune = _context.Runes.AsNoTracking().Single(r => r.Id == _fireId);
        player.AddIngredient(essence, 5);
        player.AddRune(rune, 1);
        player.AddRune(rune, 1);
        var sword = WeaponFixture(SwordName);
        player.Inventory.AddItem(sword);
        _playerHelper.SavePlayer(player);
        _context.ChangeTracker.Clear();
        player = dao.GetPlayerByIdNoTracking(_savedPlayerId)!;
        sword = player.Inventory.Items.OfType<Weapon>().Single();
        player.Equip(sword);
        player.EquipRune(sword, Stack(player, _fireId));
        _playerHelper.SavePlayer(player);
        _context.ChangeTracker.Clear();

        var saved = dao.GetPlayerByIdNoTracking(_savedPlayerId)!;
        Assert.AreEqual(5, IngredientQuantity(saved));
        Assert.AreEqual(2, Quantity(saved, _fireId));
        Assert.AreEqual(1, Stack(saved, _fireId).GetNumberOfUnequippedCopies());
        Assert.IsTrue(saved.Inventory.Items.OfType<Weapon>().Single().IsEquipped());
        _context.ChangeTracker.Clear();
    }

    private static InventoryRune Stack(Player player, int id)
        => player.Inventory.Runes.Single(r => r.RuneId == id && r.Tier == 1);

    private static int Quantity(Player player, int id)
        => player.Inventory.Runes.SingleOrDefault(r => r.RuneId == id && r.Tier == 1)?.Quantity ?? 0;

    private int IngredientQuantity(Player player)
        => player.Inventory.Ingredients.SingleOrDefault(i => i.IngredientId == _ingredientId)?.Quantity ?? 0;

    private void SelectCraftedRune()
    {
        _input.Setup(i => i.Selector(It.IsAny<List<Recipe>>(), It.IsAny<Func<Recipe, string>>(),
            "Select a rune to craft", It.IsAny<Func<Recipe, ConsoleColor>?>()))
            .Returns((List<Recipe> offered, Func<Recipe, string> _, string _, Func<Recipe, ConsoleColor>? _) => offered.Single(r => r.Id == _recipeId));
        _input.Setup(i => i.ConfirmAction("crafting Completion Ice Rune (Tier 1)")).Returns(true);
    }

    private void SelectItem(string prompt, Item item)
    {
        _input.Setup(i => i.SelectItem(prompt, It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns((string _, List<Item> offered, string? _) => offered.Single(i => ReferenceEquals(i, item)));
    }

    private void SelectIceRune(Weapon sword)
    {
        SelectItem("Select an item to equip a rune on", sword);
        _input.Setup(i => i.Selector(It.IsAny<List<InventoryRune>>(), It.IsAny<Func<InventoryRune, string>>(),
            $"Select a rune for {sword.Name}", It.IsAny<Func<InventoryRune, ConsoleColor>?>()))
            .Returns((List<InventoryRune> offered, Func<InventoryRune, string> _, string _, Func<InventoryRune, ConsoleColor>? _) =>
                offered.Single(r => r.RuneId == _iceId && r.Tier == 1));
    }

    private Player Reload()
    {
        using var db = NewContext();
        return new PlayerDao(db).GetPlayerByIdNoTracking(_savedPlayerId)
            ?? throw new AssertFailedException("Saved player not found.");
    }

    private sealed record SavedState(int Id, int Level, int MaxHealth, int InventoryId, decimal Gold, decimal Capacity,
        string Items, string Runes, string Ingredients, int ItemRows, int AttachmentRows);

    private SavedState ReadSavedState()
    {
        using var db = NewContext();
        var player = new PlayerDao(db).GetPlayerByIdNoTracking(_savedPlayerId)!;
        var items = string.Join(";", player.Inventory.Items.OrderBy(i => i.Id).Select(i =>
        {
            var equipment = i as IEquippable;
            var attachment = equipment?.EquippedRune?.InventoryRune;
            return $"{i.Id}:{i.Name}:{i.Durability}:{equipment?.IsEquipped()}:{attachment?.RuneId}:{attachment?.Tier}";
        }));
        var runes = string.Join(";", player.Inventory.Runes.OrderBy(r => r.RuneId).ThenBy(r => r.Tier)
            .Select(r => $"{r.RuneId}:{r.Tier}:{r.Quantity}:{r.EquippedRunes.Count}"));
        var ingredients = string.Join(";", player.Inventory.Ingredients.OrderBy(i => i.IngredientId)
            .Select(i => $"{i.IngredientId}:{i.Quantity}"));
        return new SavedState(player.Id, player.Level, player.MaxHealth, player.Inventory.Id, player.Inventory.Gold,
            player.Inventory.Capacity, items, runes, ingredients, db.Items.Count(), db.EquippedRunes.Count());
    }

    private void AssertNoPersistence(SavedState before)
    {
        Assert.AreEqual(EntityState.Detached, _context.Entry(_runtimePlayer).State);
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
        _context.SaveChanges();
        Assert.AreEqual(before, ReadSavedState());
        _output.Verify(o => o.WriteLine(Saved, ConsoleColor.Cyan), Times.Never());
    }

    private Player AssertPersistedCompletion(SavedState before)
    {
        var saved = Reload();
        Assert.AreEqual(before.Level + 1, saved.Level);
        Assert.AreEqual(_runtimePlayer.Level, saved.Level);
        Assert.AreEqual(_runtimePlayer.MaxHealth, saved.MaxHealth);
        Assert.AreEqual(_runtimePlayer.Inventory.Gold, saved.Inventory.Gold);
        Assert.AreEqual(_runtimePlayer.Inventory.Capacity, saved.Inventory.Capacity);
        Assert.AreEqual(before.Id, saved.Id);
        Assert.AreEqual(before.InventoryId, saved.Inventory.Id);
        using var db = NewContext();
        Assert.AreEqual(1, db.Players.Count());
        Assert.AreEqual(1, db.Inventories.Count());
        Assert.AreEqual(1, db.Archetypes.Count());
        Assert.AreEqual(2, db.Skills.Count());
        Assert.AreEqual(10m, db.Archetypes.AsNoTracking().Single().AttackBonus);
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
        _output.Verify(o => o.WriteLine(Success, ConsoleColor.Green), Times.Once());
        _output.Verify(o => o.WriteLine(Saved, ConsoleColor.Cyan), Times.Once());
        return saved;
    }

    private Monster AddMonster()
    {
        var monster = MonsterDefinitionRules.Create(ThreatLevel.Low);
        monster.CurrentHealth = 50;
        monster.Room = _north;
        _north.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);
        return monster;
    }

    #endregion

    [TestMethod]
    public void EnterDungeon_ExitClearedDungeon_PersistsNormalLevelUpAndRuntimeGold()
    {
        var before = ReadSavedState();
        StartSession();
        _runtimePlayer.Inventory.Gold += 150m;
        var gold = _runtimePlayer.AvailableGold();
        Assert.AreEqual(before, ReadSavedState());
        Exit();

        Enter();

        var saved = AssertPersistedCompletion(before);
        Assert.IsTrue(saved.Inventory.Gold > gold);
        Assert.IsTrue(saved.MaxHealth > before.MaxHealth);
        Assert.AreEqual(2, Quantity(saved, _fireId));
        Assert.AreEqual(5, IngredientQuantity(saved));
        _output.Verify(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan), Times.Once());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EnterDungeon_QuitRegardlessOfClearStatus_DiscardsRuntimeChanges(bool cleared)
    {
        var before = ReadSavedState();
        StartSession();
        if (!cleared)
            AddMonster();
        _runtimePlayer.Inventory.Gold += 150m;
        _runtimePlayer.Inventory.AddItem(WeaponFixture("Discarded Reward"));
        _runtimePlayer.Inventory.Ingredients.Single().Quantity -= 2;
        Quit();

        Enter();

        Assert.AreEqual(before.Level, _runtimePlayer.Level);
        Assert.AreEqual(cleared, _roomMenus.Single().Any(l => l.EndsWith(". Exit Dungeon", StringComparison.Ordinal)));
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_DeadPlayerInClearedDungeon_DoesNotSaveOrLevelUp()
    {
        var before = ReadSavedState();
        StartSession();
        _runtimePlayer.CurrentHealth = 0;
        _runtimePlayer.Inventory.Gold += 150m;
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

        Enter();

        Assert.AreEqual(before.Level, _runtimePlayer.Level);
        AssertNoPersistence(before);
        _output.Verify(o => o.WriteLine(Cleared, ConsoleColor.Green), Times.Never());
        _output.Verify(o => o.WriteLine("You have died! Your dungeon expedition is over.", ConsoleColor.Red), Times.Once());
    }

    [TestMethod]
    public void EnterDungeon_ReturnToEntranceAfterLastMonsterDefeated_PersistsCompletion()
    {
        var before = ReadSavedState();
        StartSession();
        var monster = AddMonster();
        Move("North");
        Move("South");
        Exit();
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) =>
        {
            var choice = ResolveSelection(count);
            if (_roomMenus.Count == 2)
            {
                // Simulate completed combat; this suite exercises the completion boundary.
                monster.CurrentHealth = 0;
                monster.IngredientsLooted = true;
                monster.TreasureLooted = true;
            }
            return choice;
        });

        Enter();

        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        Assert.AreEqual(3, _roomMenus.Count);
        Assert.IsFalse(_roomMenus[0].Any(l => l.EndsWith(". Exit Dungeon", StringComparison.Ordinal)));
        Assert.IsFalse(_roomMenus[1].Any(l => l.EndsWith(". Exit Dungeon", StringComparison.Ordinal)));
        Assert.IsTrue(_roomMenus[2].Any(l => l.EndsWith(". Exit Dungeon", StringComparison.Ordinal)));
        _output.Verify(o => o.WriteLine(Cleared, ConsoleColor.Green), Times.Once());
        AssertPersistedCompletion(before);
    }

    [TestMethod]
    public void EnterDungeon_BuyEquipCraftAndAttachRune_CompletionPersistsAllRewards()
    {
        var before = ReadSavedState();
        StartSession();
        _dungeon.Merchant.HasMetMerchant = true;
        _runtimePlayer.Inventory.Gold = 1000m;
        var purchased = WeaponFixture("Purchased Completion Sword");
        var price = purchased.GetBuyPrice();
        _itemFactory.Setup(f => f.CreateMerchantItems(It.IsAny<int>())).Returns(() => new List<Item> { purchased });
        _dungeon.Merchant.UpdateMerchantItems(_dungeon.Level);
        _itemFactory.Setup(f => f.TargetedStockRefresh(purchased, _dungeon.Level)).Returns((Item?)null);
        _input.Setup(i => i.SelectItem("Select an item to purchase", It.IsAny<List<Item>>(), "buy"))
            .Returns((string _, List<Item> offered, string? _) => offered.Single(i => ReferenceEquals(i, purchased)));
        _input.Setup(i => i.ConfirmAction($"purchasing {purchased.Name} for {price:F2} gold")).Returns(true);
        SelectItem("Select an item to equip", purchased);
        SelectCraftedRune();
        SelectIceRune(purchased);
        RoomAction("Speak To Merchant");
        _actions.Enqueue((MerchantMenu, "Buy Items"));
        _actions.Enqueue((MerchantMenu, "0. Leave Merchant"));
        Equipment("Equip Item");
        Craft("Craft Rune");
        Equipment("Equip Rune");
        Exit();
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) =>
        {
            var choice = ResolveSelection(count);
            if (_actions.Count == 0)
            {
                Assert.AreEqual(1000m - price, _runtimePlayer.AvailableGold());
                Assert.AreEqual(3, IngredientQuantity(_runtimePlayer));
                Assert.IsTrue(purchased.IsEquipped());
                Assert.IsNotNull(purchased.EquippedRune);
                Assert.AreEqual(before, ReadSavedState(), "Rewards must remain runtime-only until completion.");
            }
            return choice;
        });

        Enter();

        var saved = AssertPersistedCompletion(before);
        var sword = saved.Inventory.Items.OfType<Weapon>().Single(w => w.Name == purchased.Name);
        Assert.IsTrue(purchased.Id > 0);
        Assert.AreEqual(purchased.Id, sword.Id);
        Assert.IsTrue(sword.IsEquipped());
        Assert.AreSame(sword, saved.Equipment.OfType<Weapon>().Single());
        Assert.AreSame(Stack(saved, _iceId), sword.EquippedRune!.InventoryRune);
        Assert.AreEqual(1, Quantity(saved, _iceId));
        Assert.AreEqual(0, Stack(saved, _iceId).GetNumberOfUnequippedCopies());
        Assert.AreEqual(3, IngredientQuantity(saved));
        Assert.AreEqual(2, Quantity(saved, _fireId));
        var old = saved.Inventory.Items.OfType<Weapon>().Single(w => w.Name == SwordName);
        Assert.IsFalse(old.IsEquipped());
        Assert.AreSame(Stack(saved, _fireId), old.EquippedRune!.InventoryRune);
        Assert.AreEqual(before.ItemRows + 1, ReadSavedState().ItemRows);
        Assert.AreEqual(before.AttachmentRows + 1, ReadSavedState().AttachmentRows);
        Assert.IsFalse(_dungeon.Merchant.GetMerchantItems().Contains(purchased));
    }

    [TestMethod]
    public void EnterDungeon_CraftAndReplaceRune_CompletionPersistsDestroyedCopyAndNewAttachment()
    {
        var before = ReadSavedState();
        StartSession();
        var sword = _runtimePlayer.Inventory.Items.OfType<Weapon>().Single();
        SelectCraftedRune();
        SelectIceRune(sword);
        _input.Setup(i => i.ConfirmAction($"replacing Completion Fire Rune with Completion Ice Rune on {sword.Name}")).Returns(true);
        Craft("Craft Rune");
        Equipment("Equip Rune");
        Exit();

        Enter();

        var saved = AssertPersistedCompletion(before);
        var persistedSword = saved.Inventory.Items.OfType<Weapon>().Single();
        Assert.AreEqual(1, Quantity(saved, _fireId));
        Assert.AreEqual(1, Stack(saved, _fireId).GetNumberOfUnequippedCopies());
        Assert.AreEqual(0, Stack(saved, _fireId).EquippedRunes.Count);
        Assert.AreEqual(1, Quantity(saved, _iceId));
        Assert.AreEqual(0, Stack(saved, _iceId).GetNumberOfUnequippedCopies());
        Assert.AreSame(Stack(saved, _iceId), persistedSword.EquippedRune!.InventoryRune);
        Assert.AreSame(persistedSword.EquippedRune, Stack(saved, _iceId).EquippedRunes.Single());
        Assert.AreEqual(3, IngredientQuantity(saved));
        Assert.AreEqual(before.AttachmentRows, ReadSavedState().AttachmentRows);
    }

    [TestMethod]
    public void EnterDungeon_CompletionThenNewSession_ReloadsPersistedRewardsAndProgressesAgain()
    {
        var before = ReadSavedState();
        StartSession();
        var firstPlayer = _runtimePlayer;
        var reward = WeaponFixture("First Completion Reward");
        firstPlayer.Inventory.AddItem(reward);
        Exit();
        Enter();
        AssertPersistedCompletion(before);
        Assert.IsTrue(reward.Id > 0);

        var afterFirst = ReadSavedState();
        StartSession(familyTheme: true);
        Assert.AreNotSame(firstPlayer, _runtimePlayer);
        Assert.AreEqual(before.Level + 1, _runtimePlayer.Level);
        Assert.AreEqual(afterFirst.Gold, _runtimePlayer.Inventory.Gold);
        Assert.IsTrue(_runtimePlayer.Inventory.Items.Any(i => i.Id == reward.Id));
        Assert.AreEqual(afterFirst.Level, _dungeon.Level);
        Exit();

        Enter();

        var saved = AssertPersistedCompletion(afterFirst);
        Assert.AreEqual(before.Level + 2, saved.Level);
        Assert.AreEqual(before.Level + 1, firstPlayer.Level);
        Assert.AreEqual(before.ItemRows + 1, ReadSavedState().ItemRows);
        Assert.AreEqual(2, saved.Inventory.Items.Count);
    }

    [TestMethod]
    public void CompleteDungeon_RepeatedCall_DoesNotPersistSecondLevelUp()
    {
        var before = ReadSavedState();
        StartSession();
        Exit();
        Enter();
        AssertPersistedCompletion(before);
        var completed = ReadSavedState();

        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());

        Assert.AreEqual(completed, ReadSavedState());
        Assert.AreEqual(before.Level + 1, _runtimePlayer.Level);
        _output.Verify(o => o.WriteLine(Saved, ConsoleColor.Cyan), Times.Once());
    }
}