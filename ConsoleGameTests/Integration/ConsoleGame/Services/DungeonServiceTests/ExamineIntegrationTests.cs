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
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Services.DungeonServiceTests;

// Uses real dungeon orchestration, navigation, examination, reward calculation, and SQLite persistence.
// Procedural generation and configuration are fixed to make the gameplay path deterministic.
[TestClass]
public class ExamineIntegrationTests
{
    private const string RoomMenu = "\n=== Room Actions ===";
    private const string ExamineAction = "Examine Monsters";
    private const string MoveAction = "Move to Another Room";
    private const string QuitAction = "Return to Main Menu";
    private readonly Queue<(string Label, Action? Before)> _actions = new();
    private readonly List<string[]> _menus = [];

    private void QueueAction(string label, Action? before = null) => _actions.Enqueue((label, before));

    private void QueueActions(params string[] labels)
    {
        foreach (var label in labels)
            QueueAction(label);
    }

    private int ReadRoomAction(int count)
    {
        var lines = _output.Invocations
            .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
            .Select(i => i.Arguments[0]).OfType<string>().ToArray();
        var start = Array.FindLastIndex(lines, line => line == RoomMenu);
        Assert.IsTrue(start >= 0, "No room actions menu was displayed.");
        var options = lines.Skip(start + 1).ToArray();
        CollectionAssert.Contains(options, $"0. {QuitAction}");
        _menus.Add(options);
        Assert.IsTrue(_actions.Count > 0, "Unexpected additional room menu.");
        var (label, before) = _actions.Dequeue();

        if (label == QuitAction)
        {
            before?.Invoke();
            return 0;
        }

        var matching = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {label}")).ToArray();
        Assert.AreEqual(1, matching.Length, $"Expected exactly one menu option for {label}.");
        before?.Invoke();
        return matching.Single();
    }

    private static bool HasOption(string[] options, string label)
        => options.Any(line => line.EndsWith($". {label}", StringComparison.Ordinal));

    private void CheckMenu(int index, string label, bool available)
        => Assert.AreEqual(available, HasOption(_menus[index], label),
            $"Unexpected availability of {label} in menu {index + 1}.");

    private const int Level = 10;
    private const string ExaminePrompt = "Select a monster to examine";
    private const string DirectionPrompt = "Select a direction to move";

    private const string WarningTemplate =
        "Treasure collection failed for player {PlayerName}. Player ID: {PlayerId}, Dungeon: {DungeonLevel}, Room: {RoomName}, Monster: {MonsterName}";

    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<ILogger<LootHelper>> _lootLogger = null!;
    private DungeonService _service = null!;
    private PlayerHelper _playerHelper = null!;
    private Player _player = null!;
    private Dungeon _dungeon = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Room _east = null!;
    private int _savedPlayerId;
    private int _lowIngredientId;
    private int _bossIngredientId;
    private decimal _savedGold;
    private int _savedItems;
    private readonly Queue<string> _directions = new();
    private readonly Queue<Func<List<Monster>, Monster?>> _selections = new();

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
        _random = new Mock<IRandomProvider>();
        _random.Setup(r => r.NextDouble()).Returns(0D);
        _lootLogger = new Mock<ILogger<LootHelper>>();

        var io = new Mock<IIoManager>(MockBehavior.Strict);
        io.SetupGet(i => i.InputManager).Returns(_input.Object);
        io.SetupGet(i => i.OutputManager).Returns(_output.Object);

        var archetypes = new ArchetypeDao(_context);
        _playerHelper = new PlayerHelper(_input.Object, _output.Object, new PlayerDao(_context), archetypes,
            NullLogger<PlayerHelper>.Instance);
        var scaling = new MonsterScalingProfileService(archetypes, new(0M));
        var navigation = new RoomNavigationService(NullLogger<RoomNavigationService>.Instance);
        var navigationHelper = new RoomNavigationHelper(io.Object, new MapManager(_output.Object, _input.Object));
        var lootService =
            new LootService(new MonsterDropDao(_context), _random.Object, NullLogger<LootService>.Instance);
        var lootHelper = new LootHelper(io.Object, lootService, _lootLogger.Object);

