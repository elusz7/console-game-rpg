using ConsoleGame.Exceptions;
using ConsoleGame.Factories;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Rules;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.LoggingTests;

[TestClass]
public class DungeonFactoryLoggingTests
{
    private Mock<IMapFactory> _map = null!;
    private Mock<IMonsterFactory> _monsters = null!;
    private Mock<IItemFactory> _items = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<ILogger<DungeonFactory>> _logger = null!;

    private DungeonFactory _factory = null!;

    private List<Room> _rooms = null!;
    private List<Monster> _generatedMonsters = null!;
    private List<Item> _stock = null!;
    private List<Item> _loot = null!;

    private readonly MonsterScalingProfile _profile = new(20M, 60);

    private const int DungeonLevel = 10;
    private const MythosType Mythos = MythosType.Primordial;
    private const CreatureFamily Family = CreatureFamily.Beast;

    // Exact structured logging templates.
    private const string GenerationRequested =
        "Generating dungeon at level {DungeonLevel}. Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}";

    private const string MapGenerated =
        "Generated {RoomCount} rooms for dungeon at level {DungeonLevel}. Requested dungeon size: {DungeonSize}";

    private const string MonstersGenerated =
        "Generated {MonsterCount} monsters for dungeon at level {DungeonLevel}.";

    private const string AssignmentCompleted =
        "Completed monster room assignment for dungeon at level {DungeonLevel}.";

    private const string LootAssigned =
        "Assigned {LootCount} loot items to dungeon monsters. Dungeon level: {DungeonLevel}, Elites: {EliteCount}, Regular monsters: {RegularMonsterCount}";

    private const string MerchantGenerated =
        "Generated {MerchantItemCount} merchant items for dungeon at level {DungeonLevel}.";

    private const string DungeonCreated =
        "Created dungeon at level {DungeonLevel} with {RoomCount} rooms and {MonsterCount} monsters. " +
        "Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}";

