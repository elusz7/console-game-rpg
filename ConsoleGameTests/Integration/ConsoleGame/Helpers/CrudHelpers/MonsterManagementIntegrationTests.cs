using ConsoleGame.GameDao;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class MonsterManagementIntegrationTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<GameContext> _options = null!;
    private GameContext _context = null!;
    private MonsterDao _dao = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private MonsterManagement _management = null!;

    [TestInitialize]
    public void Initialize()
    {
        // Keep the SQLite connection open for both the working and verification contexts.
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _options = new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options;
        _context = new GameContext(_options);
        _context.Database.EnsureCreated();

        _dao = new MonsterDao(_context);
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _management = new MonsterManagement(_output.Object, _input.Object, _dao);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context?.Dispose();
        _connection?.Dispose();
    }

    #region Creation Tests

    [TestMethod]
    [DataRow(ThreatLevel.Low, "Monster")]
    [DataRow(ThreatLevel.Medium, "Monster")]
    [DataRow(ThreatLevel.High, "Monster")]
    [DataRow(ThreatLevel.Elite, "EliteMonster")]
    [DataRow(ThreatLevel.Boss, "BossMonster")]
    public void CreateMonster_Confirmed_PersistsCorrectConcreteDefinition(ThreatLevel threat, string type)
    {
        SetupCreation(threat);

        _management.CreateMonster();

        using var verification = OpenVerificationContext();
        var persisted = verification.Monsters.Include(m => m.Skills).Include(m => m.Treasure).Single();
        Assert.IsTrue(persisted.Id > 0);
        Assert.AreEqual(type, persisted.GetType().Name);
        Assert.AreEqual(type, persisted.MonsterType);
        Assert.AreEqual("Custom monster", persisted.Name);
        Assert.AreEqual("Custom description", persisted.Description);
        Assert.AreEqual(5, persisted.Level);
        Assert.AreEqual(threat, persisted.ThreatLevel);
        Assert.AreEqual(DamageType.Hybrid, persisted.DamageType);
        Assert.AreEqual(CreatureFamily.Beast, persisted.CreatureFamily);
        Assert.AreEqual(MythosType.Primordial, persisted.Mythos);
        Assert.IsFalse(persisted.IsCore);
        Assert.AreEqual(0, persisted.Skills.Count);
        Assert.IsNull(persisted.RoomId);
        Assert.IsNull(persisted.Treasure);
        Assert.AreEqual(0, verification.Skills.Count());
        Assert.AreEqual(0, verification.Items.Count());
        VerifyMessage("created successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void CreateMonster_DuplicateCoreName_RepromptsAndPreservesCoreDefinition()
    {
        var core = SeedDefinition(name: "Core monster", isCore: true);
        SetupCreation(ThreatLevel.Boss);
        SetupText("Enter monster name", "  cOrE mOnStEr  ", "  Custom monster  ");
        SetupText("Enter monster description", "  Custom description  ");

        _management.CreateMonster();

        using var verification = OpenVerificationContext();
        var original = verification.Monsters.Single(m => m.Id == core.Id);
        var custom = verification.Monsters.Single(m => m.Name == "Custom monster");
        Assert.AreEqual("Core monster", original.Name);
        Assert.IsTrue(original.IsCore);
        Assert.AreEqual(MythosType.Sunborn, original.Mythos);
        Assert.AreEqual(MythosType.Primordial, custom.Mythos);
        Assert.IsFalse(custom.IsCore);
        Assert.AreEqual("Custom description", custom.Description);
        Assert.AreEqual(2, verification.Monsters.Count());
        VerifyMessage("already exists", ConsoleColor.Yellow);
    }

    [TestMethod]
    [DataRow("Enter monster name")]
    [DataRow("Enter monster description")]
    [DataRow("Enter minimum spawn level")]
    public void CreateMonster_FieldCancelled_DoesNotInsertDefinition(string prompt)
    {
        SeedDefinition();
        SetupCreation();
        SetupText(prompt, (string?)null);

        _management.CreateMonster();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        Assert.AreEqual(1, verification.Monsters.Count());
        Assert.IsFalse(verification.Monsters.Any(m => m.Name == "Custom monster"));
        VerifyMessage("Monster creation cancelled.");
    }

    [TestMethod]
    public void CreateMonster_CreatureFamilyCancelled_DoesNotInsertDefinition()
    {
        SetupCreation();
        _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select monster creature family")).Returns((CreatureFamily?)null);

        _management.CreateMonster();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        Assert.IsFalse(verification.Monsters.Any());
        VerifyMessage("Monster creation cancelled.");
    }

    [TestMethod]
    public void CreateMonster_ConfirmationDeclined_DoesNotInsertDefinition()
    {
        SeedDefinition();
        SetupCreation(confirm: false);

        _management.CreateMonster();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        Assert.AreEqual(1, verification.Monsters.Count());
        VerifyMessage("Monster creation cancelled.");
        VerifyMessage("created successfully", ConsoleColor.Green, 0);
    }

    [TestMethod]
    public void CreateMonster_InvalidLevelThenValid_PersistsOnlyValidDefinition()
    {
        SetupCreation();
        SetupText("Enter minimum spawn level", "0", "-1", "2147483648", "8");

        _management.CreateMonster();

        using var verification = OpenVerificationContext();
        Assert.AreEqual(8, verification.Monsters.Single().Level);
        VerifyMessage("Invalid input. Enter a minimum spawn level", ConsoleColor.Yellow, 3);
    }

    [TestMethod]
    public void CreateMonster_LevelAboveCampaignCap_PersistsWithWarning()
    {
        SetupCreation(ThreatLevel.Elite);
        SetupText("Enter minimum spawn level", "25");

        _management.CreateMonster();

        using var verification = OpenVerificationContext();
        Assert.AreEqual(25, verification.Monsters.Single().Level);
        VerifyMessage("exceeds the current maximum campaign floor", ConsoleColor.Yellow);
        VerifyMessage("created successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void CreateMonster_DatabaseRejectsInsert_DoesNotLeavePendingDefinition()
    {
        SeedDefinition();
        SetupCreation();
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectMonsterInsert
            BEFORE INSERT ON Monsters
            WHEN NEW.Name = 'Custom monster'
            BEGIN
                SELECT RAISE(ABORT, 'Rejected test insert');
            END;
            """);

        Assert.ThrowsException<DbUpdateException>(() => _management.CreateMonster());

        // A failed draft must not be retried by a later SaveChanges.
        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Monsters.Single());
        VerifyMessage("created successfully", ConsoleColor.Green, 0);
    }

    #endregion

    #region Editing Tests

    [TestMethod]
    public void EditMonster_Confirmed_PersistsEditableFieldsAndPreservesRelationships()
    {
        var monster = SeedDefinition(withRelationships: true);
        int id = monster.Id;
        int skillId = monster.Skills.Single().Id;
        int treasureId = monster.Treasure!.Id;
        int roomId = monster.Room!.Id;
        _context.ChangeTracker.Clear();
        SetupSelection("edit", id);
        SetupAllEdits();
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(() =>
        {
            // Verify both the working entity and persisted row are still original before confirmation.
            AssertOriginal(_context.Monsters.Local.Single(m => m.Id == id));
            using var before = OpenVerificationContext();
            AssertOriginal(before.Monsters.Single(m => m.Id == id));
            return true;
        });

        _management.EditMonster();

        using var verification = OpenVerificationContext();
        var persisted = verification.Monsters.Include(m => m.Skills).Include(m => m.Treasure).Include(m => m.Room).Single(m => m.Id == id);
        Assert.AreEqual("Updated", persisted.Name);
        Assert.AreEqual("Updated description", persisted.Description);
        Assert.AreEqual(12, persisted.Level);
        Assert.AreEqual(ThreatLevel.High, persisted.ThreatLevel);
        Assert.AreEqual(DamageType.Hybrid, persisted.DamageType);
        Assert.AreEqual(CreatureFamily.Dragon, persisted.CreatureFamily);
        Assert.AreEqual(MythosType.Sunborn, persisted.Mythos);
        Assert.IsFalse(persisted.IsCore);
        Assert.AreEqual("Monster", persisted.MonsterType);
        Assert.AreEqual(skillId, persisted.Skills.Single().Id);
        Assert.AreEqual(treasureId, persisted.Treasure!.Id);
        Assert.AreEqual(roomId, persisted.Room!.Id);
        Assert.AreEqual(id, verification.Skills.Single(s => s.Id == skillId).MonsterId);
        Assert.AreEqual(id, verification.Items.Single(i => i.Id == treasureId).MonsterId);
        Assert.AreEqual(1, verification.Monsters.Count());
        Assert.AreEqual(1, verification.Skills.Count());
        Assert.AreEqual(1, verification.Items.Count());
        Assert.AreEqual(1, verification.Rooms.Count());
        VerifyMessage("updated successfully", ConsoleColor.Green);
    }

    [TestMethod]
    [DataRow(ThreatLevel.Elite, "EliteMonster")]
    [DataRow(ThreatLevel.Boss, "BossMonster")]
    public void EditMonster_SpecializedDefinition_PreservesDiscriminatorAndThreat(ThreatLevel threat, string type)
    {
        var monster = SeedDefinition(threat: threat);
        _context.ChangeTracker.Clear();
        SetupSelection("edit", monster.Id);
        SetupChoices(6, 3, 4, 5, 6);
        SetupText("Enter new minimum spawn level", "15");
        _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select new damage type")).Returns(DamageType.Hybrid);
        _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select new creature family")).Returns(CreatureFamily.Dragon);
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(true);

        _management.EditMonster();

        using var verification = OpenVerificationContext();
        var persisted = verification.Monsters.Single();
        Assert.AreEqual(monster.Id, persisted.Id);
        Assert.AreEqual(threat, persisted.ThreatLevel);
        Assert.AreEqual(type, persisted.MonsterType);
        Assert.AreEqual(type, persisted.GetType().Name);
        Assert.AreEqual(15, persisted.Level);
        Assert.AreEqual(DamageType.Hybrid, persisted.DamageType);
        Assert.AreEqual(CreatureFamily.Dragon, persisted.CreatureFamily);
        Assert.AreEqual(MythosType.Sunborn, persisted.Mythos);
        VerifyMessage("updated successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void EditMonster_DiscardedChanges_DoNotLeakIntoLaterSave()
    {
        var monster = SeedDefinition(withRelationships: true);
        int id = monster.Id;
        _context.ChangeTracker.Clear();
        SetupSelection("edit", id);
        SetupChoices(7, 2, 3, 0);
        SetupText("Enter new description", "Changed description");
        SetupText("Enter new minimum spawn level", "9");
        _input.Setup(i => i.ConfirmAction(DiscardPrompt(monster))).Returns(true);

        _management.EditMonster();

        AssertOriginal(_context.Monsters.Local.Single(m => m.Id == id));
        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        var persisted = verification.Monsters.Include(m => m.Skills).Include(m => m.Treasure).Single();
        AssertOriginal(persisted);
        Assert.AreEqual(1, persisted.Skills.Count);
        Assert.IsNotNull(persisted.Treasure);
        VerifyMessage("updated successfully", ConsoleColor.Green, 0);
    }

    [TestMethod]
    public void EditMonster_SaveDeclinedThenDiscarded_PreservesDefinition()
    {
        var monster = SeedDefinition();
        _context.ChangeTracker.Clear();
        SetupSelection("edit", monster.Id);
        SetupChoices(7, 3, 7, 0);
        SetupText("Enter new minimum spawn level", "9");
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(false);
        _input.Setup(i => i.ConfirmAction(DiscardPrompt(monster))).Returns(true);

        _management.EditMonster();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Monsters.Single());
        VerifyMessage("updated successfully", ConsoleColor.Green, 0);
    }

    [TestMethod]
    public void EditMonster_InvalidLevelThenCancelled_PreservesOriginalLevel()
    {
        var monster = SeedDefinition();
        _context.ChangeTracker.Clear();
        SetupSelection("edit", monster.Id);
        SetupChoices(7, 3, 0);
        SetupText("Enter new minimum spawn level", "-2", "0", null);

        _management.EditMonster();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Monsters.Single());
        VerifyMessage("Invalid input. Enter a minimum spawn level", ConsoleColor.Yellow, 2);
        VerifyMessage("Field edit cancelled. Previous value retained.");
    }

    [TestMethod]
    public void EditMonster_DuplicateCoreName_RejectsRenameAndPersistsUniqueName()
    {
        var core = SeedDefinition(name: "Protected", isCore: true);
        var custom = SeedDefinition();
        _context.ChangeTracker.Clear();
        SetupSelection("edit", custom.Id);
        SetupChoices(7, 1, 7);
        SetupText("Enter new name", " protected ", " Renamed ");
        _input.Setup(i => i.ConfirmAction(SavePrompt(custom))).Returns(true);

        _management.EditMonster();

        using var verification = OpenVerificationContext();
        var protectedRow = verification.Monsters.Single(m => m.Id == core.Id);
        Assert.IsTrue(protectedRow.IsCore);
        Assert.AreEqual("Protected", protectedRow.Name);
        Assert.AreEqual("Renamed", verification.Monsters.Single(m => m.Id == custom.Id).Name);
        Assert.AreEqual(2, verification.Monsters.Count());
        VerifyMessage("already exists", ConsoleColor.Yellow);
    }

    [TestMethod]
    public void EditMonster_KeepOwnName_DoesNotRequireAnotherName()
    {
        var monster = SeedDefinition();
        _context.ChangeTracker.Clear();
        SetupSelection("edit", monster.Id);
        SetupChoices(7, 1, 0);
        SetupText("Enter new name", "Original");

        _management.EditMonster();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Monsters.Single());
        VerifyMessage("already exists", ConsoleColor.Yellow, 0);
    }

    [TestMethod]
    public void EditMonster_DatabaseRejectsUpdate_RestoresWorkingObjectAndPersistedDefinition()
    {
        var monster = SeedDefinition(withRelationships: true);
        int id = monster.Id;
        int skillId = monster.Skills.Single().Id;
        int treasureId = monster.Treasure!.Id;
        _context.ChangeTracker.Clear();
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectMonsterUpdate
            BEFORE UPDATE ON Monsters
            WHEN NEW.Description = 'Updated description'
            BEGIN
                SELECT RAISE(ABORT, 'Rejected test update');
            END;
            """);

        Monster? selected = null;
        SetupSelection("edit", id, selectedCallback: m => selected = m);
        SetupAllEdits();
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(true);

        Assert.ThrowsException<DbUpdateException>(() => _management.EditMonster());

        // The DAO may detach the failed graph. Inspect the actual selected instance.
        Assert.IsNotNull(selected);
        AssertOriginal(selected);
        Assert.AreEqual(skillId, selected.Skills.Single().Id);
        Assert.AreEqual(treasureId, selected.Treasure!.Id);

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        var persisted = verification.Monsters.Include(m => m.Skills).Include(m => m.Treasure).Single();
        AssertOriginal(persisted);
        Assert.AreEqual(skillId, persisted.Skills.Single().Id);
        Assert.AreEqual(treasureId, persisted.Treasure!.Id);
        VerifyMessage("updated successfully", ConsoleColor.Green, 0);
    }

    #endregion

    #region Core Protection Tests

    [TestMethod]
    [DataRow("edit")]
    [DataRow("delete")]
    public void ManagementAction_CoreOnlyDatabase_DoesNotOfferCoreDefinition(string action)
    {
        var core = SeedDefinition(isCore: true);
        _context.ChangeTracker.Clear();

        RunAction(action);

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        var persisted = verification.Monsters.Single();
        Assert.AreEqual(core.Id, persisted.Id);
        Assert.IsTrue(persisted.IsCore);
        AssertOriginal(persisted);
        _input.VerifyNoOtherCalls();
        VerifyMessage($"No monsters available to {action}.", ConsoleColor.Yellow);
    }

    [TestMethod]
    [DataRow("edit")]
    [DataRow("delete")]
    public void ManagementAction_SelectionListExcludesCoreDefinitions(string action)
    {
        var core = SeedDefinition(name: "Core monster", isCore: true);
        var custom = SeedDefinition();
        _context.ChangeTracker.Clear();
        _input.Setup(i => i.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(),
                $"Select a monster to {action}", It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((List<Monster> items, Func<Monster, string> _, string _, Func<Monster, ConsoleColor>? _) =>
            {
                Assert.AreEqual(custom.Id, items.Single().Id);
                Assert.IsFalse(items.Any(m => m.Id == core.Id || m.IsCore));
                return (Monster?)null;
            });

        RunAction(action);

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        Assert.AreEqual(2, verification.Monsters.Count());
        Assert.IsTrue(verification.Monsters.Single(m => m.Id == core.Id).IsCore);
        VerifyMessage("Monster selection cancelled.");
    }

    [TestMethod]
    [DataRow("edit")]
    [DataRow("delete")]
    public void ManagementAction_SelectorReturnsPersistedCoreDefinition_RejectsBypass(string action)
    {
        var core = SeedDefinition(isCore: true);
        SeedDefinition(name: "Custom");
        _context.ChangeTracker.Clear();
        var protectedMonster = _context.Monsters.Single(m => m.Id == core.Id);
        _input.Setup(i => i.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(),
                $"Select a monster to {action}", It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns(protectedMonster);

        RunAction(action);

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        var persisted = verification.Monsters.Single(m => m.Id == core.Id);
        Assert.IsTrue(persisted.IsCore);
        AssertOriginal(persisted);
        Assert.AreEqual(2, verification.Monsters.Count());
        VerifyMessage("Core game monsters cannot be modified.", ConsoleColor.Yellow);
    }

    #endregion

    #region Deletion Tests

    [TestMethod]
    public void DeleteMonster_Confirmed_PreservesAndUnassignsNonCoreRelationships()
    {
        var monster = SeedDefinition(withRelationships: true);
        int id = monster.Id;
        int skillId = monster.Skills.Single().Id;
        int treasureId = monster.Treasure!.Id;
        int roomId = monster.Room!.Id;
        _context.ChangeTracker.Clear();
        SetupSelection("delete", id);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(monster))).Returns(true);

        _management.DeleteMonster();

        using var verification = OpenVerificationContext();
        Assert.IsFalse(verification.Monsters.Any(m => m.Id == id));
        Assert.IsNull(verification.Skills.Single(s => s.Id == skillId).MonsterId);
        Assert.IsNull(verification.Items.Single(i => i.Id == treasureId).MonsterId);
        Assert.AreEqual(0, verification.Rooms.Include(r => r.Monsters).Single(r => r.Id == roomId).Monsters.Count);
        Assert.AreEqual(1, verification.Skills.Count());
        Assert.AreEqual(1, verification.Items.Count());
        Assert.AreEqual(1, verification.Rooms.Count());
        VerifyMessage("1 assigned skill(s) will become unassigned", ConsoleColor.Yellow);
        VerifyMessage("removed from room [Lair]", ConsoleColor.Yellow);
        VerifyMessage("Treasure [Sword] will become unassigned", ConsoleColor.Yellow);
        VerifyMessage("deleted successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void DeleteMonster_ConfirmationDeclined_PreservesCompleteGraph()
    {
        var monster = SeedDefinition(withRelationships: true);
        int id = monster.Id;
        int skillId = monster.Skills.Single().Id;
        int treasureId = monster.Treasure!.Id;
        int roomId = monster.Room!.Id;
        _context.ChangeTracker.Clear();
        SetupSelection("delete", id);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(monster))).Returns(false);

        _management.DeleteMonster();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        var persisted = verification.Monsters.Include(m => m.Skills).Include(m => m.Treasure).Include(m => m.Room).Single();
        AssertOriginal(persisted);
        Assert.AreEqual(skillId, persisted.Skills.Single().Id);
        Assert.AreEqual(treasureId, persisted.Treasure!.Id);
        Assert.AreEqual(roomId, persisted.Room!.Id);
        Assert.AreEqual(id, verification.Skills.Single(s => s.Id == skillId).MonsterId);
        Assert.AreEqual(id, verification.Items.Single(i => i.Id == treasureId).MonsterId);
        VerifyMessage("Monster deletion cancelled.");
        VerifyMessage("deleted successfully", ConsoleColor.Green, 0);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteMonster_CoreDependency_PreservesMonsterAndRelationships(bool coreSkill)
    {
        var monster = SeedDefinition(withRelationships: true, coreSkill: coreSkill, coreTreasure: !coreSkill);
        int id = monster.Id;
        int skillId = monster.Skills.Single().Id;
        int treasureId = monster.Treasure!.Id;
        _context.ChangeTracker.Clear();
        SetupSelection("delete", id);

        _management.DeleteMonster();

        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        AssertOriginal(verification.Monsters.Single());
        var skill = verification.Skills.Single(s => s.Id == skillId);
        var treasure = verification.Items.Single(i => i.Id == treasureId);
        Assert.AreEqual(id, skill.MonsterId);
        Assert.AreEqual(id, treasure.MonsterId);
        Assert.AreEqual(coreSkill, skill.IsCore);
        Assert.AreEqual(!coreSkill, treasure.IsCore);
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        VerifyMessage(coreSkill ? "Monsters with assigned core skills cannot be deleted."
            : "Monsters with assigned core treasure cannot be deleted.", ConsoleColor.Yellow);
    }

    [TestMethod]
    public void DeleteMonster_DatabaseRejectsDeletion_PreservesCompleteGraph()
    {
        var monster = SeedDefinition(withRelationships: true);
        int id = monster.Id;
        int skillId = monster.Skills.Single().Id;
        int treasureId = monster.Treasure!.Id;
        int roomId = monster.Room!.Id;
        _context.ChangeTracker.Clear();
        _context.Database.ExecuteSqlRaw("""
            CREATE TRIGGER RejectMonsterDeletion
            BEFORE DELETE ON Monsters
            BEGIN
                SELECT RAISE(ABORT, 'Rejected test deletion');
            END;
            """);

        SetupSelection("delete", id);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(monster))).Returns(true);

        Assert.ThrowsException<DbUpdateException>(() => _management.DeleteMonster());

        // EF's relational transaction must roll back both the deletion and FK changes.
        _context.SaveChanges();
        using var verification = OpenVerificationContext();
        var persisted = verification.Monsters.Include(m => m.Skills).Include(m => m.Treasure).Include(m => m.Room).Single();
        AssertOriginal(persisted);
        Assert.AreEqual(skillId, persisted.Skills.Single().Id);
        Assert.AreEqual(treasureId, persisted.Treasure!.Id);
        Assert.AreEqual(roomId, persisted.Room!.Id);
        Assert.AreEqual(id, verification.Skills.Single(s => s.Id == skillId).MonsterId);
        Assert.AreEqual(id, verification.Items.Single(i => i.Id == treasureId).MonsterId);
        VerifyMessage("deleted successfully", ConsoleColor.Green, 0);
    }

    #endregion

    #region Generation Compatibility Tests

    [TestMethod]
    public void CreateMonster_CustomDefinition_BecomesEligibleAtMinimumSpawnLevel()
    {
        SetupCreation(ThreatLevel.High);
        SetupText("Enter minimum spawn level", "5");

        _management.CreateMonster();

        using var verification = OpenVerificationContext();
        var dao = new MonsterDao(verification);
        Assert.IsFalse(dao.GetNonBossMonstersByMaxLevel(4).Any());
        var eligible = dao.GetNonBossMonstersByMaxLevel(5).Single();
        Assert.AreEqual("Custom monster", eligible.Name);
        Assert.AreEqual(MythosType.Primordial, eligible.Mythos);
        Assert.AreEqual(eligible.Id, dao.GetMonstersByMaxLevelAndThreatLevel(5, ThreatLevel.High).Single().Id);
    }

    [TestMethod]
    public void CreateMonster_BossDefinition_NotIncludedInNonBossPool()
    {
        SetupCreation(ThreatLevel.Boss);

        _management.CreateMonster();

        using var verification = OpenVerificationContext();
        var dao = new MonsterDao(verification);
        Assert.IsFalse(dao.GetNonBossMonstersByMaxLevel(5).Any());
        Assert.IsInstanceOfType<BossMonster>(dao.GetMonstersByMaxLevelAndThreatLevel(5, ThreatLevel.Boss).Single());
    }

    [TestMethod]
    public void EditMonster_UpdatedLevel_ChangesGenerationEligibilityAfterReload()
    {
        var monster = SeedDefinition();
        _context.ChangeTracker.Clear();
        SetupSelection("edit", monster.Id);
        SetupChoices(7, 3, 7);
        SetupText("Enter new minimum spawn level", "8");
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(true);

        _management.EditMonster();

        using var verification = OpenVerificationContext();
        var dao = new MonsterDao(verification);
        Assert.IsFalse(dao.GetNonBossMonstersByMaxLevel(7).Any());
        Assert.AreEqual(monster.Id, dao.GetNonBossMonstersByMaxLevel(8).Single().Id);
        Assert.AreEqual(monster.Id, dao.GetMonstersByMaxLevelAndThreatLevel(8, ThreatLevel.Low).Single().Id);
    }

    #endregion

    #region Helpers

    private GameContext OpenVerificationContext() => new(_options);

    private Monster SeedDefinition(string name = "Original", ThreatLevel threat = ThreatLevel.Low,
        bool isCore = false, bool withRelationships = false, bool coreSkill = false, bool coreTreasure = false)
    {
        var monster = MonsterDefinitionRules.Create(threat);
        monster.Name = name;
        monster.Description = "Original description";
        monster.Level = 3;
        monster.DamageType = DamageType.Martial;
        monster.CreatureFamily = CreatureFamily.Humanoid;
        monster.Mythos = MythosType.Sunborn;
        monster.IsCore = isCore;

        if (withRelationships)
        {
            var skill = CreateSkill("Strike", TestSkillType.Martial);
            skill.IsCore = coreSkill;
            monster.Skills.Add(skill);
            var treasure = CreateItem("Sword", 1, 5, TestItemType.Weapon);
            treasure.IsCore = coreTreasure;
            monster.SetLoot(treasure);
            monster.Room = CreateRoom("Lair");
        }

        // Trusted fixture setup: administrative DAO must reject core definition creation.
        _context.Monsters.Add(monster);
        _context.SaveChanges();
        return monster;
    }

    private void SetupCreation(ThreatLevel threat = ThreatLevel.Low, bool confirm = true)
    {
        SetupText("Enter monster name", "Custom monster");
        SetupText("Enter monster description", "Custom description");
        _input.Setup(i => i.GetOptionalEnumChoice<ThreatLevel>("Select monster threat level")).Returns(threat);
        _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select monster damage type")).Returns(DamageType.Hybrid);
        _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select monster creature family")).Returns(CreatureFamily.Beast);
        SetupText("Enter minimum spawn level", "5");
        _input.Setup(i => i.ConfirmAction("creation of monster [Custom monster]")).Returns(confirm);
    }

    private void SetupSelection(string action, int id, Action<Monster>? selectedCallback = null)
    {
        _input.Setup(i => i.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(),
                $"Select a monster to {action}", It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((List<Monster> items, Func<Monster, string> _, string _, Func<Monster, ConsoleColor>? _) =>
            {
                var selected = items.Single(m => m.Id == id);
                selectedCallback?.Invoke(selected);
                return selected;
            });
    }

    private void SetupAllEdits()
    {
        SetupChoices(7, 1, 2, 3, 4, 5, 6, 7);
        SetupChoices(3, 3);
        SetupText("Enter new name", "Updated");
        SetupText("Enter new description", "Updated description");
        SetupText("Enter new minimum spawn level", "12");
        _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select new damage type")).Returns(DamageType.Hybrid);
        _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select new creature family")).Returns(CreatureFamily.Dragon);
    }

    private void SetupText(string prompt, params string?[] values)
    {
        var sequence = _input.SetupSequence(i => i.ReadOptionalString(prompt, null));
        foreach (var value in values)
            sequence.Returns(value);
        sequence.Throws(new InvalidOperationException($"Unexpected additional input for {prompt}."));
    }

    private void SetupChoices(int maximum, params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(maximum, true));
        foreach (int choice in choices)
            sequence.Returns(choice);
        sequence.Throws(new InvalidOperationException("Unexpected additional menu input."));
    }

    private void RunAction(string action)
    {
        if (action == "edit") _management.EditMonster();
        else _management.DeleteMonster();
    }

    private void VerifyMessage(string message, ConsoleColor color = ConsoleColor.White, int count = 1) =>
        _output.Verify(o => o.WriteLine(It.Is<string>(text => text.Contains(message)), color), Times.Exactly(count));

    private static void AssertOriginal(Monster monster)
    {
        Assert.AreEqual("Original", monster.Name);
        Assert.AreEqual("Original description", monster.Description);
        Assert.AreEqual(3, monster.Level);
        Assert.AreEqual(ThreatLevel.Low, monster.ThreatLevel);
        Assert.AreEqual(DamageType.Martial, monster.DamageType);
        Assert.AreEqual(CreatureFamily.Humanoid, monster.CreatureFamily);
        Assert.AreEqual(MythosType.Sunborn, monster.Mythos);
        Assert.AreEqual("Monster", monster.MonsterType);
    }

    private static string SavePrompt(Monster monster) => $"saving changes to monster [{monster.Name}] (ID: {monster.Id})";
    private static string DiscardPrompt(Monster monster) => $"discarding unsaved changes to [{monster.Name}]";
    private static string DeletePrompt(Monster monster) => $"deletion of monster [{monster.Name}] (ID: {monster.Id})";

    #endregion
}