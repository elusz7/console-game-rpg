using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Models;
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

    [TestInitialize]
    public void Setup()
    {
        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.0);
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(It.IsAny<ElementType>(), It.IsAny<ThreatLevel>())).Returns([]);
        _service = new LootService(_monsterDropDaoMock.Object, _randomProviderMock.Object, _loggerMock.Object);
    }

    private static Player CreatePlayer()
    {
        var player = new Player { Name = "Test Player", Archetype = new Archetype { Name = "Warrior", HealthBase = 10, ArchetypeType = ArchetypeType.Martial } };
        player.Initialize();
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
        var floor = new Floor(_itemFactoryMock.Object, _randomProviderMock.Object) { Rooms = [room], Monsters = [monster], Level = 1, IsBossOnlyFloor = bossOnlyFloor };
        player.CurrentRoom = room;
        return new GameSession(player, floor, false);
    }

    private static Ingredient CreateIngredient(int id = 1, string name = "Fire Essence") => new() { Id = id, Name = name, ComponentType = ComponentType.Essence };

    private static MonsterDrop CreateDrop(Ingredient ingredient, decimal rate = 25M) => new() { Element = ElementType.Fire, ThreatLevel = ThreatLevel.Low, Ingredient = ingredient, IngredientId = ingredient.Id, DropRate = rate };

    private void SetupDrops(params MonsterDrop[] drops) => _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low)).Returns(drops.ToList());

    private void AssertLog(LogLevel level, string prefix, Times times, params (string Key, object? Value)[] properties)
    {
        _loggerMock.Verify(l => l.Log(level, It.IsAny<EventId>(), It.Is<It.IsAnyType>((state, type) => MatchesLog(state, prefix, properties)), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), times);
    }

    private static bool MatchesLog(object state, string prefix, (string Key, object? Value)[] properties)
    {
        if (state is not IEnumerable<KeyValuePair<string, object?>> values)
            return false;
        var entries = values.ToList();
        return entries.Any(e => e is { Key: "{OriginalFormat}", Value: string template } && template.StartsWith(prefix, StringComparison.Ordinal)) && properties.All(p => entries.Any(e => e.Key == p.Key && Equals(e.Value, p.Value)));
    }

    private void AssertNoLogging() => _loggerMock.Verify(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never());
    private void AssertNoCompletion() => AssertLog(LogLevel.Debug, "Completed loot collection", Times.Never());
    private void AssertNoAwards() => AssertLog(LogLevel.Debug, "Awarded {Quantity}", Times.Never());

    [TestMethod]
    public void Constructor_NullMonsterDropDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new LootService(null!, _randomProviderMock.Object, _loggerMock.Object));
        Assert.AreEqual("monsterDropDao", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new LootService(_monsterDropDaoMock.Object, null!, _loggerMock.Object));
        Assert.AreEqual("randomProvider", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new LootService(_monsterDropDaoMock.Object, _randomProviderMock.Object, null!));
        Assert.AreEqual("logger", exception.ParamName);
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
        AssertLog(LogLevel.Debug, "Loot collection rejected", Times.Once(), ("MonsterName", monster.Name), ("CurrentHealth", monster.CurrentHealth));
        AssertLog(LogLevel.Debug, "Collecting loot from monster", Times.Never());
        AssertNoCompletion();
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_ValidRequest_LogsCollectionAttempt(bool collectTreasure)
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        _monsterDropDaoMock.Setup(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, "Collecting loot from monster", Times.Once(), ("MonsterName", monster.Name), ("PlayerName", session.Player.Name), ("FloorLevel", 1), ("CollectTreasure", collectTreasure));
            AssertNoCompletion();
        }).Returns([]);
        _service.LootMonster(session, monster, collectTreasure);
        _monsterDropDaoMock.Verify(d => d.GetDropsByElementTypeAndThreatLevel(ElementType.Fire, ThreatLevel.Low), Times.Once());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LootMonster_Success_LogsCollectionCompletion(bool collectTreasure)
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        _service.LootMonster(session, monster, collectTreasure);
        Assert.IsTrue(monster.IngredientsLooted);
        Assert.AreEqual(collectTreasure, monster.TreasureLooted);
        AssertLog(LogLevel.Debug, "Completed loot collection", Times.Once(), ("MonsterName", monster.Name), ("IngredientsLooted", true), ("TreasureLooted", collectTreasure), ("GoldLootComplete", true));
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
        AssertLog(LogLevel.Debug, "Player {PlayerName} collected treasure", Times.Once(), ("PlayerName", session.Player.Name), ("ItemName", treasure.Name), ("MonsterName", monster.Name));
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
        AssertLog(LogLevel.Trace, "Physical treasure collection deferred", Times.Once(), ("MonsterName", monster.Name));
        AssertLog(LogLevel.Debug, "Player {PlayerName} collected treasure", Times.Never());
    }

    [TestMethod]
    public void LootMonster_TreasureAlreadyLooted_LogsSkippedCollection()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        _service.LootMonster(session, monster);
        _service.LootMonster(session, monster);
        AssertLog(LogLevel.Trace, "Skipping physical treasure collection", Times.Once(), ("MonsterName", monster.Name));
        AssertLog(LogLevel.Debug, "Player {PlayerName} collected treasure", Times.Once());
    }

    [TestMethod]
    public void LootMonster_NoTreasure_LogsMissingTreasure()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        monster.Treasure = null;
        _service.LootMonster(session, monster);
        Assert.IsTrue(monster.TreasureLooted);
        AssertLog(LogLevel.Trace, "Monster {MonsterName} has no physical treasure", Times.Once(), ("MonsterName", monster.Name));
    }

    [TestMethod]
    public void LootMonster_NoAffinity_LogsSkippedIngredients()
    {
        // Arrange
        var monster = CreateMonster();
        monster.Affinity = null;

        var session = CreateSession(monster);

        // Act
        _service.LootMonster(session, monster);

        // Assert
        Assert.IsTrue(monster.IngredientsLooted);

        AssertLog(LogLevel.Trace, "Skipping ingredient drops", Times.Once(), ("MonsterName", monster.Name));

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

        AssertLog(LogLevel.Trace, "Skipping ingredient drops", Times.Never());

        AssertLog(LogLevel.Debug, "Awarded {Quantity}", Times.Once(),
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

        AssertLog(LogLevel.Debug, "Retrieved {DropTemplateCount}", Times.Once(),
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
        AssertLog(LogLevel.Trace, "Skipping ingredient collection", Times.Once(), ("MonsterName", monster.Name));
        _monsterDropDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void LootMonster_NoMatchingDrops_LogsEmptyTemplatePool()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        _service.LootMonster(session, monster);
        Assert.IsTrue(monster.IngredientsLooted);
        AssertLog(LogLevel.Debug, "Retrieved {DropTemplateCount}", Times.Once(), ("DropTemplateCount", 0), ("MonsterName", monster.Name));
        AssertLog(LogLevel.Trace, "No matching ingredient drop templates", Times.Once(), ("MonsterName", monster.Name));
        _randomProviderMock.Verify(r => r.NextDouble(), Times.Never());
    }

    [TestMethod]
    public void LootMonster_MatchingDrops_LogsAvailableTemplates()
    {
        var monster = CreateMonster(true);
        var session = CreateSession(monster);
        SetupDrops(CreateDrop(CreateIngredient()), CreateDrop(CreateIngredient(2, "Fire Core")));
        _service.LootMonster(session, monster);
        AssertLog(LogLevel.Debug, "Retrieved {DropTemplateCount}", Times.Once(), ("DropTemplateCount", 2), ("MonsterName", monster.Name), ("ElementType", ElementType.Fire), ("ThreatLevel", ThreatLevel.Low), ("MonsterLevel", monster.Level));
    }

    [TestMethod]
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
        AssertLog(LogLevel.Trace, "Ingredient drop roll", Times.Once(),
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
        AssertLog(LogLevel.Debug, "Awarded {Quantity}", Times.Once(), ("Quantity", 1), ("IngredientName", ingredient.Name), ("PlayerName", session.Player.Name), ("MonsterName", monster.Name), ("IngredientId", ingredient.Id));
    }

    [TestMethod]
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
        AssertLog(LogLevel.Debug, "Awarded {Quantity}", Times.Once(), ("Quantity", count), ("IngredientId", ingredient.Id));
        AssertLog(LogLevel.Debug, "Awarded {Quantity}", Times.Once());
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
        AssertLog(LogLevel.Debug, "Completed ingredient collection", Times.Once(), ("MonsterName", monster.Name), ("DropTemplateCount", 3), ("SuccessfulDropCount", 2), ("UniqueIngredientCount", 1));
        Assert.AreEqual(2, session.Player.Inventory.Ingredients.Single().Quantity);
    }

    [TestMethod]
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
        AssertLog(LogLevel.Information, "Player {PlayerName} collected {GoldReward}", Times.Once(), ("PlayerName", session.Player.Name), ("GoldReward", reward), ("BossName", boss.Name), ("BossOnlyFloor", bossOnlyFloor), ("PreviousGold", 20M), ("CurrentGold", 20M + reward));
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
        AssertLog(LogLevel.Trace, "Skipping gold reward", Times.Once(), ("BossName", boss.Name));
        AssertLog(LogLevel.Information, "Player {PlayerName} collected {GoldReward}", Times.Once());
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
        AssertLog(LogLevel.Information, "Player {PlayerName} collected {GoldReward}", Times.Never());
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
        AssertLog(LogLevel.Trace, "Monster {MonsterName} remains on floor", Times.Once(), ("MonsterName", monster.Name), ("FloorLevel", 1), ("IngredientsLooted", true), ("TreasureLootComplete", false), ("GoldLootComplete", true));
        AssertLog(LogLevel.Debug, "Removed fully looted monster", Times.Never());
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
        AssertLog(LogLevel.Debug, "Removed fully looted monster", Times.Once(), ("MonsterName", monster.Name), ("FloorLevel", 1), ("RoomName", room.Name), ("RoomRemovalCount", 1), ("FloorRemovalCount", 1));
    }

    [TestMethod]
    public void LootMonster_AlreadyRemovedMonster_DoesNotLogDuplicateRemoval()
    {
        var monster = CreateMonster();
        var session = CreateSession(monster);
        _service.LootMonster(session, monster);
        _service.LootMonster(session, monster);
        AssertLog(LogLevel.Debug, "Removed fully looted monster", Times.Once());
        AssertLog(LogLevel.Trace, "Fully looted monster {MonsterName} was not present", Times.Once(), ("MonsterName", monster.Name));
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
        AssertLog(LogLevel.Debug, "Removed fully looted monster", Times.Once(), ("MonsterName", monster.Name), ("RoomName", null), ("RoomRemovalCount", 0), ("FloorRemovalCount", 1));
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
        AssertLog(LogLevel.Debug, "Completed ingredient collection", Times.Never());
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
        AssertLog(LogLevel.Debug, "Player {PlayerName} collected treasure", Times.Never());
        AssertLog(LogLevel.Debug, "Removed fully looted monster", Times.Never());
        AssertNoCompletion();
    }
}