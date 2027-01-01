using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class SkillManagementTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<ISkillDao> _skillDao = null!;
    private Mock<IMonsterDao> _monsterDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;
    private SkillManagement _management = null!;

    private Queue<(int Max, int Choice)> _choices = null!;
    private Queue<(string Prompt, string? Value)> _texts = null!;
    private Queue<(string Prompt, bool Confirm, Action? Before)> _confirmations = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _skillDao = new Mock<ISkillDao>(MockBehavior.Strict);
        _monsterDao = new Mock<IMonsterDao>(MockBehavior.Strict);
        _archetypeDao = new Mock<IArchetypeDao>(MockBehavior.Strict);
        _management = new SkillManagement(_input.Object, _output.Object, _skillDao.Object, _monsterDao.Object, _archetypeDao.Object);
        InitializeInputScript();
    }

    [TestCleanup]
    public void Cleanup()
    {
        Assert.AreEqual(0, _choices.Count, "Unused menu choices.");
        Assert.AreEqual(0, _texts.Count, "Unused text inputs.");
        Assert.AreEqual(0, _confirmations.Count, "Unused confirmations.");
        _input.Verify(); // All configured selectors must have been used.
    }

    #region Constructor

    [TestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("skillDao")]
    [DataRow("monsterDao")]
    [DataRow("archetypeDao")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new SkillManagement(
            parameter == "inputManager" ? null! : _input.Object,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "skillDao" ? null! : _skillDao.Object,
            parameter == "monsterDao" ? null! : _monsterDao.Object,
            parameter == "archetypeDao" ? null! : _archetypeDao.Object));
        Assert.AreEqual(parameter, ex.ParamName);
    }

    #endregion

    #region Creation

    [TestMethod]
    [DataRow(SkillType.MartialSkill, typeof(MartialSkill), SkillCategory.Basic)]
    [DataRow(SkillType.MagicSkill, typeof(MagicSkill), SkillCategory.Basic)]
    [DataRow(SkillType.SupportSkill, typeof(SupportSkill), SkillCategory.Support)]
    [DataRow(SkillType.UltimateSkill, typeof(UltimateSkill), SkillCategory.Ultimate)]
    [DataRow(SkillType.BossSkill, typeof(BossSkill), SkillCategory.Ultimate)]
    public void CreateSkill_Confirmed_CreatesCorrectConcreteDefinition(SkillType type, Type concreteType, SkillCategory category)
    {
        PlanCreation(type);
        Skill? saved = null;
        Confirm("creation of skill [Created]", true, () => _skillDao.Verify(d => d.AddSkill(It.IsAny<Skill>()), Times.Never));
        _skillDao.Setup(d => d.AddSkill(It.IsAny<Skill>())).Callback<Skill>(s => saved = s);

        _management.CreateSkill();

        Assert.IsNotNull(saved);
        Assert.AreEqual(concreteType, saved.GetType());
        Assert.AreEqual(type.ToString(), saved.SkillType);
        Assert.AreEqual(category, saved.SkillCategory);
        Assert.AreEqual("Created", saved.Name);
        Assert.AreEqual("Description", saved.Description);
        Assert.AreEqual(125, saved.Power);
        Assert.AreEqual(4, saved.RequiredLevel);
        Assert.AreEqual(3, saved.Cost);
        Assert.AreEqual(5, saved.Cooldown);
        Assert.IsFalse(saved.IsCore);
        Assert.AreEqual(0, saved.Id);
        AssertUnassigned(saved);
        if (saved is MartialSkill martial)
            Assert.AreEqual(DamageType.Hybrid, martial.DamageType);
        if (saved is MagicSkill magic)
        {
            Assert.AreEqual(DamageType.Magical, magic.DamageType);
            Assert.AreEqual(TargetType.AllEnemies, magic.TargetType);
            Assert.IsNull(magic.MinimumThreatLevel);
        }
        if (saved is SupportSkill support)
        {
            Assert.AreEqual(TargetType.AllAllies, support.TargetType);
            Assert.AreEqual(ThreatLevel.High, support.MinimumThreatLevel);
            Assert.AreEqual(StatType.Defense, support.StatAffected);
            Assert.AreEqual(SupportEffectType.Boost, support.SupportEffect);
            Assert.AreEqual(2, support.Duration);
        }
        if (saved is UltimateSkill ultimate)
        {
            Assert.AreEqual(DamageType.Magical, ultimate.DamageType);
            Assert.AreEqual(ThreatLevel.Elite, ultimate.MinimumThreatLevel);
        }
        if (saved is BossSkill boss)
        {
            Assert.AreEqual(DamageType.Hybrid, boss.DamageType);
            Assert.AreEqual(TargetType.SingleEnemy, boss.TargetType);
            Assert.AreEqual(ThreatLevel.Boss, boss.MinimumThreatLevel);
        }
        SkillDefinitionRules.ValidateForPersistence(saved);
        _skillDao.Verify(d => d.AddSkill(saved), Times.Once);
        _skillDao.Verify(d => d.UpdateSkill(It.IsAny<Skill>()), Times.Never);
        Message("Skill [Created] created successfully.", ConsoleColor.Green);
    }

    [TestMethod]
    [DataRow("type")]
    [DataRow("name")]
    [DataRow("description")]
    [DataRow("target")]
    [DataRow("damage")]
    [DataRow("threat")]
    [DataRow("power")]
    [DataRow("level")]
    [DataRow("cost")]
    [DataRow("cooldown")]
    public void CreateSkill_CancelledAtAnyMartialCreationStage_DoesNotPersist(string stage)
    {
        PlanMartialCancellation(stage);
        _management.CreateSkill();

        NoWrites();
        Message("Skill creation cancelled. No skill was created.");
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    [DataRow("stat")]
    [DataRow("duration")]
    public void CreateSkill_SupportSpecificCancellation_DoesNotPersist(string stage)
    {
        Choices((5, 3), (5, 1), (6, stage == "stat" ? 0 : 4)); // Self, Defense
        CreationText();
        if (stage == "duration")
        {
            Choices((6, 1));
            StatsText();
            Text(("Enter support duration", null));
        }

        _management.CreateSkill();

        NoWrites();
        Message("Skill creation cancelled. No skill was created.");
    }

    [TestMethod]
    public void CreateSkill_FinalConfirmationDeclined_DoesNotPersist()
    {
        PlanCreation(SkillType.MartialSkill);
        Confirm("creation of skill [Created]", false);

        _management.CreateSkill();

        NoWrites();
        Message("Skill creation cancelled. No skill was created.");
    }

    [TestMethod]
    public void CreateSkill_BlankTextDuplicateCoreNameAndInvalidNumbers_RetryUntilValid()
    {
        var core = NewSkill(name: "Existing");
        core.IsCore = true;
        _skillDao.Setup(d => d.GetAllSkills()).Returns([core]);
        Choices((5, 1), (2, 1), (2, 1), (6, 1));
        Text(("Enter skill name", " "), ("Enter skill name", " existing "), ("Enter skill name", "  Fresh  "),
            ("Enter skill description", ""), ("Enter skill description", "  Description  "),
            ("Enter skill power (%)", "-1"), ("Enter skill power (%)", "abc"), ("Enter skill power (%)", "100"),
            ("Enter required level", "0"), ("Enter required level", "1"),
            ("Enter resource cost", "-1"), ("Enter resource cost", "0"),
            ("Enter cooldown", "2147483648"), ("Enter cooldown", "0"));
        Confirm("creation of skill [Fresh]", true);
        Skill? saved = null;
        _skillDao.Setup(d => d.AddSkill(It.IsAny<Skill>())).Callback<Skill>(s => saved = s);

        _management.CreateSkill();

        Assert.IsNotNull(saved);
        Assert.AreEqual("Fresh", saved.Name);
        Assert.AreEqual("Description", saved.Description);
        Assert.AreEqual(100, saved.Power);
        Assert.AreEqual(1, saved.RequiredLevel);
        Assert.AreEqual(0, saved.Cost);
        Assert.AreEqual(0, saved.Cooldown);
        _skillDao.Verify(d => d.GetAllSkills(), Times.Exactly(2));
        Message("already exists", ConsoleColor.Yellow);
        _output.Verify(o => o.WriteLine("Invalid input. Enter nonempty text.", ConsoleColor.Yellow), Times.Exactly(2));
        _output.Verify(o => o.WriteLine(It.Is<string>(s => s.StartsWith("Invalid input. Enter an integer")), ConsoleColor.Yellow), Times.Exactly(5));
        Message("no cooldown", ConsoleColor.Yellow);
    }

    [TestMethod]
    public void CreateSkill_EnemySupport_ExcludesHealthAndDerivesReduction()
    {
        Choices((5, 3), (5, 2), (5, 1), (6, 1)); // Enemy, Attack, no explicit threat
        CreationText();
        StatsText(cooldown: "2");
        Text(("Enter support duration", "0"), ("Enter support duration", "2"), ("Enter support duration", "1"));
        Confirm("creation of skill [Created]", true);
        Skill? saved = null;
        _skillDao.Setup(d => d.AddSkill(It.IsAny<Skill>())).Callback<Skill>(s => saved = s);

        _management.CreateSkill();

        Assert.IsInstanceOfType<SupportSkill>(saved);
        var support = (SupportSkill)saved!;
        Assert.AreEqual(StatType.Attack, support.StatAffected);
        Assert.AreEqual(SupportEffectType.Reduce, support.SupportEffect);
        Assert.AreEqual(TargetType.SingleEnemy, support.TargetType);
        Assert.AreEqual(1, support.Duration);
        Assert.AreEqual(2, support.Cooldown);
        _output.Verify(o => o.WriteLine("Invalid input. Enter an integer between 1 and 1.", ConsoleColor.Yellow), Times.Exactly(2));
    }

    [TestMethod]
    public void CreateSkill_Healing_HasZeroDurationAndAllowsZeroCooldown()
    {
        Choices((5, 3), (5, 1), (6, 1), (6, 1));
        CreationText();
        StatsText(cooldown: "0");
        Confirm("creation of skill [Created]", true);
        Skill? saved = null;
        _skillDao.Setup(d => d.AddSkill(It.IsAny<Skill>())).Callback<Skill>(s => saved = s);

        _management.CreateSkill();

        var support = (SupportSkill)saved!;
        Assert.AreEqual(StatType.Health, support.StatAffected);
        Assert.AreEqual(0, support.Duration);
        Assert.AreEqual(0, support.Cooldown);
        _input.Verify(i => i.ReadOptionalString("Enter support duration", null), Times.Never);
    }

    [TestMethod]
    public void CreateSkill_ExpectedDaoFailure_DisplaysFailureWithoutSuccess()
    {
        PlanCreation(SkillType.BossSkill);
        Confirm("creation of skill [Created]", true);
        _skillDao.Setup(d => d.AddSkill(It.IsAny<Skill>())).Throws(new InvalidOperationException("Rejected."));

        _management.CreateSkill();

        Message("Skill creation failed: Rejected.", ConsoleColor.Red);
        NoSuccess();
    }

    [TestMethod]
    public void CreateSkill_UnexpectedDaoFailure_Propagates()
    {
        PlanCreation(SkillType.MartialSkill);
        Confirm("creation of skill [Created]", true);
        var expected = new ApplicationException("Unexpected.");
        _skillDao.Setup(d => d.AddSkill(It.IsAny<Skill>())).Throws(expected);

        Assert.AreSame(expected, Assert.ThrowsException<ApplicationException>(() => _management.CreateSkill()));
        NoSuccess();
    }

    #endregion

    #region Skill Selection and Protection

    [TestMethod]
    [DataRow("edit")]
    [DataRow("assign")]
    [DataRow("unassign")]
    [DataRow("delete")]
    public void AdministrativeActions_EmptyOrCoreOnlyList_DoesNotOfferSelection(string action)
    {
        var core = NewSkill();
        core.IsCore = true;
        SetupSkillQuery(action, [core]);

        Execute(action);

        Message($"No skills available to {action}.", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    [DataRow("edit")]
    [DataRow("assign")]
    [DataRow("unassign")]
    [DataRow("delete")]
    public void AdministrativeActions_SelectionCancelled_DoesNotWrite(string action)
    {
        var skill = NewSkill();
        SelectSkill(action, skill, null);

        Execute(action);

        Message("Skill selection cancelled.");
        NoWrites();
    }

    [TestMethod]
    [DataRow("edit")]
    [DataRow("assign")]
    [DataRow("unassign")]
    [DataRow("delete")]
    public void AdministrativeActions_UnexpectedCoreSelection_IsRejected(string action)
    {
        var custom = NewSkill();
        var core = NewSkill(id: 2);
        core.IsCore = true;
        SetupSkillQuery(action, [core, custom]);
        Select<Skill>($"Select a skill to {action}", list =>
        {
            CollectionAssert.AreEqual(new[] { custom }, list.ToArray());
            return core;
        });

        Execute(action);

        Message("Core game skills cannot be modified.", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    public void EditSkill_SelectionNotInEligibleList_IsRejected()
    {
        var skill = NewSkill();
        SelectSkill("edit", skill, NewSkill());

        _management.EditSkill();

        Message("not an eligible persisted definition", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    public void EditSkill_UnpersistedSelection_IsRejected()
    {
        var skill = NewSkill(id: 0);
        SelectSkill("edit", skill, skill);

        _management.EditSkill();

        Message("not an eligible persisted definition", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    [DataRow("edit", true)]
    [DataRow("edit", false)]
    [DataRow("unassign", true)]
    [DataRow("unassign", false)]
    public void EditOrUnassign_CoreOwnerResolvedById_IsRejected(string action, bool archetypeOwner)
    {
        var skill = NewSkill();
        if (archetypeOwner)
        {
            var owner = NewArchetype();
            owner.IsCore = true;
            skill.ArchetypeId = owner.Id;
            _archetypeDao.Setup(d => d.GetAllArchetypes()).Returns([owner]);
        }
        else
        {
            var owner = NewMonster();
            owner.IsCore = true;
            skill.MonsterId = owner.Id;
            _monsterDao.Setup(d => d.GetAllMonsters()).Returns([owner]);
        }
        SelectSkill(action, skill, skill);

        Execute(action);

        Message(action == "edit" ? "Skills assigned to core definitions cannot be modified." : "Skills cannot be removed from core definitions.", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    [DataRow("edit")]
    [DataRow("unassign")]
    public void EditOrUnassign_MissingOwner_IsRejected(string action)
    {
        var skill = NewSkill();
        skill.ArchetypeId = 99;
        _archetypeDao.Setup(d => d.GetAllArchetypes()).Returns([]);
        SelectSkill(action, skill, skill);

        Execute(action);

        Message("existing skill assignment could not be resolved", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    [DataRow("edit")]
    [DataRow("unassign")]
    public void EditOrUnassign_BothOwners_IsRejectedWithoutOwnerQuery(string action)
    {
        var skill = NewSkill();
        skill.ArchetypeId = 10;
        skill.MonsterId = 20;
        SelectSkill(action, skill, skill);

        Execute(action);

        Message("both an archetype and a monster", ConsoleColor.Yellow);
        NoWrites();
        _archetypeDao.VerifyNoOtherCalls();
        _monsterDao.VerifyNoOtherCalls();
    }

    #endregion

    #region Editing

    [TestMethod]
    [DataRow(SkillType.MartialSkill, 10)]
    [DataRow(SkillType.MagicSkill, 9)]
    [DataRow(SkillType.SupportSkill, 10)]
    [DataRow(SkillType.UltimateSkill, 10)]
    [DataRow(SkillType.BossSkill, 8)]
    public void EditSkill_SaveWithoutChangesThenBack_DoesNotCallDao(SkillType type, int saveChoice)
    {
        var skill = NewSkill(type);
        SelectSkill("edit", skill, skill);
        Choices((saveChoice, saveChoice), (saveChoice, 0));

        _management.EditSkill();

        Message("No changes to save.");
        NoWrites();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void EditSkill_AllMartialFields_StagesUntilConfirmedAndPreservesIdentityAndRuntime()
    {
        var skill = (MartialSkill)NewSkill();
        skill.ElapsedTime = 17;
        SelectSkill("edit", skill, skill);
        _skillDao.Setup(d => d.GetAllSkills()).Returns([skill]);
        Choices((10, 1), (10, 2), (10, 3), (10, 4), (10, 5), (10, 6), (10, 7), (2, 1), (10, 8), (2, 2), (10, 9), (6, 4), (10, 10));
        Text(("Enter new skill name", "Changed"), ("Enter new skill description", "Changed description"),
            ("Enter new skill power (%)", "200"), ("Enter new required level", "8"), ("Enter new resource cost", "6"), ("Enter new cooldown", "7"));
        Confirm(SavePrompt(skill), true, () =>
        {
            AssertOriginal(skill);
            Assert.AreEqual(17, skill.ElapsedTime);
            _skillDao.Verify(d => d.UpdateSkill(It.IsAny<Skill>()), Times.Never);
        });
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.EditSkill();

        Assert.AreEqual("Changed", skill.Name);
        Assert.AreEqual("Changed description", skill.Description);
        Assert.AreEqual(200, skill.Power);
        Assert.AreEqual(8, skill.RequiredLevel);
        Assert.AreEqual(6, skill.Cost);
        Assert.AreEqual(7, skill.Cooldown);
        Assert.AreEqual(TargetType.SingleEnemy, skill.TargetType);
        Assert.AreEqual(DamageType.Hybrid, skill.DamageType);
        Assert.AreEqual(ThreatLevel.High, skill.MinimumThreatLevel);
        Assert.AreEqual(1, skill.Id);
        Assert.AreEqual(nameof(MartialSkill), skill.SkillType);
        Assert.AreEqual(SkillCategory.Basic, skill.SkillCategory);
        Assert.AreEqual(17, skill.ElapsedTime);
        Assert.IsFalse(skill.IsCore);
        AssertUnassigned(skill);
        _skillDao.Verify(d => d.UpdateSkill(skill), Times.Once);
        Message("Skill [Changed] updated successfully.", ConsoleColor.Green);
    }

    [TestMethod]
    public void EditSkill_FieldCancellation_RetainsPreviousStagedValue()
    {
        var skill = NewSkill();
        SelectSkill("edit", skill, skill);
        Choices((10, 3), (10, 3), (10, 10));
        Text(("Enter new skill power (%)", "150"), ("Enter new skill power (%)", null));
        Confirm(SavePrompt(skill), true);
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.EditSkill();

        Assert.AreEqual(150, skill.Power);
        Message("Field edit cancelled.");
        _skillDao.Verify(d => d.UpdateSkill(skill), Times.Once);
    }

    [TestMethod]
    public void EditSkill_DiscardChanges_KeepsOriginalDefinition()
    {
        var skill = NewSkill();
        SelectSkill("edit", skill, skill);
        Choices((10, 3), (10, 0));
        Text(("Enter new skill power (%)", "200"));
        Confirm("discarding unsaved changes to [Original]", true, () => AssertOriginal(skill));

        _management.EditSkill();

        AssertOriginal(skill);
        NoWrites();
    }

    [TestMethod]
    public void EditSkill_DeclineSaveAndDeclineDiscard_CanStillSaveDraft()
    {
        var skill = NewSkill();
        SelectSkill("edit", skill, skill);
        Choices((10, 3), (10, 10), (10, 0), (10, 10));
        Text(("Enter new skill power (%)", "200"));
        Confirm(SavePrompt(skill), false, () => AssertOriginal(skill));
        Confirm("discarding unsaved changes to [Original]", false, () => AssertOriginal(skill));
        Confirm(SavePrompt(skill), true, () => AssertOriginal(skill));
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.EditSkill();

        Assert.AreEqual(200, skill.Power);
        _skillDao.Verify(d => d.UpdateSkill(skill), Times.Once);
    }

    [TestMethod]
    public void EditSkill_DuplicateNameRejectedAndCaseOnlyRenameAllowed()
    {
        var skill = NewSkill();
        var other = NewSkill(id: 2, name: "Taken");
        other.IsCore = true;
        SelectSkill("edit", skill, skill);
        _skillDao.Setup(d => d.GetAllSkills()).Returns([skill, other]);
        Choices((10, 1), (10, 10));
        Text(("Enter new skill name", " taken "), ("Enter new skill name", "ORIGINAL"));
        Confirm(SavePrompt(skill), true);
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.EditSkill();

        Assert.AreEqual("ORIGINAL", skill.Name);
        _skillDao.Verify(d => d.GetAllSkills(), Times.Once);
        Message("already exists", ConsoleColor.Yellow);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EditSkill_DaoFailure_RestoresOriginalValues(bool unexpected)
    {
        var skill = NewSkill();
        SelectSkill("edit", skill, skill);
        Choices((10, 3), (10, 10));
        Text(("Enter new skill power (%)", "200"));
        Confirm(SavePrompt(skill), true);
        Exception failure = unexpected ? new ApplicationException("Rejected.") : new InvalidOperationException("Rejected.");
        _skillDao.Setup(d => d.UpdateSkill(skill)).Callback<Skill>(s => Assert.AreEqual(200, s.Power)).Throws(failure);

        if (unexpected)
            Assert.AreSame(failure, Assert.ThrowsException<ApplicationException>(() => _management.EditSkill()));
        else
        {
            _management.EditSkill();
            Message("Skill update failed: Rejected.", ConsoleColor.Red);
        }

        AssertOriginal(skill);
        NoSuccess();
    }

    [TestMethod]
    public void EditSkill_AssignedMonster_CannotChangeTargetToAllEnemies()
    {
        var skill = NewSkill();
        var owner = NewMonster();
        skill.MonsterId = owner.Id;
        skill.Monster = owner;
        _monsterDao.Setup(d => d.GetAllMonsters()).Returns([owner]);
        SelectSkill("edit", skill, skill);
        Choices((10, 7), (2, 2), (10, 10), (10, 0));
        Confirm("discarding unsaved changes to [Original]", true);

        _management.EditSkill();

        Assert.AreEqual(TargetType.SingleEnemy, skill.TargetType);
        Assert.AreEqual(owner.Id, skill.MonsterId);
        Message("Monsters cannot use skills targeting all enemies.", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    public void EditSkill_IdentityMismatch_BlocksSaving()
    {
        var skill = NewSkill();
        skill.SkillCategory = SkillCategory.Ultimate;
        SelectSkill("edit", skill, skill);
        Choices((10, 3), (10, 10), (10, 0));
        Text(("Enter new skill power (%)", "200"));
        Confirm("discarding unsaved changes to [Original]", true);

        _management.EditSkill();

        Assert.AreEqual(100, skill.Power);
        Assert.AreEqual(SkillCategory.Ultimate, skill.SkillCategory);
        Message("skill category does not match", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    public void EditSkill_LegacyBossRepair_OnlyAppliedOnConfirmedSave()
    {
        var skill = (BossSkill)NewSkill(SkillType.BossSkill);
        skill.TargetType = TargetType.AllEnemies;
        skill.MinimumThreatLevel = null;
        skill.Phase = 3;
        skill.ElapsedTime = 11;
        SelectSkill("edit", skill, skill);
        Choices((8, 8));
        Confirm(SavePrompt(skill), true, () =>
        {
            Assert.AreEqual(TargetType.AllEnemies, skill.TargetType);
            Assert.IsNull(skill.MinimumThreatLevel);
        });
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.EditSkill();

        Assert.AreEqual(TargetType.SingleEnemy, skill.TargetType);
        Assert.AreEqual(ThreatLevel.Boss, skill.MinimumThreatLevel);
        Assert.AreEqual(3, skill.Phase);
        Assert.AreEqual(11, skill.ElapsedTime);
        Message("Legacy boss targeting", ConsoleColor.Yellow);
    }

    [TestMethod]
    public void EditSkill_LegacyBossRepair_DiscardLeavesOriginalUnchanged()
    {
        var skill = NewSkill(SkillType.BossSkill);
        skill.MinimumThreatLevel = null;
        SelectSkill("edit", skill, skill);
        Choices((8, 0));
        Confirm("discarding unsaved changes to [Original]", true);

        _management.EditSkill();

        Assert.IsNull(skill.MinimumThreatLevel);
        NoWrites();
    }

    #endregion

    #region Atomic Support Editing

    [TestMethod]
    [DataRow("target")]
    [DataRow("stat")]
    [DataRow("cooldown")]
    [DataRow("duration")]
    public void EditSkill_SupportCompositeEditCancellation_DoesNotApplyPartialChanges(string stage)
    {
        var skill = (SupportSkill)NewSkill(SkillType.SupportSkill);
        skill.Cooldown = 0;
        SelectSkill("edit", skill, skill);
        Choices((10, 7), (5, stage == "target" ? 0 : 2));
        if (stage != "target")
            Choices((5, stage == "stat" ? 0 : 1)); // Enemy reduction, Attack
        if (stage == "cooldown")
            Text(("Enter cooldown for a timed support effect", null));
        if (stage == "duration")
            Text(("Enter cooldown for a timed support effect", "3"), ("Enter support duration", null));
        Choices((10, 0));

        _management.EditSkill();

        Assert.AreEqual(TargetType.Self, skill.TargetType);
        Assert.AreEqual(StatType.Health, skill.StatAffected);
        Assert.AreEqual(SupportEffectType.Boost, skill.SupportEffect);
        Assert.AreEqual(0, skill.Cooldown);
        Assert.AreEqual(0, skill.Duration);
        NoWrites();
        Message("Field edit cancelled.");
    }

    [TestMethod]
    public void EditSkill_HealingToTimedEnemyDebuff_UpdatesRelatedFieldsAtomically()
    {
        var skill = (SupportSkill)NewSkill(SkillType.SupportSkill);
        skill.Cooldown = 0;
        SelectSkill("edit", skill, skill);
        Choices((10, 7), (5, 2), (5, 1), (10, 10));
        Text(("Enter cooldown for a timed support effect", "3"), ("Enter support duration", "2"));
        Confirm(SavePrompt(skill), true, () => Assert.AreEqual(StatType.Health, skill.StatAffected));
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.EditSkill();

        Assert.AreEqual(TargetType.SingleEnemy, skill.TargetType);
        Assert.AreEqual(StatType.Attack, skill.StatAffected);
        Assert.AreEqual(SupportEffectType.Reduce, skill.SupportEffect);
        Assert.AreEqual(3, skill.Cooldown);
        Assert.AreEqual(2, skill.Duration);
    }

    [TestMethod]
    public void EditSkill_TimedSupportToHealing_ClearsDurationAndNormalizesThreat()
    {
        var skill = (SupportSkill)NewSkill(SkillType.SupportSkill);
        skill.TargetType = TargetType.AllAllies;
        skill.MinimumThreatLevel = ThreatLevel.High;
        skill.StatAffected = StatType.Defense;
        skill.Duration = 2;
        SelectSkill("edit", skill, skill);
        Choices((10, 7), (5, 1), (6, 1), (10, 9), (6, 1), (10, 10));
        Confirm(SavePrompt(skill), true);
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.EditSkill();

        Assert.AreEqual(TargetType.Self, skill.TargetType);
        Assert.AreEqual(StatType.Health, skill.StatAffected);
        Assert.AreEqual(SupportEffectType.Boost, skill.SupportEffect);
        Assert.AreEqual(0, skill.Duration);
        Assert.IsNull(skill.MinimumThreatLevel);
    }

    [TestMethod]
    public void EditSkill_TimedSupportCooldownAndDuration_EnforceStrictBoundary()
    {
        var skill = (SupportSkill)NewSkill(SkillType.SupportSkill);
        skill.StatAffected = StatType.Defense;
        skill.Duration = 2;
        SelectSkill("edit", skill, skill);
        Choices((10, 6), (10, 8), (10, 10));
        Text(("Enter new cooldown", "2"), ("Enter new cooldown", "4"),
            ("Enter new support duration", "4"), ("Enter new support duration", "3"));
        Confirm(SavePrompt(skill), true);
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.EditSkill();

        Assert.AreEqual(4, skill.Cooldown);
        Assert.AreEqual(3, skill.Duration);
        _output.Verify(o => o.WriteLine(It.Is<string>(s => s.StartsWith("Invalid input. Enter an integer")), ConsoleColor.Yellow), Times.Exactly(2));
    }

    #endregion

    #region Assignment

    [TestMethod]
    public void AssignSkill_AlreadyAssignedSelection_DoesNotWrite()
    {
        var skill = NewSkill();
        skill.ArchetypeId = 10;
        SelectSkill("assign", skill, skill);

        _management.AssignSkill();

        Message("already assigned", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    public void AssignSkill_InvalidDefinition_DoesNotOfferOwners()
    {
        var skill = NewSkill();
        skill.Power = 0;
        SelectSkill("assign", skill, skill);

        _management.AssignSkill();

        Message("Skill power must be positive.", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    public void AssignSkill_OwnerKindCancelled_DoesNotWrite()
    {
        var skill = NewSkill();
        SelectSkill("assign", skill, skill);
        Choices((2, 0));

        _management.AssignSkill();

        AssertUnassigned(skill);
        Message("Skill assignment cancelled.");
        NoWrites();
    }

    [TestMethod]
    public void AssignSkill_PlayerOnlyAreaSkill_OffersOnlyArchetypes()
    {
        var skill = NewSkill();
        skill.TargetType = TargetType.AllEnemies;
        var owner = NewArchetype();
        SelectSkill("assign", skill, skill);
        Choices((1, 1));
        _archetypeDao.Setup(d => d.GetAllNonCoreArchetypes()).Returns([owner]);
        Select<Archetype>("Select an archetype for [Original]", list => list.Single());
        Confirm(AssignPrompt(skill, owner), true);
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.AssignSkill();

        Assert.AreSame(owner, skill.Archetype);
        Assert.AreEqual(owner.Id, skill.ArchetypeId);
        Assert.IsNull(skill.MonsterId);
        _monsterDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AssignSkill_BossSkill_OnlyOffersCompatibleCustomBosses()
    {
        var skill = NewSkill(SkillType.BossSkill);
        var low = NewMonster();
        var elite = NewMonster(ThreatLevel.Elite, id: 21);
        var boss = NewMonster(ThreatLevel.Boss, id: 22);
        var core = NewMonster(ThreatLevel.Boss, id: 23);
        core.IsCore = true;
        SelectSkill("assign", skill, skill);
        Choices((1, 1));
        _monsterDao.Setup(d => d.GetAllNonCoreMonsters()).Returns([low, elite, boss, core]);
        Select<Monster>("Select a monster for [Original]", list =>
        {
            Assert.AreSame(boss, list.Single());
            return boss;
        });
        Confirm(AssignPrompt(skill, boss), true);
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.AssignSkill();

        Assert.AreSame(boss, skill.Monster);
        Assert.AreEqual(boss.Id, skill.MonsterId);
        Assert.IsNull(skill.ArchetypeId);
        _archetypeDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AssignSkill_ArchetypeSelection_FiltersCoreUnsavedAndOppositeDamageTypes()
    {
        var skill = NewSkill();
        var eligible = NewArchetype();
        var incompatible = NewArchetype(ArchetypeType.Magical, id: 11);
        var core = NewArchetype(id: 12);
        core.IsCore = true;
        var unsaved = NewArchetype(id: 0);
        SelectSkill("assign", skill, skill);
        Choices((2, 1));
        _archetypeDao.Setup(d => d.GetAllNonCoreArchetypes()).Returns([incompatible, core, unsaved, eligible]);
        Select<Archetype>("Select an archetype for [Original]", list =>
        {
            Assert.AreSame(eligible, list.Single());
            return eligible;
        });
        Confirm(AssignPrompt(skill, eligible), true, () => AssertUnassigned(skill));
        _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.AssignSkill();

        Assert.AreSame(eligible, skill.Archetype);
        Assert.AreEqual(eligible.Id, skill.ArchetypeId);
        Assert.IsNull(skill.MonsterId);
        _skillDao.Verify(d => d.UpdateSkill(skill), Times.Once);
        Message("assigned successfully", ConsoleColor.Green);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AssignSkill_NoCompatibleOwner_DoesNotWrite(bool archetypeOwner)
    {
        var skill = NewSkill();
        SelectSkill("assign", skill, skill);
        Choices((2, archetypeOwner ? 1 : 2));
        if (archetypeOwner)
            _archetypeDao.Setup(d => d.GetAllNonCoreArchetypes()).Returns([NewArchetype(ArchetypeType.Magical)]);
        else
        {
            var monster = NewMonster();
            monster.DamageType = DamageType.Magical;
            _monsterDao.Setup(d => d.GetAllNonCoreMonsters()).Returns([monster]);
        }

        _management.AssignSkill();

        Message(archetypeOwner ? "No compatible custom archetypes available." : "No compatible custom monsters available.", ConsoleColor.Yellow);
        AssertUnassigned(skill);
        NoWrites();
    }

    [TestMethod]
    [DataRow(true, "selection")]
    [DataRow(false, "selection")]
    [DataRow(true, "confirmation")]
    [DataRow(false, "confirmation")]
    [DataRow(true, "ineligible")]
    [DataRow(false, "ineligible")]
    public void AssignSkill_CancelledOrIneligibleOwner_DoesNotWrite(bool archetypeOwner, string stage)
    {
        var skill = NewSkill();
        SelectSkill("assign", skill, skill);
        Choices((2, archetypeOwner ? 1 : 2));
        if (archetypeOwner)
        {
            var owner = NewArchetype();
            _archetypeDao.Setup(d => d.GetAllNonCoreArchetypes()).Returns([owner]);
            Select<Archetype>("Select an archetype for [Original]", _ => stage == "selection" ? null : stage == "ineligible" ? NewArchetype(id: 99) : owner);
            if (stage == "confirmation")
                Confirm(AssignPrompt(skill, owner), false, () => AssertUnassigned(skill));
        }
        else
        {
            var owner = NewMonster();
            _monsterDao.Setup(d => d.GetAllNonCoreMonsters()).Returns([owner]);
            Select<Monster>("Select a monster for [Original]", _ => stage == "selection" ? null : stage == "ineligible" ? NewMonster(id: 99) : owner);
            if (stage == "confirmation")
                Confirm(AssignPrompt(skill, owner), false, () => AssertUnassigned(skill));
        }

        _management.AssignSkill();

        AssertUnassigned(skill);
        NoWrites();
        Message("Skill assignment cancelled.");
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public void AssignSkill_DaoFailure_RestoresFkNavigationAndInverseCollection(bool archetypeOwner, bool unexpected)
    {
        var skill = NewSkill();
        var sibling = NewSkill(id: 2, name: "Sibling");
        ICollection<Skill> collection;
        SelectSkill("assign", skill, skill);
        Choices((2, archetypeOwner ? 1 : 2));
        if (archetypeOwner)
        {
            var owner = NewArchetype();
            collection = owner.Skills;
            _archetypeDao.Setup(d => d.GetAllNonCoreArchetypes()).Returns([owner]);
            Select<Archetype>("Select an archetype for [Original]", list => list.Single());
            Confirm(AssignPrompt(skill, owner), true);
        }
        else
        {
            var owner = NewMonster();
            collection = owner.Skills;
            _monsterDao.Setup(d => d.GetAllNonCoreMonsters()).Returns([owner]);
            Select<Monster>("Select a monster for [Original]", list => list.Single());
            Confirm(AssignPrompt(skill, owner), true);
        }
        collection.Add(sibling);
        Exception failure = unexpected ? new ApplicationException("Rejected.") : new InvalidOperationException("Rejected.");
        _skillDao.Setup(d => d.UpdateSkill(skill)).Callback(() =>
        {
            Assert.IsTrue(SkillDefinitionRules.HasOwner(skill));
            collection.Add(skill); // Simulate inverse EF fixup before the failure.
        }).Throws(failure);

        if (unexpected)
            Assert.AreSame(failure, Assert.ThrowsException<ApplicationException>(() => _management.AssignSkill()));
        else
        {
            _management.AssignSkill();
            Message("Skill assignment failed: Rejected.", ConsoleColor.Red);
        }

        AssertUnassigned(skill);
        Assert.AreSame(sibling, collection.Single());
        NoSuccess();
    }

    #endregion

    #region Unassignment and Deletion

    [TestMethod]
    public void UnassignSkill_AlreadyUnassigned_NoWrite()
    {
        var skill = NewSkill();
        SelectSkill("unassign", skill, skill);

        _management.UnassignSkill();

        Message("already unassigned", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void UnassignSkill_ConfirmationControlsOwnershipChange(bool archetypeOwner, bool confirmed)
    {
        var skill = NewSkill();
        var label = SetOwnerForUnassign(skill, archetypeOwner, out _);
        SelectSkill("unassign", skill, skill);
        Confirm($"unassignment of skill [Original] (ID: 1) from {label}", confirmed, () => Assert.IsTrue(SkillDefinitionRules.HasOwner(skill)));
        if (confirmed)
            _skillDao.Setup(d => d.UpdateSkill(skill));

        _management.UnassignSkill();

        if (confirmed)
        {
            AssertUnassigned(skill);
            _skillDao.Verify(d => d.UpdateSkill(skill), Times.Once);
            Message("unassigned successfully", ConsoleColor.Green);
        }
        else
        {
            Assert.IsTrue(SkillDefinitionRules.HasOwner(skill));
            NoWrites();
            Message("Skill unassignment cancelled. Assignment retained.");
        }
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public void UnassignSkill_DaoFailure_RestoresOriginalOwnerAndCollectionOrder(bool archetypeOwner, bool unexpected)
    {
        var skill = NewSkill();
        var label = SetOwnerForUnassign(skill, archetypeOwner, out var collection);
        var originalArchetype = skill.Archetype;
        var originalMonster = skill.Monster;
        var before = NewSkill(id: 2);
        var after = NewSkill(id: 3);
        collection.Clear();
        collection.Add(before);
        collection.Add(skill);
        collection.Add(after);
        SelectSkill("unassign", skill, skill);
        Confirm($"unassignment of skill [Original] (ID: 1) from {label}", true);
        Exception failure = unexpected ? new ApplicationException("Rejected.") : new InvalidOperationException("Rejected.");
        _skillDao.Setup(d => d.UpdateSkill(skill)).Callback(() =>
        {
            AssertUnassigned(skill);
            collection.Remove(skill);
        }).Throws(failure);

        if (unexpected)
            Assert.AreSame(failure, Assert.ThrowsException<ApplicationException>(() => _management.UnassignSkill()));
        else
        {
            _management.UnassignSkill();
            Message("Skill unassignment failed: Rejected.", ConsoleColor.Red);
        }

        Assert.AreSame(originalArchetype, skill.Archetype);
        Assert.AreSame(originalMonster, skill.Monster);
        Assert.AreEqual(originalArchetype?.Id, skill.ArchetypeId);
        Assert.AreEqual(originalMonster?.Id, skill.MonsterId);
        CollectionAssert.AreEqual(new[] { before, skill, after }, collection.ToArray());
        NoSuccess();
    }

    [TestMethod]
    public void UnassignSkill_InvalidDefinition_DoesNotPromptForConfirmation()
    {
        var skill = NewSkill();
        SetOwnerForUnassign(skill, true, out _);
        skill.Power = 0;
        SelectSkill("unassign", skill, skill);

        _management.UnassignSkill();

        Message("Skill power must be positive.", ConsoleColor.Yellow);
        NoWrites();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteSkill_AssignedSkill_RequiresUnassignment(bool archetypeOwner)
    {
        var skill = NewSkill();
        if (archetypeOwner)
            skill.ArchetypeId = 10;
        else
            skill.MonsterId = 20;
        SelectSkill("delete", skill, skill);

        _management.DeleteSkill();

        Message("Assigned skills cannot be deleted.", ConsoleColor.Yellow);
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        NoWrites();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void DeleteSkill_ConfirmationIdentifiesSkillAndControlsDeletion(bool confirmed)
    {
        var skill = NewSkill();
        SelectSkill("delete", skill, skill);
        Confirm("deletion of skill [Original] (ID: 1)", confirmed, () =>
            _skillDao.Verify(d => d.DeleteSkill(It.IsAny<Skill>()), Times.Never));
        if (confirmed)
            _skillDao.Setup(d => d.DeleteSkill(skill));

        _management.DeleteSkill();

        _skillDao.Verify(d => d.DeleteSkill(skill), confirmed ? Times.Once() : Times.Never());
        Message(confirmed ? "Skill [Original] deleted successfully." : "Skill deletion cancelled. No skill was deleted.",
            confirmed ? ConsoleColor.Green : null);
    }

    [TestMethod]
    public void DeleteSkill_DaoFailure_DisplaysErrorWithoutSuccess()
    {
        var skill = NewSkill();
        SelectSkill("delete", skill, skill);
        Confirm("deletion of skill [Original] (ID: 1)", true);
        _skillDao.Setup(d => d.DeleteSkill(skill)).Throws(new InvalidOperationException("Rejected."));

        _management.DeleteSkill();

        Message("Skill deletion failed: Rejected.", ConsoleColor.Red);
        NoSuccess();
    }

    #endregion

    #region Helpers

    private static Skill NewSkill(SkillType type = SkillType.MartialSkill, int id = 1, string name = "Original")
    {
        var skill = SkillDefinitionRules.Create(type);
        skill.Id = id;
        skill.Name = name;
        skill.Description = "Original description";
        skill.RequiredLevel = 1;
        skill.Power = 100;
        skill.Cost = 2;
        skill.Cooldown = 3;
        return skill;
    }

    private static Archetype NewArchetype(ArchetypeType type = ArchetypeType.Hybrid, int id = 10) =>
        new(20, 2) { Id = id, Name = "Archetype", ArchetypeType = type };

    private static Monster NewMonster(ThreatLevel threat = ThreatLevel.Low, int id = 20)
    {
        var monster = MonsterDefinitionRules.Create(threat);
        monster.Id = id;
        monster.Name = "Monster";
        monster.DamageType = DamageType.Hybrid;
        monster.Level = 5;
        return monster;
    }

    private void PlanCreation(SkillType type)
    {
        // The order and counts assert the contract of the numbered menus, not just their final values.
        Choices((5, (int)type + 1));
        switch (type)
        {
            case SkillType.MartialSkill: Choices((2, 1), (2, 2), (6, 1)); break;
            case SkillType.MagicSkill: Choices((2, 2)); break;
            case SkillType.SupportSkill: Choices((5, 5), (6, 4), (3, 1)); break;
            case SkillType.UltimateSkill: Choices((2, 1), (3, 2), (3, 2)); break;
            case SkillType.BossSkill: Choices((3, 3)); break;
        }
        CreationText();
        StatsText();
        if (type == SkillType.SupportSkill)
            Text(("Enter support duration", "2"));
    }

    private void CreationText()
    {
        _skillDao.Setup(d => d.GetAllSkills()).Returns([]);
        Text(("Enter skill name", "Created"), ("Enter skill description", "Description"));
    }

    private void StatsText(string cooldown = "5") => Text(("Enter skill power (%)", "125"), ("Enter required level", "4"),
        ("Enter resource cost", "3"), ("Enter cooldown", cooldown));

    private void PlanMartialCancellation(string stage)
    {
        Choices((5, stage == "type" ? 0 : 1));
        if (stage == "type") return;
        Text(("Enter skill name", stage == "name" ? null : "Created"));
        if (stage == "name") return;
        _skillDao.Setup(d => d.GetAllSkills()).Returns([]);
        Text(("Enter skill description", stage == "description" ? null : "Description"));
        if (stage == "description") return;
        Choices((2, stage == "target" ? 0 : 1));
        if (stage == "target") return;
        Choices((2, stage == "damage" ? 0 : 1));
        if (stage == "damage") return;
        Choices((6, stage == "threat" ? 0 : 1));
        if (stage == "threat") return;
        Text(("Enter skill power (%)", stage == "power" ? null : "125"));
        if (stage == "power") return;
        Text(("Enter required level", stage == "level" ? null : "4"));
        if (stage == "level") return;
        Text(("Enter resource cost", stage == "cost" ? null : "3"));
        if (stage == "cost") return;
        Text(("Enter cooldown", null));
    }

    private void SetupSkillQuery(string action, List<Skill> skills)
    {
        switch (action)
        {
            case "edit":
            case "delete": _skillDao.Setup(d => d.GetAllNonCoreSkills()).Returns(skills); break;
            case "assign": _skillDao.Setup(d => d.GetUnassignedNonCoreSkills()).Returns(skills); break;
            case "unassign": _skillDao.Setup(d => d.GetAllAssignedNonCoreSkills()).Returns(skills); break;
            default: throw new ArgumentOutOfRangeException(nameof(action));
        }
    }

    private void SelectSkill(string action, Skill candidate, Skill? selection)
    {
        SetupSkillQuery(action, [candidate]);
        Select<Skill>($"Select a skill to {action}", list =>
        {
            Assert.AreSame(candidate, list.Single());
            return selection;
        });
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

    private string SetOwnerForUnassign(Skill skill, bool archetypeOwner, out ICollection<Skill> collection)
    {
        if (archetypeOwner)
        {
            var owner = NewArchetype();
            skill.Archetype = owner;
            skill.ArchetypeId = owner.Id;
            collection = owner.Skills;
            collection.Add(skill);
            _archetypeDao.Setup(d => d.GetAllArchetypes()).Returns([owner]);
            return $"archetype [{owner.Name}] (ID: {owner.Id})";
        }

        var monster = NewMonster();
        skill.Monster = monster;
        skill.MonsterId = monster.Id;
        collection = monster.Skills;
        collection.Add(skill);
        _monsterDao.Setup(d => d.GetAllMonsters()).Returns([monster]);
        return $"monster [{monster.Name}] (ID: {monster.Id})";
    }

    private static string SavePrompt(Skill skill) => $"saving changes to skill [{skill.Name}] (ID: {skill.Id})";
    private static string AssignPrompt(Skill skill, Archetype owner) => $"assignment of skill [{skill.Name}] (ID: {skill.Id}) to archetype [{owner.Name}] (ID: {owner.Id})";
    private static string AssignPrompt(Skill skill, Monster owner) => $"assignment of skill [{skill.Name}] (ID: {skill.Id}) to monster [{owner.Name}] (ID: {owner.Id})";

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
    }

    private static void AssertUnassigned(Skill skill)
    {
        Assert.IsNull(skill.Archetype);
        Assert.IsNull(skill.ArchetypeId);
        Assert.IsNull(skill.Monster);
        Assert.IsNull(skill.MonsterId);
    }

    private void NoWrites()
    {
        _skillDao.Verify(d => d.AddSkill(It.IsAny<Skill>()), Times.Never);
        _skillDao.Verify(d => d.UpdateSkill(It.IsAny<Skill>()), Times.Never);
        _skillDao.Verify(d => d.DeleteSkill(It.IsAny<Skill>()), Times.Never);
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