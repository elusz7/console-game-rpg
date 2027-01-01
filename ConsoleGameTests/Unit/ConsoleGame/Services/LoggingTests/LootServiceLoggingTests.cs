using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class LootServiceLoggingTests
{
    private readonly Mock<IMonsterDropDao> _monsterDropDaoMock = new();
    private readonly Mock<IItemFactory> _itemFactoryMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private readonly Mock<ILogger<LootService>> _loggerMock = new();
    private LootService _service = null!;

    // Exact structured templates from LootService.
    private const string CollectStart =
        "Collecting loot from monster {MonsterName} for player {PlayerName} on floor {FloorLevel}. Collect treasure: {CollectTreasure}";

    private const string TreasureAward =
        "Player {PlayerName} collected treasure {ItemName} from monster {MonsterName}.";

    private const string NoTreasure = "Monster {MonsterName} has no physical treasure to collect.";

    private const string TreasureSkipped =
        "Skipping physical treasure collection for monster {MonsterName}: Treasure already collected.";

    private const string TreasureDeferred = "Physical treasure collection deferred for monster {MonsterName}.";

    private const string CollectComplete =
        "Completed loot collection for monster {MonsterName}. Ingredients looted: {IngredientsLooted}, Treasure looted: {TreasureLooted}, Gold loot complete: {GoldLootComplete}";

    private const string LivingRejected =
        "Loot collection rejected for monster {MonsterName}: Monster is still alive. Current health: {CurrentHealth}";

    private const string IngredientsSkipped =
        "Skipping ingredient collection for monster {MonsterName}: Ingredients already looted.";

    private const string TemplatesRetrieved =
        "Retrieved {DropTemplateCount} ingredient drop templates for monster {MonsterName}. Element: {ElementType}, Threat level: {ThreatLevel}, Monster level: {MonsterLevel}";

    private const string EmptyTemplates = "No matching ingredient drop templates found for monster {MonsterName}.";

    private const string DropRoll =
        "Ingredient drop roll for monster {MonsterName} and ingredient {IngredientName}. Base chance: {BaseDropChance}, Effective chance: {EffectiveDropChance}, Roll: {DropRoll}, Successful: {Successful}";

    private const string IngredientAward =
        "Awarded {Quantity} of ingredient {IngredientName} to player {PlayerName} from monster {MonsterName}. Ingredient ID: {IngredientId}";

    private const string IngredientComplete =
        "Completed ingredient collection for monster {MonsterName}. Drop templates: {DropTemplateCount}, Successful drops: {SuccessfulDropCount}, Unique ingredients: {UniqueIngredientCount}";

    private const string GoldSkipped = "Skipping gold reward for boss {BossName}: Gold already looted.";

    private const string GoldAward =
        "Player {PlayerName} collected {GoldReward} gold from boss {BossName}. Boss-only floor: {BossOnlyFloor}, Previous gold: {PreviousGold}, Current gold: {CurrentGold}";

    private const string Incomplete =
        "Monster {MonsterName} remains on floor {FloorLevel}: Loot collection incomplete. Ingredients complete: {IngredientsLooted}, Treasure complete: {TreasureLootComplete}, Gold complete: {GoldLootComplete}";

    private const string Removal =
        "Removed fully looted monster {MonsterName} from floor {FloorLevel}. Room: {RoomName}, Room removals: {RoomRemovalCount}, Floor removals: {FloorRemovalCount}";

    private const string AlreadyRemoved =
        "Fully looted monster {MonsterName} was not present in the room or floor monster collections.";

    private const string DungeonCollectStart =
        "Collecting loot from monster {MonsterName} for player {PlayerName} in dungeon {DungeonLevel}. Collect treasure: {CollectTreasure}";

    private const string DungeonIncomplete =
        "Monster {MonsterName} remains in dungeon {DungeonLevel}: Loot collection incomplete. Ingredients complete: {IngredientsLooted}, Treasure complete: {TreasureLootComplete}, Gold complete: {GoldLootComplete}";

    private const string DungeonRemoval =
        "Removed fully looted monster {MonsterName} from dungeon {DungeonLevel}. Room: {RoomName}, Room removals: {RoomRemovalCount}, Dungeon removals: {DungeonRemovalCount}";

    private const string DungeonAlreadyRemoved =
        "Fully looted monster {MonsterName} was not present in the room or dungeon monster collections.";

    private const string RemainingRewardsStart =
        "Collecting remaining rewards for player {PlayerName} on floor {FloorLevel}. Monsters to process: {MonsterCount}";

    private const string RemainingRewardsComplete =
        "Completed remaining reward collection for player {PlayerName} on floor {FloorLevel}. Monsters processed: {MonsterCount}";

    private const string DungeonRemainingRewardsStart =
        "Collecting remaining rewards for player {PlayerName} in dungeon {DungeonLevel}. Monsters to process: {MonsterCount}";

    private const string DungeonRemainingRewardsComplete =
        "Completed remaining reward collection for player {PlayerName} in dungeon {DungeonLevel}. Monsters processed: {MonsterCount}";

    [TestInitialize]
    public void Setup()
    {
        _randomProviderMock.Reset();
        _monsterDropDaoMock.Reset();
        _itemFactoryMock.Reset();
        _loggerMock.Reset();
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.0);
        _monsterDropDaoMock
            .Setup(d => d.GetDropsByElementTypeAndThreatLevel(It.IsAny<ElementType>(), It.IsAny<ThreatLevel>()))
            .Returns([]);
        _service = new LootService(_monsterDropDaoMock.Object, _randomProviderMock.Object, _loggerMock.Object);
    }

    private DungeonSession CreateDungeonSession(Monster monster, int dungeonLevel = 10)
    {
        var player = CreatePlayer();

        var entrance = new Room("Entrance", "The dungeon entrance.");
        var combatRoom = new Room("Combat Room", "Room containing defeated monsters.");

        entrance.North = combatRoom;
        combatRoom.South = entrance;

        monster.Room = combatRoom;
        combatRoom.Monsters.Add(monster);

        var dungeon = new Dungeon(_randomProviderMock.Object);

        dungeon.SetParameters(dungeonLevel, DungeonSize.Small,
            DungeonBalance.Balanced, MythosType.Olympian);

        dungeon.Rooms = [entrance, combatRoom];
        dungeon.Monsters = [monster];
        dungeon.Merchant = new Merchant(_itemFactoryMock.Object);

        player.CurrentRoom = combatRoom;

        return new DungeonSession(player, dungeon);
    }

    private static Player CreatePlayer()
    {
        var player = new Player
        {
            Name = "Test Player",
            Archetype = new Archetype { Name = "Warrior", HealthBase = 10, ArchetypeType = ArchetypeType.Martial }
        };
        player.Initialize();
        player.Inventory.Gold = 20M;
        player.Inventory.Capacity = 100M;
        return player;
    }

    private static Monster CreateMonster(bool elemental = false)
    {
        var monster = new Monster
        {
            Name = "Test Goblin", CurrentHealth = 0, Level = 5, ThreatLevel = ThreatLevel.Low,
            Treasure = new Weapon { Name = "Goblin Sword", Weight = 5M, Value = 10M }
        };
        if (elemental)
            monster.Affinity = ElementType.Fire;
        return monster;
    }

    private static BossMonster CreateBoss() => new()
        { Name = "Fire Boss", Level = 10, CurrentHealth = 0, ThreatLevel = ThreatLevel.Boss };

    private GameSession CreateSession(Monster monster, bool bossOnlyFloor = false)
    {
        var player = CreatePlayer();
        var room = new Room("Entrance", "The entrance room.");
        monster.Room = room;
        room.Monsters.Add(monster);
        var merchant = new Merchant(_itemFactoryMock.Object);
        var floor = new Floor(_randomProviderMock.Object, merchant)
            { Rooms = [room], Monsters = [monster], Level = 1, IsBossOnlyFloor = bossOnlyFloor };
        player.CurrentRoom = room;
        return new GameSession(player, floor, false);
    }

    private static Ingredient CreateIngredient(int id = 1, string name = "Fire Essence", ComponentType type = ComponentType.Essence) =>
        new() { Id = id, Name = name, ComponentType = type };

    private static MonsterDrop CreateDrop(Ingredient ingredient, decimal rate = 25M) => new()
    {
        Element = ElementType.Fire, ThreatLevel = ThreatLevel.Low, Ingredient = ingredient,
        IngredientId = ingredient.Id, DropRate = rate
    };

    private void SetupDrops(params MonsterDrop[] drops) => _monsterDropDaoMock
        .Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low)).Returns(drops.ToList());

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object?> State, Exception? Exception)
    {
        public string Template => (string)State["{OriginalFormat}"]!;
    }

    private List<LogEntry> Logs() => _loggerMock.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new LogEntry((LogLevel)i.Arguments[0],
            ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value),
            (Exception?)i.Arguments[3])).ToList();

    private void AssertLog(LogLevel level, string template, int expectedCount,
        params (string Key, object? Value)[] properties)
    {
        var matching = Logs().Where(e => string.Equals(e.Template, template, StringComparison.Ordinal))
            .Where(e => properties.All(p => e.State.TryGetValue(p.Key, out var value) && Equals(p.Value, value)))
            .ToList();

        Assert.AreEqual(expectedCount, matching.Count, $"Unexpected log count: {template}");
        foreach (var entry in matching)
        {
            Assert.AreEqual(level, entry.Level, template);
            Assert.IsNull(entry.Exception, $"Unexpected exception payload: {template}");
        }
    }

    private void AssertExactLog(LogLevel level, string template, int expectedCount,
        params (string Key, object? Value)[] properties)
    {
        AssertLog(level, template, expectedCount);
        AssertLog(level, template, expectedCount, properties);
    }

    private void AssertOrder(params string[] templates)
    {
        var logs = Logs();
        var previous = -1;
        foreach (var template in templates)
        {
            var index = logs.FindIndex(previous + 1,
                e => string.Equals(e.Template, template, StringComparison.Ordinal));
            Assert.IsTrue(index > previous, $"Missing or out-of-order event: {template}");
            previous = index;
        }
    }

    private void AssertNoLogging() => Assert.AreEqual(0, Logs().Count);
    private void AssertNoCompletion() => AssertLog(LogLevel.Debug, CollectComplete, 0);
    private void AssertNoAwards() => AssertLog(LogLevel.Debug, IngredientAward, 0);

    private (Player Player, List<Monster> Monsters, Action Collect, Action<Monster> Examine, int Level)
        CreateRemainingRewardsSession(Monster monster, bool isDungeon, bool bossOnlyFloor = false,
            int dungeonLevel = 10)
    {
        if (isDungeon)
        {
            var session = CreateDungeonSession(monster, dungeonLevel);

            return (
                (Player)session.Player,
                session.Dungeon.Monsters,
                () => _service.CollectRemainingRewards(session),
                target => _service.LootMonster(session, target),
                session.Dungeon.Level);
        }

        var adventure = CreateSession(monster, bossOnlyFloor);

        return (
            adventure.Player,
            adventure.CurrentFloor.Monsters,
            () => _service.CollectRemainingRewards(adventure),
            target => _service.LootMonster(adventure, target),
            adventure.CurrentFloor.Level);
    }

    private static void AddRewardMonster(List<Monster> monsters, Room room, Monster monster)
    {
        monster.Room = room;
        room.Monsters.Add(monster);
        monsters.Add(monster);
    }

    private static string BatchStart(bool isDungeon)
        => isDungeon ? DungeonRemainingRewardsStart : RemainingRewardsStart;

    private static string BatchComplete(bool isDungeon)
        => isDungeon ? DungeonRemainingRewardsComplete : RemainingRewardsComplete;

    private static string MonsterCollectStart(bool isDungeon)
        => isDungeon ? DungeonCollectStart : CollectStart;

    private static string MonsterIncomplete(bool isDungeon)
        => isDungeon ? DungeonIncomplete : Incomplete;

    private static string MonsterRemoval(bool isDungeon)
        => isDungeon ? DungeonRemoval : Removal;

    private static string MonsterAlreadyRemoved(bool isDungeon)
        => isDungeon ? DungeonAlreadyRemoved : AlreadyRemoved;

    private static string ExplorationLevelKey(bool isDungeon)
        => isDungeon ? "DungeonLevel" : "FloorLevel";

    private static string ExplorationRemovalCountKey(bool isDungeon)
        => isDungeon ? "DungeonRemovalCount" : "FloorRemovalCount";

    private void AssertBatchStart(bool isDungeon, Player player, int level, int count)
    {
        AssertExactLog(LogLevel.Debug, BatchStart(isDungeon), 1,
            ("PlayerName", player.Name),
            (ExplorationLevelKey(isDungeon), level),
            ("MonsterCount", count));

        AssertLog(LogLevel.Debug, BatchStart(!isDungeon), 0);
    }

    private void AssertBatchComplete(bool isDungeon, Player player, int level, int count)
    {
        AssertExactLog(LogLevel.Debug, BatchComplete(isDungeon), 1,
            ("PlayerName", player.Name),
            (ExplorationLevelKey(isDungeon), level),
            ("MonsterCount", count));

        AssertLog(LogLevel.Debug, BatchComplete(!isDungeon), 0);
    }

    private void AssertNoBatchCompletion()
    {
        AssertLog(LogLevel.Debug, RemainingRewardsComplete, 0);
        AssertLog(LogLevel.Debug, DungeonRemainingRewardsComplete, 0);
    }

    private void AssertNoPhysicalTreasureAwards()
    {
        AssertLog(LogLevel.Debug, TreasureAward, 0);
    }

    [TestMethod]
    public void Constructor_NullMonsterDropDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new LootService(null!, _randomProviderMock.Object, _loggerMock.Object));
        Assert.AreEqual("monsterDropDao", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new LootService(_monsterDropDaoMock.Object, null!, _loggerMock.Object));
        Assert.AreEqual("randomProvider", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new LootService(_monsterDropDaoMock.Object, _randomProviderMock.Object, null!));
        Assert.AreEqual("logger", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void LootMonster_NullSession_DoesNotLogCollection()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.LootMonster((GameSession)null!, CreateMonster()));

        Assert.AreEqual("session", exception.ParamName);

        AssertNoLogging();
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_NullMonster_DoesNotLogCollection()
    {
        var session = CreateSession(CreateMonster());
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _service.LootMonster(session, null!));
        Assert.AreEqual("monster", exception.ParamName);
        AssertNoLogging();
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_LivingMonster_LogsRejection()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        monster.CurrentHealth = 10;
        Assert.ThrowsException<TreasureException>(() => _service.LootMonster(session, monster));
        AssertLog(LogLevel.Debug, LivingRejected, 1, ("MonsterName", monster.Name),
            ("CurrentHealth", monster.CurrentHealth));
        AssertLog(LogLevel.Debug, CollectStart, 0);
        AssertNoCompletion();
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_ValidRequest_LogsCollectionAttempt(bool collectTreasure)
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Callback(() =>
            {
                AssertLog(LogLevel.Debug, CollectStart, 1, ("MonsterName", monster.Name),
                    ("PlayerName", session.Player.Name), ("FloorLevel", 1), ("CollectTreasure", collectTreasure));
                AssertNoCompletion();
            }).Returns([]);
        _service.LootMonster(session, monster, collectTreasure);
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low),
            Times.Once());
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_Success_LogsCollectionCompletion(bool collectTreasure)
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        _service.LootMonster(session, monster, collectTreasure);
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(collectTreasure, monster.TreasureLooted);
        AssertLog(LogLevel.Debug, CollectComplete, 1, ("MonsterName", monster.Name), ("IngredientsLooted", true),
            ("TreasureLooted", collectTreasure), ("GoldLootComplete", true));
    }

    [TestMethod]
    public void LootMonster_TreasureCollected_LogsSuccessfulCollection()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        var treasure = monster.Treasure!;
        _service.LootMonster(session, monster);
        Assert.IsTrue(session.Player.Inventory.Items.Contains(treasure));
        Assert.IsNull(monster.Treasure);
        AssertLog(LogLevel.Debug, TreasureAward, 1, ("PlayerName", session.Player.Name), ("ItemName", treasure.Name),
            ("MonsterName", monster.Name));
    }

    [TestMethod]
    public void LootMonster_CollectTreasureFalse_LogsDeferredCollection()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        var treasure = monster.Treasure;
        _service.LootMonster(session, monster, false);
        Assert.AreSame(treasure, monster.Treasure);
        Assert.IsFalse(monster.TreasureLooted);
        AssertLog(LogLevel.Trace, TreasureDeferred, 1, ("MonsterName", monster.Name));
        AssertLog(LogLevel.Debug, TreasureAward, 0);
    }

    [TestMethod]
    public void LootMonster_TreasureAlreadyLooted_LogsSkippedCollection()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        _service.LootMonster(session, monster);
        _service.LootMonster(session, monster);
        AssertLog(LogLevel.Trace, TreasureSkipped, 1, ("MonsterName", monster.Name));
        AssertLog(LogLevel.Debug, TreasureAward, 1);
    }

    [TestMethod]
    public void LootMonster_NoTreasure_LogsMissingTreasure()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        monster.Treasure = null;
        _service.LootMonster(session, monster);
        Assert.IsTrue(monster.TreasureLooted);
        AssertLog(LogLevel.Trace, NoTreasure, 1, ("MonsterName", monster.Name));
    }

    [TestMethod]
    public void LootMonster_NoAttackElement_LogsAffinityBasedLookupAndEmptyPool()
    {
        var monster = CreateMonster();
        monster.Affinity = ElementType.Lightning;
        monster.AttackElement = null;
        var session = CreateSession(monster);

        _service.LootMonster(session, monster);

        Assert.IsTrue(monster.IngredientsLooted);
        AssertLog(LogLevel.Debug, TemplatesRetrieved, 1,
            ("MonsterName", monster.Name), ("ElementType", ElementType.Lightning),
            ("ThreatLevel", monster.ThreatLevel), ("DropTemplateCount", 0), ("MonsterLevel", monster.Level));
        AssertLog(LogLevel.Trace, EmptyTemplates, 1, ("MonsterName", monster.Name));
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Lightning, ThreatLevel.Low),
            Times.Once());
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_AffinityWithoutAttackElement_StillCollectsIngredients()
    {
        // Arrange
        var monster = CreateMonster(true);
        monster.AttackElement = null;

        var session = CreateSession(monster);
        var ingredient = CreateIngredient();

        SetupDrops(CreateDrop(ingredient, 100M));

        // Act
        _service.LootMonster(session, monster);

        // Assert
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(1, session.Player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low),
            Times.Once());

        AssertLog(LogLevel.Debug, IngredientAward, 1,
            ("IngredientId", ingredient.Id),
            ("Quantity", 1),
            ("MonsterName", monster.Name));
    }

    [TestMethod]
    public void LootMonster_AffinityDiffersFromAttackElement_UsesAffinityForDrops()
    {
        // Arrange
        var monster = CreateMonster(true);
        monster.Affinity = ElementType.Fire;
        monster.AttackElement = ElementType.Ice;

        var session = CreateSession(monster);
        var ingredient = CreateIngredient();

        SetupDrops(CreateDrop(ingredient, 100M));

        // Act
        _service.LootMonster(session, monster);

        // Assert
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(1, session.Player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low),
            Times.Once());
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Ice, It.IsAny<ThreatLevel>()),
            Times.Never());

        AssertLog(LogLevel.Debug, TemplatesRetrieved, 1,
            ("MonsterName", monster.Name),
            ("ElementType", ElementType.Fire),
            ("ThreatLevel", ThreatLevel.Low),
            ("DropTemplateCount", 1));
    }

    [TestMethod]
    public void LootMonster_IngredientsAlreadyLooted_LogsSkippedCollection()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        monster.IngredientsLooted = true;
        _service.LootMonster(session, monster);
        AssertLog(LogLevel.Trace, IngredientsSkipped, 1, ("MonsterName", monster.Name));
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_NoMatchingDrops_LogsEmptyTemplatePool()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        _service.LootMonster(session, monster);
        Assert.IsTrue(monster.IngredientsLooted);
        AssertLog(LogLevel.Debug, TemplatesRetrieved, 1, ("DropTemplateCount", 0), ("MonsterName", monster.Name));
        AssertLog(LogLevel.Trace, EmptyTemplates, 1, ("MonsterName", monster.Name));
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never());
    }

    [TestMethod]
    public void LootMonster_MatchingDrops_LogsAvailableTemplates()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        SetupDrops(CreateDrop(CreateIngredient()), CreateDrop(CreateIngredient(2, "Fire Core")));
        _service.LootMonster(session, monster);
        AssertLog(LogLevel.Debug, TemplatesRetrieved, 1, ("DropTemplateCount", 2), ("MonsterName", monster.Name),
            ("ElementType", ElementType.Fire), ("ThreatLevel", ThreatLevel.Low), ("MonsterLevel", monster.Level));
    }

    [DataTestMethod]
    [DataRow(0.0000, true)]
    [DataRow(0.2500, true)]
    [DataRow(0.2666, true)]
    [DataRow(0.2667, false)]
    [DataRow(0.3500, false)]
    [DataRow(0.9000, false)]
    public void LootMonster_IngredientDropRoll_LogsEffectiveChanceAndResult(double randomRoll, bool successful)
    {
        // Arrange
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        var ingredient = CreateIngredient();

        const double expectedDropChance = 26.666666666666668;

        SetupDrops(CreateDrop(ingredient));

        _randomProviderMock.Setup(r => r.NextDouble()).Returns(randomRoll);
        _randomProviderMock.Invocations.Clear();

        // Act
        _service.LootMonster(session, monster, false);

        // Assert
        AssertLog(LogLevel.Trace, DropRoll, 1,
            ("MonsterName", monster.Name),
            ("IngredientName", ingredient.Name),
            ("BaseDropChance", 25M),
            ("EffectiveDropChance", expectedDropChance),
            ("DropRoll", randomRoll * 100),
            ("Successful", successful));

        Assert.AreEqual(successful, session.Player.Inventory.Ingredients.Any(i => i.IngredientId == ingredient.Id));

        _randomProviderMock.Verify(r => r.NextDouble(), Times.Once());
    }

    [TestMethod]
    public void LootMonster_IngredientAwarded_LogsSuccessfulAward()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        var ingredient = CreateIngredient();
        SetupDrops(CreateDrop(ingredient));
        _service.LootMonster(session, monster);
        Assert.AreEqual(1, session.Player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
        AssertLog(LogLevel.Debug, IngredientAward, 1, ("Quantity", 1), ("IngredientName", ingredient.Name),
            ("PlayerName", session.Player.Name), ("MonsterName", monster.Name), ("IngredientId", ingredient.Id));
    }

    [DataTestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(5)]
    public void LootMonster_DuplicateIngredientDrops_LogsAggregatedQuantity(int count)
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        var ingredient = CreateIngredient();
        SetupDrops(Enumerable.Range(0, count).Select(_ => CreateDrop(CreateIngredient())).ToArray());
        _service.LootMonster(session, monster);
        Assert.AreEqual(count,
            session.Player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
        AssertLog(LogLevel.Debug, IngredientAward, 1, ("Quantity", count), ("IngredientId", ingredient.Id));
        AssertLog(LogLevel.Debug, IngredientAward, 1);
    }

    [TestMethod]
    public void LootMonster_IngredientCollectionComplete_LogsAwardSummary()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        var ingredient = CreateIngredient();
        SetupDrops(CreateDrop(ingredient), CreateDrop(ingredient), CreateDrop(CreateIngredient(2, "Fire Core")));
        _randomProviderMock.SetupSequence(r => r.NextDouble()).Returns(0.0).Returns(0.1).Returns(0.9);
        _service.LootMonster(session, monster);
        AssertLog(LogLevel.Debug, IngredientComplete, 1, ("MonsterName", monster.Name), ("DropTemplateCount", 3),
            ("SuccessfulDropCount", 2), ("UniqueIngredientCount", 1));
        Assert.AreEqual(2, session.Player.Inventory.Ingredients.Single().Quantity);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_BossGoldAwarded_LogsGoldReward(bool bossOnlyFloor)
    {
        var boss = CreateBoss();
        var session = CreateSession(boss, bossOnlyFloor);
        session.Player.Inventory.Gold = 20M;
        var reward = bossOnlyFloor ? 225M : 150M;
        _service.LootMonster(session, boss);
        Assert.AreEqual(20M + reward, session.Player.Inventory.Gold);
        Assert.IsTrue(boss.GoldLooted);
        AssertLog(LogLevel.Information, GoldAward, 1, ("PlayerName", session.Player.Name), ("GoldReward", reward),
            ("BossName", boss.Name), ("BossOnlyFloor", bossOnlyFloor), ("PreviousGold", 20M),
            ("CurrentGold", 20M + reward));
    }

    [TestMethod]
    public void LootMonster_BossGoldAlreadyLooted_LogsSkippedReward()
    {
        var boss = CreateBoss();
        var session = CreateSession(boss);
        _service.LootMonster(session, boss);
        var gold = session.Player.Inventory.Gold;
        _service.LootMonster(session, boss);
        Assert.AreEqual(gold, session.Player.Inventory.Gold);
        AssertLog(LogLevel.Trace, GoldSkipped, 1, ("BossName", boss.Name));
        AssertLog(LogLevel.Information, GoldAward, 1);
    }

    [TestMethod]
    public void LootMonster_BossGoldOverflow_DoesNotLogReward()
    {
        var boss = CreateBoss();
        var session = CreateSession(boss);
        session.Player.Inventory.Gold = decimal.MaxValue;
        Assert.ThrowsException<OverflowException>(() => _service.LootMonster(session, boss));
        Assert.AreEqual(decimal.MaxValue, session.Player.Inventory.Gold);
        Assert.IsFalse(boss.GoldLooted);
        AssertLog(LogLevel.Information, GoldAward, 0);
        AssertNoCompletion();
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(boss));
    }

    [TestMethod]
    public void LootMonster_PartiallyLootedMonster_LogsIncompleteCollection()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        _service.LootMonster(session, monster, false);
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
        AssertLog(LogLevel.Trace, Incomplete, 1, ("MonsterName", monster.Name), ("FloorLevel", 1),
            ("IngredientsLooted", true), ("TreasureLootComplete", false), ("GoldLootComplete", true));
        AssertLog(LogLevel.Debug, Removal, 0);
    }

    [TestMethod]
    public void LootMonster_FullyLootedMonster_LogsRemoval()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        var room = monster.Room!;
        _service.LootMonster(session, monster);
        Assert.IsFalse(room.Monsters.Contains(monster));
        Assert.IsFalse(session.CurrentFloor.Monsters.Contains(monster));
        AssertLog(LogLevel.Debug, Removal, 1, ("MonsterName", monster.Name), ("FloorLevel", 1), ("RoomName", room.Name),
            ("RoomRemovalCount", 1), ("FloorRemovalCount", 1));
    }

    [TestMethod]
    public void LootMonster_AlreadyRemovedMonster_DoesNotLogDuplicateRemoval()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        _service.LootMonster(session, monster);
        _service.LootMonster(session, monster);
        AssertLog(LogLevel.Debug, Removal, 1);
        AssertLog(LogLevel.Trace, AlreadyRemoved, 1, ("MonsterName", monster.Name));
    }

    [TestMethod]
    public void LootMonster_MonsterWithoutRoom_LogsFloorRemoval()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        monster.Room!.Monsters.Remove(monster);
        monster.Room = null;
        monster.Treasure = null;
        _service.LootMonster(session, monster);
        Assert.IsFalse(session.CurrentFloor.Monsters.Contains(monster));
        AssertLog(LogLevel.Debug, Removal, 1, ("MonsterName", monster.Name), ("RoomName", null),
            ("RoomRemovalCount", 0), ("FloorRemovalCount", 1));
    }

    [TestMethod]
    public void LootMonster_DropRetrievalFails_DoesNotLogCompletion()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        var expected = new InvalidOperationException("Drop retrieval failed.");
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Throws(expected);
        var actual = Assert.ThrowsException<InvalidOperationException>(() => _service.LootMonster(session, monster));
        Assert.AreSame(expected, actual);
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
        AssertNoAwards();
        AssertNoCompletion();
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never());
    }

    [TestMethod]
    public void LootMonster_IngredientQuantityOverflow_DoesNotLogAwards()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        var first = CreateIngredient();
        var second = CreateIngredient(2, "Fire Core");
        session.Player.AddIngredient(second, 1);
        var existing = session.Player.Inventory.Ingredients.Single(i => i.IngredientId == second.Id);
        existing.Quantity = int.MaxValue;
        SetupDrops(CreateDrop(first), CreateDrop(second));
        Assert.ThrowsException<OverflowException>(() => _service.LootMonster(session, monster));
        Assert.AreEqual(int.MaxValue, existing.Quantity);
        Assert.IsFalse(session.Player.Inventory.Ingredients.Any(i => i.IngredientId == first.Id));
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
        AssertNoAwards();
        AssertLog(LogLevel.Debug, IngredientComplete, 0);
        AssertNoCompletion();
    }

    [TestMethod]
    public void LootMonster_TreasureCollectionFails_DoesNotLogCompletion()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        var treasure = monster.Treasure;
        session.Player.Inventory.Capacity = 1M;
        Assert.ThrowsException<TreasureException>(() => _service.LootMonster(session, monster));
        Assert.AreSame(treasure, monster.Treasure);
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
        AssertLog(LogLevel.Debug, TreasureAward, 0);
        AssertLog(LogLevel.Debug, Removal, 0);
        AssertNoCompletion();
    }

    // ---------- Transaction logging regressions ----------

    [TestMethod]
    public void LootMonster_Success_LogsAllRollsBeforeAwardsAndRemovalBeforeCompletion()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        SetupDrops(CreateDrop(CreateIngredient()), CreateDrop(CreateIngredient(2, "Fire Core")));

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Trace, DropRoll, 2);
        AssertLog(LogLevel.Debug, IngredientAward, 2);
        AssertOrder(CollectStart, TemplatesRetrieved, DropRoll, DropRoll, IngredientAward, IngredientAward,
            IngredientComplete, TreasureAward, Removal, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_AllDropRollsFail_LogsZeroAwardSummaryNotAnEmptyPool()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        SetupDrops(CreateDrop(CreateIngredient()), CreateDrop(CreateIngredient(2, "Fire Core")));
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.99);

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Trace, DropRoll, 2, ("Successful", false));
        AssertLog(LogLevel.Debug, IngredientComplete, 1, ("MonsterName", monster.Name),
            ("DropTemplateCount", 2), ("SuccessfulDropCount", 0), ("UniqueIngredientCount", 0));
        AssertLog(LogLevel.Trace, EmptyTemplates, 0);
        AssertNoAwards();
        AssertOrder(CollectStart, TemplatesRetrieved, DropRoll, DropRoll, IngredientComplete, TreasureAward, Removal,
            CollectComplete);
    }

    [TestMethod]
    public void LootMonster_ValidZeroBaseRate_LogsLevelBonus()
    {
        var monster = CreateMonster(true);
        monster.Level = 3;
        var session = CreateSession(monster);
        SetupDrops(CreateDrop(CreateIngredient(), 0M));
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.005);

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Trace, DropRoll, 1, ("BaseDropChance", 0M), ("EffectiveDropChance", 1D),
            ("DropRoll", 0.5D), ("Successful", true));
        AssertLog(LogLevel.Debug, IngredientAward, 1, ("Quantity", 1));
    }

    [TestMethod]
    public void LootMonster_EffectiveChanceAboveOneHundred_LogsClampedChance()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        SetupDrops(CreateDrop(CreateIngredient(), 100M));
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.9999);

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Trace, DropRoll, 1, ("BaseDropChance", 100M), ("EffectiveDropChance", 100D),
            ("DropRoll", 0.9999D * 100), ("Successful", true));
        AssertLog(LogLevel.Debug, IngredientAward, 1, ("Quantity", 1));
    }

    [TestMethod]
    public void LootMonster_InvalidLaterTemplate_LogsOnlyCompletedRollsAndNoAwards()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        var first = CreateIngredient();
        SetupDrops(CreateDrop(first, 100M), CreateDrop(CreateIngredient(2, "Invalid Drop"), -1M));

        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.LootMonster(session, monster));

        Assert.AreEqual("baseDropRate", exception.ParamName);
        AssertLog(LogLevel.Debug, TemplatesRetrieved, 1, ("DropTemplateCount", 2));
        AssertLog(LogLevel.Trace, DropRoll, 1, ("IngredientName", first.Name), ("Successful", true));
        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertNoAwards();
        AssertLog(LogLevel.Debug, IngredientComplete, 0);
        AssertLog(LogLevel.Trace, Incomplete, 1, ("IngredientsLooted", false), ("TreasureLootComplete", false),
            ("GoldLootComplete", true));
        AssertLog(LogLevel.Debug, Removal, 0);
        AssertNoCompletion();
    }

    [TestMethod]
    public void LootMonster_InvalidRoll_DoesNotLogRollOrAwards()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        SetupDrops(CreateDrop(CreateIngredient()));
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(double.NaN);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.LootMonster(session, monster));

        AssertLog(LogLevel.Debug, TemplatesRetrieved, 1);
        AssertLog(LogLevel.Trace, DropRoll, 0);
        AssertNoAwards();
        AssertLog(LogLevel.Debug, IngredientComplete, 0);
        AssertLog(LogLevel.Trace, Incomplete, 1);
        AssertNoCompletion();
    }

    [TestMethod]
    public void LootMonster_RewardOnlyThenManualLoot_LogsOneAwardAndOneRemoval()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        SetupDrops(CreateDrop(CreateIngredient(), 100M));

        _service.LootMonster(session, monster, false);
        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Debug, CollectStart, 2);
        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Trace, TreasureDeferred, 1);
        AssertLog(LogLevel.Trace, IngredientsSkipped, 1);
        AssertLog(LogLevel.Debug, TreasureAward, 1);
        AssertLog(LogLevel.Debug, Removal, 1);
        AssertLog(LogLevel.Debug, CollectComplete, 2);
        AssertOrder(CollectStart, IngredientAward, TreasureDeferred, Incomplete, CollectComplete,
            CollectStart, IngredientsSkipped, TreasureAward, Removal, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_BossIngredientOverflowThenRetry_LogsGoldOnlyOnceAndCompletionOnlyOnRetry()
    {
        var boss = CreateBoss();
        boss.Affinity = ElementType.Fire;
        var session = CreateSession(boss);
        var ingredient = CreateIngredient();
        var drop = CreateDrop(ingredient, 100M);
        drop.ThreatLevel = ThreatLevel.Boss;
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
            .Returns([drop]);
        session.Player.AddIngredient(ingredient, int.MaxValue);
        var owned = session.Player.Inventory.Ingredients.Single();

        Assert.ThrowsException<OverflowException>(() => _service.LootMonster(session, boss));

        AssertLog(LogLevel.Information, GoldAward, 1, ("GoldReward", 150M), ("CurrentGold", 170M));
        AssertLog(LogLevel.Trace, Incomplete, 1, ("IngredientsLooted", false), ("TreasureLootComplete", true),
            ("GoldLootComplete", true));
        AssertNoAwards();
        AssertNoCompletion();

        owned.Quantity = 5;
        _service.LootMonster(session, boss);

        AssertLog(LogLevel.Information, GoldAward, 1);
        AssertLog(LogLevel.Trace, GoldSkipped, 1);
        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Debug, CollectComplete, 1);
        AssertOrder(CollectStart, GoldAward, DropRoll, Incomplete, CollectStart, GoldSkipped,
            DropRoll, IngredientAward, IngredientComplete, Removal, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_TreasureCollectionFailureThenRetry_LogsNoDuplicateIngredientAward()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        SetupDrops(CreateDrop(CreateIngredient(), 100M));
        session.Player.Inventory.Capacity = 1M;

        Assert.ThrowsException<TreasureException>(() => _service.LootMonster(session, monster));

        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Debug, TreasureAward, 0);
        AssertNoCompletion();

        session.Player.Inventory.Capacity = 100M;
        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertLog(LogLevel.Trace, IngredientsSkipped, 1);
        AssertLog(LogLevel.Debug, TreasureAward, 1);
        AssertLog(LogLevel.Debug, Removal, 1);
        AssertLog(LogLevel.Debug, CollectComplete, 1);
        AssertOrder(CollectStart, IngredientComplete, Incomplete, CollectStart, IngredientsSkipped, TreasureAward,
            Removal, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_DuplicateMonsterReferences_LogsActualRemovalCounts()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        var room = monster.Room!;
        room.Monsters.Add(monster);
        session.CurrentFloor.Monsters.Add(monster);

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Debug, Removal, 1, ("MonsterName", monster.Name), ("RoomName", room.Name),
            ("RoomRemovalCount", 2), ("FloorRemovalCount", 2));
        AssertOrder(Removal, CollectComplete);
    }

    #region Dungeon loot logging

    [TestMethod]
    public void LootMonster_NullDungeonSession_DoesNotLogCollection()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.LootMonster((DungeonSession)null!, CreateMonster()));

        Assert.AreEqual("session", exception.ParamName);

        AssertNoLogging();
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_DungeonNullMonster_DoesNotLogCollection()
    {
        var session = CreateDungeonSession(CreateMonster());

        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.LootMonster(session, null!));

        Assert.AreEqual("monster", exception.ParamName);

        AssertNoLogging();
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_DungeonLivingMonster_LogsRejectionWithoutCollectionAttempt()
    {
        var monster = CreateMonster();
        monster.CurrentHealth = 50;

        var session = CreateDungeonSession(monster);

        Assert.ThrowsException<TreasureException>(() =>
            _service.LootMonster(session, monster));

        AssertLog(LogLevel.Debug, LivingRejected, 1,
            ("MonsterName", monster.Name),
            ("CurrentHealth", 50));

        AssertLog(LogLevel.Debug, DungeonCollectStart, 0);
        AssertLog(LogLevel.Debug, CollectStart, 0);
        AssertLog(LogLevel.Debug, DungeonRemoval, 0);
        AssertLog(LogLevel.Trace, DungeonIncomplete, 0);

        AssertNoCompletion();
        AssertNoAwards();

        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(10, true)]
    [DataRow(10, false)]
    [DataRow(25, true)]
    [DataRow(25, false)]
    public void LootMonster_DungeonValidRequest_LogsActualDungeonContext(
        int dungeonLevel, bool collectTreasure)
    {
        var monster = CreateMonster(true);
        var session = CreateDungeonSession(monster, dungeonLevel);

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Callback(() =>
            {
                AssertLog(LogLevel.Debug, DungeonCollectStart, 1,
                    ("MonsterName", monster.Name),
                    ("PlayerName", session.Player.Name),
                    ("DungeonLevel", dungeonLevel),
                    ("CollectTreasure", collectTreasure));

                AssertNoCompletion();
            })
            .Returns([]);

        _service.LootMonster(session, monster, collectTreasure);

        AssertLog(LogLevel.Debug, CollectStart, 0);

        AssertLog(LogLevel.Debug, CollectComplete, 1,
            ("MonsterName", monster.Name),
            ("IngredientsLooted", true),
            ("TreasureLooted", collectTreasure),
            ("GoldLootComplete", true));
    }

    [TestMethod]
    public void LootMonster_DungeonFullyLootedMonster_LogsDungeonRemoval()
    {
        var monster = CreateMonster();
        var session = CreateDungeonSession(monster, 15);
        var room = monster.Room!;

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Debug, DungeonRemoval, 1,
            ("MonsterName", monster.Name),
            ("DungeonLevel", 15),
            ("RoomName", room.Name),
            ("RoomRemovalCount", 1),
            ("DungeonRemovalCount", 1));

        AssertLog(LogLevel.Debug, Removal, 0);
        AssertLog(LogLevel.Trace, DungeonIncomplete, 0);

        Assert.IsFalse(room.Monsters.Contains(monster));
        Assert.IsFalse(session.Dungeon.Monsters.Contains(monster));

        AssertOrder(DungeonCollectStart, TreasureAward, DungeonRemoval, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_DungeonPartiallyLootedMonster_LogsIncompleteCollection()
    {
        var monster = CreateMonster();
        var session = CreateDungeonSession(monster);

        _service.LootMonster(session, monster, collectTreasure: false);

        AssertLog(LogLevel.Trace, DungeonIncomplete, 1,
            ("MonsterName", monster.Name),
            ("DungeonLevel", session.Dungeon.Level),
            ("IngredientsLooted", true),
            ("TreasureLootComplete", false),
            ("GoldLootComplete", true));

        AssertLog(LogLevel.Trace, TreasureDeferred, 1,
            ("MonsterName", monster.Name));

        AssertLog(LogLevel.Debug, DungeonRemoval, 0);
        AssertLog(LogLevel.Trace, Incomplete, 0);

        Assert.IsTrue(session.Dungeon.Monsters.Contains(monster));

        AssertOrder(
            DungeonCollectStart,
            TreasureDeferred,
            DungeonIncomplete,
            CollectComplete);
    }

    [TestMethod]
    public void LootMonster_DungeonWithoutTreasure_LogsMissingTreasureAndRemoval()
    {
        var monster = CreateMonster();
        monster.Treasure = null;

        var session = CreateDungeonSession(monster);

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Trace, NoTreasure, 1,
            ("MonsterName", monster.Name));

        AssertLog(LogLevel.Debug, DungeonRemoval, 1,
            ("MonsterName", monster.Name));

        AssertLog(LogLevel.Debug, TreasureAward, 0);

        AssertOrder(DungeonCollectStart, NoTreasure, DungeonRemoval, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_DungeonAlreadyRemovedMonster_LogsRemovalOnlyOnce()
    {
        var monster = CreateMonster();
        var session = CreateDungeonSession(monster);

        _service.LootMonster(session, monster);
        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Debug, DungeonCollectStart, 2);
        AssertLog(LogLevel.Debug, DungeonRemoval, 1);

        AssertLog(LogLevel.Trace, DungeonAlreadyRemoved, 1,
            ("MonsterName", monster.Name));

        AssertLog(LogLevel.Debug, TreasureAward, 1);
        AssertLog(LogLevel.Debug, CollectComplete, 2);

        AssertLog(LogLevel.Trace, AlreadyRemoved, 0);
        AssertLog(LogLevel.Debug, Removal, 0);
    }

    [TestMethod]
    public void LootMonster_DungeonMonsterWithoutRoom_LogsZeroRoomRemovals()
    {
        var monster = CreateMonster();
        var session = CreateDungeonSession(monster);

        monster.Room!.Monsters.Remove(monster);
        monster.Room = null;
        monster.Treasure = null;

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Debug, DungeonRemoval, 1,
            ("MonsterName", monster.Name),
            ("RoomName", null),
            ("DungeonLevel", session.Dungeon.Level),
            ("RoomRemovalCount", 0),
            ("DungeonRemovalCount", 1));

        Assert.IsFalse(session.Dungeon.Monsters.Contains(monster));
    }

    [TestMethod]
    public void LootMonster_DungeonDuplicateReferences_LogsActualRemovalCounts()
    {
        var monster = CreateMonster();
        var session = CreateDungeonSession(monster);
        var room = monster.Room!;

        room.Monsters.Add(monster);
        session.Dungeon.Monsters.Add(monster);
        session.Dungeon.Monsters.Add(monster);

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Debug, DungeonRemoval, 1,
            ("MonsterName", monster.Name),
            ("DungeonLevel", session.Dungeon.Level),
            ("RoomName", room.Name),
            ("RoomRemovalCount", 2),
            ("DungeonRemovalCount", 3));

        AssertOrder(DungeonRemoval, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_DungeonBossGoldAwarded_LogsStandardReward()
    {
        var boss = CreateBoss();
        var session = CreateDungeonSession(boss);

        session.Player.Inventory.Gold = 20M;

        _service.LootMonster(session, boss);

        Assert.AreEqual(170M, session.Player.Inventory.Gold);

        AssertLog(LogLevel.Information, GoldAward, 1,
            ("PlayerName", session.Player.Name),
            ("GoldReward", 150M),
            ("BossName", boss.Name),
            ("BossOnlyFloor", false),
            ("PreviousGold", 20M),
            ("CurrentGold", 170M));

        AssertLog(LogLevel.Debug, DungeonRemoval, 1);

        AssertOrder(DungeonCollectStart, GoldAward, DungeonRemoval, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_DungeonBossRepeatedLoot_LogsGoldRewardOnlyOnce()
    {
        var boss = CreateBoss();
        var session = CreateDungeonSession(boss);

        _service.LootMonster(session, boss);
        _service.LootMonster(session, boss);

        AssertLog(LogLevel.Information, GoldAward, 1);
        AssertLog(LogLevel.Trace, GoldSkipped, 1,
            ("BossName", boss.Name));

        AssertLog(LogLevel.Debug, DungeonRemoval, 1);
        AssertLog(LogLevel.Trace, DungeonAlreadyRemoved, 1);

        AssertOrder(
            DungeonCollectStart, GoldAward, DungeonRemoval, CollectComplete,
            DungeonCollectStart, GoldSkipped, DungeonAlreadyRemoved, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_DungeonTreasureFailureThenRetry_LogsNoDuplicateAwards()
    {
        var monster = CreateMonster(true);
        var session = CreateDungeonSession(monster);

        var ingredient = CreateIngredient();

        SetupDrops(CreateDrop(ingredient, 100M));

        session.Player.Inventory.Capacity = 1M;

        Assert.ThrowsException<TreasureException>(() =>
            _service.LootMonster(session, monster));

        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Debug, TreasureAward, 0);
        AssertLog(LogLevel.Debug, DungeonRemoval, 0);
        AssertLog(LogLevel.Trace, DungeonIncomplete, 1);

        AssertNoCompletion();

        // Retry after inventory capacity is restored.
        session.Player.Inventory.Capacity = 100M;

        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertLog(LogLevel.Trace, IngredientsSkipped, 1);
        AssertLog(LogLevel.Debug, TreasureAward, 1);
        AssertLog(LogLevel.Debug, DungeonRemoval, 1);
        AssertLog(LogLevel.Debug, CollectComplete, 1);

        AssertOrder(
            DungeonCollectStart, IngredientAward, IngredientComplete, DungeonIncomplete,
            DungeonCollectStart, IngredientsSkipped, TreasureAward, DungeonRemoval, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_DungeonRewardOnlyThenManualLoot_LogsOneAwardAndOneRemoval()
    {
        var monster = CreateMonster(true);
        var session = CreateDungeonSession(monster);

        SetupDrops(CreateDrop(CreateIngredient(), 100M));

        _service.LootMonster(session, monster, collectTreasure: false);
        _service.LootMonster(session, monster);

        AssertLog(LogLevel.Debug, DungeonCollectStart, 2);
        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Trace, TreasureDeferred, 1);
        AssertLog(LogLevel.Trace, IngredientsSkipped, 1);
        AssertLog(LogLevel.Trace, DungeonIncomplete, 1);
        AssertLog(LogLevel.Debug, TreasureAward, 1);
        AssertLog(LogLevel.Debug, DungeonRemoval, 1);
        AssertLog(LogLevel.Debug, CollectComplete, 2);

        AssertOrder(
            DungeonCollectStart, IngredientAward, TreasureDeferred,
            DungeonIncomplete, CollectComplete,
            DungeonCollectStart, IngredientsSkipped, TreasureAward,
            DungeonRemoval, CollectComplete);
    }

    [TestMethod]
    public void LootMonster_DungeonIngredientLookupFails_DoesNotLogCompletion()
    {
        var monster = CreateMonster(true);
        var session = CreateDungeonSession(monster);

        var error = new InvalidOperationException("Dungeon ingredient lookup failed.");

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(
                ElementType.Fire, ThreatLevel.Low))
            .Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() =>
            _service.LootMonster(session, monster)));

        AssertLog(LogLevel.Debug, DungeonCollectStart, 1);

        AssertLog(LogLevel.Trace, DungeonIncomplete, 1,
            ("IngredientsLooted", false),
            ("TreasureLootComplete", false),
            ("GoldLootComplete", true));

        AssertLog(LogLevel.Debug, DungeonRemoval, 0);
        AssertLog(LogLevel.Debug, TreasureAward, 0);

        AssertNoAwards();
        AssertNoCompletion();

        Assert.IsTrue(session.Dungeon.Monsters.Contains(monster));

        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never);
    }

    [TestMethod]
    public void LootMonster_DungeonBossGoldOverflow_DoesNotLogRewardOrCompletion()
    {
        var boss = CreateBoss();
        var session = CreateDungeonSession(boss);

        session.Player.Inventory.Gold = decimal.MaxValue;

        Assert.ThrowsException<OverflowException>(() =>
            _service.LootMonster(session, boss));

        AssertLog(LogLevel.Debug, DungeonCollectStart, 1);
        AssertLog(LogLevel.Information, GoldAward, 0);
        AssertLog(LogLevel.Debug, DungeonRemoval, 0);

        AssertLog(LogLevel.Trace, DungeonIncomplete, 1,
            ("IngredientsLooted", false),
            ("GoldLootComplete", false));

        AssertNoAwards();
        AssertNoCompletion();

        Assert.IsFalse(boss.GoldLooted);
        Assert.IsTrue(session.Dungeon.Monsters.Contains(boss));

        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_DungeonIngredientOverflow_DoesNotLogPartialAwards()
    {
        var monster = CreateMonster(true);
        var session = CreateDungeonSession(monster);

        var first = CreateIngredient(1, "First Essence");
        var second = CreateIngredient(2, "Second Essence");

        ((Player)session.Player).AddIngredient(second, 1);

        var existing = session.Player.Inventory.Ingredients.Single();

        existing.Quantity = int.MaxValue;

        SetupDrops(CreateDrop(first, 100M), CreateDrop(second, 100M));

        Assert.ThrowsException<OverflowException>(() =>
            _service.LootMonster(session, monster));

        Assert.AreEqual(int.MaxValue, existing.Quantity);

        Assert.IsFalse(session.Player.Inventory.Ingredients.Any(i =>
            i.IngredientId == first.Id));

        AssertLog(LogLevel.Trace, DropRoll, 2, ("Successful", true));
        AssertLog(LogLevel.Trace, DungeonIncomplete, 1);
        AssertLog(LogLevel.Debug, IngredientComplete, 0);
        AssertLog(LogLevel.Debug, DungeonRemoval, 0);

        AssertNoAwards();
        AssertNoCompletion();
    }

    [TestMethod]
    public void LootMonster_AdventureAndDungeon_UseCorrectExplorationLoggingTemplates()
    {
        var floorMonster = CreateMonster();
        floorMonster.Name = "Adventure Goblin";

        var dungeonMonster = CreateMonster();
        dungeonMonster.Name = "Dungeon Goblin";

        var adventure = CreateSession(floorMonster);
        var dungeon = CreateDungeonSession(dungeonMonster, 15);

        _service.LootMonster(adventure, floorMonster);
        _service.LootMonster(dungeon, dungeonMonster);

        AssertLog(LogLevel.Debug, CollectStart, 1,
            ("MonsterName", floorMonster.Name),
            ("FloorLevel", 1));

        AssertLog(LogLevel.Debug, DungeonCollectStart, 1,
            ("MonsterName", dungeonMonster.Name),
            ("DungeonLevel", 15));

        AssertLog(LogLevel.Debug, Removal, 1,
            ("MonsterName", floorMonster.Name),
            ("FloorRemovalCount", 1));

        AssertLog(LogLevel.Debug, DungeonRemoval, 1,
            ("MonsterName", dungeonMonster.Name),
            ("DungeonRemovalCount", 1));

        AssertLog(LogLevel.Debug, CollectComplete, 2);

        AssertLog(LogLevel.Debug, CollectStart, 0,
            ("MonsterName", dungeonMonster.Name));

        AssertLog(LogLevel.Debug, DungeonCollectStart, 0,
            ("MonsterName", floorMonster.Name));

        AssertOrder(
            CollectStart, Removal, CollectComplete,
            DungeonCollectStart, DungeonRemoval, CollectComplete);
    }

    #endregion

    #region Remaining reward collection logging

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_NullSession_DoesNotLogCollection(bool isDungeon)
    {
        Action collect = isDungeon
            ? () => _service.CollectRemainingRewards((DungeonSession)null!)
            : () => _service.CollectRemainingRewards((GameSession)null!);

        var exception = Assert.ThrowsException<ArgumentNullException>(collect);

        Assert.AreEqual("session", exception.ParamName);

        AssertNoLogging();

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_EmptyMonsterCollection_LogsZeroProcessedMonsters(bool isDungeon)
    {
        var monster = CreateMonster();
        var session = CreateRemainingRewardsSession(monster, isDungeon);

        monster.Room!.Monsters.Clear();
        session.Monsters.Clear();

        session.Collect();

        AssertBatchStart(isDungeon, session.Player, session.Level, 0);
        AssertBatchComplete(isDungeon, session.Player, session.Level, 0);

        Assert.AreEqual(2, Logs().Count);

        AssertOrder(BatchStart(isDungeon), BatchComplete(isDungeon));

        AssertNoAwards();
        AssertNoCompletion();
        AssertNoPhysicalTreasureAwards();

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never());
    }

    [TestMethod]
    [DataRow(false, 10)]
    [DataRow(true, 10)]
    [DataRow(true, 25)]
    [DataRow(true, 50)]
    public void CollectRemainingRewards_ValidSession_LogsCorrectExplorationContext(bool isDungeon, int dungeonLevel)
    {
        var monster = CreateMonster(true);

        var session = CreateRemainingRewardsSession(monster, isDungeon, dungeonLevel: dungeonLevel);

        var expectedLevel = isDungeon ? dungeonLevel : 1;

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Callback(() =>
            {
                AssertBatchStart(isDungeon, session.Player, expectedLevel, 1);

                AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 1,
                    ("PlayerName", session.Player.Name),
                    ("MonsterName", monster.Name),
                    (ExplorationLevelKey(isDungeon), expectedLevel),
                    ("CollectTreasure", false));

                AssertNoBatchCompletion();
                AssertNoCompletion();
            })
            .Returns([]);

        session.Collect();

        AssertBatchComplete(isDungeon, session.Player, expectedLevel, 1);

        AssertLog(LogLevel.Debug, MonsterCollectStart(!isDungeon), 0);

        AssertLog(LogLevel.Debug, CollectComplete, 1,
            ("MonsterName", monster.Name),
            ("IngredientsLooted", true),
            ("TreasureLooted", false),
            ("GoldLootComplete", true));

        AssertOrder(
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            TemplatesRetrieved,
            TreasureDeferred,
            MonsterIncomplete(isDungeon),
            CollectComplete,
            BatchComplete(isDungeon));

        // Ensure the batch logs do not leak the other exploration mode's properties.
        var batchLogs = Logs().Where(l =>
            l.Template == BatchStart(isDungeon) ||
            l.Template == BatchComplete(isDungeon));

        foreach (var entry in batchLogs)
        {
            Assert.IsFalse(entry.State.ContainsKey(ExplorationLevelKey(!isDungeon)));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_MultipleMonsters_LogsEachMonsterBeforeBatchCompletion(bool isDungeon)
    {
        var first = CreateMonster(true);
        first.Name = "First Goblin";
        first.Treasure = null;

        var second = CreateMonster(true);
        second.Name = "Second Goblin";
        second.Treasure = null;

        var third = CreateMonster(true);
        third.Name = "Third Goblin";
        third.Treasure = null;

        var session = CreateRemainingRewardsSession(first, isDungeon);
        var room = first.Room!;

        AddRewardMonster(session.Monsters, room, second);
        AddRewardMonster(session.Monsters, room, third);

        var ingredient = CreateIngredient(201);

        SetupDrops(CreateDrop(ingredient, 100M));

        session.Collect();

        AssertBatchStart(isDungeon, session.Player, session.Level, 3);
        AssertBatchComplete(isDungeon, session.Player, session.Level, 3);

        foreach (var monster in new[] { first, second, third })
        {
            AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 1,
                ("MonsterName", monster.Name),
                ("CollectTreasure", false));

            AssertLog(LogLevel.Debug, IngredientAward, 1,
                ("MonsterName", monster.Name),
                ("IngredientId", ingredient.Id),
                ("Quantity", 1));

            AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 1,
                ("MonsterName", monster.Name),
                ("RoomRemovalCount", 1),
                (ExplorationRemovalCountKey(isDungeon), 1));

            AssertLog(LogLevel.Debug, CollectComplete, 1,
                ("MonsterName", monster.Name),
                ("IngredientsLooted", true),
                ("TreasureLooted", true),
                ("GoldLootComplete", true));
        }

        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 3);
        AssertLog(LogLevel.Debug, IngredientAward, 3);
        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 3);
        AssertLog(LogLevel.Debug, CollectComplete, 3);

        AssertLog(LogLevel.Debug, MonsterRemoval(!isDungeon), 0);
        AssertLog(LogLevel.Debug, MonsterCollectStart(!isDungeon), 0);

        AssertNoPhysicalTreasureAwards();

        Assert.AreEqual(0, session.Monsters.Count);
        Assert.AreEqual(0, room.Monsters.Count);
        Assert.AreEqual(3, session.Player.Inventory.Ingredients.Single().Quantity);

        AssertOrder(
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon), IngredientAward, MonsterRemoval(isDungeon), CollectComplete,
            MonsterCollectStart(isDungeon), IngredientAward, MonsterRemoval(isDungeon), CollectComplete,
            MonsterCollectStart(isDungeon), IngredientAward, MonsterRemoval(isDungeon), CollectComplete,
            BatchComplete(isDungeon));

        Assert.AreEqual(BatchStart(isDungeon), Logs()[0].Template);
        Assert.AreEqual(BatchComplete(isDungeon), Logs()[^1].Template);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_MixedTreasureAvailability_LogsRemovalAndIncompleteCollection(bool isDungeon)
    {
        var fullyLootable = CreateMonster(true);
        fullyLootable.Name = "Empty Goblin";
        fullyLootable.Treasure = null;

        var pendingTreasure = CreateMonster(true);
        pendingTreasure.Name = "Treasure Goblin";

        var treasure = pendingTreasure.Treasure;

        var session = CreateRemainingRewardsSession(fullyLootable, isDungeon);

        AddRewardMonster(session.Monsters, fullyLootable.Room!, pendingTreasure);

        SetupDrops(CreateDrop(CreateIngredient(), 100M));

        session.Collect();

        AssertBatchStart(isDungeon, session.Player, session.Level, 2);
        AssertBatchComplete(isDungeon, session.Player, session.Level, 2);

        AssertExactLog(LogLevel.Debug, MonsterRemoval(isDungeon), 1,
            ("MonsterName", fullyLootable.Name));

        AssertExactLog(LogLevel.Trace, MonsterIncomplete(isDungeon), 1,
            ("MonsterName", pendingTreasure.Name),
            ("IngredientsLooted", true),
            ("TreasureLootComplete", false),
            ("GoldLootComplete", true));

        AssertLog(LogLevel.Debug, CollectComplete, 1,
            ("MonsterName", fullyLootable.Name),
            ("TreasureLooted", true));

        AssertLog(LogLevel.Debug, CollectComplete, 1,
            ("MonsterName", pendingTreasure.Name),
            ("TreasureLooted", false));

        AssertLog(LogLevel.Debug, IngredientAward, 2);
        AssertLog(LogLevel.Debug, CollectComplete, 2);

        AssertNoPhysicalTreasureAwards();

        Assert.AreSame(treasure, pendingTreasure.Treasure);
        Assert.AreSame(pendingTreasure, session.Monsters.Single());

        AssertOrder(
            BatchStart(isDungeon),
            MonsterRemoval(isDungeon),
            CollectComplete,
            MonsterIncomplete(isDungeon),
            CollectComplete,
            BatchComplete(isDungeon));
    }

    [TestMethod]
    [DataRow(false, false, 150)]
    [DataRow(false, true, 225)]
    [DataRow(true, false, 150)]
    public void CollectRemainingRewards_Boss_LogsCorrectGoldReward(
        bool isDungeon, bool bossOnlyFloor, int expectedGoldReward)
    {
        var boss = CreateBoss();
        boss.Affinity = ElementType.Fire;

        var session = CreateRemainingRewardsSession(boss, isDungeon, bossOnlyFloor);

        var originalGold = session.Player.Inventory.Gold;
        var reward = (decimal)expectedGoldReward;

        var ingredient = CreateIngredient(202, "Fire Core", ComponentType.Core);

        var drop = CreateDrop(ingredient, 100M);
        drop.ThreatLevel = ThreatLevel.Boss;

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
            .Returns([drop]);

        session.Collect();

        AssertBatchStart(isDungeon, session.Player, session.Level, 1);
        AssertBatchComplete(isDungeon, session.Player, session.Level, 1);

        AssertExactLog(LogLevel.Information, GoldAward, 1,
            ("PlayerName", session.Player.Name),
            ("BossName", boss.Name),
            ("GoldReward", reward),
            ("BossOnlyFloor", bossOnlyFloor),
            ("PreviousGold", originalGold),
            ("CurrentGold", originalGold + reward));

        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 1);
        AssertLog(LogLevel.Debug, CollectComplete, 1);

        Assert.AreEqual(originalGold + reward, session.Player.Inventory.Gold);

        AssertOrder(
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            GoldAward,
            TemplatesRetrieved,
            DropRoll,
            IngredientAward,
            IngredientComplete,
            MonsterRemoval(isDungeon),
            CollectComplete,
            BatchComplete(isDungeon));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_RepeatedCalls_LogsRewardsOnlyOnce(bool isDungeon)
    {
        var boss = CreateBoss();
        boss.Affinity = ElementType.Fire;

        boss.Treasure = new Weapon
        {
            Name = "Boss Sword",
            Weight = 5M,
            Value = 100M
        };

        var session = CreateRemainingRewardsSession(boss, isDungeon);

        var drop = CreateDrop(CreateIngredient(), 100M);
        drop.ThreatLevel = ThreatLevel.Boss;

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
            .Returns([drop]);

        session.Collect();
        session.Collect();
        session.Collect();

        AssertExactLog(LogLevel.Debug, BatchStart(isDungeon), 3,
            ("PlayerName", session.Player.Name),
            (ExplorationLevelKey(isDungeon), session.Level),
            ("MonsterCount", 1));

        AssertExactLog(LogLevel.Debug, BatchComplete(isDungeon), 3,
            ("MonsterCount", 1));

        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 3,
            ("CollectTreasure", false));

        AssertLog(LogLevel.Information, GoldAward, 1);
        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertLog(LogLevel.Debug, IngredientComplete, 1);

        AssertLog(LogLevel.Trace, GoldSkipped, 2);
        AssertLog(LogLevel.Trace, IngredientsSkipped, 2);

        AssertLog(LogLevel.Trace, TreasureDeferred, 3);
        AssertLog(LogLevel.Trace, MonsterIncomplete(isDungeon), 3);

        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 0);
        AssertLog(LogLevel.Debug, CollectComplete, 3);

        AssertNoPhysicalTreasureAwards();

        Assert.AreEqual(170M, session.Player.Inventory.Gold);
        Assert.AreEqual(1, session.Player.Inventory.Ingredients.Single().Quantity);

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(
            ElementType.Fire, ThreatLevel.Boss), Times.Once());

        _randomProviderMock.Verify(r => r.NextDouble(), Times.Once());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_PreviouslyCompletedCollection_LogsEmptyBatchOnRetry(bool isDungeon)
    {
        var monster = CreateMonster(true);
        monster.Treasure = null;

        var session = CreateRemainingRewardsSession(monster, isDungeon);

        SetupDrops(CreateDrop(CreateIngredient(), 100M));

        session.Collect();

        Assert.AreEqual(0, session.Monsters.Count);

        session.Collect();

        AssertLog(LogLevel.Debug, BatchStart(isDungeon), 2);
        AssertLog(LogLevel.Debug, BatchComplete(isDungeon), 2);

        AssertLog(LogLevel.Debug, BatchStart(isDungeon), 1,
            ("MonsterCount", 1));

        AssertLog(LogLevel.Debug, BatchComplete(isDungeon), 1,
            ("MonsterCount", 1));

        AssertLog(LogLevel.Debug, BatchStart(isDungeon), 1,
            ("MonsterCount", 0));

        AssertLog(LogLevel.Debug, BatchComplete(isDungeon), 1,
            ("MonsterCount", 0));

        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 1);
        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 1);
        AssertLog(LogLevel.Debug, CollectComplete, 1);

        CollectionAssert.AreEqual(
            new[]
            {
                BatchStart(isDungeon),
                BatchComplete(isDungeon),
                BatchStart(isDungeon),
                BatchComplete(isDungeon)
            },
            Logs().Where(l =>
                    l.Template == BatchStart(isDungeon) ||
                    l.Template == BatchComplete(isDungeon))
                .Select(l => l.Template).ToArray());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_FailedIngredientRoll_LogsFailureWithoutAwardAndDoesNotReroll(bool isDungeon)
    {
        var monster = CreateMonster(true);
        var session = CreateRemainingRewardsSession(monster, isDungeon);

        SetupDrops(CreateDrop(CreateIngredient()));

        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.90);

        session.Collect();

        AssertExactLog(LogLevel.Trace, DropRoll, 1,
            ("MonsterName", monster.Name),
            ("Successful", false));

        AssertExactLog(LogLevel.Debug, IngredientComplete, 1,
            ("MonsterName", monster.Name),
            ("DropTemplateCount", 1),
            ("SuccessfulDropCount", 0),
            ("UniqueIngredientCount", 0));

        AssertNoAwards();

        // A new roll would succeed, but must not occur.
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.0);

        session.Collect();

        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertLog(LogLevel.Debug, IngredientComplete, 1);
        AssertLog(LogLevel.Trace, IngredientsSkipped, 1);

        AssertLog(LogLevel.Debug, BatchStart(isDungeon), 2);
        AssertLog(LogLevel.Debug, BatchComplete(isDungeon), 2);

        AssertNoAwards();

        Assert.AreEqual(0, session.Player.Inventory.Ingredients.Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_FollowedByExamination_LogsOneRewardAwardAndOneTreasureAward(bool isDungeon)
    {
        var monster = CreateMonster(true);
        var session = CreateRemainingRewardsSession(monster, isDungeon);

        var treasure = monster.Treasure!;

        SetupDrops(CreateDrop(CreateIngredient(), 100M));

        session.Collect();

        AssertNoPhysicalTreasureAwards();

        AssertLog(LogLevel.Trace, TreasureDeferred, 1);
        AssertLog(LogLevel.Debug, BatchComplete(isDungeon), 1);

        session.Examine(monster);

        AssertLog(LogLevel.Debug, BatchStart(isDungeon), 1);
        AssertLog(LogLevel.Debug, BatchComplete(isDungeon), 1);

        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 2);
        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 1,
            ("CollectTreasure", false));

        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 1,
            ("CollectTreasure", true));

        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertLog(LogLevel.Trace, IngredientsSkipped, 1);

        AssertExactLog(LogLevel.Debug, TreasureAward, 1,
            ("PlayerName", session.Player.Name),
            ("ItemName", treasure.Name),
            ("MonsterName", monster.Name));

        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 1);
        AssertLog(LogLevel.Debug, CollectComplete, 2);

        AssertOrder(
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            IngredientAward,
            TreasureDeferred,
            MonsterIncomplete(isDungeon),
            CollectComplete,
            BatchComplete(isDungeon),
            MonsterCollectStart(isDungeon),
            IngredientsSkipped,
            TreasureAward,
            MonsterRemoval(isDungeon),
            CollectComplete);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_AlreadyFullyLootedMonster_LogsSkippedRewardsAndRemoval(bool isDungeon)
    {
        var boss = CreateBoss();

        boss.GoldLooted = true;
        boss.IngredientsLooted = true;
        boss.TreasureLooted = true;
        boss.Treasure = null;

        var session = CreateRemainingRewardsSession(boss, isDungeon);

        session.Collect();

        AssertBatchStart(isDungeon, session.Player, session.Level, 1);
        AssertBatchComplete(isDungeon, session.Player, session.Level, 1);

        AssertExactLog(LogLevel.Trace, GoldSkipped, 1,
            ("BossName", boss.Name));

        AssertExactLog(LogLevel.Trace, IngredientsSkipped, 1,
            ("MonsterName", boss.Name));

        AssertExactLog(LogLevel.Trace, TreasureSkipped, 1,
            ("MonsterName", boss.Name));

        AssertExactLog(LogLevel.Debug, MonsterRemoval(isDungeon), 1,
            ("MonsterName", boss.Name),
            ("RoomRemovalCount", 1),
            (ExplorationRemovalCountKey(isDungeon), 1));

        AssertLog(LogLevel.Information, GoldAward, 0);
        AssertLog(LogLevel.Trace, DropRoll, 0);

        AssertNoAwards();
        AssertNoPhysicalTreasureAwards();

        AssertOrder(
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            GoldSkipped,
            IngredientsSkipped,
            TreasureSkipped,
            MonsterRemoval(isDungeon),
            CollectComplete,
            BatchComplete(isDungeon));

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_DuplicateMonsterReferences_LogsActualRemovalCounts(bool isDungeon)
    {
        var monster = CreateMonster(true);
        monster.Treasure = null;

        var session = CreateRemainingRewardsSession(monster, isDungeon);
        var room = monster.Room!;

        room.Monsters.Add(monster);
        session.Monsters.Add(monster);
        session.Monsters.Add(monster);

        SetupDrops(CreateDrop(CreateIngredient(), 100M));

        session.Collect();

        // The batch summary reports the size of the original snapshot.
        AssertBatchStart(isDungeon, session.Player, session.Level, 3);
        AssertBatchComplete(isDungeon, session.Player, session.Level, 3);

        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 3);
        AssertLog(LogLevel.Debug, CollectComplete, 3);

        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertLog(LogLevel.Trace, IngredientsSkipped, 2);

        AssertExactLog(LogLevel.Debug, MonsterRemoval(isDungeon), 1,
            ("MonsterName", monster.Name),
            ("RoomRemovalCount", 2),
            (ExplorationRemovalCountKey(isDungeon), 3));

        AssertExactLog(LogLevel.Trace, MonsterAlreadyRemoved(isDungeon), 2,
            ("MonsterName", monster.Name));

        Assert.AreEqual(0, session.Monsters.Count);
        Assert.AreEqual(0, room.Monsters.Count);

        AssertNoPhysicalTreasureAwards();
    }

    [TestMethod]
    public void CollectRemainingRewards_AdventureAndDungeon_UseIndependentLoggingContexts()
    {
        var adventureMonster = CreateMonster(true);
        adventureMonster.Name = "Adventure Goblin";
        adventureMonster.Treasure = null;

        var dungeonMonster = CreateMonster(true);
        dungeonMonster.Name = "Dungeon Goblin";
        dungeonMonster.Treasure = null;

        var adventure = CreateRemainingRewardsSession(adventureMonster, false);
        var dungeon = CreateRemainingRewardsSession(dungeonMonster, true, dungeonLevel: 25);

        adventure.Player.Name = "Adventure Hero";
        dungeon.Player.Name = "Dungeon Hero";

        SetupDrops(CreateDrop(CreateIngredient(), 100M));

        adventure.Collect();
        dungeon.Collect();

        AssertExactLog(LogLevel.Debug, RemainingRewardsStart, 1,
            ("PlayerName", adventure.Player.Name),
            ("FloorLevel", 1),
            ("MonsterCount", 1));

        AssertExactLog(LogLevel.Debug, RemainingRewardsComplete, 1,
            ("PlayerName", adventure.Player.Name),
            ("FloorLevel", 1),
            ("MonsterCount", 1));

        AssertExactLog(LogLevel.Debug, DungeonRemainingRewardsStart, 1,
            ("PlayerName", dungeon.Player.Name),
            ("DungeonLevel", 25),
            ("MonsterCount", 1));

        AssertExactLog(LogLevel.Debug, DungeonRemainingRewardsComplete, 1,
            ("PlayerName", dungeon.Player.Name),
            ("DungeonLevel", 25),
            ("MonsterCount", 1));

        AssertExactLog(LogLevel.Debug, Removal, 1,
            ("MonsterName", adventureMonster.Name));

        AssertExactLog(LogLevel.Debug, DungeonRemoval, 1,
            ("MonsterName", dungeonMonster.Name));

        AssertOrder(
            RemainingRewardsStart,
            CollectStart,
            Removal,
            CollectComplete,
            RemainingRewardsComplete,
            DungeonRemainingRewardsStart,
            DungeonCollectStart,
            DungeonRemoval,
            CollectComplete,
            DungeonRemainingRewardsComplete);
    }

    #endregion

    #region Remaining reward collection transaction logging regressions

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_LivingMonsterExists_DoesNotLogOrProcessCollection(bool isDungeon)
    {
        var boss = CreateBoss();

        var livingMonster = CreateMonster(true);
        livingMonster.CurrentHealth = 10;

        var session = CreateRemainingRewardsSession(boss, isDungeon);

        AddRewardMonster(session.Monsters, boss.Room!, livingMonster);

        // Global validation must happen before the first defeated
        // monster is processed.
        Assert.ThrowsException<InvalidOperationException>(session.Collect);

        AssertNoLogging();

        Assert.IsFalse(boss.GoldLooted);
        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(livingMonster.IngredientsLooted);

        Assert.AreEqual(20M, session.Player.Inventory.Gold);

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_DropRetrievalFails_DoesNotLogBatchCompletion(bool isDungeon)
    {
        var monster = CreateMonster(true);
        var session = CreateRemainingRewardsSession(monster, isDungeon);

        var expectedException = new InvalidOperationException("Ingredient retrieval failed.");

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low))
            .Throws(expectedException);

        var actual = Assert.ThrowsException<InvalidOperationException>(session.Collect);

        Assert.AreSame(expectedException, actual);

        AssertBatchStart(isDungeon, session.Player, session.Level, 1);

        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 1,
            ("MonsterName", monster.Name),
            ("CollectTreasure", false));

        AssertExactLog(LogLevel.Trace, MonsterIncomplete(isDungeon), 1,
            ("MonsterName", monster.Name),
            ("IngredientsLooted", false),
            ("TreasureLootComplete", false),
            ("GoldLootComplete", true));

        AssertLog(LogLevel.Debug, TemplatesRetrieved, 0);
        AssertLog(LogLevel.Trace, DropRoll, 0);
        AssertLog(LogLevel.Debug, IngredientComplete, 0);
        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 0);

        AssertNoAwards();
        AssertNoCompletion();
        AssertNoBatchCompletion();
        AssertNoPhysicalTreasureAwards();

        AssertOrder(
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            MonsterIncomplete(isDungeon));

        Assert.AreEqual(MonsterIncomplete(isDungeon), Logs()[^1].Template);

        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_BossGoldOverflow_DoesNotLogRewardOrBatchCompletion(bool isDungeon)
    {
        var boss = CreateBoss();
        var session = CreateRemainingRewardsSession(boss, isDungeon);

        session.Player.Inventory.Gold = decimal.MaxValue;

        Assert.ThrowsException<OverflowException>(session.Collect);

        AssertBatchStart(isDungeon, session.Player, session.Level, 1);

        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 1);

        AssertExactLog(LogLevel.Trace, MonsterIncomplete(isDungeon), 1,
            ("MonsterName", boss.Name),
            ("IngredientsLooted", false),
            ("TreasureLootComplete", true),
            ("GoldLootComplete", false));

        AssertLog(LogLevel.Information, GoldAward, 0);
        AssertLog(LogLevel.Debug, TemplatesRetrieved, 0);
        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 0);

        AssertNoAwards();
        AssertNoCompletion();
        AssertNoBatchCompletion();

        Assert.IsFalse(boss.GoldLooted);
        Assert.AreEqual(decimal.MaxValue, session.Player.Inventory.Gold);

        _monsterDropDaoMock.VerifyNoOtherCalls();
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_IngredientOverflow_DoesNotLogPartialAwardsOrCompletion(bool isDungeon)
    {
        var monster = CreateMonster(true);
        var session = CreateRemainingRewardsSession(monster, isDungeon);

        var first = CreateIngredient(301, "First Essence");
        var second = CreateIngredient(302, "Second Essence");

        session.Player.AddIngredient(second, 1);

        var stack = session.Player.Inventory.Ingredients.Single();
        stack.Quantity = int.MaxValue;

        SetupDrops(CreateDrop(first, 100M), CreateDrop(second, 100M));

        Assert.ThrowsException<OverflowException>(session.Collect);

        AssertBatchStart(isDungeon, session.Player, session.Level, 1);

        AssertLog(LogLevel.Debug, TemplatesRetrieved, 1,
            ("DropTemplateCount", 2));

        AssertLog(LogLevel.Trace, DropRoll, 2,
            ("Successful", true));

        AssertLog(LogLevel.Debug, IngredientComplete, 0);

        AssertExactLog(LogLevel.Trace, MonsterIncomplete(isDungeon), 1,
            ("IngredientsLooted", false),
            ("TreasureLootComplete", false),
            ("GoldLootComplete", true));

        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 0);

        AssertNoAwards();
        AssertNoCompletion();
        AssertNoBatchCompletion();

        Assert.AreEqual(int.MaxValue, stack.Quantity);

        Assert.IsFalse(session.Player.Inventory.Ingredients.Any(i =>
            i.IngredientId == first.Id));

        AssertOrder(
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            TemplatesRetrieved,
            DropRoll,
            DropRoll,
            MonsterIncomplete(isDungeon));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_BossIngredientOverflowThenRetry_LogsGoldOnceAndCompletionOnRetry(bool isDungeon)
    {
        var boss = CreateBoss();
        boss.Affinity = ElementType.Fire;

        var session = CreateRemainingRewardsSession(boss, isDungeon);

        var ingredient = CreateIngredient(303, "Fire Core");

        var drop = CreateDrop(ingredient, 100M);
        drop.ThreatLevel = ThreatLevel.Boss;

        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
            .Returns([drop]);

        session.Player.AddIngredient(ingredient, int.MaxValue);

        var stack = session.Player.Inventory.Ingredients.Single();

        Assert.ThrowsException<OverflowException>(session.Collect);

        AssertBatchStart(isDungeon, session.Player, session.Level, 1);

        AssertExactLog(LogLevel.Information, GoldAward, 1,
            ("BossName", boss.Name),
            ("GoldReward", 150M),
            ("PreviousGold", 20M),
            ("CurrentGold", 170M));

        AssertExactLog(LogLevel.Trace, MonsterIncomplete(isDungeon), 1,
            ("IngredientsLooted", false),
            ("TreasureLootComplete", true),
            ("GoldLootComplete", true));

        AssertNoAwards();
        AssertNoCompletion();
        AssertNoBatchCompletion();

        // Resolve the failed ingredient transaction.
        stack.Quantity = 5;

        session.Collect();

        AssertLog(LogLevel.Debug, BatchStart(isDungeon), 2);

        AssertBatchComplete(isDungeon, session.Player, session.Level, 1);

        AssertLog(LogLevel.Information, GoldAward, 1);
        AssertLog(LogLevel.Trace, GoldSkipped, 1);

        AssertLog(LogLevel.Trace, DropRoll, 2);
        AssertLog(LogLevel.Debug, IngredientAward, 1);
        AssertLog(LogLevel.Debug, IngredientComplete, 1);

        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 1);
        AssertLog(LogLevel.Debug, CollectComplete, 1);

        Assert.AreEqual(170M, session.Player.Inventory.Gold);
        Assert.AreEqual(6, stack.Quantity);

        AssertOrder(
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            GoldAward,
            DropRoll,
            MonsterIncomplete(isDungeon),
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            GoldSkipped,
            DropRoll,
            IngredientAward,
            IngredientComplete,
            MonsterRemoval(isDungeon),
            CollectComplete,
            BatchComplete(isDungeon));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_LaterMonsterFails_LogsEarlierSuccessButNotBatchCompletion(bool isDungeon)
    {
        var first = CreateMonster(true);
        first.Name = "First Goblin";
        first.Treasure = null;

        var boss = CreateBoss();
        boss.Name = "Failing Boss";
        boss.Affinity = ElementType.Fire;

        var last = CreateMonster(true);
        last.Name = "Last Goblin";
        last.Treasure = null;

        var session = CreateRemainingRewardsSession(first, isDungeon);
        var room = first.Room!;

        AddRewardMonster(session.Monsters, room, boss);
        AddRewardMonster(session.Monsters, room, last);

        var essence = CreateIngredient(304);
        var core = CreateIngredient(305, "Fire Core", ComponentType.Core);

        SetupDrops(CreateDrop(essence, 100M));

        var bossDrop = CreateDrop(core, 100M);
        bossDrop.ThreatLevel = ThreatLevel.Boss;

        var expectedException = new InvalidOperationException("Boss ingredient retrieval failed.");

        _monsterDropDaoMock
            .SetupSequence(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss))
            .Throws(expectedException)
            .Returns([bossDrop]);

        var actual = Assert.ThrowsException<InvalidOperationException>(session.Collect);

        Assert.AreSame(expectedException, actual);

        AssertBatchStart(isDungeon, session.Player, session.Level, 3);

        AssertExactLog(LogLevel.Debug, IngredientAward, 1,
            ("MonsterName", first.Name),
            ("IngredientId", essence.Id));

        AssertExactLog(LogLevel.Debug, MonsterRemoval(isDungeon), 1,
            ("MonsterName", first.Name));

        AssertExactLog(LogLevel.Debug, CollectComplete, 1,
            ("MonsterName", first.Name));

        AssertExactLog(LogLevel.Information, GoldAward, 1,
            ("BossName", boss.Name),
            ("GoldReward", 150M));

        AssertExactLog(LogLevel.Trace, MonsterIncomplete(isDungeon), 1,
            ("MonsterName", boss.Name),
            ("IngredientsLooted", false),
            ("GoldLootComplete", true));

        AssertLog(LogLevel.Debug, MonsterCollectStart(isDungeon), 0,
            ("MonsterName", last.Name));

        AssertNoBatchCompletion();

        Assert.IsTrue(first.IngredientsLooted);
        Assert.IsTrue(boss.GoldLooted);
        Assert.IsFalse(boss.IngredientsLooted);
        Assert.IsFalse(last.IngredientsLooted);

        // Only the boss and final monster should remain.
        Assert.AreEqual(2, session.Monsters.Count);

        // Retry the outstanding rewards.
        session.Collect();

        AssertLog(LogLevel.Debug, BatchStart(isDungeon), 2);

        AssertLog(LogLevel.Debug, BatchStart(isDungeon), 1,
            ("MonsterCount", 3));

        AssertLog(LogLevel.Debug, BatchStart(isDungeon), 1,
            ("MonsterCount", 2));

        AssertBatchComplete(isDungeon, session.Player, session.Level, 2);

        AssertLog(LogLevel.Information, GoldAward, 1);
        AssertLog(LogLevel.Trace, GoldSkipped, 1);

        AssertLog(LogLevel.Debug, IngredientAward, 3);
        AssertLog(LogLevel.Trace, DropRoll, 3);
        AssertLog(LogLevel.Debug, MonsterRemoval(isDungeon), 3);
        AssertLog(LogLevel.Debug, CollectComplete, 3);

        foreach (var monster in new [] { first, boss, last })
        {
            AssertLog(LogLevel.Debug, IngredientAward, 1,
                ("MonsterName", monster.Name));

            AssertLog(LogLevel.Debug, CollectComplete, 1,
                ("MonsterName", monster.Name));
        }

        Assert.AreEqual(170M, session.Player.Inventory.Gold);
        Assert.AreEqual(0, session.Monsters.Count);

        AssertOrder(
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            IngredientAward,
            MonsterRemoval(isDungeon),
            CollectComplete,
            MonsterCollectStart(isDungeon),
            GoldAward,
            MonsterIncomplete(isDungeon),
            BatchStart(isDungeon),
            MonsterCollectStart(isDungeon),
            GoldSkipped,
            IngredientAward,
            MonsterRemoval(isDungeon),
            CollectComplete,
            MonsterCollectStart(isDungeon),
            IngredientAward,
            MonsterRemoval(isDungeon),
            CollectComplete,
            BatchComplete(isDungeon));
    }

    #endregion
}