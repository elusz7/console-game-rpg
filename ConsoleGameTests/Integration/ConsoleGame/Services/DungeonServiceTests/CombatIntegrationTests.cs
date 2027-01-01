using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;
using ConsoleGame.GameDao;
using ConsoleGame.Managers;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGameTests.Integration.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class CombatIntegrationTests
{
    private const int Level = 10;
    private const string RoomMenu = "\n=== Room Actions ===";
    private const string Fight = "Fight Monsters";
    private const string QuitLabel = "0. Return to Main Menu";
    private const string Victory = "\nYou have defeated all the monsters in the room!";
    private const string Continue = "You are now free to continue exploring.";
    private const string Cleared = "You have cleared the dungeon of monsters. Congratulations!";
    private const string Pause = "\nPress any key to continue...";
    private const string Death = "You have died! Your dungeon expedition is over.";
    private const string Saved = "Your character progress has been saved.";
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<ILogger<DungeonService>> _logger = null!;
    private DungeonService _service = null!;
    private Player _player = null!;
    private Dungeon _dungeon = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Room _east = null!;
    private readonly Queue<string> _roomActions = new();
    private readonly Queue<int> _combatActions = new();
    private readonly List<string[]> _roomMenus = [];
    private Action<string>? _beforeRoomAction;
    private Action? _beforeCombatAction;
    private int _combatReads;

    private static IRandomProvider FixedRandom()
    {
        var mock = new Mock<IRandomProvider>();
        mock.Setup(r => r.NextDouble()).Returns(0.99);
        mock.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        mock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);
        return mock.Object;
    }

    private static void GiveWeapon(Player player)
    {
        var weapon = new Weapon(FixedRandom())
        {
            Name = "Dungeon Test Sword", Description = "Combat fixture", ItemType = "Weapon",
            AttackPower = 100, DamageType = DamageType.Martial, RequiredLevel = 1,
            Durability = Item.MAX_DURABILITY, Weight = 1m, Value = 25m
        };
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
    }

    private CombatHelper BuildCombat(EquipmentHelper equipment) => new(
        _input.Object, _output.Object,
        new CombatItemHelper(equipment, new CombatConsumableHelper(_input.Object, _output.Object,
            NullLogger<CombatConsumableHelper>.Instance)),
        new CombatRoundCoordinator(new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance),
            NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance),
        new CombatDisplayHelper(new CombatActionDisplayHelper(_output.Object),
            new CombatMenuDisplayHelper(_output.Object)),
        new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance), NullLogger<CombatHelper>.Instance);

    private void InitMocks()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        _configuration = new Mock<IDungeonConfigurationHelper>(MockBehavior.Strict);
        _logger = new Mock<ILogger<DungeonService>>();
        _logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
    }

    private IIoManager BuildIo()
    {
        var io = new Mock<IIoManager>(MockBehavior.Strict);
        io.SetupGet(i => i.InputManager).Returns(_input.Object);
        io.SetupGet(i => i.OutputManager).Returns(_output.Object);
        return io.Object;
    }

    private void ArrangeDungeon(int level)
    {
        _entrance = new Room("Entrance", "The dungeon entrance.");
        _north = new Room("North Room", "Combat chamber.");
        _east = new Room("East Room", "Another chamber.");
        _entrance.North = _north;
        _north.South = _entrance;
        _north.East = _east;
        _east.West = _north;
        var config = new DungeonConfiguration(level, MythosType.Olympian, null,
            DungeonSize.Small, DungeonBalance.Balanced);
        _dungeon = new Dungeon(FixedRandom());
        _dungeon.SetParameters(config.Level, config.Size, config.Balance, config.Mythos, config.Family);
        _dungeon.Rooms = [_entrance, _north, _east];
        _dungeon.Monsters = [];
        _dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());

        _configuration.Setup(c => c.EstablishDungeonConfiguration(It.IsAny<IPlayer>()))
            .Returns((IPlayer player) =>
            {
                _player = (Player)player;
                return config;
            });
        _configuration.Setup(c => c.ConfirmDungeonConfiguration(config)).Returns(true);
        _factory.Setup(f => f.CreateDungeon(config.Level, config.Size, config.Balance,
            It.IsAny<MonsterScalingProfile>(),It.IsAny<ArchetypeType>(), config.Mythos, config.Family)).Returns(_dungeon);
        Assert.IsTrue(_service.SetUpDungeon());
        Assert.AreSame(_entrance, _player.CurrentRoom);

        _input.Reset();
        _output.Invocations.Clear();
        _logger.Invocations.Clear();
        _factory.Invocations.Clear();
        _configuration.Invocations.Clear();
        _roomActions.Clear();
        _combatActions.Clear();
        _roomMenus.Clear();
        _beforeRoomAction = null;
        _beforeCombatAction = null;
        _combatReads = 0;

        // Room menus allow Back; the basic combat menu does not.
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) => ReadRoomChoice(count));
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), false)).Returns((int count, bool _) =>
        {
            _combatReads++;
            _beforeCombatAction?.Invoke();
            Assert.IsTrue(_combatActions.Count > 0, "Unexpected combat menu request.");
            var selection = _combatActions.Dequeue();
            Assert.IsTrue(selection >= 1 && selection <= count);
            return selection;
        });
        _input.Setup(i => i.ConfirmAction("making a follow-up attack")).Returns(false);
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));
    }

    private int ReadRoomChoice(int count)
    {
        var lines = _output.Invocations.Where(i => i.Method.Name == nameof(IOutputManager.WriteLine))
            .Select(i => i.Arguments.FirstOrDefault()).OfType<string>().ToArray();
        var start = Array.FindLastIndex(lines, line => line == RoomMenu);
        Assert.IsTrue(start >= 0, "Room menu was not displayed.");
        var options = lines.Skip(start + 1).ToArray();
        _roomMenus.Add(options);
        Assert.IsTrue(_roomActions.Count > 0, "Unexpected room menu request.");
        var action = _roomActions.Dequeue();
        _beforeRoomAction?.Invoke(action);
        if (action == QuitLabel)
        {
            CollectionAssert.Contains(options, QuitLabel);
            return 0;
        }

        var matches = Enumerable.Range(1, count)
            .Where(index => options.Contains($"{index}. {action}")).ToArray();
        Assert.AreEqual(1, matches.Length, $"Expected one room option: {action}");
        return matches.Single();
    }

    private void RoomActions(params string[] actions)
    {
        foreach (var action in actions)
            _roomActions.Enqueue(action);
    }

    private void CombatActions(params int[] actions)
    {
        foreach (var action in actions)
            _combatActions.Enqueue(action);
    }

    private void Enter()
    {
        _service.EnterDungeon();
        Assert.AreEqual(0, _roomActions.Count, "Unused room actions.");
        Assert.AreEqual(0, _combatActions.Count, "Unused combat actions.");
        _factory.VerifyNoOtherCalls();
        _configuration.VerifyNoOtherCalls();
    }

    private Monster AddMonster(Room room, string name = "Goblin", int health = 1, bool fullyLooted = false)
    {
        var monster = new Monster(FixedRandom())
        {
            Name = name, Level = Level, CurrentHealth = health, MaxHealth = Math.Max(1, health),
            AggressionLevel = 1, AttackPower = 1, DefensePower = 0, Resistance = 0,
            DodgeChance = 0, DamageType = DamageType.Martial, Skills = [],
            Strategy = new DefaultStrategy(), IngredientsLooted = fullyLooted, TreasureLooted = fullyLooted,
            Room = room
        };
        room.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);
        return monster;
    }

    private void LethalPlayerEffect()
    {
        _player.CurrentHealth = 1;
        _player.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(ElementType.Fire), 1000, 3));
    }

    private void AssertPresent(Room room, Monster monster)
    {
        Assert.IsTrue(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsTrue(_dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private void AssertRemoved(Room room, Monster monster)
    {
        Assert.IsFalse(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(_dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private void AssertMessage(string message, ConsoleColor color, int count = 1)
        => _output.Verify(o => o.WriteLine(message, color), Times.Exactly(count));

    private void AssertNoVictory()
    {
        AssertMessage(Victory, ConsoleColor.Green, 0);
        AssertMessage(Continue, ConsoleColor.Cyan, 0);
        AssertMessage(Cleared, ConsoleColor.Green, 0);
        AssertMessage(Saved, ConsoleColor.Cyan, 0);
    }
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerHelper _playerHelper = null!;
    private int _savedId;
    private readonly Queue<string> _directions = new();

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();

        InitMocks();
        var io = BuildIo();
        var archetypes = new ArchetypeDao(_context);
        _playerHelper = new PlayerHelper(_input.Object, _output.Object, new PlayerDao(_context),
            archetypes, NullLogger<PlayerHelper>.Instance);
        var navigation = new RoomNavigationService(NullLogger<RoomNavigationService>.Instance);
        var map = new MapManager(_output.Object, _input.Object);
        var roomHelper = new RoomNavigationHelper(io, map);
        var recipes = new RecipeDao(_context);
        var merchant = new MerchantHelper(_input.Object, _output.Object, FixedRandom(),
            recipes, NullLogger<MerchantHelper>.Instance);
        var craftingService = new CraftingService(new RuneDao(_context), new IngredientDao(_context),
            recipes, NullLogger<CraftingService>.Instance);
        var crafting = new CraftingHelper(_output.Object, _input.Object, recipes,
            craftingService, new RecipeMenu(recipes, _input.Object, _output.Object));
        var equipment = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);
        var scaling = new MonsterScalingProfileService(archetypes, new(0M));
        _service = new DungeonService(io, _playerHelper, scaling, _factory.Object,
            _configuration.Object, navigation, roomHelper, merchant, crafting,
            equipment, BuildCombat(equipment), Mock.Of<ILootHelper>(), _logger.Object);

        SeedCharacter();
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> choices, Func<Player, string> _, string _, Func<Player, ConsoleColor>? _) =>
                choices.Single(p => p.Id == _savedId));
        ArrangeDungeon(Level);

        Assert.AreEqual(EntityState.Detached, _context.Entry(_player).State);
        _directions.Clear();
        _input.Setup(i => i.Selector(It.IsAny<List<string>>(), It.IsAny<Func<string, string>>(),
            "Select a direction to move", It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> options, Func<string, string> _, string _, Func<string, ConsoleColor>? _) =>
            {
                Assert.IsTrue(_directions.Count > 0, "Unexpected movement request.");
                var direction = _directions.Dequeue();
                CollectionAssert.Contains(options, direction);
                return direction;
            });
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private GameContext NewContext() => new(
        new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);

    private void SeedCharacter()
    {
        var definition = CreateArchetype("Integration Warrior", ArchetypeType.Martial, 30);
        definition.IsCore = true;
        definition.Skills.Add(CreateSkill("Integration Strike", TestSkillType.Martial));
        _context.Archetypes.Add(definition);
        _context.SaveChanges();
        var id = definition.Id;
        _context.ChangeTracker.Clear();

        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("Dungeon Combat Integration Hero");
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> options, Func<Archetype, string> _, string _, Func<Archetype, ConsoleColor>? _) =>
                options.Single(a => a.Id == id));
        var player = _playerHelper.InitializePlayer(true)
            ?? throw new AssertFailedException("Unable to seed character.");
        while (player.Level < Level) player.LevelUp();
        GiveWeapon((Player)player);
        _playerHelper.SavePlayer(player);
        _savedId = player.Id;
        Assert.IsTrue(_savedId > 0);
        _context.ChangeTracker.Clear();
        _input.Reset();
    }

    private void Move(string direction)
    {
        RoomActions("Move to Another Room");
        _directions.Enqueue(direction);
    }

    private void EnterAndVerifyDirections()
    {
        Enter();
        Assert.AreEqual(0, _directions.Count, "Unused navigation directions.");
    }

    private Player Reload()
    {
        using var db = NewContext();
        return new PlayerDao(db).GetPlayerByIdNoTracking(_savedId)
            ?? throw new AssertFailedException("Persisted player was not found.");
    }

    private static Weapon Sword(Player player) => player.Inventory.Items.OfType<Weapon>().Single();

    private sealed record SavedState(int SavedLevel, int MaxHealth, decimal Gold, decimal Capacity, int InventoryId,
        int WeaponId, int Durability, bool Equipped, int IngredientQuantity, int RuneQuantity, int Items);

    private SavedState ReadSavedState()
    {
        var player = Reload();
        var weapon = Sword(player);
        return new SavedState(player.Level, player.MaxHealth, player.Inventory.Gold, player.Inventory.Capacity,
            player.Inventory.Id, weapon.Id, weapon.Durability, weapon.IsEquipped(),
            player.Inventory.Ingredients.Sum(i => i.Quantity), player.Inventory.Runes.Sum(r => r.Quantity),
            player.Inventory.Items.Count);
    }

    private void AssertNoPersistence(SavedState before)
    {
        Assert.AreEqual(EntityState.Detached, _context.Entry(_player).State);
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
        _context.SaveChanges();
        Assert.AreEqual(before, ReadSavedState());
        AssertMessage(Saved, ConsoleColor.Cyan, 0);
    }

    private void AssertPersistedCompletion(SavedState before, int attacks)
    {
        var saved = Reload();
        var weapon = Sword(saved);
        Assert.AreEqual(before.SavedLevel + 1, saved.Level);
        Assert.AreEqual(_player.Level, saved.Level);
        Assert.AreEqual(_player.MaxHealth, saved.MaxHealth);
        Assert.AreEqual(_player.Inventory.Gold, saved.Inventory.Gold);
        Assert.AreEqual(_player.Inventory.Capacity, saved.Inventory.Capacity);
        Assert.AreEqual(before.InventoryId, saved.Inventory.Id);
        Assert.AreEqual(before.WeaponId, weapon.Id);
        Assert.AreEqual(before.Durability - attacks, weapon.Durability);
        Assert.AreEqual(Sword(_player).Durability, weapon.Durability);
        Assert.AreSame(weapon, saved.Equipment.OfType<Weapon>().Single());
        Assert.AreEqual(before.Items, saved.Inventory.Items.Count);
        using var db = NewContext();
        Assert.AreEqual(1, db.Players.Count());
        Assert.AreEqual(1, db.Inventories.Count());
        Assert.AreEqual(1, db.Items.Count());
        AssertMessage("\nYou have successfully completed the dungeon!", ConsoleColor.Green);
        AssertMessage(Saved, ConsoleColor.Cyan);
    }

    [TestMethod]
    public void EnterDungeon_RealAttackDefeatsMonster_ResumesRoomAndQuitDiscardsDurability()
    {
        var before = ReadSavedState();
        var monster = AddMonster(_north, fullyLooted: true);
        var other = AddMonster(_east, "Other", health: 50);
        Move("North");
        RoomActions(Fight, QuitLabel);
        CombatActions(1);

        EnterAndVerifyDirections();

        Assert.AreSame(_north, _player.CurrentRoom);
        Assert.IsTrue(monster.CurrentHealth <= 0);
        AssertRemoved(_north, monster);
        AssertPresent(_east, other);
        Assert.AreEqual(50, other.CurrentHealth);
        Assert.AreEqual(before.Durability - 1, Sword(_player).Durability);
        Assert.AreEqual(before.SavedLevel, _player.Level);
        AssertMessage(Victory, ConsoleColor.Green);
        AssertMessage(Cleared, ConsoleColor.Green, 0);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_LastMonsterDefeatedThenReturnAndExit_PersistsCombatDurabilityAndProgression()
    {
        var before = ReadSavedState();
        var monster = AddMonster(_north, fullyLooted: true);
        Move("North");
        RoomActions(Fight);
        Move("South");
        RoomActions("Exit Dungeon");
        CombatActions(1);
        _beforeRoomAction = action =>
        {
            if (action == "Exit Dungeon")
            {
                AssertRemoved(_north, monster);
                Assert.AreEqual(before.SavedLevel, _player.Level);
                Assert.AreEqual(before.Durability - 1, Sword(_player).Durability);
                Assert.AreEqual(before, ReadSavedState(), "Combat changes must not reach SQLite before completion.");
            }
        };

        EnterAndVerifyDirections();

        Assert.AreSame(_entrance, _player.CurrentRoom);
        AssertMessage(Cleared, ConsoleColor.Green);
        AssertPersistedCompletion(before, attacks: 1);
    }

    [TestMethod]
    public void EnterDungeon_TwoSeparateRooms_RealCombatClearsDungeonOnlyAfterFinalEncounter()
    {
        var before = ReadSavedState();
        var first = AddMonster(_north, "First", fullyLooted: true);
        var second = AddMonster(_east, "Second", fullyLooted: true);
        Move("North");
        RoomActions(Fight);
        Move("East");
        RoomActions(Fight);
        Move("West");
        Move("South");
        RoomActions("Exit Dungeon");
        CombatActions(1, 1);

        _beforeRoomAction = action =>
        {
            if (action == "Move to Another Room" && ReferenceEquals(_player.CurrentRoom, _north) &&
                first.CurrentHealth <= 0 && second.CurrentHealth > 0)
            {
                AssertMessage(Cleared, ConsoleColor.Green, 0);
                AssertPresent(_east, second);
            }
            if (action == "Exit Dungeon")
                Assert.AreEqual(before, ReadSavedState());
        };

        EnterAndVerifyDirections();

        AssertRemoved(_north, first);
        AssertRemoved(_east, second);
        Assert.AreEqual(0, _dungeon.Monsters.Count);
        AssertMessage(Victory, ConsoleColor.Green, 2);
        AssertMessage(Cleared, ConsoleColor.Green);
        AssertPersistedCompletion(before, attacks: 2);
    }

    [TestMethod]
    public void EnterDungeon_UnlootedDefeatedMonster_RemainsInCollectionsWithoutPersistingRewards()
    {
        var before = ReadSavedState();
        var monster = AddMonster(_north, fullyLooted: false);
        AddMonster(_east, "Other", health: 50);
        Move("North");
        RoomActions(Fight, QuitLabel);
        CombatActions(1);

        EnterAndVerifyDirections();

        Assert.IsTrue(monster.CurrentHealth <= 0);
        AssertPresent(_north, monster);
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        AssertMessage(Victory, ConsoleColor.Green);
        AssertMessage(Cleared, ConsoleColor.Green, 0);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_CombatDeath_LeavesPersistedCharacterUnchanged()
    {
        var before = ReadSavedState();
        var monster = AddMonster(_north, health: 100);
        Move("North");
        RoomActions(Fight);
        LethalPlayerEffect();

        EnterAndVerifyDirections();

        Assert.IsTrue(_player.CurrentHealth <= 0);
        Assert.AreEqual(100, monster.CurrentHealth);
        AssertPresent(_north, monster);
        Assert.AreEqual(0, _combatReads);
        AssertMessage(Death, ConsoleColor.Red);
        AssertNoVictory();
        AssertMessage(Pause, ConsoleColor.DarkCyan, 0);
        _input.Verify(i => i.ReadKey(), Times.Once);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_RealCombatThenQuitAfterClearing_DisposesUnsavedProgression()
    {
        var before = ReadSavedState();
        var monster = AddMonster(_north, fullyLooted: true);
        Move("North");
        RoomActions(Fight);
        Move("South");
        RoomActions(QuitLabel);
        CombatActions(1);

        EnterAndVerifyDirections();

        AssertRemoved(_north, monster);
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.IsTrue(_roomMenus[^1].Any(line => line.EndsWith(". Exit Dungeon", StringComparison.Ordinal)));
        AssertMessage(Cleared, ConsoleColor.Green);
        Assert.AreEqual(before.Durability - 1, Sword(_player).Durability);
        Assert.AreEqual(before.SavedLevel, _player.Level);
        AssertNoPersistence(before);
    }

    [TestMethod]
    public void EnterDungeon_CombatInputFailure_PropagatesWithoutPersisting()
    {
        var before = ReadSavedState();
        var monster = AddMonster(_north, health: 100);
        var error = new InvalidOperationException("Injected combat input failure.");
        Move("North");
        RoomActions(Fight);
        _beforeCombatAction = () => throw error;

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        AssertPresent(_north, monster);
        Assert.AreEqual(100, monster.CurrentHealth);
        AssertNoVictory();
        AssertNoPersistence(before);
    }
}