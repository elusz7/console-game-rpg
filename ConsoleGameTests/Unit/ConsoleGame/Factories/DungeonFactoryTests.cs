using ConsoleGame.Exceptions;
using ConsoleGame.Factories;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Rules;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories;

[TestClass]
public class DungeonFactoryTests
{
    private Mock<IMapFactory> _map = null!;
    private Mock<IMonsterFactory> _monsters = null!;
    private Mock<IItemFactory> _items = null!;
    private Mock<IRandomProvider> _random = null!;

    private DungeonFactory _factory = null!;

    private List<Room> _rooms = null!;
    private List<Monster> _generatedMonsters = null!;
    private List<Item> _stock = null!;
    private List<Item> _loot = null!;

    private readonly MonsterScalingProfile _profile = new(20M, 60);

    private const int DungeonLevel = 10;
    private const MythosType Mythos = MythosType.Primordial;
    private const CreatureFamily Family = CreatureFamily.Beast;

    [TestInitialize]
    public void Setup()
    {
        _map = new Mock<IMapFactory>();
        _monsters = new Mock<IMonsterFactory>();
        _items = new Mock<IItemFactory>();
        _random = new Mock<IRandomProvider>();

        _random.Setup(r => r.Next()).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);

        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _random.Setup(r => r.NextDouble()).Returns(0.0);

        ResetFixtures();

        _map.Setup(m => m.GenerateDungeonMap(
                It.IsAny<DungeonSize>(),
                It.IsAny<MythosType?>(),
                It.IsAny<CreatureFamily?>()))
            .Returns(() => _rooms);

        _monsters.Setup(m => m.GenerateMonstersForDungeon(
                It.IsAny<int>(),
                It.IsAny<DungeonSize>(),
                It.IsAny<DungeonBalance>(),
                It.IsAny<MonsterScalingProfile>(),
                It.IsAny<MythosType?>(),
                It.IsAny<CreatureFamily?>()))
            .Returns(() => _generatedMonsters);

