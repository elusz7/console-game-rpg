using System.Globalization;
using ConsoleGame.GameDao;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class ArchetypeManagementIntegrationTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<GameContext> _options = null!;
    private GameContext _context = null!;
    private ArchetypeDao _dao = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private ArchetypeManagement _management = null!;

    [TestInitialize]
    public void Initialize()
    {
        // Keep the connection open so each context accesses the same isolated database.
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _options = new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options;
        _context = new GameContext(_options);
        _context.Database.EnsureCreated();

        _dao = new ArchetypeDao(_context);
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _management = new ArchetypeManagement(_input.Object, _output.Object, _dao);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context?.Dispose();
        _connection?.Dispose();
    }

    #region Creation

    [TestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void CreateArchetype_Confirmed_PersistsCompleteDefinition(ArchetypeType type)
    {
        // Arrange
        SetupCreation(type);

        // Act
        _management.CreateArchetype();

        // Assert using a fresh context, not the tracked object.
        using var verification = OpenVerificationContext();
        var actual = verification.Archetypes.Include(a => a.Skills).Single(a => a.Name == "Custom");
        Assert.IsTrue(actual.Id > 0);
        Assert.AreEqual("Test description", actual.Description);
        Assert.IsFalse(actual.IsCore);
        Assert.AreEqual(type, actual.ArchetypeType);
        Assert.AreEqual("Focus", actual.ResourceName);
        Assert.AreEqual(30, actual.HealthBase);
        Assert.AreEqual(type == ArchetypeType.Magical ? 0M : 8.25M, actual.AttackBonus);
        Assert.AreEqual(type == ArchetypeType.Martial ? 0M : 6.50M, actual.MagicBonus);
        Assert.AreEqual(4M, actual.DefenseBonus);
        Assert.AreEqual(3M, actual.ResistanceBonus);
        Assert.AreEqual(2M, actual.Speed);
        Assert.AreEqual(24, actual.MaxResource);
        Assert.AreEqual(5, actual.RecoveryRate);
        Assert.AreEqual(type == ArchetypeType.Magical ? 0M : 0.6M, actual.AttackMultiplier);
        Assert.AreEqual(type == ArchetypeType.Martial ? 0M : 0.6M, actual.MagicMultiplier);
        Assert.AreEqual(0.5M, actual.DefenseMultiplier);
        Assert.AreEqual(0.4M, actual.ResistanceMultiplier);
        Assert.AreEqual(0.3M, actual.SpeedMultiplier);
        Assert.AreEqual(0.2M, actual.ResourceMultiplier);
        Assert.AreEqual(0.1M, actual.RecoveryGrowth);
        Assert.AreEqual(0, actual.Skills.Count);

        // CurrentResource is runtime-only and is initialized when starting gameplay.
        actual.InitializeResource();
        Assert.AreEqual(24, actual.CurrentResource);
        VerifyMessage("created successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void CreateArchetype_DuplicateCoreName_RepromptsWithoutChangingExistingDefinition()
    {
        var core = SeedDefinition(name: "Core Warrior", isCore: true);
        SetupCreation(ArchetypeType.Hybrid);
        SetupText("Enter archetype name", " core warrior ", " Custom ");
        SetupText("Enter resource name", "  Arcane Focus  ");

        _management.CreateArchetype();

        using var verification = OpenVerificationContext();
        var existing = verification.Archetypes.Single(a => a.Id == core.Id);
        var created = verification.Archetypes.Single(a => a.Name == "Custom");
        Assert.AreEqual("Core Warrior", existing.Name);
        Assert.IsTrue(existing.IsCore);
        Assert.AreNotEqual(core.Id, created.Id);
        Assert.AreEqual("Arcane Focus", created.ResourceName);
        Assert.AreEqual(2, verification.Archetypes.Count());
        VerifyMessage("already exists", ConsoleColor.Yellow);
    }

    [TestMethod]
    [DataRow("Enter resource name")]
    [DataRow("Enter magic bonus")]
    [DataRow("Enter resource recovery")]
    public void CreateArchetype_FieldCancelled_DoesNotInsertDefinition(string prompt)
    {
        SeedDefinition();
        SetupCreation(ArchetypeType.Hybrid);
        SetupText(prompt, (string?)null);

        _management.CreateArchetype();

        // A later save must not accidentally persist a cancelled draft.
        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        Assert.AreEqual(1, verification.Archetypes.Count());
        Assert.IsFalse(verification.Archetypes.Any(a => a.Name == "Custom"));
        VerifyMessage("Archetype creation cancelled.");
    }

    [TestMethod]
    public void CreateArchetype_PartialGrowthSelectionCancelled_DoesNotInsertDefinition()
    {
        SeedDefinition();
        SetupCreation(ArchetypeType.Martial);
        _input.Setup(i => i.ReadMenuChoice(4, true)).Returns(0);

        _management.CreateArchetype();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        Assert.AreEqual(1, verification.Archetypes.Count());
        Assert.IsFalse(verification.Archetypes.Any(a => a.Name == "Custom"));
        VerifyMessage("Archetype creation cancelled.");
    }

    [TestMethod]
    public void CreateArchetype_ConfirmationDeclined_DoesNotInsertDefinition()
    {
        SeedDefinition();
        SetupCreation(ArchetypeType.Magical, confirm: false);

        _management.CreateArchetype();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        Assert.AreEqual(1, verification.Archetypes.Count());
        Assert.IsFalse(verification.Archetypes.Any(a => a.Name == "Custom"));
        VerifyMessage("Archetype creation cancelled.");
    }

    #endregion

    #region Editing

    [TestMethod]
    public void EditArchetype_ConfirmedHybridChanges_PersistWithoutReplacingAssignedSkillsOrPlayers()
    {
        var archetype = SeedDefinition(ArchetypeType.Hybrid);
        var skill = AssignSkill(archetype);
        var player = AssignPlayer(archetype);
        int id = archetype.Id;
        int skillId = skill.Id;
        int playerId = player.Id;
        _context.ChangeTracker.Clear();

        SetupSelection("edit", id);
        SetupEditChoices(13, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 13);
        SetupText("Enter new name", "Updated");
        SetupText("Enter new description", "New description");
        SetupText("Enter new resource name", "Resolve");
        SetupText("Enter new health base", "45");
        SetupText("Enter new speed", "7");
        SetupText("Enter new attack bonus", Number(9.25M));
        SetupText("Enter new magic bonus", Number(8.50M));
        SetupText("Enter new defense bonus", "6");
        SetupText("Enter new resistance bonus", "5");
        SetupText("Enter new max resource", "18");
        SetupText("Enter new resource recovery", "4");
        _input.Setup(i => i.ConfirmAction(SavePrompt(archetype))).Returns(() =>
        {
            // The DAO returns tracked entities, so test that even those have not changed.
            var tracked = _context.Archetypes.Local.Single(a => a.Id == id);
            AssertOriginal(tracked);
            _context.ChangeTracker.DetectChanges();
            Assert.AreEqual(EntityState.Unchanged, _context.Entry(tracked).State);
            return true;
        });

        _management.EditArchetype();

        using var verification = OpenVerificationContext();
        var actual = verification.Archetypes.Include(a => a.Skills).Single(a => a.Id == id);
        Assert.AreEqual("Updated", actual.Name);
        Assert.AreEqual("New description", actual.Description);
        Assert.AreEqual("Resolve", actual.ResourceName);
        Assert.AreEqual(45, actual.HealthBase);
        Assert.AreEqual(7M, actual.Speed);
        Assert.AreEqual(9.25M, actual.AttackBonus);
        Assert.AreEqual(8.50M, actual.MagicBonus);
        Assert.AreEqual(6M, actual.DefenseBonus);
        Assert.AreEqual(5M, actual.ResistanceBonus);
        Assert.AreEqual(18, actual.MaxResource);
        Assert.AreEqual(4, actual.RecoveryRate);
        Assert.AreEqual(ArchetypeType.Hybrid, actual.ArchetypeType);
        Assert.AreEqual(0.8M, actual.AttackMultiplier);
        Assert.AreEqual(0.9M, actual.MagicMultiplier);
        Assert.AreEqual(0.7M, actual.RecoveryGrowth);
        Assert.IsFalse(actual.IsCore);
        Assert.AreEqual(skillId, actual.Skills.Single().Id);
        Assert.AreEqual(id, verification.Skills.Single(s => s.Id == skillId).ArchetypeId);
        Assert.AreEqual(id, verification.Players.Single(p => p.Id == playerId).ArchetypeId);
        Assert.AreEqual(1, verification.Skills.Count());
        Assert.AreEqual(1, verification.Archetypes.Count());
        VerifyMessage("updated successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void EditArchetype_GrowthPrioritiesChanged_PersistsIndependentGrowthAndRecovery()
    {
        var archetype = SeedDefinition(ArchetypeType.Hybrid);
        var id = archetype.Id;
        _context.ChangeTracker.Clear();
        SetupSelection("edit", id);
        SetupEditChoices(13, 12, 13);
        SetupPriorities(6, 5, 4, 3, 2, 1);
        _input.Setup(i => i.ConfirmAction(SavePrompt(archetype))).Returns(true);

        _management.EditArchetype();

        using var verification = OpenVerificationContext();
        var actual = verification.Archetypes.Single(a => a.Id == id);
        Assert.AreEqual(5, actual.RecoveryRate);
        Assert.AreEqual(24, actual.MaxResource);
        Assert.AreEqual(0.6M, actual.RecoveryGrowth);
        Assert.AreEqual(0.5M, actual.ResourceMultiplier);
        Assert.AreEqual(0.4M, actual.SpeedMultiplier);
        Assert.AreEqual(0.3M, actual.ResistanceMultiplier);
        Assert.AreEqual(0.2M, actual.DefenseMultiplier);
        Assert.AreEqual(0.1M, actual.AttackMultiplier);
        Assert.AreEqual(0.1M, actual.MagicMultiplier);
    }

    [TestMethod]
    public void EditArchetype_CancelledDraft_DoesNotLeakThroughLaterSaveChanges()
    {
        var archetype = SeedDefinition();
        var skill = AssignSkill(archetype);
        int id = archetype.Id;
        int skillId = skill.Id;
        _context.ChangeTracker.Clear();

        SetupSelection("edit", id);
        SetupEditChoices(12, 1, 3, 4, 9, 11, 0);
        SetupText("Enter new name", "Discarded");
        SetupText("Enter new resource name", "Resolve");
        SetupText("Enter new health base", "99");
        SetupText("Enter new max resource", "4");
        SetupPriorities(6, 5, 4, 3, 2, 1);
        _input.Setup(i => i.ConfirmAction("discarding unsaved changes to [Original]")).Returns(true);

        _management.EditArchetype();

        _context.ChangeTracker.DetectChanges();
        var tracked = _context.Archetypes.Local.Single(a => a.Id == id);
        Assert.AreEqual(EntityState.Unchanged, _context.Entry(tracked).State);
        AssertOriginal(tracked);

        // Simulate a subsequent operation that saves the same context.
        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        var actual = verification.Archetypes.Include(a => a.Skills).Single(a => a.Id == id);
        AssertOriginal(actual);
        Assert.AreEqual(skillId, actual.Skills.Single().Id);
        Assert.IsFalse(verification.Archetypes.Any(a => a.Name == "Discarded"));
    }

    [TestMethod]
    public void EditArchetype_SaveDeclinedThenDiscarded_PreservesDatabaseDefinition()
    {
        var archetype = SeedDefinition();
        int id = archetype.Id;
        _context.ChangeTracker.Clear();
        SetupSelection("edit", id);
        SetupEditChoices(12, 3, 12, 0);
        SetupText("Enter new resource name", "Resolve");
        _input.Setup(i => i.ConfirmAction(SavePrompt(archetype))).Returns(false);
        _input.Setup(i => i.ConfirmAction("discarding unsaved changes to [Original]")).Returns(true);

        _management.EditArchetype();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Archetypes.Single(a => a.Id == id));
        VerifyMessage("updated successfully", ConsoleColor.Green, 0);
    }

    [TestMethod]
    public void EditArchetype_CancelledPriorityRanking_DoesNotPersistPartialGrowthChanges()
    {
        var archetype = SeedDefinition(ArchetypeType.Hybrid);
        int id = archetype.Id;
        _context.ChangeTracker.Clear();
        SetupSelection("edit", id);
        SetupEditChoices(13, 12, 3, 13);
        _input.Setup(i => i.ReadMenuChoice(6, true)).Returns(6);
        _input.Setup(i => i.ReadMenuChoice(5, true)).Returns(0);
        SetupText("Enter new resource name", "Resolve");
        _input.Setup(i => i.ConfirmAction(SavePrompt(archetype))).Returns(true);

        _management.EditArchetype();

        using var verification = OpenVerificationContext();
        var actual = verification.Archetypes.Single(a => a.Id == id);
        Assert.AreEqual("Resolve", actual.ResourceName);
        Assert.AreEqual(0.8M, actual.AttackMultiplier);
        Assert.AreEqual(0.9M, actual.MagicMultiplier);
        Assert.AreEqual(0.4M, actual.DefenseMultiplier);
        Assert.AreEqual(0.3M, actual.ResistanceMultiplier);
        Assert.AreEqual(0.2M, actual.SpeedMultiplier);
        Assert.AreEqual(0.6M, actual.ResourceMultiplier);
        Assert.AreEqual(0.7M, actual.RecoveryGrowth);
        Assert.AreEqual(5, actual.RecoveryRate);
    }

    [TestMethod]
    public void EditArchetype_DatabaseRejectsUpdate_RestoresDefinitionAndClearsChangeTracker()
    {
        // Arrange
        var archetype = SeedDefinition();
        int id = archetype.Id;

        _context.ChangeTracker.Clear();

        // Produce a genuine relational save failure without changing production mappings.
        _context.Database.ExecuteSqlRaw("""
                                        CREATE TRIGGER RejectArchetypeResourceName
                                        BEFORE UPDATE ON Archetypes
                                        WHEN NEW.ResourceName = 'Rejected'
                                        BEGIN
                                            SELECT RAISE(ABORT, 'Rejected test update');
                                        END;
                                        """);

        Archetype? selectedArchetype = null;

        _input.Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                "Select an archetype to edit",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> items,
                Func<Archetype, string> _,
                string _,
                Func<Archetype, ConsoleColor>? _) =>
            {
                selectedArchetype = items.Single(a => a.Id == id);
                return selectedArchetype;
            });

        SetupEditChoices(12, 3, 9, 12);
        SetupText("Enter new resource name", "Rejected");
        SetupText("Enter new max resource", "4");

        _input.Setup(i => i.ConfirmAction(SavePrompt(archetype)))
            .Returns(true);

        // Act
        Assert.ThrowsException<DbUpdateException>(() =>
            _management.EditArchetype());

        // Assert: management restores the original in-memory definition.
        Assert.IsNotNull(selectedArchetype);
        AssertOriginal(selectedArchetype);

        // The DAO clears tracking following a failed persistence operation.
        Assert.AreEqual(
            EntityState.Detached,
            _context.Entry(selectedArchetype).State);

        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
        Assert.IsFalse(_context.ChangeTracker.HasChanges());

        // The trigger remains active. A later save must not retry the rejected values.
        _context.SaveChanges();

        using var verification = OpenVerificationContext();

        var persisted = verification.Archetypes.Single(a => a.Id == id);

        AssertOriginal(persisted);

        VerifyMessage("updated successfully", ConsoleColor.Green, 0);
    }

    [TestMethod]
    public void EditArchetype_DuplicateNameRejected_OwnNameCanBeChangedInCaseOnly()
    {
        var archetype = SeedDefinition();
        var other = SeedDefinition(name: "Other", isCore: true);
        int id = archetype.Id;
        _context.ChangeTracker.Clear();
        SetupSelection("edit", id);
        SetupEditChoices(12, 1, 12);
        SetupText("Enter new name", " other ", " ORIGINAL ");
        _input.Setup(i => i.ConfirmAction(SavePrompt(archetype))).Returns(true);

        _management.EditArchetype();

        using var verification = OpenVerificationContext();
        Assert.AreEqual("ORIGINAL", verification.Archetypes.Single(a => a.Id == id).Name);
        Assert.AreEqual("Other", verification.Archetypes.Single(a => a.Id == other.Id).Name);
        Assert.AreEqual(2, verification.Archetypes.Count());
        VerifyMessage("already exists", ConsoleColor.Yellow);
    }

    #endregion

    #region Deletion and relationship restrictions

    [TestMethod]
    public void EditAndDeleteArchetype_OnlyCoreDefinitionsExist_NoDefinitionCanBeSelected()
    {
        var core = SeedDefinition(isCore: true);
        int id = core.Id;
        _context.ChangeTracker.Clear();

        _management.EditArchetype();
        _management.DeleteArchetype();

        _input.VerifyNoOtherCalls();
        using var verification = OpenVerificationContext();
        var actual = verification.Archetypes.Single(a => a.Id == id);
        Assert.IsTrue(actual.IsCore);
        Assert.AreEqual("Original", actual.Name);
        VerifyMessage("No archetypes available to edit.", ConsoleColor.Yellow);
        VerifyMessage("No archetypes available to delete.", ConsoleColor.Yellow);
    }

    [TestMethod]
    public void DeleteArchetype_Confirmed_DeletesDefinitionAndUnassignsSkills()
    {
        var archetype = SeedDefinition();
        var skill = AssignSkill(archetype);
        var second = SeedDefinition(name: "Unrelated");
        var otherSkill = AssignSkill(second, "Other strike");
        int id = archetype.Id;
        int skillId = skill.Id;
        int otherId = second.Id;
        int otherSkillId = otherSkill.Id;
        _context.ChangeTracker.Clear();

        SetupSelection("delete", id);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(archetype))).Returns(true);

        _management.DeleteArchetype();

        using var verification = OpenVerificationContext();
        Assert.IsFalse(verification.Archetypes.Any(a => a.Id == id));
        var unassigned = verification.Skills.Single(s => s.Id == skillId);
        Assert.IsNull(unassigned.ArchetypeId);
        Assert.IsNull(unassigned.MonsterId);
        Assert.AreEqual("Strike", unassigned.Name);
        Assert.IsTrue(verification.Archetypes.Any(a => a.Id == otherId));
        Assert.AreEqual(otherId, verification.Skills.Single(s => s.Id == otherSkillId).ArchetypeId);
        Assert.AreEqual(2, verification.Skills.Count());
        VerifyMessage("assigned skill(s) will become unassigned", ConsoleColor.Yellow);
        VerifyMessage("deleted successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void DeleteArchetype_ConfirmationDeclined_PreservesDefinitionAndSkillAssignment()
    {
        var archetype = SeedDefinition();
        var skill = AssignSkill(archetype);
        int id = archetype.Id;
        int skillId = skill.Id;
        _context.ChangeTracker.Clear();

        SetupSelection("delete", id);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(archetype))).Returns(false);

        _management.DeleteArchetype();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        Assert.IsTrue(verification.Archetypes.Any(a => a.Id == id));
        Assert.AreEqual(id, verification.Skills.Single(s => s.Id == skillId).ArchetypeId);
        VerifyMessage("Archetype deletion cancelled.");
    }

    [TestMethod]
    public void DeleteArchetype_AssignedToPlayer_RejectsDeletionAndPreservesAllRelationships()
    {
        var archetype = SeedDefinition();
        var skill = AssignSkill(archetype);
        var player = AssignPlayer(archetype);
        int id = archetype.Id;
        int skillId = skill.Id;
        int playerId = player.Id;
        int inventoryId = player.Inventory.Id;
        _context.ChangeTracker.Clear();

        SetupSelection("delete", id);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(archetype))).Returns(true);

        _management.DeleteArchetype();

        // Later saves must also preserve the previously rejected deletion.
        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        Assert.IsTrue(verification.Archetypes.Any(a => a.Id == id));
        Assert.AreEqual(id, verification.Players.Single(p => p.Id == playerId).ArchetypeId);
        Assert.AreEqual(id, verification.Skills.Single(s => s.Id == skillId).ArchetypeId);
        Assert.IsTrue(verification.Inventories.Any(i => i.Id == inventoryId && i.PlayerId == playerId));
        VerifyMessage("Archetype deletion failed: An archetype assigned to a player cannot be deleted.",
            ConsoleColor.Red);
        VerifyMessage("deleted successfully", ConsoleColor.Green, 0);
    }

    [TestMethod]
    public void DeleteArchetype_SelectionCancelled_PreservesAllDefinitions()
    {
        SeedDefinition();
        SeedDefinition(name: "Second");
        _context.ChangeTracker.Clear();
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            "Select an archetype to delete", It.IsAny<Func<Archetype, ConsoleColor>?>())).Returns((Archetype?)null);

        _management.DeleteArchetype();

        using var verification = OpenVerificationContext();
        Assert.AreEqual(2, verification.Archetypes.Count());
        VerifyMessage("Archetype selection cancelled.");
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    #endregion

    #region Helpers

    private GameContext OpenVerificationContext() => new(_options);

    private Archetype SeedDefinition(ArchetypeType type = ArchetypeType.Martial, string name = "Original",
        bool isCore = false)
    {
        var archetype = new Archetype(24, 5)
        {
            Name = name, Description = "Original description", ResourceName = "Focus",
            ArchetypeType = type, IsCore = isCore, HealthBase = 30,
            AttackBonus = type == ArchetypeType.Magical ? 0M : 8M,
            MagicBonus = type == ArchetypeType.Martial ? 0M : 6M,
            DefenseBonus = 4M, ResistanceBonus = 3M, Speed = 2M,
            AttackMultiplier = type == ArchetypeType.Magical ? 0M : 0.8M,
            MagicMultiplier = type == ArchetypeType.Martial ? 0M : 0.9M,
            DefenseMultiplier = 0.4M, ResistanceMultiplier = 0.3M, SpeedMultiplier = 0.2M,
            ResourceMultiplier = 0.6M, RecoveryGrowth = 0.7M
        };
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();
        return archetype;
    }

    private Skill AssignSkill(Archetype archetype, string name = "Strike")
    {
        var skill = CreateSkill(name, TestSkillType.Martial);
        archetype.Skills.Add(skill);
        _context.SaveChanges();
        return skill;
    }

    private Player AssignPlayer(Archetype archetype)
    {
        var player = CreatePlayer("Hero", archetype, CreateInventory(100));
        player.MaxHealth = 100;
        _context.Players.Add(player);
        _context.SaveChanges();
        return player;
    }

    private void SetupCreation(ArchetypeType type, bool confirm = true)
    {
        _input.Setup(i => i.GetOptionalEnumChoice<ArchetypeType>("Select archetype type to create")).Returns(type);
        SetupText("Enter archetype name", "Custom");
        SetupText("Enter archetype description", "Test description");
        SetupText("Enter resource name", "Focus");
        SetupText("Enter health base", "30");
        if (type != ArchetypeType.Magical)
            SetupText("Enter attack bonus", Number(8.25M));
        if (type != ArchetypeType.Martial)
            SetupText("Enter magic bonus", Number(6.50M));
        SetupText("Enter defense bonus", "4");
        SetupText("Enter resistance bonus", "3");
        SetupText("Enter speed", "2");
        SetupText("Enter max resource capacity", "24");
        SetupText("Enter resource recovery", "5");
        SetupPriorities(1, 1, 1, 1, 1, 1);
        _input.Setup(i => i.ConfirmAction("creation of archetype [Custom]")).Returns(confirm);
    }

    private void SetupText(string prompt, params string?[] values)
    {
        var sequence = _input.SetupSequence(i => i.ReadOptionalString(prompt, null));
        foreach (var value in values)
            sequence.Returns(value);
        sequence.Throws(new InvalidOperationException($"Unexpected additional input for {prompt}."));
    }

    private void SetupPriorities(params int[] choices)
    {
        for (int i = 0; i < choices.Length; i++)
        {
            int maximum = 6 - i;
            _input.Setup(input => input.ReadMenuChoice(maximum, true)).Returns(choices[i]);
        }
    }

    private void SetupEditChoices(int maximum, params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(maximum, true));
        foreach (int choice in choices)
            sequence.Returns(choice);
        sequence.Throws(new InvalidOperationException("Unexpected additional edit menu input."));
    }

    private void SetupSelection(string action, int archetypeId)
    {
        // Select the actual entity returned by the real DAO, not a detached fixture.
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
                $"Select an archetype to {action}", It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> items, Func<Archetype, string> _, string _, Func<Archetype, ConsoleColor>? _) =>
                items.Single(a => a.Id == archetypeId));
    }

    private static string SavePrompt(Archetype archetype) =>
        $"saving changes to archetype [{archetype.Name}] (ID: {archetype.Id})";

    private static string DeletePrompt(Archetype archetype) =>
        $"deletion of archetype [{archetype.Name}] (ID: {archetype.Id})";

    private static string Number(decimal value) => value.ToString(CultureInfo.CurrentCulture);

    private void VerifyMessage(string message, ConsoleColor color = ConsoleColor.White, int count = 1) =>
        _output.Verify(o => o.WriteLine(It.Is<string>(text => text.Contains(message)), color), Times.Exactly(count));

    private static void AssertOriginal(Archetype archetype)
    {
        Assert.AreEqual("Original", archetype.Name);
        Assert.AreEqual("Original description", archetype.Description);
        Assert.AreEqual("Focus", archetype.ResourceName);
        Assert.AreEqual(30, archetype.HealthBase);
        Assert.AreEqual(archetype.ArchetypeType == ArchetypeType.Magical ? 0M : 8M, archetype.AttackBonus);
        Assert.AreEqual(archetype.ArchetypeType == ArchetypeType.Martial ? 0M : 6M, archetype.MagicBonus);
        Assert.AreEqual(4M, archetype.DefenseBonus);
        Assert.AreEqual(3M, archetype.ResistanceBonus);
        Assert.AreEqual(2M, archetype.Speed);
        Assert.AreEqual(24, archetype.MaxResource);
        Assert.AreEqual(5, archetype.RecoveryRate);
        Assert.AreEqual(archetype.ArchetypeType == ArchetypeType.Magical ? 0M : 0.8M, archetype.AttackMultiplier);
        Assert.AreEqual(archetype.ArchetypeType == ArchetypeType.Martial ? 0M : 0.9M, archetype.MagicMultiplier);
        Assert.AreEqual(0.4M, archetype.DefenseMultiplier);
        Assert.AreEqual(0.3M, archetype.ResistanceMultiplier);
        Assert.AreEqual(0.2M, archetype.SpeedMultiplier);
        Assert.AreEqual(0.6M, archetype.ResourceMultiplier);
        Assert.AreEqual(0.7M, archetype.RecoveryGrowth);
    }

    #endregion
}