using ConsoleGame.Exceptions;
using ConsoleGame.Factories;
using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Factories;

[TestClass]
public partial class DungeonFactoryIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    private readonly Mock<IRandomProvider> _randomProviderMock = new();

    private DungeonFactory _dungeonFactory = null!;
    private MapHelper _mapHelper = null!;

    private static readonly CreatureFamily OtherFamily = Enum.GetValues<CreatureFamily>()
        .First(family => family != CreatureFamily.Beast);

    [TestInitialize]
    public void Initialize()
    {
        var random = new Random(12345);

        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => random.Next(max));

        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => random.Next(min, max));

        _randomProviderMock.Setup(r => r.Next())
            .Returns(random.Next);

        _randomProviderMock.Setup(r => r.NextDouble())
            .Returns(random.NextDouble);

        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();

        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);
        _context.Database.EnsureCreated();

        var roomDao = new RoomDao(_context);
        var monsterDao = new MonsterDao(_context);
        var skillDao = new SkillDao(_context);
        var itemDao = new ItemDao(_context);

        _mapHelper = new MapHelper(_randomProviderMock.Object);

        var mapFactory = new MapFactory(
            roomDao, _mapHelper, NullLogger<MapFactory>.Instance);

        var skillAssignmentService = new MonsterSkillAssignmentService(
            _randomProviderMock.Object,
            NullLogger<MonsterSkillAssignmentService>.Instance);

        var monsterFactory = new MonsterFactory(
            monsterDao,
            skillDao,
            skillAssignmentService,
            new MonsterSkillSelector(),
            _randomProviderMock.Object,
            NullLogger<MonsterFactory>.Instance);

        var itemFactory = new ItemFactory(
            itemDao, _randomProviderMock.Object, NullLogger<ItemFactory>.Instance);

        _dungeonFactory = new DungeonFactory(
            mapFactory,
            monsterFactory,
            itemFactory,
            _randomProviderMock.Object,
            NullLogger<DungeonFactory>.Instance);

        SeedRooms();
        SeedMonsters();
        SeedSkills();
        SeedItems();

        _context.ChangeTracker.Clear();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Test Fixtures

    private static MonsterScalingProfile CreateScalingProfile(int level)
    {
        return new MonsterScalingProfile(
            BaseDamage: 10 + level * 3,
            MaxHealth: 25 + level * 5);
    }

    private Dungeon CreateDungeon(
        int level = 10,
        DungeonSize size = DungeonSize.Small,
        DungeonBalance balance = DungeonBalance.Balanced,
        ArchetypeType archetypeType = ArchetypeType.Martial,
        MythosType? mythos = MythosType.Primordial,
        CreatureFamily? family = null)
    {
        return _dungeonFactory.CreateDungeon(
            level, size, balance, CreateScalingProfile(level), archetypeType, mythos, family);
    }

    private void SeedRooms()
    {
        var rooms = new List<Room>
        {
            CreateRoom("Entrance")
        };

        for (var i = 1; i <= 40; i++)
        {
            rooms.Add(CreateRoom($"Dungeon Room {i}"));
        }

        _context.Rooms.AddRange(rooms);
        _context.SaveChanges();

        // Configure the persisted rooms into a connected map.
        // Dungeon generation must clone these templates and
        // construct its own independent directional graph.
        for (var i = 0; i < rooms.Count - 1; i++)
        {
            rooms[i].East = rooms[i + 1];
            rooms[i + 1].West = rooms[i];
        }

        _context.SaveChanges();
    }

    private void SeedMonsters()
    {
        var monsters = new List<Monster>();

        // Deliberately overlapping themes allow the tests
        // to distinguish Mythos filtering from family filtering.
        var configurations = new[]
        {
            (Mythos: MythosType.Primordial, Family: CreatureFamily.Beast),
            (Mythos: MythosType.Primordial, Family: OtherFamily),
            (Mythos: MythosType.Sunborn, Family: CreatureFamily.Beast)
        };

        foreach (var configuration in configurations)
        {
            foreach (var level in new[] { 1, 5, 10, 15 })
            {
                foreach (var threat in Enum.GetValues<ThreatLevel>())
                {
                    var monsterType = threat switch
                    {
                        ThreatLevel.Boss => TestMonsterType.Boss,
                        ThreatLevel.Elite => TestMonsterType.Elite,
                        _ => TestMonsterType.Common
                    };

                    foreach (var damage in new[] { DamageType.Martial, DamageType.Magical })
                    {
                        var name =
                            $"{configuration.Mythos}-{configuration.Family}-{threat}-{damage}-L{level}";

                        var monster = CreateMonster(name, threat, damage, monsterType);

                        monster.Level = level;
                        monster.Mythos = configuration.Mythos;
                        monster.CreatureFamily = configuration.Family;

                        monsters.Add(monster);
                    }
                }
            }
        }

        _context.Monsters.AddRange(monsters);
        _context.SaveChanges();
    }

    private void SeedSkills()
    {
        var skills = new List<Skill>();

        for (var level = 1; level <= 19; level += 2)
        {
            for (var i = 1; i <= 5; i++)
            {
                foreach (var type in new[]
                         {
                             TestSkillType.Martial,
                             TestSkillType.Magical,
                             TestSkillType.Ultimate,
                             TestSkillType.Support,
                             TestSkillType.Boss
                         })
                {
                    var skill = CreateSkill($"{type} Skill {level}-{i}", type);

                    skill.RequiredLevel = level;

                    if (skill is BossSkill)
                        skill.SkillCategory = SkillCategory.Ultimate;

                    skills.Add(skill);
                }
            }
        }

        _context.Skills.AddRange(skills);
        _context.SaveChanges();
    }

    private void SeedItems()
    {
        var items = new List<Item>();

        for (var level = 1; level <= 19; level += 2)
        {
            foreach (var damage in new[] { DamageType.Martial, DamageType.Magical })
            {
                var weapon = (Weapon)CreateItem(
                    $"{damage} Weapon {level}", level, level + 1, TestItemType.Weapon);

                weapon.DamageType = damage;

                items.Add(weapon);
            }

            foreach (var armorType in Enum.GetValues<ArmorType>())
            {
                items.Add(CreateItem(
                    $"{armorType} Armor {level}", level, level + 1,
                    TestItemType.Armor, armor: armorType));
            }

            foreach (var consumableType in Enum.GetValues<ConsumableType>())
            {
                items.Add(CreateItem(
                    $"{consumableType} Consumable {level}", level, level + 1,
                    TestItemType.Consumable, consumable: consumableType));
            }

            items.Add(CreateItem(
                $"Valuable {level}", level, level + 1, TestItemType.Valuable));
        }

        foreach (var item in items)
        {
            item.IsCore = true;
            item.Value = item.RequiredLevel * 2M;
        }

        _context.Items.AddRange(items);
        _context.SaveChanges();
    }

    #endregion

    #region Dungeon Configuration

    [TestMethod]
    public void CreateDungeon_ValidConfiguration_SetsDungeonParameters()
    {
        var dungeon = CreateDungeon(
            10,
            DungeonSize.Medium,
            DungeonBalance.Overrun,
            ArchetypeType.Magical,
            MythosType.Primordial,
            CreatureFamily.Beast);

        Assert.AreEqual(10, dungeon.Level);
        Assert.AreEqual(DungeonSize.Medium, dungeon.Size);
        Assert.AreEqual(DungeonBalance.Overrun, dungeon.Balance);
        Assert.AreEqual(MythosType.Primordial, dungeon.Mythos);
        Assert.AreEqual(CreatureFamily.Beast, dungeon.Family);

        Assert.IsNotNull(dungeon.Rooms);
        Assert.IsNotNull(dungeon.Monsters);
        Assert.IsNotNull(dungeon.Merchant);
    }

    [TestMethod]
    public void CreateDungeon_MinimumLevel_GeneratesPlayableDungeon()
    {
        var dungeon = CreateDungeon(level: 10);

        Assert.AreEqual(10, dungeon.Level);
        Assert.AreEqual(11, dungeon.Rooms.Count);
        Assert.AreEqual(16, dungeon.Monsters.Count);
        Assert.IsNotNull(dungeon.GetEntrance());
        Assert.IsNotNull(dungeon.Merchant);

        Assert.IsTrue(dungeon.Monsters.All(m => m.CurrentHealth > 0));
    }

    #endregion

    #region Dungeon Population and Size

    [TestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced, 11, 7, 4, 2, 2, 16)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun, 11, 11, 5, 3, 3, 23)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced, 21, 15, 7, 4, 4, 31)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun, 21, 22, 11, 6, 6, 46)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced, 31, 22, 11, 6, 6, 46)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun, 31, 33, 17, 8, 9, 68)]
    public void CreateDungeon_SizeAndBalance_GenerateExpectedPopulation(
        DungeonSize size, DungeonBalance balance, int expectedRooms,
        int expectedLow, int expectedMedium, int expectedHigh,
        int expectedElite, int expectedTotal)
    {
        var dungeon = CreateDungeon(size: size, balance: balance);

        Assert.AreEqual(expectedRooms, dungeon.Rooms.Count);
        Assert.AreEqual(expectedTotal, dungeon.Monsters.Count);

        Assert.AreEqual(expectedLow, dungeon.Monsters.Count(m => m.ThreatLevel == ThreatLevel.Low));
        Assert.AreEqual(expectedMedium, dungeon.Monsters.Count(m => m.ThreatLevel == ThreatLevel.Medium));
        Assert.AreEqual(expectedHigh, dungeon.Monsters.Count(m => m.ThreatLevel == ThreatLevel.High));
        Assert.AreEqual(expectedElite, dungeon.Monsters.OfType<EliteMonster>().Count());
        Assert.AreEqual(1, dungeon.Monsters.OfType<BossMonster>().Count());

        AssertValidMonsterAssignments(dungeon);
    }

    [TestMethod]
    [DataRow(DungeonSize.Small)]
    [DataRow(DungeonSize.Medium)]
    [DataRow(DungeonSize.Large)]
    public void CreateDungeon_OverrunBalance_GeneratesMoreMonstersThanBalanced(DungeonSize size)
    {
        var balanced = CreateDungeon(size: size, balance: DungeonBalance.Balanced);
        var overrun = CreateDungeon(size: size, balance: DungeonBalance.Overrun);

        Assert.AreEqual(balanced.Rooms.Count, overrun.Rooms.Count);
        Assert.IsTrue(overrun.Monsters.Count > balanced.Monsters.Count);

        Assert.AreEqual(1, balanced.Monsters.OfType<BossMonster>().Count());
        Assert.AreEqual(1, overrun.Monsters.OfType<BossMonster>().Count());
    }

    #endregion

    #region Map Generation

    [TestMethod]
    [DataRow(DungeonSize.Small)]
    [DataRow(DungeonSize.Medium)]
    [DataRow(DungeonSize.Large)]
    public void CreateDungeon_GeneratedMap_AllRoomsAreConnectedToEntrance(DungeonSize size)
    {
        var dungeon = CreateDungeon(size: size);
        var entrance = dungeon.GetEntrance();

        var grid = _mapHelper.GetRoomGrid(entrance);

        Assert.AreEqual(dungeon.Rooms.Count, grid.Count);
        Assert.AreSame(entrance, grid[(0, 0)]);

        var generatedRooms = dungeon.Rooms.ToHashSet<Room>(
            ReferenceEqualityComparer.Instance);

        Assert.IsTrue(generatedRooms.SetEquals(grid.Values));
        Assert.AreEqual(0, _mapHelper.FindUnconnectedRooms(entrance, dungeon.Rooms).Count);
    }

    [TestMethod]
    public void CreateDungeon_GeneratedMap_ContainsExactlyOneEntrance()
    {
        var dungeon = CreateDungeon(size: DungeonSize.Large);

        var entrances = dungeon.Rooms
            .Where(r => string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.AreEqual(1, entrances.Count);
        Assert.AreSame(entrances.Single(), dungeon.GetEntrance());
    }

    [TestMethod]
    public void CreateDungeon_GeneratedMap_ContainsOnlyReciprocalConnections()
    {
        var dungeon = CreateDungeon(size: DungeonSize.Large);

        foreach (var room in dungeon.Rooms)
        {
            foreach (var direction in new[] { "North", "South", "East", "West" })
            {
                var neighbor = _mapHelper.GetNeighbor(room, direction);

                if (neighbor == null)
                    continue;

                var reverse = _mapHelper.GetReverseDirection(direction);

                Assert.AreSame(room, _mapHelper.GetNeighbor(neighbor, reverse));
                Assert.IsTrue(dungeon.Rooms.Any(r => ReferenceEquals(r, neighbor)));
                Assert.AreNotSame(room, neighbor);
            }
        }
    }

    [TestMethod]
    public void CreateDungeon_GeneratedMap_DoesNotReusePersistedRoomInstances()
    {
        var dungeon = CreateDungeon();

        // Retrieve templates after generation so newly persisted boss rooms
        // are included alongside ordinary room definitions.
        var templates = _context.Rooms.ToList();

        foreach (var room in dungeon.Rooms)
        {
            var template = templates.Single(r => r.Id == room.Id);

            Assert.AreNotSame(template, room);
            Assert.AreEqual(template.GetType(), room.GetType());
            Assert.AreEqual(template.Name, room.Name);
            Assert.AreEqual(template.Description, room.Description);
            Assert.AreNotSame(template.Monsters, room.Monsters);
        }

        var bossRoom = dungeon.Rooms.OfType<BossRoom>().Single();
        var bossTemplate = templates.OfType<BossRoom>().Single();

        Assert.AreNotSame(bossTemplate, bossRoom);
        Assert.AreEqual(bossTemplate.Id, bossRoom.Id);
        Assert.AreEqual(bossTemplate.Mythos, bossRoom.Mythos);
        Assert.AreEqual(bossTemplate.Family, bossRoom.Family);

        Assert.AreEqual(0, bossTemplate.GetConnections().Count);
        Assert.AreEqual(0, bossTemplate.Monsters.Count);
    }

    #endregion

    #region Monster Filtering and Generation

    [TestMethod]
    [DataRow(MythosType.Primordial)]
    [DataRow(MythosType.Sunborn)]
    public void CreateDungeon_ByMythos_GeneratesOnlyMatchingMonsters(MythosType mythos)
    {
        var dungeon = CreateDungeon(mythos: mythos);

        Assert.AreEqual(mythos, dungeon.Mythos);
        Assert.IsNull(dungeon.Family);

        Assert.IsTrue(dungeon.Monsters.Count > 0);
        Assert.IsTrue(dungeon.Monsters.All(m => m.Mythos == mythos));
    }

    [TestMethod]
    public void CreateDungeon_ByCreatureFamily_GeneratesOnlyMatchingMonsters()
    {
        var dungeon = CreateDungeon(mythos: null, family: CreatureFamily.Beast);

        Assert.IsNull(dungeon.Mythos);
        Assert.AreEqual(CreatureFamily.Beast, dungeon.Family);

        Assert.IsTrue(dungeon.Monsters.Count > 0);
        Assert.IsTrue(dungeon.Monsters.All(m => m.CreatureFamily == CreatureFamily.Beast));
    }

    [TestMethod]
    public void CreateDungeon_BothFiltersProvided_MythosTakesPrecedence()
    {
        // Sunborn monsters only exist in the Beast family
        // within this fixture. There are no Sunborn monsters
        // belonging to OtherFamily.
        var dungeon = CreateDungeon(
            mythos: MythosType.Sunborn,
            family: OtherFamily);

        Assert.AreEqual(MythosType.Sunborn, dungeon.Mythos);
        Assert.AreEqual(OtherFamily, dungeon.Family);

        Assert.IsTrue(dungeon.Monsters.Count > 0);
        Assert.IsTrue(dungeon.Monsters.All(m => m.Mythos == MythosType.Sunborn));
        Assert.IsTrue(dungeon.Monsters.All(m => m.CreatureFamily == CreatureFamily.Beast));

        Assert.IsFalse(dungeon.Monsters.Any(m => m.CreatureFamily == OtherFamily));
    }

    [TestMethod]
    public void CreateDungeon_MonsterTemplatesAboveDungeonLevel_AreExcluded()
    {
        var eligibleTemplates = _context.Monsters.AsNoTracking()
            .Where(m => m.Level <= 10 && m.Mythos == MythosType.Primordial)
            .Select(m => m.Name)
            .ToList();

        var dungeon = CreateDungeon(level: 10);

        Assert.IsTrue(dungeon.Monsters.Count > 0);

        foreach (var monster in dungeon.Monsters)
        {
            Assert.IsTrue(
                eligibleTemplates.Any(name =>
                    monster.Name.StartsWith(name + " ", StringComparison.Ordinal)),
                $"Monster '{monster.Name}' was generated from an ineligible template.");

            Assert.IsTrue(monster.Level is >= 1 and <= 10);
        }
    }

    [TestMethod]
    public void CreateDungeon_GeneratedMonsters_HaveValidRuntimeStats()
    {
        const int level = 10;

        var dungeon = CreateDungeon(level: level);

        foreach (var monster in dungeon.Monsters)
        {
            Assert.IsTrue(monster.Level is >= 1 and <= level);
            Assert.IsTrue(monster.MaxHealth > 0);
            Assert.IsTrue(monster.CurrentHealth > 0);
            Assert.IsTrue(monster.CurrentHealth <= monster.MaxHealth);
            Assert.IsTrue(monster.AttackPower > 0);
            Assert.IsTrue(monster.DefensePower >= 0);
            Assert.IsTrue(monster.Resistance >= 0);
        }
    }

    [TestMethod]
    public void CreateDungeon_GeneratedMonsters_HaveUniqueNamesAndInstances()
    {
        var dungeon = CreateDungeon(
            size: DungeonSize.Large,
            balance: DungeonBalance.Overrun);

        Assert.AreEqual(
            dungeon.Monsters.Count,
            dungeon.Monsters.Select(m => m.Name).Distinct().Count());

        Assert.AreEqual(
            dungeon.Monsters.Count,
            dungeon.Monsters.Distinct<Monster>(ReferenceEqualityComparer.Instance).Count());
    }

    #endregion

    #region Monster Room Assignment

    private static void AssertValidMonsterAssignments(Dungeon dungeon)
    {
        var entrance = dungeon.GetEntrance();

        Assert.AreEqual(0, entrance.Monsters.Count);

        var assignedMonsters = dungeon.Rooms
            .SelectMany(room => room.Monsters)
            .ToList();

        Assert.AreEqual(dungeon.Monsters.Count, assignedMonsters.Count);

        Assert.AreEqual(
            assignedMonsters.Count,
            assignedMonsters.Distinct<Monster>(ReferenceEqualityComparer.Instance).Count());

        var generatedMonsters = dungeon.Monsters.ToHashSet<Monster>(
            ReferenceEqualityComparer.Instance);

        Assert.IsTrue(generatedMonsters.SetEquals(assignedMonsters));

        foreach (var room in dungeon.Rooms)
        {
            Assert.IsTrue(room.Monsters.Count <= 3);

            foreach (var monster in room.Monsters)
            {
                Assert.AreSame(room, monster.Room);
            }
        }

        var boss = dungeon.Monsters.OfType<BossMonster>().Single();
        
        var bossRoom = dungeon.Rooms.OfType<BossRoom>().Single();

        Assert.AreSame(bossRoom, boss.Room);
        Assert.AreNotSame(entrance, bossRoom);

        Assert.AreEqual(dungeon.Mythos, bossRoom.Mythos);
        Assert.AreEqual(dungeon.Family, bossRoom.Family);

        Assert.IsNotNull(boss.Room);
        Assert.AreEqual(1, boss.Room.Monsters.Count);
        Assert.AreSame(boss, boss.Room.Monsters.Single());

        foreach (var elite in dungeon.Monsters.OfType<EliteMonster>())
        {
            Assert.IsNotNull(elite.Room);
            Assert.AreNotSame(boss.Room, elite.Room);

            Assert.AreEqual(1, elite.Room.Monsters.OfType<EliteMonster>().Count());
        }
    }

    [TestMethod]
    public void CreateDungeon_AllMonsters_AreAssignedExactlyOnce()
    {
        var dungeon = CreateDungeon(
            size: DungeonSize.Large,
            balance: DungeonBalance.Overrun);

        AssertValidMonsterAssignments(dungeon);
    }

    [TestMethod]
    public void CreateDungeon_Entrance_DoesNotContainMonsters()
    {
        var dungeon = CreateDungeon(balance: DungeonBalance.Overrun);

        var entrance = dungeon.GetEntrance();

        Assert.AreEqual(0, entrance.Monsters.Count);
        Assert.IsFalse(dungeon.Monsters.Any(m => ReferenceEquals(m.Room, entrance)));
    }

    [TestMethod]
    public void CreateDungeon_BossMonster_OccupiesExclusiveRoom()
    {
        var dungeon = CreateDungeon(
            size: DungeonSize.Large,
            balance: DungeonBalance.Overrun);

        var boss = dungeon.Monsters.OfType<BossMonster>().Single();

        Assert.IsNotNull(boss.Room);
        Assert.AreEqual(1, boss.Room.Monsters.Count);
        Assert.AreSame(boss, boss.Room.Monsters.Single());
    }

    [TestMethod]
    public void CreateDungeon_EliteMonsters_OccupySeparateRooms()
    {
        var dungeon = CreateDungeon(
            size: DungeonSize.Large,
            balance: DungeonBalance.Overrun);

        var elites = dungeon.Monsters.OfType<EliteMonster>().ToList();

        Assert.IsTrue(elites.Count > 1);
        Assert.IsTrue(elites.All(e => e.Room != null));

        var eliteRooms = elites.Select(e => e.Room!).ToList();

        Assert.AreEqual(
            elites.Count,
            eliteRooms.Distinct<Room>(ReferenceEqualityComparer.Instance).Count());

        Assert.IsTrue(eliteRooms.All(r => r.Monsters.OfType<EliteMonster>().Count() == 1));
    }

    [TestMethod]
    public void CreateDungeon_LargeOverrun_NoRoomExceedsMaximumCapacity()
    {
        var dungeon = CreateDungeon(
            size: DungeonSize.Large,
            balance: DungeonBalance.Overrun);

        Assert.AreEqual(68, dungeon.Monsters.Count);

        foreach (var room in dungeon.Rooms)
        {
            Assert.IsTrue(
                room.Monsters.Count <= 3,
                $"Room '{room.Name}' contains {room.Monsters.Count} monsters.");
        }

        Assert.AreEqual(
            dungeon.Monsters.Count,
            dungeon.Rooms.Sum(r => r.Monsters.Count));
    }

    #endregion

    #region Monster Skill Assignment

    [TestMethod]
    public void CreateDungeon_Monsters_ReceiveEligibleRuntimeSkills()
    {
        var dungeon = CreateDungeon(
            level: 15,
            size: DungeonSize.Large);

        Assert.IsTrue(dungeon.Monsters.Any(m => m.Skills.Count > 0));

        foreach (var monster in dungeon.Monsters)
        {
            foreach (var skill in monster.Skills)
            {
                Assert.AreEqual(0, skill.Id);

                Assert.IsTrue(
                    skill.RequiredLevel <= monster.Level,
                    $"Monster '{monster.Name}' received an ineligible skill.");

                Assert.IsTrue(
                    !skill.MinimumThreatLevel.HasValue ||
                    skill.MinimumThreatLevel.Value <= monster.ThreatLevel);

                if (skill is BossSkill)
                    Assert.IsInstanceOfType<BossMonster>(monster);
            }
        }
    }

    [TestMethod]
    public void CreateDungeon_MonsterSkills_AreIndependentRuntimeInstances()
    {
        var dungeon = CreateDungeon(
            level: 15,
            size: DungeonSize.Large,
            balance: DungeonBalance.Overrun);

        var skills = dungeon.Monsters
            .SelectMany(m => m.Skills)
            .ToList();

        Assert.IsTrue(skills.Count > 0);

        Assert.AreEqual(
            skills.Count,
            skills.Distinct<Skill>(ReferenceEqualityComparer.Instance).Count());

        Assert.IsTrue(skills.All(s => s.Id == 0));
    }

    [TestMethod]
    public void CreateDungeon_BossMonster_ReceivesEligibleBossSkills()
    {
        var dungeon = CreateDungeon(level: 15);

        var boss = dungeon.Monsters.OfType<BossMonster>().Single();
        var bossSkills = boss.Skills.OfType<BossSkill>().ToList();

        Assert.IsTrue(bossSkills.Count is >= 1 and <= 3);
        Assert.IsTrue(boss.Skills.OfType<UltimateSkill>().Count() <= 1);

        Assert.IsTrue(bossSkills.All(s => s.RequiredLevel <= boss.Level));
        Assert.IsTrue(bossSkills.All(s => s.Id == 0));
    }

    #endregion

    #region Merchant Generation

    [TestMethod]
    [DataRow(10)]
    [DataRow(15)]
    public void CreateDungeon_Merchant_IsInitializedWithEligibleStock(int level)
    {
        var dungeon = CreateDungeon(level: level);

        Assert.IsNotNull(dungeon.Merchant);

        var items = dungeon.Merchant.GetMerchantItems();

        Assert.IsTrue(items.Count > 0);

        Assert.IsTrue(items.OfType<Weapon>().Any(w => w.DamageType == DamageType.Martial));
        Assert.IsTrue(items.OfType<Weapon>().Any(w => w.DamageType == DamageType.Magical));
        Assert.IsTrue(items.OfType<Armor>().Any());
        Assert.IsTrue(items.OfType<Consumable>().Any());

        Assert.IsFalse(items.OfType<Valuable>().Any());

        var minimumLevel = Math.Max(1, level - 5);

        foreach (var item in items)
        {
            Assert.IsTrue(item.RequiredLevel >= minimumLevel);
            Assert.IsTrue(item.RequiredLevel <= level);
            Assert.IsTrue(item.Value > 0M);
            Assert.IsTrue(item.Durability > 0);

            Assert.AreEqual(0, item.Id);
            Assert.IsFalse(item.IsCore);
        }

        Assert.AreEqual(
            items.Count,
            items.Distinct<Item>(ReferenceEqualityComparer.Instance).Count());
    }

    #endregion

    #region Runtime Isolation

    [TestMethod]
    public void CreateDungeon_MultipleCalls_CreateIndependentRuntimeObjects()
    {
        var first = CreateDungeon(size: DungeonSize.Small);
        var second = CreateDungeon(size: DungeonSize.Small);

        Assert.AreNotSame(first, second);
        Assert.AreNotSame(first.Rooms, second.Rooms);
        Assert.AreNotSame(first.Monsters, second.Monsters);
        Assert.AreNotSame(first.Merchant, second.Merchant);

        var firstRooms = first.Rooms.ToHashSet<Room>(
            ReferenceEqualityComparer.Instance);

        var firstMonsters = first.Monsters.ToHashSet<Monster>(
            ReferenceEqualityComparer.Instance);

        var firstItems = first.Merchant.GetMerchantItems().ToHashSet<Item>(
            ReferenceEqualityComparer.Instance);

        var firstSkills = first.Monsters.SelectMany(m => m.Skills).ToHashSet<Skill>(
            ReferenceEqualityComparer.Instance);

        Assert.IsFalse(firstRooms.Overlaps(second.Rooms));
        Assert.IsFalse(firstMonsters.Overlaps(second.Monsters));
        Assert.IsFalse(firstItems.Overlaps(second.Merchant.GetMerchantItems()));
        Assert.IsFalse(firstSkills.Overlaps(second.Monsters.SelectMany(m => m.Skills)));

        AssertValidMonsterAssignments(first);
        AssertValidMonsterAssignments(second);
    }

    [TestMethod]
    public void CreateDungeon_SecondDungeon_DoesNotModifyFirstDungeon()
    {
        var first = CreateDungeon(
            size: DungeonSize.Small,
            balance: DungeonBalance.Balanced);

        var originalAssignments = first.Rooms.ToDictionary<Room, Room, Monster[]>(
            room => room,
            room => room.Monsters.ToArray(),
            ReferenceEqualityComparer.Instance);

        foreach (var monster in first.Monsters)
        {
            monster.CurrentHealth = 0;
        }

        var second = CreateDungeon(
            size: DungeonSize.Large,
            balance: DungeonBalance.Overrun);

        Assert.AreEqual(DungeonSize.Small, first.Size);
        Assert.AreEqual(11, first.Rooms.Count);
        Assert.AreEqual(16, first.Monsters.Count);

        Assert.AreEqual(31, second.Rooms.Count);
        Assert.AreEqual(68, second.Monsters.Count);

        Assert.IsTrue(first.Monsters.All(m => m.CurrentHealth <= 0));
        Assert.IsTrue(second.Monsters.All(m => m.CurrentHealth > 0));

        foreach (var room in first.Rooms)
        {
            CollectionAssert.AreEqual(originalAssignments[room], room.Monsters.ToArray());

            Assert.IsTrue(room.Monsters.All(m => ReferenceEquals(m.Room, room)));
        }

        AssertValidMonsterAssignments(first);
        AssertValidMonsterAssignments(second);
    }

    [TestMethod]
    public void CreateDungeon_Merchants_DoNotShareMeetingState()
    {
        var first = CreateDungeon();

        first.Merchant.HasMetMerchant = true;
        first.Merchant.HasReceivedStarterPack = true;

        var second = CreateDungeon();

        Assert.AreNotSame(first.Merchant, second.Merchant);

        Assert.IsTrue(first.Merchant.HasMetMerchant);
        Assert.IsTrue(first.Merchant.HasReceivedStarterPack);

        Assert.IsFalse(second.Merchant.HasReceivedStarterPack);
    }

    #endregion

    #region Persistence Integrity

    [TestMethod]
    public void CreateDungeon_Generation_DoesNotModifyPersistedDefinitions()
    {
        var originalRooms = _context.Rooms.AsNoTracking()
            .OrderBy(r => r.Id)
            .Select(r => new
            {
                r.Id,
                r.Name,
                r.NorthId,
                r.SouthId,
                r.EastId,
                r.WestId
            })
            .ToArray();

        var originalMonsters = _context.Monsters.AsNoTracking()
            .OrderBy(m => m.Id)
            .Select(m => new
            {
                m.Id,
                m.Name,
                m.Level,
                m.RoomId,
                m.ThreatLevel,
                m.Mythos,
                m.CreatureFamily
            })
            .ToArray();

        var originalItems = _context.Items.AsNoTracking()
            .OrderBy(i => i.Id)
            .Select(i => new
            {
                i.Id,
                i.Name,
                i.RequiredLevel,
                i.Value,
                i.Durability
            })
            .ToArray();

        var originalSkillCount = _context.Skills.Count();

        var dungeon = CreateDungeon(
            size: DungeonSize.Large,
            balance: DungeonBalance.Overrun);

        // Runtime changes must not propagate to database definitions.
        dungeon.GetEntrance().Name = "Modified runtime entrance";
        dungeon.Monsters[0].Name = "Modified runtime monster";
        dungeon.Merchant.GetMerchantItems()[0].Name = "Modified runtime item";
        
        var runtimeBossRoom = dungeon.Rooms.OfType<BossRoom>().Single();

        runtimeBossRoom.Name = "Modified runtime boss room";
        runtimeBossRoom.Mythos = MythosType.Sunborn;

        _context.ChangeTracker.DetectChanges();

        Assert.IsFalse(_context.ChangeTracker.HasChanges(),
            "Dungeon generation introduced unexpected database changes.");

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persistedRooms = _context.Rooms.AsNoTracking()
            .OrderBy(r => r.Id)
            .Select(r => new
            {
                r.Id,
                r.Name,
                r.NorthId,
                r.SouthId,
                r.EastId,
                r.WestId
            })
            .ToArray();

        var persistedMonsters = _context.Monsters.AsNoTracking()
            .OrderBy(m => m.Id)
            .Select(m => new
            {
                m.Id,
                m.Name,
                m.Level,
                m.RoomId,
                m.ThreatLevel,
                m.Mythos,
                m.CreatureFamily
            })
            .ToArray();

        var persistedItems = _context.Items.AsNoTracking()
            .OrderBy(i => i.Id)
            .Select(i => new
            {
                i.Id,
                i.Name,
                i.RequiredLevel,
                i.Value,
                i.Durability
            })
            .ToArray();

        var originalRoomIds = originalRooms.Select(r => r.Id).ToHashSet();

        var existingPersistedRooms = persistedRooms
            .Where(r => originalRoomIds.Contains(r.Id))
            .ToArray();

        CollectionAssert.AreEqual(originalRooms, existingPersistedRooms);

        Assert.AreEqual(originalRooms.Length + 1, persistedRooms.Length);

        var bossTemplate = _context.Rooms.AsNoTracking()
            .OfType<BossRoom>()
            .Single();

        Assert.IsFalse(originalRoomIds.Contains(bossTemplate.Id));

        Assert.AreEqual("Primordial Chamber", bossTemplate.Name);
        Assert.AreEqual(MythosType.Primordial, bossTemplate.Mythos);
        Assert.IsNull(bossTemplate.Family);

        Assert.IsNull(bossTemplate.NorthId);
        Assert.IsNull(bossTemplate.SouthId);
        Assert.IsNull(bossTemplate.EastId);
        Assert.IsNull(bossTemplate.WestId);

        Assert.IsFalse(_context.Monsters.Any(m => m.RoomId == bossTemplate.Id));
        CollectionAssert.AreEqual(originalMonsters, persistedMonsters);
        CollectionAssert.AreEqual(originalItems, persistedItems);

        Assert.AreEqual(originalSkillCount, _context.Skills.Count());
    }

    [TestMethod]
    public void CreateDungeon_RuntimeEntities_AreNotTrackedByEntityFramework()
    {
        var dungeon = CreateDungeon();

        var trackedEntities = _context.ChangeTracker.Entries()
            .Select(entry => entry.Entity)
            .ToHashSet(ReferenceEqualityComparer.Instance);

        foreach (var room in dungeon.Rooms)
        {
            Assert.IsFalse(trackedEntities.Contains(room));
        }

        foreach (var monster in dungeon.Monsters)
        {
            Assert.IsFalse(trackedEntities.Contains(monster));

            foreach (var skill in monster.Skills)
            {
                Assert.IsFalse(trackedEntities.Contains(skill));
            }
        }

        foreach (var item in dungeon.Merchant.GetMerchantItems())
        {
            Assert.IsFalse(trackedEntities.Contains(item));
        }

        Assert.IsFalse(_context.ChangeTracker.HasChanges());
    }

    #endregion

    #region Generation Failures

    [TestMethod]
    public void CreateDungeon_MissingEntrance_RejectsGeneration()
    {
        var entrance = _context.Rooms.Single(r => r.Name == "Entrance");

        entrance.Name = "Former Entrance";

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => CreateDungeon());

        StringAssert.Contains(exception.Message, "entrance");

        Assert.IsFalse(_context.ChangeTracker.HasChanges());
    }

    [TestMethod]
    public void CreateDungeon_InsufficientRoomTemplates_RejectsGeneration()
    {
        var rooms = _context.Rooms.OrderBy(r => r.Id).ToList();

        // Remove configured connections before deleting room definitions.
        foreach (var room in rooms)
        {
            room.North = null;
            room.South = null;
            room.East = null;
            room.West = null;

            room.NorthId = null;
            room.SouthId = null;
            room.EastId = null;
            room.WestId = null;
        }

        _context.SaveChanges();

        // Retain only the entrance and nine combat rooms.
        _context.Rooms.RemoveRange(rooms.Skip(10));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => CreateDungeon(size: DungeonSize.Small));

        StringAssert.Contains(exception.Message, "Insufficient rooms");

        Assert.AreEqual(10, _context.Rooms.Count());
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
    }

    [TestMethod]
    public void CreateDungeon_MissingRequiredThreatTemplates_RejectsGeneration()
    {
        var bossTemplates = _context.Monsters
            .Where(m => m.Mythos == MythosType.Primordial &&
                        m.ThreatLevel == ThreatLevel.Boss)
            .ToList();

        _context.Monsters.RemoveRange(bossTemplates);

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var monsterCount = _context.Monsters.Count();

        var exception = Assert.ThrowsException<MonsterGenerationException>(
            () => CreateDungeon(mythos: MythosType.Primordial));

        StringAssert.Contains(exception.Message, nameof(ThreatLevel.Boss));

        Assert.AreEqual(monsterCount, _context.Monsters.Count());
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
    }

    [TestMethod]
    public void CreateDungeon_NoEligibleMonsterTemplates_RejectsGeneration()
    {
        var templates = _context.Monsters
            .Where(m => m.Mythos == MythosType.Primordial)
            .ToList();

        _context.Monsters.RemoveRange(templates);

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var exception = Assert.ThrowsException<MonsterGenerationException>(
            () => CreateDungeon(mythos: MythosType.Primordial));

        StringAssert.Contains(exception.Message, "No monsters available");

        Assert.IsFalse(_context.ChangeTracker.HasChanges());
    }

    #endregion
    
    [TestMethod]
    public void CreateDungeon_RepeatedTheme_ReusesPersistedBossRoomDefinition()
    {
        var originalRoomCount = _context.Rooms.Count();

        var first = CreateDungeon();
        var firstBossRoom = first.Rooms.OfType<BossRoom>().Single();

        Assert.AreEqual(originalRoomCount + 1, _context.Rooms.Count());

        var second = CreateDungeon();
        var secondBossRoom = second.Rooms.OfType<BossRoom>().Single();

        Assert.AreNotSame(firstBossRoom, secondBossRoom);
        Assert.AreEqual(firstBossRoom.Id, secondBossRoom.Id);

        Assert.AreEqual(originalRoomCount + 1, _context.Rooms.Count());
        Assert.AreEqual(1, _context.Rooms.OfType<BossRoom>().Count());

        AssertValidMonsterAssignments(first);
        AssertValidMonsterAssignments(second);

        Assert.IsFalse(_context.ChangeTracker.HasChanges());
    }
}