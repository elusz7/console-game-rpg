using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Enums;
using ConsoleGameEntities.Models.Skills;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Menus;

[TestClass]
public class SkillMenuTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<ISkillDao> _skillDao = null!;
    private Mock<IMonsterDao> _monsterDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;

    private SkillManagement _management = null!;
    private SkillMenu _menu = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _skillDao = new Mock<ISkillDao>(MockBehavior.Strict);
        _monsterDao = new Mock<IMonsterDao>(MockBehavior.Strict);
        _archetypeDao = new Mock<IArchetypeDao>(MockBehavior.Strict);

        _management = new SkillManagement(_input.Object, _output.Object, _skillDao.Object, _monsterDao.Object, _archetypeDao.Object);

        _menu = new SkillMenu(_input.Object, _output.Object, _management, _skillDao.Object);
    }

    #region Constructor Tests

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new SkillMenu(null!, _output.Object, _management, _skillDao.Object));

        Assert.AreEqual("inputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new SkillMenu(_input.Object, null!, _management, _skillDao.Object));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullSkillManagement_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new SkillMenu(_input.Object, _output.Object, null!, _skillDao.Object));

        Assert.AreEqual("skillManagement", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullSkillDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new SkillMenu(_input.Object, _output.Object, _management, null!));

        Assert.AreEqual("skillDao", exception.ParamName);
    }

    #endregion

    #region Menu Navigation Tests

    [TestMethod]
    public void SkillMainMenu_Back_ReturnsImmediately()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyChoices(1);
        VerifyMenuHeading(1);

        _output.Verify(o => o.Clear(), Times.Exactly(2));

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_DisplaysAvailableOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("1. Browse Skills");
        VerifyMessage("2. Search by Name");
        VerifyMessage("3. Browse Unassigned Skills");
        VerifyMessage("4. Create Skill");
        VerifyMessage("5. Edit Skill");
        VerifyMessage("6. Assign Skill");
        VerifyMessage("7. Unassign Skill");
        VerifyMessage("8. Delete Skill");
        VerifyMessage("0. Back");

        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_DoesNotDisplayRemovedFilteringOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.SkillMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("by Level", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<ConsoleColor>()), Times.Never);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("by Archetype", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<ConsoleColor>()), Times.Never);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("by Monster", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<ConsoleColor>()), Times.Never);

        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Browsing Tests

    [TestMethod]
    public void SkillMainMenu_BrowseEmptyCollection_DisplaysMessage()
    {
        // Arrange
        SetupChoices(1, 0);

        _skillDao.Setup(d => d.GetAllSkills()).Returns([]);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== All Skills ===");

        _output.Verify(o => o.WriteLine("No skills found.", ConsoleColor.Yellow), Times.Once);

        _skillDao.Verify(d => d.GetAllSkills(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseExistingSkills_DisplaysCollection()
    {
        // Arrange
        var skills = CreateSkills();

        SetupChoices(1, 0);
        SetupViewer(skills);

        _skillDao.Setup(d => d.GetAllSkills()).Returns(skills);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== All Skills ===");
        VerifyMessage($"Skills found: {skills.Count}");

        _skillDao.Verify(d => d.GetAllSkills(), Times.Once);

        VerifyViewer(skills);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseExistingSkills_UsesExpectedFormatting()
    {
        // Arrange
        var skills = CreateSkills();

        SetupChoices(1, 0);

        _skillDao.Setup(d => d.GetAllSkills()).Returns(skills);

        Func<Skill, string>? displayFormatter = null;
        Func<Skill, ConsoleColor>? colorFormatter = null;

        _input.Setup(i => i.Viewer(
                skills,
                It.IsAny<Func<Skill, string>>(),
                "",
                It.IsAny<Func<Skill, ConsoleColor>?>()))
            .Callback<List<Skill>, Func<Skill, string>, string, Func<Skill, ConsoleColor>?>(
                (_, formatter, _, color) =>
                {
                    displayFormatter = formatter;
                    colorFormatter = color;
                })
            .Returns((Skill?)null);

        // Act
        _menu.SkillMainMenu();

        // Assert
        Assert.IsNotNull(displayFormatter);
        Assert.IsNotNull(colorFormatter);

        Assert.AreEqual(
            (Func<Skill, string>)ColorfulToStringHelper.SkillToString,
            displayFormatter);

        Assert.AreEqual(
            (Func<Skill, ConsoleColor>)ColorfulToStringHelper.GetSkillColor,
            colorFormatter);

        _skillDao.Verify(d => d.GetAllSkills(), Times.Once);

        VerifyViewer(skills);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseMultipleTimes_RetrievesCurrentCollection()
    {
        // Arrange
        var firstCollection = new List<Skill>
        {
            new MartialSkill { Id = 1, Name = "Strike" }
        };

        var secondCollection = new List<Skill>
        {
            new MartialSkill { Id = 1, Name = "Strike" },
            new MagicSkill { Id = 2, Name = "Fireball" }
        };

        SetupChoices(1, 1, 0);

        SetupViewer(firstCollection);
        SetupViewer(secondCollection);

        _skillDao.SetupSequence(d => d.GetAllSkills())
            .Returns(firstCollection)
            .Returns(secondCollection)
            .Throws(new InvalidOperationException("Unexpected additional DAO query."));

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("Skills found: 1");
        VerifyMessage("Skills found: 2");

        _skillDao.Verify(d => d.GetAllSkills(), Times.Exactly(2));

        VerifyViewer(firstCollection);
        VerifyViewer(secondCollection);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Unassigned Skill Tests

    [TestMethod]
    public void SkillMainMenu_BrowseUnassignedSkills_EmptyCollection_DisplaysMessage()
    {
        // Arrange
        SetupChoices(3, 0);

        _skillDao.Setup(d => d.GetUnassignedSkills()).Returns([]);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== Unassigned Skills ===");

        _output.Verify(o => o.WriteLine("No skills found.", ConsoleColor.Yellow), Times.Once);

        _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Once);
        _skillDao.Verify(d => d.GetAllSkills(), Times.Never);

        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseUnassignedSkills_ExistingSkills_DisplaysCollection()
    {
        // Arrange
        var skills = new List<Skill>
        {
            new MartialSkill { Id = 1, Name = "Unassigned Strike" },
            new MagicSkill { Id = 2, Name = "Unassigned Fireball" }
        };

        SetupChoices(3, 0);
        SetupViewer(skills);

        _skillDao.Setup(d => d.GetUnassignedSkills()).Returns(skills);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== Unassigned Skills ===");
        VerifyMessage("Skills found: 2");

        _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Once);
        _skillDao.Verify(d => d.GetAllSkills(), Times.Never);

        VerifyViewer(skills);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseUnassignedSkills_UsesExpectedFormatting()
    {
        // Arrange
        var skills = CreateSkills();

        SetupChoices(3, 0);

        _skillDao.Setup(d => d.GetUnassignedSkills()).Returns(skills);

        _input.Setup(i => i.Viewer(
                skills,
                It.IsAny<Func<Skill, string>>(),
                "",
                It.IsAny<Func<Skill, ConsoleColor>?>()))
            .Returns((Skill?)null);

        // Act
        _menu.SkillMainMenu();

        // Assert
        _input.Verify(i => i.Viewer(
            skills,
            It.Is<Func<Skill, string>>(formatter =>
                formatter == (Func<Skill, string>)ColorfulToStringHelper.SkillToString),
            "",
            It.Is<Func<Skill, ConsoleColor>>(formatter =>
                formatter == (Func<Skill, ConsoleColor>)ColorfulToStringHelper.GetSkillColor)),
            Times.Once);

        _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Once);

        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseUnassignedSkillsMultipleTimes_RetrievesCurrentCollection()
    {
        // Arrange
        var firstCollection = new List<Skill>
        {
            new MartialSkill { Id = 1, Name = "Strike" }
        };

        var secondCollection = new List<Skill>
        {
            new MagicSkill { Id = 2, Name = "Fireball" },
            new SupportSkill { Id = 3, Name = "Fortify" }
        };

        SetupChoices(3, 3, 0);

        SetupViewer(firstCollection);
        SetupViewer(secondCollection);

        _skillDao.SetupSequence(d => d.GetUnassignedSkills())
            .Returns(firstCollection)
            .Returns(secondCollection)
            .Throws(new InvalidOperationException("Unexpected additional DAO query."));

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== Unassigned Skills ===", 2);
        VerifyMessage("Skills found: 1");
        VerifyMessage("Skills found: 2");

        _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Exactly(2));

        VerifyViewer(firstCollection);
        VerifyViewer(secondCollection);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseUnassignedSkillsThenEmpty_DisplaysUpdatedResults()
    {
        // Arrange
        var skills = CreateSkills();

        SetupChoices(3, 3, 0);
        SetupViewer(skills);

        _skillDao.SetupSequence(d => d.GetUnassignedSkills())
            .Returns(skills)
            .Returns([])
            .Throws(new InvalidOperationException("Unexpected additional DAO query."));

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== Unassigned Skills ===", 2);
        VerifyMessage($"Skills found: {skills.Count}");

        _output.Verify(o => o.WriteLine("No skills found.", ConsoleColor.Yellow), Times.Once);

        _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Exactly(2));

        VerifyViewer(skills);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Search Tests

    [TestMethod]
    public void SkillMainMenu_SearchMatchingName_DisplaysResults()
    {
        // Arrange
        var skills = new List<Skill>
        {
            new MartialSkill { Id = 1, Name = "Quick Strike" },
            new MartialSkill { Id = 2, Name = "Heavy Strike" }
        };

        SetupChoices(2, 0);
        SetupSearch("Strike");
        SetupViewer(skills);

        _skillDao.Setup(d => d.GetSkillsByName("Strike")).Returns(skills);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== Skills Matching [Strike] ===");
        VerifyMessage("Skills found: 2");

        _skillDao.Verify(d => d.GetSkillsByName("Strike"), Times.Once);

        VerifySearch();
        VerifyViewer(skills);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_SearchNoMatches_DisplaysMessage()
    {
        // Arrange
        SetupChoices(2, 0);
        SetupSearch("Missing");

        _skillDao.Setup(d => d.GetSkillsByName("Missing")).Returns([]);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== Skills Matching [Missing] ===");

        _output.Verify(o => o.WriteLine("No skills found.", ConsoleColor.Yellow), Times.Once);

        _skillDao.Verify(d => d.GetSkillsByName("Missing"), Times.Once);

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_SearchCancelled_DoesNotQueryDao()
    {
        // Arrange
        SetupChoices(2, 0);
        SetupSearch(null);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("Skill search cancelled.");

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_SearchMultipleTimes_UsesCurrentSearchCriteria()
    {
        // Arrange
        var martialSkills = new List<Skill>
        {
            new MartialSkill { Id = 1, Name = "Quick Strike" }
        };

        var magicSkills = new List<Skill>
        {
            new MagicSkill { Id = 2, Name = "Fireball" }
        };

        SetupChoices(2, 2, 0);

        _input.SetupSequence(i => i.ReadOptionalString("Enter skill name to find", null))
            .Returns("Strike")
            .Returns("Fireball")
            .Throws(new InvalidOperationException("Unexpected additional search input."));

        _skillDao.Setup(d => d.GetSkillsByName("Strike")).Returns(martialSkills);
        _skillDao.Setup(d => d.GetSkillsByName("Fireball")).Returns(magicSkills);

        SetupViewer(martialSkills);
        SetupViewer(magicSkills);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== Skills Matching [Strike] ===");
        VerifyMessage("=== Skills Matching [Fireball] ===");
        VerifyMessage("Skills found: 1", 2);

        _skillDao.Verify(d => d.GetSkillsByName("Strike"), Times.Once);
        _skillDao.Verify(d => d.GetSkillsByName("Fireball"), Times.Once);

        VerifySearch(2);
        VerifyViewer(martialSkills);
        VerifyViewer(magicSkills);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_SearchCancelledThenBrowse_DisplaysCollection()
    {
        // Arrange
        var skills = CreateSkills();

        SetupChoices(2, 1, 0);
        SetupSearch(null);
        SetupViewer(skills);

        _skillDao.Setup(d => d.GetAllSkills()).Returns(skills);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("Skill search cancelled.");
        VerifyMessage("=== All Skills ===");
        VerifyMessage($"Skills found: {skills.Count}");

        _skillDao.Verify(d => d.GetAllSkills(), Times.Once);

        VerifySearch();
        VerifyViewer(skills);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Combined Navigation Tests

    [TestMethod]
    public void SkillMainMenu_BrowseThenSearch_DisplaysCorrectCollections()
    {
        // Arrange
        var allSkills = CreateSkills();

        var matchingSkills = new List<Skill>
        {
            allSkills[0]
        };

        SetupChoices(1, 2, 0);
        SetupSearch("Strike");

        _skillDao.Setup(d => d.GetAllSkills()).Returns(allSkills);
        _skillDao.Setup(d => d.GetSkillsByName("Strike")).Returns(matchingSkills);

        SetupViewer(allSkills);
        SetupViewer(matchingSkills);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== All Skills ===");
        VerifyMessage("=== Skills Matching [Strike] ===");
        VerifyMessage($"Skills found: {allSkills.Count}");
        VerifyMessage("Skills found: 1");

        _skillDao.Verify(d => d.GetAllSkills(), Times.Once);
        _skillDao.Verify(d => d.GetSkillsByName("Strike"), Times.Once);

        VerifySearch();
        VerifyViewer(allSkills);
        VerifyViewer(matchingSkills);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseThenBrowseUnassigned_DisplaysCorrectCollections()
    {
        // Arrange
        var allSkills = CreateSkills();

        var unassignedSkills = new List<Skill>
        {
            allSkills[1]
        };

        SetupChoices(1, 3, 0);

        _skillDao.Setup(d => d.GetAllSkills()).Returns(allSkills);
        _skillDao.Setup(d => d.GetUnassignedSkills()).Returns(unassignedSkills);

        SetupViewer(allSkills);
        SetupViewer(unassignedSkills);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== All Skills ===");
        VerifyMessage("=== Unassigned Skills ===");
        VerifyMessage($"Skills found: {allSkills.Count}");
        VerifyMessage("Skills found: 1");

        _skillDao.Verify(d => d.GetAllSkills(), Times.Once);
        _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Once);

        VerifyViewer(allSkills);
        VerifyViewer(unassignedSkills);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_SearchCancelledThenBrowseUnassigned_DisplaysCollection()
    {
        // Arrange
        var skills = CreateSkills();

        SetupChoices(2, 3, 0);
        SetupSearch(null);
        SetupViewer(skills);

        _skillDao.Setup(d => d.GetUnassignedSkills()).Returns(skills);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("Skill search cancelled.");
        VerifyMessage("=== Unassigned Skills ===");
        VerifyMessage($"Skills found: {skills.Count}");

        _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Once);

        VerifySearch();
        VerifyViewer(skills);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseSearchAndBrowseUnassigned_ExecutesAllActions()
    {
        // Arrange
        var allSkills = CreateSkills();
        var matchingSkills = new List<Skill> { allSkills[0] };
        var unassignedSkills = new List<Skill> { allSkills[1] };

        SetupChoices(1, 2, 3, 0);
        SetupSearch("Strike");

        _skillDao.Setup(d => d.GetAllSkills()).Returns(allSkills);
        _skillDao.Setup(d => d.GetSkillsByName("Strike")).Returns(matchingSkills);
        _skillDao.Setup(d => d.GetUnassignedSkills()).Returns(unassignedSkills);

        SetupViewer(allSkills);
        SetupViewer(matchingSkills);
        SetupViewer(unassignedSkills);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("=== All Skills ===");
        VerifyMessage("=== Skills Matching [Strike] ===");
        VerifyMessage("=== Unassigned Skills ===");

        VerifyMessage($"Skills found: {allSkills.Count}");
        VerifyMessage("Skills found: 1", 2);

        _skillDao.Verify(d => d.GetAllSkills(), Times.Once);
        _skillDao.Verify(d => d.GetSkillsByName("Strike"), Times.Once);
        _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Once);

        VerifySearch();
        VerifyViewer(allSkills);
        VerifyViewer(matchingSkills);
        VerifyViewer(unassignedSkills);
        VerifyChoices(4);
        VerifyMenuHeading(4);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Output Buffering Tests

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void SkillMainMenu_DisplayResults_DoesNotClearResultsBeforeNextMenu(int choice)
    {
        // Arrange
        var skills = CreateSkills();
        var operations = new List<string>();
        var choices = new Queue<int>([choice, 0]);

        switch (choice)
        {
            case 1:
                _skillDao.Setup(d => d.GetAllSkills()).Returns(skills);
                break;

            case 2:
                _skillDao.Setup(d => d.GetSkillsByName("Strike")).Returns(skills);

                _input.Setup(i => i.ReadOptionalString("Enter skill name to find", null))
                    .Returns(() =>
                    {
                        operations.Add("Search");
                        return "Strike";
                    });
                break;

            case 3:
                _skillDao.Setup(d => d.GetUnassignedSkills()).Returns(skills);
                break;
        }

        _output.Setup(o => o.Clear())
            .Callback(() => operations.Add("Clear"));

        _input.Setup(i => i.ReadMenuChoice(8, true))
            .Returns(() =>
            {
                operations.Add("ReadMenuChoice");

                if (choices.Count == 0)
                    throw new InvalidOperationException("Unexpected additional menu input.");

                return choices.Dequeue();
            });

        _input.Setup(i => i.Viewer(
                skills,
                It.IsAny<Func<Skill, string>>(),
                "",
                It.IsAny<Func<Skill, ConsoleColor>?>()))
            .Callback(() => operations.Add("Viewer"))
            .Returns((Skill?)null);

        // Act
        _menu.SkillMainMenu();

        // Assert
        var expectedOperations = new List<string>
        {
            "Clear",
            "ReadMenuChoice"
        };

        if (choice == 2)
            expectedOperations.Add("Search");

        expectedOperations.AddRange(
        [
            "Viewer",
            "ReadMenuChoice",
            "Clear"
        ]);

        CollectionAssert.AreEqual(
            expectedOperations.ToArray(),
            operations.ToArray(),
            "Skill results should not be cleared before the next menu selection.");

        switch (choice)
        {
            case 1:
                _skillDao.Verify(d => d.GetAllSkills(), Times.Once);
                break;

            case 2:
                _skillDao.Verify(d => d.GetSkillsByName("Strike"), Times.Once);
                VerifySearch();
                break;

            case 3:
                _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Once);
                break;
        }

        VerifyViewer(skills);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Exception Handling Tests

    [TestMethod]
    public void SkillMainMenu_BrowseDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(1);

        var expectedException = new InvalidOperationException("Database unavailable.");

        _skillDao.Setup(d => d.GetAllSkills()).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.SkillMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _skillDao.Verify(d => d.GetAllSkills(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_SearchDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(2);
        SetupSearch("Strike");

        var expectedException = new InvalidOperationException("Database unavailable.");

        _skillDao.Setup(d => d.GetSkillsByName("Strike")).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.SkillMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _skillDao.Verify(d => d.GetSkillsByName("Strike"), Times.Once);

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_BrowseUnassignedDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(3);

        var expectedException = new InvalidOperationException("Unassigned skill query failed.");

        _skillDao.Setup(d => d.GetUnassignedSkills()).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.SkillMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _skillDao.Verify(d => d.GetUnassignedSkills(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Helpers

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(8, true));

        foreach (int choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new InvalidOperationException("Unexpected additional menu input."));
    }

    private void VerifyChoices(int count)
    {
        _input.Verify(i => i.ReadMenuChoice(8, true), Times.Exactly(count));
    }

    private void SetupSearch(string? name)
    {
        _input.Setup(i => i.ReadOptionalString("Enter skill name to find", null))
            .Returns(name);
    }

    private void VerifySearch(int count = 1)
    {
        _input.Verify(i => i.ReadOptionalString("Enter skill name to find", null), Times.Exactly(count));
    }

    private void SetupViewer(List<Skill> skills)
    {
        _input.Setup(i => i.Viewer(
                skills,
                It.IsAny<Func<Skill, string>>(),
                "",
                It.IsAny<Func<Skill, ConsoleColor>?>()))
            .Returns((Skill?)null);
    }

    private void VerifyViewer(List<Skill> skills)
    {
        _input.Verify(i => i.Viewer(
                skills,
                It.IsAny<Func<Skill, string>>(),
                "",
                It.IsAny<Func<Skill, ConsoleColor>?>()), Times.Once);
    }

    private void VerifyViewerNotCalled()
    {
        _input.Verify(i => i.Viewer(
                It.IsAny<List<Skill>>(),
                It.IsAny<Func<Skill, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Skill, ConsoleColor>?>()), Times.Never);
    }

    private void VerifyMenuHeading(int count)
    {
        _output.Verify(o => o.WriteLine(
            "\n=== Skill Management ===",
            ConsoleColor.Cyan), Times.Exactly(count));
    }

    private void VerifyMessage(string expected, int count = 1)
    {
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.Exactly(count));
    }

    private void VerifyNoUnexpectedCalls()
    {
        _input.VerifyNoOtherCalls();
        _skillDao.VerifyNoOtherCalls();
        _monsterDao.VerifyNoOtherCalls();
        _archetypeDao.VerifyNoOtherCalls();
    }

    private static List<Skill> CreateSkills()
    {
        return
        [
            new MartialSkill { Id = 1, Name = "Quick Strike" },
            new MagicSkill { Id = 2, Name = "Fireball" },
            new SupportSkill { Id = 3, Name = "Fortify" },
            new UltimateSkill { Id = 4, Name = "Devastation" },
            new BossSkill { Id = 5, Name = "Cataclysm" }
        ];
    }

    #endregion

    [TestMethod]
    public void SkillMainMenu_CreateSkill_Cancelled_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(4, 0);

        int skillTypeCount = Enum.GetValues<ModelEnums.SkillType>().Length;

        _input.Setup(i => i.ReadMenuChoice(skillTypeCount, true))
            .Returns(0);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("Select the type of skill to create");
        VerifyMessage("Skill creation cancelled. No skill was created.");

        _input.Verify(i => i.ReadMenuChoice(skillTypeCount, true), Times.Once);

        _skillDao.Verify(d => d.AddSkill(It.IsAny<Skill>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_EditSkill_NoSkillsAvailable_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(5, 0);

        _skillDao.Setup(d => d.GetAllNonCoreSkills()).Returns([]);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("No skills available to edit.");

        _skillDao.Verify(d => d.GetAllNonCoreSkills(), Times.Once);

        _skillDao.Verify(d => d.UpdateSkill(It.IsAny<Skill>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_AssignSkill_NoSkillsAvailable_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(6, 0);

        _skillDao.Setup(d => d.GetUnassignedNonCoreSkills()).Returns([]);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("No skills available to assign.");

        _skillDao.Verify(d => d.GetUnassignedNonCoreSkills(), Times.Once);

        _skillDao.Verify(d => d.UpdateSkill(It.IsAny<Skill>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_UnassignSkill_NoSkillsAvailable_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(7, 0);

        _skillDao.Setup(d => d.GetAllAssignedNonCoreSkills()).Returns([]);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("No skills available to unassign.");

        _skillDao.Verify(d => d.GetAllAssignedNonCoreSkills(), Times.Once);

        _skillDao.Verify(d => d.UpdateSkill(It.IsAny<Skill>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void SkillMainMenu_DeleteSkill_NoSkillsAvailable_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(8, 0);

        _skillDao.Setup(d => d.GetAllNonCoreSkills()).Returns([]);

        // Act
        _menu.SkillMainMenu();

        // Assert
        VerifyMessage("No skills available to delete.");

        _skillDao.Verify(d => d.GetAllNonCoreSkills(), Times.Once);

        _skillDao.Verify(d => d.DeleteSkill(It.IsAny<Skill>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
}