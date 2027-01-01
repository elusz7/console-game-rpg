using ConsoleGame.Factories;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.LoggingTests;

[TestClass]
public class FloorFactoryLoggingTests
{
    private readonly Mock<IMapFactory> _map = new();
    private readonly Mock<IMonsterFactory> _monsterFactory = new();
    private readonly Mock<IItemFactory> _itemFactory = new();
    private readonly Mock<IRandomProvider> _random = new();
    private readonly Mock<ILogger<FloorFactory>> _logger = new();
    private readonly MonsterScalingProfile _profile = new(20m, 60);
    private FloorFactory _factory = null!;

    private List<Room> _rooms = null!;
    private List<Monster> _monsters = null!;
    private List<Item> _loot = null!;
    private List<Item> _stock = null!;

    private const string Start = "Generating floor {FloorLevel}. Campaign: {Campaign}, Random map: {RandomMap}";
    private const string MapGenerated = "Generated {RoomCount} rooms for floor {FloorLevel}.";
    private const string MonstersGenerated = "Generated {MonsterCount} monsters for floor {FloorLevel}.";
    private const string LootGenerated = "Generated {LootCount} loot items for floor {FloorLevel}.";
    private const string Completed = "Created floor {FloorLevel} with {RoomCount} rooms, {MonsterCount} monsters and {LootCount} loot items. Campaign: {Campaign}, Boss-only floor: {IsBossOnlyFloor}";

    [TestInitialize]
    public void Setup()
    {
        _random.Setup(r => r.Next()).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);

        _rooms = [new Room { Name = "Entrance" }, new Room { Name = "Hall" }];
        _monsters = [new Monster { Name = "Goblin" }];
        _loot = [new Valuable { Name = "Gem", Value = 10m }];
        _stock = [new Consumable { Name = "Potion" }];