        _items.Setup(i => i.GenerateDungeonLoot(It.IsAny<int>(), It.IsAny<ArchetypeType>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns(() => _loot);

        _items.Setup(i => i.CreateMerchantItems(It.IsAny<int>()))
            .Returns(() => _stock);

        _factory = new DungeonFactory(
            _map.Object,
            _monsters.Object,
            _items.Object,
            _random.Object,
            NullLogger<DungeonFactory>.Instance);
    }

    #region Test Fixtures

    private void ResetFixtures(DungeonSize size = DungeonSize.Small)
    {
        _rooms =
        [
            new Room
            {
                Id = 1,
                Name = "Entrance"
            },
            .. Enumerable.Range(2, (int)size - 1)
                .Select(id => new Room
                {
                    Id = id,
                    Name = $"Dungeon Room {id}"
                }),
            new BossRoom
            {
                Id = (int)size + 1,
                Name = "Primordial Chamber",
                Description = "A chamber containing a powerful Primordial creature.",
                Mythos = Mythos
            }
        ];

        _generatedMonsters =
        [
            CreateMonster(ThreatLevel.Low, 1),
            CreateMonster(ThreatLevel.Medium, 2),
            CreateMonster(ThreatLevel.High, 3),
            CreateMonster(ThreatLevel.Elite, 4),
            CreateMonster(ThreatLevel.Boss, 5)
        ];

        _loot =
        [
            new Weapon
            {
                Name = "Boss Reward",
                RequiredLevel = DungeonLevel + 1,
                AttackPower = 30,
                DamageType = DamageType.Martial,
                Durability = 10,
                Value = 50M
            },
            new Consumable
            {
                Name = "Elite Health Potion",
                RequiredLevel = DungeonLevel,
                ConsumableType = ConsumableType.Health,
                Power = 20,
                Value = 10M
            },
            new Valuable
            {
                Name = "Regular Monster Gem",
                RequiredLevel = DungeonLevel,
                Value = 15M
            }
        ];

        _stock =
        [
            new Weapon
            {
                Name = "Dungeon Sword",
                RequiredLevel = 5,
                AttackPower = 10,
                DamageType = DamageType.Martial,
                Durability = 10,
                Value = 20M
            },
            new Consumable
            {
                Name = "Dungeon Health Potion",
                ConsumableType = ConsumableType.Health,
                RequiredLevel = 1,
                Power = 10,
                Durability = 1,
                Value = 5M
            }
        ];
    }

    private static Monster CreateMonster(ThreatLevel threat, int id)
    {
        var monster = MonsterDefinitionRules.Create(threat);

        monster.Id = id;
        monster.Name = $"{threat} Monster {id}";
        monster.Description = $"Description for {monster.Name}";
        monster.Level = DungeonLevel;

        monster.ThreatLevel = threat;
        monster.Mythos = Mythos;
        monster.CreatureFamily = Family;
        monster.DamageType = DamageType.Martial;

        return monster;
    }

    private Dungeon Create(
        int level = DungeonLevel,
        DungeonSize size = DungeonSize.Small,
        DungeonBalance balance = DungeonBalance.Balanced,
        ArchetypeType type = ArchetypeType.Martial,
        MythosType? mythos = Mythos,
        CreatureFamily? family = null)
    {
        return _factory.CreateDungeon(
            level, size, balance, _profile, type, mythos, family);
    }

    private void VerifyNoDependencyCalls()
    {
        _map.VerifyNoOtherCalls();
        _monsters.VerifyNoOtherCalls();
        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    private void VerifyNoDungeonGenerationCalls()
    {
        _map.VerifyNoOtherCalls();
        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    private static void AssertValidAssignments(Dungeon dungeon)
    {
        var entrance = dungeon.GetEntrance();

        Assert.AreEqual(0, entrance.Monsters.Count);

        var assignedMonsters = dungeon.Rooms
            .SelectMany(r => r.Monsters)
            .ToList();

        Assert.AreEqual(dungeon.Monsters.Count, assignedMonsters.Count);

        Assert.AreEqual(
            assignedMonsters.Count,
            assignedMonsters.Distinct<Monster>(
                ReferenceEqualityComparer.Instance).Count());

        var expectedMonsters = dungeon.Monsters.ToHashSet<Monster>(
            ReferenceEqualityComparer.Instance);

        Assert.IsTrue(expectedMonsters.SetEquals(assignedMonsters));

        foreach (var monster in dungeon.Monsters)
        {
            Assert.IsNotNull(monster.Room);

            Assert.IsTrue(
                dungeon.Rooms.Any(room => ReferenceEquals(room, monster.Room)));

            Assert.IsTrue(
                monster.Room.Monsters.Any(m => ReferenceEquals(m, monster)));
        }

        Assert.IsTrue(dungeon.Rooms.All(r => r.Monsters.Count <= 3));

        var boss = dungeon.Monsters.OfType<BossMonster>().Single();

        Assert.IsNotNull(boss.Room);
        Assert.AreEqual(1, boss.Room.Monsters.Count);
        Assert.AreSame(boss, boss.Room.Monsters.Single());

        var elites = dungeon.Monsters.OfType<EliteMonster>().ToList();

        var eliteRooms = elites.Select(e => e.Room!).ToList();

        Assert.AreEqual(
            elites.Count,
            eliteRooms.Distinct<Room>(
                ReferenceEqualityComparer.Instance).Count());

        Assert.IsTrue(elites.All(e => !ReferenceEquals(e.Room, boss.Room)));
    }

    private void VerifyLootGeneration(int level = DungeonLevel, ArchetypeType type = ArchetypeType.Martial,
        int eliteCount = 1, int regularCount = 3, int times = 1)
    {
        _items.Verify(i => i.GenerateDungeonLoot(level, type, eliteCount, regularCount), Times.Exactly(times));
    }

    private static List<Item> GetTreasure(Dungeon dungeon)
        => dungeon.Monsters.Where(m => m.Treasure != null).Select(m => m.Treasure!).ToList();

    private static void AssertLootAssignments(Dungeon dungeon, IEnumerable<Item> expected)
    {
        var expectedItems = expected.ToArray();
        var treasure = GetTreasure(dungeon);

        Assert.AreEqual(expectedItems.Length, treasure.Count);
        Assert.AreEqual(treasure.Count, treasure.Distinct<Item>(ReferenceEqualityComparer.Instance).Count());
        Assert.IsTrue(treasure.ToHashSet<Item>(ReferenceEqualityComparer.Instance).SetEquals(expectedItems));

        foreach (var monster in dungeon.Monsters.Where(m => m.Treasure != null))
            Assert.AreSame(monster, monster.Treasure!.Monster);
    }

    #endregion

    #region Constructor validation

    [DataTestMethod]
    [DataRow("mapFactory")]
    [DataRow("monsterFactory")]
    [DataRow("itemFactory")]
    [DataRow("randomProvider")]
    [DataRow("logger")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new DungeonFactory(
                parameter == "mapFactory" ? null! : _map.Object,
                parameter == "monsterFactory" ? null! : _monsters.Object,
                parameter == "itemFactory" ? null! : _items.Object,
                parameter == "randomProvider" ? null! : _random.Object,
                parameter == "logger" ? null! : NullLogger<DungeonFactory>.Instance));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Configuration validation

    [DataTestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    public void CreateDungeon_LevelBelowMinimum_ThrowsBeforeAccessingDependencies(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(level: level));

        Assert.AreEqual("level", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(15)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidSize_ThrowsBeforeAccessingDependencies(int size)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(size: (DungeonSize)size));

        Assert.AreEqual("size", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidBalance_ThrowsBeforeAccessingDependencies(int balance)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(balance: (DungeonBalance)balance));

        Assert.AreEqual("balance", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidMythos_ThrowsBeforeAccessingDependencies(int mythos)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(mythos: (MythosType)mythos));

        Assert.AreEqual("mythos", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidFamily_ThrowsBeforeAccessingDependencies(int family)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(mythos: null, family: (CreatureFamily)family));

        Assert.AreEqual("family", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidArchetype_ThrowsBeforeAccessingDependencies(int archetype)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => Create(type: (ArchetypeType)archetype));

        VerifyNoDependencyCalls();
    }

    [TestMethod]
    public void CreateDungeon_ValidMythosAndInvalidFamily_RejectsConfiguration()
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(mythos: Mythos, family: (CreatureFamily)int.MaxValue));

        Assert.AreEqual("family", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [TestMethod]
    public void CreateDungeon_InvalidMythosAndValidFamily_RejectsConfiguration()
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(mythos: (MythosType)int.MaxValue, family: Family));

        Assert.AreEqual("mythos", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [TestMethod]
    public void CreateDungeon_NoThemeProvided_ThrowsInvalidDungeonConfiguration()
    {
        var exception = Assert.ThrowsException<InvalidDungeonConfigurationException>(() =>
            Create(mythos: null, family: null));

        Assert.AreEqual(
            "Either mythos or creature family must be provided!",
            exception.Message);

        VerifyNoDependencyCalls();
    }

    [TestMethod]
    public void CreateDungeon_NullProfile_ThrowsBeforeAccessingDependencies()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _factory.CreateDungeon(
                DungeonLevel,
                DungeonSize.Small,
                DungeonBalance.Balanced,
                null!,
                ArchetypeType.Hybrid,
                mythos: Mythos));

        Assert.AreEqual("profile", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [DataTestMethod]
    [DataRow(0, 60)]
    [DataRow(-1, 60)]
    [DataRow(20, 0)]
    [DataRow(20, -1)]
    public void CreateDungeon_InvalidProfile_ThrowsBeforeAccessingDependencies(
        int damage, int health)
    {
        var invalidProfile = new MonsterScalingProfile(damage, health);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _factory.CreateDungeon(
                DungeonLevel,
                DungeonSize.Small,
                DungeonBalance.Balanced,
                invalidProfile,
                ArchetypeType.Magical,
                Mythos));

        VerifyNoDependencyCalls();
    }

    #endregion

    #region Dungeon creation and factory orchestration

    [DataTestMethod]
    [DataRow(10, DungeonSize.Small, DungeonBalance.Overrun)]
    [DataRow(15, DungeonSize.Medium, DungeonBalance.Balanced)]
    [DataRow(20, DungeonSize.Medium, DungeonBalance.Overrun)]
    [DataRow(25, DungeonSize.Large, DungeonBalance.Balanced)]
    [DataRow(30, DungeonSize.Large, DungeonBalance.Overrun)]
    [DataRow(35, DungeonSize.Small, DungeonBalance.Balanced)]
    public void CreateDungeon_ValidConfiguration_CallsFactoriesWithExpectedArguments(
        int level, DungeonSize size, DungeonBalance balance)
    {
        // Arrange
        ResetFixtures(size);

        // Act
        var dungeon = Create(level, size, balance);

        // Assert
        Assert.AreEqual(level, dungeon.Level);
        Assert.AreEqual(size, dungeon.Size);
        Assert.AreEqual(balance, dungeon.Balance);

        _map.Verify(m => m.GenerateDungeonMap(size, Mythos, null), Times.Once);

        _monsters.Verify(m => m.GenerateMonstersForDungeon(
            level,
            size,
            balance,
            It.Is<MonsterScalingProfile>(p => ReferenceEquals(p, _profile)),
            Mythos,
            null), Times.Once);

        VerifyLootGeneration(level);
        _items.Verify(i => i.CreateMerchantItems(level), Times.Once);

        _map.VerifyNoOtherCalls();
        _monsters.VerifyNoOtherCalls();
        _items.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeon_ValidConfiguration_SetsDungeonParameters()
    {
        var dungeon = Create(
            level: 10,
            size: DungeonSize.Small,
            balance: DungeonBalance.Overrun,
            mythos: Mythos,
            family: Family);

        Assert.AreEqual(10, dungeon.Level);
        Assert.AreEqual(DungeonSize.Small, dungeon.Size);
        Assert.AreEqual(DungeonBalance.Overrun, dungeon.Balance);

        Assert.AreEqual(Mythos, dungeon.Mythos);
        Assert.AreEqual(Family, dungeon.Family);
    }

    [TestMethod]
    public void CreateDungeon_UsesGeneratedRoomsAndMonsters()
    {
        var dungeon = Create();

        Assert.AreSame(_rooms, dungeon.Rooms);
        Assert.AreSame(_generatedMonsters, dungeon.Monsters);

        CollectionAssert.AreEqual(_rooms, dungeon.Rooms);
        CollectionAssert.AreEqual(_generatedMonsters, dungeon.Monsters);

        Assert.AreSame(_rooms[0], dungeon.GetEntrance());

        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void CreateDungeon_MythosOnly_ForwardsMythosAndNullFamily()
    {
        var dungeon = Create(mythos: Mythos, family: null);

        Assert.AreEqual(Mythos, dungeon.Mythos);
        Assert.IsNull(dungeon.Family);

        _monsters.Verify(m => m.GenerateMonstersForDungeon(
            DungeonLevel,
            DungeonSize.Small,
            DungeonBalance.Balanced,
            _profile,
            Mythos,
            null), Times.Once);

        _monsters.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeon_FamilyOnly_ForwardsFamilyAndNullMythos()
    {
        var dungeon = Create(mythos: null, family: Family);

        Assert.IsNull(dungeon.Mythos);
        Assert.AreEqual(Family, dungeon.Family);

        _monsters.Verify(m => m.GenerateMonstersForDungeon(
            DungeonLevel,
            DungeonSize.Small,
            DungeonBalance.Balanced,
            _profile,
            null,
            Family), Times.Once);

        _monsters.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeon_BothThemesProvided_ForwardsBothToMonsterFactory()
    {
        var dungeon = Create(mythos: Mythos, family: Family);

        Assert.AreEqual(Mythos, dungeon.Mythos);
        Assert.AreEqual(Family, dungeon.Family);

        _monsters.Verify(m => m.GenerateMonstersForDungeon(
            DungeonLevel,
            DungeonSize.Small,
            DungeonBalance.Balanced,
            _profile,
            Mythos,
            Family), Times.Once);

        _monsters.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeon_GeneratesDependenciesInCorrectOrder()
    {
        // Arrange
        var calls = new List<string>();

        _map.Setup(m => m.GenerateDungeonMap(DungeonSize.Small, Mythos, null))
            .Returns(() =>
            {
                calls.Add("map");
                return _rooms;
            });

        _monsters.Setup(m => m.GenerateMonstersForDungeon(
                DungeonLevel,
                DungeonSize.Small,
                DungeonBalance.Balanced,
                _profile,
                Mythos,
                null))
            .Returns(() =>
            {
                calls.Add("monsters");
                return _generatedMonsters;
            });

        _items.Setup(i => i.GenerateDungeonLoot(DungeonLevel, ArchetypeType.Martial, 1, 3))
            .Returns(() =>
            {
                calls.Add("loot");

                // Room assignments precede loot generation.
                Assert.IsTrue(_generatedMonsters.All(m => m.Room != null));
                Assert.IsTrue(_generatedMonsters.All(m => m.Treasure == null));

                return _loot;
            });

        _items.Setup(i => i.CreateMerchantItems(DungeonLevel))
            .Returns(() =>
            {
                calls.Add("merchant");

                // All room assignments must already be completed.
                foreach (var monster in _generatedMonsters)
                {
                    Assert.IsNotNull(monster.Room);
                    Assert.IsTrue(monster.Room.Monsters.Contains(monster));
                }

                // All generated loot must already be assigned.
                var assignedLoot = _generatedMonsters.Where(m => m.Treasure != null).Select(m => m.Treasure!).ToList();
                Assert.AreEqual(_loot.Count, assignedLoot.Count);
                Assert.IsTrue(assignedLoot.ToHashSet<Item>(ReferenceEqualityComparer.Instance).SetEquals(_loot));

                return _stock;
            });

        // Act
        Create();

        // Assert
        CollectionAssert.AreEqual(
            new[] { "map", "monsters", "loot", "merchant" },
            calls);
    }

    [TestMethod]
    public void CreateDungeon_DoesNotGenerateFloorLoot()
    {
        Create();

        _items.Verify(i => i.GenerateLoot(
            It.IsAny<int>(),
            It.IsAny<int>(),
            It.IsAny<bool>()), Times.Never);

        VerifyLootGeneration();
        _items.Verify(i => i.CreateMerchantItems(DungeonLevel), Times.Once);

        _items.VerifyNoOtherCalls();
    }

    #endregion

    #region Dungeon loot generation and assignment

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void CreateDungeon_ForwardsArchetypeAndActualMonsterCountsToItemFactory(ArchetypeType archetype)
    {
        // Add one elite and two regular monsters to the default generated population.
        _generatedMonsters.Add(CreateMonster(ThreatLevel.Elite, 6));
        _generatedMonsters.Add(CreateMonster(ThreatLevel.Low, 7));
        _generatedMonsters.Add(CreateMonster(ThreatLevel.High, 8));

        var dungeon = Create(level: 15, type: archetype);

        Assert.AreEqual(8, dungeon.Monsters.Count);
        VerifyLootGeneration(15, archetype, eliteCount: 2, regularCount: 5);
        _items.Verify(i => i.CreateMerchantItems(15), Times.Once);
        _items.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeon_AssignsGeneratedLootToExpectedMonsterCategories()
    {
        var dungeon = Create();

        var boss = dungeon.Monsters.OfType<BossMonster>().Single();
        var elite = dungeon.Monsters.OfType<EliteMonster>().Single();
        var regulars = dungeon.Monsters.Where(m => m is not BossMonster && m is not EliteMonster).ToList();

        Assert.AreSame(_loot.OfType<Weapon>().Single(), boss.Treasure);
        Assert.AreSame(_loot.OfType<Consumable>().Single(), elite.Treasure);
        Assert.AreSame(_loot.OfType<Valuable>().Single(), regulars.Single(m => m.Treasure != null).Treasure);

        AssertLootAssignments(dungeon, _loot);
        AssertValidAssignments(dungeon);
        VerifyLootGeneration();
    }

    [TestMethod]
    public void CreateDungeon_EmptyLootPool_StillCreatesPlayableDungeon()
    {
        _loot.Clear();

        var dungeon = Create();

        AssertLootAssignments(dungeon, _loot);
        AssertValidAssignments(dungeon);
        CollectionAssert.AreEqual(_stock, dungeon.Merchant.GetMerchantItems().ToList());

        VerifyLootGeneration();
        _items.Verify(i => i.CreateMerchantItems(DungeonLevel), Times.Once);
        _items.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeon_MissingBossReward_StillAssignsOtherLoot()
    {
        _loot.RemoveAll(i => i is Weapon or Armor);

        var dungeon = Create();

        Assert.IsNull(dungeon.Monsters.OfType<BossMonster>().Single().Treasure);
        AssertLootAssignments(dungeon, _loot);
        AssertValidAssignments(dungeon);
        VerifyLootGeneration();
    }

    [TestMethod]
    public void CreateDungeon_TreasureAndMerchantInventory_RemainIndependent()
    {
        var dungeon = Create();
        var stock = dungeon.Merchant.GetMerchantItems().ToList();
        var treasure = GetTreasure(dungeon);

        CollectionAssert.AreEqual(_stock, stock);
        AssertLootAssignments(dungeon, _loot);
        Assert.IsFalse(treasure.ToHashSet<Item>(ReferenceEqualityComparer.Instance).Overlaps(stock));
        Assert.IsTrue(stock.All(i => i.Monster == null));
    }

    [TestMethod]
    public void CreateDungeon_LootGenerationThrows_StopsBeforeMerchantGeneration()
    {
        var expected = new InvalidOperationException("Dungeon loot generation failed.");

        _items.Setup(i => i.GenerateDungeonLoot(DungeonLevel, ArchetypeType.Martial, 1, 3)).Throws(expected);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => Create());

        Assert.AreSame(expected, exception);
        VerifyLootGeneration();
        _items.Verify(i => i.CreateMerchantItems(It.IsAny<int>()), Times.Never());
        _items.VerifyNoOtherCalls();

        Assert.IsTrue(_generatedMonsters.All(m => m.Treasure == null));
    }

    [TestMethod]
    public void CreateDungeon_InvalidGeneratedLoot_StopsBeforeMerchantGeneration()
    {
        // The fixture has one elite; two potions cannot be distributed uniquely.
        _loot.Add(new Consumable
        {
            Name = "Extra Healing Potion",
            ConsumableType = ConsumableType.Health,
            RequiredLevel = DungeonLevel,
            Power = 20
        });

        Assert.ThrowsException<InvalidOperationException>(() => Create());

        VerifyLootGeneration();
        _items.Verify(i => i.CreateMerchantItems(It.IsAny<int>()), Times.Never());
        _items.VerifyNoOtherCalls();
        Assert.IsTrue(_generatedMonsters.All(m => m.Treasure == null));
    }

    #endregion

    #region Monster room assignment

    [TestMethod]
    public void CreateDungeon_AssignsEveryGeneratedMonsterExactlyOnce()
    {
        var dungeon = Create();

        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void CreateDungeon_UsesInjectedRandomProviderForEliteAssignment()
    {
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int _, int max) => max - 1);

        var dungeon = Create();

        var bossRoom = dungeon.Rooms.OfType<BossRoom>().Single();
        var boss = dungeon.Monsters.OfType<BossMonster>().Single();
        var elite = dungeon.Monsters.OfType<EliteMonster>().Single();

        var expectedEliteRoom = dungeon.Rooms
            .Last(r => r is not BossRoom &&
                       !string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase));

        Assert.AreSame(expectedEliteRoom, elite.Room);
        Assert.AreSame(bossRoom, boss.Room);

        _random.Verify(r => r.Next(
            0, (int)DungeonSize.Small - 1), Times.AtLeastOnce());

        AssertValidAssignments(dungeon);
    }

    [TestMethod]
    public void CreateDungeon_Entrance_RemainsEmpty()
    {
        var dungeon = Create();

        Assert.AreEqual(0, dungeon.GetEntrance().Monsters.Count);

        Assert.IsFalse(dungeon.Monsters.Any(monster =>
            ReferenceEquals(monster.Room, dungeon.GetEntrance())));
    }

    [TestMethod]
    public void CreateDungeon_Boss_OccupiesExclusiveRoom()
    {
        var dungeon = Create();

        var boss = dungeon.Monsters.OfType<BossMonster>().Single();

        Assert.IsNotNull(boss.Room);
        Assert.AreEqual(1, boss.Room.Monsters.Count);
        Assert.AreSame(boss, boss.Room.Monsters.Single());
    }

    #endregion

    #region Merchant initialization

    [TestMethod]
    public void CreateDungeon_InitializesMerchantStockAtDungeonLevel()
    {
        var dungeon = Create(level: 15);

        Assert.IsNotNull(dungeon.Merchant);

        CollectionAssert.AreEqual(
            _stock,
            dungeon.Merchant.GetMerchantItems().ToList());

        VerifyLootGeneration(15);
        _items.Verify(i => i.CreateMerchantItems(15), Times.Once);
        _items.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeon_InitializesNewMerchantState()
    {
        var dungeon = Create();

        Assert.IsNotNull(dungeon.Merchant);

        Assert.IsFalse(dungeon.Merchant.HasMetMerchant);
        Assert.IsFalse(dungeon.Merchant.HasReceivedStarterPack);

        Assert.AreEqual(
            25,
            dungeon.Merchant.StockRefreshPrice(DungeonLevel));
    }

    [TestMethod]
    public void CreateDungeon_EmptyMerchantStock_CreatesDungeonSuccessfully()
    {
        _stock.Clear();

        var dungeon = Create();

        Assert.IsNotNull(dungeon);
        Assert.IsNotNull(dungeon.Merchant);

        Assert.AreEqual(0, dungeon.Merchant.GetMerchantItems().Count);

        _items.Verify(i => i.CreateMerchantItems(DungeonLevel), Times.Once);

        AssertValidAssignments(dungeon);
    }

    #endregion

    #region Runtime isolation

    [TestMethod]
    public void CreateDungeon_RepeatedCallsWithFreshContent_CreateIndependentDungeons()
    {
        // Arrange
        var first = Create();

        var originalRooms = first.Rooms.ToList();
        var originalMonsters = first.Monsters.ToList();
        var originalStock = first.Merchant.GetMerchantItems().ToList();
        var originalLoot = GetTreasure(first);

        first.Merchant.HasMetMerchant = true;
        first.Merchant.HasReceivedStarterPack = true;

        // Simulate new content from the underlying factories.
        ResetFixtures();

        // Act
        var second = Create();

        // Assert
        Assert.AreNotSame(first, second);
        Assert.AreNotSame(first.Rooms, second.Rooms);
        Assert.AreNotSame(first.Monsters, second.Monsters);
        Assert.AreNotSame(first.Merchant, second.Merchant);

        Assert.IsFalse(originalRooms.Any(firstRoom =>
            second.Rooms.Any(secondRoom =>
                ReferenceEquals(firstRoom, secondRoom))));

        Assert.IsFalse(originalMonsters.Any(firstMonster =>
            second.Monsters.Any(secondMonster =>
                ReferenceEquals(firstMonster, secondMonster))));

        Assert.IsFalse(originalStock.Any(firstItem =>
            second.Merchant.GetMerchantItems().Any(secondItem =>
                ReferenceEquals(firstItem, secondItem))));

        Assert.IsTrue(originalLoot.Count > 0);
        Assert.IsFalse(originalLoot.ToHashSet<Item>(ReferenceEqualityComparer.Instance).Overlaps(GetTreasure(second)));
        AssertLootAssignments(first, originalLoot);
        AssertLootAssignments(second, _loot);

        Assert.IsTrue(first.Merchant.HasMetMerchant);
        Assert.IsTrue(first.Merchant.HasReceivedStarterPack);

        Assert.IsFalse(second.Merchant.HasMetMerchant);
        Assert.IsFalse(second.Merchant.HasReceivedStarterPack);

        AssertValidAssignments(first);
        AssertValidAssignments(second);

        VerifyLootGeneration(times: 2);
        _items.Verify(
            i => i.CreateMerchantItems(DungeonLevel),
            Times.Exactly(2));
        _items.VerifyNoOtherCalls();
    }

    #endregion

    #region Generation failure handling

    [TestMethod]
    public void CreateDungeon_MapGenerationThrows_StopsPipeline()
    {
        // Arrange
        var expectedException = new InvalidOperationException(
            "Dungeon map generation failed.");

        _map.Setup(m => m.GenerateDungeonMap(DungeonSize.Small, Mythos, null))
            .Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        Assert.AreSame(expectedException, exception);

        _map.Verify(m => m.GenerateDungeonMap(DungeonSize.Small, Mythos, null), Times.Once);
        _map.VerifyNoOtherCalls();

        _monsters.VerifyNoOtherCalls();
        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeon_MonsterGenerationThrows_StopsPipeline()
    {
        // Arrange
        var expectedException = new MonsterGenerationException(
            "Dungeon monster generation failed.");

        _monsters.Setup(m => m.GenerateMonstersForDungeon(
                DungeonLevel,
                DungeonSize.Small,
                DungeonBalance.Balanced,
                _profile,
                Mythos,
                null))
            .Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<MonsterGenerationException>(() =>
            Create());

        // Assert
        Assert.AreSame(expectedException, exception);

        _map.Verify(m => m.GenerateDungeonMap(DungeonSize.Small, Mythos, null), Times.Once);

        _monsters.Verify(m => m.GenerateMonstersForDungeon(
            DungeonLevel,
            DungeonSize.Small,
            DungeonBalance.Balanced,
            _profile,
            Mythos,
            null), Times.Once);

        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();

        Assert.IsTrue(_rooms.All(r => r.Monsters.Count == 0));
    }

    [TestMethod]
    public void CreateDungeon_NoGeneratedMonsters_RejectsAssignmentBeforeMerchantGeneration()
    {
        // Arrange
        _generatedMonsters.Clear();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        _map.Verify(m => m.GenerateDungeonMap(DungeonSize.Small, Mythos, null), Times.Once);

        _monsters.Verify(m => m.GenerateMonstersForDungeon(
            DungeonLevel,
            DungeonSize.Small,
            DungeonBalance.Balanced,
            _profile,
            Mythos,
            null), Times.Once);

        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();

        Assert.IsTrue(_rooms.All(r => r.Monsters.Count == 0));
    }

    [TestMethod]
    public void CreateDungeon_MissingBoss_StopsBeforeMerchantGeneration()
    {
        // Arrange
        _generatedMonsters.RemoveAll(m => m is BossMonster);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "exactly one boss monster");

        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();

        Assert.IsTrue(_rooms.All(r => r.Monsters.Count == 0));
        Assert.IsTrue(_generatedMonsters.All(m => m.Room == null));
    }

    [TestMethod]
    public void CreateDungeon_MissingElite_StopsBeforeMerchantGeneration()
    {
        // Arrange
        _generatedMonsters.RemoveAll(m => m is EliteMonster);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "at least one elite monster");

        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();

        Assert.IsTrue(_rooms.All(r => r.Monsters.Count == 0));
        Assert.IsTrue(_generatedMonsters.All(m => m.Room == null));
    }

    [TestMethod]
    public void CreateDungeon_InsufficientCombatRooms_StopsBeforeMerchantGeneration()
    {
        // Arrange
        _rooms =
        [
            new Room { Id = 1, Name = "Entrance" },
            new BossRoom { Id = 2, Name = "Boss Chamber" }
        ];

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        StringAssert.Contains(
            exception.Message,
            "at least two combat rooms");

        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();

        Assert.IsTrue(_rooms.All(r => r.Monsters.Count == 0));
        Assert.IsTrue(_generatedMonsters.All(m => m.Room == null));
    }

    [TestMethod]
    public void CreateDungeon_MerchantGenerationThrows_PropagatesOriginalException()
    {
        // Arrange
        var expectedException = new InvalidOperationException(
            "Merchant generation failed.");

        _items.Setup(i => i.CreateMerchantItems(DungeonLevel))
            .Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        Assert.AreSame(expectedException, exception);

        VerifyLootGeneration();
        _items.Verify(i => i.CreateMerchantItems(DungeonLevel), Times.Once);
        _items.VerifyNoOtherCalls();

        // Assignment occurs before merchant generation.
        Assert.IsTrue(_generatedMonsters.All(m => m.Room != null));
        var assignedLoot = _generatedMonsters.Where(m => m.Treasure != null).Select(m => m.Treasure!).ToList();
        Assert.IsTrue(assignedLoot.ToHashSet<Item>(ReferenceEqualityComparer.Instance).SetEquals(_loot));
    }

    [TestMethod]
    public void CreateDungeon_FailedGenerationThenRetry_CanCreateDungeon()
    {
        // Arrange
        var boss = _generatedMonsters.OfType<BossMonster>().Single();

        _generatedMonsters.Remove(boss);

        Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        _items.VerifyNoOtherCalls();

        Assert.IsTrue(_rooms.All(r => r.Monsters.Count == 0));

        // Restore the missing monster.
        _generatedMonsters.Add(boss);

        // Act
        var dungeon = Create();

        // Assert
        Assert.IsNotNull(dungeon);

        AssertValidAssignments(dungeon);

        _map.Verify(
            m => m.GenerateDungeonMap(DungeonSize.Small, Mythos, null),
            Times.Exactly(2));

        VerifyLootGeneration();
        _items.Verify(
            i => i.CreateMerchantItems(DungeonLevel),
            Times.Once);
        _items.VerifyNoOtherCalls();
    }

    #endregion

    #region Mythos eligibility

    [DataTestMethod]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    [DataRow(30)]
    [DataRow(int.MaxValue)]
    public void GetEligibleDungeonMythos_ValidLevel_ReturnsMonsterFactoryResults(int level)
    {
        // Arrange
        var expected = new List<MythosType>
        {
            MythosType.Primordial,
            MythosType.Sunborn,
            MythosType.Olympian
        };

        _monsters.Setup(m => m.GetEligibleDungeonMythos(level))
            .Returns(expected);

        // Act
        var result = _factory.GetEligibleDungeonMythos(level);

        // Assert
        Assert.IsNotNull(result);

        CollectionAssert.AreEqual(expected, result);

        _monsters.Verify(m => m.GetEligibleDungeonMythos(level), Times.Once);
        _monsters.VerifyNoOtherCalls();

        VerifyNoDungeonGenerationCalls();
    }

    [DataTestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    public void GetEligibleDungeonMythos_LevelBelowMinimum_ThrowsBeforeAccessingDependencies(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _factory.GetEligibleDungeonMythos(level));

        Assert.AreEqual("level", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [TestMethod]
    public void GetEligibleDungeonMythos_NoEligibleThemes_ReturnsEmptyCollection()
    {
        _monsters.Setup(m => m.GetEligibleDungeonMythos(DungeonLevel))
            .Returns([]);

        var result = _factory.GetEligibleDungeonMythos(DungeonLevel);

        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);

        _monsters.Verify(
            m => m.GetEligibleDungeonMythos(DungeonLevel),
            Times.Once);

        _monsters.VerifyNoOtherCalls();

        VerifyNoDungeonGenerationCalls();
    }

    [TestMethod]
    public void GetEligibleDungeonMythos_MonsterFactoryThrows_PropagatesOriginalException()
    {
        var expectedException = new InvalidOperationException(
            "Mythos eligibility lookup failed.");

        _monsters.Setup(m => m.GetEligibleDungeonMythos(DungeonLevel))
            .Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _factory.GetEligibleDungeonMythos(DungeonLevel));

        Assert.AreSame(expectedException, exception);

        _monsters.Verify(
            m => m.GetEligibleDungeonMythos(DungeonLevel),
            Times.Once);

        _monsters.VerifyNoOtherCalls();

        VerifyNoDungeonGenerationCalls();
    }

    #endregion

    #region Creature family eligibility

    [DataTestMethod]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    [DataRow(30)]
    [DataRow(int.MaxValue)]
    public void GetEligibleDungeonFamilies_ValidLevel_ReturnsMonsterFactoryResults(int level)
    {
        // Arrange
        var alternativeFamily = Enum.GetValues<CreatureFamily>()
            .First(family => family != Family);

        var expected = new List<CreatureFamily>
        {
            Family,
            alternativeFamily
        };

        _monsters.Setup(m => m.GetEligibleDungeonFamilies(level))
            .Returns(expected);

        // Act
        var result = _factory.GetEligibleDungeonFamilies(level);

        // Assert
        Assert.IsNotNull(result);

        CollectionAssert.AreEqual(expected, result);

        _monsters.Verify(m => m.GetEligibleDungeonFamilies(level), Times.Once);
        _monsters.VerifyNoOtherCalls();

        VerifyNoDungeonGenerationCalls();
    }

    [DataTestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    public void GetEligibleDungeonFamilies_LevelBelowMinimum_ThrowsBeforeAccessingDependencies(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _factory.GetEligibleDungeonFamilies(level));

        Assert.AreEqual("level", exception.ParamName);

        VerifyNoDependencyCalls();
    }

    [TestMethod]
    public void GetEligibleDungeonFamilies_NoEligibleThemes_ReturnsEmptyCollection()
    {
        _monsters.Setup(m => m.GetEligibleDungeonFamilies(DungeonLevel))
            .Returns([]);

        var result = _factory.GetEligibleDungeonFamilies(DungeonLevel);

        Assert.IsNotNull(result);
        Assert.AreEqual(0, result.Count);

        _monsters.Verify(
            m => m.GetEligibleDungeonFamilies(DungeonLevel),
            Times.Once);

        _monsters.VerifyNoOtherCalls();

        VerifyNoDungeonGenerationCalls();
    }

    [TestMethod]
    public void GetEligibleDungeonFamilies_MonsterFactoryThrows_PropagatesOriginalException()
    {
        var expectedException = new InvalidOperationException(
            "Creature family eligibility lookup failed.");

        _monsters.Setup(m => m.GetEligibleDungeonFamilies(DungeonLevel))
            .Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _factory.GetEligibleDungeonFamilies(DungeonLevel));

        Assert.AreSame(expectedException, exception);

        _monsters.Verify(
            m => m.GetEligibleDungeonFamilies(DungeonLevel),
            Times.Once);

        _monsters.VerifyNoOtherCalls();

        VerifyNoDungeonGenerationCalls();
    }

    #endregion

    #region Eligibility query isolation

    [TestMethod]
    public void DungeonEligibilityQueries_ForwardRequestedLevelsIndependently()
    {
        // Arrange
        _monsters.Setup(m => m.GetEligibleDungeonMythos(5))
            .Returns([MythosType.Primordial]);

        _monsters.Setup(m => m.GetEligibleDungeonFamilies(10))
            .Returns([Family]);

        // Act
        var eligibleMythos = _factory.GetEligibleDungeonMythos(5);
        var eligibleFamilies = _factory.GetEligibleDungeonFamilies(10);

        // Assert
        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            eligibleMythos);

        CollectionAssert.AreEqual(
            new[] { Family },
            eligibleFamilies);

        _monsters.Verify(m => m.GetEligibleDungeonMythos(5), Times.Once);
        _monsters.Verify(m => m.GetEligibleDungeonFamilies(10), Times.Once);

        _monsters.VerifyNoOtherCalls();

        VerifyNoDungeonGenerationCalls();
    }

    [TestMethod]
    public void GetEligibleDungeonMythos_RepeatedQueries_UsesCurrentResults()
    {
        _monsters.SetupSequence(m => m.GetEligibleDungeonMythos(DungeonLevel))
            .Returns([MythosType.Primordial])
            .Returns([MythosType.Primordial, MythosType.Sunborn]);

        var first = _factory.GetEligibleDungeonMythos(DungeonLevel);
        var second = _factory.GetEligibleDungeonMythos(DungeonLevel);

        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            first);

        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial, MythosType.Sunborn },
            second);

        _monsters.Verify(
            m => m.GetEligibleDungeonMythos(DungeonLevel),
            Times.Exactly(2));

        _monsters.VerifyNoOtherCalls();

        VerifyNoDungeonGenerationCalls();
    }

    [TestMethod]
    public void GetEligibleDungeonFamilies_RepeatedQueries_UsesCurrentResults()
    {
        var alternativeFamily = Enum.GetValues<CreatureFamily>()
            .First(family => family != Family);

        _monsters.SetupSequence(m => m.GetEligibleDungeonFamilies(DungeonLevel))
            .Returns([Family])
            .Returns([Family, alternativeFamily]);

        var first = _factory.GetEligibleDungeonFamilies(DungeonLevel);
        var second = _factory.GetEligibleDungeonFamilies(DungeonLevel);

        CollectionAssert.AreEqual(
            new[] { Family },
            first);

        CollectionAssert.AreEqual(
            new[] { Family, alternativeFamily },
            second);

        _monsters.Verify(
            m => m.GetEligibleDungeonFamilies(DungeonLevel),
            Times.Exactly(2));

        _monsters.VerifyNoOtherCalls();

        VerifyNoDungeonGenerationCalls();
    }

    #endregion
    
    [TestMethod]
    [DataRow(MythosType.Primordial, null)]
    [DataRow(null, CreatureFamily.Beast)]
    [DataRow(MythosType.Primordial, CreatureFamily.Beast)]
    public void CreateDungeon_ValidTheme_ForwardsThemeToMapAndMonsterFactories(
        MythosType? mythos, CreatureFamily? family)
    {
        var dungeon = Create(mythos: mythos, family: family);

        Assert.AreEqual(mythos, dungeon.Mythos);
        Assert.AreEqual(family, dungeon.Family);

        _map.Verify(m => m.GenerateDungeonMap(
            DungeonSize.Small, mythos, family), Times.Once);

        _monsters.Verify(m => m.GenerateMonstersForDungeon(
            DungeonLevel,
            DungeonSize.Small,
            DungeonBalance.Balanced,
            _profile,
            mythos,
            family), Times.Once);

        _map.VerifyNoOtherCalls();
        _monsters.VerifyNoOtherCalls();
    }
}