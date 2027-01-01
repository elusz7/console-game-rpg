using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class MonsterManagementTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IMonsterDao> _dao = null!;
    private MonsterManagement _management = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _dao = new Mock<IMonsterDao>(MockBehavior.Strict);
        _management = new MonsterManagement(_output.Object, _input.Object, _dao.Object);
    }

    #region Constructor Tests

    [TestMethod]
    public void Constructor_NullDependencies_ThrowsArgumentNullException()
    {
        Assert.AreEqual("outputManager", Assert.ThrowsException<ArgumentNullException>(() =>
            new MonsterManagement(null!, _input.Object, _dao.Object)).ParamName);
        Assert.AreEqual("inputManager", Assert.ThrowsException<ArgumentNullException>(() =>
            new MonsterManagement(_output.Object, null!, _dao.Object)).ParamName);
        Assert.AreEqual("monsterDao", Assert.ThrowsException<ArgumentNullException>(() =>
            new MonsterManagement(_output.Object, _input.Object, null!)).ParamName);
    }

    #endregion

    #region Creation Tests

    [TestMethod]
    [DataRow(ThreatLevel.Low, "Monster")]
    [DataRow(ThreatLevel.Medium, "Monster")]
    [DataRow(ThreatLevel.High, "Monster")]
    [DataRow(ThreatLevel.Elite, "EliteMonster")]
    [DataRow(ThreatLevel.Boss, "BossMonster")]
    public void CreateMonster_Confirmed_UsesCorrectConcreteTypeAndDefinition(ThreatLevel threat, string type)
    {
        SetupCreation(threat);
        Monster? created = null;
        _dao.Setup(d => d.AddMonster(It.IsAny<Monster>())).Callback<Monster>(m => created = m);

        _management.CreateMonster();

        Assert.IsNotNull(created);
        Assert.AreEqual(type, created.GetType().Name);
        Assert.AreEqual(type, created.MonsterType);
        Assert.AreEqual("Custom monster", created.Name);
        Assert.AreEqual("Custom description", created.Description);
        Assert.AreEqual(5, created.Level);
        Assert.AreEqual(threat, created.ThreatLevel);
        Assert.AreEqual(DamageType.Hybrid, created.DamageType);
        Assert.AreEqual(CreatureFamily.Beast, created.CreatureFamily);
        Assert.AreEqual(MythosType.Primordial, created.Mythos);
        Assert.IsFalse(created.IsCore);
        Assert.AreEqual(0, created.Skills.Count);
        Assert.IsNull(created.Room);
        Assert.IsNull(created.RoomId);
        Assert.IsNull(created.Treasure);
        _dao.Verify(d => d.AddMonster(created), Times.Once);
        _input.Verify(i => i.GetOptionalEnumChoice<MythosType>(It.IsAny<string>()), Times.Never);
        _input.Verify(i => i.GetEnumChoice<MythosType>(It.IsAny<string>()), Times.Never);
        VerifyMessage("=== Proposed Monster ===", ConsoleColor.Cyan);
        VerifyMessage("created successfully", ConsoleColor.Green);
    }

    [TestMethod]
    [DataRow(DamageType.Martial, CreatureFamily.Humanoid)]
    [DataRow(DamageType.Magical, CreatureFamily.Dragon)]
    [DataRow(DamageType.Hybrid, CreatureFamily.Undead)]
    public void CreateMonster_UsesSelectedDamageAndCreatureFamily(DamageType damage, CreatureFamily family)
    {
        SetupCreation();
        _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select monster damage type")).Returns(damage);
        _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select monster creature family")).Returns(family);
        _dao.Setup(d => d.AddMonster(It.Is<Monster>(m => m.DamageType == damage && m.CreatureFamily == family)));

        _management.CreateMonster();

        _dao.Verify(d => d.AddMonster(It.Is<Monster>(m => m.DamageType == damage && m.CreatureFamily == family)), Times.Once);
    }

    [TestMethod]
    [DataRow("Enter monster name")]
    [DataRow("Enter monster description")]
    [DataRow("Enter minimum spawn level")]
    public void CreateMonster_TextCancelled_DoesNotPersist(string prompt)
    {
        SetupCreation();
        SetupText(prompt, (string?)null);

        _management.CreateMonster();

        AssertNoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        VerifyMessage("Monster creation cancelled.");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void CreateMonster_ClassificationCancelled_DoesNotPersist(int field)
    {
        SetupCreation();
        switch (field)
        {
            case 0:
                _input.Setup(i => i.GetOptionalEnumChoice<ThreatLevel>("Select monster threat level")).Returns((ThreatLevel?)null);
                break;
            case 1:
                _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select monster damage type")).Returns((DamageType?)null);
                break;
            case 2:
                _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select monster creature family")).Returns((CreatureFamily?)null);
                break;
        }

        _management.CreateMonster();

        AssertNoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        VerifyMessage("Monster creation cancelled.");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void CreateMonster_UndefinedClassification_RejectsDefinition(int field)
    {
        SetupCreation();
        switch (field)
        {
            case 0:
                _input.Setup(i => i.GetOptionalEnumChoice<ThreatLevel>("Select monster threat level")).Returns((ThreatLevel)999);
                break;
            case 1:
                _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select monster damage type")).Returns((DamageType)999);
                break;
            case 2:
                _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select monster creature family")).Returns((CreatureFamily)999);
                break;
        }

        _management.CreateMonster();

        AssertNoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        VerifyMessage("Invalid monster classification.", ConsoleColor.Yellow);
    }

    [TestMethod]
    public void CreateMonster_BlankText_RepromptsAndTrims()
    {
        SetupCreation();
        SetupText("Enter monster name", " ", "  Custom monster  ");
        SetupText("Enter monster description", "", "  Custom description  ");
        _dao.Setup(d => d.AddMonster(It.Is<Monster>(m => m.Name == "Custom monster" && m.Description == "Custom description")));

        _management.CreateMonster();

        VerifyMessage("Invalid input. Enter nonempty text.", ConsoleColor.Yellow, 2);
        _dao.Verify(d => d.AddMonster(It.Is<Monster>(m => m.Name == "Custom monster" && m.Description == "Custom description")), Times.Once);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CreateMonster_DuplicateNameIncludingCore_Reprompts(bool isCore)
    {
        SetupCreation();
        var existing = Definition();
        existing.IsCore = isCore;
        existing.Name = "Existing";
        _dao.Setup(d => d.GetAllMonsters()).Returns([existing]);
        SetupText("Enter monster name", "  eXiStInG  ", "Custom monster");
        _dao.Setup(d => d.AddMonster(It.Is<Monster>(m => m.Name == "Custom monster")));

        _management.CreateMonster();

        VerifyMessage("already exists", ConsoleColor.Yellow);
        _dao.Verify(d => d.GetAllMonsters(), Times.Exactly(2));
        _dao.Verify(d => d.AddMonster(It.Is<Monster>(m => m.Name == "Custom monster")), Times.Once);
        Assert.AreEqual("Existing", existing.Name);
        Assert.AreEqual(isCore, existing.IsCore);
    }

    [TestMethod]
    public void CreateMonster_InvalidMinimumSpawnLevels_Reprompts()
    {
        SetupCreation();
        SetupText("Enter minimum spawn level", "0", "-1", "invalid", "1.5", "2147483648", "1");
        _dao.Setup(d => d.AddMonster(It.Is<Monster>(m => m.Level == 1)));

        _management.CreateMonster();

        VerifyMessage("Invalid input. Enter a minimum spawn level", ConsoleColor.Yellow, 5);
        _dao.Verify(d => d.AddMonster(It.Is<Monster>(m => m.Level == 1)), Times.Once);
    }

    [TestMethod]
    public void CreateMonster_MaximumIntLevel_IsAcceptedWithCampaignWarning()
    {
        SetupCreation();
        SetupText("Enter minimum spawn level", int.MaxValue.ToString());
        _dao.Setup(d => d.AddMonster(It.Is<Monster>(m => m.Level == int.MaxValue)));

        _management.CreateMonster();

        VerifyMessage("exceeds the current maximum campaign floor", ConsoleColor.Yellow);
        _dao.Verify(d => d.AddMonster(It.Is<Monster>(m => m.Level == int.MaxValue)), Times.Once);
    }

    [TestMethod]
    [DataRow(ThreatLevel.Medium, 2, 3)]
    [DataRow(ThreatLevel.High, 3, 5)]
    [DataRow(ThreatLevel.Elite, 11, 7)]
    public void CreateMonster_EarlySpawnLevel_WarnsWithoutRejecting(ThreatLevel threat, int campaign, int adventure)
    {
        SetupCreation(threat);
        SetupText("Enter minimum spawn level", "1");
        _dao.Setup(d => d.AddMonster(It.IsAny<Monster>()));

        _management.CreateMonster();

        VerifyMessage($"campaign floor {campaign}.", ConsoleColor.Yellow);
        VerifyMessage($"standard random adventure floor {adventure}.", ConsoleColor.Yellow);
        _dao.Verify(d => d.AddMonster(It.IsAny<Monster>()), Times.Once);
    }

    [TestMethod]
    public void CreateMonster_BossAndUnclassified_WarnsWithoutRejecting()
    {
        SetupCreation(ThreatLevel.Boss);
        _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select monster creature family")).Returns(CreatureFamily.Unclassified);
        _dao.Setup(d => d.AddMonster(It.IsAny<Monster>()));

        _management.CreateMonster();

        VerifyMessage("Boss monsters are not included in standard random adventure generation.", ConsoleColor.Yellow);
        VerifyMessage("no specific creature family", ConsoleColor.Yellow);
        _dao.Verify(d => d.AddMonster(It.IsAny<Monster>()), Times.Once);
    }

    [TestMethod]
    public void CreateMonster_ConfirmationDeclined_DoesNotPersist()
    {
        SetupCreation(confirm: false);

        _management.CreateMonster();

        AssertNoWrites();
        VerifyMessage("=== Proposed Monster ===", ConsoleColor.Cyan);
        VerifyMessage("Monster creation cancelled.");
    }

    [TestMethod]
    public void CreateMonster_DaoRejectsDefinition_DisplaysFailure()
    {
        SetupCreation();
        _dao.Setup(d => d.AddMonster(It.IsAny<Monster>())).Throws(new InvalidOperationException("Rejected definition"));

        _management.CreateMonster();

        _dao.Verify(d => d.AddMonster(It.IsAny<Monster>()), Times.Once);
        VerifyMessage("Monster creation failed: Rejected definition", ConsoleColor.Red);
        VerifyMessage("created successfully", ConsoleColor.Green, 0);
    }

    [TestMethod]
    public void CreateMonster_UnexpectedDaoFailure_Propagates()
    {
        SetupCreation();
        var expected = new ApplicationException("Unexpected failure");
        _dao.Setup(d => d.AddMonster(It.IsAny<Monster>())).Throws(expected);

        Assert.AreSame(expected, Assert.ThrowsException<ApplicationException>(() => _management.CreateMonster()));
        VerifyMessage("created successfully", ConsoleColor.Green, 0);
    }

    #endregion

    #region Selection and Core Protection Tests

    [TestMethod]
    [DataRow("edit")]
    [DataRow("delete")]
    public void ManagementAction_NoCustomMonsters_ReturnsWithoutSelection(string action)
    {
        _dao.Setup(d => d.GetAllNonCoreMonsters()).Returns([]);

        RunAction(action);

        AssertNoWrites();
        _input.VerifyNoOtherCalls();
        _dao.Verify(d => d.GetAllNonCoreMonsters(), Times.Once);
        VerifyMessage($"No monsters available to {action}.", ConsoleColor.Yellow);
    }

    [TestMethod]
    [DataRow("edit")]
    [DataRow("delete")]
    public void ManagementAction_SelectionCancelled_ReturnsWithoutMutation(string action)
    {
        SetupSelection(action, Definition(), cancel: true);

        RunAction(action);

        AssertNoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        VerifyMessage("Monster selection cancelled.");
    }

    [TestMethod]
    [DataRow("edit")]
    [DataRow("delete")]
    public void ManagementAction_CoreMonsterSelected_RejectsAction(string action)
    {
        var monster = Definition();
        monster.IsCore = true;
        SetupSelection(action, monster);

        RunAction(action);

        AssertNoWrites();
        AssertOriginal(monster);
        Assert.IsTrue(monster.IsCore);
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        VerifyMessage("Core game monsters cannot be modified.", ConsoleColor.Yellow);
    }

    #endregion

    #region Editing Tests

    [TestMethod]
    [DataRow(ThreatLevel.Low, 7)]
    [DataRow(ThreatLevel.Elite, 6)]
    [DataRow(ThreatLevel.Boss, 6)]
    public void EditMonster_UsesTypeSpecificMenuAndProtectsReadOnlyFields(ThreatLevel threat, int max)
    {
        var monster = Definition(threat);
        SetupSelection("edit", monster);
        SetupChoices(max, 0);

        _management.EditMonster();

        VerifyMessage("Minimum spawn level", ConsoleColor.White, 2); // summary and option
        VerifyMessage("Mythos: Sunborn (read-only)");
        VerifyMessage("Definition type:", ConsoleColor.White);
        _output.Verify(o => o.WriteLine(It.Is<string>(m => m.Contains(". Threat level")), ConsoleColor.White),
            threat == ThreatLevel.Low ? Times.Once() : Times.Never());
        VerifyMessage("Threat level is fixed for this monster type.", ConsoleColor.White, threat == ThreatLevel.Low ? 0 : 1);
        _output.Verify(o => o.WriteLine(It.Is<string>(m => m.Contains(". Mythos") || m.Contains(". IsCore") || m.Contains(". Definition type")), It.IsAny<ConsoleColor>()), Times.Never);
        AssertNoWrites();
    }

    [TestMethod]
    public void EditMonster_AllFields_StagesUntilConfirmedAndPreservesRelationshipsAndRuntimeState()
    {
        var monster = Definition();
        var skill = CreateSkill("Strike", TestSkillType.Martial);
        var treasure = CreateItem("Sword", 1, 5, TestItemType.Weapon);
        var room = CreateRoom("Lair");
        room.Id = 15;
        monster.Skills.Add(skill);
        monster.SetLoot(treasure);
        monster.Room = room;
        monster.RoomId = room.Id;
        monster.CurrentHealth = 61;
        monster.MaxHealth = 80;
        monster.AttackPower = 13M;
        SetupSelection("edit", monster);
        SetupAllEdits(monster);
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(() =>
        {
            AssertOriginal(monster);
            return true;
        });
        _dao.Setup(d => d.UpdateMonster(monster)).Callback<Monster>(m => AssertUpdated(m));

        _management.EditMonster();

        AssertUpdated(monster);
        Assert.AreSame(skill, monster.Skills.Single());
        Assert.AreSame(treasure, monster.Treasure);
        Assert.AreSame(room, monster.Room);
        Assert.AreEqual(room.Id, monster.RoomId);
        Assert.AreEqual(61, monster.CurrentHealth);
        Assert.AreEqual(80, monster.MaxHealth);
        Assert.AreEqual(13M, monster.AttackPower);
        Assert.IsFalse(monster.IsCore);
        _dao.Verify(d => d.UpdateMonster(monster), Times.Once);
        VerifyMessage("updated successfully", ConsoleColor.Green);
    }

    [TestMethod]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void EditMonster_SpecializedType_CanEditDamageAndFamily(ThreatLevel threat)
    {
        var monster = Definition(threat);
        SetupSelection("edit", monster);
        SetupChoices(6, 4, 5, 6);
        _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select new damage type")).Returns(DamageType.Hybrid);
        _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select new creature family")).Returns(CreatureFamily.Dragon);
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(true);
        _dao.Setup(d => d.UpdateMonster(monster));

        _management.EditMonster();

        Assert.AreEqual(threat, monster.ThreatLevel);
        Assert.AreEqual(DamageType.Hybrid, monster.DamageType);
        Assert.AreEqual(CreatureFamily.Dragon, monster.CreatureFamily);
        Assert.AreEqual(threat == ThreatLevel.Elite ? "EliteMonster" : "BossMonster", monster.MonsterType);
        _dao.Verify(d => d.UpdateMonster(monster), Times.Once);
    }

    [TestMethod]
    public void EditMonster_UnchangedSaveThenBack_DoesNotCallDao()
    {
        var monster = Definition();
        SetupSelection("edit", monster);
        SetupChoices(7, 7, 0);

        _management.EditMonster();

        AssertOriginal(monster);
        AssertNoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        VerifyMessage("No changes to save.");
    }

    [TestMethod]
    public void EditMonster_SaveDeclinedThenDiscarded_DoesNotMutateOriginal()
    {
        var monster = Definition();
        SetupSelection("edit", monster);
        SetupChoices(7, 2, 7, 0);
        SetupText("Enter new description", "Changed description");
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(false);
        _input.Setup(i => i.ConfirmAction(DiscardPrompt(monster))).Returns(true);

        _management.EditMonster();

        AssertOriginal(monster);
        AssertNoWrites();
        VerifyMessage("updated successfully", ConsoleColor.Green, 0);
    }

    [TestMethod]
    public void EditMonster_DiscardDeclined_AllowsLaterSave()
    {
        var monster = Definition();
        SetupSelection("edit", monster);
        SetupChoices(7, 2, 0, 7);
        SetupText("Enter new description", "Changed description");
        _input.Setup(i => i.ConfirmAction(DiscardPrompt(monster))).Returns(false);
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(true);
        _dao.Setup(d => d.UpdateMonster(monster));

        _management.EditMonster();

        Assert.AreEqual("Changed description", monster.Description);
        _dao.Verify(d => d.UpdateMonster(monster), Times.Once);
    }

    [TestMethod]
    public void EditMonster_FieldCancellation_RetainsPreviousStagedValue()
    {
        var monster = Definition();
        SetupSelection("edit", monster);
        SetupChoices(7, 3, 3, 7);
        SetupText("Enter new minimum spawn level", "8", null);
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(true);
        _dao.Setup(d => d.UpdateMonster(monster));

        _management.EditMonster();

        Assert.AreEqual(8, monster.Level);
        VerifyMessage("Field edit cancelled. Previous value retained.");
        _dao.Verify(d => d.UpdateMonster(monster), Times.Once);
    }

    [TestMethod]
    public void EditMonster_ThreatSelectionCancelled_RetainsOriginal()
    {
        var monster = Definition();
        SetupSelection("edit", monster);
        SetupChoices(7, 4, 0);
        SetupChoices(3, 0);

        _management.EditMonster();

        AssertOriginal(monster);
        AssertNoWrites();
        VerifyMessage("Field edit cancelled. Previous value retained.");
    }

    [TestMethod]
    public void EditMonster_InvalidLevelThenValid_Reprompts()
    {
        var monster = Definition();
        SetupSelection("edit", monster);
        SetupChoices(7, 3, 7);
        SetupText("Enter new minimum spawn level", "-1", "0", "2147483648", "12");
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(true);
        _dao.Setup(d => d.UpdateMonster(monster));

        _management.EditMonster();

        Assert.AreEqual(12, monster.Level);
        VerifyMessage("Invalid input. Enter a minimum spawn level", ConsoleColor.Yellow, 3);
        _dao.Verify(d => d.UpdateMonster(monster), Times.Once);
    }

    [TestMethod]
    public void EditMonster_DuplicateCoreNameRejected_OwnNameAllowed()
    {
        var monster = Definition();
        var core = Definition();
        core.Id = 2;
        core.Name = "Reserved";
        core.IsCore = true;
        SetupSelection("edit", monster);
        _dao.Setup(d => d.GetAllMonsters()).Returns([monster, core]);
        SetupChoices(7, 1, 0);
        SetupText("Enter new name", " reserved ", "Original");

        _management.EditMonster();

        AssertOriginal(monster);
        AssertNoWrites();
        VerifyMessage("already exists", ConsoleColor.Yellow);
        _dao.Verify(d => d.GetAllMonsters(), Times.Exactly(2));
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    [DataRow(5)]
    [DataRow(6)]
    public void EditMonster_InvalidEnum_RejectsSaveAndAllowsDiscard(int field)
    {
        var monster = Definition();
        SetupSelection("edit", monster);
        SetupChoices(7, field, 7, 0);
        if (field == 5)
            _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select new damage type")).Returns((DamageType)999);
        else
            _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select new creature family")).Returns((CreatureFamily)999);
        _input.Setup(i => i.ConfirmAction(DiscardPrompt(monster))).Returns(true);

        _management.EditMonster();

        AssertOriginal(monster);
        AssertNoWrites();
        _input.Verify(i => i.ConfirmAction(SavePrompt(monster)), Times.Never);
        VerifyMessage(field == 5 ? "Invalid damage type." : "Invalid creature family.", ConsoleColor.Yellow);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EditMonster_DaoFailure_RestoresOriginalDefinition(bool unexpected)
    {
        var monster = Definition();
        SetupSelection("edit", monster);
        SetupAllEdits(monster);
        _input.Setup(i => i.ConfirmAction(SavePrompt(monster))).Returns(true);
        Exception failure = unexpected ? new ApplicationException("Unexpected") : new InvalidOperationException("Rejected");
        _dao.Setup(d => d.UpdateMonster(monster)).Callback<Monster>(AssertUpdated).Throws(failure);

        if (unexpected)
            Assert.AreSame(failure, Assert.ThrowsException<ApplicationException>(() => _management.EditMonster()));
        else
        {
            _management.EditMonster();
            VerifyMessage("Monster update failed: Rejected", ConsoleColor.Red);
        }

        AssertOriginal(monster);
        _dao.Verify(d => d.UpdateMonster(monster), Times.Once);
        VerifyMessage("updated successfully", ConsoleColor.Green, 0);
    }

    #endregion

    #region Deletion Tests

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteMonster_ProtectsAssignedCoreDependency(bool coreSkill)
    {
        var monster = Definition();
        if (coreSkill)
        {
            var skill = CreateSkill("Core skill", TestSkillType.Martial);
            skill.IsCore = true;
            monster.Skills.Add(skill);
        }
        else
        {
            var treasure = CreateItem("Core treasure", 1, 5, TestItemType.Weapon);
            treasure.IsCore = true;
            monster.SetLoot(treasure);
        }
        SetupSelection("delete", monster);

        _management.DeleteMonster();

        AssertNoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        VerifyMessage(coreSkill ? "Monsters with assigned core skills cannot be deleted."
            : "Monsters with assigned core treasure cannot be deleted.", ConsoleColor.Yellow);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteMonster_WarnsAboutRelationships_UsesNamedConfirmation(bool confirm)
    {
        var monster = Definition();
        var skill = CreateSkill("Strike", TestSkillType.Martial);
        var treasure = CreateItem("Sword", 1, 5, TestItemType.Weapon);
        var room = CreateRoom("Lair");
        room.Id = 15;
        monster.Skills.Add(skill);
        monster.SetLoot(treasure);
        monster.Room = room;
        monster.RoomId = room.Id;
        SetupSelection("delete", monster);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(monster))).Returns(confirm);
        if (confirm)
            _dao.Setup(d => d.DeleteMonster(monster));

        _management.DeleteMonster();

        VerifyMessage("1 assigned skill(s) will become unassigned", ConsoleColor.Yellow);
        VerifyMessage("removed from room [Lair]", ConsoleColor.Yellow);
        VerifyMessage("Treasure [Sword] will become unassigned", ConsoleColor.Yellow);
        _input.Verify(i => i.ConfirmAction(DeletePrompt(monster)), Times.Once);
        _dao.Verify(d => d.DeleteMonster(monster), confirm ? Times.Once() : Times.Never());
        Assert.AreSame(skill, monster.Skills.Single());
        Assert.AreSame(treasure, monster.Treasure);
        Assert.AreSame(room, monster.Room);
        if (confirm)
            VerifyMessage("deleted successfully", ConsoleColor.Green);
        else
            VerifyMessage("Monster deletion cancelled.");
    }

    [TestMethod]
    public void DeleteMonster_DaoRejectsDeletion_DisplaysFailureWithoutSuccess()
    {
        var monster = Definition();
        SetupSelection("delete", monster);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(monster))).Returns(true);
        _dao.Setup(d => d.DeleteMonster(monster)).Throws(new InvalidOperationException("Protected relationship"));

        _management.DeleteMonster();

        VerifyMessage("Monster deletion failed: Protected relationship", ConsoleColor.Red);
        VerifyMessage("deleted successfully", ConsoleColor.Green, 0);
        _dao.Verify(d => d.DeleteMonster(monster), Times.Once);
    }

    [TestMethod]
    public void DeleteMonster_UnexpectedDaoError_Propagates()
    {
        var monster = Definition();
        SetupSelection("delete", monster);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(monster))).Returns(true);
        var failure = new ApplicationException("Unexpected");
        _dao.Setup(d => d.DeleteMonster(monster)).Throws(failure);

        Assert.AreSame(failure, Assert.ThrowsException<ApplicationException>(() => _management.DeleteMonster()));
        VerifyMessage("deleted successfully", ConsoleColor.Green, 0);
    }

    #endregion

    #region Helpers

    private void SetupCreation(ThreatLevel threat = ThreatLevel.Low, bool confirm = true)
    {
        _dao.Setup(d => d.GetAllMonsters()).Returns([]);
        SetupText("Enter monster name", "Custom monster");
        SetupText("Enter monster description", "Custom description");
        _input.Setup(i => i.GetOptionalEnumChoice<ThreatLevel>("Select monster threat level")).Returns(threat);
        _input.Setup(i => i.GetOptionalEnumChoice<DamageType>("Select monster damage type")).Returns(DamageType.Hybrid);
        _input.Setup(i => i.GetOptionalEnumChoice<CreatureFamily>("Select monster creature family")).Returns(CreatureFamily.Beast);
        SetupText("Enter minimum spawn level", "5");
        _input.Setup(i => i.ConfirmAction("creation of monster [Custom monster]")).Returns(confirm);
    }

    private void SetupSelection(string action, Monster monster, bool cancel = false)
    {
        var monsters = new List<Monster> { monster };
        _dao.Setup(d => d.GetAllNonCoreMonsters()).Returns(monsters);
        _input.Setup(i => i.Selector(monsters, It.IsAny<Func<Monster, string>>(),
            $"Select a monster to {action}", It.IsAny<Func<Monster, ConsoleColor>?>())).Returns(cancel ? null : monster);
    }

    private void SetupAllEdits(Monster monster)
    {
        SetupChoices(7, 1, 2, 3, 4, 5, 6, 7);
        SetupChoices(3, 3);
        _dao.Setup(d => d.GetAllMonsters()).Returns([monster]);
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

    private void AssertNoWrites()
    {
        _dao.Verify(d => d.AddMonster(It.IsAny<Monster>()), Times.Never);
        _dao.Verify(d => d.UpdateMonster(It.IsAny<Monster>()), Times.Never);
        _dao.Verify(d => d.DeleteMonster(It.IsAny<Monster>()), Times.Never);
    }

    private void VerifyMessage(string message, ConsoleColor color = ConsoleColor.White, int count = 1) =>
        _output.Verify(o => o.WriteLine(It.Is<string>(text => text.Contains(message)), color), Times.Exactly(count));

    private static Monster Definition(ThreatLevel threat = ThreatLevel.Low)
    {
        var monster = MonsterDefinitionRules.Create(threat);
        monster.Id = 1;
        monster.Name = "Original";
        monster.Description = "Original description";
        monster.Level = 3;
        monster.DamageType = DamageType.Martial;
        monster.CreatureFamily = CreatureFamily.Humanoid;
        monster.Mythos = MythosType.Sunborn;
        return monster;
    }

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

    private static void AssertUpdated(Monster monster)
    {
        Assert.AreEqual("Updated", monster.Name);
        Assert.AreEqual("Updated description", monster.Description);
        Assert.AreEqual(12, monster.Level);
        Assert.AreEqual(ThreatLevel.High, monster.ThreatLevel);
        Assert.AreEqual(DamageType.Hybrid, monster.DamageType);
        Assert.AreEqual(CreatureFamily.Dragon, monster.CreatureFamily);
        Assert.AreEqual(MythosType.Sunborn, monster.Mythos);
        Assert.AreEqual("Monster", monster.MonsterType);
    }

    private static string SavePrompt(Monster monster) => $"saving changes to monster [{monster.Name}] (ID: {monster.Id})";
    private static string DiscardPrompt(Monster monster) => $"discarding unsaved changes to [{monster.Name}]";
    private static string DeletePrompt(Monster monster) => $"deletion of monster [{monster.Name}] (ID: {monster.Id})";

    #endregion
}