        _map.Setup(m => m.GenerateMap(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>())).Returns(() => _rooms);
        _monsterFactory.Setup(m => m.GenerateMonsters(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<MonsterScalingProfile>())).Returns(() => _monsters);
        _itemFactory.Setup(i => i.GenerateLoot(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>())).Returns(() => _loot);
        _itemFactory.Setup(i => i.CreateMerchantItems(It.IsAny<int>())).Returns(() => _stock);

        
        _factory = new FloorFactory(_map.Object, _monsterFactory.Object, _itemFactory.Object, _random.Object, _logger.Object);
    }

    private sealed record Entry(LogLevel Level, Dictionary<string, object?> State, Exception? Exception)
    {
        public string Template => (string)State["{OriginalFormat}"]!;
    }

    private List<Entry> Logs() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new Entry((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value), (Exception?)i.Arguments[3])).ToList();

    private void Check(string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        var entries = Logs().Where(e => e.Template == template).ToList();
        Assert.AreEqual(1, entries.Count, template);
        var entry = entries.Single();
        Assert.AreEqual(level, entry.Level, template);
        Assert.IsNull(entry.Exception, template);

        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(entry.State.ContainsKey(key), key);
            Assert.AreEqual(value, entry.State[key], key);
        }
    }

    private void Sequence(params string[] expected) => CollectionAssert.AreEqual(expected, Logs().Select(e => e.Template).ToArray());

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void CreateFloor_Success_LogsGenerationParametersAndActualCountsInOrder(bool campaign, bool randomMap)
    {
        _rooms.Add(new Room { Name = "Chamber" });
        _monsters.Add(new Monster { Name = "Orc" });

        var floor = _factory.CreateFloor(5, campaign, randomMap, _profile);

        Check(Start, LogLevel.Debug, ("FloorLevel", 5), ("Campaign", campaign), ("RandomMap", randomMap));
        Check(MapGenerated, LogLevel.Debug, ("RoomCount", 3), ("FloorLevel", 5));
        Check(MonstersGenerated, LogLevel.Debug, ("MonsterCount", 2), ("FloorLevel", 5));
        Check(LootGenerated, LogLevel.Debug, ("LootCount", 1), ("FloorLevel", 5));
        Check(Completed, LogLevel.Information, ("FloorLevel", 5), ("RoomCount", floor.Rooms.Count), ("MonsterCount", floor.Monsters.Count), ("LootCount", floor.Loot.Count), ("Campaign", campaign), ("IsBossOnlyFloor", false));
        Sequence(Start, MapGenerated, MonstersGenerated, LootGenerated, Completed);
    }

    [TestMethod]
    public void CreateFloor_BossOnlyFloor_LogsTrueBossFlag()
    {
        _monsters = [new BossMonster(_random.Object) { Name = "Dragon" }];

        var floor = _factory.CreateFloor(10, true, false, _profile);

        Assert.IsTrue(floor.IsBossOnlyFloor);
        Check(Completed, LogLevel.Information, ("FloorLevel", 10), ("RoomCount", 2), ("MonsterCount", 1), ("LootCount", 1), ("Campaign", true), ("IsBossOnlyFloor", true));
        Sequence(Start, MapGenerated, MonstersGenerated, LootGenerated, Completed);
    }

    [TestMethod]
    public void CreateFloor_BossWithRegularMonsters_LogsFalseBossFlag()
    {
        _rooms.Add(new Room { Name = "Chamber" });
        _monsters = [new BossMonster(_random.Object) { Name = "Dragon" }, new Monster { Name = "Goblin" }];

        var floor = _factory.CreateFloor(15, true, false, _profile);

        Assert.IsFalse(floor.IsBossOnlyFloor);
        Check(Completed, LogLevel.Information, ("FloorLevel", 15), ("MonsterCount", 2), ("IsBossOnlyFloor", false));
    }

    [TestMethod]
    public void CreateFloor_EmptyLootAndStock_LogsZeroLootAndSuccessfulCompletion()
    {
        _loot = [];
        _stock = [];

        _factory.CreateFloor(2, false, false, _profile);

        Check(LootGenerated, LogLevel.Debug, ("FloorLevel", 2), ("LootCount", 0));
        Check(Completed, LogLevel.Information, ("FloorLevel", 2), ("LootCount", 0), ("Campaign", false));
        Sequence(Start, MapGenerated, MonstersGenerated, LootGenerated, Completed);
    }

    [TestMethod]
    public void CreateFloor_InformationSuccessIsNotLoggedUntilMerchantStockIsGenerated()
    {
        _itemFactory.Setup(i => i.CreateMerchantItems(2)).Returns(() =>
        {
            Sequence(Start, MapGenerated, MonstersGenerated, LootGenerated);
            Assert.IsNotNull(_monsters.Single().Room);
            Assert.AreSame(_loot.Single(), _monsters.Single().Treasure);
            return _stock;
        });

        _factory.CreateFloor(2, true, false, _profile);

        Sequence(Start, MapGenerated, MonstersGenerated, LootGenerated, Completed);
    }

    [TestMethod]
    [DataRow(0, true)]
    [DataRow(-1, true)]
    [DataRow(int.MinValue, false)]
    [DataRow(21, true)]
    [DataRow(int.MaxValue, true)]
    public void CreateFloor_InvalidLevel_DoesNotLogAnythingOrAccessFactories(int level, bool campaign)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.CreateFloor(level, campaign, true, _profile));

        Assert.AreEqual(0, Logs().Count);
        _map.VerifyNoOtherCalls();
        _monsterFactory.VerifyNoOtherCalls();
        _itemFactory.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateFloor_MapGenerationFails_LogsStartOnly()
    {
        var error = new InvalidOperationException("Map generation failed.");
        _map.Setup(m => m.GenerateMap(2, true, false)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile)));

        Check(Start, LogLevel.Debug, ("FloorLevel", 2), ("Campaign", true), ("RandomMap", false));
        Sequence(Start);
    }

    [TestMethod]
    public void CreateFloor_MonsterGenerationFails_LogsMapCompletionButNotMonsterCompletion()
    {
        var error = new InvalidOperationException("Monster generation failed.");
        _monsterFactory.Setup(m => m.GenerateMonsters(2, true, 2, _profile)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile)));

        Check(MapGenerated, LogLevel.Debug, ("FloorLevel", 2), ("RoomCount", 2));
        Sequence(Start, MapGenerated);
    }

    [TestMethod]
    public void CreateFloor_LootGenerationFails_LogsOnlySuccessfulEarlierStages()
    {
        var error = new InvalidOperationException("Loot generation failed.");
        _itemFactory.Setup(i => i.GenerateLoot(2, 1, true)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile)));

        Check(MonstersGenerated, LogLevel.Debug, ("FloorLevel", 2), ("MonsterCount", 1));
        Sequence(Start, MapGenerated, MonstersGenerated);
    }

    [TestMethod]
    public void CreateFloor_TooMuchLoot_LogsGeneratedCountsWithoutFinalSuccess()
    {
        _loot.Add(new Valuable { Name = "Extra gem" });

        Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile));

        Check(LootGenerated, LogLevel.Debug, ("FloorLevel", 2), ("LootCount", 2));
        Sequence(Start, MapGenerated, MonstersGenerated, LootGenerated);
        _itemFactory.Verify(i => i.CreateMerchantItems(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    [DataRow("missing entrance")]
    [DataRow("entrance only")]
    [DataRow("multiple bosses")]
    public void CreateFloor_RoomAssignmentFails_DoesNotLogFloorCreated(string scenario)
    {
        _loot = [];
        switch (scenario)
        {
            case "missing entrance": _rooms = [new Room { Name = "Hall" }]; break;
            case "entrance only": _rooms = [new Room { Name = "Entrance" }]; break;
            case "multiple bosses": _monsters = [new BossMonster(_random.Object), new BossMonster(_random.Object)]; break;
        }

        Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile));

        Check(MapGenerated, LogLevel.Debug, ("FloorLevel", 2), ("RoomCount", _rooms.Count));
        Check(MonstersGenerated, LogLevel.Debug, ("FloorLevel", 2), ("MonsterCount", _monsters.Count));
        Sequence(Start, MapGenerated, MonstersGenerated, LootGenerated);
        _itemFactory.Verify(i => i.CreateMerchantItems(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void CreateFloor_MerchantGenerationFails_LogsGenerationStagesButNotFinalSuccess()
    {
        var error = new InvalidOperationException("Merchant stock failed.");
        _itemFactory.Setup(i => i.CreateMerchantItems(2)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile)));

        Sequence(Start, MapGenerated, MonstersGenerated, LootGenerated);
        Assert.IsFalse(Logs().Any(e => e.Level == LogLevel.Information));
    }
}