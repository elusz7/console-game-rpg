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
using ConsoleGameEntities.Interfaces.ItemAttributes;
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

// Real SQLite persistence, equipment, crafting, merchant, navigation and map rendering.
// Dungeon generation and introductory physical gifts use controlled fixtures.
// Rune, ingredient and recipe definitions are seeded in SQLite.
[TestClass]
public class EquipmentIntegrationTests
{
    private const int Level = 10;
    private const string DirectionPrompt = "Select a direction to move";
    private const string NavigationMenu = "\n=== Room Actions ===";
    private const string MerchantMenu = "\n=== Merchant ===";
    private const string EquipmentMenu = "\n=== Equipment Management ===";
    private const string EquipmentAction = "Manage Equipment";
    private const string OldSword = "Saved Sword";
    private const string NewSword = "Replacement Sword";
    private const string Helmet = "Saved Helmet";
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
    private int _armorRuneId;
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
        SeedSavedEquipment();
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

        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Equipment Integration Hero");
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
        var start = Array.FindLastIndex(lines, line => line == NavigationMenu || line == MerchantMenu || line == CraftingMenu || line == EquipmentMenu);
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
        var armorRune = new ArmorRune { Name = "Dungeon Armor Rune", RuneType = "ArmorRune", Element = ElementType.Fire, Rarity = RarityLevel.Common, Power = 2 };
        _context.Runes.AddRange(commonRune, rareRune, armorRune);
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
        _armorRuneId = armorRune.Id;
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
        player.AddRune(_context.Runes.AsNoTracking().Single(r => r.Id == _armorRuneId), 1);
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

    private static Weapon MakeWeapon(string name, int attack = 10) => new()
    {
        Name = name, Description = $"Test weapon: {name}", RequiredLevel = 1, DamageType = DamageType.Martial,
        AttackPower = attack, Weight = 1m, Value = 20m, Durability = 20
    };

    private void SeedSavedEquipment()
    {
        var dao = new PlayerDao(_context);
        var player = dao.GetPlayerByIdNoTracking(_savedPlayerId)!;
        player.Inventory.Capacity = 100m;
        player.Inventory.AddItem(MakeWeapon(OldSword));
        player.Inventory.AddItem(MakeWeapon(NewSword, 18));
        player.Inventory.AddItem(new Armor
        {
            Name = Helmet, Description = "Test helmet.", RequiredLevel = 1, ArmorType = ArmorType.Head,
            DefensePower = 8, Resistance = 4, Weight = 1m, Value = 20m, Durability = 20
        });

        _playerHelper.SavePlayer(player);
        _context.ChangeTracker.Clear();

        // Reload persisted item identities before attaching the saved rune.
        player = dao.GetPlayerByIdNoTracking(_savedPlayerId)!;
        var sword = player.Inventory.Items.OfType<Weapon>().Single(w => w.Name == OldSword);
        player.Equip(sword);
        player.EquipRune(sword, player.Inventory.Runes.Single(r => r.RuneId == _commonRuneId && r.Tier == 1));
        _playerHelper.SavePlayer(player);
        _context.ChangeTracker.Clear();

        var saved = dao.GetPlayerByIdNoTracking(_savedPlayerId)!;
        var original = saved.Inventory.Items.OfType<Weapon>().Single(w => w.Name == OldSword);
        Assert.IsTrue(original.IsEquipped());
        Assert.IsNotNull(original.EquippedRune);
        Assert.AreEqual(_commonRuneId, original.EquippedRune.InventoryRune.RuneId);
        Assert.AreEqual(4, RuneQuantity(saved, _commonRuneId, 1));
        Assert.AreEqual(3, Stack(saved, _commonRuneId).GetNumberOfUnequippedCopies());
        _context.ChangeTracker.Clear();
    }

    private T RuntimeItem<T>(string name) where T : Item
        => _runtimePlayer.Inventory.Items.OfType<T>().Single(i => i.Name == name);

    private static InventoryRune Stack(Player player, int runeId, int tier = 1)
        => player.Inventory.Runes.Single(r => r.RuneId == runeId && r.Tier == tier);

    private void EquipmentActionSelect(string label) => _actions.Enqueue((EquipmentMenu, label));
    private void Equipment(string operation)
    {
        RoomAction(EquipmentAction);
        EquipmentActionSelect(operation);
        EquipmentActionSelect("0. Back");
    }

