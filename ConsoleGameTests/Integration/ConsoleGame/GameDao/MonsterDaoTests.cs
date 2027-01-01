using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class MonsterDaoTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    private MonsterDao _monsterDao = null!;

    private const int MinimumDungeonLevel = 10;

    [TestInitialize]
    public void Initialize()
    {
        // Create and open an isolated in-memory SQLite database.
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();

        // Configure the real GameContext to use SQLite.
        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);

        // Create the database schema.
        _context.Database.EnsureCreated();

        // Use the real DAO
        _monsterDao = new MonsterDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        // Dispose the context before closing its database connection.
        _context.Dispose();
        _connection.Dispose();
    }

    [TestMethod]
    public void AddMonster_PersistsMonster()
    {
        // Arrange
        var monster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);

        // Act
        _monsterDao.AddMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.IsTrue(persisted.Id > 0);
        Assert.AreEqual(monster.Name, persisted.Name);
    }

    [TestMethod]
    public void AddMonster_PersistsAllMonsterProperties()
    {
        // Arrange
        var monster = CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);

        // Act
        _monsterDao.AddMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Single(m => m.Id == monster.Id);

        // Assert
        AssertMonsterPropertiesAreEqual(monster, persisted);
    }

    [TestMethod]
    public void AddMonster_PersistsMonsterWithSkills()
    {
        // Arrange
        var monster = CreateMonster("Goblin Warrior", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        var skill1 = CreateSkill("Power Strike", TestSkillType.Martial);
        var skill2 = CreateSkill("Whirlwind", TestSkillType.Ultimate);

        monster.Skills = [skill1, skill2];

        // Act
        _monsterDao.AddMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Include(m => m.Skills)
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.AreEqual(2, persisted.Skills.Count);
        CollectionAssert.AreEquivalent(
            new[] { skill1.Name, skill2.Name },
            persisted.Skills.Select(s => s.Name).ToArray());
    }

    [TestMethod]
    public void AddMonster_PersistsMonsterWithTreasure()
    {
        // Arrange
        var monster = CreateMonster("Treasure Guardian", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);
        var treasure = CreateItem("Guardian's Sword", 10, 20, TestItemType.Weapon);

        monster.SetLoot(treasure);

        // Act
        _monsterDao.AddMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Include(m => m.Treasure)
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.IsNotNull(persisted.Treasure);
        Assert.AreEqual(treasure.Name, persisted.Treasure.Name);
        Assert.AreEqual(treasure.Id, persisted.Treasure.Id);
    }


    [TestMethod]
    public void AddMonster_PersistsMonsterWithRoom()
    {
        // Arrange
        var room = CreateRoom("Dragon's Lair");
        _context.Rooms.Add(room);
        _context.SaveChanges();

        var monster = CreateMonster("Cave Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);
        monster.Room = room;
        monster.RoomId = room.Id;

        // Act
        _monsterDao.AddMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Include(m => m.Room)
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.IsNotNull(persisted.Room);
        Assert.AreEqual(room.Id, persisted.Room.Id);
        Assert.AreEqual(room.Name, persisted.Room.Name);
        Assert.AreEqual(room.Id, persisted.RoomId);
    }


    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void AddMonster_RejectsCoreDefinitions(ThreatLevel threat)
    {
        var monster = NewDefinition("Core monster", threat);
        monster.IsCore = true;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.AddMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        Assert.IsFalse(_context.Monsters.Any());
    }

    [TestMethod]
    public void AddMonster_PersistsEliteMonster()
    {
        // Arrange
        var monster = CreateMonster("Elite Goblin", ThreatLevel.Elite, DamageType.Martial, TestMonsterType.Elite);

        // Act
        _monsterDao.AddMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.IsInstanceOfType<EliteMonster>(persisted);
        AssertMonsterPropertiesAreEqual(monster, persisted);
    }

    [TestMethod]
    public void AddMonster_PersistsBossMonster()
    {
        // Arrange
        var monster = CreateMonster("Ancient Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);

        // Act
        _monsterDao.AddMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.IsInstanceOfType<BossMonster>(persisted);
        AssertMonsterPropertiesAreEqual(monster, persisted);
    }

    private static void AssertMonsterPropertiesAreEqual(Monster expected, Monster actual)
    {
        Assert.AreEqual(expected.Id, actual.Id);
        Assert.AreEqual(expected.Name, actual.Name);
        Assert.AreEqual(expected.Description, actual.Description);
        Assert.AreEqual(expected.Level, actual.Level);
        Assert.AreEqual(expected.ThreatLevel, actual.ThreatLevel);
        Assert.AreEqual(expected.MonsterType, actual.MonsterType);
        Assert.AreEqual(expected.Mythos, actual.Mythos);
        Assert.AreEqual(expected.CreatureFamily, actual.CreatureFamily);
        Assert.AreEqual(expected.DamageType, actual.DamageType);
        Assert.AreEqual(expected.IsCore, actual.IsCore);
    }

    [TestMethod]
    public void UpdateMonster_PersistsUpdatedProperties()
    {
        // Arrange
        var monster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        _monsterDao.AddMonster(monster);

        monster.Name = "Updated Goblin";
        monster.Description = "An updated monster description.";
        monster.Level = 5;
        monster.ThreatLevel = ThreatLevel.High;
        monster.DamageType = DamageType.Magical;

        // Act
        _monsterDao.UpdateMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Single(m => m.Id == monster.Id);

        // Assert
        AssertMonsterPropertiesAreEqual(monster, persisted);
    }

    [TestMethod]
    public void UpdateMonster_RejectsPromotionToCore()
    {
        var monster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        _monsterDao.AddMonster(monster);
        int id = monster.Id;

        monster.IsCore = true;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.UpdateMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters.Single(m => m.Id == id);
        Assert.IsFalse(persisted.IsCore);
        Assert.AreEqual("Goblin", persisted.Name);
    }

    [TestMethod]
    public void UpdateMonster_PersistsUpdatedSkills()
    {
        // Arrange
        var monster = CreateMonster("Goblin", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        var originalSkill = CreateSkill("Power Strike", TestSkillType.Martial);
        monster.Skills = [originalSkill];

        _monsterDao.AddMonster(monster);

        var updatedSkill = CreateSkill("Whirlwind", TestSkillType.Ultimate);
        monster.Skills = [updatedSkill];

        // Act
        _monsterDao.UpdateMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Include(m => m.Skills)
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.AreEqual(1, persisted.Skills.Count);
        Assert.AreEqual(updatedSkill.Name, persisted.Skills.Single().Name);

        var persistedOriginalSkill = _context.Skills
            .Single(s => s.Id == originalSkill.Id);

        Assert.IsNull(persistedOriginalSkill.MonsterId);
    }

    [TestMethod]
    public void UpdateMonster_PersistsUpdatedTreasure()
    {
        // Arrange
        var monster = CreateMonster("Treasure Guardian", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);

        var originalTreasure = CreateItem("Old Sword", 3, 10, TestItemType.Weapon);
        monster.SetLoot(originalTreasure);

        _monsterDao.AddMonster(monster);

        var updatedTreasure = CreateItem("New Sword", 10, 25, TestItemType.Weapon);
        monster.SetLoot(updatedTreasure);

        // Act
        _monsterDao.UpdateMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Include(m => m.Treasure)
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.IsNotNull(persisted.Treasure);
        Assert.AreEqual(updatedTreasure.Name, persisted.Treasure.Name);
        Assert.AreEqual(updatedTreasure.Id, persisted.Treasure.Id);
    }

    [TestMethod]
    public void UpdateMonster_PersistsUpdatedRoom()
    {
        // Arrange
        var originalRoom = CreateRoom("Original Room");
        var updatedRoom = CreateRoom("Updated Room");

        _context.Rooms.AddRange(originalRoom, updatedRoom);
        _context.SaveChanges();

        var monster = CreateMonster("Cave Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);
        monster.Room = originalRoom;
        monster.RoomId = originalRoom.Id;

        _monsterDao.AddMonster(monster);

        monster.Room = updatedRoom;
        monster.RoomId = updatedRoom.Id;

        // Act
        _monsterDao.UpdateMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Include(m => m.Room)
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.IsNotNull(persisted.Room);
        Assert.AreEqual(updatedRoom.Id, persisted.Room.Id);
        Assert.AreEqual(updatedRoom.Name, persisted.Room.Name);
        Assert.AreEqual(updatedRoom.Id, persisted.RoomId);
    }

    [TestMethod]
    public void UpdateMonster_PersistsEliteMonsterProperties()
    {
        // Arrange
        var monster = CreateMonster("Elite Goblin", ThreatLevel.Elite, DamageType.Martial, TestMonsterType.Elite);
        _monsterDao.AddMonster(monster);

        monster.Name = "Updated Elite Goblin";
        monster.Level = 10;
        monster.Description = "An updated elite monster description.";
        monster.DamageType = DamageType.Hybrid;

        // Act
        _monsterDao.UpdateMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.IsInstanceOfType<EliteMonster>(persisted);
        AssertMonsterPropertiesAreEqual(monster, persisted);
    }

    [TestMethod]
    public void UpdateMonster_PersistsBossMonsterProperties()
    {
        // Arrange
        var monster = CreateMonster("Ancient Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);
        _monsterDao.AddMonster(monster);

        monster.Name = "Updated Ancient Dragon";
        monster.Level = 25;
        monster.Description = "An updated boss monster description.";
        monster.DamageType = DamageType.Hybrid;

        // Act
        _monsterDao.UpdateMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters
            .Single(m => m.Id == monster.Id);

        // Assert
        Assert.IsInstanceOfType<BossMonster>(persisted);
        AssertMonsterPropertiesAreEqual(monster, persisted);
    }

    [TestMethod]
    public void DeleteMonster_RemovesNonCoreMonster()
    {
        // Arrange
        var monster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        _monsterDao.AddMonster(monster);

        // Act
        _monsterDao.DeleteMonster(monster);

        _context.ChangeTracker.Clear();

        // Assert
        Assert.IsFalse(_context.Monsters.Any(m => m.Id == monster.Id));
    }

    [TestMethod]
    public void DeleteMonster_ThrowsWhenMonsterIsCore()
    {
        // Arrange
        var monster = CreateMonster("Core Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        monster.IsCore = true;

        SeedCoreMonster(monster);

        // Act
        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.DeleteMonster(monster));

        _context.ChangeTracker.Clear();

        // Assert
        Assert.IsTrue(_context.Monsters.Any(m => m.Id == monster.Id));
    }

    [TestMethod]
    public void DeleteMonster_PreservesAssociatedSkills()
    {
        // Arrange
        var monster = CreateMonster("Goblin Warrior", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        var skill1 = CreateSkill("Power Strike", TestSkillType.Martial);
        var skill2 = CreateSkill("Whirlwind", TestSkillType.Ultimate);

        monster.Skills = [skill1, skill2];

        _monsterDao.AddMonster(monster);

        // Act
        _monsterDao.DeleteMonster(monster);

        _context.ChangeTracker.Clear();

        var persistedSkills = _context.Skills
            .Where(s => s.Id == skill1.Id || s.Id == skill2.Id)
            .ToList();

        // Assert
        Assert.AreEqual(2, persistedSkills.Count);
        Assert.IsTrue(persistedSkills.All(s => s.MonsterId == null));
    }

    [TestMethod]
    public void DeleteMonster_PreservesAssociatedTreasure()
    {
        // Arrange
        var monster = CreateMonster("Treasure Guardian", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);
        var treasure = CreateItem("Guardian's Sword", 10, 20, TestItemType.Weapon);

        monster.SetLoot(treasure);

        _monsterDao.AddMonster(monster);

        // Act
        _monsterDao.DeleteMonster(monster);

        _context.ChangeTracker.Clear();

        var persistedTreasure = _context.Items
            .Single(i => i.Id == treasure.Id);

        // Assert
        Assert.AreEqual(treasure.Name, persistedTreasure.Name);
        Assert.AreEqual(treasure.Id, persistedTreasure.Id);
    }

    [TestMethod]
    public void DeleteMonster_ClearsTreasureMonsterAssociation()
    {
        // Arrange
        var monster = CreateMonster("Treasure Guardian", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);
        var treasure = CreateItem("Guardian's Sword", 10, 20, TestItemType.Weapon);

        monster.SetLoot(treasure);
        _monsterDao.AddMonster(monster);

        // Act
        _monsterDao.DeleteMonster(monster);
        _context.ChangeTracker.Clear();

        var persistedTreasure = _context.Items.Include(i => i.Monster)
            .Single(i => i.Id == treasure.Id);

        // Assert
        Assert.IsNull(persistedTreasure.MonsterId);
        Assert.IsNull(persistedTreasure.Monster);
    }

    [TestMethod]
    public void DeleteMonster_PreservesAssociatedRoom()
    {
        // Arrange
        var room = CreateRoom("Dragon's Lair");
        _context.Rooms.Add(room);
        _context.SaveChanges();

        var monster = CreateMonster("Cave Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);
        monster.Room = room;
        monster.RoomId = room.Id;

        _monsterDao.AddMonster(monster);

        // Act
        _monsterDao.DeleteMonster(monster);

        _context.ChangeTracker.Clear();

        var persistedRoom = _context.Rooms
            .Include(r => r.Monsters)
            .Single(r => r.Id == room.Id);

        // Assert
        Assert.AreEqual(room.Name, persistedRoom.Name);
        Assert.AreEqual(0, persistedRoom.Monsters.Count);
    }

    [TestMethod]
    public void GetAllMonsters_ReturnsAllMonsters()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);
        var monster3 = CreateMonster("Orc", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);
        _monsterDao.AddMonster(monster3);

        // Act
        var monsters = _monsterDao.GetAllMonsters();

        // Assert
        Assert.AreEqual(3, monsters.Count);
        CollectionAssert.AreEquivalent(
            new[] { monster1.Id, monster2.Id, monster3.Id },
            monsters.Select(m => m.Id).ToArray());
    }

    [TestMethod]
    public void GetAllMonsters_IncludesCoreAndNonCoreMonsters()
    {
        // Arrange
        var coreMonster = CreateMonster("Core Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        coreMonster.IsCore = true;

        var nonCoreMonster =
            CreateMonster("Custom Goblin", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        SeedCoreMonster(coreMonster);
        _monsterDao.AddMonster(nonCoreMonster);

        // Act
        var monsters = _monsterDao.GetAllMonsters();

        // Assert
        Assert.AreEqual(2, monsters.Count);
        Assert.IsTrue(monsters.Any(m => m.Id == coreMonster.Id && m.IsCore));
        Assert.IsTrue(monsters.Any(m => m.Id == nonCoreMonster.Id && !m.IsCore));
    }

    [TestMethod]
    public void GetAllMonsters_IncludesDifferentMonsterTypes()
    {
        // Arrange
        var commonMonster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var eliteMonster = CreateMonster("Elite Goblin", ThreatLevel.Elite, DamageType.Martial, TestMonsterType.Elite);
        var bossMonster = CreateMonster("Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);

        _monsterDao.AddMonster(commonMonster);
        _monsterDao.AddMonster(eliteMonster);
        _monsterDao.AddMonster(bossMonster);

        // Act
        var monsters = _monsterDao.GetAllMonsters();

        // Assert
        Assert.AreEqual(3, monsters.Count);
        Assert.IsInstanceOfType<Monster>(monsters.Single(m => m.Id == commonMonster.Id));
        Assert.IsInstanceOfType<EliteMonster>(monsters.Single(m => m.Id == eliteMonster.Id));
        Assert.IsInstanceOfType<BossMonster>(monsters.Single(m => m.Id == bossMonster.Id));
    }

    [TestMethod]
    public void GetAllMonsters_ReturnsEmptyWhenNoMonstersExist()
    {
        // Act
        var monsters = _monsterDao.GetAllMonsters();

        // Assert
        Assert.AreEqual(0, monsters.Count);
    }

    [TestMethod]
    public void GetMonstersByName_ReturnsMatchingMonsters()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin Warrior", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Fire Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);
        var monster3 = CreateMonster("Forest Troll", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);
        _monsterDao.AddMonster(monster3);

        // Act
        var monsters = _monsterDao.GetMonstersByName("Dragon");

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(monster2.Id, monsters.Single().Id);
    }

    [TestMethod]
    public void GetMonstersByName_IsCaseInsensitive()
    {
        // Arrange
        var monster = CreateMonster("Fire Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);
        _monsterDao.AddMonster(monster);

        // Act
        var monsters = _monsterDao.GetMonstersByName("fIrE dRaGoN");

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(monster.Id, monsters.Single().Id);
    }

    [TestMethod]
    public void GetMonstersByName_ReturnsPartialMatches()
    {
        // Arrange
        var monster = CreateMonster("Goblin Warrior", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);
        _monsterDao.AddMonster(monster);

        // Act
        var monsters = _monsterDao.GetMonstersByName("War");

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(monster.Id, monsters.Single().Id);
    }

    [TestMethod]
    public void GetMonstersByName_ReturnsMultipleMatches()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin Warrior", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Goblin Archer", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var monster3 = CreateMonster("Forest Troll", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);
        _monsterDao.AddMonster(monster3);

        // Act
        var monsters = _monsterDao.GetMonstersByName("Goblin");

        // Assert
        Assert.AreEqual(2, monsters.Count);
        CollectionAssert.AreEquivalent(
            new[] { monster1.Id, monster2.Id },
            monsters.Select(m => m.Id).ToArray());
    }

    [TestMethod]
    public void GetMonstersByName_ReturnsEmptyWhenNoMatches()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin Warrior", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Fire Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);

        // Act
        var monsters = _monsterDao.GetMonstersByName("Skeleton");

        // Assert
        Assert.AreEqual(0, monsters.Count);
    }

    [TestMethod]
    public void GetAllNonCoreMonsters_ReturnsOnlyNonCoreMonsters()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);
        var monster3 = CreateMonster("Core Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);

        monster3.IsCore = true;

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);
        SeedCoreMonster(monster3);

        // Act
        var monsters = _monsterDao.GetAllNonCoreMonsters();

        // Assert
        Assert.AreEqual(2, monsters.Count);
        Assert.IsTrue(monsters.All(m => !m.IsCore));

        CollectionAssert.AreEquivalent(
            new[] { monster1.Id, monster2.Id },
            monsters.Select(m => m.Id).ToArray());
    }

    [TestMethod]
    public void GetAllNonCoreMonsters_ExcludesCoreMonsters()
    {
        // Arrange
        var coreMonster1 = CreateMonster("Core Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var coreMonster2 = CreateMonster("Core Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);

        coreMonster1.IsCore = true;
        coreMonster2.IsCore = true;

        var nonCoreMonster =
            CreateMonster("Custom Troll", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        SeedCoreMonster(coreMonster1);
        SeedCoreMonster(coreMonster2);
        _monsterDao.AddMonster(nonCoreMonster);

        // Act
        var monsters = _monsterDao.GetAllNonCoreMonsters();

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(nonCoreMonster.Id, monsters.Single().Id);
        Assert.IsFalse(monsters.Single().IsCore);
    }

    [TestMethod]
    public void GetAllNonCoreMonsters_ReturnsEmptyWhenNoNonCoreMonstersExist()
    {
        // Arrange
        var coreMonster1 = CreateMonster("Core Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var coreMonster2 = CreateMonster("Core Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);

        coreMonster1.IsCore = true;
        coreMonster2.IsCore = true;

        SeedCoreMonster(coreMonster1);
        SeedCoreMonster(coreMonster2);

        // Act
        var monsters = _monsterDao.GetAllNonCoreMonsters();

        // Assert
        Assert.AreEqual(0, monsters.Count);
    }

    [TestMethod]
    public void GetMonstersByThreatLevel_ReturnsOnlyMatchingThreatLevel()
    {
        // Arrange
        var lowMonster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var mediumMonster = CreateMonster("Troll", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);
        var highMonster = CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);

        _monsterDao.AddMonster(lowMonster);
        _monsterDao.AddMonster(mediumMonster);
        _monsterDao.AddMonster(highMonster);

        // Act
        var monsters = _monsterDao.GetMonstersByThreatLevel(ThreatLevel.Medium);

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(mediumMonster.Id, monsters.Single().Id);
        Assert.AreEqual(ThreatLevel.Medium, monsters.Single().ThreatLevel);
    }

    [TestMethod]
    public void GetMonstersByThreatLevel_ReturnsMultipleMatchingMonsters()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);
        var monster3 = CreateMonster("Troll", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);
        _monsterDao.AddMonster(monster3);

        // Act
        var monsters = _monsterDao.GetMonstersByThreatLevel(ThreatLevel.High);

        // Assert
        Assert.AreEqual(2, monsters.Count);
        Assert.IsTrue(monsters.All(m => m.ThreatLevel == ThreatLevel.High));
        CollectionAssert.AreEquivalent(
            new[] { monster1.Id, monster2.Id },
            monsters.Select(m => m.Id).ToArray());
    }

    [TestMethod]
    public void GetMonstersByThreatLevel_ReturnsEmptyWhenNoMatches()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);

        // Act
        var monsters = _monsterDao.GetMonstersByThreatLevel(ThreatLevel.Boss);

        // Assert
        Assert.AreEqual(0, monsters.Count);
    }

    [TestMethod]
    public void GetMonstersByDamageType_ReturnsOnlyMatchingDamageType()
    {
        // Arrange
        var martialMonster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var magicalMonster = CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);
        var hybridMonster = CreateMonster("Chimera", ThreatLevel.Elite, DamageType.Hybrid, TestMonsterType.Elite);

        _monsterDao.AddMonster(martialMonster);
        _monsterDao.AddMonster(magicalMonster);
        _monsterDao.AddMonster(hybridMonster);

        // Act
        var monsters = _monsterDao.GetMonstersByDamageType(DamageType.Magical);

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(magicalMonster.Id, monsters.Single().Id);
        Assert.AreEqual(DamageType.Magical, monsters.Single().DamageType);
    }

    [TestMethod]
    public void GetMonstersByDamageType_ReturnsMultipleMatchingMonsters()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);
        var monster3 = CreateMonster("Lich", ThreatLevel.Elite, DamageType.Magical, TestMonsterType.Elite);

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);
        _monsterDao.AddMonster(monster3);

        // Act
        var monsters = _monsterDao.GetMonstersByDamageType(DamageType.Magical);

        // Assert
        Assert.AreEqual(2, monsters.Count);
        Assert.IsTrue(monsters.All(m => m.DamageType == DamageType.Magical));
        CollectionAssert.AreEquivalent(
            new[] { monster2.Id, monster3.Id },
            monsters.Select(m => m.Id).ToArray());
    }

    [TestMethod]
    public void GetMonstersByDamageType_ReturnsEmptyWhenNoMatches()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);

        // Act
        var monsters = _monsterDao.GetMonstersByDamageType(DamageType.Hybrid);

        // Assert
        Assert.AreEqual(0, monsters.Count);
    }

    [TestMethod]
    public void GetNonBossMonstersByMaxLevel_ReturnsMonstersAtOrBelowLevel()
    {
        // Arrange
        var lowMonster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var mediumMonster = CreateMonster("Troll", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);
        lowMonster.Level = 2;
        mediumMonster.Level = 5;

        _monsterDao.AddMonster(lowMonster);
        _monsterDao.AddMonster(mediumMonster);

        // Act
        var monsters = _monsterDao.GetNonBossMonstersByMaxLevel(5);

        // Assert
        Assert.AreEqual(2, monsters.Count);
        Assert.IsTrue(monsters.All(m => m.Level <= 5));
        CollectionAssert.AreEquivalent(
            new[] { lowMonster.Id, mediumMonster.Id },
            monsters.Select(m => m.Id).ToArray());
    }

    [TestMethod]
    public void GetNonBossMonstersByMaxLevel_ExcludesMonstersAboveLevel()
    {
        // Arrange
        var eligibleMonster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var highLevelMonster = CreateMonster("Troll", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);
        eligibleMonster.Level = 3;
        highLevelMonster.Level = 8;

        _monsterDao.AddMonster(eligibleMonster);
        _monsterDao.AddMonster(highLevelMonster);

        // Act
        var monsters = _monsterDao.GetNonBossMonstersByMaxLevel(5);

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(eligibleMonster.Id, monsters.Single().Id);
        Assert.IsTrue(monsters.All(m => m.Level <= 5));
    }

    [TestMethod]
    public void GetNonBossMonstersByMaxLevel_ExcludesBossMonsters()
    {
        // Arrange
        var commonMonster = CreateMonster("Goblin", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        var bossMonster = CreateMonster("Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);
        commonMonster.Level = 5;
        bossMonster.Level = 3;

        _monsterDao.AddMonster(commonMonster);
        _monsterDao.AddMonster(bossMonster);

        // Act
        var monsters = _monsterDao.GetNonBossMonstersByMaxLevel(5);

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(commonMonster.Id, monsters.Single().Id);
        Assert.IsFalse(monsters.Any(m => m.ThreatLevel == ThreatLevel.Boss));
    }

    [TestMethod]
    public void GetNonBossMonstersByMaxLevel_ThrowsWhenLevelIsZero()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterDao.GetNonBossMonstersByMaxLevel(0));
    }

    [TestMethod]
    public void GetNonBossMonstersByMaxLevel_ThrowsWhenLevelIsNegative()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterDao.GetNonBossMonstersByMaxLevel(-1));
    }

    [TestMethod]
    public void GetNonBossMonstersByMaxLevel_ReturnsEmptyWhenNoMatches()
    {
        // Arrange
        var highLevelMonster = CreateMonster("Troll", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);
        var bossMonster = CreateMonster("Dragon", ThreatLevel.Boss, DamageType.Magical, TestMonsterType.Boss);
        highLevelMonster.Level = 8;
        bossMonster.Level = 3;

        _monsterDao.AddMonster(highLevelMonster);
        _monsterDao.AddMonster(bossMonster);

        // Act
        var monsters = _monsterDao.GetNonBossMonstersByMaxLevel(5);

        // Assert
        Assert.AreEqual(0, monsters.Count);
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndThreatLevel_ReturnsMatchingMonsters()
    {
        // Arrange
        var monster1 = CreateMonster("Goblin", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);
        var monster2 = CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);
        var monster3 = CreateMonster("Troll", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        monster1.Level = 3;
        monster2.Level = 5;
        monster3.Level = 4;

        _monsterDao.AddMonster(monster1);
        _monsterDao.AddMonster(monster2);
        _monsterDao.AddMonster(monster3);

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndThreatLevel(5, ThreatLevel.High);

        // Assert
        Assert.AreEqual(2, monsters.Count);
        Assert.IsTrue(monsters.All(m => m is { Level: <= 5, ThreatLevel: ThreatLevel.High }));
        CollectionAssert.AreEquivalent(
            new[] { monster1.Id, monster2.Id },
            monsters.Select(m => m.Id).ToArray());
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndThreatLevel_ExcludesMonstersAboveLevel()
    {
        // Arrange
        var eligibleMonster = CreateMonster("Goblin", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);
        var highLevelMonster =
            CreateMonster("Fire Drake", ThreatLevel.High, DamageType.Magical, TestMonsterType.Common);

        eligibleMonster.Level = 3;
        highLevelMonster.Level = 8;

        _monsterDao.AddMonster(eligibleMonster);
        _monsterDao.AddMonster(highLevelMonster);

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndThreatLevel(5, ThreatLevel.High);

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(eligibleMonster.Id, monsters.Single().Id);
        Assert.IsTrue(monsters.All(m => m.Level <= 5));
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndThreatLevel_ExcludesOtherThreatLevels()
    {
        // Arrange
        var matchingMonster = CreateMonster("Goblin", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);
        var differentThreatMonster =
            CreateMonster("Troll", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        matchingMonster.Level = 4;
        differentThreatMonster.Level = 3;

        _monsterDao.AddMonster(matchingMonster);
        _monsterDao.AddMonster(differentThreatMonster);

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndThreatLevel(5, ThreatLevel.High);

        // Assert
        Assert.AreEqual(1, monsters.Count);
        Assert.AreEqual(matchingMonster.Id, monsters.Single().Id);
        Assert.IsTrue(monsters.All(m => m.ThreatLevel == ThreatLevel.High));
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndThreatLevel_ReturnsEmptyWhenNoMatches()
    {
        // Arrange
        var highLevelMonster = CreateMonster("Goblin", ThreatLevel.High, DamageType.Martial, TestMonsterType.Common);
        var differentThreatMonster =
            CreateMonster("Troll", ThreatLevel.Medium, DamageType.Martial, TestMonsterType.Common);

        highLevelMonster.Level = 8;
        differentThreatMonster.Level = 3;

        _monsterDao.AddMonster(highLevelMonster);
        _monsterDao.AddMonster(differentThreatMonster);

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndThreatLevel(5, ThreatLevel.High);

        // Assert
        Assert.AreEqual(0, monsters.Count);
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndThreatLevel_ThrowsWhenLevelIsZero()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterDao.GetMonstersByMaxLevelAndThreatLevel(0, ThreatLevel.High));
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndThreatLevel_ThrowsWhenLevelIsNegative()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterDao.GetMonstersByMaxLevelAndThreatLevel(-1, ThreatLevel.High));
    }

    [TestMethod]
    public void AddMonster_DoesNotPersistRuntimeCombatProperties()
    {
        var monster = CreateMonster("Runtime Test Monster", ThreatLevel.Low, DamageType.Martial,
            TestMonsterType.Common);

        monster.MaxHealth = 250;
        monster.CurrentHealth = 150;
        monster.AttackPower = 50M;
        monster.DefensePower = 30M;
        monster.Resistance = 20M;
        monster.AggressionLevel = 5M;

        _monsterDao.AddMonster(monster);

        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters.Single(m => m.Id == monster.Id);

        AssertMonsterPropertiesAreEqual(monster, persisted);

        Assert.AreEqual(0, persisted.MaxHealth);
        Assert.AreEqual(0, persisted.CurrentHealth);
        Assert.AreEqual(0M, persisted.AttackPower);
        Assert.AreEqual(0M, persisted.DefensePower);
        Assert.AreEqual(0M, persisted.Resistance);
        Assert.AreEqual(0M, persisted.AggressionLevel);
    }

    #region Core protection, validation and relationship regression tests

    private static Monster NewDefinition(string name, ThreatLevel threat = ThreatLevel.Low)
    {
        var monster = MonsterDefinitionRules.Create(threat);
        monster.Name = name;
        monster.Description = $"Definition for {name}.";
        monster.Level = 1;
        monster.DamageType = DamageType.Martial;
        monster.Mythos = MythosType.Primordial;
        monster.CreatureFamily = CreatureFamily.Beast;
        return monster;
    }

    private void SeedCoreMonster(Monster monster)
    {
        Assert.IsTrue(monster.IsCore, "The fixture must be marked as core.");
        // Trusted initialization bypasses the administrative DAO.
        _context.Monsters.Add(monster);
        _context.SaveChanges();
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void UpdateMonster_CoreDefinition_RejectsChanges(ThreatLevel threat)
    {
        var monster = NewDefinition("Core monster", threat);
        monster.IsCore = true;
        SeedCoreMonster(monster);
        int id = monster.Id;

        monster.Name = "Unauthorized rename";
        monster.Level = 8;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.UpdateMonster(monster));

        // A subsequent legitimate save must not flush the rejected mutation.
        _monsterDao.AddMonster(NewDefinition("Custom monster"));
        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters.Single(m => m.Id == id);
        Assert.AreEqual("Core monster", persisted.Name);
        Assert.AreEqual(1, persisted.Level);
        Assert.IsTrue(persisted.IsCore);
        Assert.IsTrue(_context.Monsters.Any(m => m.Name == "Custom monster"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UpdateMonster_CoreFlagCleared_RejectsTrackedAndDetachedBypass(bool tracked)
    {
        var monster = NewDefinition("Protected monster");
        monster.IsCore = true;
        SeedCoreMonster(monster);
        int id = monster.Id;

        if (!tracked)
            _context.ChangeTracker.Clear();

        monster.IsCore = false;
        monster.Name = "Unauthorized rename";

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.UpdateMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        var persisted = _context.Monsters.Single(m => m.Id == id);

        Assert.IsTrue(persisted.IsCore);
        Assert.AreEqual("Protected monster", persisted.Name);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteMonster_CoreFlagCleared_RejectsTrackedAndDetachedBypass(bool tracked)
    {
        var monster = NewDefinition("Protected monster");
        monster.IsCore = true;
        SeedCoreMonster(monster);
        int id = monster.Id;

        if (!tracked)
            _context.ChangeTracker.Clear();

        monster.IsCore = false;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.DeleteMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.IsTrue(_context.Monsters.Single(m => m.Id == id).IsCore);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void AddMonster_InvalidLevel_RejectsDefinition(int level)
    {
        var monster = NewDefinition("Invalid level");
        monster.Level = level;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterDao.AddMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.IsFalse(_context.Monsters.Any());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void UpdateMonster_InvalidLevel_PreservesPersistedLevel(int level)
    {
        var monster = NewDefinition("Custom monster");
        _monsterDao.AddMonster(monster);
        int id = monster.Id;
        monster.Level = level;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _monsterDao.UpdateMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.AreEqual(1, _context.Monsters.Single(m => m.Id == id).Level);
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low, ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Low, ThreatLevel.Boss)]
    [DataRow(ThreatLevel.Elite, ThreatLevel.Boss)]
    [DataRow(ThreatLevel.Boss, ThreatLevel.Low)]
    public void UpdateMonster_DifferentConcreteType_RejectsReplacement(ThreatLevel originalThreat,
        ThreatLevel replacementThreat)
    {
        var original = NewDefinition("Original monster", originalThreat);
        _monsterDao.AddMonster(original);
        int id = original.Id;
        _context.ChangeTracker.Clear();

        var replacement = NewDefinition("Replacement monster", replacementThreat);
        replacement.Id = id;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.UpdateMonster(replacement));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persisted = _context.Monsters.Single(m => m.Id == id);
        Assert.AreEqual(original.GetType(), persisted.GetType());
        Assert.AreEqual(originalThreat, persisted.ThreatLevel);
        Assert.AreEqual("Original monster", persisted.Name);
    }

    [TestMethod]
    public void UpdateMonster_IncompatibleThreatLevel_RejectsChange()
    {
        var monster = NewDefinition("Common monster");
        _monsterDao.AddMonster(monster);
        int id = monster.Id;
        monster.ThreatLevel = ThreatLevel.Boss;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.UpdateMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        var persisted = _context.Monsters.Single(m => m.Id == id);
        Assert.AreEqual(ThreatLevel.Low, persisted.ThreatLevel);
        Assert.AreEqual(nameof(Monster), persisted.MonsterType);
    }

    [TestMethod]
    public void AddMonster_RejectsUnrelatedPendingCoreMutation()
    {
        var core = NewDefinition("Core monster");
        core.IsCore = true;
        SeedCoreMonster(core);
        int id = core.Id;

        core.Name = "Unauthorized rename";

        Assert.ThrowsException<InvalidOperationException>(() =>
            _monsterDao.AddMonster(NewDefinition("Custom monster")));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.AreEqual("Core monster", _context.Monsters.Single(m => m.Id == id).Name);
        Assert.AreEqual(1, _context.Monsters.Count());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteMonster_AssignedCoreSkill_RejectsDeletion(bool loadRelationship)
    {
        var monster = NewDefinition("Custom monster");
        var skill = CreateSkill("Core skill", TestSkillType.Martial);
        skill.IsCore = true;
        monster.Skills.Add(skill);

        // Seed this relationship through trusted initialization.
        _context.Monsters.Add(monster);
        _context.SaveChanges();
        int id = monster.Id;
        int skillId = skill.Id;
        _context.ChangeTracker.Clear();

        IQueryable<Monster> query = _context.Monsters;
        if (loadRelationship)
            query = query.Include(m => m.Skills);

        var selected = query.Single(m => m.Id == id);
        Assert.AreEqual(loadRelationship, _context.Entry(selected).Collection(m => m.Skills).IsLoaded);

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.DeleteMonster(selected));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.IsTrue(_context.Monsters.Any(m => m.Id == id));
        var persisted = _context.Skills.Single(s => s.Id == skillId);
        Assert.IsTrue(persisted.IsCore);
        Assert.AreEqual(id, persisted.MonsterId);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteMonster_AssignedCoreTreasure_RejectsDeletion(bool loadRelationship)
    {
        var monster = NewDefinition("Custom monster");
        var treasure = CreateItem("Core sword", 1, 10, TestItemType.Weapon);
        treasure.IsCore = true;
        monster.SetLoot(treasure);

        _context.Monsters.Add(monster);
        _context.SaveChanges();
        int id = monster.Id;
        int treasureId = treasure.Id;
        _context.ChangeTracker.Clear();

        IQueryable<Monster> query = _context.Monsters;
        if (loadRelationship)
            query = query.Include(m => m.Treasure);

        var selected = query.Single(m => m.Id == id);
        Assert.AreEqual(loadRelationship, _context.Entry(selected).Reference(m => m.Treasure).IsLoaded);

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.DeleteMonster(selected));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.IsTrue(_context.Monsters.Any(m => m.Id == id));
        var persisted = _context.Items.Single(i => i.Id == treasureId);
        Assert.IsTrue(persisted.IsCore);
        Assert.AreEqual(id, persisted.MonsterId);
    }

    [TestMethod]
    public void UpdateMonster_RemovingCoreSkill_RejectsRelationshipChange()
    {
        var monster = NewDefinition("Custom monster");
        var skill = CreateSkill("Core skill", TestSkillType.Martial);
        skill.IsCore = true;
        monster.Skills.Add(skill);
        _context.Monsters.Add(monster);
        _context.SaveChanges();
        int id = monster.Id;
        int skillId = skill.Id;

        monster.Skills.Remove(skill);

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.UpdateMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.AreEqual(id, _context.Skills.Single(s => s.Id == skillId).MonsterId);
    }

    [TestMethod]
    public void UpdateMonster_RemovingCoreTreasure_RejectsRelationshipChange()
    {
        var monster = NewDefinition("Custom monster");
        var treasure = CreateItem("Core sword", 1, 10, TestItemType.Weapon);
        treasure.IsCore = true;
        monster.SetLoot(treasure);
        _context.Monsters.Add(monster);
        _context.SaveChanges();
        int id = monster.Id;
        int treasureId = treasure.Id;

        monster.Treasure = null;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.UpdateMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.AreEqual(id, _context.Items.Single(i => i.Id == treasureId).MonsterId);
    }

    [TestMethod]
    public void GetAllNonCoreMonsters_LoadsRelationships()
    {
        var monster = NewDefinition("Custom monster");
        var skill = CreateSkill("Custom skill", TestSkillType.Martial);
        var treasure = CreateItem("Custom sword", 1, 10, TestItemType.Weapon);
        var room = CreateRoom("Test room");
        monster.Skills.Add(skill);
        monster.SetLoot(treasure);
        monster.Room = room;

        _monsterDao.AddMonster(monster);
        _context.ChangeTracker.Clear();

        var persisted = _monsterDao.GetAllNonCoreMonsters().Single();

        Assert.IsTrue(_context.Entry(persisted).Collection(m => m.Skills).IsLoaded);
        Assert.IsTrue(_context.Entry(persisted).Reference(m => m.Treasure).IsLoaded);
        Assert.IsTrue(_context.Entry(persisted).Reference(m => m.Room).IsLoaded);
        Assert.AreEqual(skill.Id, persisted.Skills.Single().Id);
        Assert.AreEqual(treasure.Id, persisted.Treasure!.Id);
        Assert.AreEqual(room.Id, persisted.Room!.Id);
    }

    [TestMethod]
    public void GenerationQueries_IncludeCoreAndCustomDefinitions_WithoutTracking()
    {
        var core = NewDefinition("Core monster");
        core.IsCore = true;
        core.Mythos = MythosType.Sunborn;
        var custom = NewDefinition("Custom monster");
        SeedCoreMonster(core);
        _monsterDao.AddMonster(custom);
        _context.ChangeTracker.Clear();

        var nonBoss = _monsterDao.GetNonBossMonstersByMaxLevel(1);
        var matchingThreat = _monsterDao.GetMonstersByMaxLevelAndThreatLevel(1, ThreatLevel.Low);
        var expected = new[] { core.Id, custom.Id };

        CollectionAssert.AreEquivalent(expected, nonBoss.Select(m => m.Id).ToArray());
        CollectionAssert.AreEquivalent(expected, matchingThreat.Select(m => m.Id).ToArray());
        Assert.IsFalse(_context.ChangeTracker.Entries<Monster>().Any());
    }

    [TestMethod]
    public void DeleteMonster_UnloadedNonCoreRelationships_PreservesDependents()
    {
        var monster = NewDefinition("Custom monster");
        var skill = CreateSkill("Custom skill", TestSkillType.Martial);
        var treasure = CreateItem("Custom sword", 1, 10, TestItemType.Weapon);
        monster.Skills.Add(skill);
        monster.SetLoot(treasure);
        _monsterDao.AddMonster(monster);
        int id = monster.Id;
        int skillId = skill.Id;
        int treasureId = treasure.Id;
        _context.ChangeTracker.Clear();

        var selected = _context.Monsters.Single(m => m.Id == id);
        Assert.IsFalse(_context.Entry(selected).Collection(m => m.Skills).IsLoaded);
        Assert.IsFalse(_context.Entry(selected).Reference(m => m.Treasure).IsLoaded);

        _monsterDao.DeleteMonster(selected);
        _context.ChangeTracker.Clear();

        Assert.IsFalse(_context.Monsters.Any(m => m.Id == id));
        Assert.IsNull(_context.Skills.Single(s => s.Id == skillId).MonsterId);
        Assert.IsNull(_context.Items.Single(i => i.Id == treasureId).MonsterId);
    }

    [TestMethod]
    public void AddMonster_IncompatibleThreatLevel_RejectsDefinition()
    {
        var monster = NewDefinition("Common monster");
        monster.ThreatLevel = ThreatLevel.Boss;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.AddMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.IsFalse(_context.Monsters.Any());
    }

    [TestMethod]
    public void UpdateMonster_MissingDefinition_RejectsUpdate()
    {
        var monster = NewDefinition("Missing monster");
        monster.Id = 999;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.UpdateMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.IsFalse(_context.Monsters.Any());
    }

    [TestMethod]
    public void DeleteMonster_MissingDefinition_RejectsDeletion()
    {
        var monster = NewDefinition("Missing monster");
        monster.Id = 999;

        Assert.ThrowsException<InvalidOperationException>(() => _monsterDao.DeleteMonster(monster));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Assert.IsFalse(_context.Monsters.Any());
    }

    #endregion


    #region Dungeon generation queries

    private static CreatureFamily GetAlternativeCreatureFamily()
    {
        return Enum.GetValues<CreatureFamily>()
            .First(family => family != CreatureFamily.Beast);
    }

    private Monster CreateDungeonMonsterDefinition(string name, int level,
        ThreatLevel threat, MythosType mythos, CreatureFamily family, bool isCore = false)
    {
        var monster = NewDefinition(name, threat);

        monster.Level = level;
        monster.Mythos = mythos;
        monster.CreatureFamily = family;
        monster.IsCore = isCore;

        if (isCore)
            SeedCoreMonster(monster);
        else
            _monsterDao.AddMonster(monster);

        return monster;
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndFamily_ReturnsMatchingMonstersAtOrBelowLevel()
    {
        // Arrange
        var belowLevel = CreateDungeonMonsterDefinition(
            "Lower Level Beast", 3, ThreatLevel.Low, MythosType.Primordial, CreatureFamily.Beast);

        var exactLevel = CreateDungeonMonsterDefinition(
            "Exact Level Beast", MinimumDungeonLevel, ThreatLevel.High,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Higher Level Beast", MinimumDungeonLevel + 1, ThreatLevel.High,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Different Family", 4, ThreatLevel.Medium,
            MythosType.Primordial, GetAlternativeCreatureFamily());

        _context.ChangeTracker.Clear();

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndFamily(
            MinimumDungeonLevel, CreatureFamily.Beast);

        // Assert
        Assert.AreEqual(2, monsters.Count);

        CollectionAssert.AreEquivalent(
            new[] { belowLevel.Id, exactLevel.Id },
            monsters.Select(m => m.Id).ToArray());

        Assert.IsTrue(monsters.All(m => m.Level <= MinimumDungeonLevel));
        Assert.IsTrue(monsters.All(m => m.CreatureFamily == CreatureFamily.Beast));
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndFamily_DoesNotFilterByMythos()
    {
        // Arrange
        var primordial = CreateDungeonMonsterDefinition(
            "Primordial Beast", 10, ThreatLevel.Low, MythosType.Primordial, CreatureFamily.Beast);

        var sunborn = CreateDungeonMonsterDefinition(
            "Sunborn Beast", 10, ThreatLevel.Medium, MythosType.Sunborn, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Different Family", 10, ThreatLevel.Low, MythosType.Primordial, GetAlternativeCreatureFamily());

        _context.ChangeTracker.Clear();

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndFamily(10, CreatureFamily.Beast);

        // Assert
        Assert.AreEqual(2, monsters.Count);

        CollectionAssert.AreEquivalent(
            new[] { primordial.Id, sunborn.Id },
            monsters.Select(m => m.Id).ToArray());

        Assert.IsTrue(monsters.Any(m => m.Mythos == MythosType.Primordial));
        Assert.IsTrue(monsters.Any(m => m.Mythos == MythosType.Sunborn));
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndMythos_ReturnsMatchingMonstersAtOrBelowLevel()
    {
        // Arrange
        var belowLevel = CreateDungeonMonsterDefinition(
            "Lower Level Primordial", 3, ThreatLevel.Low,
            MythosType.Primordial, CreatureFamily.Beast);

        var exactLevel = CreateDungeonMonsterDefinition(
            "Exact Level Primordial", MinimumDungeonLevel, ThreatLevel.High,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Higher Level Primordial", MinimumDungeonLevel + 1, ThreatLevel.High,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Different Mythos", 4, ThreatLevel.Medium,
            MythosType.Sunborn, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndMythos(
            MinimumDungeonLevel, MythosType.Primordial);

        // Assert
        Assert.AreEqual(2, monsters.Count);

        CollectionAssert.AreEquivalent(
            new[] { belowLevel.Id, exactLevel.Id },
            monsters.Select(m => m.Id).ToArray());

        Assert.IsTrue(monsters.All(m => m.Level <= MinimumDungeonLevel));
        Assert.IsTrue(monsters.All(m => m.Mythos == MythosType.Primordial));
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndMythos_DoesNotFilterByCreatureFamily()
    {
        // Arrange
        var alternativeFamily = GetAlternativeCreatureFamily();

        var beast = CreateDungeonMonsterDefinition(
            "Primordial Beast", 10, ThreatLevel.Low, MythosType.Primordial, CreatureFamily.Beast);

        var otherFamily = CreateDungeonMonsterDefinition(
            "Other Primordial Family", 10, ThreatLevel.Medium, MythosType.Primordial, alternativeFamily);

        CreateDungeonMonsterDefinition(
            "Different Mythos", 10, ThreatLevel.Low, MythosType.Sunborn, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndMythos(10, MythosType.Primordial);

        // Assert
        Assert.AreEqual(2, monsters.Count);

        CollectionAssert.AreEquivalent(
            new[] { beast.Id, otherFamily.Id },
            monsters.Select(m => m.Id).ToArray());

        Assert.IsTrue(monsters.Any(m => m.CreatureFamily == CreatureFamily.Beast));
        Assert.IsTrue(monsters.Any(m => m.CreatureFamily == alternativeFamily));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DungeonGenerationQueries_IncludeAllThreatLevels(bool queryByMythos)
    {
        // Arrange
        var threats = new[]
        {
            ThreatLevel.Low,
            ThreatLevel.Medium,
            ThreatLevel.High,
            ThreatLevel.Elite,
            ThreatLevel.Boss
        };

        var expectedMonsters = new List<Monster>();

        foreach (var threat in threats)
        {
            expectedMonsters.Add(CreateDungeonMonsterDefinition(
                $"{threat} Monster", 10, threat, MythosType.Primordial, CreatureFamily.Beast));
        }

        _context.ChangeTracker.Clear();

        // Act
        var monsters = queryByMythos
            ? _monsterDao.GetMonstersByMaxLevelAndMythos(10, MythosType.Primordial)
            : _monsterDao.GetMonstersByMaxLevelAndFamily(10, CreatureFamily.Beast);

        // Assert
        Assert.AreEqual(threats.Length, monsters.Count);

        CollectionAssert.AreEquivalent(
            expectedMonsters.Select(m => m.Id).ToArray(),
            monsters.Select(m => m.Id).ToArray());

        CollectionAssert.AreEquivalent(
            threats,
            monsters.Select(m => m.ThreatLevel).ToArray());

        Assert.IsInstanceOfType<EliteMonster>(
            monsters.Single(m => m.ThreatLevel == ThreatLevel.Elite));

        Assert.IsInstanceOfType<BossMonster>(
            monsters.Single(m => m.ThreatLevel == ThreatLevel.Boss));

        Assert.IsTrue(
            monsters.Where(m => m.ThreatLevel is ThreatLevel.Low or ThreatLevel.Medium or ThreatLevel.High)
                .All(m => m.GetType() == typeof(Monster)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DungeonGenerationQueries_IncludeCoreAndCustomDefinitions(bool queryByMythos)
    {
        // Arrange
        var core = CreateDungeonMonsterDefinition(
            "Core Dungeon Monster", 10, ThreatLevel.Boss,
            MythosType.Primordial, CreatureFamily.Beast, isCore: true);

        var custom = CreateDungeonMonsterDefinition(
            "Custom Dungeon Monster", 10, ThreatLevel.Elite,
            MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var monsters = queryByMythos
            ? _monsterDao.GetMonstersByMaxLevelAndMythos(10, MythosType.Primordial)
            : _monsterDao.GetMonstersByMaxLevelAndFamily(10, CreatureFamily.Beast);

        // Assert
        Assert.AreEqual(2, monsters.Count);

        Assert.IsTrue(monsters.Any(m => m.Id == core.Id && m.IsCore));
        Assert.IsTrue(monsters.Any(m => m.Id == custom.Id && !m.IsCore));

        Assert.IsFalse(_context.ChangeTracker.Entries<Monster>().Any());
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndFamily_ReturnsEmptyWhenNoMatches()
    {
        // Arrange
        CreateDungeonMonsterDefinition(
            "Higher Level Beast", MinimumDungeonLevel + 1, ThreatLevel.High,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Different Family", MinimumDungeonLevel, ThreatLevel.Low,
            MythosType.Primordial, GetAlternativeCreatureFamily());

        _context.ChangeTracker.Clear();

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndFamily(
            MinimumDungeonLevel, CreatureFamily.Beast);

        // Assert
        Assert.IsNotNull(monsters);
        Assert.AreEqual(0, monsters.Count);
    }

    [TestMethod]
    public void GetMonstersByMaxLevelAndMythos_ReturnsEmptyWhenNoMatches()
    {
        // Arrange
        CreateDungeonMonsterDefinition(
            "Higher Level Primordial", MinimumDungeonLevel + 1, ThreatLevel.High,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Different Mythos", MinimumDungeonLevel, ThreatLevel.Low,
            MythosType.Sunborn, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var monsters = _monsterDao.GetMonstersByMaxLevelAndMythos(
            MinimumDungeonLevel, MythosType.Primordial);

        // Assert
        Assert.IsNotNull(monsters);
        Assert.AreEqual(0, monsters.Count);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DungeonGenerationQueries_EmptyDatabase_ReturnsEmptyCollection(bool queryByMythos)
    {
        // Act
        var monsters = queryByMythos
            ? _monsterDao.GetMonstersByMaxLevelAndMythos(10, MythosType.Primordial)
            : _monsterDao.GetMonstersByMaxLevelAndFamily(10, CreatureFamily.Beast);

        // Assert
        Assert.IsNotNull(monsters);
        Assert.AreEqual(0, monsters.Count);

        Assert.IsFalse(_context.ChangeTracker.Entries<Monster>().Any());
    }

    [TestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(MinimumDungeonLevel - 1)]
    public void GetMonstersByMaxLevelAndFamily_LevelBelowMinimum_ThrowsArgumentOutOfRangeException(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterDao.GetMonstersByMaxLevelAndFamily(level, CreatureFamily.Beast));

        Assert.AreEqual("level", exception.ParamName);
    }

    [TestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(MinimumDungeonLevel - 1)]
    public void GetMonstersByMaxLevelAndMythos_LevelBelowMinimum_ThrowsArgumentOutOfRangeException(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterDao.GetMonstersByMaxLevelAndMythos(level, MythosType.Primordial));

        Assert.AreEqual("level", exception.ParamName);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void GetMonstersByMaxLevelAndFamily_InvalidFamily_ThrowsArgumentOutOfRangeException(int family)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterDao.GetMonstersByMaxLevelAndFamily(10, (CreatureFamily)family));

        Assert.AreEqual("family", exception.ParamName);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void GetMonstersByMaxLevelAndMythos_InvalidMythos_ThrowsArgumentOutOfRangeException(int mythos)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterDao.GetMonstersByMaxLevelAndMythos(10, (MythosType)mythos));

        Assert.AreEqual("mythos", exception.ParamName);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DungeonGenerationQueries_ReturnsDetachedMonsterDefinitions(bool queryByMythos)
    {
        // Arrange
        var monster = CreateDungeonMonsterDefinition(
            "Dungeon Monster", 10, ThreatLevel.High, MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var monsters = queryByMythos
            ? _monsterDao.GetMonstersByMaxLevelAndMythos(10, MythosType.Primordial)
            : _monsterDao.GetMonstersByMaxLevelAndFamily(10, CreatureFamily.Beast);

        // Assert
        Assert.AreEqual(1, monsters.Count);

        var returnedMonster = monsters.Single();

        Assert.AreEqual(monster.Id, returnedMonster.Id);
        Assert.AreNotSame(monster, returnedMonster);

        Assert.AreEqual(EntityState.Detached, _context.Entry(returnedMonster).State);
        Assert.IsFalse(_context.ChangeTracker.Entries<Monster>().Any());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DungeonGenerationQueries_ModifyingReturnedDefinition_DoesNotPersistChanges(bool queryByMythos)
    {
        // Arrange
        var monster = CreateDungeonMonsterDefinition(
            "Original Dungeon Monster", 10, ThreatLevel.High, MythosType.Primordial, CreatureFamily.Beast);

        var monsterId = monster.Id;

        _context.ChangeTracker.Clear();

        var monsters = queryByMythos
            ? _monsterDao.GetMonstersByMaxLevelAndMythos(10, MythosType.Primordial)
            : _monsterDao.GetMonstersByMaxLevelAndFamily(10, CreatureFamily.Beast);

        var returnedMonster = monsters.Single();

        // Act - simulate accidental modification of a runtime template.
        returnedMonster.Name = "Modified Runtime Template";
        returnedMonster.Level = 20;
        returnedMonster.Mythos = MythosType.Sunborn;
        returnedMonster.CreatureFamily = GetAlternativeCreatureFamily();

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Assert
        var persisted = _context.Monsters.AsNoTracking()
            .Single(m => m.Id == monsterId);

        Assert.AreEqual("Original Dungeon Monster", persisted.Name);
        Assert.AreEqual(10, persisted.Level);
        Assert.AreEqual(ThreatLevel.High, persisted.ThreatLevel);
        Assert.AreEqual(MythosType.Primordial, persisted.Mythos);
        Assert.AreEqual(CreatureFamily.Beast, persisted.CreatureFamily);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DungeonGenerationQueries_RepeatedQueries_ReturnIndependentInstances(bool queryByMythos)
    {
        // Arrange
        var monster = CreateDungeonMonsterDefinition(
            "Dungeon Monster", 10, ThreatLevel.Low, MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var firstResult = queryByMythos
            ? _monsterDao.GetMonstersByMaxLevelAndMythos(10, MythosType.Primordial)
            : _monsterDao.GetMonstersByMaxLevelAndFamily(10, CreatureFamily.Beast);

        var secondResult = queryByMythos
            ? _monsterDao.GetMonstersByMaxLevelAndMythos(10, MythosType.Primordial)
            : _monsterDao.GetMonstersByMaxLevelAndFamily(10, CreatureFamily.Beast);

        // Assert
        Assert.AreNotSame(firstResult, secondResult);

        var firstMonster = firstResult.Single();
        var secondMonster = secondResult.Single();

        Assert.AreEqual(monster.Id, firstMonster.Id);
        Assert.AreEqual(monster.Id, secondMonster.Id);

        Assert.AreNotSame(firstMonster, secondMonster);

        firstMonster.Name = "Modified First Result";

        Assert.AreEqual("Dungeon Monster", secondMonster.Name);

        Assert.IsFalse(_context.ChangeTracker.Entries<Monster>().Any());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DungeonGenerationQueries_MaximumIntegerLevel_ReturnsAllMatchingDefinitions(bool queryByMythos)
    {
        // Arrange
        var lowerLevel = CreateDungeonMonsterDefinition(
            "Low Level Monster", 1, ThreatLevel.Low, MythosType.Primordial, CreatureFamily.Beast);

        var higherLevel = CreateDungeonMonsterDefinition(
            "High Level Monster", 100, ThreatLevel.Boss, MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var monsters = queryByMythos
            ? _monsterDao.GetMonstersByMaxLevelAndMythos(int.MaxValue, MythosType.Primordial)
            : _monsterDao.GetMonstersByMaxLevelAndFamily(int.MaxValue, CreatureFamily.Beast);

        // Assert
        Assert.AreEqual(2, monsters.Count);

        CollectionAssert.AreEquivalent(
            new[] { lowerLevel.Id, higherLevel.Id },
            monsters.Select(m => m.Id).ToArray());
    }

    #endregion

    #region Dungeon Theme Eligibility

    private static readonly ThreatLevel[] RequiredDungeonThreats =
    [
        ThreatLevel.Low,
        ThreatLevel.Medium,
        ThreatLevel.High,
        ThreatLevel.Elite,
        ThreatLevel.Boss
    ];

    private void SeedDungeonTheme(
        MythosType mythos,
        CreatureFamily family,
        int level = MinimumDungeonLevel,
        ThreatLevel? excludedThreat = null)
    {
        foreach (var threat in RequiredDungeonThreats)
        {
            if (threat == excludedThreat)
                continue;

            CreateDungeonMonsterDefinition(
                $"{mythos} {family} {threat} Monster",
                level,
                threat,
                mythos,
                family);
        }
    }

    [TestMethod]
    public void GetEligibleMythos_CompleteThreatPool_ReturnsMythos()
    {
        // Arrange
        SeedDungeonTheme(MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);

        // Assert
        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            eligibleMythos);
    }

    [TestMethod]
    public void GetEligibleFamilies_CompleteThreatPool_ReturnsFamily()
    {
        // Arrange
        SeedDungeonTheme(MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        CollectionAssert.AreEqual(
            new[] { CreatureFamily.Beast },
            eligibleFamilies);
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void GetEligibleMythos_MissingRequiredThreat_ExcludesMythos(ThreatLevel missingThreat)
    {
        // Arrange
        SeedDungeonTheme(
            MythosType.Primordial,
            CreatureFamily.Beast,
            excludedThreat: missingThreat);

        // Another Mythos contains a complete threat pool.
        SeedDungeonTheme(
            MythosType.Sunborn,
            GetAlternativeCreatureFamily());

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);

        // Assert
        CollectionAssert.AreEqual(
            new[] { MythosType.Sunborn },
            eligibleMythos);

        Assert.IsFalse(eligibleMythos.Contains(MythosType.Primordial));
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void GetEligibleFamilies_MissingRequiredThreat_ExcludesFamily(ThreatLevel missingThreat)
    {
        // Arrange
        var alternativeFamily = GetAlternativeCreatureFamily();

        SeedDungeonTheme(
            MythosType.Primordial,
            CreatureFamily.Beast,
            excludedThreat: missingThreat);

        SeedDungeonTheme(
            MythosType.Sunborn,
            alternativeFamily);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        CollectionAssert.AreEqual(
            new[] { alternativeFamily },
            eligibleFamilies);

        Assert.IsFalse(eligibleFamilies.Contains(CreatureFamily.Beast));
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void GetEligibleMythos_RequiredThreatAboveLevel_ExcludesMythos(ThreatLevel higherLevelThreat)
    {
        // Arrange
        SeedDungeonTheme(
            MythosType.Primordial,
            CreatureFamily.Beast,
            excludedThreat: higherLevelThreat);

        CreateDungeonMonsterDefinition(
            "Higher Level Required Monster",
            MinimumDungeonLevel + 1,
            higherLevelThreat,
            MythosType.Primordial,
            CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var levelTen = _monsterDao.GetEligibleDungeonMythos(MinimumDungeonLevel);
        var levelEleven = _monsterDao.GetEligibleDungeonMythos(MinimumDungeonLevel + 1);

        // Assert
        Assert.AreEqual(0, levelTen.Count);

        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            levelEleven);
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void GetEligibleFamilies_RequiredThreatAboveLevel_ExcludesFamily(ThreatLevel higherLevelThreat)
    {
        // Arrange
        SeedDungeonTheme(
            MythosType.Primordial,
            CreatureFamily.Beast,
            excludedThreat: higherLevelThreat);

        CreateDungeonMonsterDefinition(
            "Higher Level Required Monster",
            MinimumDungeonLevel + 1,
            higherLevelThreat,
            MythosType.Primordial,
            CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var levelTen = _monsterDao.GetEligibleDungeonFamilies(MinimumDungeonLevel);
        var levelEleven = _monsterDao.GetEligibleDungeonFamilies(MinimumDungeonLevel + 1);

        // Assert
        Assert.AreEqual(0, levelTen.Count);

        CollectionAssert.AreEqual(
            new[] { CreatureFamily.Beast },
            levelEleven);
    }

    [TestMethod]
    public void DungeonEligibilityQueries_IncludeTemplatesBelowAndAtRequestedLevel()
    {
        // Arrange
        CreateDungeonMonsterDefinition(
            "Low Monster", 1, ThreatLevel.Low,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Medium Monster", 2, ThreatLevel.Medium,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "High Monster", 3, ThreatLevel.High,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Elite Monster", 4, ThreatLevel.Elite,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Boss Monster", 10, ThreatLevel.Boss,
            MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            eligibleMythos);

        CollectionAssert.AreEqual(
            new[] { CreatureFamily.Beast },
            eligibleFamilies);
    }

    [TestMethod]
    public void GetEligibleMythos_MultipleCreatureFamilies_CanCompleteThreatPool()
    {
        // Arrange
        var alternativeFamily = GetAlternativeCreatureFamily();

        CreateDungeonMonsterDefinition(
            "Low Beast", 10, ThreatLevel.Low,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Medium Beast", 10, ThreatLevel.Medium,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "High Other Family", 10, ThreatLevel.High,
            MythosType.Primordial, alternativeFamily);

        CreateDungeonMonsterDefinition(
            "Elite Other Family", 10, ThreatLevel.Elite,
            MythosType.Primordial, alternativeFamily);

        CreateDungeonMonsterDefinition(
            "Boss Other Family", 10, ThreatLevel.Boss,
            MythosType.Primordial, alternativeFamily);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            eligibleMythos);

        // Neither individual family contains every required threat.
        Assert.AreEqual(0, eligibleFamilies.Count);
    }

    [TestMethod]
    public void GetEligibleFamilies_MultipleMythos_CanCompleteThreatPool()
    {
        // Arrange
        CreateDungeonMonsterDefinition(
            "Primordial Low Beast", 10, ThreatLevel.Low,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Primordial Medium Beast", 10, ThreatLevel.Medium,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Sunborn High Beast", 10, ThreatLevel.High,
            MythosType.Sunborn, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Sunborn Elite Beast", 10, ThreatLevel.Elite,
            MythosType.Sunborn, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Sunborn Boss Beast", 10, ThreatLevel.Boss,
            MythosType.Sunborn, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);

        // Assert
        CollectionAssert.AreEqual(
            new[] { CreatureFamily.Beast },
            eligibleFamilies);

        // Neither individual Mythos contains every required threat.
        Assert.AreEqual(0, eligibleMythos.Count);
    }

    [TestMethod]
    public void GetEligibleMythos_MultipleCompleteThemes_ReturnsAllEligibleMythos()
    {
        // Arrange
        SeedDungeonTheme(
            MythosType.Sunborn,
            CreatureFamily.Beast);

        SeedDungeonTheme(
            MythosType.Primordial,
            CreatureFamily.Beast);

        SeedDungeonTheme(
            MythosType.Olympian,
            CreatureFamily.Beast,
            excludedThreat: ThreatLevel.Boss);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);

        // Assert
        CollectionAssert.AreEquivalent(
            new[] { MythosType.Primordial, MythosType.Sunborn },
            eligibleMythos);

        Assert.IsFalse(eligibleMythos.Contains(MythosType.Olympian));
    }

    [TestMethod]
    public void GetEligibleFamilies_MultipleCompleteThemes_ReturnsAllEligibleFamilies()
    {
        // Arrange
        var alternativeFamily = GetAlternativeCreatureFamily();

        SeedDungeonTheme(MythosType.Primordial, CreatureFamily.Beast);
        SeedDungeonTheme(MythosType.Primordial, alternativeFamily);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        CollectionAssert.AreEquivalent(
            new[] { CreatureFamily.Beast, alternativeFamily },
            eligibleFamilies);
    }

    [TestMethod]
    public void DungeonEligibilityQueries_MultipleTemplatesPerThreat_ReturnsDistinctThemes()
    {
        // Arrange
        SeedDungeonTheme(MythosType.Primordial, CreatureFamily.Beast);

        foreach (var threat in RequiredDungeonThreats)
        {
            CreateDungeonMonsterDefinition(
                $"Additional {threat} Monster",
                5,
                threat,
                MythosType.Primordial,
                CreatureFamily.Beast);
        }

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        Assert.AreEqual(1, eligibleMythos.Count);
        Assert.AreEqual(1, eligibleFamilies.Count);

        Assert.AreEqual(MythosType.Primordial, eligibleMythos.Single());
        Assert.AreEqual(CreatureFamily.Beast, eligibleFamilies.Single());

        Assert.AreEqual(10, _context.Monsters.Count());
    }

    [TestMethod]
    public void DungeonEligibilityQueries_DuplicateThreatLevels_DoNotReplaceMissingThreats()
    {
        // Arrange
        // Although there are ten monsters, they only cover two threat levels.
        for (var i = 0; i < 5; i++)
        {
            CreateDungeonMonsterDefinition(
                $"Elite Monster {i}", 10, ThreatLevel.Elite,
                MythosType.Primordial, CreatureFamily.Beast);

            CreateDungeonMonsterDefinition(
                $"Boss Monster {i}", 10, ThreatLevel.Boss,
                MythosType.Primordial, CreatureFamily.Beast);
        }

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        Assert.AreEqual(0, eligibleMythos.Count);
        Assert.AreEqual(0, eligibleFamilies.Count);
    }

    [TestMethod]
    public void DungeonEligibilityQueries_ReturnThemesInAscendingOrder()
    {
        // Arrange
        var alternativeFamily = GetAlternativeCreatureFamily();

        SeedDungeonTheme(MythosType.Sunborn, alternativeFamily);
        SeedDungeonTheme(MythosType.Primordial, CreatureFamily.Beast);
        SeedDungeonTheme(MythosType.Olympian, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        var expectedMythos = new[]
        {
            MythosType.Sunborn,
            MythosType.Primordial,
            MythosType.Olympian
        }.OrderBy(m => m).ToArray();

        var expectedFamilies = new[]
        {
            CreatureFamily.Beast,
            alternativeFamily
        }.OrderBy(f => f).ToArray();

        CollectionAssert.AreEqual(expectedMythos, eligibleMythos);
        CollectionAssert.AreEqual(expectedFamilies, eligibleFamilies);
    }

    [TestMethod]
    public void DungeonEligibilityQueries_CoreAndCustomDefinitions_CanCompleteThreatPool()
    {
        // Arrange
        CreateDungeonMonsterDefinition(
            "Core Low Monster", 10, ThreatLevel.Low,
            MythosType.Primordial, CreatureFamily.Beast, isCore: true);

        CreateDungeonMonsterDefinition(
            "Core Medium Monster", 10, ThreatLevel.Medium,
            MythosType.Primordial, CreatureFamily.Beast, isCore: true);

        CreateDungeonMonsterDefinition(
            "Custom High Monster", 10, ThreatLevel.High,
            MythosType.Primordial, CreatureFamily.Beast);

        CreateDungeonMonsterDefinition(
            "Core Elite Monster", 10, ThreatLevel.Elite,
            MythosType.Primordial, CreatureFamily.Beast, isCore: true);

        CreateDungeonMonsterDefinition(
            "Custom Boss Monster", 10, ThreatLevel.Boss,
            MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            eligibleMythos);

        CollectionAssert.AreEqual(
            new[] { CreatureFamily.Beast },
            eligibleFamilies);

        Assert.AreEqual(3, _context.Monsters.Count(m => m.IsCore));
        Assert.AreEqual(2, _context.Monsters.Count(m => !m.IsCore));
    }

    [TestMethod]
    public void DungeonEligibilityQueries_EmptyDatabase_ReturnsEmptyCollections()
    {
        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        Assert.IsNotNull(eligibleMythos);
        Assert.IsNotNull(eligibleFamilies);

        Assert.AreEqual(0, eligibleMythos.Count);
        Assert.AreEqual(0, eligibleFamilies.Count);
    }

    [TestMethod]
    public void DungeonEligibilityQueries_AllTemplatesAboveRequestedLevel_ReturnsEmptyCollections()
    {
        // Arrange
        SeedDungeonTheme(
            MythosType.Primordial,
            CreatureFamily.Beast,
            level: MinimumDungeonLevel + 1);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(MinimumDungeonLevel);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(MinimumDungeonLevel);

        // Assert
        Assert.AreEqual(0, eligibleMythos.Count);
        Assert.AreEqual(0, eligibleFamilies.Count);
    }

    [TestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(MinimumDungeonLevel - 1)]
    public void GetEligibleMythos_LevelBelowMinimum_ThrowsArgumentOutOfRangeException(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterDao.GetEligibleDungeonMythos(level));

        Assert.AreEqual("level", exception.ParamName);
    }

    [TestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(MinimumDungeonLevel - 1)]
    public void GetEligibleFamilies_LevelBelowMinimum_ThrowsArgumentOutOfRangeException(int level)
    {
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _monsterDao.GetEligibleDungeonFamilies(level));

        Assert.AreEqual("level", exception.ParamName);
    }

    [TestMethod]
    public void DungeonEligibilityQueries_MaximumIntegerLevel_IncludesAllEligibleThemes()
    {
        // Arrange
        SeedDungeonTheme(
            MythosType.Primordial,
            CreatureFamily.Beast,
            level: 100);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(int.MaxValue);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(int.MaxValue);

        // Assert
        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            eligibleMythos);

        CollectionAssert.AreEqual(
            new[] { CreatureFamily.Beast },
            eligibleFamilies);
    }

    [TestMethod]
    public void DungeonEligibilityQueries_DoNotTrackMonsterDefinitions()
    {
        // Arrange
        SeedDungeonTheme(MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Act
        var eligibleMythos = _monsterDao.GetEligibleDungeonMythos(10);
        var eligibleFamilies = _monsterDao.GetEligibleDungeonFamilies(10);

        // Assert
        Assert.AreEqual(1, eligibleMythos.Count);
        Assert.AreEqual(1, eligibleFamilies.Count);

        Assert.IsFalse(_context.ChangeTracker.Entries<Monster>().Any());
        Assert.IsFalse(_context.ChangeTracker.HasChanges());
    }

    [TestMethod]
    public void DungeonEligibilityQueries_AddingMissingThreat_MakesThemeEligible()
    {
        // Arrange
        SeedDungeonTheme(
            MythosType.Primordial,
            CreatureFamily.Beast,
            excludedThreat: ThreatLevel.Boss);

        _context.ChangeTracker.Clear();

        Assert.AreEqual(0, _monsterDao.GetEligibleDungeonMythos(10).Count);
        Assert.AreEqual(0, _monsterDao.GetEligibleDungeonFamilies(10).Count);

        // Act
        CreateDungeonMonsterDefinition(
            "New Boss Monster", 10, ThreatLevel.Boss,
            MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        // Assert
        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            _monsterDao.GetEligibleDungeonMythos(10));

        CollectionAssert.AreEqual(
            new[] { CreatureFamily.Beast },
            _monsterDao.GetEligibleDungeonFamilies(10));
    }

    [TestMethod]
    public void DungeonEligibilityQueries_DeletingRequiredThreat_MakesThemeIneligible()
    {
        // Arrange
        SeedDungeonTheme(MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        Assert.AreEqual(1, _monsterDao.GetEligibleDungeonMythos(10).Count);
        Assert.AreEqual(1, _monsterDao.GetEligibleDungeonFamilies(10).Count);

        var boss = _context.Monsters.Single(m => m.ThreatLevel == ThreatLevel.Boss);

        // Act
        _monsterDao.DeleteMonster(boss);

        _context.ChangeTracker.Clear();

        // Assert
        Assert.AreEqual(0, _monsterDao.GetEligibleDungeonMythos(10).Count);
        Assert.AreEqual(0, _monsterDao.GetEligibleDungeonFamilies(10).Count);

        Assert.AreEqual(4, _context.Monsters.Count());
    }

    [TestMethod]
    public void DungeonEligibilityQueries_UpdatingRequiredThreatLevel_ChangesEligibility()
    {
        // Arrange
        SeedDungeonTheme(MythosType.Primordial, CreatureFamily.Beast);

        _context.ChangeTracker.Clear();

        Assert.AreEqual(1, _monsterDao.GetEligibleDungeonMythos(MinimumDungeonLevel).Count);
        Assert.AreEqual(1, _monsterDao.GetEligibleDungeonFamilies(MinimumDungeonLevel).Count);

        var boss = _context.Monsters.Single(m => m.ThreatLevel == ThreatLevel.Boss);

        const int updatedBossLevel = 15;

        // Act
        boss.Level = updatedBossLevel;

        _monsterDao.UpdateMonster(boss);

        _context.ChangeTracker.Clear();

        // Assert - the theme is no longer available at the minimum level.
        Assert.AreEqual(0, _monsterDao.GetEligibleDungeonMythos(MinimumDungeonLevel).Count);
        Assert.AreEqual(0, _monsterDao.GetEligibleDungeonFamilies(MinimumDungeonLevel).Count);

        // The theme becomes available at the new required level.
        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            _monsterDao.GetEligibleDungeonMythos(updatedBossLevel));

        CollectionAssert.AreEqual(
            new[] { CreatureFamily.Beast },
            _monsterDao.GetEligibleDungeonFamilies(updatedBossLevel));
    }

    [TestMethod]
    public void DungeonEligibilityQueries_MovingRequiredThreatToDifferentTheme_ChangesEligibility()
    {
        // Arrange
        var alternativeFamily = GetAlternativeCreatureFamily();

        SeedDungeonTheme(MythosType.Primordial, CreatureFamily.Beast);

        SeedDungeonTheme(
            MythosType.Sunborn,
            alternativeFamily,
            excludedThreat: ThreatLevel.Boss);

        _context.ChangeTracker.Clear();

        CollectionAssert.AreEqual(
            new[] { MythosType.Primordial },
            _monsterDao.GetEligibleDungeonMythos(10));

        CollectionAssert.AreEqual(
            new[] { CreatureFamily.Beast },
            _monsterDao.GetEligibleDungeonFamilies(10));

        var boss = _context.Monsters.Single(m => m.ThreatLevel == ThreatLevel.Boss);

        // Act
        boss.Mythos = MythosType.Sunborn;
        boss.CreatureFamily = alternativeFamily;

        _monsterDao.UpdateMonster(boss);

        _context.ChangeTracker.Clear();

        // Assert
        CollectionAssert.AreEqual(
            new[] { MythosType.Sunborn },
            _monsterDao.GetEligibleDungeonMythos(10));

        CollectionAssert.AreEqual(
            new[] { alternativeFamily },
            _monsterDao.GetEligibleDungeonFamilies(10));
    }

    #endregion
}