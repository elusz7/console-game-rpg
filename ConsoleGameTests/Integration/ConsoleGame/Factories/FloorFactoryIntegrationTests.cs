using ConsoleGame.Factories;
using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Skills;
using ConsoleGameTests.TestHelpers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ConsoleGameTests.Integration.ConsoleGame.Factories;

[TestClass]
public class FloorFactoryIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    private readonly Mock<IRandomProvider> _randomProviderMock = new();

    private RoomDao _roomDao = null!;
    private MonsterDao _monsterDao = null!;
    private SkillDao _skillDao = null!;
    private ItemDao _itemDao = null!;

    private FloorFactory _floorFactory = null!;

    [TestInitialize]
    public void Initialize()
    {
        //set up the randomizer
        var random = new Random(12345);

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => random.Next(max));

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => random.Next(min, max));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(random.NextDouble);

        _randomProviderMock
            .Setup(r => r.Next())
            .Returns(random.Next);

        // Create and open an isolated in-memory SQLite database.
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        // Configure the real GameContext to use SQLite.
        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);

        // Create the database schema.
        _context.Database.EnsureCreated();

        // Use the real DAO
        _roomDao = new RoomDao(_context);
        _monsterDao = new MonsterDao(_context);
        _skillDao = new SkillDao(_context);
        _itemDao = new ItemDao(_context);
        var skillAssignment = new MonsterSkillAssignmentService(_randomProviderMock.Object,
            NullLogger<MonsterSkillAssignmentService>.Instance);

        var mapFactory = new MapFactory(_roomDao, new MapHelper(_randomProviderMock.Object), NullLogger<MapFactory>.Instance);
        var monsterFactory = new MonsterFactory(_monsterDao, _skillDao, skillAssignment, new MonsterSkillSelector(), _randomProviderMock.Object, NullLogger<MonsterFactory>.Instance);
        var itemFactory = new ItemFactory(_itemDao, _randomProviderMock.Object, NullLogger<ItemFactory>.Instance);

        _floorFactory = new FloorFactory(
            mapFactory,
            monsterFactory,
            itemFactory,
            _randomProviderMock.Object,
            NullLogger<FloorFactory>.Instance
        );

        SeedSkills();
        SeedMonsters();
        SeedItems();
        SeedRooms();

        _context.ChangeTracker.Clear();
    }

    private static MonsterScalingProfile CreateScalingProfile(int level)
    {
        var effectiveLevel = Math.Max(1, level);

        return new MonsterScalingProfile(
            BaseDamage: 10 + effectiveLevel * 3,
            MaxHealth: 25 + effectiveLevel * 5);
    }

    private Floor CreateFloor(int level, bool campaign, bool randomMap)
    {
        return _floorFactory.CreateFloor(level, campaign, randomMap, CreateScalingProfile(level));
    }

    [TestCleanup]
    public void Cleanup()
    {
        // Dispose the context before closing its database connection.
        _context.Dispose();
        _connection.Dispose();
    }

    private void SeedSkills()
    {
        var skills = new List<Skill>();

        for (int i = 1; i <= 19; i += 2)
        {
            for (int k = 1; k < 10; k += 2)
            {
                skills.Add(CreateSkill(ModelCreationHelper.TestSkillType.Martial, $"Martial Skill #{i}-{k}", 100 + k * 5, i));
                skills.Add(CreateSkill(ModelCreationHelper.TestSkillType.Magical, $"Magical Skill #{i}-{k}", 100 + k * 5, i));
                skills.Add(CreateSkill(ModelCreationHelper.TestSkillType.Ultimate, $"Ultimate Skill #{i}-{k}", 200 + k * 5, i));
                skills.Add(CreateSkill(ModelCreationHelper.TestSkillType.Boss, $"Boss Skill #{i}-{k}", 200 + k * 5, i));

                skills.Add(CreateSkill(ModelCreationHelper.TestSkillType.Support, $"Support Skill #{i}-{k}-Health", 10 + k,
                    i, StatType.Health, TargetType.Self));
                foreach (var stat in new[]
                             { StatType.Attack, StatType.Magic, StatType.Defense, StatType.Resistance, StatType.Speed })
                {
                    skills.Add(CreateSkill(
                        ModelCreationHelper.TestSkillType.Support,
                        $"Support Buff #{i}-{k}-{stat}",
                        10 + k, i, stat, TargetType.Self));

                    skills.Add(CreateSkill(
                        ModelCreationHelper.TestSkillType.Support,
                        $"Support Debuff #{i}-{k}-{stat}",
                        10 + k, i, stat, TargetType.SingleEnemy, SupportEffectType.Reduce));
                }
            }
        }

        _context.Skills.AddRange(skills);
        _context.SaveChanges();
    }

    private void SeedMonsters()
    {
        var monsters = new List<Monster>();
        for (int i = 1; i <= 19; i += 2)
        {
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Common, $"martialLowMonster[{i}]", i,
                ThreatLevel.Low, DamageType.Martial));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Common, $"magicalLowMonster[{i}]", i,
                ThreatLevel.Low, DamageType.Magical));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Common, $"martialMediumMonster[{i}]", i,
                ThreatLevel.Medium, DamageType.Martial));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Common, $"magicalMediumMonster[{i}]", i,
                ThreatLevel.Medium, DamageType.Magical));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Common, $"martialHighMonster[{i}]", i,
                ThreatLevel.High, DamageType.Martial));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Common, $"magicalHighMonster[{i}]", i,
                ThreatLevel.High, DamageType.Magical));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Elite, $"martialEliteMonster[{i}]", i,
                ThreatLevel.Elite, DamageType.Martial));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Elite, $"magicalEliteMonster[{i}]", i,
                ThreatLevel.Elite, DamageType.Magical));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Elite, $"hybridEliteMonster[{i}]", i,
                ThreatLevel.Elite, DamageType.Hybrid));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Boss, $"martialBossMonster[{i}]", i,
                ThreatLevel.Boss, DamageType.Martial));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Boss, $"magicalBossMonster[{i}]", i,
                ThreatLevel.Boss, DamageType.Magical));
            monsters.Add(CreateMonster(ModelCreationHelper.TestMonsterType.Boss, $"hybridBossMonster[{i}]", i,
                ThreatLevel.Boss, DamageType.Hybrid));
        }

        _context.Monsters.AddRange(monsters);
        _context.SaveChanges();
    }

    private void SeedItems()
    {
        var items = new List<Item>();
        for (int i = 1; i <= 19; i += 2)
        {
            items.Add(CreateItem(ModelCreationHelper.TestItemType.Weapon, $"MartialWeapon[{i}]", i, i + 1, i * 2.0M,
                damage: DamageType.Martial));
            items.Add(CreateItem(ModelCreationHelper.TestItemType.Weapon, $"MagicalWeapon[{i}]", i, i + 1, i * 2.0M,
                damage: DamageType.Magical));

            foreach (var armorType in Enum.GetValues<ArmorType>())
            {
                items.Add(CreateItem(
                    ModelCreationHelper.TestItemType.Armor,
                    $"Armor[{i}-{armorType}]",
                    i,
                    i + 1,
                    i * 2.0M,
                    armor: armorType));
            }

            foreach (var consumableType in Enum.GetValues<ConsumableType>())
            {
                items.Add(CreateItem(
                    ModelCreationHelper.TestItemType.Consumable,
                    $"Consumable[{i}-{consumableType}]",
                    i,
                    i + 1,
                    i * 2.0M,
                    consumable: consumableType));
            }

            for (int x = 0; x < 5; x++)
            {
                items.Add(CreateItem(ModelCreationHelper.TestItemType.Valuable, $"Valuable[{i}-{x}]", i, i + 1,
                    i * x * 1.0M));
            }
        }

        foreach (var item in items)
        {
            item.IsCore = true;
        }

        _context.Items.AddRange(items);
        _context.SaveChanges();
    }


    private void SeedRooms()
    {
        var rooms = new List<Room>
        {
            new Room
            {
                Name = "Entrance",
                Description = "A test entrance"
            }
        };

        for (int i = 1; i < 65; i++)
        {
            rooms.Add(new Room
            {
                Name = $"Test Room[{i}]",
                Description = $"Test description for room #{i}"
            });
        }

        // First save: insert rooms without connections.
        _context.Rooms.AddRange(rooms);
        _context.SaveChanges();

        // Second step: establish bidirectional connections.
        for (int i = 0; i < rooms.Count - 1; i++)
        {
            rooms[i].East = rooms[i + 1];
            rooms[i + 1].West = rooms[i];
        }

        // Second save: update existing rooms with connections.
        _context.SaveChanges();
    }


    private static Skill CreateSkill(ModelCreationHelper.TestSkillType type, string name, int power, int level,
        StatType stat = StatType.Attack, TargetType target = TargetType.SingleEnemy,
        SupportEffectType effectType = SupportEffectType.Boost)
    {
        return type switch
        {
            ModelCreationHelper.TestSkillType.Martial =>
                new MartialSkill
                {
                    Name = name,
                    Description = $"Test description for {name}",
                    RequiredLevel = level,
                    Cooldown = 3,
                    ElapsedTime = 10,
                    Power = power,
                    Cost = 2,
                    TargetType = TargetType.SingleEnemy,
                    DamageType = DamageType.Martial,
                    SkillCategory = SkillCategory.Basic
                },
            ModelCreationHelper.TestSkillType.Magical =>
                new MagicSkill
                {
                    Name = name,
                    Description = $"Test description for {name}",
                    RequiredLevel = level,
                    Cooldown = 3,
                    ElapsedTime = 10,
                    Power = power,
                    Cost = 2,
                    TargetType = TargetType.SingleEnemy,
                    DamageType = DamageType.Magical,
                    SkillCategory = SkillCategory.Basic
                },
            ModelCreationHelper.TestSkillType.Ultimate => new UltimateSkill
            {
                Name = name,
                Description = $"Test description for {name}",
                RequiredLevel = level,
                Cooldown = 3,
                ElapsedTime = 10,
                Power = power,
                Cost = 2,
                TargetType = TargetType.SingleEnemy,
                DamageType = DamageType.Hybrid,
                SkillCategory = SkillCategory.Ultimate
            },
            ModelCreationHelper.TestSkillType.Boss => new BossSkill
            {
                Name = name,
                Description = $"Test description for {name}",
                RequiredLevel = level,
                Cost = 10,
                Power = power,
                Cooldown = 8,
                TargetType = TargetType.SingleEnemy,
                DamageType = DamageType.Hybrid,
                SkillCategory = SkillCategory.Ultimate
            },
            _ => new SupportSkill
            {
                Name = name,
                Description = $"Test description for {name}",
                RequiredLevel = level,
                Cooldown = 4,
                ElapsedTime = 10,
                Power = power,
                Cost = 2,
                TargetType = target,
                SkillCategory = SkillCategory.Support,
                Duration = stat == StatType.Health ? 0 : 2,
                StatAffected = stat,
                SupportEffect = effectType
            }
        };
    }

    private static Monster CreateMonster(ModelCreationHelper.TestMonsterType type, string name, int level,
        ThreatLevel threat, DamageType damage)
    {
        return type switch
        {
            ModelCreationHelper.TestMonsterType.Elite =>
                new EliteMonster
                {
                    Name = name,
                    Description = $"A description for {name}.",
                    Level = level,
                    MaxHealth = 100,
                    CurrentHealth = 100,
                    ThreatLevel = threat,
                    AggressionLevel = 5,
                    IsCore = false,
                    DefensePower = 10,
                    AttackPower = 15,
                    DamageType = damage,
                    Resistance = 5
                },
            ModelCreationHelper.TestMonsterType.Boss => new BossMonster
            {
                Name = name,
                Description = $"A description for {name}.",
                Level = level,
                MaxHealth = 100,
                CurrentHealth = 100,
                ThreatLevel = threat,
                AggressionLevel = 5,
                IsCore = false,
                DefensePower = 10,
                AttackPower = 15,
                DamageType = damage,
                Resistance = 5
            },
            _ => new Monster
            {
                Name = name,
                Description = $"A description for {name}.",
                Level = level,
                MaxHealth = 100,
                CurrentHealth = 100,
                ThreatLevel = threat,
                AggressionLevel = 5,
                IsCore = false,
                DefensePower = 10,
                AttackPower = 15,
                DamageType = damage,
                Resistance = 5,
                MonsterType = "Monster"
            }
        };
    }

    private static Item CreateItem(ModelCreationHelper.TestItemType type, string name, int level, int power, decimal value, DamageType damage = 0, ArmorType armor = 0, ConsumableType consumable = 0)
    {
        return type switch
        {
            ModelCreationHelper.TestItemType.Weapon => new Weapon
            {
                Name = name,
                Description = "A test weapon.",
                Value = value,
                RequiredLevel = level,
                DamageType = damage,
                AttackPower = power,
                Durability = 3
            },
            ModelCreationHelper.TestItemType.Armor => new Armor
            {
                Name = name,
                Description = "A test armor.",
                Value = value,
                RequiredLevel = level,
                DefensePower = power,
                Resistance = power / 2,
                ArmorType = armor,
                Durability = 3
            },
            ModelCreationHelper.TestItemType.Consumable => new Consumable()
            {
                Name = name,
                Description = "A test consumable.",
                Value = value,
                RequiredLevel = level,
                ConsumableType = consumable,
                Power = power,
                Durability = 3
            },
            _ => new Valuable()
            {
                Name = name,
                Description = "A test valuable.",
                Value = value,
                RequiredLevel = level,
                Durability = 3
            }
        };
    }

    ///
    /// FLOOR CREATION AND CONFIGURATION
    ///
    [TestMethod]
    public void CreateFloor_Adventure_GeneratesValidFloor()
    {
        const int level = 5;

        var floor = CreateFloor(level, false, false);

        Assert.IsNotNull(floor);
        Assert.AreEqual(level, floor.Level);
        Assert.IsNotNull(floor.Rooms);
        Assert.IsNotNull(floor.Monsters);
        Assert.IsNotNull(floor.Loot);
        Assert.IsTrue(floor.Rooms.Count > 1);
        Assert.IsTrue(floor.Monsters.Count > 0);
    }

    [TestMethod]
    public void CreateFloor_Campaign_GeneratesValidFloor()
    {
        const int level = 5;

        var floor = CreateFloor(level, true, false);

        Assert.IsNotNull(floor);
        Assert.AreEqual(level, floor.Level);
        Assert.IsNotNull(floor.Rooms);
        Assert.IsNotNull(floor.Monsters);
        Assert.IsNotNull(floor.Loot);
        Assert.IsTrue(floor.Rooms.Count > 1);
        Assert.IsTrue(floor.Monsters.Count > 0);
    }

    [TestMethod]
    public void CreateFloor_RandomMap_GeneratesValidFloor()
    {
        const int level = 5;

        var floor = CreateFloor(level, false, true);

        Assert.IsNotNull(floor);
        Assert.AreEqual(level, floor.Level);
        Assert.IsNotNull(floor.Rooms);
        Assert.IsNotNull(floor.Monsters);
        Assert.IsNotNull(floor.Loot);
        Assert.IsTrue(floor.Rooms.Count > 1);
        Assert.IsTrue(floor.Monsters.Count > 0);
    }

    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(3, false)]
    [DataRow(5, false)]
    [DataRow(7, false)]
    [DataRow(9, false)]
    [DataRow(10, false)]
    [DataRow(15, false)]
    [DataRow(20, false)]
    [DataRow(1, true)]
    [DataRow(5, true)]
    [DataRow(10, true)]
    [DataRow(15, true)]
    [DataRow(20, true)]
    public void CreateFloor_MultipleLevels_GeneratesValidFloors(
        int level,
        bool campaign)
    {
        // Act
        var floor = CreateFloor(
            level, campaign, true);

        // Assert
        Assert.IsNotNull(floor);
        Assert.AreEqual(level, floor.Level);

        Assert.IsTrue(
            floor.Rooms.Count > 1,
            $"Floor {level} should contain multiple rooms.");

        Assert.IsTrue(
            floor.Monsters.Count > 0,
            $"Floor {level} should contain monsters.");

        Assert.IsNotNull(floor.Loot);

        Assert.IsTrue(
            floor.Loot.Count <= floor.Monsters.Count);

        Assert.AreEqual(
            1,
            floor.Rooms.Count(r => r.Name == "Entrance"));
    }

    ///
    /// MONSTER GENERATION AND ROOM ASSIGNMENT
    ///
    [TestMethod]
    public void CreateFloor_GeneratedMonsters_AreAssignedToRooms()
    {
        var floor = CreateFloor(5, false, true);

        Assert.IsTrue(floor.Monsters.Count > 0);

        foreach (var monster in floor.Monsters)
        {
            Assert.IsNotNull(monster.Room,
                $"Monster {monster.Name} has no assigned room.");

            Assert.IsTrue(floor.Rooms.Contains(monster.Room),
                $"Monster {monster.Name} was assigned to a room outside the floor.");
        }
    }

    [TestMethod]
    public void CreateFloor_EntranceRoom_ContainsNoMonsters()
    {
        var floor = CreateFloor(5, false, true);

        var entrance = floor.Rooms.Single(r => r.Name == "Entrance");

        Assert.AreEqual(0, entrance.Monsters.Count);

        Assert.IsFalse(floor.Monsters.Any(m => m.Room == entrance));
    }

    [TestMethod]
    public void CreateFloor_RoomMonsterCollections_MatchMonsterAssignments()
    {
        var floor = CreateFloor(5, false, true);

        foreach (var monster in floor.Monsters)
        {
            Assert.IsNotNull(monster.Room);

            Assert.AreEqual(1,
                monster.Room.Monsters.Count(m => ReferenceEquals(m, monster)),
                $"Monster {monster.Name} should appear exactly once in its assigned room.");
        }

        foreach (var room in floor.Rooms)
        {
            foreach (var monster in room.Monsters)
            {
                Assert.IsTrue(floor.Monsters.Contains(monster),
                    $"Room {room.Name} contains a monster not belonging to the floor.");

                Assert.AreSame(room, monster.Room,
                    $"Monster {monster.Name} has an inconsistent room reference.");
            }
        }
    }

    [TestMethod]
    public void CreateFloor_EliteMonsters_OccupyDistinctRooms()
    {
        var floor = CreateFloor(19, true, true);

        var elites = floor.Monsters.OfType<EliteMonster>().ToList();
        Assert.AreEqual(3, elites.Count);

        foreach (var elite in elites)
        {
            Assert.IsNotNull(elite.Room,
                $"Elite monster {elite.Name} has no assigned room.");
        }

        Assert.AreEqual(
            elites.Count,
            elites.Select(e => e.Room).Distinct().Count(),
            "Multiple elite monsters were assigned to the same room.");
    }

    [TestMethod]
    public void CreateFloor_EliteMonsters_DoNotShareRoomsWithRegularMonsters()
    {
        var floor = CreateFloor(19, true, true);

        var elites = floor.Monsters.OfType<EliteMonster>().ToList();
        Assert.AreEqual(3, elites.Count);

        foreach (var elite in elites)
        {
            Assert.IsNotNull(elite.Room);

            Assert.IsFalse(
                elite.Room.Monsters.Any(m => m is not EliteMonster),
                $"Elite monster {elite.Name} shares a room with a regular monster.");
        }
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(5)]
    [DataRow(7)]
    [DataRow(9)]
    [DataRow(15)]
    [DataRow(20)]
    public void CreateFloor_EliteMonsterCount_DoesNotExceedRoomLimit(
        int level)
    {
        // Act
        var floor = CreateFloor(
            level, false, true);

        // Assert
        var eliteCount = floor.Monsters
            .OfType<EliteMonster>()
            .Count();

        var maximumElites = level < 7 ? 0 : Math.Max(
            1, floor.Rooms.Count / 7);

        Assert.IsTrue(
            eliteCount <= maximumElites,
            $"Floor {level} generated {eliteCount} elites " +
            $"with {floor.Rooms.Count} rooms. " +
            $"Maximum allowed: {maximumElites}.");
    }

    ///
    /// MONSTER SKILLS AND PROGRESSION
    ///
    [TestMethod]
    public void CreateFloor_GeneratedMonsters_HaveValidLevels()
    {
        const int level = 5;

        var floor = CreateFloor(level, false, true);

        Assert.IsTrue(floor.Monsters.Count > 0);

        foreach (var monster in floor.Monsters)
        {
            Assert.IsTrue(
                monster.Level is >= 1 and <= level,
                $"Monster {monster.Name} has level {monster.Level} " +
                $"on floor {level}.");
        }
    }

    [TestMethod]
    public void CreateFloor_GeneratedMonsters_HaveValidSkills()
    {
        var floor = CreateFloor(19, true, true);

        var elites = floor.Monsters
            .OfType<EliteMonster>()
            .ToList();

        Assert.AreEqual(
            3,
            elites.Count,
            "The test must generate three elite monsters.");

        Assert.IsTrue(floor.Monsters.Count > 0);

        foreach (var monster in floor.Monsters)
        {
            Assert.IsNotNull(monster.Skills);
            var maximumRegular = monster.ThreatLevel switch
            {
                ThreatLevel.Low => 1,
                ThreatLevel.Medium => 3,
                ThreatLevel.High => 5,
                ThreatLevel.Elite => 7,
                ThreatLevel.Boss => 9,
                _ => throw new InvalidOperationException("Invalid threat.")
            };
            var regular = monster.Skills.Count(skill => skill is not (BossSkill or UltimateSkill));
            Assert.IsTrue(regular <= maximumRegular);
            if (monster.ThreatLevel != ThreatLevel.Low)
                Assert.IsTrue(regular > 0, $"Monster {monster.Name} received no regular skills from the populated pool.");
            Assert.AreEqual(monster.Skills.Count, monster.Skills.Select(skill => skill.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.IsTrue(monster.Skills.OfType<UltimateSkill>().Count() <= (monster is EliteMonster or BossMonster ? 1 : 0));
            Assert.IsTrue(monster.Skills.OfType<BossSkill>().Count() <= (monster is BossMonster ? 3 : 0));

            foreach (var skill in monster.Skills)
            {
                Assert.IsTrue(!skill.MinimumThreatLevel.HasValue || skill.MinimumThreatLevel.Value <= monster.ThreatLevel);
                Assert.IsNull(skill.ArchetypeId);
                Assert.IsNull(skill.MonsterId);
                Assert.IsTrue(
                    skill.RequiredLevel >= 1 &&
                    skill.RequiredLevel <= monster.Level,
                    $"Monster {monster.Name} (level {monster.Level}) " +
                    $"has skill {skill.Name} requiring " +
                    $"level {skill.RequiredLevel}.");
            }
        }
    }

    [TestMethod]
    public void CreateFloor_EliteMonsters_HaveAtMostOneUltimateSkill()
    {
        var floor = CreateFloor(19, true, true);

        var elites = floor.Monsters
            .OfType<EliteMonster>()
            .ToList();

        Assert.AreEqual(
            3,
            elites.Count,
            "The test must generate three elite monsters.");

        foreach (var elite in elites)
        {
            Assert.IsTrue(
                elite.Skills.OfType<UltimateSkill>().Count() <= 1,
                $"Elite monster {elite.Name} has more than one ultimate skill.");
        }
    }

    [TestMethod]
    public void CreateFloor_GeneratedMonsters_HaveInitializedStrategies()
    {
        var floor = CreateFloor(19, true, true);

        var elites = floor.Monsters
            .OfType<EliteMonster>()
            .ToList();

        Assert.AreEqual(
            3,
            elites.Count,
            "The test must generate three elite monsters.");

        Assert.IsTrue(floor.Monsters.Count > 0);

        foreach (var monster in floor.Monsters)
        {
            Assert.IsNotNull(
                monster.Strategy,
                $"Monster {monster.Name} has no initialized strategy.");
        }
    }

    ///
    /// LOOT AND TREASURE ASSIGNMENT
    ///
    [DataTestMethod]
    [DataRow(1, false)]
    [DataRow(5, false)]
    [DataRow(10, false)]
    [DataRow(15, false)]
    [DataRow(20, false)]
    [DataRow(1, true)]
    [DataRow(5, true)]
    [DataRow(10, true)]
    [DataRow(15, true)]
    [DataRow(20, true)]
    public void CreateFloor_GeneratedLoot_HasValidRequiredLevels(
        int level,
        bool campaign)
    {
        // Act
        var floor = CreateFloor(
            level, campaign, true);

        // Assert
        Assert.IsTrue(
            floor.Loot.Count > 0,
            "The test must generate loot.");

        var minimumFunctionalLevel = Math.Max(1, level - 5);

        foreach (var item in floor.Loot)
        {
            Assert.IsTrue(
                item.RequiredLevel >= 1,
                $"Item {item.Name} has an invalid required level.");

            Assert.IsTrue(
                item.RequiredLevel <= level,
                $"Item {item.Name} requires level " +
                $"{item.RequiredLevel} on floor {level}.");

            // Valuables are exempt from the lower level limit.
            if (item is Valuable)
                continue;

            Assert.IsTrue(
                item.RequiredLevel >= minimumFunctionalLevel,
                $"Item {item.Name} requires level " +
                $"{item.RequiredLevel}, below the minimum " +
                $"allowed level {minimumFunctionalLevel}.");
        }
    }

    [TestMethod]
    public void CreateFloor_AssignedTreasure_BelongsToFloorMonsters()
    {
        // Act
        var floor = CreateFloor(5, false, true);

        var monstersWithTreasure = floor.Monsters
            .Where(m => m.Treasure != null)
            .ToList();

        // Assert
        Assert.IsTrue(floor.Loot.Count > 0);
        Assert.IsTrue(monstersWithTreasure.Count > 0);

        foreach (var monster in monstersWithTreasure)
        {
            var treasure = monster.Treasure!;

            Assert.IsTrue(
                floor.Loot.Any(item =>
                    ReferenceEquals(item, treasure)),
                $"Assigned treasure {treasure.Name} " +
                "is not part of floor loot.");

            Assert.AreSame(
                monster,
                treasure.Monster,
                $"Treasure {treasure.Name} has an " +
                "inconsistent monster reference.");

            Assert.AreEqual(monster.Id, treasure.MonsterId);
        }
    }

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(5, false)]
    [DataRow(10, true)]
    [DataRow(15, true)]
    [DataRow(20, true)]
    public void CreateFloor_MonsterTreasure_HasConsistentReferences(
        int level,
        bool campaign)
    {
        // Act
        var floor = CreateFloor(
            level, campaign, true);

        var assignedTreasures = floor.Monsters
            .Where(m => m.Treasure != null)
            .Select(m => m.Treasure!)
            .ToList();

        // Assert
        Assert.IsTrue(floor.Loot.Count > 0);

        Assert.AreEqual(
            floor.Loot.Count,
            assignedTreasures.Count,
            "Every generated loot item should " +
            "be assigned to a monster.");

        foreach (var item in floor.Loot)
        {
            Assert.AreEqual(
                1,
                assignedTreasures.Count(t =>
                    ReferenceEquals(t, item)),
                $"Loot item {item.Name} should be " +
                "assigned to exactly one monster.");
        }
    }

    [TestMethod]
    public void CreateFloor_TreasureItems_AreNotAssignedToMultipleMonsters()
    {
        var floor = CreateFloor(5, false, true);

        var treasures = floor.Monsters
            .Where(m => m.Treasure != null)
            .Select(m => m.Treasure!)
            .ToList();

        Assert.IsTrue(floor.Loot.Count > 0);
        Assert.IsTrue(treasures.Count > 0);

        Assert.AreEqual(
            treasures.Count,
            treasures.Distinct(ReferenceEqualityComparer.Instance).Count(),
            "The same treasure instance was assigned to multiple monsters.");
    }

    ///
    /// MERCHANT AND MAP INTEGRATION
    ///
    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(20)]
    public void CreateFloor_MerchantItems_AreUpdated(int level)
    {
        var floor = CreateFloor(level, false, true);

        var merchantItems = floor.Merchant.GetMerchantItems();

        Assert.IsNotNull(merchantItems);
        Assert.IsTrue(merchantItems.Count > 0);

        Assert.IsTrue(merchantItems.OfType<Consumable>().Any(),
            "Merchant should have at least one consumable.");

        Assert.IsTrue(merchantItems.OfType<Weapon>()
                .Any(w => w.DamageType == DamageType.Martial),
            "Merchant should have at least one martial weapon.");

        Assert.IsTrue(merchantItems.OfType<Weapon>()
                .Any(w => w.DamageType == DamageType.Magical),
            "Merchant should have at least one magical weapon.");

        Assert.IsTrue(merchantItems.OfType<Armor>().Any(),
            "Merchant should have at least one armor item.");

        var minimumLevel = Math.Max(1, level - 5);

        foreach (var item in merchantItems)
        {
            Assert.IsTrue(
                item.RequiredLevel >= minimumLevel &&
                item.RequiredLevel <= level,
                $"Merchant item {item.Name} requires level " +
                $"{item.RequiredLevel} on floor {level}.");

            Assert.IsFalse(item.IsCore);
            Assert.AreEqual(0, item.Id);
            Assert.IsTrue(item.Value > 0M);
            Assert.IsTrue(item.Durability > 0);

            Assert.IsFalse(
                item is Valuable,
                "Merchant stock should not contain valuables.");
        }

        Assert.AreEqual(
            merchantItems.Count,
            merchantItems.Distinct(
                ReferenceEqualityComparer.Instance).Count());
    }

    [TestMethod]
    public void CreateFloor_GeneratedRooms_HaveValidConnections()
    {
        var floor = CreateFloor(5, false, true);

        Assert.IsTrue(floor.Rooms.Count > 1);

        foreach (var room in floor.Rooms)
        {
            foreach (var connection in room.GetConnections())
            {
                Assert.IsTrue(
                    floor.Rooms.Contains(connection.Value),
                    $"Room {room.Name} has a {connection.Key} connection " +
                    $"to {connection.Value.Name}, which is not part of the floor.");
            }
        }
    }

    [TestMethod]
    public void CreateFloor_GeneratedRooms_AreReachableFromEntrance()
    {
        var floor = CreateFloor(5, false, true);

        var entrance = floor.Rooms.Single(r => r.Name == "Entrance");

        var visited = new HashSet<Room> { entrance };
        var queue = new Queue<Room>();
        queue.Enqueue(entrance);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            foreach (var connectedRoom in current.GetConnections().Values)
            {
                if (visited.Add(connectedRoom))
                    queue.Enqueue(connectedRoom);
            }
        }

        Assert.AreEqual(
            floor.Rooms.Count,
            visited.Count,
            "Not all rooms are reachable from the entrance.");
    }

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(5, false)]
    [DataRow(10, true)]
    [DataRow(15, false)]
    [DataRow(15, true)]
    [DataRow(20, true)]
    public void CreateFloor_GeneratedLoot_DoesNotExceedMonsterCount(
        int level,
        bool campaign)
    {
        // Act
        var floor = CreateFloor(
            level, campaign, true);

        // Assert
        Assert.IsTrue(floor.Monsters.Count > 0);
        Assert.IsTrue(floor.Loot.Count > 0);

        Assert.IsTrue(
            floor.Loot.Count <= floor.Monsters.Count,
            $"Generated {floor.Loot.Count} loot items " +
            $"for {floor.Monsters.Count} monsters.");
    }

    [DataTestMethod]
    [DataRow(5, false)]
    [DataRow(10, true)]
    [DataRow(15, true)]
    [DataRow(20, true)]
    public void CreateFloor_GeneratedLoot_ContainsOnlyRuntimeItems(
        int level,
        bool campaign)
    {
        // Act
        var floor = CreateFloor(
            level, campaign, true);

        // Assert
        Assert.IsTrue(floor.Loot.Count > 0);

        foreach (var item in floor.Loot)
        {
            Assert.IsFalse(
                item.IsCore,
                $"Generated item {item.Name} is marked as core.");

            Assert.AreEqual(
                0,
                item.Id,
                $"Generated item {item.Name} inherited a template ID.");

            Assert.IsTrue(
                item.Value > 0M,
                $"Generated item {item.Name} has an invalid value.");

            Assert.IsTrue(
                item.Durability > 0,
                $"Generated item {item.Name} has invalid durability.");
        }

        Assert.AreEqual(
            floor.Loot.Count,
            floor.Loot.Distinct(
                ReferenceEqualityComparer.Instance).Count());
    }

    [TestMethod]
    public void CreateFloor_NonCoreItems_AreExcludedFromGeneration()
    {
        // Arrange
        var nonCoreItem = CreateItem(
            ModelCreationHelper.TestItemType.Weapon,
            "Non-Core Weapon",
            5,
            100,
            1000M,
            damage: DamageType.Martial);

        nonCoreItem.IsCore = false;

        _context.Items.Add(nonCoreItem);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        var floor = CreateFloor(5, true, true);

        // Assert
        Assert.IsTrue(floor.Loot.Count > 0);
        Assert.IsTrue(floor.Merchant.GetMerchantItems().Count > 0);

        Assert.IsFalse(
            floor.Loot.Any(item =>
                item.Name == nonCoreItem.Name));

        Assert.IsFalse(
            floor.Merchant.GetMerchantItems().Any(item =>
                item.Name == nonCoreItem.Name));
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(20)]
    public void CreateFloor_GeneratedLoot_HasExpectedFunctionalAllocations(
        int level)
    {
        // Act
        var floor = CreateFloor(
            level, true, true);

        // Calculate expected allocations.
        var minimumLootCount = (int)Math.Ceiling(
            floor.Monsters.Count * 0.60M);

        var expectedEquipmentCount = (int)Math.Round(
            minimumLootCount * 0.30M,
            MidpointRounding.AwayFromZero);

        var expectedConsumableCount = (int)Math.Round(
            minimumLootCount * 0.10M,
            MidpointRounding.AwayFromZero);

        // Assert
        Assert.AreEqual(
            expectedEquipmentCount,
            floor.Loot.Count(item =>
                item is Weapon or Armor));

        Assert.AreEqual(
            expectedConsumableCount,
            floor.Loot.OfType<Consumable>().Count());

        Assert.IsTrue(floor.Loot.Count > 0);
        Assert.IsTrue(floor.Loot.Count <= floor.Monsters.Count);
    }

    [DataTestMethod]
    [DataRow(1, true)]
    [DataRow(5, false)]
    [DataRow(10, true)]
    [DataRow(15, false)]
    [DataRow(20, true)]
    public void CreateFloor_ValuableLoot_DoesNotExceedMaximumPossibleBudget(
        int level,
        bool campaign)
    {
        // Act
        var floor = CreateFloor(
            level, campaign, true);

        // Calculate the maximum possible target budget.
        decimal baseGold =
            0.75M * level * level + 14.25M;

        decimal monsterBonus =
            floor.Monsters.Count * (3M + level * 0.3M);

        decimal maximumTargetBudget =
            (baseGold + monsterBonus) * 0.40M;

        maximumTargetBudget *= 1.10M;

        if (campaign)
            maximumTargetBudget *= 1.20M;

        maximumTargetBudget = Math.Max(
            maximumTargetBudget,
            floor.Monsters.Count);

        var maximumHardBudget =
            maximumTargetBudget * 1.25M;

        var valuableValue = floor.Loot
            .OfType<Valuable>()
            .Sum(item => item.Value);

        // Assert
        Assert.IsTrue(
            floor.Loot.OfType<Valuable>().Any(),
            "The test must generate valuables.");

        Assert.IsTrue(
            valuableValue <= maximumHardBudget,
            $"Floor {level} generated {valuableValue:F2} G " +
            $"in valuables, exceeding the maximum possible " +
            $"budget of {maximumHardBudget:F2} G.");
    }

    [TestMethod]
    public void CreateFloor_DoesNotModifyCoreItemTemplates()
    {
        // Arrange
        var originalTemplates = _context.Items
            .AsNoTracking()
            .Where(item => item.IsCore)
            .OrderBy(item => item.Id)
            .ToList();

        Assert.IsTrue(originalTemplates.Count > 0);

        // Act
        var floor = CreateFloor(15, true, true);

        // Persist any accidentally tracked modifications.
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var currentTemplates = _context.Items
            .AsNoTracking()
            .Where(item => item.IsCore)
            .OrderBy(item => item.Id)
            .ToList();

        // Assert
        Assert.IsTrue(floor.Loot.Count > 0);

        Assert.AreEqual(
            originalTemplates.Count,
            currentTemplates.Count);

        for (int i = 0; i < originalTemplates.Count; i++)
        {
            var original = originalTemplates[i];
            var current = currentTemplates[i];

            Assert.AreEqual(original.Id, current.Id);
            Assert.AreEqual(original.Name, current.Name);
            Assert.AreEqual(original.Description, current.Description);
            Assert.AreEqual(original.RequiredLevel, current.RequiredLevel);
            Assert.AreEqual(original.Weight, current.Weight);
            Assert.AreEqual(original.Value, current.Value);
            Assert.AreEqual(original.Durability, current.Durability);
            Assert.AreEqual(original.IsCore, current.IsCore);

            switch (original)
            {
                case Weapon weapon:
                    var currentWeapon = (Weapon)current;

                    Assert.AreEqual(
                        weapon.AttackPower,
                        currentWeapon.AttackPower);

                    Assert.AreEqual(
                        weapon.DamageType,
                        currentWeapon.DamageType);

                    break;

                case Armor armor:
                    var currentArmor = (Armor)current;

                    Assert.AreEqual(
                        armor.DefensePower,
                        currentArmor.DefensePower);

                    Assert.AreEqual(
                        armor.Resistance,
                        currentArmor.Resistance);

                    Assert.AreEqual(
                        armor.ArmorType,
                        currentArmor.ArmorType);

                    break;

                case Consumable consumable:
                    var currentConsumable = (Consumable)current;

                    Assert.AreEqual(
                        consumable.Power,
                        currentConsumable.Power);

                    Assert.AreEqual(
                        consumable.ConsumableType,
                        currentConsumable.ConsumableType);

                    break;
            }
        }

        Assert.AreEqual(
            0,
            _context.Items.Count(item => !item.IsCore),
            "Floor generation should not persist runtime items.");
    }

    [TestMethod]
    public void CreateFloor_CampaignLevelTen_IsBossOnlyFloor()
    {
        // Act
        var floor = CreateFloor(10, true, true);

        // Assert
        Assert.IsTrue(floor.IsBossOnlyFloor);
        Assert.AreEqual(1, floor.Monsters.Count);

        var boss = floor.Monsters
            .OfType<BossMonster>()
            .Single();

        Assert.IsNotNull(boss.Room);
        Assert.AreEqual(1, boss.Room.Monsters.Count);

        Assert.AreEqual(1, floor.Loot.Count);
        Assert.IsNotNull(boss.Treasure);

        Assert.AreSame(
            floor.Loot.Single(),
            boss.Treasure);
    }

    [DataTestMethod]
    [DataRow(15)]
    [DataRow(20)]
    public void CreateFloor_CampaignMixedBossFloor_IsNotBossOnlyFloor(
        int level)
    {
        // Act
        var floor = CreateFloor(
            level, true, true);

        // Assert
        Assert.IsFalse(floor.IsBossOnlyFloor);
        Assert.IsTrue(floor.Monsters.Count > 1);

        Assert.AreEqual(
            1,
            floor.Monsters.OfType<BossMonster>().Count());

        var boss = floor.Monsters
            .OfType<BossMonster>()
            .Single();

        Assert.IsNotNull(boss.Room);

        Assert.AreEqual(
            1,
            boss.Room.Monsters.Count,
            "The boss should occupy its own room.");
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    public void CreateFloor_Adventure_IsNotBossOnlyFloor(
        int level)
    {
        // Act
        var floor = CreateFloor(
            level, false, true);

        // Assert
        Assert.IsFalse(floor.IsBossOnlyFloor);
        Assert.IsTrue(floor.Monsters.Count > 0);

        Assert.AreEqual(
            0,
            floor.Monsters.OfType<BossMonster>().Count());
    }

    [DataTestMethod]
    [DataRow(0, false)]
    [DataRow(-1, false)]
    [DataRow(0, true)]
    [DataRow(-1, true)]
    public void CreateFloor_InvalidLevel_ThrowsArgumentOutOfRangeException(
        int level,
        bool campaign)
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _floorFactory.CreateFloor(
                level, campaign, true, CreateScalingProfile(level)));

        // Assert
        Assert.AreEqual("level", exception.ParamName);
    }

    [TestMethod]
    public void CreateFloor_ConfiguredAdventure_ConsecutiveFloorsDoNotShareRooms()
    {
        // Arrange
        var firstFloor = CreateFloor(
            level: 1,
            campaign: false,
            randomMap: false);

        Assert.IsTrue(firstFloor.Rooms.Count > 1);
        Assert.IsTrue(firstFloor.Monsters.Count > 0);

        // Simulate a cleared floor that still contains
        // defeated monsters awaiting reward collection.
        foreach (var monster in firstFloor.Monsters)
        {
            monster.CurrentHealth = 0;
        }

        var originalMonsters = firstFloor.Monsters.ToList();

        var originalRooms = firstFloor.Rooms.ToList();

        var originalRoomMonsters = firstFloor.Rooms
            .ToDictionary(
                room => room.Id,
                room => room.Monsters.ToList());

        // Act
        // Deliberately use the same factory and DbContext.
        // Do not clear the change tracker between calls.
        var secondFloor = CreateFloor(
            level: 2,
            campaign: false,
            randomMap: false);

        // Assert
        Assert.AreNotSame(firstFloor, secondFloor);

        Assert.AreEqual(1, firstFloor.Level);
        Assert.AreEqual(2, secondFloor.Level);

        // Configured maps should retain the same room layout.
        Assert.AreEqual(
            firstFloor.Rooms.Count,
            secondFloor.Rooms.Count);

        foreach (var firstRoom in firstFloor.Rooms)
        {
            var secondRoom = secondFloor.Rooms.Single(room => room.Id == firstRoom.Id);

            // Rooms and their collections must be independent.
            Assert.AreNotSame(
                firstRoom,
                secondRoom,
                $"Room '{firstRoom.Name}' was reused.");

            Assert.AreNotSame(
                firstRoom.Monsters,
                secondRoom.Monsters,
                $"Room '{firstRoom.Name}' shares its monster collection.");

            // Room metadata and connections should be preserved.
            Assert.AreEqual(firstRoom.Name, secondRoom.Name);

            Assert.AreEqual(
                firstRoom.Description,
                secondRoom.Description);

            var firstConnections = firstRoom.GetConnections();
            var secondConnections = secondRoom.GetConnections();

            Assert.AreEqual(
                firstConnections.Count,
                secondConnections.Count);

            foreach (var connection in firstConnections)
            {
                Assert.IsTrue(
                    secondConnections.TryGetValue(
                        connection.Key,
                        out var secondConnection));

                Assert.IsNotNull(secondConnection);

                Assert.AreEqual(
                    connection.Value.Id,
                    secondConnection.Id);

                Assert.AreNotSame(
                    connection.Value,
                    secondConnection);

                Assert.IsTrue(secondFloor.Rooms.Any(room => ReferenceEquals(room, secondConnection)));
            }

            // Generating floor 2 must not add, remove, or replace
            // monsters belonging to floor 1.
            var expectedMonsters =
                originalRoomMonsters[firstRoom.Id];

            Assert.AreEqual(
                expectedMonsters.Count,
                firstRoom.Monsters.Count);

            foreach (var expectedMonster in expectedMonsters)
            {
                Assert.IsTrue(firstRoom.Monsters.Any(monster => ReferenceEquals(
                    monster,
                    expectedMonster)));

                Assert.AreSame(firstRoom, expectedMonster.Room);
            }

            // Every monster in a second-floor room must belong
            // to the second floor's monster collection.
            foreach (var monster in secondRoom.Monsters)
            {
                Assert.IsTrue(secondFloor.Monsters.Any(generated => ReferenceEquals(generated, monster)));

                Assert.AreSame(secondRoom, monster.Room);

                Assert.IsFalse(originalMonsters.Any(original => ReferenceEquals(original, monster)));
            }
        }

        // All original monsters remain defeated.
        Assert.IsTrue(firstFloor.Monsters.All(monster => monster.CurrentHealth <= 0));

        // All newly generated monsters begin alive.
        Assert.IsTrue(secondFloor.Monsters.Count > 0);

        Assert.IsTrue(secondFloor.Monsters.All(monster => monster.CurrentHealth > 0));

        // Neither floor contains monster assignments to the other floor.
        foreach (var monster in secondFloor.Monsters)
        {
            Assert.IsNotNull(monster.Room);

            Assert.IsTrue(secondFloor.Rooms.Any(room => ReferenceEquals(room, monster.Room)));

            Assert.IsFalse(originalRooms.Any(room => ReferenceEquals(room, monster.Room)));
        }

        Assert.AreEqual(
            secondFloor.Monsters.Count,
            secondFloor.Rooms.Sum(room => room.Monsters.Count));

        Assert.AreEqual(
            originalMonsters.Count,
            firstFloor.Monsters.Count);
    }

    [TestMethod]
    public void CreateFloor_ConfiguredAdventure_DoesNotModifyTrackedRoomTemplates()
    {
        // Arrange
        var originalRooms = _roomDao.GetAllRooms();

        Assert.IsTrue(originalRooms.Count > 1);

        var originalRoomMonsters = originalRooms.ToDictionary(
            room => room.Id,
            room => room.Monsters.ToList());

        var originalConnections = originalRooms.ToDictionary(
            room => room.Id,
            room => room.GetConnections());

        // Act
        var floor = CreateFloor(
            level: 1,
            campaign: false,
            randomMap: false);

        // Assert
        Assert.IsTrue(floor.Monsters.Count > 0);

        foreach (var room in originalRooms)
        {
            // Runtime rooms must not be tracked database templates.
            Assert.IsFalse(floor.Rooms.Any(generated => ReferenceEquals(generated, room)));

            var expectedMonsters = originalRoomMonsters[room.Id];

            Assert.AreEqual(
                expectedMonsters.Count,
                room.Monsters.Count,
                $"Tracked room '{room.Name}' was modified.");

            foreach (var expectedMonster in expectedMonsters)
            {
                Assert.IsTrue(room.Monsters.Any(monster => ReferenceEquals(
                    monster,
                    expectedMonster)));
            }

            // Original directional references remain unchanged.
            var expectedConnections = originalConnections[room.Id];
            var actualConnections = room.GetConnections();

            Assert.AreEqual(
                expectedConnections.Count,
                actualConnections.Count);

            foreach (var connection in expectedConnections)
            {
                Assert.IsTrue(actualConnections.TryGetValue(
                    connection.Key,
                    out var actualRoom));

                Assert.AreSame(connection.Value, actualRoom);
            }
        }

        // Every generated monster belongs to a runtime room,
        // never a tracked template room.
        foreach (var monster in floor.Monsters)
        {
            Assert.IsNotNull(monster.Room);

            Assert.IsFalse(originalRooms.Any(room => ReferenceEquals(room, monster.Room)));

            Assert.IsTrue(floor.Rooms.Any(room => ReferenceEquals(room, monster.Room)));
        }

        _context.ChangeTracker.DetectChanges();

        // Generating a temporary adventure floor should not
        // introduce pending database changes to rooms.
        var modifiedRooms = _context.ChangeTracker
            .Entries<Room>()
            .Where(entry => entry.State != EntityState.Unchanged)
            .ToList();

        Assert.AreEqual(
            0,
            modifiedRooms.Count,
            "Runtime floor generation modified tracked room entities.");

        // Runtime monsters must not become pending database inserts.
        var trackedRuntimeMonsters = _context.ChangeTracker
            .Entries<Monster>()
            .Where(entry => floor.Monsters.Any(monster => ReferenceEquals(monster, entry.Entity)))
            .ToList();

        Assert.AreEqual(
            0,
            trackedRuntimeMonsters.Count,
            "Generated runtime monsters became tracked by EF Core.");
    }

    [TestMethod]
    public void CreateFloor_BossOnlyFloor_AssignsIndependentRuntimeSkillsFromDatabase()
    {
        var floor = CreateFloor(10, true, true);
        var boss = floor.Monsters.OfType<BossMonster>().Single();
        var signatures = boss.Skills.OfType<BossSkill>().ToList();

        Assert.IsTrue(signatures.Count is >= 1 and <= 3);
        Assert.IsTrue(boss.Skills.OfType<UltimateSkill>().Count() <= 1);
        Assert.IsTrue(boss.Skills.All(skill => skill.Id == 0));
        Assert.AreEqual(boss.Skills.Count, boss.Skills.Distinct(ReferenceEqualityComparer.Instance).Count());

        var definitions = _context.Skills.AsNoTracking().ToList();
        foreach (var skill in boss.Skills)
        {
            var definition = definitions.Single(d => d.Name == skill.Name);
            Assert.AreNotSame(definition, skill);
            Assert.AreEqual(definition.Power, skill.Power);
            Assert.AreEqual(definition.Cooldown, skill.Cooldown);
            Assert.AreEqual(definition.RequiredLevel, skill.RequiredLevel);
        }
    }

    [TestMethod]
    public void CreateFloor_MonsterSkillInstances_AreNotSharedBetweenMonsters()
    {
        var floor = CreateFloor(19, true, true);
        var skills = floor.Monsters.SelectMany(monster => monster.Skills).ToList();

        Assert.IsTrue(skills.Count > 0);
        Assert.AreEqual(skills.Count, skills.Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.IsTrue(skills.All(skill => skill.Id == 0));
    }
}