    [TestInitialize]
    public void Setup()
    {
        _map = new Mock<IMapFactory>();
        _monsters = new Mock<IMonsterFactory>();
        _items = new Mock<IItemFactory>();
        _random = new Mock<IRandomProvider>();
        _logger = new Mock<ILogger<DungeonFactory>>();

        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>()))
            .Returns(true);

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
            _logger.Object);
    }

    #region Test Fixtures

    private void ResetFixtures(DungeonSize size = DungeonSize.Small)
    {
        _rooms =
        [
            new Room { Id = 1, Name = "Entrance" },
            .. Enumerable.Range(2, (int)size - 1)
                .Select(id => new Room
                {
                    Id = id,
                    Name = $"Dungeon Room {id}"
                }),
            new BossRoom
            {
                Id = (int)size + 1,
                Name = "Boss Chamber",
                Description = "A chamber containing a powerful creature."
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

    #endregion

    #region Logging verification helpers

    private sealed record LogEntry(
        LogLevel Level,
        string Template,
        Dictionary<string, object?> Properties,
        Exception? Exception);

    private List<LogEntry> Logs()
    {
        return _logger.Invocations
            .Where(invocation => invocation.Method.Name == nameof(ILogger.Log))
            .Select(invocation =>
            {
                var state = (IEnumerable<KeyValuePair<string, object?>>)
                    invocation.Arguments[2];

                var properties = state.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value);

                return new LogEntry(
                    (LogLevel)invocation.Arguments[0],
                    properties["{OriginalFormat}"]?.ToString() ?? string.Empty,
                    properties,
                    invocation.Arguments[3] as Exception);
            })
            .ToList();
    }

    private LogEntry Find(string template)
    {
        var matches = Logs()
            .Where(log => log.Template == template)
            .ToList();

        Assert.AreEqual(
            1,
            matches.Count,
            $"Expected exactly one log matching template: {template}");

        return matches.Single();
    }

    private void Check(
        string template,
        LogLevel level,
        params (string Key, object? Value)[] properties)
    {
        var log = Find(template);

        Assert.AreEqual(
            level,
            log.Level,
            $"Unexpected log level for template: {template}");

        foreach (var (key, expected) in properties)
        {
            Assert.IsTrue(
                log.Properties.TryGetValue(key, out var actual),
                $"Missing structured property '{key}' for template: {template}");

            Assert.AreEqual(
                expected,
                actual,
                $"Unexpected value for structured property '{key}'.");
        }

        Assert.IsNull(
            log.Exception,
            $"Unexpected attached exception for template: {template}");
    }

    private void Absent(string template)
    {
        Assert.IsFalse(
            Logs().Any(log => log.Template == template),
            $"Unexpected log matching template: {template}");
    }

    private void Order(params string[] expectedTemplates)
    {
        CollectionAssert.AreEqual(
            expectedTemplates,
            Logs().Select(log => log.Template).ToArray());
    }

    private void VerifyNoLogs()
    {
        Assert.AreEqual(
            0,
            Logs().Count,
            "No structured logs should have been emitted.");
    }

    private void VerifyNoCompletionLog()
    {
        Absent(DungeonCreated);

        Assert.IsFalse(
            Logs().Any(log => log.Level == LogLevel.Information),
            "Failed dungeon generation must not report successful completion.");
    }

    #endregion

    #region Generation request logging

    [TestMethod]
    public void CreateDungeon_ValidConfiguration_LogsGenerationRequest()
    {
        Create();

        Check(
            GenerationRequested,
            LogLevel.Debug,
            ("DungeonLevel", DungeonLevel),
            ("DungeonSize", DungeonSize.Small),
            ("DungeonBalance", DungeonBalance.Balanced),
            ("Mythos", Mythos),
            ("CreatureFamily", null));
    }

    [TestMethod]
    public void CreateDungeon_MythosOnly_LogsMythosAndNullFamily()
    {
        Create(mythos: Mythos, family: null);

        Check(
            GenerationRequested,
            LogLevel.Debug,
            ("Mythos", Mythos),
            ("CreatureFamily", null));
    }

    [TestMethod]
    public void CreateDungeon_FamilyOnly_LogsFamilyAndNullMythos()
    {
        Create(mythos: null, family: Family);

        Check(
            GenerationRequested,
            LogLevel.Debug,
            ("Mythos", null),
            ("CreatureFamily", Family));

        Check(
            DungeonCreated,
            LogLevel.Information,
            ("Mythos", null),
            ("CreatureFamily", Family));
    }

    [TestMethod]
    public void CreateDungeon_BothThemesProvided_LogsBothThemes()
    {
        Create(mythos: Mythos, family: Family);

        Check(
            GenerationRequested,
            LogLevel.Debug,
            ("Mythos", Mythos),
            ("CreatureFamily", Family));

        Check(
            DungeonCreated,
            LogLevel.Information,
            ("Mythos", Mythos),
            ("CreatureFamily", Family));
    }

    [DataTestMethod]
    [DataRow(10, DungeonSize.Small, DungeonBalance.Overrun)]
    [DataRow(15, DungeonSize.Medium, DungeonBalance.Balanced)]
    [DataRow(20, DungeonSize.Medium, DungeonBalance.Overrun)]
    [DataRow(25, DungeonSize.Large, DungeonBalance.Balanced)]
    [DataRow(30, DungeonSize.Large, DungeonBalance.Overrun)]
    [DataRow(35, DungeonSize.Small, DungeonBalance.Balanced)]
    public void CreateDungeon_DifferentConfigurations_LogActualRequestedParameters(
        int level, DungeonSize size, DungeonBalance balance)
    {
        // Arrange
        ResetFixtures(size);

        // Act
        Create(level, size, balance);

        // Assert
        Check(
            GenerationRequested,
            LogLevel.Debug,
            ("DungeonLevel", level),
            ("DungeonSize", size),
            ("DungeonBalance", balance),
            ("Mythos", Mythos),
            ("CreatureFamily", null));

        Check(
            DungeonCreated,
            LogLevel.Information,
            ("DungeonLevel", level),
            ("DungeonSize", size),
            ("DungeonBalance", balance),
            ("Mythos", Mythos),
            ("CreatureFamily", null));
    }

    #endregion

    #region Map generation logging

    [DataTestMethod]
    [DataRow(DungeonSize.Small, 11)]
    [DataRow(DungeonSize.Medium, 21)]
    [DataRow(DungeonSize.Large, 31)]
    public void CreateDungeon_MapGenerated_LogsActualRoomCount(
        DungeonSize size, int expectedRoomCount)
    {
        // Arrange
        ResetFixtures(size);

        // Act
        Create(size: size);

        // Assert
        Check(
            MapGenerated,
            LogLevel.Debug,
            ("RoomCount", expectedRoomCount),
            ("DungeonLevel", DungeonLevel),
            ("DungeonSize", size));
    }

    #endregion

    #region Monster generation logging

    [TestMethod]
    public void CreateDungeon_MonstersGenerated_LogsActualMonsterCount()
    {
        // Arrange
        _generatedMonsters.Add(
            CreateMonster(ThreatLevel.Low, 6));

        _generatedMonsters.Add(
            CreateMonster(ThreatLevel.High, 7));

        // Act
        Create();

        // Assert
        Check(
            MonstersGenerated,
            LogLevel.Debug,
            ("MonsterCount", 7),
            ("DungeonLevel", DungeonLevel));
    }

    #endregion

    #region Dungeon loot assignment logging

    [TestMethod]
    public void CreateDungeon_LootAssigned_LogsActualLootAndPopulationCounts()
    {
        var dungeon = Create();

        var assignedCount = dungeon.Monsters.Count(m => m.Treasure != null);
        Assert.AreEqual(_loot.Count, assignedCount);

        Check(
            LootAssigned,
            LogLevel.Debug,
            ("LootCount", assignedCount),
            ("DungeonLevel", dungeon.Level),
            ("EliteCount", 1),
            ("RegularMonsterCount", 3));
    }

    [TestMethod]
    public void CreateDungeon_LargerMonsterPopulation_LogsActualEliteAndRegularCounts()
    {
        _generatedMonsters.Add(CreateMonster(ThreatLevel.Elite, 6));
        _generatedMonsters.Add(CreateMonster(ThreatLevel.Low, 7));
        _generatedMonsters.Add(CreateMonster(ThreatLevel.High, 8));

        var dungeon = Create(level: 15, type: ArchetypeType.Magical);

        Check(
            LootAssigned,
            LogLevel.Debug,
            ("LootCount", dungeon.Monsters.Count(m => m.Treasure != null)),
            ("DungeonLevel", 15),
            ("EliteCount", 2),
            ("RegularMonsterCount", 5));

        // The boss is not included in either population count.
        Assert.AreEqual(8, dungeon.Monsters.Count);
    }

    [TestMethod]
    public void CreateDungeon_EmptyLootPool_LogsZeroAndStillReportsCompletion()
    {
        _loot.Clear();

        var dungeon = Create();

        Assert.IsTrue(dungeon.Monsters.All(m => m.Treasure == null));

        Check(
            LootAssigned,
            LogLevel.Debug,
            ("LootCount", 0),
            ("DungeonLevel", DungeonLevel),
            ("EliteCount", 1),
            ("RegularMonsterCount", 3));

        Check(DungeonCreated, LogLevel.Information, ("DungeonLevel", DungeonLevel));
        Order(GenerationRequested, MapGenerated, MonstersGenerated, AssignmentCompleted,
            LootAssigned, MerchantGenerated, DungeonCreated);
    }

    [DataTestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Consumable)]
    [DataRow(ItemType.Valuable)]
    public void CreateDungeon_PartialLootPool_LogsOnlyAssignedItems(ItemType missingType)
    {
        _loot.RemoveAll(i => missingType switch
        {
            ItemType.Weapon => i is Weapon,
            ItemType.Consumable => i is Consumable,
            ItemType.Valuable => i is Valuable,
            _ => false
        });

        var dungeon = Create();

        Assert.AreEqual(2, dungeon.Monsters.Count(m => m.Treasure != null));

        Check(
            LootAssigned,
            LogLevel.Debug,
            ("LootCount", 2),
            ("DungeonLevel", DungeonLevel),
            ("EliteCount", 1),
            ("RegularMonsterCount", 3));

        Check(DungeonCreated, LogLevel.Information);
    }

    #endregion

    #region Merchant generation logging

    [TestMethod]
    public void CreateDungeon_MerchantStockGenerated_LogsActualItemCount()
    {
        var dungeon = Create();

        Check(
            MerchantGenerated,
            LogLevel.Debug,
            ("MerchantItemCount", dungeon.Merchant.GetMerchantItems().Count),
            ("DungeonLevel", DungeonLevel));

        Assert.AreEqual(2, dungeon.Merchant.GetMerchantItems().Count);
    }

    [TestMethod]
    public void CreateDungeon_EmptyMerchantStock_LogsZeroItems()
    {
        // Arrange
        _stock.Clear();

        // Act
        var dungeon = Create();

        // Assert
        Assert.AreEqual(0, dungeon.Merchant.GetMerchantItems().Count);

        Check(
            MerchantGenerated,
            LogLevel.Debug,
            ("MerchantItemCount", 0),
            ("DungeonLevel", DungeonLevel));

        Find(DungeonCreated);
    }

    #endregion

    #region Successful completion logging

    [TestMethod]
    public void CreateDungeon_SuccessfulGeneration_LogsCompletionWithActualDungeonState()
    {
        // Arrange
        ResetFixtures(DungeonSize.Medium);

        // Act
        var dungeon = Create(
            level: 15,
            size: DungeonSize.Medium,
            balance: DungeonBalance.Overrun,
            mythos: Mythos,
            family: Family);

        // Assert
        Check(
            DungeonCreated,
            LogLevel.Information,
            ("DungeonLevel", dungeon.Level),
            ("RoomCount", dungeon.Rooms.Count),
            ("MonsterCount", dungeon.Monsters.Count),
            ("DungeonSize", dungeon.Size),
            ("DungeonBalance", dungeon.Balance),
            ("Mythos", dungeon.Mythos),
            ("CreatureFamily", dungeon.Family));
    }

    [TestMethod]
    public void CreateDungeon_SuccessfulGeneration_LogsAllStagesInExpectedOrder()
    {
        Create();

        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated,
            AssignmentCompleted,
            LootAssigned,
            MerchantGenerated,
            DungeonCreated);
    }

    [TestMethod]
    public void CreateDungeon_SuccessfulGeneration_ProducesExpectedLogLevels()
    {
        Create();

        var logs = Logs();

        Assert.AreEqual(7, logs.Count);

        Assert.AreEqual(
            6,
            logs.Count(log => log.Level == LogLevel.Debug));

        Assert.AreEqual(
            1,
            logs.Count(log => log.Level == LogLevel.Information));

        Assert.IsFalse(logs.Any(log => log.Level >= LogLevel.Warning));
    }

    [TestMethod]
    public void CreateDungeon_LogsMilestonesAtCorrectPipelineBoundaries()
    {
        // Arrange
        _map.Setup(m => m.GenerateDungeonMap(
                DungeonSize.Small,
                It.IsAny<MythosType?>(),
                It.IsAny<CreatureFamily?>()))
            .Returns(() =>
            {
                // The initial request must be logged before map generation.
                Order(GenerationRequested);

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
                // Map completion must be logged before monster generation.
                Order(
                    GenerationRequested,
                    MapGenerated);

                return _generatedMonsters;
            });

        _items.Setup(i => i.GenerateDungeonLoot(DungeonLevel, ArchetypeType.Martial, 1, 3))
            .Returns(() =>
            {
                // Room assignment must be complete before loot generation.
                Order(
                    GenerationRequested,
                    MapGenerated,
                    MonstersGenerated,
                    AssignmentCompleted);

                Assert.IsTrue(_generatedMonsters.All(m => m.Room != null));
                Assert.IsTrue(_generatedMonsters.All(m => m.Treasure == null));
                Absent(LootAssigned);
                Absent(MerchantGenerated);
                Absent(DungeonCreated);

                return _loot;
            });

        _items.Setup(i => i.CreateMerchantItems(DungeonLevel))
            .Returns(() =>
            {
                // Monster and loot assignment must be complete before merchant generation.
                Order(
                    GenerationRequested,
                    MapGenerated,
                    MonstersGenerated,
                    AssignmentCompleted,
                    LootAssigned);

                Assert.IsTrue(_generatedMonsters.All(m => m.Room != null));
                var assignedLoot = _generatedMonsters.Where(m => m.Treasure != null).Select(m => m.Treasure!).ToList();
                Assert.AreEqual(_loot.Count, assignedLoot.Count);
                Assert.IsTrue(assignedLoot.ToHashSet<Item>(ReferenceEqualityComparer.Instance).SetEquals(_loot));

                Absent(MerchantGenerated);
                Absent(DungeonCreated);

                return _stock;
            });

        // Act
        Create();

        // Assert
        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated,
            AssignmentCompleted,
            LootAssigned,
            MerchantGenerated,
            DungeonCreated);
    }

    [TestMethod]
    public void CreateDungeon_RepeatedSuccessfulGeneration_LogsEachDungeonIndependently()
    {
        // Arrange
        Create(level: 10);

        ResetFixtures(DungeonSize.Large);
        _loot.RemoveAll(i => i is Valuable);
        _generatedMonsters.Add(CreateMonster(ThreatLevel.Elite, 6));
        _generatedMonsters.Add(CreateMonster(ThreatLevel.Low, 7));

        // Act
        Create(
            level: 15,
            size: DungeonSize.Large,
            balance: DungeonBalance.Overrun);

        // Assert
        var logs = Logs();

        Assert.AreEqual(14, logs.Count);

        var lootLogs = logs.Where(log => log.Template == LootAssigned).ToList();

        Assert.AreEqual(2, lootLogs.Count);
        Assert.AreEqual(10, lootLogs[0].Properties["DungeonLevel"]);
        Assert.AreEqual(3, lootLogs[0].Properties["LootCount"]);
        Assert.AreEqual(1, lootLogs[0].Properties["EliteCount"]);
        Assert.AreEqual(3, lootLogs[0].Properties["RegularMonsterCount"]);

        Assert.AreEqual(15, lootLogs[1].Properties["DungeonLevel"]);
        Assert.AreEqual(2, lootLogs[1].Properties["LootCount"]);
        Assert.AreEqual(2, lootLogs[1].Properties["EliteCount"]);
        Assert.AreEqual(4, lootLogs[1].Properties["RegularMonsterCount"]);

        Assert.AreEqual(LogLevel.Debug, lootLogs[0].Level);
        Assert.AreEqual(LogLevel.Debug, lootLogs[1].Level);

        var completionLogs = logs
            .Where(log => log.Template == DungeonCreated)
            .ToList();

        Assert.AreEqual(2, completionLogs.Count);

        Assert.AreEqual(10, completionLogs[0].Properties["DungeonLevel"]);
        Assert.AreEqual(11, completionLogs[0].Properties["RoomCount"]);
        Assert.AreEqual(DungeonSize.Small, completionLogs[0].Properties["DungeonSize"]);
        Assert.AreEqual(DungeonBalance.Balanced, completionLogs[0].Properties["DungeonBalance"]);

        Assert.AreEqual(15, completionLogs[1].Properties["DungeonLevel"]);
        Assert.AreEqual(31, completionLogs[1].Properties["RoomCount"]);
        Assert.AreEqual(DungeonSize.Large, completionLogs[1].Properties["DungeonSize"]);
        Assert.AreEqual(DungeonBalance.Overrun, completionLogs[1].Properties["DungeonBalance"]);
    }

    #endregion

    #region Configuration validation logging

    [DataTestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    public void CreateDungeon_InvalidLevel_DoesNotLogGenerationRequest(int level)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(level: level));

        VerifyNoLogs();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(15)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidSize_DoesNotLogGenerationRequest(int size)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(size: (DungeonSize)size));

        VerifyNoLogs();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidBalance_DoesNotLogGenerationRequest(int balance)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(balance: (DungeonBalance)balance));

        VerifyNoLogs();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidArchetype_DoesNotLogGenerationRequest(int archetype)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(type: (ArchetypeType)archetype));

        Assert.AreEqual("archetypeType", exception.ParamName);
        VerifyNoLogs();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidMythos_DoesNotLogGenerationRequest(int mythos)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(mythos: (MythosType)mythos));

        VerifyNoLogs();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void CreateDungeon_InvalidFamily_DoesNotLogGenerationRequest(int family)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            Create(mythos: null, family: (CreatureFamily)family));

        VerifyNoLogs();
    }

    [TestMethod]
    public void CreateDungeon_NoThemeProvided_DoesNotLogGenerationRequest()
    {
        Assert.ThrowsException<InvalidDungeonConfigurationException>(() =>
            Create(mythos: null, family: null));

        VerifyNoLogs();
    }

    [TestMethod]
    public void CreateDungeon_NullProfile_DoesNotLogGenerationRequest()
    {
        Assert.ThrowsException<ArgumentNullException>(() =>
            _factory.CreateDungeon(
                DungeonLevel,
                DungeonSize.Small,
                DungeonBalance.Balanced,
                null!,
                ArchetypeType.Hybrid,
                Mythos));

        VerifyNoLogs();
    }

    [DataTestMethod]
    [DataRow(0, 60)]
    [DataRow(-1, 60)]
    [DataRow(20, 0)]
    [DataRow(20, -1)]
    public void CreateDungeon_InvalidProfile_DoesNotLogGenerationRequest(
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

        VerifyNoLogs();
    }

    #endregion

    #region Generation failure logging

    [TestMethod]
    public void CreateDungeon_MapGenerationFails_DoesNotLogSubsequentMilestones()
    {
        // Arrange
        var expectedException = new InvalidOperationException(
            "Dungeon map generation failed.");

        _map.Setup(m => m.GenerateDungeonMap(
                DungeonSize.Small,
                It.IsAny<MythosType?>(),
                It.IsAny<CreatureFamily?>()))
            .Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        Assert.AreSame(expectedException, exception);

        Order(GenerationRequested);

        Absent(MapGenerated);
        Absent(MonstersGenerated);
        Absent(AssignmentCompleted);
        Absent(LootAssigned);
        Absent(MerchantGenerated);

        VerifyNoCompletionLog();
    }

    [TestMethod]
    public void CreateDungeon_MonsterGenerationFails_DoesNotLogSubsequentMilestones()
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

        Order(
            GenerationRequested,
            MapGenerated);

        Absent(MonstersGenerated);
        Absent(AssignmentCompleted);
        Absent(LootAssigned);
        Absent(MerchantGenerated);

        VerifyNoCompletionLog();
    }

    [TestMethod]
    public void CreateDungeon_NoMonstersGenerated_LogsZeroBeforeAssignmentFailure()
    {
        // Arrange
        _generatedMonsters.Clear();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        Check(
            MonstersGenerated,
            LogLevel.Debug,
            ("MonsterCount", 0),
            ("DungeonLevel", DungeonLevel));

        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated);

        Absent(AssignmentCompleted);
        Absent(LootAssigned);
        Absent(MerchantGenerated);

        VerifyNoCompletionLog();
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Boss)]
    [DataRow(ThreatLevel.Elite)]
    public void CreateDungeon_MissingRequiredMonster_DoesNotLogAssignmentCompletion(
        ThreatLevel missingThreat)
    {
        // Arrange
        _generatedMonsters.RemoveAll(m => m.ThreatLevel == missingThreat);

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        Check(
            MonstersGenerated,
            LogLevel.Debug,
            ("MonsterCount", 4),
            ("DungeonLevel", DungeonLevel));

        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated);

        Absent(AssignmentCompleted);
        Absent(LootAssigned);
        Absent(MerchantGenerated);

        VerifyNoCompletionLog();
    }

    [TestMethod]
    public void CreateDungeon_InsufficientCombatRooms_DoesNotLogAssignmentCompletion()
    {
        // Arrange
        _rooms =
        [
            new Room { Id = 1, Name = "Entrance" },
            new BossRoom { Id = 2, Name = "Boss Chamber" }
        ];

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        // Assert
        Check(
            MapGenerated,
            LogLevel.Debug,
            ("RoomCount", 2),
            ("DungeonLevel", DungeonLevel),
            ("DungeonSize", DungeonSize.Small));

        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated);

        Absent(AssignmentCompleted);
        Absent(LootAssigned);
        Absent(MerchantGenerated);

        VerifyNoCompletionLog();
    }

    [TestMethod]
    public void CreateDungeon_LootGenerationFails_DoesNotLogLootOrSubsequentMilestones()
    {
        var expectedException = new InvalidOperationException("Dungeon loot generation failed.");

        _items.Setup(i => i.GenerateDungeonLoot(DungeonLevel, ArchetypeType.Martial, 1, 3))
            .Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => Create());

        Assert.AreSame(expectedException, exception);

        Order(GenerationRequested, MapGenerated, MonstersGenerated, AssignmentCompleted);

        Absent(LootAssigned);
        Absent(MerchantGenerated);
        VerifyNoCompletionLog();
    }

    [TestMethod]
    public void CreateDungeon_LootAssignmentFails_DoesNotLogLootOrSubsequentMilestones()
    {
        // Two equipment rewards cannot be assigned to a single boss.
        _loot.Add(new Armor
        {
            Name = "Unexpected Extra Boss Reward",
            RequiredLevel = DungeonLevel + 1,
            ArmorType = ArmorType.Chest,
            DefensePower = 20,
            Durability = 10,
            Value = 40M
        });

        Assert.ThrowsException<InvalidOperationException>(() => Create());

        Order(GenerationRequested, MapGenerated, MonstersGenerated, AssignmentCompleted);

        Absent(LootAssigned);
        Absent(MerchantGenerated);
        VerifyNoCompletionLog();
    }

    [TestMethod]
    public void CreateDungeon_MerchantGenerationFails_DoesNotLogMerchantOrDungeonCompletion()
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

        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated,
            AssignmentCompleted,
            LootAssigned);

        Check(LootAssigned, LogLevel.Debug, ("LootCount", _loot.Count), ("DungeonLevel", DungeonLevel),
            ("EliteCount", 1), ("RegularMonsterCount", 3));

        Absent(MerchantGenerated);

        VerifyNoCompletionLog();
    }

    [TestMethod]
    public void CreateDungeon_FailedGenerationThenSuccessfulRetry_LogsOnlyOneCompletion()
    {
        // Arrange
        var boss = _generatedMonsters.OfType<BossMonster>().Single();

        _generatedMonsters.Remove(boss);

        // First generation attempt fails.
        Assert.ThrowsException<InvalidOperationException>(() =>
            Create());

        Absent(LootAssigned);
        Absent(DungeonCreated);

        // Resolve the underlying issue.
        _generatedMonsters.Add(boss);

        // Act
        var dungeon = Create();

        // Assert
        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated,

            GenerationRequested,
            MapGenerated,
            MonstersGenerated,
            AssignmentCompleted,
            LootAssigned,
            MerchantGenerated,
            DungeonCreated);

        Check(
            LootAssigned,
            LogLevel.Debug,
            ("LootCount", _loot.Count),
            ("DungeonLevel", DungeonLevel),
            ("EliteCount", 1),
            ("RegularMonsterCount", 3));

        Check(
            DungeonCreated,
            LogLevel.Information,
            ("DungeonLevel", dungeon.Level),
            ("RoomCount", dungeon.Rooms.Count),
            ("MonsterCount", dungeon.Monsters.Count));

        Assert.AreEqual(
            1,
            Logs().Count(log => log.Level == LogLevel.Information));
    }

    [TestMethod]
    public void CreateDungeon_LootGenerationFailsThenFreshRetry_LogsOnlyOneLootAssignmentAndCompletion()
    {
        var expectedException = new InvalidOperationException("Temporary loot generation failure.");

        _items.SetupSequence(i => i.GenerateDungeonLoot(DungeonLevel, ArchetypeType.Martial, 1, 3))
            .Throws(expectedException)
            .Returns(() => _loot);

        Assert.AreSame(expectedException, Assert.ThrowsException<InvalidOperationException>(() => Create()));

        Absent(LootAssigned);
        Absent(DungeonCreated);

        ResetFixtures();

        var dungeon = Create();

        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated,
            AssignmentCompleted,

            GenerationRequested,
            MapGenerated,
            MonstersGenerated,
            AssignmentCompleted,
            LootAssigned,
            MerchantGenerated,
            DungeonCreated);

        Check(LootAssigned, LogLevel.Debug, ("LootCount", _loot.Count), ("DungeonLevel", dungeon.Level),
            ("EliteCount", 1), ("RegularMonsterCount", 3));
        Check(DungeonCreated, LogLevel.Information, ("DungeonLevel", dungeon.Level));
    }

    #endregion
    
    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(3)]
    public void CreateDungeon_InvalidBossRoomCount_DoesNotLogAssignmentCompletion(int bossRoomCount)
    {
        _rooms.RemoveAll(room => room is BossRoom);

        for (var i = 0; i < bossRoomCount; i++)
        {
            _rooms.Add(new BossRoom
            {
                Id = 100 + i,
                Name = $"Boss Chamber {i + 1}"
            });
        }

        var exception = Assert.ThrowsException<InvalidOperationException>(() => Create());

        Assert.AreEqual(
            "Dungeon must contain exactly one Boss room.",
            exception.Message);

        Check(
            MapGenerated,
            LogLevel.Debug,
            ("RoomCount", _rooms.Count),
            ("DungeonLevel", DungeonLevel),
            ("DungeonSize", DungeonSize.Small));

        Check(
            MonstersGenerated,
            LogLevel.Debug,
            ("MonsterCount", _generatedMonsters.Count),
            ("DungeonLevel", DungeonLevel));

        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated);

        Absent(AssignmentCompleted);
        Absent(LootAssigned);
        Absent(MerchantGenerated);

        Assert.IsTrue(_generatedMonsters.All(m => m.Room == null));
        Assert.IsTrue(_rooms.All(r => r.Monsters.Count == 0));

        VerifyNoCompletionLog();
    }
    
    [TestMethod]
    public void CreateDungeon_InvalidBossRoomThenSuccessfulRetry_LogsOnlyOneCompletion()
    {
        var bossRoom = _rooms.OfType<BossRoom>().Single();

        _rooms.Remove(bossRoom);

        Assert.ThrowsException<InvalidOperationException>(() => Create());

        Absent(AssignmentCompleted);
        Absent(LootAssigned);
        Absent(DungeonCreated);

        Assert.IsTrue(_generatedMonsters.All(m => m.Room == null));

        _rooms.Add(bossRoom);

        var dungeon = Create();

        Order(
            GenerationRequested,
            MapGenerated,
            MonstersGenerated,

            GenerationRequested,
            MapGenerated,
            MonstersGenerated,
            AssignmentCompleted,
            LootAssigned,
            MerchantGenerated,
            DungeonCreated);

        Assert.AreSame(
            bossRoom,
            dungeon.Monsters.OfType<BossMonster>().Single().Room);

        Check(
            DungeonCreated,
            LogLevel.Information,
            ("DungeonLevel", dungeon.Level),
            ("RoomCount", dungeon.Rooms.Count),
            ("MonsterCount", dungeon.Monsters.Count));

        Assert.AreEqual(
            1,
            Logs().Count(log => log.Level == LogLevel.Information));
    }
    
    [TestMethod]
    public void CreateDungeon_MonsterAssignmentCompleted_LogsCompletion()
    {
        var dungeon = Create();

        var boss = dungeon.Monsters.OfType<BossMonster>().Single();
        var bossRoom = dungeon.Rooms.OfType<BossRoom>().Single();

        Assert.IsTrue(dungeon.Monsters.All(m => m.Room != null));

        Assert.AreSame(bossRoom, boss.Room);
        Assert.AreEqual(1, bossRoom.Monsters.Count);
        Assert.AreSame(boss, bossRoom.Monsters.Single());

        Check(
            AssignmentCompleted,
            LogLevel.Debug,
            ("DungeonLevel", DungeonLevel));
    }
}