    private void SelectItem(string prompt, Item? item)
    {
        _input.Setup(i => i.SelectItem(prompt, It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns((string _, List<Item> offered, string? _) =>
            {
                if (item != null)
                    Assert.IsTrue(offered.Any(candidate => ReferenceEquals(candidate, item)), $"Expected {item.Name} in offered items.");
                return item;
            });
    }

    private void SelectRuneFor(Item target, int runeId, int tier)
    {
        SelectItem("Select an item to equip a rune on", target);
        _input.Setup(i => i.Selector(It.IsAny<List<InventoryRune>>(), It.IsAny<Func<InventoryRune, string>>(),
            $"Select a rune for {target.Name}", It.IsAny<Func<InventoryRune, ConsoleColor>?>()))
            .Returns((List<InventoryRune> choices, Func<InventoryRune, string> _, string _, Func<InventoryRune, ConsoleColor>? _) =>
            {
                var rune = choices.Single(r => r.RuneId == runeId && r.Tier == tier);
                Assert.AreSame(Stack(_runtimePlayer, runeId, tier), rune);
                return rune;
            });
    }

    private sealed record SavedState(int PlayerId, int Level, decimal Health, decimal Gold, string Items, string Runes,
        string Ingredients, int TotalItems, int TotalAttachments);

    private static string InventoryItems(Player player) => string.Join(";", player.Inventory.Items.OrderBy(i => i.Id).Select(i =>
    {
        var equipment = i as IEquippable;
        var rune = equipment?.EquippedRune?.InventoryRune;
        return $"{i.Id}:{i.Name}:{i.Durability}:{i.Value}:{equipment?.IsEquipped()}:{rune?.RuneId}:{rune?.Tier}";
    }));

    private static string InventoryRunes(Player player) => string.Join(";", player.Inventory.Runes.OrderBy(r => r.RuneId).ThenBy(r => r.Tier)
        .Select(r => $"{r.RuneId}:{r.Tier}:{r.Quantity}:{r.GetNumberOfUnequippedCopies()}:{r.EquippedRunes.Count}"));

    private SavedState ReadSavedState()
    {
        using var db = NewContext();
        var player = new PlayerDao(db).GetPlayerByIdNoTracking(_savedPlayerId)!;
        return new SavedState(player.Id, player.Level, player.CurrentHealth, player.AvailableGold(), InventoryItems(player),
            InventoryRunes(player), string.Join(";", player.Inventory.Ingredients.OrderBy(i => i.IngredientId).Select(i => $"{i.IngredientId}:{i.Quantity}")),
            db.Items.Count(), db.EquippedRunes.Count());
    }

    private void AssertNoPersistence(SavedState before)
    {
        Assert.AreEqual(EntityState.Detached, _context.Entry(_runtimePlayer).State);
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.HasChanges(), "Equipment changes must not enter the tracked persistence graph.");
        _context.SaveChanges();
        Assert.AreEqual(before, ReadSavedState());
    }
    
    #endregion

    [TestMethod]
    public void EnterDungeon_ReplaceWeapon_UpdatesRuntimeAttackAndPreservesOwnedItems()
    {
        var before = ReadSavedState();
        StartSession();
        var original = RuntimeItem<Weapon>(OldSword);
        var replacement = RuntimeItem<Weapon>(NewSword);
        var attack = _runtimePlayer.GetStat(StatType.Attack);
        var oldRune = original.EquippedRune;
        Assert.IsTrue(original.IsEquipped());
        SelectItem("Select an item to equip", replacement);
        Equipment("Equip Item");
        RoomAction(QuitRoom);

        Enter();

        Assert.IsFalse(original.IsEquipped());
        Assert.IsTrue(replacement.IsEquipped());
        Assert.AreSame(replacement, _runtimePlayer.Equipment.OfType<Weapon>().Single());
        Assert.IsTrue(_runtimePlayer.Inventory.Items.Contains(original));
        Assert.AreSame(oldRune, original.EquippedRune, "Unequipping gear must preserve its attached rune.");
        Assert.AreEqual(attack + replacement.AttackPower - original.AttackPower, _runtimePlayer.GetStat(StatType.Attack));
        Assert.AreEqual(4, RuneQuantity(_runtimePlayer, _commonRuneId, 1));
        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_EquipArmor_ChangesRuntimeDefenseAndResistance()
    {
        var before = ReadSavedState();
        StartSession();
        var armor = RuntimeItem<Armor>(Helmet);
        var defense = _runtimePlayer.GetStat(StatType.Defense);
        var resistance = _runtimePlayer.GetStat(StatType.Resistance);
        SelectItem("Select an item to equip", armor);
        Equipment("Equip Item");
        RoomAction(QuitRoom);

        Enter();

        Assert.IsTrue(armor.IsEquipped());
        Assert.IsTrue(_runtimePlayer.Equipment.Contains(armor));
        Assert.IsTrue(_runtimePlayer.GetStat(StatType.Defense) > defense);
        Assert.IsTrue(_runtimePlayer.GetStat(StatType.Resistance) > resistance);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_UnequipWeapon_RemovesRuntimeAttackButPreservesAttachment()
    {
        var before = ReadSavedState();
        StartSession();
        var weapon = RuntimeItem<Weapon>(OldSword);
        var attack = _runtimePlayer.GetStat(StatType.Attack);
        var attachment = weapon.EquippedRune;
        SelectItem("Select an item to unequip", weapon);
        Equipment("Unequip Item");
        RoomAction(QuitRoom);

        Enter();

        Assert.IsFalse(weapon.IsEquipped());
        Assert.IsFalse(_runtimePlayer.Equipment.Contains(weapon));
        Assert.IsTrue(_runtimePlayer.Inventory.Items.Contains(weapon));
        Assert.AreSame(attachment, weapon.EquippedRune);
        Assert.AreEqual(attack - weapon.AttackPower, _runtimePlayer.GetStat(StatType.Attack));
        Assert.AreEqual(4, RuneQuantity(_runtimePlayer, _commonRuneId, 1));
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_EquipThenUnequipArmor_RestoresOriginalRuntimeStats()
    {
        var before = ReadSavedState();
        StartSession();
        var armor = RuntimeItem<Armor>(Helmet);
        var defense = _runtimePlayer.GetStat(StatType.Defense);
        var resistance = _runtimePlayer.GetStat(StatType.Resistance);
        SelectItem("Select an item to equip", armor);
        _input.Setup(i => i.SelectItem("Select an item to unequip", It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns((string _, List<Item> offered, string? _) =>
            {
                Assert.IsTrue(armor.IsEquipped());
                Assert.IsTrue(offered.Contains(armor));
                Assert.IsTrue(_runtimePlayer.GetStat(StatType.Defense) > defense);
                Assert.IsTrue(_runtimePlayer.GetStat(StatType.Resistance) > resistance);
                return armor;
            });
        Equipment("Equip Item");
        Equipment("Unequip Item");
        RoomAction(QuitRoom);

        Enter();

        Assert.IsFalse(armor.IsEquipped());
        Assert.AreEqual(defense, _runtimePlayer.GetStat(StatType.Defense));
        Assert.AreEqual(resistance, _runtimePlayer.GetStat(StatType.Resistance));
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_EquipRune_ConsumesAvailabilityNotTotalQuantity()
    {
        var before = ReadSavedState();
        StartSession();
        var weapon = RuntimeItem<Weapon>(NewSword);
        var stack = Stack(_runtimePlayer, _commonRuneId);
        Assert.IsNull(weapon.EquippedRune);
        var available = stack.GetNumberOfUnequippedCopies();
        SelectRuneFor(weapon, _commonRuneId, 1);
        Equipment("Equip Rune");
        RoomAction(QuitRoom);

        Enter();

        Assert.IsNotNull(weapon.EquippedRune);
        Assert.AreSame(stack, weapon.EquippedRune.InventoryRune);
        Assert.AreEqual(4, stack.Quantity);
        Assert.AreEqual(available - 1, stack.GetNumberOfUnequippedCopies());
        Assert.AreEqual(2, stack.EquippedRunes.Count);
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never());
        _output.Verify(o => o.WriteLine($"\nSuccessfully equipped {stack.Rune.Name} on {weapon.Name}!", ConsoleColor.Green), Times.Once());
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_EquipArmorRune_UsesCompatibleRuntimeStackAndPreservesQuantity()
    {
        var before = ReadSavedState();
        StartSession();
        var armor = RuntimeItem<Armor>(Helmet);
        var stack = Stack(_runtimePlayer, _armorRuneId);
        SelectRuneFor(armor, _armorRuneId, 1);
        Equipment("Equip Rune");
        RoomAction(QuitRoom);

        Enter();

        Assert.IsNotNull(armor.EquippedRune);
        Assert.AreSame(stack, armor.EquippedRune.InventoryRune);
        Assert.AreEqual(1, stack.Quantity);
        Assert.AreEqual(0, stack.GetNumberOfUnequippedCopies());
        Assert.AreEqual(1, stack.EquippedRunes.Count);
        AssertNoPersistence(before);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EnterDungeon_RuneReplacement_OnlyDestroysOldCopyWhenConfirmed(bool confirmed)
    {
        var before = ReadSavedState();
        StartSession();
        var weapon = RuntimeItem<Weapon>(OldSword);
        var oldStack = Stack(_runtimePlayer, _commonRuneId);
        var newStack = Stack(_runtimePlayer, _commonRuneId, 2);
        var attachment = weapon.EquippedRune;
        SelectRuneFor(weapon, _commonRuneId, 2);
        var prompt = $"replacing {oldStack.Rune.Name} with {newStack.Rune.Name} on {weapon.Name}";
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(confirmed);
        Equipment("Equip Rune");
        RoomAction(QuitRoom);

        Enter();

        _input.Verify(i => i.ConfirmAction(prompt), Times.Once());
        if (confirmed)
        {
            Assert.AreSame(newStack, weapon.EquippedRune!.InventoryRune);
            Assert.AreNotSame(attachment, weapon.EquippedRune);
            Assert.AreEqual(3, oldStack.Quantity);
            Assert.AreEqual(0, oldStack.EquippedRunes.Count);
            Assert.AreEqual(1, newStack.EquippedRunes.Count);
            Assert.AreEqual(0, newStack.GetNumberOfUnequippedCopies());
        }
        else
        {
            Assert.AreSame(attachment, weapon.EquippedRune);
            Assert.AreEqual(4, oldStack.Quantity);
            Assert.AreEqual(1, oldStack.EquippedRunes.Count);
            Assert.AreEqual(0, newStack.EquippedRunes.Count);
            Assert.AreEqual(1, newStack.GetNumberOfUnequippedCopies());
            _output.Verify(o => o.WriteLine("\nRune replacement cancelled.", ConsoleColor.Yellow), Times.Once());
        }

        Assert.AreEqual(1, newStack.Quantity);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_CancelEquipmentSelection_LeavesRuntimeInventoryUnchanged()
    {
        var before = ReadSavedState();
        StartSession();
        var items = InventoryItems(_runtimePlayer);
        var runes = InventoryRunes(_runtimePlayer);
        SelectItem("Select an item to equip", null);
        Equipment("Equip Item");
        RoomAction(QuitRoom);

        Enter();

        Assert.AreEqual(items, InventoryItems(_runtimePlayer));
        Assert.AreEqual(runes, InventoryRunes(_runtimePlayer));
        _output.Verify(o => o.WriteLine("\nEquipment selection cancelled.", ConsoleColor.Yellow), Times.Once());
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_BuyWeaponThenEquip_UpdatesRuntimeInventoryOnly()
    {
        var before = ReadSavedState();
        StartSession();
        _dungeon.Merchant.HasMetMerchant = true;
        _runtimePlayer.Inventory.Gold = 1000m;
        var purchased = MakeWeapon("Purchased Sword", 22);
        _itemFactory.Setup(f => f.CreateMerchantItems(It.IsAny<int>())).Returns(() => new List<Item> { purchased });
        _dungeon.Merchant.UpdateMerchantItems(Level);
        _itemFactory.Setup(f => f.TargetedStockRefresh(purchased, Level)).Returns((Item?)null);
        var price = purchased.GetBuyPrice();
        _input.Setup(i => i.SelectItem("Select an item to purchase", It.IsAny<List<Item>>(), "buy"))
            .Returns((string _, List<Item> offered, string? _) => offered.Single(i => ReferenceEquals(i, purchased)));
        _input.Setup(i => i.ConfirmAction($"purchasing {purchased.Name} for {price:F2} gold")).Returns(true);
        SelectItem("Select an item to equip", purchased);
        RoomAction(MerchantAction);
        _actions.Enqueue((MerchantMenu, "Buy Items"));
        _actions.Enqueue((MerchantMenu, QuitMerchant));
        Equipment("Equip Item");
        RoomAction(QuitRoom);

        Enter();

        Assert.IsTrue(purchased.IsEquipped());
        Assert.AreSame(purchased, _runtimePlayer.Equipment.OfType<Weapon>().Single());
        Assert.IsTrue(_runtimePlayer.Inventory.Items.Contains(purchased));
        Assert.AreEqual(1000m - price, _runtimePlayer.AvailableGold());
        Assert.IsFalse(_dungeon.Merchant.GetMerchantItems().Contains(purchased));
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_CraftRuneThenEquip_UsesNewRuntimeRune()
    {
        var before = ReadSavedState();
        StartSession();
        var weapon = RuntimeItem<Weapon>(NewSword);
        // No Rare stack exists until this recipe is executed.
        var ingredient = _context.Ingredients.AsNoTracking().Single(i => i.Id == _rareEssenceId);
        _runtimePlayer.AddIngredient(ingredient, 1);
        SelectRecipe(_rareRecipeId);
        SelectRuneFor(weapon, _rareRuneId, 1);
        Craft("Craft Rune");
        Equipment("Equip Rune");
        RoomAction(QuitRoom);

        Enter();

        var rune = Stack(_runtimePlayer, _rareRuneId);
        Assert.AreSame(rune, weapon.EquippedRune!.InventoryRune);
        Assert.AreEqual(1, rune.Quantity);
        Assert.AreEqual(0, rune.GetNumberOfUnequippedCopies());
        Assert.AreEqual(0, IngredientQuantity(_runtimePlayer, _rareEssenceId));
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_LethalCurse_EndsRuntimeSessionWithoutPersistingDeathOrEquipment()
    {
        var before = ReadSavedState();
        StartSession();
        var cursed = MakeWeapon("Fatal Curse");
        cursed.Curse();
        _runtimePlayer.Inventory.AddItem(cursed);
        _runtimePlayer.CurrentHealth = 1;
        SelectItem("Select an item to equip", cursed);
        RoomAction(EquipmentAction);
        EquipmentActionSelect("Equip Item");
        AllowPause();

        Enter();

        Assert.IsTrue(cursed.IsEquipped());
        Assert.IsFalse(cursed.IsCursed());
        Assert.IsTrue(_runtimePlayer.CurrentHealth <= 0);
        Assert.AreSame(_entrance, _runtimePlayer.CurrentRoom);
        _output.Verify(o => o.WriteLine("You have died! Your dungeon expedition is over.", ConsoleColor.Red), Times.Once());
        _output.Verify(o => o.WriteLine(NavigationMenu, ConsoleColor.Cyan), Times.Once());
        _input.Verify(i => i.ReadKey(), Times.Once());
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_NewSessionAfterEquipmentChanges_ReloadsOriginalItemsAndRunes()
    {
        var before = ReadSavedState();
        StartSession();
        var initialItems = InventoryItems(_runtimePlayer);
        var initialRunes = InventoryRunes(_runtimePlayer);
        var original = RuntimeItem<Weapon>(OldSword);
        var replacement = RuntimeItem<Weapon>(NewSword);
        SelectRuneFor(original, _commonRuneId, 2);
        var name = Stack(_runtimePlayer, _commonRuneId).Rune.Name;
        _input.Setup(i => i.ConfirmAction($"replacing {name} with {name} on {original.Name}")).Returns(true);
        SelectItem("Select an item to equip", replacement);
        Equipment("Equip Rune");
        Equipment("Equip Item");
        RoomAction(QuitRoom);
        Enter();

        var firstPlayer = _runtimePlayer;
        Assert.IsTrue(replacement.IsEquipped());
        Assert.AreEqual(3, RuneQuantity(firstPlayer, _commonRuneId, 1));
        Assert.AreEqual(2, original.EquippedRune!.InventoryRune.Tier);
        AssertNoPersistence(before);

        StartSession(familyTheme: true);

        Assert.AreNotSame(firstPlayer, _runtimePlayer);
        Assert.AreEqual(initialItems, InventoryItems(_runtimePlayer));
        Assert.AreEqual(initialRunes, InventoryRunes(_runtimePlayer));
        Assert.IsTrue(RuntimeItem<Weapon>(OldSword).IsEquipped());
        Assert.IsFalse(RuntimeItem<Weapon>(NewSword).IsEquipped());
        Assert.AreEqual(1, RuntimeItem<Weapon>(OldSword).EquippedRune!.InventoryRune.Tier);
        Assert.IsTrue(replacement.IsEquipped(), "The old runtime session must remain independent.");
        RoomAction(QuitRoom);
        Enter();
        AssertNoPersistence(before);
    }
}