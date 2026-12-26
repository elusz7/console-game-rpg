using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class ArchetypeDaoTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    private ArchetypeDao _archetypeDao = null!;

    private static readonly string[] AddSkillNames = ["Power Strike", "Shield Bash"];
    private static readonly string[] UpdateSkillNames = ["Power Strike", "Whirlwind"];
    private static readonly string[] MartialArchetypeNames = ["Warrior", "Knight"];
    private static readonly string[] MagicalArchetypeNames = ["Mage", "Sorcerer"];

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
        _archetypeDao = new ArchetypeDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        // Dispose the context before closing its database connection.
        _context.Dispose();
        _connection.Dispose();
    }

    [TestMethod]
    public void AddArchetype_PersistsArchetype()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);

        // Act
        _archetypeDao.AddArchetype(archetype);
        _context.ChangeTracker.Clear();

        var result = _context.Archetypes.SingleOrDefault(a => a.Name == "Warrior");

        // Assert
        Assert.IsNotNull(result);
        Assert.IsTrue(result.Id > 0);
        Assert.AreEqual("Warrior", result.Name);
    }

    [TestMethod]
    public void AddArchetype_PersistsAllArchetypeProperties()
    {
        // Arrange
        var archetype = CreateArchetype("Test Warrior", ArchetypeType.Martial);
        
        // Act
        _archetypeDao.AddArchetype(archetype);

        _context.ChangeTracker.Clear();

        var result = _context.Archetypes
            .Single(a => a.Id == archetype.Id);

        // Assert
        AssertArchetypePropertiesAreEqual(archetype, result);
    }
    

    [TestMethod]
    public void AddArchetype_PersistsArchetypeWithSkills()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);

        var skill1 = CreateSkill("Power Strike", TestSkillType.Martial);
        var skill2 = CreateSkill("Shield Bash", TestSkillType.Martial);

        _context.Skills.AddRange(skill1, skill2);
        _context.SaveChanges();

        archetype.Skills = [skill1, skill2];

        // Act
        _archetypeDao.AddArchetype(archetype);
        var archetypeId = archetype.Id;

        _context.ChangeTracker.Clear();

        var result = _context.Archetypes
            .Include(a => a.Skills)
            .Single(a => a.Id == archetypeId);

        // Assert
        Assert.AreEqual(2, result.Skills.Count);
        CollectionAssert.AreEquivalent(
            AddSkillNames,
            result.Skills.Select(s => s.Name).ToArray());
    }

    [TestMethod]
    public void UpdateArchetype_PersistsUpdatedProperties()
    {
        // Arrange
        var archetype = CreateArchetype("Test Warrior", ArchetypeType.Martial);
        _archetypeDao.AddArchetype(archetype);

        archetype.LevelUpWithHealthIncrease(5);
        
        archetype.Name = "Updated Warrior";
        archetype.Description = "An updated warrior archetype.";
        archetype.HealthBase = 200;
        archetype.AttackBonus = 35;
        archetype.MagicBonus = 15;
        archetype.DefenseBonus = 40;
        archetype.ResistanceBonus = 25;
        archetype.Speed = 30;
        archetype.ArchetypeType = ArchetypeType.Magical;
        archetype.ResourceName = "Mana";
        archetype.RecoveryGrowth = 4;
        archetype.AttackMultiplier = 1.75M;
        archetype.MagicMultiplier = 1.5M;
        archetype.DefenseMultiplier = 1.4M;
        archetype.ResistanceMultiplier = 1.3M;
        archetype.SpeedMultiplier = 1.2M;
        archetype.ResourceMultiplier = 1.6M;

        // Act
        _archetypeDao.UpdateArchetype(archetype);
        _context.ChangeTracker.Clear();

        var result = _context.Archetypes
            .Single(a => a.Id == archetype.Id);

        // Assert
        AssertArchetypePropertiesAreEqual(archetype, result);
        Assert.IsFalse(result.IsCore);
    }

    [TestMethod]
    public void UpdateArchetype_CustomFlagChangedToTrue_RejectsModification()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        _archetypeDao.AddArchetype(archetype);

        int archetypeId = archetype.Id;

        archetype.IsCore = true;
        archetype.Name = "Modified Warrior";

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.UpdateArchetype(archetype));

        // Assert
        StringAssert.Contains(exception.Message,
            "Custom archetypes cannot be converted into core archetypes.");

        // A subsequent save must not persist the rejected changes.
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var result = _context.Archetypes.Single(a => a.Id == archetypeId);

        Assert.IsFalse(result.IsCore);
        Assert.AreEqual("Warrior", result.Name);
    }

    [TestMethod]
    public void UpdateArchetype_PersistsUpdatedSkills()
    {
        // Arrange
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);

        var skill1 = CreateSkill("Power Strike", TestSkillType.Martial);
        var skill2 = CreateSkill("Shield Bash", TestSkillType.Martial);
        var skill3 = CreateSkill("Whirlwind", TestSkillType.Martial);

        _context.Skills.AddRange(skill1, skill2, skill3);
        _context.SaveChanges();

        archetype.Skills = [skill1, skill2];
        _archetypeDao.AddArchetype(archetype);

        var archetypeId = archetype.Id;

        // Act
        archetype.Skills.Remove(skill2);
        archetype.Skills.Add(skill3);

        _archetypeDao.UpdateArchetype(archetype);

        _context.ChangeTracker.Clear();

        var result = _context.Archetypes
            .Include(a => a.Skills)
            .Single(a => a.Id == archetypeId);

        // Assert
        CollectionAssert.AreEquivalent(
            UpdateSkillNames,
            result.Skills.Select(s => s.Name).ToArray());

        Assert.IsTrue(_context.Skills.Any(s => s.Name == "Shield Bash"));
        Assert.IsTrue(_context.Skills.Any(s => s.Name == "Whirlwind"));
    }

    [TestMethod]
    public void DeleteArchetype_RemovesNonCoreArchetype()
    {
        // Arrange
        var archetype = CreateArchetype("Custom Warrior", ArchetypeType.Martial);
        var skill = CreateSkill("Power Strike", TestSkillType.Martial);

        _context.Skills.Add(skill);
        _context.SaveChanges();

        archetype.Skills.Add(skill);
        _archetypeDao.AddArchetype(archetype);

        var archetypeId = archetype.Id;
        var skillId = skill.Id;

        // Act
        _archetypeDao.DeleteArchetype(archetype);

        _context.ChangeTracker.Clear();

        // Assert
        Assert.IsFalse(_context.Archetypes.Any(a => a.Id == archetypeId));

        // The skill definition must survive archetype deletion.
        var persistedSkill = _context.Skills.SingleOrDefault(s => s.Id == skillId);

        Assert.IsNotNull(persistedSkill);
        Assert.IsNull(persistedSkill.ArchetypeId);
        Assert.AreEqual("Power Strike", persistedSkill.Name);
    }

    [TestMethod]
    public void DeleteArchetype_ThrowsWhenArchetypeIsCore()
    {
        // Arrange
        var archetype = SeedCoreArchetype();

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.DeleteArchetype(archetype));

        // Assert
        Assert.AreEqual("Core archetypes cannot be deleted.", exception.Message);
    }

    [TestMethod]
    public void DeleteArchetype_DoesNotRemoveCoreArchetype()
    {
        // Arrange
        var archetype = SeedCoreArchetype();
        int archetypeId = archetype.Id;

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.DeleteArchetype(archetype));

        // Assert
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var result = _context.Archetypes.SingleOrDefault(a => a.Id == archetypeId);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.IsCore);
        Assert.AreEqual("Warrior", result.Name);
    }

    [TestMethod]
    public void GetArchetypesByType_ReturnsOnlyMartialArchetypes()
    {
        // Arrange
        var martial1 = CreateArchetype("Warrior", ArchetypeType.Martial);
        var martial2 = CreateArchetype("Knight", ArchetypeType.Martial);
        var magical = CreateArchetype("Mage", ArchetypeType.Magical);

        _context.Archetypes.AddRange(martial1, martial2, magical);
        _context.SaveChanges();

        // Act
        var result = _archetypeDao.GetArchetypesByType(ArchetypeType.Martial);

        // Assert
        Assert.AreEqual(2, result.Count);
        Assert.IsTrue(result.All(a => a.ArchetypeType == ArchetypeType.Martial));
        CollectionAssert.AreEquivalent(
            MartialArchetypeNames,
            result.Select(a => a.Name).ToArray());
    }

    [TestMethod]
    public void GetArchetypesByType_ReturnsOnlyMagicalArchetypes()
    {
        // Arrange
        var magical1 = CreateArchetype("Mage", ArchetypeType.Magical);
        var magical2 = CreateArchetype("Sorcerer", ArchetypeType.Magical);
        var martial = CreateArchetype("Warrior", ArchetypeType.Martial);

        _context.Archetypes.AddRange(magical1, magical2, martial);
        _context.SaveChanges();

        // Act
        var result = _archetypeDao.GetArchetypesByType(ArchetypeType.Magical);

        // Assert
        Assert.AreEqual(2, result.Count);
        Assert.IsTrue(result.All(a => a.ArchetypeType == ArchetypeType.Magical));
        CollectionAssert.AreEquivalent(
            MagicalArchetypeNames,
            result.Select(a => a.Name).ToArray());
    }

    [TestMethod]
    public void GetArchetypesByType_ReturnsEmptyWhenNoMatches()
    {
        // Arrange
        var martial = CreateArchetype("Warrior", ArchetypeType.Martial);
        var magical = CreateArchetype("Mage", ArchetypeType.Magical);

        _context.Archetypes.AddRange(martial, magical);
        _context.SaveChanges();

        // Act
        var result = _archetypeDao.GetArchetypesByType((ArchetypeType)99);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void GetArchetypesByType_IncludesArchetypeProperties()
    {
        // Arrange
        var archetype = CreateArchetype("Mage", ArchetypeType.Magical);

        archetype.Description = "A master of elemental magic.";
        archetype.IsCore = true;
        archetype.HealthBase = 15;
        archetype.MagicBonus = 8;
        archetype.DefenseBonus = 4;
        archetype.ResistanceBonus = 7;
        archetype.Speed = 6;
        archetype.ResourceName = "Mana";
        archetype.RecoveryGrowth = 2;
        archetype.MagicMultiplier = 1.5M;
        archetype.ResourceMultiplier = 2.0M;
        archetype.SetMaxResource(30);
        archetype.SetRecoveryRate(8);
        
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();

        _context.ChangeTracker.Clear();

        // Act
        var result = _archetypeDao.GetArchetypesByType(ArchetypeType.Magical);

        // Assert
        Assert.AreEqual(1, result.Count);

        var retrieved = result.Single();

        Assert.AreEqual("Mage", retrieved.Name);
        Assert.AreEqual("A master of elemental magic.", retrieved.Description);
        Assert.IsTrue(retrieved.IsCore);
        Assert.AreEqual(15, retrieved.HealthBase);
        Assert.AreEqual(8, retrieved.MagicBonus);
        Assert.AreEqual(4, retrieved.DefenseBonus);
        Assert.AreEqual(7, retrieved.ResistanceBonus);
        Assert.AreEqual(6, retrieved.Speed);
        Assert.AreEqual("Mana", retrieved.ResourceName);
        Assert.AreEqual(30, retrieved.MaxResource);
        Assert.AreEqual(8, retrieved.RecoveryRate);
        Assert.AreEqual(2, retrieved.RecoveryGrowth);
        Assert.AreEqual(1.5M, retrieved.MagicMultiplier);
        Assert.AreEqual(2.0M, retrieved.ResourceMultiplier);
    }
    
    private Archetype SeedCoreArchetype(string name = "Warrior")
    {
        var archetype = CreateArchetype(name, ArchetypeType.Martial);
        archetype.IsCore = true;

        // Core definitions are inserted through trusted database initialization.
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();

        return archetype;
    }
    
    private static void AssertArchetypePropertiesAreEqual(Archetype expected, Archetype actual)
    {
        Assert.AreEqual(expected.Name, actual.Name);
        Assert.AreEqual(expected.Description, actual.Description);
        Assert.AreEqual(expected.IsCore, actual.IsCore);
        Assert.AreEqual(expected.HealthBase, actual.HealthBase);
        Assert.AreEqual(expected.AttackBonus, actual.AttackBonus);
        Assert.AreEqual(expected.MagicBonus, actual.MagicBonus);
        Assert.AreEqual(expected.DefenseBonus, actual.DefenseBonus);
        Assert.AreEqual(expected.ResistanceBonus, actual.ResistanceBonus);
        Assert.AreEqual(expected.Speed, actual.Speed);
        Assert.AreEqual(expected.ArchetypeType, actual.ArchetypeType);
        Assert.AreEqual(expected.ResourceName, actual.ResourceName);
        Assert.AreEqual(expected.MaxResource, actual.MaxResource);
        Assert.AreEqual(expected.RecoveryRate, actual.RecoveryRate);
        Assert.AreEqual(expected.RecoveryGrowth, actual.RecoveryGrowth);
        Assert.AreEqual(expected.AttackMultiplier, actual.AttackMultiplier);
        Assert.AreEqual(expected.MagicMultiplier, actual.MagicMultiplier);
        Assert.AreEqual(expected.DefenseMultiplier, actual.DefenseMultiplier);
        Assert.AreEqual(expected.ResistanceMultiplier, actual.ResistanceMultiplier);
        Assert.AreEqual(expected.SpeedMultiplier, actual.SpeedMultiplier);
        Assert.AreEqual(expected.ResourceMultiplier, actual.ResourceMultiplier);
    }
    
    [TestMethod]
    public void AddArchetype_CoreArchetype_RejectsCreation()
    {
        // Arrange
        var archetype = CreateArchetype("Core Warrior", ArchetypeType.Martial);
        archetype.IsCore = true;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.AddArchetype(archetype));

        // Assert
        Assert.AreEqual(
            "Core archetypes cannot be created through administration.",
            exception.Message);

        _context.SaveChanges();

        Assert.AreEqual(0, _context.Archetypes.Count());
    }
    
    [TestMethod]
    public void UpdateArchetype_CoreArchetype_RejectsModification()
    {
        // Arrange
        var archetype = SeedCoreArchetype();
        int archetypeId = archetype.Id;

        var originalAttack = archetype.AttackBonus;
        var originalHealth = archetype.HealthBase;

        archetype.Name = "Modified Warrior";
        archetype.AttackBonus = 999M;
        archetype.HealthBase = 500;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.UpdateArchetype(archetype));

        // Assert
        Assert.AreEqual("Core archetypes cannot be modified.", exception.Message);

        _context.ChangeTracker.Clear();

        var result = _context.Archetypes.Single(a => a.Id == archetypeId);

        Assert.IsTrue(result.IsCore);
        Assert.AreEqual("Warrior", result.Name);
        Assert.AreEqual(originalAttack, result.AttackBonus);
        Assert.AreEqual(originalHealth, result.HealthBase);
    }
    
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UpdateArchetype_CoreFlagChangedToFalse_RejectsModification(bool detached)
    {
        // Arrange
        var archetype = SeedCoreArchetype();
        int archetypeId = archetype.Id;

        if (detached)
            _context.ChangeTracker.Clear();

        archetype.IsCore = false;
        archetype.Name = "Modified Warrior";

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.UpdateArchetype(archetype));

        // Assert
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var result = _context.Archetypes.Single(a => a.Id == archetypeId);

        Assert.IsTrue(result.IsCore);
        Assert.AreEqual("Warrior", result.Name);
    }
    
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeleteArchetype_CoreFlagChangedToFalse_RejectsDeletion(bool detached)
    {
        // Arrange
        var archetype = SeedCoreArchetype();
        int archetypeId = archetype.Id;

        if (detached)
            _context.ChangeTracker.Clear();

        archetype.IsCore = false;

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.DeleteArchetype(archetype));

        // Assert
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var result = _context.Archetypes.SingleOrDefault(a => a.Id == archetypeId);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.IsCore);
        Assert.AreEqual("Warrior", result.Name);
    }
    
    [TestMethod]
    public void UpdateArchetype_RejectedCoreModification_DoesNotLeakThroughLaterSaveChanges()
    {
        // Arrange
        var archetype = SeedCoreArchetype();
        int archetypeId = archetype.Id;
        var originalAttack = archetype.AttackBonus;

        archetype.AttackBonus = 100M;
        archetype.Name = "Rejected Warrior";

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.UpdateArchetype(archetype));

        // Create a valid custom archetype using the same context.
        var custom = CreateArchetype("Custom Warrior", ArchetypeType.Martial);
        _archetypeDao.AddArchetype(custom);

        // Assert
        _context.ChangeTracker.Clear();

        var result = _context.Archetypes.Single(a => a.Id == archetypeId);

        Assert.IsTrue(result.IsCore);
        Assert.AreEqual("Warrior", result.Name);
        Assert.AreEqual(originalAttack, result.AttackBonus);

        Assert.IsTrue(_context.Archetypes.Any(a =>
            a.Name == "Custom Warrior" && !a.IsCore));

        Assert.AreEqual(2, _context.Archetypes.Count());
    }
    
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeleteArchetype_WithAssignedCoreSkill_RejectsDeletion(bool loadSkills)
    {
        // Arrange
        var archetype = CreateArchetype("Custom Warrior", ArchetypeType.Martial);

        var skill = CreateSkill("Core Strike", TestSkillType.Martial);
        skill.IsCore = true;

        archetype.Skills.Add(skill);

        // Seed this relationship directly.
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();

        int archetypeId = archetype.Id;
        int skillId = skill.Id;

        _context.ChangeTracker.Clear();

        var selected = loadSkills
            ? _context.Archetypes.Include(a => a.Skills)
                .Single(a => a.Id == archetypeId)
            : _context.Archetypes.Single(a => a.Id == archetypeId);

        Assert.AreEqual(loadSkills,
            _context.Entry(selected).Collection(a => a.Skills).IsLoaded);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.DeleteArchetype(selected));

        // Assert
        Assert.AreEqual(
            "Archetypes with assigned core skills cannot be deleted.",
            exception.Message);

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        Assert.IsTrue(_context.Archetypes.Any(a => a.Id == archetypeId));

        var persistedSkill = _context.Skills.Single(s => s.Id == skillId);

        Assert.IsTrue(persistedSkill.IsCore);
        Assert.AreEqual(archetypeId, persistedSkill.ArchetypeId);
    }
    
    [TestMethod]
    public void UpdateArchetype_RemovingAssignedCoreSkill_RejectsModification()
    {
        // Arrange
        var archetype = CreateArchetype("Custom Warrior", ArchetypeType.Martial);

        var skill = CreateSkill("Core Strike", TestSkillType.Martial);
        skill.IsCore = true;

        archetype.Skills.Add(skill);

        _context.Archetypes.Add(archetype);
        _context.SaveChanges();

        int archetypeId = archetype.Id;
        int skillId = skill.Id;

        archetype.Skills.Remove(skill);

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.UpdateArchetype(archetype));

        // Assert
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persistedSkill = _context.Skills.Single(s => s.Id == skillId);

        Assert.IsTrue(persistedSkill.IsCore);
        Assert.AreEqual(archetypeId, persistedSkill.ArchetypeId);

        var persistedArchetype = _context.Archetypes
            .Include(a => a.Skills)
            .Single(a => a.Id == archetypeId);

        Assert.AreEqual(1, persistedArchetype.Skills.Count);
    }

    [TestMethod]
    public void UpdateArchetype_AssigningUnassignedCoreSkill_RejectsModification()
    {
        // Arrange
        var archetype = CreateArchetype("Custom Warrior", ArchetypeType.Martial);
        _archetypeDao.AddArchetype(archetype);

        var skill = CreateSkill("Core Strike", TestSkillType.Martial);
        skill.IsCore = true;

        _context.Skills.Add(skill);
        _context.SaveChanges();

        int archetypeId = archetype.Id;
        int skillId = skill.Id;

        archetype.Skills.Add(skill);

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _archetypeDao.UpdateArchetype(archetype));

        // Assert
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var persistedSkill = _context.Skills.Single(s => s.Id == skillId);

        Assert.IsTrue(persistedSkill.IsCore);
        Assert.IsNull(persistedSkill.ArchetypeId);

        var persistedArchetype = _context.Archetypes
            .Include(a => a.Skills)
            .Single(a => a.Id == archetypeId);

        Assert.AreEqual(0, persistedArchetype.Skills.Count);
    }
}