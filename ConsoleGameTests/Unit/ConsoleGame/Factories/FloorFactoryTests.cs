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
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories;

[TestClass]
public class FloorFactoryTests
{
    private readonly Mock<IMapFactory> _map = new();
    private readonly Mock<IMonsterFactory> _monsters = new();
    private readonly Mock<IItemFactory> _items = new();
    private readonly Mock<IRandomProvider> _random = new();
    private readonly Mock<ILogger<FloorFactory>> _logger = new();
    private readonly MonsterScalingProfile _profile = new(20m, 60);

    private FloorFactory _factory = null!;
    private List<Room> _rooms = null!;
    private List<Monster> _generatedMonsters = null!;
    private List<Item> _loot = null!;
    private List<Item> _stock = null!;

    [TestInitialize]
    public void Setup()
    {
        _random.Setup(r => r.Next()).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);

        _rooms = [new Room { Id = 1, Name = "Entrance" }, new Room { Id = 2, Name = "Hall" }];
        _generatedMonsters = [Regular(11)];
        _loot = [new Valuable { Name = "Gem", Value = 10m }];
        _stock = [new Consumable { Name = "Potion", ConsumableType = ConsumableType.Health }];

        _map.Setup(m => m.GenerateMap(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>())).Returns(() => _rooms);
        _monsters.Setup(m => m.GenerateMonsters(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<MonsterScalingProfile>())).Returns(() => _generatedMonsters);
        _items.Setup(i => i.GenerateLoot(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>())).Returns(() => _loot);
        _items.Setup(i => i.CreateMerchantItems(It.IsAny<int>())).Returns(() => _stock);

