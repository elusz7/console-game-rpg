using ConsoleGame.GameDao;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class SkillManagementIntegrationTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<GameContext> _options = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private SkillManagement _management = null!;
    private Skill? _selectedSkill;

    private Queue<(int Max, int Choice)> _choices = null!;
    private Queue<(string Prompt, string? Value)> _texts = null!;
    private Queue<(string Prompt, bool Confirm, Action? Before)> _confirmations = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _options = new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options;
        _context = new GameContext(_options);
        _context.Database.EnsureCreated();
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _management = new SkillManagement(_input.Object, _output.Object, new SkillDao(_context),
            new MonsterDao(_context), new ArchetypeDao(_context));
        InitializeInputScript();
    }

    [TestCleanup]
    public void Cleanup()
    {
        try
        {
            Assert.AreEqual(0, _choices.Count, "Unused menu choices.");
            Assert.AreEqual(0, _texts.Count, "Unused text inputs.");
            Assert.AreEqual(0, _confirmations.Count, "Unused confirmations.");
            _input.Verify();
        }
        finally
        {
            _context.Dispose();
            _connection.Dispose();
        }
    }

    #region Creation

    [TestMethod]
    [DataRow(SkillType.MartialSkill, typeof(MartialSkill), SkillCategory.Basic)]
    [DataRow(SkillType.MagicSkill, typeof(MagicSkill), SkillCategory.Basic)]
    [DataRow(SkillType.SupportSkill, typeof(SupportSkill), SkillCategory.Support)]
    [DataRow(SkillType.UltimateSkill, typeof(UltimateSkill), SkillCategory.Ultimate)]
    [DataRow(SkillType.BossSkill, typeof(BossSkill), SkillCategory.Ultimate)]
    public void CreateSkill_Confirmed_PersistsCompleteCustomDefinition(SkillType type, Type concreteType, SkillCategory category)
    {
        PlanCreation(type);
        Confirm("creation of skill [Created]", true, () => AssertSkillCount(0));

        _management.CreateSkill();

        using var verification = OpenVerificationContext();
        var skill = verification.Skills.Single();
        Assert.IsTrue(skill.Id > 0);
        Assert.AreEqual(concreteType, skill.GetType());
        Assert.AreEqual(type.ToString(), skill.SkillType);
        Assert.AreEqual(category, skill.SkillCategory);
        Assert.AreEqual("Created", skill.Name);
        Assert.AreEqual("Description", skill.Description);
        Assert.AreEqual(125, skill.Power);
        Assert.AreEqual(4, skill.RequiredLevel);
        Assert.AreEqual(3, skill.Cost);
        Assert.AreEqual(5, skill.Cooldown);
        Assert.IsFalse(skill.IsCore);
        AssertUnassigned(skill);
        Assert.AreEqual(0, skill.ElapsedTime);
        if (skill is MartialSkill martial)
            Assert.AreEqual(DamageType.Hybrid, martial.DamageType);
        if (skill is MagicSkill magic)
        {
            Assert.AreEqual(DamageType.Magical, magic.DamageType);
            Assert.AreEqual(TargetType.AllEnemies, magic.TargetType);
        }
        if (skill is SupportSkill support)
        {
            Assert.AreEqual(TargetType.AllAllies, support.TargetType);
            Assert.AreEqual(ThreatLevel.High, support.MinimumThreatLevel);
            Assert.AreEqual(StatType.Defense, support.StatAffected);
            Assert.AreEqual(SupportEffectType.Boost, support.SupportEffect);
            Assert.AreEqual(2, support.Duration);
        }
        if (skill is UltimateSkill ultimate)
        {
            Assert.AreEqual(DamageType.Magical, ultimate.DamageType);
            Assert.AreEqual(ThreatLevel.Elite, ultimate.MinimumThreatLevel);
        }
        if (skill is BossSkill boss)
        {
            Assert.AreEqual(ThreatLevel.Boss, boss.MinimumThreatLevel);
            Assert.AreEqual(TargetType.SingleEnemy, boss.TargetType);
            Assert.AreEqual(DamageType.Hybrid, boss.DamageType);
            Assert.AreEqual(0, boss.Phase);
        }
        SkillDefinitionRules.ValidateForPersistence(skill);
        Message("created successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void CreateSkill_CancelledDuringSupportDuration_DoesNotInsertPartialSkill()
    {
        Choices((5, 3), (5, 1), (6, 4), (6, 1));
        Text(("Enter skill name", "Cancelled"), ("Enter skill description", "Description"),
            ("Enter skill power (%)", "100"), ("Enter required level", "1"), ("Enter resource cost", "2"),
            ("Enter cooldown", "3"), ("Enter support duration", null));

        _management.CreateSkill();

        AssertSkillCount(0);
        Assert.AreEqual(0, _context.SaveChanges());
        Message("Skill creation cancelled.");
    }

    [TestMethod]
    public void CreateSkill_ConfirmationDeclined_DoesNotInsert()
    {
        PlanCreation(SkillType.MartialSkill);
        Confirm("creation of skill [Created]", false);

        _management.CreateSkill();

        AssertSkillCount(0);
        Assert.AreEqual(0, _context.SaveChanges());
        NoSuccess();
    }

    [TestMethod]
    public void CreateSkill_DuplicateCoreName_RetriesAndPersistsOnlyNewName()
    {
        var core = SeedSkill("Core Strike", core: true);
        Choices((5, 1), (2, 1), (2, 1), (6, 1));
        Text(("Enter skill name", " core STRIKE "), ("Enter skill name", "New Strike"),
            ("Enter skill description", "Description"), ("Enter skill power (%)", "100"),
            ("Enter required level", "1"), ("Enter resource cost", "0"), ("Enter cooldown", "0"));
        Confirm("creation of skill [New Strike]", true);

        _management.CreateSkill();

        using var verification = OpenVerificationContext();
        Assert.AreEqual(2, verification.Skills.Count());
        Assert.IsTrue(verification.Skills.Single(s => s.Id == core.Id).IsCore);
        Assert.IsFalse(verification.Skills.Single(s => s.Name == "New Strike").IsCore);
        Message("already exists", ConsoleColor.Yellow);
    }

    [TestMethod]
    public void CreateSkill_DatabaseRejectsInsert_PropagatesAndDoesNotRetry()
    {
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectSkillCreation
            BEFORE INSERT ON Skills
            WHEN NEW.Name = 'Created'
            BEGIN SELECT RAISE(ABORT, 'Rejected creation'); END;
            """);
        PlanCreation(SkillType.MagicSkill);
        Confirm("creation of skill [Created]", true);

        Assert.ThrowsException<DbUpdateException>(() => _management.CreateSkill());

        AssertFailedWriteCleared();
        AssertSkillCount(0);
        NoSuccess();
    }

    #endregion

    #region Editing

    [TestMethod]
    public void EditSkill_Confirmed_ChangesDefinitionWithoutMutatingOwnerOrOtherSkills()
    {
        var owner = SeedArchetype();
        var original = SeedSkill("Original", archetypeId: owner.Id);
        var sibling = SeedSkill("Sibling", archetypeId: owner.Id);
        _context.ChangeTracker.Clear();
        SelectSkill("edit", original.Id);
        Choices((10, 1), (10, 2), (10, 3), (10, 4), (10, 5), (10, 6), (10, 7), (2, 2), (10, 8), (2, 2), (10, 10));
        Text(("Enter new skill name", "Updated"), ("Enter new skill description", "Updated description"),
            ("Enter new skill power (%)", "250"), ("Enter new required level", "8"),
            ("Enter new resource cost", "6"), ("Enter new cooldown", "7"));
        Confirm(SavePrompt(original), true, () =>
        {
            Assert.IsNotNull(_selectedSkill);
            AssertOriginal(_selectedSkill);
            using var before = OpenVerificationContext();
            AssertOriginal(before.Skills.Single(s => s.Id == original.Id));
        });

        _management.EditSkill();

        using var verification = OpenVerificationContext();
        var persisted = (MartialSkill)verification.Skills.Single(s => s.Id == original.Id);
        Assert.AreEqual("Updated", persisted.Name);
        Assert.AreEqual("Updated description", persisted.Description);
        Assert.AreEqual(250, persisted.Power);
        Assert.AreEqual(8, persisted.RequiredLevel);
        Assert.AreEqual(6, persisted.Cost);
        Assert.AreEqual(7, persisted.Cooldown);
        Assert.AreEqual(TargetType.AllEnemies, persisted.TargetType);
        Assert.AreEqual(DamageType.Hybrid, persisted.DamageType);
        Assert.AreEqual(nameof(MartialSkill), persisted.SkillType);
        Assert.AreEqual(SkillCategory.Basic, persisted.SkillCategory);
        Assert.IsFalse(persisted.IsCore);
        Assert.AreEqual(owner.Id, persisted.ArchetypeId);
        Assert.IsNull(persisted.MonsterId);
        var persistedOwner = verification.Archetypes.Include(a => a.Skills).Single();
        Assert.AreEqual(owner.Name, persistedOwner.Name);
        Assert.AreEqual(owner.HealthBase, persistedOwner.HealthBase);
        Assert.AreEqual(owner.ArchetypeType, persistedOwner.ArchetypeType);
        CollectionAssert.AreEquivalent(new[] { original.Id, sibling.Id }, persistedOwner.Skills.Select(s => s.Id).ToArray());
        Assert.AreEqual("Sibling", verification.Skills.Single(s => s.Id == sibling.Id).Name);
        Message("updated successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void EditSkill_DeclineSaveThenDiscard_LeavesTrackedAndPersistedDefinitionUnchanged()
    {
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        SelectSkill("edit", skill.Id);
        Choices((10, 3), (10, 10), (10, 0));
        Text(("Enter new skill power (%)", "250"));
        Confirm(SavePrompt(skill), false);
        Confirm("discarding unsaved changes to [Original]", true);

        _management.EditSkill();

        Assert.IsNotNull(_selectedSkill);
        AssertOriginal(_selectedSkill);
        Assert.AreEqual(0, _context.SaveChanges());
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Skills.Single());
        NoSuccess();
    }

    [TestMethod]
    public void EditSkill_SupportCompositeCancellation_DoesNotPersistPartialConfiguration()
    {
        var skill = SeedSkill("Original", SkillType.SupportSkill);
        skill.Cooldown = 0;
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        SelectSkill("edit", skill.Id);
        Choices((10, 7), (5, 2), (5, 1), (10, 0));
        Text(("Enter cooldown for a timed support effect", "3"), ("Enter support duration", null));

        _management.EditSkill();

        Assert.AreEqual(0, _context.SaveChanges());
        using var verification = OpenVerificationContext();
        var persisted = (SupportSkill)verification.Skills.Single();
        Assert.AreEqual(TargetType.Self, persisted.TargetType);
        Assert.AreEqual(StatType.Health, persisted.StatAffected);
        Assert.AreEqual(SupportEffectType.Boost, persisted.SupportEffect);
        Assert.AreEqual(0, persisted.Duration);
        Assert.AreEqual(0, persisted.Cooldown);
        Message("Field edit cancelled.");
    }

    [TestMethod]
    public void EditSkill_SupportCompositeSave_PersistsTargetStatEffectCooldownDurationTogether()
    {
        var skill = SeedSkill("Original", SkillType.SupportSkill);
        skill.Cooldown = 0;
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        SelectSkill("edit", skill.Id);
        Choices((10, 7), (5, 2), (5, 1), (10, 10));
        Text(("Enter cooldown for a timed support effect", "4"), ("Enter support duration", "3"));
        Confirm(SavePrompt(skill), true);

        _management.EditSkill();

        using var verification = OpenVerificationContext();
        var persisted = (SupportSkill)verification.Skills.Single();
        Assert.AreEqual(TargetType.SingleEnemy, persisted.TargetType);
        Assert.AreEqual(StatType.Attack, persisted.StatAffected);
        Assert.AreEqual(SupportEffectType.Reduce, persisted.SupportEffect);
        Assert.AreEqual(4, persisted.Cooldown);
        Assert.AreEqual(3, persisted.Duration);
        SkillDefinitionRules.ValidateForPersistence(persisted);
    }

    [TestMethod]
    public void EditSkill_LegacyBossRepair_PersistsOnlyAfterSave()
    {
        var skill = NewSkill("Original", SkillType.BossSkill);
        skill.TargetType = TargetType.AllEnemies;
        skill.MinimumThreatLevel = null;
        Seed(skill);
        _context.ChangeTracker.Clear();
        SelectSkill("edit", skill.Id);
        Choices((8, 8));
        Confirm(SavePrompt(skill), true, () =>
        {
            using var before = OpenVerificationContext();
            var original = before.Skills.Single();
            Assert.AreEqual(TargetType.AllEnemies, original.TargetType);
            Assert.IsNull(original.MinimumThreatLevel);
        });

        _management.EditSkill();

        using var verification = OpenVerificationContext();
        var persisted = (BossSkill)verification.Skills.Single();
        Assert.AreEqual(TargetType.SingleEnemy, persisted.TargetType);
        Assert.AreEqual(ThreatLevel.Boss, persisted.MinimumThreatLevel);
        Assert.AreEqual(nameof(BossSkill), persisted.SkillType);
        Message("Legacy boss targeting", ConsoleColor.Yellow);
        Message("updated successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void EditSkill_AssignedMonsterCannotUseAllEnemySkill_LeavesDefinitionUnchanged()
    {
        var monster = SeedMonster();
        var skill = SeedSkill("Original", monsterId: monster.Id);
        _context.ChangeTracker.Clear();
        SelectSkill("edit", skill.Id);
        Choices((10, 7), (2, 2), (10, 10), (10, 0));
        Confirm("discarding unsaved changes to [Original]", true);

        _management.EditSkill();

        Assert.AreEqual(0, _context.SaveChanges());
        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single();
        Assert.AreEqual(TargetType.SingleEnemy, persisted.TargetType);
        Assert.AreEqual(monster.Id, persisted.MonsterId);
        Message("Monsters cannot use skills targeting all enemies.", ConsoleColor.Yellow);
        NoSuccess();
    }

    [TestMethod]
    public void EditSkill_DatabaseRejectsUpdate_RestoresSelectedObjectAndDatabaseDefinition()
    {
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectSkillEdit
            BEFORE UPDATE ON Skills
            WHEN NEW.Power = 250
            BEGIN SELECT RAISE(ABORT, 'Rejected edit'); END;
            """);
        SelectSkill("edit", skill.Id);
        Choices((10, 3), (10, 10));
        Text(("Enter new skill power (%)", "250"));
        Confirm(SavePrompt(skill), true);

        Assert.ThrowsException<DbUpdateException>(() => _management.EditSkill());

        Assert.IsNotNull(_selectedSkill);
        AssertOriginal(_selectedSkill);
        AssertFailedWriteCleared();
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Skills.Single());
        NoSuccess();
    }

    #endregion

    #region Core Protection

    [TestMethod]
    [DataRow("edit")]
    [DataRow("assign")]
    [DataRow("unassign")]
    [DataRow("delete")]
    public void AdministrativeActions_CoreOnlyDefinitions_AreNotOffered(string action)
    {
        var owner = SeedArchetype();
        var skill = SeedSkill("Core", core: true, archetypeId: action == "unassign" ? owner.Id : null);
        _context.ChangeTracker.Clear();

        Execute(action);

        Message($"No skills available to {action}.", ConsoleColor.Yellow);
        _input.Verify(i => i.Selector(It.IsAny<List<Skill>>(), It.IsAny<Func<Skill, string>>(), It.IsAny<string>(), It.IsAny<Func<Skill, ConsoleColor>?>()), Times.Never);
        Assert.AreEqual(0, _context.SaveChanges());
        using var verification = OpenVerificationContext();
        Assert.IsTrue(verification.Skills.Single(s => s.Id == skill.Id).IsCore);
    }

    [TestMethod]
    [DataRow("edit", true)]
    [DataRow("edit", false)]
    [DataRow("unassign", true)]
    [DataRow("unassign", false)]
    public void EditOrUnassign_CustomSkillLinkedToCoreOwner_IsBlocked(string action, bool archetypeOwner)
    {
        var ownerId = archetypeOwner ? SeedArchetype(core: true).Id : SeedMonster(core: true).Id;
        var skill = SeedSkill("Original", archetypeId: archetypeOwner ? ownerId : null, monsterId: archetypeOwner ? null : ownerId);
        _context.ChangeTracker.Clear();
        SelectSkill(action, skill.Id);

        Execute(action);

        AssertOwnership(skill.Id, archetypeOwner ? ownerId : null, archetypeOwner ? null : ownerId);
        Assert.AreEqual(0, _context.SaveChanges());
        Message(action == "edit" ? "Skills assigned to core definitions cannot be modified." : "Skills cannot be removed from core definitions.", ConsoleColor.Yellow);
        NoSuccess();
    }

    #endregion

    #region Assignment

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AssignSkill_Confirmed_PersistsRelationshipAndPreservesOtherAssignments(bool archetypeOwner)
    {
        var ownerId = archetypeOwner ? SeedArchetype().Id : SeedMonster().Id;
        var sibling = SeedSkill("Sibling", archetypeId: archetypeOwner ? ownerId : null, monsterId: archetypeOwner ? null : ownerId);
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();

        SelectSkill("assign", skill.Id);
        PlanOwnerSelection(archetypeOwner, ownerId);
        Confirm(OwnerPrompt("assignment", skill, archetypeOwner, ownerId), true,
            () => AssertOwnership(skill.Id, null, null));

        _management.AssignSkill();

        AssertOwnership(skill.Id, archetypeOwner ? ownerId : null, archetypeOwner ? null : ownerId);
        AssertOwnerMembers(archetypeOwner, ownerId, skill.Id, sibling.Id);
        AssertSkillCount(2);
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Skills.Single(s => s.Id == skill.Id));
        Message("assigned successfully", ConsoleColor.Green);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AssignSkill_ConfirmationDeclined_DoesNotPersistOwnership(bool archetypeOwner)
    {
        var ownerId = archetypeOwner ? SeedArchetype().Id : SeedMonster().Id;
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        SelectSkill("assign", skill.Id);
        PlanOwnerSelection(archetypeOwner, ownerId);
        Confirm(OwnerPrompt("assignment", skill, archetypeOwner, ownerId), false);

        _management.AssignSkill();

        AssertOwnership(skill.Id, null, null);
        AssertOwnerMembers(archetypeOwner, ownerId);
        Assert.AreEqual(0, _context.SaveChanges());
        AssertUnassigned(_selectedSkill!);
        Message("Skill assignment cancelled.");
    }

    [TestMethod]
    public void AssignSkill_CoreAndIncompatibleArchetypesExcluded_OnlyEligibleOwnerIsSelectable()
    {
        var valid = SeedArchetype();
        SeedArchetype(name: "Core", core: true);
        SeedArchetype(name: "Mage", type: ArchetypeType.Magical);
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        SelectSkill("assign", skill.Id);
        Choices((2, 1));
        Select<Archetype>("Select an archetype for [Original]", list =>
        {
            var selected = list.Single();
            Assert.AreEqual(valid.Id, selected.Id);
            return selected;
        });
        Confirm(OwnerPrompt("assignment", skill, true, valid.Id), true);

        _management.AssignSkill();

        AssertOwnership(skill.Id, valid.Id, null);
    }

    [TestMethod]
    public void AssignSkill_BossSkill_OnlyOffersCustomBossMonster()
    {
        SeedMonster(name: "Ordinary");
        SeedMonster(name: "Elite", threat: ThreatLevel.Elite);
        SeedMonster(name: "Core Boss", threat: ThreatLevel.Boss, core: true);
        var boss = SeedMonster(threat: ThreatLevel.Boss);
        var skill = SeedSkill("Original", SkillType.BossSkill);
        _context.ChangeTracker.Clear();
        SelectSkill("assign", skill.Id);
        Choices((1, 1));
        Select<Monster>("Select a monster for [Original]", list =>
        {
            var selected = list.Single();
            Assert.AreEqual(boss.Id, selected.Id);
            return selected;
        });
        Confirm(OwnerPrompt("assignment", skill, false, boss.Id), true);

        _management.AssignSkill();

        AssertOwnership(skill.Id, null, boss.Id);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AssignSkill_OnlyCoreOrIncompatibleOwners_DoesNotPersist(bool archetypeOwner)
    {
        if (archetypeOwner)
        {
            SeedArchetype(core: true);
            SeedArchetype(name: "Mage", type: ArchetypeType.Magical);
        }
        else
        {
            SeedMonster(core: true);
            SeedMonster(name: "Magic Monster", damage: DamageType.Magical);
        }
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        SelectSkill("assign", skill.Id);
        Choices((2, archetypeOwner ? 1 : 2));

        _management.AssignSkill();

        AssertOwnership(skill.Id, null, null);
        Assert.AreEqual(0, _context.SaveChanges());
        Message(archetypeOwner ? "No compatible custom archetypes available." : "No compatible custom monsters available.", ConsoleColor.Yellow);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AssignSkill_DatabaseRejectsAssignment_RestoresObjectInverseCollectionAndPersistedRelationship(bool archetypeOwner)
    {
        var ownerId = archetypeOwner ? SeedArchetype().Id : SeedMonster().Id;
        var sibling = SeedSkill("Sibling", archetypeId: archetypeOwner ? ownerId : null, monsterId: archetypeOwner ? null : ownerId);
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        // Load the existing inverse collection so the test also checks rollback of EF fixup.
        ICollection<Skill> collection = archetypeOwner
            ? _context.Archetypes.Include(a => a.Skills).Single(a => a.Id == ownerId).Skills
            : _context.Monsters.Include(m => m.Skills).Single(m => m.Id == ownerId).Skills;

        InstallOwnershipRejectTrigger(archetypeOwner, unassign: false);
        SelectSkill("assign", skill.Id);
        PlanOwnerSelection(archetypeOwner, ownerId);
        Confirm(OwnerPrompt("assignment", skill, archetypeOwner, ownerId), true);

        Assert.ThrowsException<DbUpdateException>(() => _management.AssignSkill());

        AssertUnassigned(_selectedSkill!);
        Assert.AreEqual(sibling.Id, collection.Single().Id);
        AssertFailedWriteCleared();
        AssertOwnership(skill.Id, null, null);
        AssertOwnerMembers(archetypeOwner, ownerId, sibling.Id);
        AssertSkillCount(2);
        NoSuccess();
    }

    #endregion

    #region Unassignment

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void UnassignSkill_ConfirmationControlsRelationshipPersistence(bool archetypeOwner, bool confirmed)
    {
        var ownerId = archetypeOwner ? SeedArchetype().Id : SeedMonster().Id;
        var sibling = SeedSkill("Sibling", archetypeId: archetypeOwner ? ownerId : null, monsterId: archetypeOwner ? null : ownerId);
        var skill = SeedSkill("Original", archetypeId: archetypeOwner ? ownerId : null, monsterId: archetypeOwner ? null : ownerId);
        _context.ChangeTracker.Clear();
        SelectSkill("unassign", skill.Id);
        Confirm(OwnerPrompt("unassignment", skill, archetypeOwner, ownerId), confirmed,
            () => AssertOwnership(skill.Id, archetypeOwner ? ownerId : null, archetypeOwner ? null : ownerId));

        _management.UnassignSkill();

        AssertOwnership(skill.Id, confirmed || !archetypeOwner ? null : ownerId, confirmed || archetypeOwner ? null : ownerId);
        AssertOwnerMembers(archetypeOwner, ownerId, confirmed ? new[] { sibling.Id } : new[] { sibling.Id, skill.Id });
        AssertSkillCount(2);
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Skills.Single(s => s.Id == skill.Id));
        if (confirmed)
            Message("unassigned successfully", ConsoleColor.Green);
        else
            Message("Skill unassignment cancelled.");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UnassignSkill_DatabaseRejectsUnassignment_RestoresOriginalObjectAndOwnerCollection(bool archetypeOwner)
    {
        var ownerId = archetypeOwner ? SeedArchetype().Id : SeedMonster().Id;
        var sibling = SeedSkill("Sibling", archetypeId: archetypeOwner ? ownerId : null, monsterId: archetypeOwner ? null : ownerId);
        var skill = SeedSkill("Original", archetypeId: archetypeOwner ? ownerId : null, monsterId: archetypeOwner ? null : ownerId);
        _context.ChangeTracker.Clear();
        Archetype? archetype = archetypeOwner ? _context.Archetypes.Include(a => a.Skills).Single(a => a.Id == ownerId) : null;
        Monster? monster = archetypeOwner ? null : _context.Monsters.Include(m => m.Skills).Single(m => m.Id == ownerId);
        ICollection<Skill> collection = archetypeOwner ? archetype!.Skills : monster!.Skills;
        var before = collection.ToArray();

        InstallOwnershipRejectTrigger(archetypeOwner, unassign: true);
        SelectSkill("unassign", skill.Id);
        Confirm(OwnerPrompt("unassignment", skill, archetypeOwner, ownerId), true);

        Assert.ThrowsException<DbUpdateException>(() => _management.UnassignSkill());

        Assert.IsNotNull(_selectedSkill);
        Assert.AreSame(archetype, _selectedSkill.Archetype);
        Assert.AreSame(monster, _selectedSkill.Monster);
        Assert.AreEqual(archetype?.Id, _selectedSkill.ArchetypeId);
        Assert.AreEqual(monster?.Id, _selectedSkill.MonsterId);
        CollectionAssert.AreEqual(before, collection.ToArray());
        AssertFailedWriteCleared();
        AssertOwnership(skill.Id, archetypeOwner ? ownerId : null, archetypeOwner ? null : ownerId);
        AssertOwnerMembers(archetypeOwner, ownerId, sibling.Id, skill.Id);
        NoSuccess();
    }

    #endregion

    #region Deletion and Full Workflow

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteSkill_UnassignedCustomSkill_ConfirmationControlsDeletion(bool confirmed)
    {
        var skill = SeedSkill("Original");
        var sibling = SeedSkill("Sibling");
        _context.ChangeTracker.Clear();
        SelectSkill("delete", skill.Id);
        Confirm($"deletion of skill [Original] (ID: {skill.Id})", confirmed, () => AssertSkillCount(2));

        _management.DeleteSkill();

        using var verification = OpenVerificationContext();
        Assert.AreEqual(!confirmed, verification.Skills.Any(s => s.Id == skill.Id));
        Assert.IsTrue(verification.Skills.Any(s => s.Id == sibling.Id));
        Assert.AreEqual(confirmed ? 1 : 2, verification.Skills.Count());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteSkill_AssignedSkill_DoesNotDeleteOrChangeRelationship(bool archetypeOwner)
    {
        var ownerId = archetypeOwner ? SeedArchetype().Id : SeedMonster().Id;
        var skill = SeedSkill("Original", archetypeId: archetypeOwner ? ownerId : null, monsterId: archetypeOwner ? null : ownerId);
        _context.ChangeTracker.Clear();
        SelectSkill("delete", skill.Id);

        _management.DeleteSkill();

        AssertSkillCount(1);
        AssertOwnership(skill.Id, archetypeOwner ? ownerId : null, archetypeOwner ? null : ownerId);
        AssertOwnerMembers(archetypeOwner, ownerId, skill.Id);
        Message("Assigned skills cannot be deleted.", ConsoleColor.Yellow);
        NoSuccess();
    }

    [TestMethod]
    public void DeleteSkill_DatabaseRejectsDeletion_PropagatesAndDoesNotRetry()
    {
        var skill = SeedSkill("Original");
        _context.ChangeTracker.Clear();
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectSkillDeletion BEFORE DELETE ON Skills
            BEGIN SELECT RAISE(ABORT, 'Rejected deletion'); END;
            """);
        SelectSkill("delete", skill.Id);
        Confirm($"deletion of skill [Original] (ID: {skill.Id})", true);

        Assert.ThrowsException<DbUpdateException>(() => _management.DeleteSkill());

        AssertFailedWriteCleared();
        AssertSkillCount(1);
        NoSuccess();
    }

    [TestMethod]
    public void SkillWorkflow_CreateAssignEditUnassignDelete_PreservesOwnersAndOtherSkillsAcrossReloads()
    {
        var owner = SeedArchetype();
        var sibling = SeedSkill("Sibling", archetypeId: owner.Id);
        _context.ChangeTracker.Clear();
        PlanCreation(SkillType.MartialSkill);
        Confirm("creation of skill [Created]", true);
        _management.CreateSkill();

        Skill skill;
        using (var verification = OpenVerificationContext())
            skill = verification.Skills.AsNoTracking().Single(s => s.Name == "Created");
        int id = skill.Id;
        _context.ChangeTracker.Clear();

        SelectSkill("assign", id);
        Choices((2, 1));
        Select<Archetype>("Select an archetype for [Created]", list => list.Single(a => a.Id == owner.Id));
        Confirm(OwnerPrompt("assignment", skill, true, owner.Id), true);
        _management.AssignSkill();
        AssertOwnership(id, owner.Id, null);
        _context.ChangeTracker.Clear();

        SelectSkill("edit", id);
        Choices((10, 3), (10, 10));
        Text(("Enter new skill power (%)", "275"));
        Confirm(SavePrompt(skill), true);
        _management.EditSkill();
        using (var verification = OpenVerificationContext())
            Assert.AreEqual(275, verification.Skills.Single(s => s.Id == id).Power);
        _context.ChangeTracker.Clear();

        SelectSkill("unassign", id);
        Confirm(OwnerPrompt("unassignment", skill, true, owner.Id), true);
        _management.UnassignSkill();
        AssertOwnership(id, null, null);
        _context.ChangeTracker.Clear();

        SelectSkill("delete", id);
        Confirm($"deletion of skill [Created] (ID: {id})", true);
        _management.DeleteSkill();

        AssertSkillCount(1);
        AssertOwnerMembers(true, owner.Id, sibling.Id);
    }

    #endregion

    #region Database and Fixture Helpers

    private GameContext OpenVerificationContext() => new(_options);

    private static Skill NewSkill(string name, SkillType type = SkillType.MartialSkill)
    {
        var skill = SkillDefinitionRules.Create(type);
        skill.Name = name;
        skill.Description = "Original description";
        skill.RequiredLevel = 1;
        skill.Power = 100;
        skill.Cost = 2;
        skill.Cooldown = 3;
        return skill;
    }

    private void Seed(Skill skill)
    {
        _context.Skills.Add(skill);
        _context.SaveChanges();
    }

    private Skill SeedSkill(string name, SkillType type = SkillType.MartialSkill, bool core = false, int? archetypeId = null, int? monsterId = null)
    {
        var skill = NewSkill(name, type);
        skill.IsCore = core;
        skill.ArchetypeId = archetypeId;
        skill.MonsterId = monsterId;
        Seed(skill);
        return skill;
    }

    private Archetype SeedArchetype(string name = "Archetype", ArchetypeType type = ArchetypeType.Hybrid, bool core = false)
    {
        var owner = CreateArchetype(name, type);
        owner.IsCore = core;
        _context.Archetypes.Add(owner);
        _context.SaveChanges();
        return owner;
    }

    private Monster SeedMonster(string name = "Monster", ThreatLevel threat = ThreatLevel.Low, DamageType damage = DamageType.Hybrid, bool core = false)
    {
        var concrete = threat switch
        {
            ThreatLevel.Elite => TestMonsterType.Elite,
            ThreatLevel.Boss => TestMonsterType.Boss,
            _ => TestMonsterType.Common
        };
        var owner = CreateMonster(name, threat, damage, concrete);
        owner.IsCore = core;
        owner.Mythos = MythosType.Primordial;
        owner.CreatureFamily = CreatureFamily.Beast;
        _context.Monsters.Add(owner);
        _context.SaveChanges();
        return owner;
    }

    private void InstallOwnershipRejectTrigger(bool archetypeOwner, bool unassign)
    {
        string sql = (archetypeOwner, unassign) switch
        {
            (true, true) => "CREATE TRIGGER RejectOwnership BEFORE UPDATE ON Skills WHEN OLD.ArchetypeId IS NOT NULL AND NEW.ArchetypeId IS NULL BEGIN SELECT RAISE(ABORT, 'Rejected owner change'); END;",
            (true, false) => "CREATE TRIGGER RejectOwnership BEFORE UPDATE ON Skills WHEN NEW.ArchetypeId IS NOT NULL BEGIN SELECT RAISE(ABORT, 'Rejected owner change'); END;",
            (false, true) => "CREATE TRIGGER RejectOwnership BEFORE UPDATE ON Skills WHEN OLD.MonsterId IS NOT NULL AND NEW.MonsterId IS NULL BEGIN SELECT RAISE(ABORT, 'Rejected owner change'); END;",
            _ => "CREATE TRIGGER RejectOwnership BEFORE UPDATE ON Skills WHEN NEW.MonsterId IS NOT NULL BEGIN SELECT RAISE(ABORT, 'Rejected owner change'); END;"
        };
        _context.Database.ExecuteSqlRaw(sql);
    }

    private void AssertSkillCount(int expected)
    {
        using var verification = OpenVerificationContext();
        Assert.AreEqual(expected, verification.Skills.Count());
    }

    private void AssertOwnership(int id, int? archetypeId, int? monsterId)
    {
        using var verification = OpenVerificationContext();
        var persisted = verification.Skills.Single(s => s.Id == id);
        Assert.AreEqual(archetypeId, persisted.ArchetypeId);
        Assert.AreEqual(monsterId, persisted.MonsterId);
    }

    private void AssertOwnerMembers(bool archetypeOwner, int id, params int[] expected)
    {
        using var verification = OpenVerificationContext();
        var actual = archetypeOwner
            ? verification.Archetypes.Include(a => a.Skills).Single(a => a.Id == id).Skills.Select(s => s.Id).ToArray()
            : verification.Monsters.Include(m => m.Skills).Single(m => m.Id == id).Skills.Select(s => s.Id).ToArray();
        CollectionAssert.AreEquivalent(expected, actual);
    }

    private void AssertFailedWriteCleared()
    {
        Assert.AreEqual(0, _context.ChangeTracker.Entries().Count(), "Failed graph must be detached.");
        Assert.AreEqual(0, _context.SaveChanges(), "A later SaveChanges must not retry failed work.");
    }

    private static void AssertOriginal(Skill skill)
    {
        Assert.AreEqual("Original", skill.Name);
        Assert.AreEqual("Original description", skill.Description);
        Assert.AreEqual(100, skill.Power);
        Assert.AreEqual(1, skill.RequiredLevel);
        Assert.AreEqual(2, skill.Cost);
        Assert.AreEqual(3, skill.Cooldown);
        Assert.AreEqual(TargetType.SingleEnemy, skill.TargetType);
        Assert.IsNull(skill.MinimumThreatLevel);
        Assert.AreEqual(DamageType.Martial, ((DamageSkill)skill).DamageType);
        Assert.IsFalse(skill.IsCore);
    }

    private static void AssertUnassigned(Skill skill)
    {
        Assert.IsNull(skill.ArchetypeId);
        Assert.IsNull(skill.MonsterId);
        Assert.IsNull(skill.Archetype);
        Assert.IsNull(skill.Monster);
    }

    private static string SavePrompt(Skill skill) => $"saving changes to skill [{skill.Name}] (ID: {skill.Id})";

    private static string OwnerPrompt(string action, Skill skill, bool archetypeOwner, int ownerId) =>
        $"{action} of skill [{skill.Name}] (ID: {skill.Id}) {(action == "assignment" ? "to" : "from")} " +
        $"{(archetypeOwner ? "archetype [Archetype]" : "monster [Monster]")} (ID: {ownerId})";

    private void SelectSkill(string action, int id)
    {
        Select<Skill>($"Select a skill to {action}", list =>
        {
            Assert.IsTrue(list.All(s => !s.IsCore));
            _selectedSkill = list.Single(s => s.Id == id);
            return _selectedSkill;
        });
    }

    private void PlanOwnerSelection(bool archetypeOwner, int id)
    {
        Choices((2, archetypeOwner ? 1 : 2));
        if (archetypeOwner)
            Select<Archetype>("Select an archetype for [Original]", list => list.Single(a => a.Id == id));
        else
            Select<Monster>("Select a monster for [Original]", list => list.Single(m => m.Id == id));
    }

    private void Execute(string action)
    {
        switch (action)
        {
            case "edit": _management.EditSkill(); break;
            case "assign": _management.AssignSkill(); break;
            case "unassign": _management.UnassignSkill(); break;
            case "delete": _management.DeleteSkill(); break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
    }

    private void PlanCreation(SkillType type)
    {
        Choices((5, (int)type + 1));
        switch (type)
        {
            case SkillType.MartialSkill: Choices((2, 1), (2, 2), (6, 1)); break;
            case SkillType.MagicSkill: Choices((2, 2)); break;
            case SkillType.SupportSkill: Choices((5, 5), (6, 4), (3, 1)); break;
            case SkillType.UltimateSkill: Choices((2, 1), (3, 2), (3, 2)); break;
            case SkillType.BossSkill: Choices((3, 3)); break;
        }
        Text(("Enter skill name", "Created"), ("Enter skill description", "Description"),
            ("Enter skill power (%)", "125"), ("Enter required level", "4"), ("Enter resource cost", "3"), ("Enter cooldown", "5"));
        if (type == SkillType.SupportSkill)
            Text(("Enter support duration", "2"));
    }

    private void Message(string text, ConsoleColor? color = null) =>
        _output.Verify(o => o.WriteLine(It.Is<string>(s => s.Contains(text)), It.Is<ConsoleColor>(c => !color.HasValue || c == color.Value)), Times.AtLeastOnce);

    private void NoSuccess() =>
        _output.Verify(o => o.WriteLine(It.Is<string>(s => s.Contains("successfully")), ConsoleColor.Green), Times.Never);

    private void InitializeInputScript()
    {
        _choices = new();
        _texts = new();
        _confirmations = new();
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int max, bool _) =>
        {
            Assert.IsTrue(_choices.TryDequeue(out var step), $"Unexpected menu of size {max}.");
            Assert.AreEqual(step.Max, max, "Unexpected menu size.");
            return step.Choice;
        });
        _input.Setup(i => i.ConfirmAction(It.IsAny<string>())).Returns((string prompt) =>
        {
            Assert.IsTrue(_confirmations.TryDequeue(out var step), $"Unexpected confirmation: {prompt}");
            Assert.AreEqual(step.Prompt, prompt);
            step.Before?.Invoke();
            return step.Confirm;
        });
    }

    private void Choices(params (int Max, int Choice)[] choices)
    {
        foreach (var choice in choices) _choices.Enqueue(choice);
    }

    private void Text(params (string Prompt, string? Value)[] values)
    {
        foreach (var value in values) _texts.Enqueue(value);
        foreach (var prompt in values.Select(v => v.Prompt).Distinct())
        {
            _input.Setup(i => i.ReadOptionalString(prompt, null)).Returns(() =>
            {
                Assert.IsTrue(_texts.TryDequeue(out var step), $"Unexpected text input: {prompt}");
                Assert.AreEqual(step.Prompt, prompt);
                return step.Value;
            });
        }
    }

    private void Confirm(string prompt, bool confirmed, Action? before = null) => _confirmations.Enqueue((prompt, confirmed, before));

    private void Select<T>(string prompt, Func<List<T>, T?> choose) where T : class
    {
        _input.Setup(i => i.Selector(It.IsAny<List<T>>(), It.IsAny<Func<T, string>>(), prompt, It.IsAny<Func<T, ConsoleColor>?>()))
            .Returns((List<T> list, Func<T, string> _, string _, Func<T, ConsoleColor>? _) => choose(list))
            .Verifiable();
    }

    #endregion
}