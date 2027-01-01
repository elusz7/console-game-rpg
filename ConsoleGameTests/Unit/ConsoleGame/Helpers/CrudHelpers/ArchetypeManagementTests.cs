using System.Globalization;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class ArchetypeManagementTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IArchetypeDao> _dao = null!;
    private ArchetypeManagement _management = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _dao = new Mock<IArchetypeDao>(MockBehavior.Strict);
        _management = new ArchetypeManagement(_input.Object, _output.Object, _dao.Object);
    }

    #region Constructor

    [TestMethod]
    public void Constructor_NullDependencies_RejectsEachDependency()
    {
        Assert.AreEqual("inputManager", Assert.ThrowsException<ArgumentNullException>(() =>
            new ArchetypeManagement(null!, _output.Object, _dao.Object)).ParamName);
        Assert.AreEqual("outputManager", Assert.ThrowsException<ArgumentNullException>(() =>
            new ArchetypeManagement(_input.Object, null!, _dao.Object)).ParamName);
        Assert.AreEqual("archetypeDao", Assert.ThrowsException<ArgumentNullException>(() =>
            new ArchetypeManagement(_input.Object, _output.Object, null!)).ParamName);
    }

    #endregion

    #region Creation

    [TestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void CreateArchetype_ValidDefinition_PersistsExpectedAttributes(ArchetypeType type)
    {
        SetupCreation(type);
        var created = CaptureCreation();

        _management.CreateArchetype();

        var archetype = created();
        Assert.IsNotNull(archetype);
        Assert.AreEqual("Custom", archetype.Name);
        Assert.AreEqual("Test description", archetype.Description);
        Assert.AreEqual("Focus", archetype.ResourceName);
        Assert.AreEqual(type, archetype.ArchetypeType);
        Assert.IsFalse(archetype.IsCore);
        Assert.AreEqual(30, archetype.HealthBase);
        Assert.AreEqual(type == ArchetypeType.Magical ? 0M : 8.25M, archetype.AttackBonus);
        Assert.AreEqual(type == ArchetypeType.Martial ? 0M : 6.50M, archetype.MagicBonus);
        Assert.AreEqual(4M, archetype.DefenseBonus);
        Assert.AreEqual(3M, archetype.ResistanceBonus);
        Assert.AreEqual(2M, archetype.Speed);
        Assert.AreEqual(24, archetype.MaxResource);
        Assert.AreEqual(24, archetype.CurrentResource);
        Assert.AreEqual(5, archetype.RecoveryRate);
        Assert.AreEqual(type == ArchetypeType.Magical ? 0M : 0.6M, archetype.AttackMultiplier);
        Assert.AreEqual(type == ArchetypeType.Martial ? 0M : 0.6M, archetype.MagicMultiplier);
        Assert.AreEqual(0.5M, archetype.DefenseMultiplier);
        Assert.AreEqual(0.4M, archetype.ResistanceMultiplier);
        Assert.AreEqual(0.3M, archetype.SpeedMultiplier);
        Assert.AreEqual(0.2M, archetype.ResourceMultiplier);
        Assert.AreEqual(0.1M, archetype.RecoveryGrowth);
        Assert.AreEqual(0, archetype.Skills.Count);

        VerifyCreation();
        _input.Verify(i => i.ReadOptionalString("Enter attack bonus", null),
            type == ArchetypeType.Magical ? Times.Never() : Times.Once());
        _input.Verify(i => i.ReadOptionalString("Enter magic bonus", null),
            type == ArchetypeType.Martial ? Times.Never() : Times.Once());
        VerifyMessage("No skills have been assigned", ConsoleColor.Yellow);
    }

    [TestMethod]
    public void CreateArchetype_ResourceRecoveryRankedFirst_DoesNotOverwriteStartingRecovery()
    {
        SetupCreation(ArchetypeType.Hybrid);
        SetupPriorities(6, 5, 4, 3, 2, 1);
        var created = CaptureCreation();

        _management.CreateArchetype();

        var archetype = created();
        Assert.IsNotNull(archetype);
        Assert.AreEqual(5, archetype.RecoveryRate);
        Assert.AreEqual(0.6M, archetype.RecoveryGrowth);
        Assert.AreEqual(0.5M, archetype.ResourceMultiplier);
        Assert.AreEqual(0.4M, archetype.SpeedMultiplier);
        Assert.AreEqual(0.3M, archetype.ResistanceMultiplier);
        Assert.AreEqual(0.2M, archetype.DefenseMultiplier);
        Assert.AreEqual(0.1M, archetype.AttackMultiplier);
        Assert.AreEqual(0.1M, archetype.MagicMultiplier);

        for (int count = 6; count >= 1; count--)
            _input.Verify(i => i.ReadMenuChoice(count, true), Times.Once);

        VerifyCreation();
    }

    [TestMethod]
    public void CreateArchetype_PrioritySelection_RemovesPreviouslySelectedCategory()
    {
        SetupCreation(ArchetypeType.Martial);
        CaptureCreation();
        var displayed = new List<string>();
        var choices = new List<string[]>();

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => displayed.Add(message));

        for (int count = 6; count >= 1; count--)
        {
            int remaining = count;
            _input.Setup(i => i.ReadMenuChoice(remaining, true)).Returns(() =>
            {
                choices.Add(displayed.Where(line => line.Length > 2 && char.IsDigit(line[0]) &&
                    line[1] == '.' && line[0] != '0').ToArray());
                displayed.Clear();
                return 1;
            });
        }

        _management.CreateArchetype();

        Assert.AreEqual(6, choices.Count);
        for (int i = 0; i < choices.Count; i++)
            Assert.AreEqual(6 - i, choices[i].Length);

        StringAssert.Contains(choices[0][0], "Damage growth");
        Assert.IsFalse(choices[1].Any(line => line.Contains("Damage growth")));
        Assert.IsFalse(choices[2].Any(line => line.Contains("Defense growth")));
        VerifyCreation();
    }

    [TestMethod]
    public void CreateArchetype_DuplicateNameIncludingCore_RepromptsAndTrimsName()
    {
        SetupCreation(ArchetypeType.Martial);
        _dao.Setup(d => d.GetAllArchetypes()).Returns(
        [
            new Archetype { Id = 1, Name = " Warrior ", IsCore = true },
            new Archetype { Id = 2, Name = "Mage" }
        ]);
        SetupText("Enter archetype name", " warrior ", "MAGE", " Custom ");
        SetupText("Enter archetype description", "  Test description  ");
        SetupText("Enter resource name", "  Focus  ");
        var created = CaptureCreation();

        _management.CreateArchetype();

        var archetype = created();
        Assert.IsNotNull(archetype);
        Assert.AreEqual("Custom", archetype.Name);
        Assert.AreEqual("Test description", archetype.Description);
        Assert.AreEqual("Focus", archetype.ResourceName);
        _dao.Verify(d => d.GetAllArchetypes(), Times.Exactly(3));
        VerifyMessage("already exists", ConsoleColor.Yellow, 2);
        VerifyCreation();
    }

    [TestMethod]
    [DataRow("Enter archetype name")]
    [DataRow("Enter archetype description")]
    [DataRow("Enter resource name")]
    public void CreateArchetype_WhitespaceText_Reprompts(string prompt)
    {
        SetupCreation(ArchetypeType.Martial);
        string valid = prompt switch
        {
            "Enter archetype name" => "Custom",
            "Enter archetype description" => "Test description",
            _ => "Focus"
        };
        SetupText(prompt, "   ", valid);
        CaptureCreation();

        _management.CreateArchetype();

        _input.Verify(i => i.ReadOptionalString(prompt, null), Times.Exactly(2));
        VerifyMessage("Enter nonempty text", ConsoleColor.Yellow);
        VerifyCreation();
    }

    [TestMethod]
    public void CreateArchetype_InvalidHealth_RepromptsUntilValidBoundary()
    {
        SetupCreation(ArchetypeType.Martial);
        const int maximum = (int)(((long)int.MaxValue - 10) * 2 / 3);
        SetupText("Enter health base", "abc", "1", ((long)maximum + 1).ToString(), maximum.ToString());
        var created = CaptureCreation();

        _management.CreateArchetype();

        Assert.AreEqual(maximum, created()!.HealthBase);
        VerifyMessage("Invalid input", ConsoleColor.Yellow, 3);
        VerifyCreation();
    }

    [TestMethod]
    [DataRow("Enter attack bonus")]
    [DataRow("Enter magic bonus")]
    [DataRow("Enter defense bonus")]
    [DataRow("Enter resistance bonus")]
    [DataRow("Enter speed")]
    public void CreateArchetype_InvalidCombatStat_RepromptsUntilValidBoundary(string prompt)
    {
        SetupCreation(ArchetypeType.Hybrid);
        SetupText(prompt, "abc", "-1", "1000", Number(1.234M), Number(999.99M));
        var created = CaptureCreation();

        _management.CreateArchetype();

        var archetype = created()!;
        decimal actual = prompt switch
        {
            "Enter attack bonus" => archetype.AttackBonus,
            "Enter magic bonus" => archetype.MagicBonus,
            "Enter defense bonus" => archetype.DefenseBonus,
            "Enter resistance bonus" => archetype.ResistanceBonus,
            _ => archetype.Speed
        };
        Assert.AreEqual(999.99M, actual);
        VerifyMessage("Invalid input", ConsoleColor.Yellow, 4);
        VerifyCreation();
    }

    [TestMethod]
    public void CreateArchetype_ZeroStatsAndResources_AcceptsValidZeroValuesAndWarns()
    {
        SetupCreation(ArchetypeType.Hybrid);
        SetupText("Enter health base", "2");
        foreach (string prompt in new[] { "Enter attack bonus", "Enter magic bonus", "Enter defense bonus",
                     "Enter resistance bonus", "Enter speed", "Enter max resource capacity", "Enter resource recovery" })
            SetupText(prompt, "0");
        var created = CaptureCreation();

        _management.CreateArchetype();

        var archetype = created()!;
        Assert.AreEqual(2, archetype.HealthBase);
        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(0M, archetype.MagicBonus);
        Assert.AreEqual(0M, archetype.DefenseBonus);
        Assert.AreEqual(0M, archetype.ResistanceBonus);
        Assert.AreEqual(0M, archetype.Speed);
        Assert.AreEqual(0, archetype.MaxResource);
        Assert.AreEqual(0, archetype.RecoveryRate);
        VerifyMessage("Maximum resource is zero", ConsoleColor.Yellow);
        VerifyCreation();
    }

    [TestMethod]
    [DataRow("Enter max resource capacity")]
    [DataRow("Enter resource recovery")]
    public void CreateArchetype_InvalidResourceValue_Reprompts(string prompt)
    {
        SetupCreation(ArchetypeType.Martial);
        SetupText(prompt, "-1", "not a number", "2147483648", "6");
        var created = CaptureCreation();

        _management.CreateArchetype();

        Assert.AreEqual(6, prompt == "Enter max resource capacity" ? created()!.MaxResource : created()!.RecoveryRate);
        VerifyMessage("Invalid input", ConsoleColor.Yellow, 3);
        VerifyCreation();
    }

    [TestMethod]
    public void CreateArchetype_RecoveryExceedsCapacity_DisplaysWarningsButAllowsConfirmation()
    {
        SetupCreation(ArchetypeType.Martial);
        SetupText("Enter max resource capacity", "3");
        SetupText("Enter resource recovery", "5");
        var created = CaptureCreation();

        _management.CreateArchetype();

        Assert.AreEqual(3, created()!.MaxResource);
        Assert.AreEqual(5, created()!.RecoveryRate);
        VerifyMessage("Starting resource recovery exceeds", ConsoleColor.Yellow);
        VerifyMessage("Level-up caps recovery", ConsoleColor.Yellow);
        VerifyCreation();
    }

    [TestMethod]
    public void CreateArchetype_TypeCancelled_DoesNotQueryOrWrite()
    {
        _input.Setup(i => i.GetOptionalEnumChoice<ArchetypeType>("Select archetype type to create"))
            .Returns((ArchetypeType?)null);

        _management.CreateArchetype();

        VerifyCreationCancelled();
        _dao.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow("Enter archetype name")]
    [DataRow("Enter archetype description")]
    [DataRow("Enter resource name")]
    [DataRow("Enter health base")]
    [DataRow("Enter attack bonus")]
    [DataRow("Enter magic bonus")]
    [DataRow("Enter defense bonus")]
    [DataRow("Enter resistance bonus")]
    [DataRow("Enter speed")]
    [DataRow("Enter max resource capacity")]
    [DataRow("Enter resource recovery")]
    public void CreateArchetype_FieldCancelled_DoesNotWrite(string prompt)
    {
        SetupCreation(ArchetypeType.Hybrid);
        SetupText(prompt, (string?)null);

        _management.CreateArchetype();

        VerifyCreationCancelled();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true), Times.Never);
    }

    [TestMethod]
    [DataRow(6)]
    [DataRow(3)]
    [DataRow(1)]
    public void CreateArchetype_PrioritySelectionCancelled_DoesNotWrite(int remaining)
    {
        SetupCreation(ArchetypeType.Martial);
        _input.Setup(i => i.ReadMenuChoice(remaining, true)).Returns(0);

        _management.CreateArchetype();

        VerifyCreationCancelled();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        for (int count = remaining - 1; count >= 1; count--)
            _input.Verify(i => i.ReadMenuChoice(count, true), Times.Never);
    }

    [TestMethod]
    public void CreateArchetype_ConfirmationDeclined_DoesNotWrite()
    {
        SetupCreation(ArchetypeType.Martial, confirm: false);

        _management.CreateArchetype();

        VerifyCreationCancelled();
        _input.Verify(i => i.ConfirmAction("creation of archetype [Custom]"), Times.Once);
        VerifyMessage("=== Proposed Archetype ===", ConsoleColor.Cyan);
    }

    [TestMethod]
    public void CreateArchetype_DaoRejectsCreation_DisplaysFailure()
    {
        SetupCreation(ArchetypeType.Martial);
        _dao.Setup(d => d.AddArchetype(It.IsAny<Archetype>()))
            .Throws(new InvalidOperationException("Rejected definition."));

        _management.CreateArchetype();

        _dao.Verify(d => d.AddArchetype(It.IsAny<Archetype>()), Times.Once);
        VerifyMessage("Archetype creation failed: Rejected definition.", ConsoleColor.Red);
        VerifyMessage("created successfully", ConsoleColor.Green, 0);
    }

    #endregion

    #region Editing

    [TestMethod]
    public void EditArchetype_EmptyCollection_DoesNotSelect()
    {
        _dao.Setup(d => d.GetAllNonCoreArchetypes()).Returns([]);

        _management.EditArchetype();

        VerifyMessage("No archetypes available to edit.", ConsoleColor.Yellow);
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditArchetype_SelectionCancelled_DoesNotWrite()
    {
        SetupSelection("edit", null);

        _management.EditArchetype();

        VerifyMessage("Archetype selection cancelled.");
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditArchetype_CoreDefinitionReturnedBySelector_RejectsEdit()
    {
        var archetype = CreateDefinition();
        archetype.IsCore = true;
        SetupSelection("edit", archetype);

        _management.EditArchetype();

        VerifyMessage("Core archetypes cannot be modified.", ConsoleColor.Yellow);
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditArchetype_SaveWithoutChanges_DoesNotUpdate()
    {
        var archetype = CreateDefinition();
        SetupSelection("edit", archetype);
        SetupEditChoices(12, 12, 0);

        _management.EditArchetype();

        VerifyMessage("No changes to save.");
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditArchetype_ConfirmedChanges_AreStagedUntilSaveAndPreserveSkills()
    {
        var archetype = CreateDefinition(ArchetypeType.Hybrid);
        var skills = archetype.Skills;
        var skill = new MartialSkill { Name = "Strike" };
        skills.Add(skill);
        SetupSelection("edit", archetype);
        SetupEditChoices(13, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 13);
        _dao.Setup(d => d.GetAllArchetypes()).Returns([archetype]);
        SetupText("Enter new name", "Renamed");
        SetupText("Enter new description", "Changed description");
        SetupText("Enter new resource name", "Resolve");
        SetupText("Enter new health base", "45");
        SetupText("Enter new speed", "7");
        SetupText("Enter new attack bonus", "9");
        SetupText("Enter new magic bonus", "8");
        SetupText("Enter new defense bonus", "6");
        SetupText("Enter new resistance bonus", "5");
        SetupText("Enter new max resource", "12");
        SetupText("Enter new resource recovery", "3");
        _input.Setup(i => i.ConfirmAction(SavePrompt(archetype))).Returns(() =>
        {
            AssertOriginal(archetype);
            Assert.AreSame(skills, archetype.Skills);
            return true;
        });
        _dao.Setup(d => d.UpdateArchetype(archetype));

        _management.EditArchetype();

        Assert.AreEqual("Renamed", archetype.Name);
        Assert.AreEqual("Changed description", archetype.Description);
        Assert.AreEqual("Resolve", archetype.ResourceName);
        Assert.AreEqual(45, archetype.HealthBase);
        Assert.AreEqual(7M, archetype.Speed);
        Assert.AreEqual(9M, archetype.AttackBonus);
        Assert.AreEqual(8M, archetype.MagicBonus);
        Assert.AreEqual(6M, archetype.DefenseBonus);
        Assert.AreEqual(5M, archetype.ResistanceBonus);
        Assert.AreEqual(12, archetype.MaxResource);
        Assert.AreEqual(3, archetype.RecoveryRate);
        Assert.AreEqual(12, archetype.CurrentResource);
        Assert.AreEqual(0.7M, archetype.RecoveryGrowth);
        Assert.AreEqual(ArchetypeType.Hybrid, archetype.ArchetypeType);
        Assert.AreSame(skills, archetype.Skills);
        Assert.AreSame(skill, archetype.Skills.Single());
        _dao.Verify(d => d.UpdateArchetype(archetype), Times.Once);
        VerifyMessage("updated successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void EditArchetype_NameMatchesOwnNameIgnoringCase_AllowsRename()
    {
        var archetype = CreateDefinition();
        SetupSelection("edit", archetype);
        SetupEditChoices(12, 1, 12);
        SetupText("Enter new name", " ORIGINAL ");
        _dao.Setup(d => d.GetAllArchetypes()).Returns([archetype]);
        ConfirmSave(archetype);
        _dao.Setup(d => d.UpdateArchetype(archetype));

        _management.EditArchetype();

        Assert.AreEqual("ORIGINAL", archetype.Name);
        _dao.Verify(d => d.UpdateArchetype(archetype), Times.Once);
    }

    [TestMethod]
    public void EditArchetype_DuplicateName_RejectsOtherDefinitionAndAcceptsUniqueName()
    {
        var archetype = CreateDefinition();
        SetupSelection("edit", archetype);
        SetupEditChoices(12, 1, 12);
        SetupText("Enter new name", " core ", "Unique");
        _dao.Setup(d => d.GetAllArchetypes()).Returns(
            [archetype, new Archetype { Id = 99, Name = "Core", IsCore = true }]);
        ConfirmSave(archetype);
        _dao.Setup(d => d.UpdateArchetype(archetype));

        _management.EditArchetype();

        Assert.AreEqual("Unique", archetype.Name);
        VerifyMessage("already exists", ConsoleColor.Yellow);
        _dao.Verify(d => d.UpdateArchetype(archetype), Times.Once);
    }

    [TestMethod]
    public void EditArchetype_FieldCancelled_RetainsEarlierStagedChanges()
    {
        var archetype = CreateDefinition();
        SetupSelection("edit", archetype);
        SetupEditChoices(12, 3, 4, 12);
        SetupText("Enter new resource name", "Resolve");
        SetupText("Enter new health base", (string?)null);
        ConfirmSave(archetype);
        _dao.Setup(d => d.UpdateArchetype(archetype));

        _management.EditArchetype();

        Assert.AreEqual("Resolve", archetype.ResourceName);
        Assert.AreEqual(30, archetype.HealthBase);
        VerifyMessage("Field edit cancelled. Previous value retained.");
        _dao.Verify(d => d.UpdateArchetype(archetype), Times.Once);
    }

    [TestMethod]
    public void EditArchetype_DiscardConfirmed_RetainsAllOriginalValues()
    {
        var archetype = CreateDefinition();
        SetupSelection("edit", archetype);
        SetupEditChoices(12, 3, 9, 0);
        SetupText("Enter new resource name", "Resolve");
        SetupText("Enter new max resource", "4");
        _input.Setup(i => i.ConfirmAction("discarding unsaved changes to [Original]")).Returns(true);

        _management.EditArchetype();

        AssertOriginal(archetype);
        VerifyNoWrites();
    }

    [TestMethod]
    public void EditArchetype_DiscardDeclined_ContinuesEditingAndCanSave()
    {
        var archetype = CreateDefinition();
        SetupSelection("edit", archetype);
        SetupEditChoices(12, 3, 0, 12);
        SetupText("Enter new resource name", "Resolve");
        _input.Setup(i => i.ConfirmAction("discarding unsaved changes to [Original]")).Returns(false);
        ConfirmSave(archetype);
        _dao.Setup(d => d.UpdateArchetype(archetype));

        _management.EditArchetype();

        Assert.AreEqual("Resolve", archetype.ResourceName);
        _dao.Verify(d => d.UpdateArchetype(archetype), Times.Once);
    }

    [TestMethod]
    public void EditArchetype_SaveDeclinedThenDiscarded_DoesNotUpdate()
    {
        var archetype = CreateDefinition();
        SetupSelection("edit", archetype);
        SetupEditChoices(12, 3, 12, 0);
        SetupText("Enter new resource name", "Resolve");
        ConfirmSave(archetype, false);
        _input.Setup(i => i.ConfirmAction("discarding unsaved changes to [Original]")).Returns(true);

        _management.EditArchetype();

        AssertOriginal(archetype);
        VerifyNoWrites();
    }

    [TestMethod]
    [DataRow(ArchetypeType.Martial, 11, 12)]
    [DataRow(ArchetypeType.Magical, 11, 12)]
    [DataRow(ArchetypeType.Hybrid, 12, 13)]
    public void EditArchetype_RerankPriorities_PreservesStartingRecovery(ArchetypeType type, int priorityChoice, int saveChoice)
    {
        var archetype = CreateDefinition(type);
        SetupSelection("edit", archetype);
        SetupEditChoices(saveChoice, priorityChoice, saveChoice);
        SetupPriorities(6, 5, 4, 3, 2, 1);
        ConfirmSave(archetype);
        _dao.Setup(d => d.UpdateArchetype(archetype));

        _management.EditArchetype();

        Assert.AreEqual(5, archetype.RecoveryRate);
        Assert.AreEqual(0.6M, archetype.RecoveryGrowth);
        Assert.AreEqual(0.5M, archetype.ResourceMultiplier);
        Assert.AreEqual(type == ArchetypeType.Magical ? 0M : 0.1M, archetype.AttackMultiplier);
        Assert.AreEqual(type == ArchetypeType.Martial ? 0M : 0.1M, archetype.MagicMultiplier);
        _dao.Verify(d => d.UpdateArchetype(archetype), Times.Once);
    }

    [TestMethod]
    public void EditArchetype_PartialRerankCancelled_PreservesAllGrowthMultipliers()
    {
        var archetype = CreateDefinition(ArchetypeType.Hybrid);
        SetupSelection("edit", archetype);
        SetupEditChoices(13, 12, 3, 13);
        _input.Setup(i => i.ReadMenuChoice(6, true)).Returns(6);
        _input.Setup(i => i.ReadMenuChoice(5, true)).Returns(0);
        SetupText("Enter new resource name", "Resolve");
        ConfirmSave(archetype);
        _dao.Setup(d => d.UpdateArchetype(archetype));

        _management.EditArchetype();

        Assert.AreEqual("Resolve", archetype.ResourceName);
        Assert.AreEqual(0.8M, archetype.AttackMultiplier);
        Assert.AreEqual(0.9M, archetype.MagicMultiplier);
        Assert.AreEqual(0.4M, archetype.DefenseMultiplier);
        Assert.AreEqual(0.3M, archetype.ResistanceMultiplier);
        Assert.AreEqual(0.2M, archetype.SpeedMultiplier);
        Assert.AreEqual(0.6M, archetype.ResourceMultiplier);
        Assert.AreEqual(0.7M, archetype.RecoveryGrowth);
        Assert.AreEqual(5, archetype.RecoveryRate);
        VerifyMessage("Field edit cancelled.");
        _dao.Verify(d => d.UpdateArchetype(archetype), Times.Once);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EditArchetype_UpdateFailure_RestoresOriginalDefinitionAndCurrentResource(bool unexpected)
    {
        var archetype = CreateDefinition();
        SetupSelection("edit", archetype);
        SetupEditChoices(12, 3, 9, 12);
        SetupText("Enter new resource name", "Resolve");
        SetupText("Enter new max resource", "4");
        ConfirmSave(archetype);
        var failure = unexpected ? (Exception)new NotSupportedException("Unexpected failure.") :
            new InvalidOperationException("Rejected update.");
        _dao.Setup(d => d.UpdateArchetype(archetype)).Callback(() =>
        {
            Assert.AreEqual("Resolve", archetype.ResourceName);
            Assert.AreEqual(4, archetype.MaxResource);
            Assert.AreEqual(4, archetype.CurrentResource);
        }).Throws(failure);

        if (unexpected)
            Assert.AreSame(failure, Assert.ThrowsException<NotSupportedException>(() => _management.EditArchetype()));
        else
        {
            _management.EditArchetype();
            VerifyMessage("Archetype update failed: Rejected update.", ConsoleColor.Red);
        }

        AssertOriginal(archetype);
        _dao.Verify(d => d.UpdateArchetype(archetype), Times.Once);
        VerifyMessage("updated successfully", ConsoleColor.Green, 0);
    }

    #endregion

    #region Deletion

    [TestMethod]
    public void DeleteArchetype_EmptyCollection_DoesNotSelect()
    {
        _dao.Setup(d => d.GetAllNonCoreArchetypes()).Returns([]);

        _management.DeleteArchetype();

        VerifyMessage("No archetypes available to delete.", ConsoleColor.Yellow);
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void DeleteArchetype_SelectionCancelled_DoesNotDelete()
    {
        SetupSelection("delete", null);

        _management.DeleteArchetype();

        VerifyMessage("Archetype selection cancelled.");
        VerifyNoWrites();
    }

    [TestMethod]
    public void DeleteArchetype_CoreDefinitionReturnedBySelector_DoesNotDelete()
    {
        var archetype = CreateDefinition();
        archetype.IsCore = true;
        SetupSelection("delete", archetype);

        _management.DeleteArchetype();

        VerifyMessage("Core archetypes cannot be modified.", ConsoleColor.Yellow);
        VerifyNoWrites();
    }

    [TestMethod]
    public void DeleteArchetype_ConfirmationDeclined_PreservesDefinitionAndSkills()
    {
        var archetype = CreateDefinition();
        archetype.Skills.Add(new MartialSkill { Name = "Strike" });
        SetupSelection("delete", archetype);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(archetype))).Returns(false);

        _management.DeleteArchetype();

        Assert.AreEqual(1, archetype.Skills.Count);
        VerifyMessage("Archetype deletion cancelled.");
        VerifyNoWrites();
    }

    [TestMethod]
    public void DeleteArchetype_Confirmed_DelegatesRelationshipHandlingToDao()
    {
        var archetype = CreateDefinition();
        var skill = new MartialSkill { Name = "Strike" };
        archetype.Skills.Add(skill);
        SetupSelection("delete", archetype);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(archetype))).Returns(true);
        _dao.Setup(d => d.DeleteArchetype(archetype)).Callback(() =>
        {
            Assert.AreSame(skill, archetype.Skills.Single());
        });

        _management.DeleteArchetype();

        _dao.Verify(d => d.DeleteArchetype(archetype), Times.Once);
        VerifyMessage("assigned skill(s) will become unassigned", ConsoleColor.Yellow);
        VerifyMessage("deleted successfully", ConsoleColor.Green);
    }

    [TestMethod]
    public void DeleteArchetype_DaoRejectsAssignedDefinition_DisplaysFailure()
    {
        var archetype = CreateDefinition();
        SetupSelection("delete", archetype);
        _input.Setup(i => i.ConfirmAction(DeletePrompt(archetype))).Returns(true);
        _dao.Setup(d => d.DeleteArchetype(archetype))
            .Throws(new InvalidOperationException("An archetype assigned to a player cannot be deleted."));

        _management.DeleteArchetype();

        _dao.Verify(d => d.DeleteArchetype(archetype), Times.Once);
        VerifyMessage("Archetype deletion failed: An archetype assigned to a player cannot be deleted.", ConsoleColor.Red);
        VerifyMessage("deleted successfully", ConsoleColor.Green, 0);
    }

    #endregion

    #region Helpers

    private void SetupCreation(ArchetypeType type, bool confirm = true)
    {
        _input.Setup(i => i.GetOptionalEnumChoice<ArchetypeType>("Select archetype type to create")).Returns(type);
        _dao.Setup(d => d.GetAllArchetypes()).Returns([]);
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

    private void SetupSelection(string action, Archetype? selected)
    {
        var archetypes = new List<Archetype> { selected ?? CreateDefinition() };
        _dao.Setup(d => d.GetAllNonCoreArchetypes()).Returns(archetypes);
        _input.Setup(i => i.Selector(archetypes, It.IsAny<Func<Archetype, string>>(),
            $"Select an archetype to {action}", It.IsAny<Func<Archetype, ConsoleColor>?>())).Returns(selected);
    }

    private Func<Archetype?> CaptureCreation()
    {
        Archetype? created = null;
        _dao.Setup(d => d.AddArchetype(It.IsAny<Archetype>())).Callback<Archetype>(value => created = value);
        return () => created;
    }

    private void ConfirmSave(Archetype archetype, bool confirm = true) =>
        _input.Setup(i => i.ConfirmAction(SavePrompt(archetype))).Returns(confirm);

    private static string SavePrompt(Archetype archetype) => $"saving changes to archetype [{archetype.Name}] (ID: {archetype.Id})";
    private static string DeletePrompt(Archetype archetype) => $"deletion of archetype [{archetype.Name}] (ID: {archetype.Id})";
    private static string Number(decimal value) => value.ToString(CultureInfo.CurrentCulture);

    private void VerifyCreation()
    {
        _dao.Verify(d => d.AddArchetype(It.IsAny<Archetype>()), Times.Once);
        _input.Verify(i => i.ConfirmAction("creation of archetype [Custom]"), Times.Once);
        VerifyMessage("created successfully", ConsoleColor.Green);
    }

    private void VerifyCreationCancelled()
    {
        VerifyMessage("Archetype creation cancelled. No archetype was created.");
        VerifyNoWrites();
    }

    private void VerifyNoWrites()
    {
        _dao.Verify(d => d.AddArchetype(It.IsAny<Archetype>()), Times.Never);
        _dao.Verify(d => d.UpdateArchetype(It.IsAny<Archetype>()), Times.Never);
        _dao.Verify(d => d.DeleteArchetype(It.IsAny<Archetype>()), Times.Never);
    }

    private void VerifyMessage(string message, ConsoleColor color = ConsoleColor.White, int count = 1) =>
        _output.Verify(o => o.WriteLine(It.Is<string>(text => text.Contains(message)), color), Times.Exactly(count));

    private static Archetype CreateDefinition(ArchetypeType type = ArchetypeType.Martial)
    {
        var archetype = new Archetype(24, 5)
        {
            Id = 10, Name = "Original", Description = "Original description", ResourceName = "Focus",
            ArchetypeType = type, HealthBase = 30, AttackBonus = type == ArchetypeType.Magical ? 0M : 8M,
            MagicBonus = type == ArchetypeType.Martial ? 0M : 6M, DefenseBonus = 4M, ResistanceBonus = 3M, Speed = 2M,
            AttackMultiplier = type == ArchetypeType.Magical ? 0M : 0.8M,
            MagicMultiplier = type == ArchetypeType.Martial ? 0M : 0.9M,
            DefenseMultiplier = 0.4M, ResistanceMultiplier = 0.3M, SpeedMultiplier = 0.2M,
            ResourceMultiplier = 0.6M, RecoveryGrowth = 0.7M
        };
        archetype.UseResource(7);
        return archetype;
    }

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
        Assert.AreEqual(17, archetype.CurrentResource);
        Assert.AreEqual(5, archetype.RecoveryRate);
        Assert.AreEqual(0.7M, archetype.RecoveryGrowth);
    }

    #endregion

    [TestMethod]
    public void DeleteArchetype_WithAssignedCoreSkill_DoesNotDelete()
    {
        // Arrange
        var archetype = CreateDefinition();

        var skill = new MartialSkill
        {
            Name = "Core Strike",
            IsCore = true
        };

        archetype.Skills.Add(skill);

        SetupSelection("delete", archetype);

        // Act
        _management.DeleteArchetype();

        // Assert
        VerifyMessage(
            "Archetypes with assigned core skills cannot be deleted.",
            ConsoleColor.Yellow);

        Assert.AreEqual(1, archetype.Skills.Count);
        Assert.AreSame(skill, archetype.Skills.Single());
        Assert.IsTrue(skill.IsCore);

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

        VerifyNoWrites();
    }
}