        var merchant = new Merchant(_items.Object);
        _factory = new FloorFactory(_map.Object, _monsters.Object, _items.Object, _random.Object, _logger.Object);
    }

    private Monster Regular(int id) => new(_random.Object) { Id = id, Name = $"Goblin {id}", ThreatLevel = ThreatLevel.Low, MaxHealth = 10, CurrentHealth = 10 };
    private BossMonster Boss(int id) => new(_random.Object) { Id = id, Name = $"Boss {id}", ThreatLevel = ThreatLevel.Boss };
    private EliteMonster Elite(int id) => new(_random.Object) { Id = id, Name = $"Elite {id}", ThreatLevel = ThreatLevel.Elite };

    private void Rooms(int combatRoomCount)
    {
        _rooms = [new Room { Id = 1, Name = "Entrance" }];
        _rooms.AddRange(Enumerable.Range(2, combatRoomCount).Select(id => new Room { Id = id, Name = $"Room {id}" }));
    }

    [TestMethod]
    [DataRow("mapFactory")]
    [DataRow("monsterFactory")]
    [DataRow("itemFactory")]
    [DataRow("randomProvider")]
    [DataRow("logger")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new FloorFactory(
            parameter == "mapFactory" ? null! : _map.Object,
            parameter == "monsterFactory" ? null! : _monsters.Object,
            parameter == "itemFactory" ? null! : _items.Object,
            parameter == "randomProvider" ? null! : _random.Object,
            parameter == "logger" ? null! : _logger.Object));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    [TestMethod]
    [DataRow(0, true)]
    [DataRow(-5, true)]
    [DataRow(int.MinValue, false)]
    [DataRow(0, false)]
    [DataRow(21, true)]
    [DataRow(int.MaxValue, true)]
    public void CreateFloor_InvalidLevel_ThrowsBeforeAccessingDependencies(int level, bool campaign)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.CreateFloor(level, campaign, false, _profile));

        Assert.AreEqual("level", exception.ParamName);
        _map.VerifyNoOtherCalls();
        _monsters.VerifyNoOtherCalls();
        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(2, true, false)]
    [DataRow(20, true, true)]
    [DataRow(5, false, false)]
    [DataRow(5, false, true)]
    [DataRow(21, false, true)]
    public void CreateFloor_CallsAllFactoriesWithExpectedArguments(int level, bool campaign, bool randomMap)
    {
        Rooms(3);
        _generatedMonsters.Add(Regular(12));

        var floor = _factory.CreateFloor(level, campaign, randomMap, _profile);

        Assert.AreEqual(level, floor.Level);
        _map.Verify(m => m.GenerateMap(level, campaign, randomMap), Times.Once);
        _monsters.Verify(m => m.GenerateMonsters(level, campaign, 4, It.Is<MonsterScalingProfile>(p => ReferenceEquals(p, _profile))), Times.Once);
        _items.Verify(i => i.GenerateLoot(level, 2, campaign), Times.Once);
        _items.Verify(i => i.CreateMerchantItems(level), Times.Once);
        _map.VerifyNoOtherCalls();
        _monsters.VerifyNoOtherCalls();
        _items.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateFloor_CreatesFloorWithExpectedCollectionsAndInitialMerchantState()
    {
        var floor = _factory.CreateFloor(2, true, false, _profile);

        Assert.AreEqual(2, floor.Level);
        CollectionAssert.AreEqual(_rooms, floor.Rooms);
        CollectionAssert.AreEqual(_generatedMonsters, floor.Monsters);
        CollectionAssert.AreEqual(_loot, floor.Loot);
        CollectionAssert.AreEqual(_stock, floor.Merchant.GetMerchantItems().ToList());
        Assert.AreSame(_rooms[0], floor.GetEntrance());
        Assert.IsFalse(floor.Merchant.HasMetMerchant);
        Assert.IsFalse(floor.Merchant.HasReceivedStarterPack);
        Assert.IsFalse(floor.IsBossOnlyFloor);
        Assert.AreEqual(9, floor.Merchant.StockRefreshPrice(floor.Level));
    }

    [TestMethod]
    public void CreateFloor_GeneratesDependenciesInOrderAndAssignsContentBeforeMerchantStock()
    {
        var calls = new List<string>();
        _map.Setup(m => m.GenerateMap(2, true, false)).Returns(() =>
        {
            calls.Add("map");
            return _rooms;
        });
        _monsters.Setup(m => m.GenerateMonsters(2, true, 2, _profile)).Returns(() =>
        {
            calls.Add("monsters");
            return _generatedMonsters;
        });
        _items.Setup(i => i.GenerateLoot(2, 1, true)).Returns(() =>
        {
            calls.Add("loot");
            return _loot;
        });
        _items.Setup(i => i.CreateMerchantItems(2)).Returns(() =>
        {
            calls.Add("merchant");
            Assert.AreSame(_loot.Single(), _generatedMonsters.Single().Treasure);
            Assert.AreSame(_rooms[1], _generatedMonsters.Single().Room);
            Assert.IsTrue(_rooms[1].Monsters.Contains(_generatedMonsters.Single()));
            return _stock;
        });

        _factory.CreateFloor(2, true, false, _profile);

        CollectionAssert.AreEqual(new[] { "map", "monsters", "loot", "merchant" }, calls);
    }

    [TestMethod]
    public void CreateFloor_UsesInjectedRandomProviderForRoomAssignment()
    {
        Rooms(2);
        _random.Setup(r => r.Next(0, 2)).Returns(1);

        var floor = _factory.CreateFloor(2, true, false, _profile);

        Assert.AreSame(floor.Rooms[2], floor.Monsters.Single().Room);
        Assert.AreSame(floor.Loot.Single(), floor.Monsters.Single().Treasure);

        _random.Verify(r => r.Next(0, 2), Times.Once);
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateFloor_AssignsEveryMonsterAndLootItemWithConsistentReferences()
    {
        Rooms(2);
        _generatedMonsters = [Regular(11), Regular(12), Regular(13)];
        _loot = [new Valuable { Name = "Gem" }, new Consumable { Name = "Potion" }];

        var floor = _factory.CreateFloor(5, false, true, _profile);

        Assert.AreEqual(0, floor.GetEntrance().Monsters.Count);
        CollectionAssert.AreEquivalent(floor.Monsters, floor.Rooms.SelectMany(r => r.Monsters).ToList());
        foreach (var monster in floor.Monsters)
        {
            Assert.IsNotNull(monster.Room);
            Assert.IsTrue(monster.Room.Monsters.Contains(monster));
            Assert.IsTrue(floor.Rooms.Contains(monster.Room));
        }

        CollectionAssert.AreEquivalent(floor.Loot, floor.Monsters.Where(m => m.Treasure != null).Select(m => m.Treasure!).ToList());
        foreach (var item in floor.Loot)
        {
            Assert.IsNotNull(item.Monster);
            Assert.AreSame(item, item.Monster.Treasure);
            Assert.AreEqual(item.Monster.Id, item.MonsterId);
        }

        Assert.AreEqual(1, floor.Monsters.Count(m => m.Treasure == null));
        Assert.IsTrue(floor.Merchant.GetMerchantItems().All(i => !floor.Loot.Contains(i)));
    }

    [TestMethod]
    public void CreateFloor_BossAndEliteMonstersOccupyExclusiveRooms()
    {
        Rooms(3);
        _generatedMonsters = [Regular(11), Boss(12), Elite(13), Regular(14)];

        var floor = _factory.CreateFloor(15, true, false, _profile);
        var boss = floor.Monsters.OfType<BossMonster>().Single();
        var elite = floor.Monsters.OfType<EliteMonster>().Single();

        Assert.AreNotSame(boss.Room, elite.Room);
        Assert.AreSame(boss, boss.Room!.Monsters.Single());
        Assert.AreSame(elite, elite.Room!.Monsters.Single());
        Assert.IsFalse(floor.IsBossOnlyFloor);
        Assert.AreEqual(0, floor.GetEntrance().Monsters.Count);
        CollectionAssert.AreEquivalent(floor.Monsters, floor.Rooms.SelectMany(r => r.Monsters).ToList());
    }

    [TestMethod]
    public void CreateFloor_SingleBoss_SetsBossOnlyFlag()
    {
        _generatedMonsters = [Boss(11)];

        var floor = _factory.CreateFloor(10, true, false, _profile);

        Assert.IsTrue(floor.IsBossOnlyFloor);
        Assert.AreSame(floor.Monsters.Single(), floor.Rooms[1].Monsters.Single());
        Assert.AreSame(floor.Loot.Single(), floor.Monsters.Single().Treasure);
    }

    [TestMethod]
    public void CreateFloor_SingleElite_IsNotBossOnlyFloor()
    {
        _generatedMonsters = [Elite(11)];

        var floor = _factory.CreateFloor(11, true, false, _profile);

        Assert.IsFalse(floor.IsBossOnlyFloor);
        Assert.AreSame(floor.Monsters.Single(), floor.Rooms[1].Monsters.Single());
    }

    [TestMethod]
    public void CreateFloor_EmptyLootAndMerchantStock_StillCreatesFloor()
    {
        _loot = [];
        _stock = [];

        var floor = _factory.CreateFloor(2, true, false, _profile);

        Assert.AreEqual(0, floor.Loot.Count);
        Assert.AreEqual(0, floor.Merchant.GetMerchantItems().Count);
        Assert.IsNull(floor.Monsters.Single().Treasure);
        Assert.IsNotNull(floor.Monsters.Single().Room);
        _items.Verify(i => i.CreateMerchantItems(2), Times.Once);
    }

    [TestMethod]
    public void CreateFloor_MapGenerationFailure_PropagatesAndStopsPipeline()
    {
        var error = new InvalidOperationException("Map failed.");
        _map.Setup(m => m.GenerateMap(2, true, false)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile)));
        _monsters.VerifyNoOtherCalls();
        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateFloor_MonsterGenerationFailure_PropagatesAndStopsPipeline()
    {
        var error = new InvalidOperationException("Monsters failed.");
        _monsters.Setup(m => m.GenerateMonsters(2, true, 2, _profile)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile)));
        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateFloor_InvalidProfileRejectedByMonsterFactory_StopsPipeline()
    {
        var invalid = new MonsterScalingProfile(0m, 60);
        var error = new ArgumentOutOfRangeException("BaseDamage");
        _monsters.Setup(m => m.GenerateMonsters(2, true, 2, invalid)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.CreateFloor(2, true, false, invalid)));
        _map.Verify(m => m.GenerateMap(2, true, false), Times.Once);
        _items.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateFloor_LootGenerationFailure_PropagatesWithoutAssigningContent()
    {
        var error = new InvalidOperationException("Loot failed.");
        _items.Setup(i => i.GenerateLoot(2, 1, true)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile)));
        Assert.IsNull(_generatedMonsters.Single().Treasure);
        Assert.IsNull(_generatedMonsters.Single().Room);
        _items.Verify(i => i.CreateMerchantItems(It.IsAny<int>()), Times.Never);
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateFloor_TooMuchLoot_DoesNotAssignRoomsOrGenerateStock()
    {
        _loot.Add(new Valuable { Name = "Second gem" });

        var error = Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile));

        StringAssert.Contains(error.Message, "Not enough monsters to assign items");
        Assert.IsNull(_generatedMonsters.Single().Treasure);
        Assert.IsNull(_generatedMonsters.Single().Room);
        Assert.IsTrue(_rooms.All(r => r.Monsters.Count == 0));
        _items.Verify(i => i.CreateMerchantItems(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    [DataRow("missing entrance")]
    [DataRow("entrance only")]
    [DataRow("multiple bosses")]
    [DataRow("no regular room")]
    [DataRow("too many elites")]
    public void CreateFloor_RoomAssignmentFailure_PreventsMerchantGeneration(string scenario)
    {
        _loot = [];
        switch (scenario)
        {
            case "missing entrance": _rooms = [new Room { Name = "Hall" }]; break;
            case "entrance only": Rooms(0); break;
            case "multiple bosses": Rooms(2); _generatedMonsters = [Boss(11), Boss(12)]; break;
            case "no regular room": _generatedMonsters = [Boss(11), Regular(12)]; break;
            case "too many elites": _generatedMonsters = [Elite(11), Elite(12)]; break;
        }

        Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile));

        Assert.IsTrue(_rooms.All(r => r.Monsters.Count == 0));
        _items.Verify(i => i.CreateMerchantItems(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void CreateFloor_MerchantGenerationFailure_PropagatesOriginalException()
    {
        var error = new InvalidOperationException("Merchant stock failed.");
        _items.Setup(i => i.CreateMerchantItems(2)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateFloor(2, true, false, _profile)));

        // The pipeline has already assigned content when merchant generation fails.
        Assert.AreSame(_loot.Single(), _generatedMonsters.Single().Treasure);
        Assert.AreSame(_rooms[1], _generatedMonsters.Single().Room);
        _items.Verify(i => i.CreateMerchantItems(2), Times.Once);
    }
    
    [TestMethod]
public void CreateFloor_ConsecutiveFloors_HaveIndependentMerchants()
{
    // Arrange
    var firstItem = new Weapon { Name = "First Floor Sword" };
    var secondItem = new Weapon { Name = "Second Floor Sword" };

    _map.Setup(m => m.GenerateMap(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
        .Returns(() =>
        [
            new Room { Id = 1, Name = "Entrance" },
            new Room { Id = 2, Name = "Hall" }
        ]);

    _monsters.Setup(m => m.GenerateMonsters(
            It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<MonsterScalingProfile>()))
        .Returns(() => [Regular(11)]);

    _items.Setup(i => i.GenerateLoot(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>()))
        .Returns(() => []);

    _items.Setup(i => i.CreateMerchantItems(2))
        .Returns(() => [firstItem]);

    _items.Setup(i => i.CreateMerchantItems(3))
        .Returns(() => [secondItem]);

    var firstFloor = _factory.CreateFloor(2, false, false, _profile);

    firstFloor.Merchant.HasMetMerchant = true;
    firstFloor.Merchant.HasReceivedStarterPack = true;
    firstFloor.Merchant.RefreshMerchantStock(firstFloor.Level);

    Assert.AreEqual(18, firstFloor.Merchant.StockRefreshPrice(firstFloor.Level));

    // Act
    var secondFloor = _factory.CreateFloor(3, false, false, _profile);

    // Assert - merchants are independent instances.
    Assert.AreNotSame(firstFloor.Merchant, secondFloor.Merchant);

    // Persistent encounter state is transferred by FloorProgressionService,
    // not by FloorFactory.
    Assert.IsTrue(firstFloor.Merchant.HasMetMerchant);
    Assert.IsTrue(firstFloor.Merchant.HasReceivedStarterPack);

    Assert.IsFalse(secondFloor.Merchant.HasMetMerchant);
    Assert.IsFalse(secondFloor.Merchant.HasReceivedStarterPack);

    // Refresh pricing remains independent.
    Assert.AreEqual(18, firstFloor.Merchant.StockRefreshPrice(firstFloor.Level));
    Assert.AreEqual(11, secondFloor.Merchant.StockRefreshPrice(secondFloor.Level));

    // Each floor retains its own generated stock.
    Assert.AreEqual(1, firstFloor.Merchant.GetMerchantItems().Count);
    Assert.AreEqual(1, secondFloor.Merchant.GetMerchantItems().Count);

    Assert.AreSame(firstItem, firstFloor.Merchant.GetMerchantItems().Single());
    Assert.AreSame(secondItem, secondFloor.Merchant.GetMerchantItems().Single());

    // Mutating the second merchant must not affect the first.
    secondFloor.Merchant.HasMetMerchant = true;
    secondFloor.Merchant.RemoveMerchantItem(secondItem);

    Assert.IsTrue(firstFloor.Merchant.HasMetMerchant);
    Assert.AreEqual(1, firstFloor.Merchant.GetMerchantItems().Count);
    Assert.AreEqual(0, secondFloor.Merchant.GetMerchantItems().Count);

    _items.Verify(i => i.CreateMerchantItems(2), Times.Exactly(2));
    _items.Verify(i => i.CreateMerchantItems(3), Times.Once);
}


}