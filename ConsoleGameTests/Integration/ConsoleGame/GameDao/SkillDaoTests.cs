using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class SkillDaoTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<GameContext> _options = null!;
    private GameContext _context = null!;
    private SkillDao _skillDao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _options = new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options;
        _context = new GameContext(_options);
        _context.Database.EnsureCreated();
        _skillDao = new SkillDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Creation and Persistence

    [TestMethod]
    [DataRow(SkillType.MartialSkill, typeof(MartialSkill))]
    [DataRow(SkillType.MagicSkill, typeof(MagicSkill))]
    [DataRow(SkillType.SupportSkill, typeof(SupportSkill))]
    [DataRow(SkillType.UltimateSkill, typeof(UltimateSkill))]
    [DataRow(SkillType.BossSkill, typeof(BossSkill))]
    public void AddSkill_PersistsEveryDerivedSkillTypeAndDefinitionField(SkillType type, Type expectedType)
    {
        var skill = NewSkill("Created Skill", type);
        skill.RequiredLevel = 5;
        skill.Power = 175;
        skill.Cost = 7;
        skill.Cooldown = 6;
        if (skill is SupportSkill support)
        {
            support.StatAffected = StatType.Defense;
            support.Duration = 3;
        }
        else if (skill is MartialSkill martial)
            martial.DamageType = DamageType.Hybrid;

        _skillDao.AddSkill(skill);

        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single();
        Assert.IsTrue(skill.Id > 0);
        Assert.AreEqual(expectedType, persisted.GetType());
        AssertSkillMatches(skill, persisted);
        Assert.IsFalse(persisted.IsCore);
        Assert.IsNull(persisted.ArchetypeId);
        Assert.IsNull(persisted.MonsterId);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void AddSkill_UnsetDiscriminator_PersistsCorrectMappedType(string? discriminator)
    {
        var skill = NewSkill("Unset Type");
        skill.SkillType = discriminator!;

        _skillDao.AddSkill(skill);

        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single();
        Assert.IsInstanceOfType<MartialSkill>(persisted);
        Assert.AreEqual(nameof(MartialSkill), skill.SkillType);
        Assert.AreEqual(nameof(MartialSkill), persisted.SkillType);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AddSkill_ExistingOwnerByNavigationOrForeignKey_PersistsOnlySkill(bool archetypeOwner, bool navigation)
    {
        var skill = NewSkill("Owned Skill");
        int ownerId;
        if (archetypeOwner)
        {
            var owner = SeedArchetype("Warrior");
            ownerId = owner.Id;
            if (navigation)
                skill.Archetype = owner;
            else
                skill.ArchetypeId = ownerId;
        }
        else
        {
            var owner = SeedMonster("Goblin");
            ownerId = owner.Id;
            if (navigation)
                skill.Monster = owner;
            else
                skill.MonsterId = ownerId;
        }

        _context.ChangeTracker.Clear();
        _skillDao.AddSkill(skill);

        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Include(s => s.Archetype).Include(s => s.Monster).Single();
        AssertSkillMatches(skill, persisted);
        if (archetypeOwner)
        {
            Assert.AreEqual(ownerId, persisted.ArchetypeId);
            Assert.IsNotNull(persisted.Archetype);
            Assert.IsNull(persisted.MonsterId);
            Assert.AreEqual("Warrior", persisted.Archetype.Name);
            Assert.AreEqual(1, verification.Archetypes.Count());
            Assert.AreEqual(0, verification.Monsters.Count());
        }
        else
        {
            Assert.AreEqual(ownerId, persisted.MonsterId);
            Assert.IsNotNull(persisted.Monster);
            Assert.IsNull(persisted.ArchetypeId);
            Assert.AreEqual("Goblin", persisted.Monster.Name);
            Assert.AreEqual(1, verification.Monsters.Count());
            Assert.AreEqual(0, verification.Archetypes.Count());
        }
    }

    [TestMethod]
    public void AddSkill_DetachedOwnerWithAlteredScalars_DoesNotOverwriteOwner()
    {
        var owner = SeedArchetype("Original");
        _context.ChangeTracker.Clear();
        owner.Name = "Do Not Persist";
        var skill = NewSkill("New Skill");
        skill.Archetype = owner;
        skill.ArchetypeId = owner.Id;

        _skillDao.AddSkill(skill);

        using var verification = OpenVerificationContext();
        Assert.AreEqual("Original", verification.Archetypes.Single().Name);
        Assert.AreEqual(owner.Id, verification.Skills.Single().ArchetypeId);
        Assert.AreEqual(1, verification.Archetypes.Count());
    }

    [TestMethod]
    public void AddSkill_CoreSkill_IsRejected()
    {
        var skill = NewSkill("Core Skill");
        skill.IsCore = true;

        Reject(() => _skillDao.AddSkill(skill), "Core");
        AssertSkillCount(0);
    }

    [TestMethod]
    public void AddSkill_ExistingId_IsRejected()
    {
        var existing = SeedSkill("Existing");
        var replacement = NewSkill("Replacement");
        replacement.Id = existing.Id;

        Reject(() => _skillDao.AddSkill(replacement), "new skill");
        AssertPersistedName(existing.Id, "Existing");
        AssertSkillCount(1);
    }

    [TestMethod]
    [DataRow("Name")]
    [DataRow("Description")]
    [DataRow("Level")]
    [DataRow("Power")]
    [DataRow("Cost")]
    [DataRow("Cooldown")]
    [DataRow("Target")]
    [DataRow("DamageType")]
    [DataRow("Discriminator")]
    [DataRow("Category")]
    [DataRow("Threat")]
    public void AddSkill_InvalidDefinition_IsRejectedWithoutInsert(string field)
    {
        var skill = NewSkill("Invalid Skill");
        Invalidate(skill, field);

        Reject(() => _skillDao.AddSkill(skill));
        AssertSkillCount(0);
    }

    [TestMethod]
    public void AddSkill_InvalidTimedSupport_IsRejected()
    {
        var support = (SupportSkill)NewSkill("Invalid Support", SkillType.SupportSkill);
        support.StatAffected = StatType.Defense;
        support.Duration = support.Cooldown;

        Reject(() => _skillDao.AddSkill(support), "duration");
        AssertSkillCount(0);
    }

    [TestMethod]
    public void AddSkill_DuplicateNameIncludingCoreDefinitions_IsRejected()
    {
        SeedSkill("Original Strike", isCore: true);
        var duplicate = NewSkill("  original STRIKE  ", SkillType.MagicSkill);

        Reject(() => _skillDao.AddSkill(duplicate), "already exists");
        AssertSkillCount(1);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AddSkill_UnsavedOwner_DoesNotInsertOwnerOrSkill(bool archetypeOwner)
    {
        var skill = NewSkill("Invalid Owner Skill");
        if (archetypeOwner)
            skill.Archetype = CreateArchetype("Unsaved", ArchetypeType.Hybrid);
        else
            skill.Monster = NewMonster("Unsaved");

        Reject(() => _skillDao.AddSkill(skill));

        using var verification = OpenVerificationContext();
        Assert.AreEqual(0, verification.Archetypes.Count());
        Assert.AreEqual(0, verification.Monsters.Count());
        Assert.AreEqual(0, verification.Skills.Count());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AddSkill_MissingOwnerForeignKey_IsRejected(bool archetypeOwner)
    {
        var skill = NewSkill("Missing Owner");
        if (archetypeOwner)
            skill.ArchetypeId = 999;
        else
            skill.MonsterId = 999;

        Reject(() => _skillDao.AddSkill(skill), "could not be found");
        AssertSkillCount(0);
    }

    [TestMethod]
    public void AddSkill_BothOwners_AreRejected()
    {
        var archetype = SeedArchetype("Warrior");
        var monster = SeedMonster("Goblin");
        var skill = NewSkill("Two Owners");
        skill.ArchetypeId = archetype.Id;
        skill.MonsterId = monster.Id;

        Reject(() => _skillDao.AddSkill(skill), "both");
        AssertSkillCount(0);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AddSkill_CoreOwner_IsRejectedUsingPersistedFlag(bool archetypeOwner)
    {
        var skill = NewSkill("Assigned to Core");
        if (archetypeOwner)
        {
            var owner = SeedArchetype("Core Archetype", isCore: true);
            skill.ArchetypeId = owner.Id;
            _context.ChangeTracker.Clear();
            owner.IsCore = false;
            skill.Archetype = owner;
        }
        else
        {
            var owner = SeedMonster("Core Monster", isCore: true);
            skill.MonsterId = owner.Id;
            _context.ChangeTracker.Clear();
            owner.IsCore = false;
            skill.Monster = owner;
        }

        Reject(() => _skillDao.AddSkill(skill), "Core");
        AssertSkillCount(0);
        using var verification = OpenVerificationContext();
        Assert.IsTrue(archetypeOwner ? verification.Archetypes.Single().IsCore : verification.Monsters.Single().IsCore);
    }

    #endregion

    #region Definition Updates

    [TestMethod]
    [DataRow(SkillType.MartialSkill)]
    [DataRow(SkillType.MagicSkill)]
    [DataRow(SkillType.SupportSkill)]
    [DataRow(SkillType.UltimateSkill)]
    [DataRow(SkillType.BossSkill)]
    public void UpdateSkill_ValidTrackedDefinition_PersistsChangesAndPreservesConcreteType(SkillType type)
    {
        var skill = NewSkill("Original", type);
        _skillDao.AddSkill(skill);

        skill.Name = "Updated";
        skill.Description = "Updated description.";
        skill.RequiredLevel = 8;
        skill.Power = 250;
        skill.Cost = 9;
        skill.Cooldown = 8;
        if (skill is SupportSkill support)
        {
            support.TargetType = TargetType.SingleAlly;
            support.MinimumThreatLevel = ThreatLevel.Low;
            support.StatAffected = StatType.Speed;
            support.SupportEffect = SupportEffectType.Boost;
            support.Duration = 4;
        }
        else if (skill is not BossSkill)
            skill.TargetType = TargetType.AllEnemies;

        if (skill is UltimateSkill or BossSkill)
            ((DamageSkill)skill).DamageType = DamageType.Magical;

        _skillDao.UpdateSkill(skill);

        using var verification = OpenVerificationContext();
        AssertSkillMatches(skill, verification.Skills.Single());
        Assert.AreEqual(1, verification.Skills.Count());
    }

    [TestMethod]
    public void UpdateSkill_DetachedDefinition_WhenSameIdAlreadyTracked_UpdatesCanonicalRow()
    {
        var skill = SeedSkill("Original");
        var detached = NewSkill("Detached Edit");
        detached.Id = skill.Id;
        detached.Power = 87;

        _skillDao.UpdateSkill(detached);

        using var verification = OpenVerificationContext();
        AssertSkillMatches(detached, verification.Skills.Single());
        Assert.AreEqual("Detached Edit", skill.Name);
        Assert.AreEqual(1, verification.Skills.Count());
    }

    [TestMethod]
    public void UpdateSkill_DetachedDefinition_NoTrackedRow_PersistsChanges()
    {
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        skill.Description = "Detached description.";

        _skillDao.UpdateSkill(skill);

        using var verification = OpenVerificationContext();
        AssertSkillMatches(skill, verification.Skills.Single());
    }

    [TestMethod]
    [DataRow("Name")]
    [DataRow("Description")]
    [DataRow("Level")]
    [DataRow("Power")]
    [DataRow("Cost")]
    [DataRow("Cooldown")]
    [DataRow("Target")]
    [DataRow("DamageType")]
    [DataRow("Discriminator")]
    [DataRow("Category")]
    [DataRow("Threat")]
    public void UpdateSkill_InvalidDefinition_RetainsOriginalDatabaseValues(string field)
    {
        var skill = SeedSkill("Original");
        var original = NewSkill("Original");
        original.Id = skill.Id;
        Invalidate(skill, field);

        Reject(() => _skillDao.UpdateSkill(skill));

        using var verification = OpenVerificationContext();
        AssertSkillMatches(original, verification.Skills.Single());
    }

    [TestMethod]
    public void UpdateSkill_DifferentConcreteType_IsRejected()
    {
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        var replacement = NewSkill("Replacement", SkillType.MagicSkill);
        replacement.Id = skill.Id;

        Reject(() => _skillDao.UpdateSkill(replacement), "concrete entity type");

        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single();
        Assert.IsInstanceOfType<MartialSkill>(persisted);
        Assert.AreEqual("Original", persisted.Name);
    }

    [TestMethod]
    public void UpdateSkill_MissingRow_IsRejected()
    {
        var skill = NewSkill("Missing");
        skill.Id = 999;

        Reject(() => _skillDao.UpdateSkill(skill), "could not be found");
        AssertSkillCount(0);
    }

    [TestMethod]
    public void UpdateSkill_RenamedToExistingName_IsRejected()
    {
        var first = SeedSkill("First");
        SeedSkill("Existing Name", isCore: true);
        first.Name = " existing NAME ";

        Reject(() => _skillDao.UpdateSkill(first), "already exists");
        AssertPersistedName(first.Id, "First");
        AssertSkillCount(2);
    }

    [TestMethod]
    public void UpdateSkill_CaseOnlyRename_IsAllowed()
    {
        var skill = SeedSkill("Original Name");
        skill.Name = "ORIGINAL NAME";

        _skillDao.UpdateSkill(skill);

        AssertPersistedName(skill.Id, "ORIGINAL NAME");
    }

    [TestMethod]
    public void UpdateSkill_LegacyDuplicateNames_UnrelatedEditIsAllowed()
    {
        var custom = SeedSkill("Shared Name");
        SeedSkill("Shared Name", isCore: true);
        custom.Power = 150;

        _skillDao.UpdateSkill(custom);

        using var verification = OpenVerificationContext();
        Assert.AreEqual(150, verification.Skills.Single(s => s.Id == custom.Id).Power);
        Assert.AreEqual(2, verification.Skills.Count(s => s.Name == "Shared Name"));
    }

    #endregion

    #region Persisted Core Protection

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void UpdateSkill_PersistedCoreSkill_IsRejectedEvenIfFlagIsCleared(bool clearFlag, bool detached)
    {
        var core = SeedSkill("Core Original", isCore: true);
        if (detached)
            _context.ChangeTracker.Clear();
        if (clearFlag)
            core.IsCore = false;
        core.Name = "Forged Update";

        Reject(() => _skillDao.UpdateSkill(core), "Core");

        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single();
        Assert.IsTrue(persisted.IsCore);
        Assert.AreEqual("Core Original", persisted.Name);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UpdateSkill_CustomSkillCannotBePromotedToCore(bool detached)
    {
        var skill = SeedSkill("Custom Original");
        if (detached)
            _context.ChangeTracker.Clear();
        skill.IsCore = true;
        skill.Name = "Promoted";

        Reject(() => _skillDao.UpdateSkill(skill), "core");

        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single();
        Assert.IsFalse(persisted.IsCore);
        Assert.AreEqual("Custom Original", persisted.Name);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void DeleteSkill_PersistedCoreSkill_IsRejectedEvenIfFlagIsCleared(bool clearFlag, bool detached)
    {
        var core = SeedSkill("Core Original", isCore: true);
        if (detached)
            _context.ChangeTracker.Clear();
        if (clearFlag)
            core.IsCore = false;

        Reject(() => _skillDao.DeleteSkill(core), "Core");

        using var verification = OpenVerificationContext();
        Assert.IsTrue(verification.Skills.Single().IsCore);
    }

    #endregion

    #region Assignment and Unassignment

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UpdateSkill_AssignToExistingOwner_PreservesOtherAssignedSkillsAndOwnerDefinition(bool archetypeOwner)
    {
        var skill = SeedSkill("Unassigned");
        var sibling = NewSkill("Existing Assignment");
        int ownerId;
        if (archetypeOwner)
        {
            var owner = SeedArchetype("Owner");
            ownerId = owner.Id;
            sibling.ArchetypeId = ownerId;
        }
        else
        {
            var owner = SeedMonster("Owner");
            ownerId = owner.Id;
            sibling.MonsterId = ownerId;
        }
        Seed(sibling);
        _context.ChangeTracker.Clear();

        if (archetypeOwner)
            skill.ArchetypeId = ownerId;
        else
            skill.MonsterId = ownerId;

        _skillDao.UpdateSkill(skill);

        using var verification = OpenVerificationContext();
        var expected = new[] { skill.Id, sibling.Id };
        if (archetypeOwner)
        {
            var owner = verification.Archetypes.Include(a => a.Skills).Single();
            Assert.AreEqual("Owner", owner.Name);
            CollectionAssert.AreEquivalent(expected, owner.Skills.Select(s => s.Id).ToArray());
            Assert.IsTrue(owner.Skills.All(s => s.MonsterId == null));
        }
        else
        {
            var owner = verification.Monsters.Include(m => m.Skills).Single();
            Assert.AreEqual("Owner", owner.Name);
            CollectionAssert.AreEquivalent(expected, owner.Skills.Select(s => s.Id).ToArray());
            Assert.IsTrue(owner.Skills.All(s => s.ArchetypeId == null));
        }
        Assert.AreEqual(2, verification.Skills.Count());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UpdateSkill_UnassignExistingOwner_PreservesSkillOtherAssignmentsAndOwner(bool archetypeOwner)
    {
        var skill = NewSkill("To Unassign");
        var sibling = NewSkill("Stays Assigned");
        int ownerId;
        if (archetypeOwner)
        {
            var owner = SeedArchetype("Owner");
            ownerId = owner.Id;
            skill.Archetype = owner;
            sibling.Archetype = owner;
        }
        else
        {
            var owner = SeedMonster("Owner");
            ownerId = owner.Id;
            skill.Monster = owner;
            sibling.Monster = owner;
        }

        _skillDao.AddSkill(skill);
        _skillDao.AddSkill(sibling);

        ClearOwner(skill);
        _skillDao.UpdateSkill(skill);

        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single(s => s.Id == skill.Id);
        AssertSkillMatches(skill, persisted);
        Assert.IsNull(persisted.ArchetypeId);
        Assert.IsNull(persisted.MonsterId);
        if (archetypeOwner)
        {
            var owner = verification.Archetypes.Include(a => a.Skills).Single(a => a.Id == ownerId);
            Assert.AreEqual(sibling.Id, owner.Skills.Single().Id);
        }
        else
        {
            var owner = verification.Monsters.Include(m => m.Skills).Single(m => m.Id == ownerId);
            Assert.AreEqual(sibling.Id, owner.Skills.Single().Id);
        }
        Assert.AreEqual(2, verification.Skills.Count());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UpdateSkill_DirectReassignmentToDifferentOwnerOfSameKind_IsRejected(bool archetypeOwner)
    {
        var skill = NewSkill("Assigned");
        int firstId;
        int secondId;
        if (archetypeOwner)
        {
            firstId = SeedArchetype("First").Id;
            secondId = SeedArchetype("Second").Id;
            skill.ArchetypeId = firstId;
        }
        else
        {
            firstId = SeedMonster("First").Id;
            secondId = SeedMonster("Second").Id;
            skill.MonsterId = firstId;
        }
        _skillDao.AddSkill(skill);
        _context.ChangeTracker.Clear();
        ClearOwner(skill);
        if (archetypeOwner)
            skill.ArchetypeId = secondId;
        else
            skill.MonsterId = secondId;

        Reject(() => _skillDao.UpdateSkill(skill), "Unassign");
        AssertOwnership(skill.Id, archetypeOwner ? firstId : null, archetypeOwner ? null : firstId);
    }

    [TestMethod]
    public void UpdateSkill_DirectReassignmentAcrossOwnerKinds_IsRejected()
    {
        var first = SeedArchetype("Archetype");
        var second = SeedMonster("Monster");
        var skill = NewSkill("Assigned");
        skill.ArchetypeId = first.Id;
        _skillDao.AddSkill(skill);
        _context.ChangeTracker.Clear();

        ClearOwner(skill);
        skill.MonsterId = second.Id;

        Reject(() => _skillDao.UpdateSkill(skill), "Unassign");
        AssertOwnership(skill.Id, first.Id, null);
    }

    [TestMethod]
    public void UpdateSkill_UnassignThenReassign_IsAllowed()
    {
        var first = SeedArchetype("Archetype");
        var second = SeedMonster("Monster");
        var skill = NewSkill("Transferable");
        skill.ArchetypeId = first.Id;
        _skillDao.AddSkill(skill);

        ClearOwner(skill);
        _skillDao.UpdateSkill(skill);
        AssertOwnership(skill.Id, null, null);

        skill.MonsterId = second.Id;
        _skillDao.UpdateSkill(skill);
        AssertOwnership(skill.Id, null, second.Id);

        using var verification = OpenVerificationContext();
        Assert.AreEqual(0, verification.Archetypes.Include(a => a.Skills).Single().Skills.Count);
        Assert.AreEqual(skill.Id, verification.Monsters.Include(m => m.Skills).Single().Skills.Single().Id);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UpdateSkill_AssignmentToCoreOwner_IsRejectedEvenIfProvidedOwnerFlagIsFalse(bool archetypeOwner)
    {
        var skill = SeedSkill("Unassigned");
        if (archetypeOwner)
        {
            var owner = SeedArchetype("Core Owner", isCore: true);
            _context.ChangeTracker.Clear();
            owner.IsCore = false;
            skill.Archetype = owner;
            skill.ArchetypeId = owner.Id;
        }
        else
        {
            var owner = SeedMonster("Core Owner", isCore: true);
            _context.ChangeTracker.Clear();
            owner.IsCore = false;
            skill.Monster = owner;
            skill.MonsterId = owner.Id;
        }

        Reject(() => _skillDao.UpdateSkill(skill), "Core");
        AssertOwnership(skill.Id, null, null);
        using var verification = OpenVerificationContext();
        Assert.IsTrue(archetypeOwner ? verification.Archetypes.Single().IsCore : verification.Monsters.Single().IsCore);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void UpdateSkill_CustomSkillAssignedToCoreOwner_CannotBeEditedOrUnassigned(bool archetypeOwner, bool unassign)
    {
        var skill = NewSkill("Legacy Assignment");
        int ownerId;
        if (archetypeOwner)
        {
            ownerId = SeedArchetype("Core Owner", isCore: true).Id;
            skill.ArchetypeId = ownerId;
        }
        else
        {
            ownerId = SeedMonster("Core Owner", isCore: true).Id;
            skill.MonsterId = ownerId;
        }

        Seed(skill); // Simulate a legacy/developer-created relationship.
        _context.ChangeTracker.Clear();
        if (unassign)
            ClearOwner(skill);
        else
            skill.Name = "Disallowed Edit";

        Reject(() => _skillDao.UpdateSkill(skill), "core");
        AssertOwnership(skill.Id, archetypeOwner ? ownerId : null, archetypeOwner ? null : ownerId);
        AssertPersistedName(skill.Id, "Legacy Assignment");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UpdateSkill_IncompatiblePersistedOwner_IsRejectedEvenWithForeignKeyOnly(bool archetypeOwner)
    {
        var skill = SeedSkill("Martial Skill");
        if (archetypeOwner)
        {
            var owner = SeedArchetype("Mage", ArchetypeType.Magical);
            _context.ChangeTracker.Clear();
            ClearOwner(skill);
            skill.ArchetypeId = owner.Id;
        }
        else
        {
            var owner = SeedMonster("Magical Creature", damage: DamageType.Magical);
            _context.ChangeTracker.Clear();
            ClearOwner(skill);
            skill.MonsterId = owner.Id;
        }

        Reject(() => _skillDao.UpdateSkill(skill), "incompatible");
        AssertOwnership(skill.Id, null, null);
    }

    [TestMethod]
    public void UpdateSkill_ForgedCompatibleDetachedOwner_CannotBypassPersistedClassification()
    {
        var skill = SeedSkill("Martial Skill");
        var owner = SeedArchetype("Actual Mage", ArchetypeType.Magical);
        _context.ChangeTracker.Clear();

        owner.ArchetypeType = ArchetypeType.Hybrid;
        skill.Archetype = owner;
        skill.ArchetypeId = owner.Id;

        Reject(() => _skillDao.UpdateSkill(skill), "incompatible");
        AssertOwnership(skill.Id, null, null);
        using var verification = OpenVerificationContext();
        Assert.AreEqual(ArchetypeType.Magical, verification.Archetypes.Single().ArchetypeType);
    }

    [TestMethod]
    public void UpdateSkill_DetachedOwnerGraph_DoesNotOverwriteOrInsertUnrelatedEntities()
    {
        var owner = SeedArchetype("Original Owner");
        var skill = SeedSkill("To Assign");
        _context.ChangeTracker.Clear();

        owner.Name = "Forged Name";
        owner.Skills.Add(NewSkill("Do Not Insert"));
        skill.Archetype = owner;
        skill.ArchetypeId = owner.Id;

        _skillDao.UpdateSkill(skill);

        using var verification = OpenVerificationContext();
        var persistedOwner = verification.Archetypes.Include(a => a.Skills).Single();
        Assert.AreEqual("Original Owner", persistedOwner.Name);
        Assert.AreEqual(skill.Id, persistedOwner.Skills.Single().Id);
        Assert.AreEqual(1, verification.Skills.Count());
    }

    [TestMethod]
    public void UpdateSkill_AssignedDefinitionCannotBeEditedIntoIncompatibleConfiguration()
    {
        var owner = SeedMonster("Goblin");
        var skill = NewSkill("Assigned");
        skill.MonsterId = owner.Id;
        _skillDao.AddSkill(skill);
        skill.TargetType = TargetType.AllEnemies;

        Reject(() => _skillDao.UpdateSkill(skill), "all enemies");

        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single();
        Assert.AreEqual(TargetType.SingleEnemy, persisted.TargetType);
        Assert.AreEqual(owner.Id, persisted.MonsterId);
    }

    [TestMethod]
    public void UpdateSkill_BothOwners_IsRejected()
    {
        var skill = SeedSkill("Unassigned");
        var archetype = SeedArchetype("Archetype");
        var monster = SeedMonster("Monster");
        skill.ArchetypeId = archetype.Id;
        skill.MonsterId = monster.Id;

        Reject(() => _skillDao.UpdateSkill(skill), "both");
        AssertOwnership(skill.Id, null, null);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UpdateSkill_MissingOwner_IsRejected(bool archetypeOwner)
    {
        var skill = SeedSkill("Unassigned");
        if (archetypeOwner)
            skill.ArchetypeId = 999;
        else
            skill.MonsterId = 999;

        Reject(() => _skillDao.UpdateSkill(skill), "could not be found");
        AssertOwnership(skill.Id, null, null);
    }

    [TestMethod]
    public void UpdateSkill_MismatchedForeignKeyAndNavigation_IsRejected()
    {
        var skill = SeedSkill("Unassigned");
        var original = SeedArchetype("One");
        var other = SeedArchetype("Two");
        _context.ChangeTracker.Clear();
        skill.ArchetypeId = original.Id;
        skill.Archetype = other;

        Reject(() => _skillDao.UpdateSkill(skill), "does not match");
        AssertOwnership(skill.Id, null, null);
    }

    #endregion

    #region Deletion

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DeleteSkill_UnassignedNonCoreSkill_RemovesOnlySelectedRow(bool detached)
    {
        var skill = SeedSkill("Delete");
        var other = SeedSkill("Retain");
        if (detached)
            _context.ChangeTracker.Clear();

        _skillDao.DeleteSkill(skill);

        using var verification = OpenVerificationContext();
        Assert.AreEqual(other.Id, verification.Skills.Single().Id);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteSkill_AssignedSkill_IsRejectedEvenWhenCallerClearsOwner(bool archetypeOwner)
    {
        var skill = NewSkill("Assigned");
        int ownerId;
        if (archetypeOwner)
        {
            ownerId = SeedArchetype("Owner").Id;
            skill.ArchetypeId = ownerId;
        }
        else
        {
            ownerId = SeedMonster("Owner").Id;
            skill.MonsterId = ownerId;
        }

        _skillDao.AddSkill(skill);
        _context.ChangeTracker.Clear();
        ClearOwner(skill);

        Reject(() => _skillDao.DeleteSkill(skill), "Unassign");
        AssertOwnership(skill.Id, archetypeOwner ? ownerId : null, archetypeOwner ? null : ownerId);
        AssertSkillCount(1);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteSkill_AfterUnassignment_PreservesOwnerAndSiblingSkills(bool archetypeOwner)
    {
        var skill = NewSkill("Delete");
        var sibling = NewSkill("Retain");
        if (archetypeOwner)
        {
            var owner = SeedArchetype("Owner");
            skill.ArchetypeId = sibling.ArchetypeId = owner.Id;
        }
        else
        {
            var owner = SeedMonster("Owner");
            skill.MonsterId = sibling.MonsterId = owner.Id;
        }
        _skillDao.AddSkill(skill);
        _skillDao.AddSkill(sibling);

        ClearOwner(skill);
        _skillDao.UpdateSkill(skill);
        _skillDao.DeleteSkill(skill);

        using var verification = OpenVerificationContext();
        Assert.AreEqual(sibling.Id, verification.Skills.Single().Id);
        Assert.AreEqual(sibling.Id,
            archetypeOwner
                ? verification.Archetypes.Include(a => a.Skills).Single().Skills.Single().Id
                : verification.Monsters.Include(m => m.Skills).Single().Skills.Single().Id);
    }

    [TestMethod]
    public void DeleteSkill_InvalidUnassignedLegacyDefinition_CanBeRemoved()
    {
        var skill = NewSkill("Invalid Legacy");
        skill.Power = 0;
        Seed(skill);

        _skillDao.DeleteSkill(skill);

        AssertSkillCount(0);
    }

    [TestMethod]
    public void DeleteSkill_PendingUnpersistedAssignment_IsRejected()
    {
        var skill = SeedSkill("Unassigned");
        var owner = SeedArchetype("Owner");
        skill.Archetype = owner;
        skill.ArchetypeId = owner.Id;

        Reject(() => _skillDao.DeleteSkill(skill), "pending assignment");
        AssertOwnership(skill.Id, null, null);
    }

    [TestMethod]
    public void DeleteSkill_MissingRow_IsRejected()
    {
        var skill = NewSkill("Missing");
        skill.Id = 999;

        Reject(() => _skillDao.DeleteSkill(skill), "could not be found");
        AssertSkillCount(0);
    }

    [TestMethod]
    public void DeleteSkill_WrongConcreteTypeForExistingId_IsRejected()
    {
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        var wrongType = NewSkill("Original", SkillType.MagicSkill);
        wrongType.Id = skill.Id;

        Reject(() => _skillDao.DeleteSkill(wrongType), "type");
        AssertSkillCount(1);
    }

    #endregion

    #region Argument and Relational Failure Safety

    [TestMethod]
    public void Constructor_NullContext_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new SkillDao(null!));
        Assert.AreEqual("context", exception.ParamName);
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _skillDao.AddSkill(null!));
        Assert.ThrowsException<ArgumentNullException>(() => _skillDao.UpdateSkill(null!));
        Assert.ThrowsException<ArgumentNullException>(() => _skillDao.DeleteSkill(null!));
        Assert.ThrowsException<ArgumentNullException>(() => _skillDao.GetSkillsByArchetype(null!));
        Assert.ThrowsException<ArgumentNullException>(() => _skillDao.GetSkillsByMonster(null!));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void UpdateAndDelete_NonPositiveId_AreRejected(int id)
    {
        var skill = NewSkill("Invalid Id");
        skill.Id = id;
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _skillDao.UpdateSkill(skill));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _skillDao.DeleteSkill(skill));
        AssertSkillCount(0);
    }

    [TestMethod]
    [DataRow("add")]
    [DataRow("update")]
    [DataRow("delete")]
    public void AdministrativeWrite_UnrelatedPendingChanges_AreRejectedWithoutFlushing(string action)
    {
        var original = SeedSkill("Original");
        var unrelated = SeedArchetype("Owner Original");
        unrelated.Name = "Unrelated Pending Change";

        switch (action)
        {
            case "add":
                Reject(() => _skillDao.AddSkill(NewSkill("Should Not Insert")), "unrelated");
                break;
            case "update":
                original.Name = "Should Not Update";
                Reject(() => _skillDao.UpdateSkill(original), "unrelated");
                break;
            case "delete":
                Reject(() => _skillDao.DeleteSkill(original), "unrelated");
                break;
            default: throw new AssertFailedException("Unexpected action.");
        }

        using var verification = OpenVerificationContext();
        Assert.AreEqual("Owner Original", verification.Archetypes.Single().Name);
        Assert.AreEqual("Original", verification.Skills.Single().Name);
    }

    [TestMethod]
    public void UpdateSkill_UnrelatedCoreSkillMutation_IsNotPersisted()
    {
        var custom = SeedSkill("Custom");
        var core = SeedSkill("Core", isCore: true);
        core.Name = "Disallowed";
        core.IsCore = false;
        custom.Name = "Custom Edit";

        Reject(() => _skillDao.UpdateSkill(custom));

        using var verification = OpenVerificationContext();
        Assert.AreEqual("Custom", verification.Skills.Single(s => s.Id == custom.Id).Name);
        var persistedCore = verification.Skills.Single(s => s.Id == core.Id);
        Assert.AreEqual("Core", persistedCore.Name);
        Assert.IsTrue(persistedCore.IsCore);
    }

    [TestMethod]
    public void AddSkill_DatabaseRejectsInsert_ClearsTrackerAndDoesNotRetry()
    {
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectSkillInsert
            BEFORE INSERT ON Skills
            WHEN NEW.Name = 'Rejected Insert'
            BEGIN SELECT RAISE(ABORT, 'Rejected test insert'); END;
            """);

        Assert.ThrowsException<DbUpdateException>(() => _skillDao.AddSkill(NewSkill("Rejected Insert")));
        AssertFailedWriteCleared();
        AssertSkillCount(0);

        _skillDao.AddSkill(NewSkill("Accepted Insert"));
        AssertSkillCount(1);
    }

    [TestMethod]
    public void UpdateSkill_DatabaseRejectsUpdate_ClearsTrackerAndDoesNotRetry()
    {
        var skill = SeedSkill("Original");
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectSkillUpdate
            BEFORE UPDATE ON Skills
            WHEN NEW.Name = 'Rejected Update'
            BEGIN SELECT RAISE(ABORT, 'Rejected test update'); END;
            """);

        skill.Name = "Rejected Update";
        skill.Power = 200;
        Assert.ThrowsException<DbUpdateException>(() => _skillDao.UpdateSkill(skill));
        AssertFailedWriteCleared();

        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single();
        Assert.AreEqual("Original", persisted.Name);
        Assert.AreEqual(100, persisted.Power);
    }

    [TestMethod]
    public void UpdateSkill_DatabaseRejectsAssignment_PreservesOriginalOwnership()
    {
        var skill = SeedSkill("Original");
        var owner = SeedArchetype("Owner");
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectSkillAssignment
            BEFORE UPDATE ON Skills
            WHEN NEW.ArchetypeId IS NOT NULL
            BEGIN SELECT RAISE(ABORT, 'Rejected test assignment'); END;
            """);
        skill.Archetype = owner;
        skill.ArchetypeId = owner.Id;

        Assert.ThrowsException<DbUpdateException>(() => _skillDao.UpdateSkill(skill));
        AssertFailedWriteCleared();

        AssertOwnership(skill.Id, null, null);
        using var verification = OpenVerificationContext();
        Assert.AreEqual(0, verification.Archetypes.Include(a => a.Skills).Single().Skills.Count);
    }

    [TestMethod]
    public void DeleteSkill_DatabaseRejectsDeletion_ClearsTrackerAndDoesNotRetry()
    {
        var skill = SeedSkill("Retain");
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectSkillDelete
            BEFORE DELETE ON Skills
            BEGIN SELECT RAISE(ABORT, 'Rejected test deletion'); END;
            """);

        Assert.ThrowsException<DbUpdateException>(() => _skillDao.DeleteSkill(skill));
        AssertFailedWriteCleared();
        AssertPersistedName(skill.Id, "Retain");
    }

    [TestMethod]
    public void Database_CheckConstraint_RejectsBothOwnersEvenWhenDaoIsBypassed()
    {
        var archetype = SeedArchetype("Archetype");
        var monster = SeedMonster("Monster");
        var skill = NewSkill("Two Owners");
        skill.ArchetypeId = archetype.Id;
        skill.MonsterId = monster.Id;

        _context.Skills.Add(skill);
        Assert.ThrowsException<DbUpdateException>(() => _context.SaveChanges());
        _context.ChangeTracker.Clear();

        AssertSkillCount(0);
    }

    [TestMethod]
    public void SkillRuntimeValues_AreNotPersisted()
    {
        var skill = (BossSkill)NewSkill("Boss", SkillType.BossSkill);
        skill.ElapsedTime = 12;
        skill.Phase = 3;

        _skillDao.AddSkill(skill);

        using var verification = OpenVerificationContext();
        var persisted = (BossSkill)verification.Skills.Single();
        AssertSkillMatches(skill, persisted);
        Assert.AreEqual(0, persisted.ElapsedTime);
        Assert.AreEqual(0, persisted.Phase);
    }

    #endregion

    #region Read Queries

    [TestMethod]
    public void ReadQueries_EmptyDatabase_ReturnsEmptyLists()
    {
        Assert.AreEqual(0, _skillDao.GetAllSkills().Count);
        Assert.AreEqual(0, _skillDao.GetAllNonCoreSkills().Count);
        Assert.AreEqual(0, _skillDao.GetSkillsByName("Absent").Count);
        Assert.AreEqual(0, _skillDao.GetSkillsByLevel(1).Count);
        Assert.AreEqual(0, _skillDao.GetArchetypes().Count);
        Assert.AreEqual(0, _skillDao.GetMonsters().Count);
        Assert.AreEqual(0, _skillDao.GetUnassignedSkills().Count);
        Assert.AreEqual(0, _skillDao.GetUnassignedNonCoreSkills().Count);
        Assert.AreEqual(0, _skillDao.GetAllAssignedNonCoreSkills().Count);
        Assert.AreEqual(0, _skillDao.GetUnassignedSkillsByMaxLevel(5).Count);
    }

    [TestMethod]
    public void GetAllSkills_ReturnsAllConcreteTypesIncludingCore()
    {
        var expected = Enum.GetValues<SkillType>().Select(type => SeedSkill(type.ToString(), type, type == SkillType.BossSkill)).ToArray();
        _context.ChangeTracker.Clear();

        var result = _skillDao.GetAllSkills();

        AssertIds(expected, result);
        foreach (var skill in expected)
            AssertSkillMatches(skill, result.Single(s => s.Id == skill.Id));
    }

    [TestMethod]
    [DataRow("Fireball", 2)]
    [DataRow("FIREBALL", 2)]
    [DataRow("Fire", 3)]
    [DataRow("Lightning", 0)]
    public void GetSkillsByName_ReturnsCaseInsensitivePartialMatches(string name, int count)
    {
        var first = SeedSkill("Fireball", SkillType.MagicSkill, isCore: true);
        var second = SeedSkill("Greater Fireball", SkillType.MagicSkill);
        var third = SeedSkill("Fire Blast", SkillType.MagicSkill);
        SeedSkill("Healing Light", SkillType.SupportSkill);
        _context.ChangeTracker.Clear();

        var result = _skillDao.GetSkillsByName(name);

        var expected = count switch
        {
            2 => new[] { first, second },
            3 => new[] { first, second, third },
            _ => Array.Empty<Skill>()
        };
        AssertIds(expected, result);
    }

    [TestMethod]
    public void GetAllNonCoreSkills_ReturnsCustomSkillsAndLoadsBothKindsOfOwnerNavigation()
    {
        var archetype = SeedArchetype("Archetype");
        var monster = SeedMonster("Monster");
        var assignedArchetype = SeedSkill("Archetype Skill", archetypeId: archetype.Id);
        var assignedMonster = SeedSkill("Monster Skill", monsterId: monster.Id);
        var unassigned = SeedSkill("Unassigned");
        SeedSkill("Core", isCore: true);
        _context.ChangeTracker.Clear();

        var result = _skillDao.GetAllNonCoreSkills();

        AssertIds([assignedArchetype, assignedMonster, unassigned], result);
        Assert.IsTrue(result.All(s => !s.IsCore));
        Assert.AreEqual(archetype.Id, result.Single(s => s.Id == assignedArchetype.Id).Archetype!.Id);
        Assert.AreEqual(monster.Id, result.Single(s => s.Id == assignedMonster.Id).Monster!.Id);
    }

    [TestMethod]
    public void GetAllNonCoreSkills_OnlyCoreRows_ReturnsEmpty()
    {
        SeedSkill("Core", isCore: true);
        _context.ChangeTracker.Clear();
        Assert.AreEqual(0, _skillDao.GetAllNonCoreSkills().Count);
    }

    [TestMethod]
    public void GetArchetypes_ReturnsDistinctAssociatedOwnersIncludingCore()
    {
        var first = SeedArchetype("First", isCore: true);
        var second = SeedArchetype("Second");
        SeedArchetype("No Skills");
        SeedSkill("First One", archetypeId: first.Id, isCore: true);
        SeedSkill("First Two", archetypeId: first.Id, isCore: true);
        SeedSkill("Second One", archetypeId: second.Id);
        SeedSkill("Unassigned");
        _context.ChangeTracker.Clear();

        CollectionAssert.AreEquivalent(new[] { first.Id, second.Id }, _skillDao.GetArchetypes().Select(a => a.Id).ToArray());
    }

    [TestMethod]
    public void GetMonsters_ReturnsDistinctAssociatedOwnersIncludingCore()
    {
        var first = SeedMonster("First", isCore: true);
        var second = SeedMonster("Second", ThreatLevel.Elite);
        SeedMonster("No Skills");
        SeedSkill("First One", monsterId: first.Id, isCore: true);
        SeedSkill("First Two", monsterId: first.Id, isCore: true);
        SeedSkill("Second One", monsterId: second.Id);
        SeedSkill("Unassigned");
        _context.ChangeTracker.Clear();

        CollectionAssert.AreEquivalent(new[] { first.Id, second.Id }, _skillDao.GetMonsters().Select(m => m.Id).ToArray());
    }

    [TestMethod]
    public void GetOwnerQueries_OnlyUnassignedSkills_ReturnsNoOwners()
    {
        SeedArchetype("Unassociated Archetype");
        SeedMonster("Unassociated Monster");
        SeedSkill("Unassigned");
        _context.ChangeTracker.Clear();

        Assert.AreEqual(0, _skillDao.GetArchetypes().Count);
        Assert.AreEqual(0, _skillDao.GetMonsters().Count);
    }

    [TestMethod]
    public void GetSkillsByLevel_ReturnsExactLevelAcrossCoreAndCustom()
    {
        SeedSkill("Level One", level: 1);
        var first = SeedSkill("Level Two Core", level: 2, isCore: true);
        var second = SeedSkill("Level Two Custom", level: 2);
        SeedSkill("Level Three", level: 3);
        _context.ChangeTracker.Clear();

        AssertIds([first, second], _skillDao.GetSkillsByLevel(2));
        Assert.AreEqual(0, _skillDao.GetSkillsByLevel(4).Count);
    }

    [TestMethod]
    public void GetSkillsByArchetype_ReturnsOnlySelectedOwnersSkills()
    {
        var first = SeedArchetype("First");
        var second = SeedArchetype("Second");
        var empty = SeedArchetype("Empty");
        var monster = SeedMonster("Monster");
        var one = SeedSkill("One", archetypeId: first.Id);
        var two = SeedSkill("Two", archetypeId: first.Id, isCore: true);
        SeedSkill("Other", archetypeId: second.Id);
        SeedSkill("Monster Skill", monsterId: monster.Id);
        SeedSkill("Unassigned");
        _context.ChangeTracker.Clear();

        AssertIds([one, two], _skillDao.GetSkillsByArchetype(first));
        Assert.AreEqual(0, _skillDao.GetSkillsByArchetype(empty).Count);
    }

    [TestMethod]
    public void GetSkillsByMonster_ReturnsOnlySelectedOwnersSkills()
    {
        var first = SeedMonster("First");
        var second = SeedMonster("Second");
        var empty = SeedMonster("Empty");
        var archetype = SeedArchetype("Archetype");
        var one = SeedSkill("One", monsterId: first.Id);
        var two = SeedSkill("Two", monsterId: first.Id, isCore: true);
        SeedSkill("Other", monsterId: second.Id);
        SeedSkill("Archetype Skill", archetypeId: archetype.Id);
        SeedSkill("Unassigned");
        _context.ChangeTracker.Clear();

        AssertIds([one, two], _skillDao.GetSkillsByMonster(first));
        Assert.AreEqual(0, _skillDao.GetSkillsByMonster(empty).Count);
    }

    [TestMethod]
    public void OwnershipQueries_FilterAssignedUnassignedAndCoreIndependently()
    {
        var archetype = SeedArchetype("Archetype");
        var monster = SeedMonster("Monster");
        var unassignedCore = SeedSkill("Unassigned Core", isCore: true);
        var unassignedCustom = SeedSkill("Unassigned Custom");
        var archetypeCustom = SeedSkill("Archetype Custom", archetypeId: archetype.Id);
        var monsterCustom = SeedSkill("Monster Custom", monsterId: monster.Id);
        SeedSkill("Archetype Core", archetypeId: archetype.Id, isCore: true);
        SeedSkill("Monster Core", monsterId: monster.Id, isCore: true);
        _context.ChangeTracker.Clear();

        AssertIds([unassignedCore, unassignedCustom], _skillDao.GetUnassignedSkills());
        AssertIds([unassignedCustom], _skillDao.GetUnassignedNonCoreSkills());

        var assigned = _skillDao.GetAllAssignedNonCoreSkills();
        AssertIds([archetypeCustom, monsterCustom], assigned);
        Assert.AreEqual(archetype.Id, assigned.Single(s => s.Id == archetypeCustom.Id).Archetype!.Id);
        Assert.AreEqual(monster.Id, assigned.Single(s => s.Id == monsterCustom.Id).Monster!.Id);
    }

    [TestMethod]
    public void GetUnassignedSkills_AllSkillsAssigned_ReturnsEmpty()
    {
        var archetype = SeedArchetype("Archetype");
        var monster = SeedMonster("Monster");
        SeedSkill("Archetype", archetypeId: archetype.Id);
        SeedSkill("Monster", monsterId: monster.Id);
        _context.ChangeTracker.Clear();

        Assert.AreEqual(0, _skillDao.GetUnassignedSkills().Count);
        Assert.AreEqual(0, _skillDao.GetUnassignedNonCoreSkills().Count);
    }

    [TestMethod]
    public void GetUnassignedNonCoreSkills_OnlyCoreUnassignedAndCustomAssigned_ReturnsEmpty()
    {
        var owner = SeedArchetype("Owner");
        SeedSkill("Core Unassigned", isCore: true);
        SeedSkill("Custom Assigned", archetypeId: owner.Id);
        _context.ChangeTracker.Clear();

        Assert.AreEqual(0, _skillDao.GetUnassignedNonCoreSkills().Count);
    }

    [TestMethod]
    public void GetAllAssignedNonCoreSkills_OnlyCoreAssignedAndCustomUnassigned_ReturnsEmpty()
    {
        var owner = SeedMonster("Owner");
        SeedSkill("Core Assigned", isCore: true, monsterId: owner.Id);
        SeedSkill("Custom Unassigned");
        _context.ChangeTracker.Clear();

        Assert.AreEqual(0, _skillDao.GetAllAssignedNonCoreSkills().Count);
    }

    [TestMethod]
    public void GetUnassignedSkillsByMaxLevel_IncludesCoreAndCustomAtOrBelowMaximum_ExcludesAssigned()
    {
        var archetype = SeedArchetype("Archetype");
        var monster = SeedMonster("Monster");
        var low = SeedSkill("Low", level: 1, isCore: true);
        var exact = SeedSkill("Exact", level: 3);
        var aoe = NewSkill("All Enemy Template");
        aoe.TargetType = TargetType.AllEnemies;
        aoe.RequiredLevel = 3;
        Seed(aoe);
        SeedSkill("Above", level: 4);
        SeedSkill("Assigned Archetype", level: 2, archetypeId: archetype.Id);
        SeedSkill("Assigned Monster", level: 2, monsterId: monster.Id);
        _context.ChangeTracker.Clear();

        // Preserve the generation query contract; runtime selection applies caster restrictions separately.
        AssertIds([low, exact, aoe], _skillDao.GetUnassignedSkillsByMaxLevel(3));
        Assert.AreEqual(0, _skillDao.GetUnassignedSkillsByMaxLevel(0).Count);
    }

    [TestMethod]
    public void GetUnassignedSkillsByMaxLevel_NoEligibleSkills_ReturnsEmpty()
    {
        var owner = SeedMonster("Owner");
        SeedSkill("Above", level: 5);
        SeedSkill("Assigned", level: 1, monsterId: owner.Id);
        _context.ChangeTracker.Clear();

        Assert.AreEqual(0, _skillDao.GetUnassignedSkillsByMaxLevel(3).Count);
    }

    #endregion

    #region Test Helpers

    private GameContext OpenVerificationContext() => new(_options);

    // Trusted test seeding bypasses the administrative DAO, but not relational constraints.
    // This mirrors developer-created core rows and avoids using the method under test to
    // arrange rejected updates or reads.
    private void Seed(Skill skill)
    {
        _context.Skills.Add(skill);
        _context.SaveChanges();
    }

    private Skill SeedSkill(string name, SkillType type = SkillType.MartialSkill, bool isCore = false,
        int level = 1, int? archetypeId = null, int? monsterId = null)
    {
        var skill = NewSkill(name, type);
        skill.IsCore = isCore;
        skill.RequiredLevel = level;
        skill.ArchetypeId = archetypeId;
        skill.MonsterId = monsterId;
        Seed(skill);
        return skill;
    }

    private Archetype SeedArchetype(string name, ArchetypeType type = ArchetypeType.Hybrid, bool isCore = false)
    {
        var owner = CreateArchetype(name, type);
        owner.IsCore = isCore;
        _context.Archetypes.Add(owner);
        _context.SaveChanges();
        return owner;
    }

    private Monster SeedMonster(string name, ThreatLevel threat = ThreatLevel.Low, DamageType damage = DamageType.Hybrid, bool isCore = false)
    {
        var owner = NewMonster(name, threat, damage);
        owner.IsCore = isCore;
        _context.Monsters.Add(owner);
        _context.SaveChanges();
        return owner;
    }

    private static Monster NewMonster(string name, ThreatLevel threat = ThreatLevel.Low, DamageType damage = DamageType.Hybrid)
    {
        var type = threat switch
        {
            ThreatLevel.Elite => TestMonsterType.Elite,
            ThreatLevel.Boss => TestMonsterType.Boss,
            _ => TestMonsterType.Common
        };
        var monster = CreateMonster(name, threat, damage, type);
        monster.Mythos = MythosType.Primordial;
        monster.CreatureFamily = CreatureFamily.Beast;
        return monster;
    }

    // Explicitly valid fixtures, independent of the factory/validator implementations.
    private static Skill NewSkill(string name, SkillType type = SkillType.MartialSkill)
    {
        Skill skill = type switch
        {
            SkillType.MartialSkill => new MartialSkill { DamageType = DamageType.Martial },
            SkillType.MagicSkill => new MagicSkill { DamageType = DamageType.Magical },
            SkillType.SupportSkill => new SupportSkill { StatAffected = StatType.Health, SupportEffect = SupportEffectType.Boost, Duration = 0 },
            SkillType.UltimateSkill => new UltimateSkill { DamageType = DamageType.Hybrid },
            SkillType.BossSkill => new BossSkill { DamageType = DamageType.Hybrid },
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        skill.Name = name;
        skill.Description = "Test skill definition.";
        skill.SkillType = type.ToString();
        skill.SkillCategory = type switch
        {
            SkillType.SupportSkill => SkillCategory.Support,
            SkillType.UltimateSkill or SkillType.BossSkill => SkillCategory.Ultimate,
            _ => SkillCategory.Basic
        };
        skill.RequiredLevel = 1;
        skill.Power = 100;
        skill.Cost = 2;
        skill.Cooldown = 3;
        skill.TargetType = type == SkillType.SupportSkill ? TargetType.Self : TargetType.SingleEnemy;
        skill.MinimumThreatLevel = type == SkillType.BossSkill ? ThreatLevel.Boss : null;
        return skill;
    }

    private static void Invalidate(Skill skill, string field)
    {
        switch (field)
        {
            case "Name": skill.Name = " "; break;
            case "Description": skill.Description = ""; break;
            case "Level": skill.RequiredLevel = 0; break;
            case "Power": skill.Power = 0; break;
            case "Cost": skill.Cost = -1; break;
            case "Cooldown": skill.Cooldown = -1; break;
            case "Target": skill.TargetType = TargetType.SingleAlly; break;
            case "DamageType": ((DamageSkill)skill).DamageType = DamageType.Magical; break;
            case "Discriminator": skill.SkillType = nameof(MagicSkill); break;
            case "Category": skill.SkillCategory = SkillCategory.Ultimate; break;
            case "Threat": skill.MinimumThreatLevel = (ThreatLevel)99; break;
            default: throw new AssertFailedException($"Unknown field {field}.");
        }
    }

    private static void ClearOwner(Skill skill)
    {
        skill.Archetype = null;
        skill.ArchetypeId = null;
        skill.Monster = null;
        skill.MonsterId = null;
    }

    private void Reject(Action operation, string? expectedMessage = null)
    {
        var exception = Assert.ThrowsException<InvalidOperationException>(operation);
        if (expectedMessage != null)
            Assert.IsTrue(exception.Message.Contains(expectedMessage, StringComparison.OrdinalIgnoreCase), exception.Message);
        AssertFailedWriteCleared();
    }

    private void AssertFailedWriteCleared()
    {
        Assert.AreEqual(0, _context.ChangeTracker.Entries().Count(), "Rejected writes must clear the failed tracked graph.");
        Assert.AreEqual(0, _context.SaveChanges(), "A later save must not retry the rejected operation.");
    }

    private void AssertSkillCount(int count)
    {
        using var verification = OpenVerificationContext();
        Assert.AreEqual(count, verification.Skills.Count());
    }

    private void AssertPersistedName(int skillId, string expectedName)
    {
        using var verification = OpenVerificationContext();
        Assert.AreEqual(expectedName, verification.Skills.Single(s => s.Id == skillId).Name);
    }

    private void AssertOwnership(int skillId, int? archetypeId, int? monsterId)
    {
        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single(s => s.Id == skillId);
        Assert.AreEqual(archetypeId, persisted.ArchetypeId);
        Assert.AreEqual(monsterId, persisted.MonsterId);
    }

    private static void AssertIds(IEnumerable<Skill> expected, IEnumerable<Skill> actual)
    {
        CollectionAssert.AreEquivalent(expected.Select(s => s.Id).ToArray(), actual.Select(s => s.Id).ToArray());
    }

    private static void AssertSkillMatches(Skill expected, Skill actual)
    {
        Assert.AreEqual(expected.Id, actual.Id);
        Assert.AreEqual(expected.GetType(), actual.GetType());
        Assert.AreEqual(expected.SkillType, actual.SkillType);
        Assert.AreEqual(expected.SkillCategory, actual.SkillCategory);
        Assert.AreEqual(expected.Name, actual.Name);
        Assert.AreEqual(expected.Description, actual.Description);
        Assert.AreEqual(expected.IsCore, actual.IsCore);
        Assert.AreEqual(expected.RequiredLevel, actual.RequiredLevel);
        Assert.AreEqual(expected.MinimumThreatLevel, actual.MinimumThreatLevel);
        Assert.AreEqual(expected.Cost, actual.Cost);
        Assert.AreEqual(expected.Power, actual.Power);
        Assert.AreEqual(expected.Cooldown, actual.Cooldown);
        Assert.AreEqual(expected.TargetType, actual.TargetType);
        Assert.AreEqual(expected.ArchetypeId, actual.ArchetypeId);
        Assert.AreEqual(expected.MonsterId, actual.MonsterId);

        if (expected is DamageSkill expectedDamage)
            Assert.AreEqual(expectedDamage.DamageType, ((DamageSkill)actual).DamageType);
        if (expected is SupportSkill expectedSupport)
        {
            var actualSupport = (SupportSkill)actual;
            Assert.AreEqual(expectedSupport.Duration, actualSupport.Duration);
            Assert.AreEqual(expectedSupport.StatAffected, actualSupport.StatAffected);
            Assert.AreEqual(expectedSupport.SupportEffect, actualSupport.SupportEffect);
        }
    }

    #endregion
}