        var equipment = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);
        var consumables =
            new CombatConsumableHelper(_input.Object, _output.Object, NullLogger<CombatConsumableHelper>.Instance);
        var combatItems = new CombatItemHelper(equipment, consumables);
        var scheduler = new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance);
        var coordinator = new CombatRoundCoordinator(scheduler, NullLogger<CombatRoundCoordinator>.Instance,
            NullLogger<DamageResolver>.Instance);
        var combatDisplay = new CombatDisplayHelper(new CombatActionDisplayHelper(_output.Object),
            new CombatMenuDisplayHelper(_output.Object));
        var combatSkills = new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance);
        var combat = new CombatHelper(_input.Object, _output.Object, combatItems, coordinator, combatDisplay,
            combatSkills, NullLogger<CombatHelper>.Instance);
        var merchant = new MerchantHelper(_input.Object, _output.Object, Mock.Of<IRandomProvider>(),
            new Mock<IRecipeDao>(MockBehavior.Strict).Object, NullLogger<MerchantHelper>.Instance);
        var recipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        var recipeMenu = new RecipeMenu(recipes.Object, _input.Object, _output.Object);
        var crafting = new CraftingHelper(_output.Object, _input.Object, recipes.Object,
            new Mock<ICraftingService>(MockBehavior.Strict).Object, recipeMenu);

        _service = new DungeonService(io.Object, _playerHelper, scaling, _factory.Object, _configuration.Object,
            navigation, navigationHelper, merchant, crafting, equipment, combat, lootHelper,
            NullLogger<DungeonService>.Instance);

        SeedCharacter();
        SeedDrops();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context?.Dispose();
        _connection?.Dispose();
    }

    private GameContext NewContext() => new(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);

    private void SeedCharacter()
    {
        var definition = CreateArchetype("Examination Integration Warrior", ArchetypeType.Martial, 30);
        definition.IsCore = true;
        definition.AttackBonus = 10M;
        definition.DefenseBonus = 5M;
        definition.ResistanceBonus = 4M;
        definition.Speed = 3M;
        definition.Skills.Add(CreateSkill("Examination Strike", TestSkillType.Martial));
        var ultimate = CreateSkill("Examination Ultimate", TestSkillType.Ultimate);
        ultimate.RequiredLevel = 3;
        definition.Skills.Add(ultimate);
        _context.Archetypes.Add(definition);
        _context.SaveChanges();

        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Examination Hero");
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> choices, Func<Archetype, string> _, string _, Func<Archetype, ConsoleColor>? _) =>
                choices.Single(a => a.Id == definition.Id));

        var player = _playerHelper.InitializePlayer(true) ??
                     throw new AssertFailedException("Unable to create saved character.");
        while (player.Level < Level)
            player.LevelUp();
        player.Inventory.Gold = 20M;
        player.Inventory.Capacity = 100M;
        _playerHelper.SavePlayer(player);
        _savedPlayerId = player.Id;
        _savedGold = player.Inventory.Gold;
        _savedItems = player.Inventory.Items.Count;
        _context.ChangeTracker.Clear();
        _input.Reset();
    }

    private void SeedDrops()
    {
        // Use explicitly seeded definitions rather than depending on production seed rates.
        var low = CreateIngredient("Examination Test Essence", ComponentType.Essence, RarityLevel.Common);
        var boss = CreateIngredient("Examination Test Core", ComponentType.Core);
        _context.MonsterDrops.Add(CreateMonsterDrop(ElementType.Fire, ThreatLevel.Low, low, 100M));
        _context.MonsterDrops.Add(CreateMonsterDrop(ElementType.Fire, ThreatLevel.Boss, boss, 100M));
        _context.SaveChanges();
        _lowIngredientId = low.Id;
        _bossIngredientId = boss.Id;
        _context.ChangeTracker.Clear();
    }

    private void Start(bool uncleared = true)
    {
        _entrance = new Room("Entrance", "The dungeon entrance.");
        _north = new Room("North Room", "The examination room.");
        _east = new Room("East Room", "An unrelated room.");
        _entrance.North = _north;
        _north.South = _entrance;
        _north.East = _east;
        _east.West = _north;
        var config =
            new DungeonConfiguration(Level, MythosType.Olympian, null, DungeonSize.Small, DungeonBalance.Balanced);
        _dungeon = new Dungeon(_random.Object);
        _dungeon.SetParameters(Level, config.Size, config.Balance, config.Mythos, config.Family);
        _dungeon.Rooms = [_entrance, _north, _east];
        _dungeon.Monsters = [];
        _dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());
        if (uncleared)
            AddMonster(new Monster { Name = "Remote living monster", CurrentHealth = 10, Level = Level }, _east);

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> choices, Func<Player, string> _, string _, Func<Player, ConsoleColor>? _) =>
                choices.Single(p => p.Id == _savedPlayerId));
        _configuration.Setup(c => c.EstablishDungeonConfiguration(It.IsAny<IPlayer>())).Returns((IPlayer player) =>
        {
            _player = (Player)player;
            Assert.AreEqual(_savedPlayerId, player.Id);
            Assert.AreEqual(Level, player.Level);
            return config;
        });
        _configuration.Setup(c => c.ConfirmDungeonConfiguration(config)).Returns(true);
        _factory.Setup(f => f.CreateDungeon(Level, config.Size, config.Balance, It.IsAny<MonsterScalingProfile>(),
            config.Mythos, config.Family)).Returns(_dungeon);

        Assert.IsTrue(_service.SetUpDungeon());
        Assert.AreSame(_entrance, _player.CurrentRoom);
        Assert.AreEqual(EntityState.Detached, _context.Entry(_player).State);
        Assert.AreEqual(_savedGold, _player.Inventory.Gold);

        _input.Reset();
        _output.Invocations.Clear();
        _factory.Invocations.Clear();
        _configuration.Invocations.Clear();
        _random.Invocations.Clear();
        _lootLogger.Invocations.Clear();
        _actions.Clear();
        _menus.Clear();
        _directions.Clear();
        _selections.Clear();
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int count, bool _) => ReadRoomAction(count));
        _input.Setup(i => i.Selector(It.IsAny<List<string>>(), It.IsAny<Func<string, string>>(), DirectionPrompt,
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> choices, Func<string, string> _, string _, Func<string, ConsoleColor>? _) =>
            {
                Assert.IsTrue(_directions.Count > 0, "Unexpected direction selector.");
                var direction = _directions.Dequeue();
                CollectionAssert.Contains(choices, direction);
                return direction;
            });
        _input.Setup(i => i.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(), ExaminePrompt,
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((List<Monster> choices, Func<Monster, string> display, string _, Func<Monster, ConsoleColor>? _) =>
            {
                Assert.IsTrue(_selections.Count > 0, "Unexpected monster examination selector.");
                var currentRoom = _player.CurrentRoom!;
                var expected = currentRoom.Monsters.Where(m => m.CurrentHealth <= 0).ToList();
                Assert.AreEqual(expected.Count, choices.Count);
                for (var index = 0; index < expected.Count; index++)
                {
                    Assert.AreSame(expected[index], choices[index]);
                    Assert.AreEqual(choices[index].Name, display(choices[index]));
                }

                return _selections.Dequeue()(choices);
            });
    }

    private Monster AddMonster(Monster monster, Room? room = null)
    {
        var location = room ?? _north;
        monster.Room = location;
        location.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);
        return monster;
    }

    private Monster AddCorpse(string name, bool treasure = true, Room? room = null)
        => AddMonster(new Monster
        {
            Name = name, Level = Level, CurrentHealth = 0, MaxHealth = 10,
            Affinity = ElementType.Fire, ThreatLevel = ThreatLevel.Low,
            Treasure = treasure ? NewTreasure(name + " Sword") : null
        }, room);

    private BossMonster AddBoss(bool treasure = true)
    {
        var boss = new BossMonster
        {
            Name = "Defeated Fire Boss", Level = Level, CurrentHealth = 0, MaxHealth = 100,
            Affinity = ElementType.Fire, ThreatLevel = ThreatLevel.Boss,
            Treasure = treasure ? NewTreasure("Boss Sword") : null
        };
        AddMonster(boss);
        return boss;
    }

    private static Item NewTreasure(string name)
    {
        var item = CreateItem(name, 1, 5, TestItemType.Weapon);
        item.Weight = 5M;
        return item;
    }

    private void QueueMove(string direction)
    {
        QueueAction(MoveAction);
        _directions.Enqueue(direction);
    }

    private void QueueExamination(Monster? selection, Action<List<Monster>>? inspect = null)
    {
        QueueAction(ExamineAction);
        _selections.Enqueue(choices =>
        {
            if (selection is not null)
                Assert.IsTrue(choices.Any(m => ReferenceEquals(m, selection)), "Expected monster was not offered.");
            inspect?.Invoke(choices);
            return selection;
        });
    }

    private void Enter()
    {
        _service.EnterDungeon();
        Assert.AreEqual(0, _actions.Count, "Not all scripted room actions were consumed.");
        Assert.AreEqual(0, _selections.Count, "Not all monster selections were consumed.");
        Assert.AreEqual(0, _directions.Count, "Not all movement selections were consumed.");
        _factory.VerifyNoOtherCalls();
        _configuration.VerifyNoOtherCalls();
    }

    private static void AssertRemoved(Dungeon dungeon, Monster monster)
    {
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);
        Assert.IsFalse(monster.Room!.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private void AssertPresent(Monster monster)
    {
        Assert.IsTrue(monster.Room!.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsTrue(_dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private int Quantity(Player player, int id) =>
        player.Inventory.Ingredients.SingleOrDefault(i => i.IngredientId == id)?.Quantity ?? 0;

    private int ExpectedRolls(ThreatLevel threat) => new MonsterDropDao(_context)
        .GetDropsByElementTypeAndThreatLevel(ElementType.Fire, threat).Count;

    private Player Reload()
    {
        using var verification = NewContext();
        return new PlayerDao(verification).GetPlayerByIdNoTracking(_savedPlayerId)
               ?? throw new AssertFailedException("Saved player is missing.");
    }

    private void AssertNoWarnings()
        => Assert.AreEqual(0, _lootLogger.Invocations.Count(i => i.Method.Name == nameof(ILogger.Log)));

    private void AssertOneTreasureWarning(Monster monster)
    {
        var log = _lootLogger.Invocations.Single(i => i.Method.Name == nameof(ILogger.Log));
        Assert.AreEqual(LogLevel.Warning, (LogLevel)log.Arguments[0]);
        Assert.IsInstanceOfType<TreasureException>(log.Arguments[3]);
        var state =
            ((IEnumerable<KeyValuePair<string, object?>>)log.Arguments[2]).ToDictionary(k => k.Key, k => k.Value);
        Assert.AreEqual(WarningTemplate, state["{OriginalFormat}"]);
        Assert.AreEqual(_player.Id, state["PlayerId"]);
        Assert.AreEqual(_player.Name, state["PlayerName"]);
        Assert.AreEqual(Level, state["DungeonLevel"]);
        Assert.AreEqual(monster.Room!.Name, state["RoomName"]);
        Assert.AreEqual(monster.Name, state["MonsterName"]);
        var error = (TreasureException)log.Arguments[3]!;
        _output.Verify(o => o.WriteLine($"\n{error.Message}", ConsoleColor.Red), Times.Once());
    }

    [TestMethod]
    public void EnterDungeon_ExamineDefeatedMonster_CollectsRealTreasureAndIngredientsAndUpdatesMenu()
    {
        Start();
        var monster = AddCorpse("Goblin");
        var treasure = monster.Treasure!;
        var rolls = ExpectedRolls(ThreatLevel.Low);
        QueueMove("North");
        QueueExamination(monster);
        QueueAction(QuitAction);

        Enter();

        Assert.IsTrue(_player.Inventory.Items.Any(i => ReferenceEquals(i, treasure)));
        Assert.AreEqual(1, Quantity(_player, _lowIngredientId));
        Assert.IsNull(monster.Treasure);
        AssertRemoved(_dungeon, monster);
        Assert.AreSame(_north, _player.CurrentRoom);
        CheckMenu(0, ExamineAction, false);
        CheckMenu(1, ExamineAction, true);
        CheckMenu(2, ExamineAction, false);
        _random.Verify(r => r.NextDouble(), Times.Exactly(rolls));
        Assert.AreEqual(0, _player.ActionItems.Count);
        AssertNoWarnings();
    }

    [TestMethod]
    public void EnterDungeon_ExamineMonsterWithoutTreasure_CollectsIngredientsAndRemovesCorpse()
    {
        Start();
        var monster = AddCorpse("Empty Goblin", treasure: false);
        var originalItems = _player.Inventory.Items.Count;
        QueueMove("North");
        QueueExamination(monster);
        QueueAction(QuitAction);

        Enter();

        Assert.AreEqual(originalItems, _player.Inventory.Items.Count);
        Assert.AreEqual(1, Quantity(_player, _lowIngredientId));
        AssertRemoved(_dungeon, monster);
        CheckMenu(2, ExamineAction, false);
        AssertNoWarnings();
    }

    [TestMethod]
    public void EnterDungeon_ExamineBoss_CollectsNormalGoldRewardIngredientsAndTreasure()
    {
        Start();
        var boss = AddBoss();
        var treasure = boss.Treasure!;
        var previousGold = _player.Inventory.Gold;
        QueueMove("North");
        QueueExamination(boss);
        QueueAction(QuitAction);

        Enter();

        Assert.AreEqual(previousGold + 150M, _player.Inventory.Gold,
            "Dungeon bosses must not receive the boss-only floor bonus.");
        Assert.IsTrue(boss.GoldLooted);
        Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
        Assert.IsTrue(_player.Inventory.Items.Any(i => ReferenceEquals(i, treasure)));
        AssertRemoved(_dungeon, boss);
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.StartsWith("You collected ", StringComparison.Ordinal) &&
                    message.EndsWith(" gold from Defeated Fire Boss!", StringComparison.Ordinal)),
                ConsoleColor.Magenta), Times.Once());
        AssertNoWarnings();
    }

    [TestMethod]
    public void EnterDungeon_BossTreasureTooHeavy_CollectsMandatoryRewardsAndRetryDoesNotDuplicateThem()
    {
        Start();
        var boss = AddBoss();
        var treasure = boss.Treasure!;
        var previousGold = _player.Inventory.Gold;
        var previousItems = _player.Inventory.Items.Count;
        var rolls = ExpectedRolls(ThreatLevel.Boss);
        _player.Inventory.Capacity = 1M;

        QueueMove("North");
        QueueExamination(boss);
        QueueAction(ExamineAction, () =>
        {
            AssertOneTreasureWarning(boss);
            Assert.AreEqual(previousGold + 150M, _player.Inventory.Gold);
            Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
            Assert.IsTrue(boss.GoldLooted);
            Assert.IsTrue(boss.IngredientsLooted);
            Assert.IsFalse(boss.TreasureLooted);
            Assert.AreSame(treasure, boss.Treasure);
            Assert.AreEqual(previousItems, _player.Inventory.Items.Count);
            AssertPresent(boss);
            Assert.AreEqual(0, _player.ActionItems.Count);
            _player.Inventory.Capacity = 100M;
        });
        _selections.Enqueue(choices =>
        {
            Assert.AreSame(boss, choices.Single());
            return boss;
        });
        QueueAction(QuitAction);

        Enter();

        AssertOneTreasureWarning(boss);
        Assert.AreEqual(previousGold + 150M, _player.Inventory.Gold);
        Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
        Assert.AreEqual(previousItems + 1, _player.Inventory.Items.Count);
        Assert.AreEqual(1, _player.Inventory.Items.Count(i => ReferenceEquals(i, treasure)));
        AssertRemoved(_dungeon, boss);
        _random.Verify(r => r.NextDouble(), Times.Exactly(rolls));
        _output.Verify(
            o => o.WriteLine(
                It.Is<string>(message =>
                    message.StartsWith("You collected ", StringComparison.Ordinal) &&
                    message.EndsWith(" gold from Defeated Fire Boss!", StringComparison.Ordinal)),
                ConsoleColor.Magenta), Times.Once());
        CheckMenu(1, ExamineAction, true);
        CheckMenu(2, ExamineAction, true);
        CheckMenu(3, ExamineAction, false);
    }

    [TestMethod]
    public void EnterDungeon_CancelExaminationThenRetry_DoesNotRollOrCollectUntilConfirmedSelection()
    {
        Start();
        var monster = AddCorpse("Goblin");
        var treasure = monster.Treasure!;
        QueueMove("North");
        QueueExamination(null);
        QueueAction(ExamineAction, () =>
        {
            AssertPresent(monster);
            Assert.IsFalse(monster.IngredientsLooted);
            Assert.IsFalse(monster.TreasureLooted);
            Assert.AreSame(treasure, monster.Treasure);
            Assert.AreEqual(0, Quantity(_player, _lowIngredientId));
            _random.Verify(r => r.NextDouble(), Times.Never());
        });
        _selections.Enqueue(choices => choices.Single());
        QueueAction(QuitAction);

        Enter();

        _output.Verify(o => o.WriteLine("\nMonster inspection cancelled.", ConsoleColor.Yellow), Times.Once());
        Assert.AreEqual(1, Quantity(_player, _lowIngredientId));
        AssertRemoved(_dungeon, monster);
        AssertNoWarnings();
    }

    [TestMethod]
    public void EnterDungeon_ExamineMultipleCorpses_OnlyProcessesSelectedReferencesInCurrentRoom()
    {
        Start();
        var first = AddCorpse("Same Goblin");
        var second = AddCorpse("Same Goblin");
        first.Id = second.Id = 7;
        first.Treasure = NewTreasure("First Goblin Sword");
        second.Treasure = NewTreasure("Second Goblin Sword");
        var remote = AddCorpse("Remote Goblin", room: _east);
        var firstTreasure = first.Treasure!;
        var secondTreasure = second.Treasure!;
        var remoteTreasure = remote.Treasure!;
        QueueMove("North");
        QueueExamination(second, choices =>
        {
            Assert.AreEqual(2, choices.Count);
            Assert.AreSame(first, choices[0]);
            Assert.AreSame(second, choices[1]);
        });
        QueueAction(ExamineAction, () =>
        {
            AssertPresent(first);
            Assert.IsFalse(first.IngredientsLooted);
            Assert.AreSame(firstTreasure, first.Treasure);
            AssertRemoved(_dungeon, second);
        });
        _selections.Enqueue(choices =>
        {
            Assert.AreSame(first, choices.Single());
            return first;
        });
        QueueAction(QuitAction);

        Enter();

        AssertRemoved(_dungeon, first);
        AssertRemoved(_dungeon, second);
        AssertPresent(remote);
        Assert.AreSame(remoteTreasure, remote.Treasure);
        Assert.IsFalse(remote.IngredientsLooted);
        Assert.AreEqual(2, Quantity(_player, _lowIngredientId));
        Assert.IsTrue(_player.Inventory.Items.Any(i => ReferenceEquals(i, firstTreasure)));
        Assert.IsTrue(_player.Inventory.Items.Any(i => ReferenceEquals(i, secondTreasure)));
        Assert.IsFalse(_player.Inventory.Items.Any(i => ReferenceEquals(i, remoteTreasure)));
        AssertNoWarnings();
    }

    [TestMethod]
    public void EnterDungeon_ExamineStaleSelection_DoesNotCollectFromRemovedMonster()
    {
        Start();
        var monster = AddCorpse("Removed Goblin");
        var treasure = monster.Treasure!;
        QueueMove("North");
        QueueExamination(monster, _ =>
        {
            _north.Monsters.RemoveAll(m => ReferenceEquals(m, monster));
            _dungeon.Monsters.RemoveAll(m => ReferenceEquals(m, monster));
        });
        QueueAction(QuitAction);

        Enter();

        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreSame(treasure, monster.Treasure);
        Assert.AreEqual(0, Quantity(_player, _lowIngredientId));
        _random.Verify(r => r.NextDouble(), Times.Never());
        _output.Verify(
            o => o.WriteLine("\nThe selected monster is no longer available to examine.", ConsoleColor.Yellow),
            Times.Once());
        CheckMenu(2, ExamineAction, false);
        AssertNoWarnings();
    }

    [TestMethod]
    public void EnterDungeon_CombatVictoryThenExamine_CollectsRewardsFromActuallyDefeatedMonster()
    {
        Start();
        var monster = AddMonster(new Monster
        {
            Name = "Combat Goblin", Level = Level, CurrentHealth = 1, MaxHealth = 1,
            Affinity = ElementType.Fire, ThreatLevel = ThreatLevel.Low,
            AttackPower = 0, DefensePower = 0, Resistance = 0, DodgeChance = 0,
            AggressionLevel = 0, DamageType = DamageType.Martial,
            Treasure = NewTreasure("Combat Goblin Sword")
        });
        var treasure = monster.Treasure!;
        var weapon = (Weapon)CreateItem("Test Combat Weapon", 1, 100, TestItemType.Weapon);
        weapon.Weight = 1M;
        weapon.Durability = 100;
        _player.Inventory.AddItem(weapon);
        _player.Equip(weapon);
        _player.Archetype.Speed = 100M;
        _player.ClearActionItems();
        _input.SetupSequence(i => i.ReadMenuChoice(It.IsAny<int>(), false)).Returns(1)
            .Throws(new AssertFailedException("Expected a single decisive basic attack."));
        _input.Setup(i => i.ReadKey()).Returns(default(ConsoleKeyInfo));

        QueueMove("North");
        QueueAction("Fight Monsters");
        QueueExamination(monster, _ =>
        {
            Assert.IsTrue(monster.CurrentHealth <= 0);
            AssertPresent(monster);
            Assert.IsFalse(monster.IngredientsLooted);
            Assert.IsFalse(monster.TreasureLooted);
            Assert.AreSame(treasure, monster.Treasure);
        });
        QueueAction(QuitAction);

        Enter();

        AssertRemoved(_dungeon, monster);
        Assert.IsTrue(_player.Inventory.Items.Any(i => ReferenceEquals(i, treasure)));
        Assert.AreEqual(1, Quantity(_player, _lowIngredientId));
        CheckMenu(1, "Fight Monsters", true);
        CheckMenu(1, ExamineAction, false);
        CheckMenu(2, ExamineAction, true);
        CheckMenu(3, ExamineAction, false);
        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), false), Times.Once());
        _input.Verify(i => i.ReadKey(), Times.Once());
        AssertNoWarnings();
    }

    [TestMethod]
    public void EnterDungeon_ExamineThenQuit_LeavesPersistedPlayerUnchanged()
    {
        Start(uncleared: false);
        var boss = AddBoss();
        var treasure = boss.Treasure!;
        QueueMove("North");
        QueueExamination(boss);
        QueueMove("South");
        QueueAction(QuitAction);

        Enter();

        AssertRemoved(_dungeon, boss);
        Assert.AreEqual(_savedGold + 150M, _player.Inventory.Gold);
        Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
        Assert.IsTrue(_player.Inventory.Items.Any(i => ReferenceEquals(i, treasure)));

        var persisted = Reload();
        Assert.AreEqual(Level, persisted.Level);
        Assert.AreEqual(_savedGold, persisted.Inventory.Gold);
        Assert.AreEqual(_savedItems, persisted.Inventory.Items.Count);
        Assert.AreEqual(0, Quantity(persisted, _bossIngredientId));
        Assert.IsFalse(persisted.Inventory.Items.Any(i => i.Name == treasure.Name));
    }

    [TestMethod]
    public void EnterDungeon_ExamineThenComplete_PersistsCollectedRewardsAndOneLevelUp()
    {
        // Arrange
        Start(uncleared: false);
        var boss = AddBoss();
        var treasure = boss.Treasure!;

        var expectedGoldBeforeCompletion = _savedGold + 150M;
        var goldBeforeCompletion = 0M;

        QueueMove("North");
        QueueExamination(boss);
        QueueMove("South");

        QueueAction("Exit Dungeon", () =>
        {
            // Verify loot rewards independently of level-up rewards.
            AssertRemoved(_dungeon, boss);
            Assert.IsTrue(boss.GoldLooted);
            Assert.AreEqual(Level, _player.Level);
            Assert.AreEqual(expectedGoldBeforeCompletion, _player.Inventory.Gold);
            Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
            Assert.AreSame(_entrance, _player.CurrentRoom);

            goldBeforeCompletion = _player.Inventory.Gold;
        });

        // Act
        Enter();

        // Assert - runtime state.
        AssertRemoved(_dungeon, boss);
        Assert.AreEqual(Level + 1, _player.Level);

        Assert.IsTrue(_player.Inventory.Gold > goldBeforeCompletion,
            "Dungeon completion should award level-up gold in addition to collected boss gold.");

        Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
        Assert.AreSame(_entrance, _player.CurrentRoom);

        // Assert - persisted state.
        var persisted = Reload();

        Assert.AreEqual(Level + 1, persisted.Level);
        Assert.AreEqual(_player.Inventory.Gold, persisted.Inventory.Gold);
        Assert.AreEqual(1, Quantity(persisted, _bossIngredientId));

        var stored = persisted.Inventory.Items.Single(i => i.Name == treasure.Name);

        Assert.IsTrue(stored.Id > 0);
        Assert.AreEqual(treasure.Id, stored.Id);
        Assert.AreEqual(treasure.Value, stored.Value);
        Assert.AreEqual(treasure.Weight, stored.Weight);
        Assert.AreEqual(_savedItems + 1, persisted.Inventory.Items.Count);

        _output.Verify(o => o.WriteLine("Your character progress has been saved.", ConsoleColor.Cyan), Times.Once());

        AssertNoWarnings();
    }
}