using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Services.DungeonServiceTests;

// Real dungeon orchestration, examination, loot service, and SQLite player persistence.
// Fixed dungeon/treasure fixtures isolate the persistence boundary from procedural generation.
// Combat is substituted only to produce a deterministic death after real collection.
[TestClass]
public class DungeonLootPersistenceIntegrationTests
{
    private const string RoomMenu = "\n=== Room Actions ===";
    private const string ExamineAction = "Examine Monsters";
    private const string MoveAction = "Move to Another Room";
    private const string QuitAction = "Return to Main Menu";
    private readonly Queue<(string Label, Action? Before)> _actions = new();
    private void QueueAction(string label, Action? before = null) => _actions.Enqueue((label, before));

    private int ReadRoomAction(int count)
    {
        var lines = _output.Invocations.Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) && i.Arguments.Count > 0)
            .Select(i => i.Arguments[0]).OfType<string>().ToArray();
        var start = Array.FindLastIndex(lines, line => line == RoomMenu);
        Assert.IsTrue(start >= 0, "No room actions menu was displayed.");
        var options = lines.Skip(start + 1).ToArray();
        Assert.IsTrue(_actions.Count > 0, "Unexpected additional room menu.");
        var (label, before) = _actions.Dequeue();
        if (label == QuitAction)
        {
            CollectionAssert.Contains(options, $"0. {QuitAction}");
            before?.Invoke();
            return 0;
        }

        var matching = Enumerable.Range(1, count).Where(i => options.Contains($"{i}. {label}")).ToArray();
        Assert.AreEqual(1, matching.Length, $"Expected exactly one menu option for {label}.");
        before?.Invoke();
        return matching.Single();
    }

    private const int Level = 10;
    private const string ExaminePrompt = "Select a monster to examine";
    private const string DirectionPrompt = "Select a direction to move";

    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<ICombatHelper> _combat = null!;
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
    private int _eliteIngredientId;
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
        _combat = new Mock<ICombatHelper>(MockBehavior.Strict);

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
        var lootHelper = new LootHelper(io.Object, lootService, NullLogger<LootHelper>.Instance);

        _service = new DungeonService(io.Object, _playerHelper, scaling, _factory.Object, _configuration.Object,
            navigation, navigationHelper, new Mock<IMerchantHelper>(MockBehavior.Strict).Object,
            new Mock<ICraftingHelper>(MockBehavior.Strict).Object, new Mock<IEquipmentHelper>(MockBehavior.Strict).Object,
            _combat.Object, lootHelper, NullLogger<DungeonService>.Instance);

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
        var definition = CreateArchetype("Loot Persistence Warrior", ArchetypeType.Martial, 30);
        definition.IsCore = true;
        definition.AttackBonus = 10M;
        definition.DefenseBonus = 5M;
        definition.ResistanceBonus = 4M;
        definition.Speed = 3M;
        definition.Skills.Add(CreateSkill("Loot Persistence Strike", TestSkillType.Martial));
        var ultimate = CreateSkill("Loot Persistence Ultimate", TestSkillType.Ultimate);
        ultimate.RequiredLevel = 3;
        definition.Skills.Add(ultimate);
        _context.Archetypes.Add(definition);
        _context.SaveChanges();

        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Loot Persistence Hero");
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
        var elite = CreateIngredient("Persistence Elite Core", ComponentType.Core);
        _context.MonsterDrops.Add(CreateMonsterDrop(ElementType.Fire, ThreatLevel.Elite, elite, 100M));
        _context.MonsterDrops.Add(CreateMonsterDrop(ElementType.Fire, ThreatLevel.Low, low, 100M));
        _context.MonsterDrops.Add(CreateMonsterDrop(ElementType.Fire, ThreatLevel.Boss, boss, 100M));
        _context.SaveChanges();
        _lowIngredientId = low.Id;
        _bossIngredientId = boss.Id;
        _eliteIngredientId = elite.Id;
        _context.ChangeTracker.Clear();
    }

    private void Start()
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
        _factory.Setup(f => f.CreateDungeon(Level, config.Size, config.Balance, It.IsAny<MonsterScalingProfile>(), ArchetypeType.Martial,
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
        _actions.Clear();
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

    private Monster AddCorpse(Item treasure, ThreatLevel threat, Room? room = null)
    {
        Monster monster = threat switch
        {
            ThreatLevel.Boss => new BossMonster(),
            ThreatLevel.Elite => new EliteMonster(),
            _ => new Monster()
        };
        monster.Name = $"{threat} corpse";
        monster.Level = Level;
        monster.CurrentHealth = 0;
        monster.MaxHealth = 100;
        monster.Affinity = ElementType.Fire;
        monster.ThreatLevel = threat;
        monster.SetLoot(treasure);

        Assert.AreSame(monster, treasure.Monster);
        return AddMonster(monster, room);
    }

    private static Item NewTreasure(string name, TestItemType type)
    {
        var item = CreateItem(name, Level, 17, type, ArmorType.Chest, ConsumableType.Health);
        item.Weight = 1M;
        item.Value = 42.50M;
        item.Durability = 7;
        item.IsCore = false;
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

    private Player Reload()
    {
        using var verification = NewContext();
        return new PlayerDao(verification).GetPlayerByIdNoTracking(_savedPlayerId)
               ?? throw new AssertFailedException("Saved player is missing.");
    }

    private static int Quantity(Player player, int ingredientId)
        => player.Inventory.Ingredients.SingleOrDefault(i => i.IngredientId == ingredientId)?.Quantity ?? 0;
    
    private void AssertCompletionGold(Player persisted, decimal mandatoryGold = 0M)
    {
        Assert.AreEqual(Level + 1, _player.Level);
        Assert.AreEqual(Level + 1, persisted.Level);

        Assert.AreEqual(_player.Inventory.Gold, persisted.Inventory.Gold,
            "Persisted gold must match runtime gold after completion.");

        Assert.IsTrue(persisted.Inventory.Gold > _savedGold + mandatoryGold,
            "Completion must award level-up gold in addition to collected mandatory rewards.");
    }
    
    private void AssertCollected(Monster monster, Item treasure)
    {
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsTrue(monster.TreasureLooted);
        Assert.IsNull(monster.Treasure);
        Assert.IsNull(treasure.Monster);
        Assert.IsNull(treasure.MonsterId);
        Assert.AreEqual(1, _player.Inventory.Items.Count(i => ReferenceEquals(i, treasure)));
        Assert.IsFalse(monster.Room!.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(_dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private static void AssertItemValues(Item expected, Item actual)
    {
        Assert.AreEqual(expected.GetType(), actual.GetType());
        Assert.AreEqual(expected.Name, actual.Name);
        Assert.AreEqual(expected.Description, actual.Description);
        Assert.AreEqual(expected.RequiredLevel, actual.RequiredLevel);
        Assert.AreEqual(expected.Weight, actual.Weight);
        Assert.AreEqual(expected.Value, actual.Value);
        Assert.AreEqual(expected.Durability, actual.Durability);

        switch (expected)
        {
            case Weapon w:
                var weapon = (Weapon)actual;
                Assert.AreEqual(w.AttackPower, weapon.AttackPower);
                Assert.AreEqual(w.DamageType, weapon.DamageType);
                break;
            case Armor a:
                var armor = (Armor)actual;
                Assert.AreEqual(a.ArmorType, armor.ArmorType);
                Assert.AreEqual(a.DefensePower, armor.DefensePower);
                Assert.AreEqual(a.Resistance, armor.Resistance);
                break;
            case Consumable c:
                var consumable = (Consumable)actual;
                Assert.AreEqual(c.ConsumableType, consumable.ConsumableType);
                Assert.AreEqual(c.Power, consumable.Power);
                break;
        }
    }

    private void AssertPersistedItem(Player persisted, Item treasure)
    {
        Assert.IsTrue(treasure.Id > 0, "Successful checkpoint must publish the new item ID.");
        var stored = persisted.Inventory.Items.Single(i => i.Id == treasure.Id);
        AssertItemValues(treasure, stored);
        Assert.IsFalse(stored.IsCore);
        Assert.IsNull(stored.MonsterId);
        Assert.AreEqual(persisted.Inventory.Id, stored.InventoryId);

        using var verification = NewContext();
        var row = verification.Items.AsNoTracking().Single(i => i.Id == treasure.Id);
        AssertItemValues(treasure, row);
        Assert.IsFalse(row.IsCore);
        Assert.IsNull(row.MonsterId);
        Assert.AreEqual(persisted.Inventory.Id, row.InventoryId);
        Assert.AreEqual(1, verification.Items.AsNoTracking().Count(i =>
            i.InventoryId == persisted.Inventory.Id && i.Name == treasure.Name));
    }

    private void AssertNotPersisted(Item treasure)
    {
        var persisted = Reload();
        Assert.AreEqual(Level, persisted.Level);
        Assert.AreEqual(_savedGold, persisted.Inventory.Gold);
        Assert.AreEqual(_savedItems, persisted.Inventory.Items.Count);
        Assert.AreEqual(0, Quantity(persisted, _bossIngredientId));
        Assert.AreEqual(0, Quantity(persisted, _eliteIngredientId));
        Assert.AreEqual(0, Quantity(persisted, _lowIngredientId));
        Assert.IsFalse(persisted.Inventory.Items.Any(i => i.Name == treasure.Name));
        Assert.AreEqual(0, treasure.Id);

        using var verification = NewContext();
        Assert.IsFalse(verification.Items.AsNoTracking().Any(i => i.Name == treasure.Name));
        _output.Verify(o => o.WriteLine("Your character progress has been saved.", ConsoleColor.Cyan), Times.Never());
    }

    [DataTestMethod]
    [DataRow(TestItemType.Weapon)]
    [DataRow(TestItemType.Armor)]
    public void EnterDungeon_ManuallyCollectedBossEquipment_CompletionPersistsEquipment(TestItemType type)
    {
        Start();
        
        var treasure = NewTreasure("Dungeon Boss " + type, type);
        var boss = (BossMonster)AddCorpse(treasure, ThreatLevel.Boss);

        QueueMove("North");
        QueueExamination(boss);
        QueueMove("South");
        QueueAction("Exit Dungeon", () =>
        {
            AssertCollected(boss, treasure);
            Assert.IsTrue(boss.GoldLooted);
            Assert.AreEqual(_savedGold + 150M, _player.Inventory.Gold);
            Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
            AssertNotPersisted(treasure);
        });

        Enter();

        var persisted = Reload();
        AssertCompletionGold(persisted, 150M);
        Assert.AreEqual(1, Quantity(persisted, _bossIngredientId));
        Assert.AreEqual(_savedItems + 1, persisted.Inventory.Items.Count);
        AssertPersistedItem(persisted, treasure);
        Assert.AreSame(_entrance, _player.CurrentRoom);
    }

    [TestMethod]
    public void EnterDungeon_CollectedEliteConsumableAndRegularValuable_CompletionPersistsBoth()
    {
        Start();
        
        var potion = NewTreasure("Dungeon Elite Healing Potion", TestItemType.Consumable);
        var valuable = NewTreasure("Dungeon Goblin Ruby", TestItemType.Valuable);
        var elite = AddCorpse(potion, ThreatLevel.Elite);
        var regular = AddCorpse(valuable, ThreatLevel.Low, _east);

        QueueMove("North");
        QueueExamination(elite);
        QueueMove("East");
        QueueExamination(regular);
        QueueMove("West");
        QueueMove("South");
        QueueAction("Exit Dungeon", () =>
        {
            AssertCollected(elite, potion);
            AssertCollected(regular, valuable);
            AssertNotPersisted(potion);
            AssertNotPersisted(valuable);
        });

        Enter();

        var persisted = Reload();
        AssertCompletionGold(persisted);
        Assert.AreEqual(1, Quantity(persisted, _eliteIngredientId));
        Assert.AreEqual(1, Quantity(persisted, _lowIngredientId));
        Assert.AreEqual(_savedItems + 2, persisted.Inventory.Items.Count);
        AssertPersistedItem(persisted, potion);
        AssertPersistedItem(persisted, valuable);
        Assert.AreNotEqual(potion.Id, valuable.Id);
    }

    [TestMethod]
    public void EnterDungeon_UnexaminedTreasure_CompletionPersistsMandatoryRewardsOnly()
    {
        Start();
        
        var weapon = NewTreasure("Unexamined Boss Sword", TestItemType.Weapon);
        var potion = NewTreasure("Unexamined Elite Potion", TestItemType.Consumable);
        var valuable = NewTreasure("Unexamined Goblin Gem", TestItemType.Valuable);
        var boss = (BossMonster)AddCorpse(weapon, ThreatLevel.Boss);
        var elite = AddCorpse(potion, ThreatLevel.Elite);
        var regular = AddCorpse(valuable, ThreatLevel.Low, _east);

        QueueAction("Exit Dungeon");

        Enter();

        var persisted = Reload();
        AssertCompletionGold(persisted, 150M);
        Assert.AreEqual(1, Quantity(persisted, _bossIngredientId));
        Assert.AreEqual(1, Quantity(persisted, _eliteIngredientId));
        Assert.AreEqual(1, Quantity(persisted, _lowIngredientId));
        Assert.AreEqual(_savedItems, persisted.Inventory.Items.Count);
        Assert.IsTrue(boss.GoldLooted);

        using var verification = NewContext();
        foreach (var (monster, treasure) in new (Monster, Item)[] { (boss, weapon), (elite, potion), (regular, valuable) })
        {
            Assert.IsTrue(monster.IngredientsLooted);
            Assert.IsFalse(monster.TreasureLooted);
            Assert.AreSame(treasure, monster.Treasure);
            Assert.AreSame(monster, treasure.Monster);
            Assert.AreEqual(0, treasure.Id);
            Assert.IsFalse(persisted.Inventory.Items.Any(i => i.Name == treasure.Name));
            Assert.IsFalse(verification.Items.AsNoTracking().Any(i => i.Name == treasure.Name));
        }
    }

    [TestMethod]
    public void EnterDungeon_PartiallyCollectedLoot_CompletionSavesOutstandingRewardsWithoutDuplication()
    {
        Start();
        
        var bossWeapon = NewTreasure("Collected Boss Sword", TestItemType.Weapon);
        var regularValuable = NewTreasure("Unexamined Regular Gem", TestItemType.Valuable);
        var boss = (BossMonster)AddCorpse(bossWeapon, ThreatLevel.Boss);
        var regular = AddCorpse(regularValuable, ThreatLevel.Low, _east);
        var bossRolls = new MonsterDropDao(_context).GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss).Count;
        var regularRolls = new MonsterDropDao(_context).GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low).Count;

        QueueMove("North");
        QueueExamination(boss);
        QueueMove("South");
        QueueAction("Exit Dungeon", () =>
        {
            AssertCollected(boss, bossWeapon);
            Assert.IsTrue(boss.GoldLooted);
            Assert.AreEqual(_savedGold + 150M, _player.Inventory.Gold);
            Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
            Assert.AreEqual(0, Quantity(_player, _lowIngredientId));
            Assert.IsFalse(regular.IngredientsLooted);
            _random.Verify(r => r.NextDouble(), Times.Exactly(bossRolls));
        });

        Enter();

        var persisted = Reload();
        AssertCompletionGold(persisted, 150M);
        Assert.AreEqual(1, Quantity(persisted, _bossIngredientId));
        Assert.AreEqual(1, Quantity(persisted, _lowIngredientId));
        Assert.AreEqual(_savedItems + 1, persisted.Inventory.Items.Count);
        AssertPersistedItem(persisted, bossWeapon);
        Assert.AreSame(regularValuable, regular.Treasure);
        Assert.IsFalse(regular.TreasureLooted);
        Assert.IsTrue(regular.IngredientsLooted);
        _random.Verify(r => r.NextDouble(), Times.Exactly(bossRolls + regularRolls));

        // Terminal session cannot award or persist the same rewards again.
        Assert.ThrowsException<InvalidOperationException>(() => _service.CompleteDungeon());
        _service.EnterDungeon();

        var afterRetry = Reload();
        Assert.AreEqual(persisted.Level, afterRetry.Level);
        Assert.AreEqual(persisted.Inventory.Gold, afterRetry.Inventory.Gold);
        Assert.AreEqual(persisted.Inventory.Items.Count, afterRetry.Inventory.Items.Count);
        Assert.AreEqual(1, Quantity(afterRetry, _bossIngredientId));
        Assert.AreEqual(1, Quantity(afterRetry, _lowIngredientId));
        AssertPersistedItem(afterRetry, bossWeapon);
        _random.Verify(r => r.NextDouble(), Times.Exactly(bossRolls + regularRolls));
    }

    [TestMethod]
    public void EnterDungeon_ExamineThenQuit_DoesNotPersistCollectedLoot()
    {
        Start();
        var treasure = NewTreasure("Discarded Boss Armor", TestItemType.Armor);
        var boss = (BossMonster)AddCorpse(treasure, ThreatLevel.Boss);

        QueueMove("North");
        QueueExamination(boss);
        QueueMove("South");
        QueueAction(QuitAction);

        Enter();

        AssertCollected(boss, treasure);
        Assert.IsTrue(boss.GoldLooted);
        Assert.AreEqual(_savedGold + 150M, _player.Inventory.Gold);
        Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
        AssertNotPersisted(treasure);
    }

    [TestMethod]
    public void EnterDungeon_ExamineThenDie_DoesNotPersistCollectedLoot()
    {
        Start();
        var treasure = NewTreasure("Lost Boss Sword", TestItemType.Weapon);
        var boss = (BossMonster)AddCorpse(treasure, ThreatLevel.Boss);
        var living = AddMonster(new Monster
        {
            Name = "Living Goblin", Level = Level, MaxHealth = 10, CurrentHealth = 10,
            Affinity = ElementType.Fire, ThreatLevel = ThreatLevel.Low
        }, _east);

        _combat.Setup(c => c.CombatRunner(_player, It.Is<List<Monster>>(m => m.Count == 1 && ReferenceEquals(m[0], living))))
            .Callback(() =>
            {
                AssertCollected(boss, treasure);
                _player.CurrentHealth = 0;
            });
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));

        QueueMove("North");
        QueueExamination(boss);
        QueueMove("East");
        QueueAction("Fight Monsters");

        Enter();

        Assert.AreEqual(0, _player.CurrentHealth);
        AssertCollected(boss, treasure);
        Assert.AreEqual(_savedGold + 150M, _player.Inventory.Gold);
        Assert.AreEqual(1, Quantity(_player, _bossIngredientId));
        Assert.IsFalse(living.IngredientsLooted);
        AssertNotPersisted(treasure);
        _combat.Verify(c => c.CombatRunner(_player, It.IsAny<List<Monster>>()), Times.Once());
        _combat.VerifyNoOtherCalls();
        _output.Verify(o => o.WriteLine("You have died! Your dungeon expedition is over.", ConsoleColor.Red), Times.Once());
    }

    [TestMethod]
    public void EnterDungeon_RuntimeLootWithMatchingCoreTemplate_PersistsSeparateNonCoreItem()
    {
        // The factory's cloning behavior is tested separately; this fixture represents its runtime output.
        var template = (Weapon)NewTreasure("Core Dungeon Sword", TestItemType.Weapon);
        template.IsCore = true;
        _context.Items.Add(template);
        _context.SaveChanges();
        var templateId = template.Id;
        _context.ChangeTracker.Clear();

        Start();
        var treasure = (Weapon)NewTreasure(template.Name, TestItemType.Weapon);
        treasure.AttackPower = 29;
        treasure.Value = 83M;
        Assert.AreEqual(0, treasure.Id);
        var boss = AddCorpse(treasure, ThreatLevel.Boss);

        QueueMove("North");
        QueueExamination(boss);
        QueueMove("South");
        QueueAction("Exit Dungeon");

        Enter();

        var persisted = Reload();
        Assert.AreEqual(Level + 1, persisted.Level);
        Assert.AreEqual(_savedItems + 1, persisted.Inventory.Items.Count);
        AssertPersistedItem(persisted, treasure);
        Assert.AreNotEqual(templateId, treasure.Id);

        using var verification = NewContext();
        var original = verification.Items.AsNoTracking().OfType<Weapon>().Single(i => i.Id == templateId);
        AssertItemValues(template, original);
        Assert.IsTrue(original.IsCore);
        Assert.IsNull(original.InventoryId);
        Assert.IsNull(original.MonsterId);
        Assert.AreEqual(2, verification.Items.AsNoTracking().Count(i => i.Name == template.Name));
    }
}