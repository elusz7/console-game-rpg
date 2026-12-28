using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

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
    private const string CollectStart = "Collecting loot from monster {MonsterName} for player {PlayerName} on floor {FloorLevel}. Collect treasure: {CollectTreasure}";
    private const string TreasureAward = "Player {PlayerName} collected treasure {ItemName} from monster {MonsterName}.";
    private const string NoTreasure = "Monster {MonsterName} has no physical treasure to collect.";
    private const string TreasureSkipped = "Skipping physical treasure collection for monster {MonsterName}: Treasure already collected.";
    private const string TreasureDeferred = "Physical treasure collection deferred for monster {MonsterName}.";
    private const string CollectComplete = "Completed loot collection for monster {MonsterName}. Ingredients looted: {IngredientsLooted}, Treasure looted: {TreasureLooted}, Gold loot complete: {GoldLootComplete}";
    private const string LivingRejected = "Loot collection rejected for monster {MonsterName}: Monster is still alive. Current health: {CurrentHealth}";
    private const string IngredientsSkipped = "Skipping ingredient collection for monster {MonsterName}: Ingredients already looted.";
    private const string TemplatesRetrieved = "Retrieved {DropTemplateCount} ingredient drop templates for monster {MonsterName}. Element: {ElementType}, Threat level: {ThreatLevel}, Monster level: {MonsterLevel}";
    private const string EmptyTemplates = "No matching ingredient drop templates found for monster {MonsterName}.";
    private const string DropRoll = "Ingredient drop roll for monster {MonsterName} and ingredient {IngredientName}. Base chance: {BaseDropChance}, Effective chance: {EffectiveDropChance}, Roll: {DropRoll}, Successful: {Successful}";
    private const string IngredientAward = "Awarded {Quantity} of ingredient {IngredientName} to player {PlayerName} from monster {MonsterName}. Ingredient ID: {IngredientId}";
    private const string IngredientComplete = "Completed ingredient collection for monster {MonsterName}. Drop templates: {DropTemplateCount}, Successful drops: {SuccessfulDropCount}, Unique ingredients: {UniqueIngredientCount}";
    private const string GoldSkipped = "Skipping gold reward for boss {BossName}: Gold already looted.";
    private const string GoldAward = "Player {PlayerName} collected {GoldReward} gold from boss {BossName}. Boss-only floor: {BossOnlyFloor}, Previous gold: {PreviousGold}, Current gold: {CurrentGold}";
    private const string Incomplete = "Monster {MonsterName} remains on floor {FloorLevel}: Loot collection incomplete. Ingredients complete: {IngredientsLooted}, Treasure complete: {TreasureLootComplete}, Gold complete: {GoldLootComplete}";
    private const string Removal = "Removed fully looted monster {MonsterName} from floor {FloorLevel}. Room: {RoomName}, Room removals: {RoomRemovalCount}, Floor removals: {FloorRemovalCount}";
    private const string AlreadyRemoved = "Fully looted monster {MonsterName} was not present in the room or floor monster collections.";

    [TestInitialize]
    public void Setup()
    {
        _randomProviderMock.Reset();
        _monsterDropDaoMock.Reset();
        _itemFactoryMock.Reset();
        _loggerMock.Reset();
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.0);
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(It.IsAny<ElementType>(), It.IsAny<ThreatLevel>())).Returns([]);
        _service = new LootService(_monsterDropDaoMock.Object, _randomProviderMock.Object, _loggerMock.Object);
    }

    private static Player CreatePlayer()
    {
        var player = new Player { Name = "Test Player", Archetype = new Archetype { Name = "Warrior", HealthBase = 10, ArchetypeType = ArchetypeType.Martial } };
        player.Initialize();
        player.Inventory.Gold = 20M;
        player.Inventory.Capacity = 100M;
        return player;
    }

    private static Monster CreateMonster(bool elemental = false)
    {
        var monster = new Monster { Name = "Test Goblin", CurrentHealth = 0, Level = 5, ThreatLevel = ThreatLevel.Low, Treasure = new Weapon { Name = "Goblin Sword", Weight = 5M, Value = 10M } };
        if (elemental)
            monster.Affinity = ElementType.Fire;
        return monster;
    }

    private static BossMonster CreateBoss() => new() { Name = "Fire Boss", Level = 10, CurrentHealth = 0, ThreatLevel = ThreatLevel.Boss };

    private GameSession CreateSession(Monster monster, bool bossOnlyFloor = false)
    {
        var player = CreatePlayer();
        var room = new Room("Entrance", "The entrance room.");
        monster.Room = room;
        room.Monsters.Add(monster);
        var merchant = new Merchant(_itemFactoryMock.Object);
        var floor = new Floor(_randomProviderMock.Object, merchant) { Rooms = [room], Monsters = [monster], Level = 1, IsBossOnlyFloor = bossOnlyFloor };
        player.CurrentRoom = room;
        return new GameSession(player, floor, false);
    }

    private static Ingredient CreateIngredient(int id = 1, string name = "Fire Essence") => new() { Id = id, Name = name, ComponentType = ComponentType.Essence };

    private static MonsterDrop CreateDrop(Ingredient ingredient, decimal rate = 25M) => new() { Element = ElementType.Fire, ThreatLevel = ThreatLevel.Low, Ingredient = ingredient, IngredientId = ingredient.Id, DropRate = rate };

    private void SetupDrops(params MonsterDrop[] drops) => _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low)).Returns(drops.ToList());

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object?> State, Exception? Exception)
    {
        public string Template => (string)State["{OriginalFormat}"]!;
    }

    private List<LogEntry> Logs() => _loggerMock.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new LogEntry((LogLevel)i.Arguments[0],
            ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value),
            (Exception?)i.Arguments[3])).ToList();

    private void AssertLog(LogLevel level, string template, int expectedCount, params (string Key, object? Value)[] properties)
    {
        var matching = Logs().Where(e => string.Equals(e.Template, template, StringComparison.Ordinal))
            .Where(e => properties.All(p => e.State.TryGetValue(p.Key, out var value) && Equals(p.Value, value))).ToList();

        Assert.AreEqual(expectedCount, matching.Count, $"Unexpected log count: {template}");
        foreach (var entry in matching)
        {
            Assert.AreEqual(level, entry.Level, template);
            Assert.IsNull(entry.Exception, $"Unexpected exception payload: {template}");
        }
    }

    private void AssertOrder(params string[] templates)
    {
        var logs = Logs();
        var previous = -1;
        foreach (var template in templates)
        {
            var index = logs.FindIndex(previous + 1, e => string.Equals(e.Template, template, StringComparison.Ordinal));
            Assert.IsTrue(index > previous, $"Missing or out-of-order event: {template}");
            previous = index;
        }
    }

    private void AssertNoLogging() => Assert.AreEqual(0, Logs().Count);
    private void AssertNoCompletion() => AssertLog(LogLevel.Debug, CollectComplete, 0);
    private void AssertNoAwards() => AssertLog(LogLevel.Debug, IngredientAward, 0);

    [TestMethod]
    public void Constructor_NullMonsterDropDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new LootService(null!, _randomProviderMock.Object, _loggerMock.Object));
        Assert.AreEqual("monsterDropDao", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new LootService(_monsterDropDaoMock.Object, null!, _loggerMock.Object));
        Assert.AreEqual("randomProvider", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new LootService(_monsterDropDaoMock.Object, _randomProviderMock.Object, null!));
        Assert.AreEqual("logger", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void LootMonster_NullSession_DoesNotLogCollection()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _service.LootMonster(null!, CreateMonster()));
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
        AssertLog(LogLevel.Debug, LivingRejected, 1, ("MonsterName", monster.Name), ("CurrentHealth", monster.CurrentHealth));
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
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, CollectStart, 1, ("MonsterName", monster.Name), ("PlayerName", session.Player.Name), ("FloorLevel", 1), ("CollectTreasure", collectTreasure));
            AssertNoCompletion();
        }).Returns([]);
        _service.LootMonster(session, monster, collectTreasure);
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low), Times.Once());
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
        AssertLog(LogLevel.Debug, CollectComplete, 1, ("MonsterName", monster.Name), ("IngredientsLooted", true), ("TreasureLooted", collectTreasure), ("GoldLootComplete", true));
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
        AssertLog(LogLevel.Debug, TreasureAward, 1, ("PlayerName", session.Player.Name), ("ItemName", treasure.Name), ("MonsterName", monster.Name));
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
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Lightning, ThreatLevel.Low), Times.Once());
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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low), Times.Once());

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

        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low), Times.Once());
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Ice, It.IsAny<ThreatLevel>()), Times.Never());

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
        AssertLog(LogLevel.Debug, TemplatesRetrieved, 1, ("DropTemplateCount", 2), ("MonsterName", monster.Name), ("ElementType", ElementType.Fire), ("ThreatLevel", ThreatLevel.Low), ("MonsterLevel", monster.Level));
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
        AssertLog(LogLevel.Debug, IngredientAward, 1, ("Quantity", 1), ("IngredientName", ingredient.Name), ("PlayerName", session.Player.Name), ("MonsterName", monster.Name), ("IngredientId", ingredient.Id));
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
        Assert.AreEqual(count, session.Player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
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
        AssertLog(LogLevel.Debug, IngredientComplete, 1, ("MonsterName", monster.Name), ("DropTemplateCount", 3), ("SuccessfulDropCount", 2), ("UniqueIngredientCount", 1));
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
        AssertLog(LogLevel.Information, GoldAward, 1, ("PlayerName", session.Player.Name), ("GoldReward", reward), ("BossName", boss.Name), ("BossOnlyFloor", bossOnlyFloor), ("PreviousGold", 20M), ("CurrentGold", 20M + reward));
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
        AssertLog(LogLevel.Trace, Incomplete, 1, ("MonsterName", monster.Name), ("FloorLevel", 1), ("IngredientsLooted", true), ("TreasureLootComplete", false), ("GoldLootComplete", true));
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
        AssertLog(LogLevel.Debug, Removal, 1, ("MonsterName", monster.Name), ("FloorLevel", 1), ("RoomName", room.Name), ("RoomRemovalCount", 1), ("FloorRemovalCount", 1));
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
        AssertLog(LogLevel.Debug, Removal, 1, ("MonsterName", monster.Name), ("RoomName", null), ("RoomRemovalCount", 0), ("FloorRemovalCount", 1));
    }

    [TestMethod]
    public void LootMonster_DropRetrievalFails_DoesNotLogCompletion()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        var expected = new InvalidOperationException("Drop retrieval failed.");
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low)).Throws(expected);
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
        AssertOrder(CollectStart, TemplatesRetrieved, DropRoll, DropRoll, IngredientComplete, TreasureAward, Removal, CollectComplete);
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

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.LootMonster(session, monster));

        Assert.AreEqual("baseDropRate", exception.ParamName);
        AssertLog(LogLevel.Debug, TemplatesRetrieved, 1, ("DropTemplateCount", 2));
        AssertLog(LogLevel.Trace, DropRoll, 1, ("IngredientName", first.Name), ("Successful", true));
        AssertLog(LogLevel.Trace, DropRoll, 1);
        AssertNoAwards();
        AssertLog(LogLevel.Debug, IngredientComplete, 0);
        AssertLog(LogLevel.Trace, Incomplete, 1, ("IngredientsLooted", false), ("TreasureLootComplete", false), ("GoldLootComplete", true));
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
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Boss)).Returns([drop]);
        session.Player.AddIngredient(ingredient, int.MaxValue);
        var owned = session.Player.Inventory.Ingredients.Single();

        Assert.ThrowsException<OverflowException>(() => _service.LootMonster(session, boss));

        AssertLog(LogLevel.Information, GoldAward, 1, ("GoldReward", 150M), ("CurrentGold", 170M));
        AssertLog(LogLevel.Trace, Incomplete, 1, ("IngredientsLooted", false), ("TreasureLootComplete", true), ("GoldLootComplete", true));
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
        AssertOrder(CollectStart, IngredientComplete, Incomplete, CollectStart, IngredientsSkipped, TreasureAward, Removal, CollectComplete);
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
}
