using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGameEntities.Models.Entities;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Menus;

[TestClass]
public class ArchetypeMenuTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IArchetypeDao> _dao = null!;
    private ArchetypeManagement _management = null!;
    private ArchetypeMenu _menu = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _dao = new Mock<IArchetypeDao>(MockBehavior.Strict);

        _management = new ArchetypeManagement(_input.Object, _output.Object, _dao.Object);
        _menu = new ArchetypeMenu(_input.Object, _output.Object, _management, _dao.Object);
    }

    #region Constructor Tests

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new ArchetypeMenu(null!, _output.Object, _management, _dao.Object));

        Assert.AreEqual("inputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new ArchetypeMenu(_input.Object, null!, _management, _dao.Object));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullArchetypeManagement_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new ArchetypeMenu(_input.Object, _output.Object, null!, _dao.Object));

        Assert.AreEqual("archetypeManagement", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullArchetypeDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new ArchetypeMenu(_input.Object, _output.Object, _management, null!));

        Assert.AreEqual("archetypeDao", exception.ParamName);
    }

    #endregion

    #region Menu Navigation Tests

    [TestMethod]
    public void ArchetypeMainMenu_Back_ReturnsImmediately()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        VerifyChoices(1);
        VerifyMenuHeading(1);

        _output.Verify(o => o.Clear(), Times.Exactly(2));
        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ArchetypeMainMenu_DisplaysAvailableOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        VerifyMessage("1. Browse Archetypes");
        VerifyMessage("2. Create Archetype");
        VerifyMessage("3. Edit Archetype");
        VerifyMessage("4. Delete Archetype");
        VerifyMessage("0. Back");

        VerifyChoices(1);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    #endregion

    #region Browsing Tests

    [TestMethod]
    public void ArchetypeMainMenu_BrowseEmptyCollection_DisplaysMessage()
    {
        // Arrange
        SetupChoices(1, 0);

        _dao.Setup(d => d.GetAllArchetypes()).Returns([]);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        VerifyMessage("=== Archetypes ===");

        _output.Verify(o => o.WriteLine("No archetypes found.", ConsoleColor.Yellow), Times.Once);

        _dao.Verify(d => d.GetAllArchetypes(), Times.Once);

        _input.Verify(i => i.Viewer(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ArchetypeMainMenu_BrowseExistingArchetypes_DisplaysCollection()
    {
        // Arrange
        var archetypes = CreateArchetypes();

        SetupChoices(1, 0);
        SetupViewer(archetypes);

        _dao.Setup(d => d.GetAllArchetypes()).Returns(archetypes);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        VerifyMessage("=== Archetypes ===");
        VerifyMessage($"Archetypes found: {archetypes.Count}");

        _dao.Verify(d => d.GetAllArchetypes(), Times.Once);

        VerifyViewer(archetypes);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ArchetypeMainMenu_BrowseExistingArchetypes_UsesExpectedFormatting()
    {
        // Arrange
        var archetypes = CreateArchetypes();

        SetupChoices(1, 0);

        _dao.Setup(d => d.GetAllArchetypes()).Returns(archetypes);

        Func<Archetype, string>? displayFormatter = null;
        Func<Archetype, ConsoleColor>? colorFormatter = null;

        _input.Setup(i => i.Viewer(
                archetypes,
                It.IsAny<Func<Archetype, string>>(),
                "",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Callback<List<Archetype>, Func<Archetype, string>, string, Func<Archetype, ConsoleColor>?>(
                (_, formatter, _, color) =>
                {
                    displayFormatter = formatter;
                    colorFormatter = color;
                })
            .Returns((Archetype?)null);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        Assert.IsNotNull(displayFormatter);
        Assert.IsNotNull(colorFormatter);

        Assert.AreEqual(
            (Func<Archetype, string>)ColorfulToStringHelper.ArchetypeDefinitionToString,
            displayFormatter);

        Assert.AreEqual(
            (Func<Archetype, ConsoleColor>)ColorfulToStringHelper.GetArchetypeColor,
            colorFormatter);

        _dao.Verify(d => d.GetAllArchetypes(), Times.Once);

        VerifyViewer(archetypes);
        VerifyChoices(2);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ArchetypeMainMenu_BrowseMultipleTimes_RetrievesCurrentCollection()
    {
        // Arrange
        var firstCollection = new List<Archetype>
        {
            new() { Id = 1, Name = "Warrior" }
        };

        var secondCollection = new List<Archetype>
        {
            new() { Id = 1, Name = "Warrior" },
            new() { Id = 2, Name = "Mage" }
        };

        SetupChoices(1, 1, 0);
        SetupViewer(firstCollection);
        SetupViewer(secondCollection);

        _dao.SetupSequence(d => d.GetAllArchetypes())
            .Returns(firstCollection)
            .Returns(secondCollection)
            .Throws(new InvalidOperationException("Unexpected additional DAO query."));

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        VerifyMessage("Archetypes found: 1");
        VerifyMessage("Archetypes found: 2");

        _dao.Verify(d => d.GetAllArchetypes(), Times.Exactly(2));

        VerifyViewer(firstCollection);
        VerifyViewer(secondCollection);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ArchetypeMainMenu_BrowseExistingArchetypes_DoesNotClearResultsBeforeNextMenu()
    {
        // Arrange
        var archetypes = CreateArchetypes();
        var operations = new List<string>();

        _dao.Setup(d => d.GetAllArchetypes()).Returns(archetypes);

        _output.Setup(o => o.Clear())
            .Callback(() => operations.Add("Clear"));

        var choices = new Queue<int>([1, 0]);

        _input.Setup(i => i.ReadMenuChoice(4, true))
            .Returns(() =>
            {
                operations.Add("ReadMenuChoice");

                if (choices.Count == 0)
                    throw new InvalidOperationException("Unexpected additional menu input.");

                return choices.Dequeue();
            });

        _input.Setup(i => i.Viewer(
                archetypes,
                It.IsAny<Func<Archetype, string>>(),
                "",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Callback(() => operations.Add("Viewer"))
            .Returns((Archetype?)null);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                "Clear",
                "ReadMenuChoice",
                "Viewer",
                "ReadMenuChoice",
                "Clear"
            },
            operations.ToArray(),
            "Browsing results should not be cleared before the next menu selection.");

        _dao.Verify(d => d.GetAllArchetypes(), Times.Once);

        VerifyViewer(archetypes);
        VerifyChoices(2);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ArchetypeMainMenu_BrowseDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(1);

        var expectedException = new InvalidOperationException("Database unavailable.");

        _dao.Setup(d => d.GetAllArchetypes()).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.ArchetypeMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _dao.Verify(d => d.GetAllArchetypes(), Times.Once);

        VerifyChoices(1);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    #endregion

    #region Helpers

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(4, true));

        foreach (var choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new InvalidOperationException("Unexpected additional menu input."));
    }

    private void VerifyChoices(int count)
    {
        _input.Verify(i => i.ReadMenuChoice(4, true), Times.Exactly(count));
    }

    private void SetupViewer(List<Archetype> archetypes)
    {
        _input.Setup(i => i.Viewer(
                archetypes,
                It.IsAny<Func<Archetype, string>>(),
                "",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((Archetype?)null);
    }

    private void VerifyViewer(List<Archetype> archetypes)
    {
        _input.Verify(i => i.Viewer(
                archetypes,
                It.IsAny<Func<Archetype, string>>(),
                "",
                It.IsAny<Func<Archetype, ConsoleColor>?>()),
            Times.Once);
    }

    private void VerifyMenuHeading(int count)
    {
        _output.Verify(o => o.WriteLine(
            "\n=== Archetype Management ===",
            ConsoleColor.Cyan), Times.Exactly(count));
    }

    private void VerifyMessage(string expected, int count = 1)
    {
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.Exactly(count));
    }

    private static List<Archetype> CreateArchetypes()
    {
        return
        [
            new Archetype { Id = 1, Name = "Warrior" },
            new Archetype { Id = 2, Name = "Mage" }
        ];
    }

    #endregion
    
    [TestMethod]
    public void ArchetypeMainMenu_CreateArchetype_Cancelled_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(2, 0);

        _input.Setup(i => i.GetOptionalEnumChoice<ArchetypeType>("Select archetype type to create"))
            .Returns((ArchetypeType?)null);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        VerifyMessage("Archetype creation cancelled. No archetype was created.");

        _input.Verify(i => i.GetOptionalEnumChoice<ArchetypeType>("Select archetype type to create"),
            Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }
    
    [TestMethod]
    public void ArchetypeMainMenu_EditArchetype_SelectionCancelled_ReturnsToParentMenu()
    {
        // Arrange
        var archetypes = new List<Archetype>
        {
            new() { Id = 10, Name = "Custom Warrior" }
        };

        SetupChoices(3, 0);

        _dao.Setup(d => d.GetAllNonCoreArchetypes()).Returns(archetypes);

        _input.Setup(i => i.Selector(
                archetypes,
                It.IsAny<Func<Archetype, string>>(),
                "Select an archetype to edit",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((Archetype?)null);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        VerifyMessage("Archetype selection cancelled.");

        _dao.Verify(d => d.GetAllNonCoreArchetypes(), Times.Once);

        _input.Verify(i => i.Selector(
            archetypes,
            It.IsAny<Func<Archetype, string>>(),
            "Select an archetype to edit",
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }
    
    [TestMethod]
    public void ArchetypeMainMenu_DeleteArchetype_NoAvailableArchetypes_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(4, 0);

        _dao.Setup(d => d.GetAllNonCoreArchetypes()).Returns([]);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            "No archetypes available to delete.",
            ConsoleColor.Yellow), Times.Once);

        _dao.Verify(d => d.GetAllNonCoreArchetypes(), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }
    
    [TestMethod]
    public void ArchetypeMainMenu_DeleteArchetype_SelectionCancelled_ReturnsToParentMenu()
    {
        // Arrange
        var archetypes = new List<Archetype>
        {
            new() { Id = 10, Name = "Custom Warrior" }
        };

        SetupChoices(4, 0);

        _dao.Setup(d => d.GetAllNonCoreArchetypes()).Returns(archetypes);

        _input.Setup(i => i.Selector(
                archetypes,
                It.IsAny<Func<Archetype, string>>(),
                "Select an archetype to delete",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((Archetype?)null);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        VerifyMessage("Archetype selection cancelled.");

        _dao.Verify(d => d.GetAllNonCoreArchetypes(), Times.Once);

        _input.Verify(i => i.Selector(
            archetypes,
            It.IsAny<Func<Archetype, string>>(),
            "Select an archetype to delete",
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }
    
    [TestMethod]
    public void ArchetypeMainMenu_DoesNotDisplayRemovedManagementSubmenu()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.ArchetypeMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(
                "Manage Archetypes", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<ConsoleColor>()), Times.Never);

        VerifyChoices(1);
        VerifyMenuHeading(1);

        _dao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }
}