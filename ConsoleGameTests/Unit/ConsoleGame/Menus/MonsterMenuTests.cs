using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGameEntities.Models.Monsters;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Menus;

[TestClass]
public class MonsterMenuTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IMonsterDao> _dao = null!;

    private MonsterManagement _management = null!;
    private MonsterMenu _menu = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _dao = new Mock<IMonsterDao>(MockBehavior.Strict);

        _management = new MonsterManagement(_output.Object, _input.Object, _dao.Object);
        _menu = new MonsterMenu(_input.Object, _output.Object, _management, _dao.Object);
    }

    #region Constructor Tests

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new MonsterMenu(null!, _output.Object, _management, _dao.Object));

        Assert.AreEqual("inputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new MonsterMenu(_input.Object, null!, _management, _dao.Object));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullMonsterManagement_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new MonsterMenu(_input.Object, _output.Object, null!, _dao.Object));

        Assert.AreEqual("monsterManagement", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullMonsterDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new MonsterMenu(_input.Object, _output.Object, _management, null!));

        Assert.AreEqual("monsterDao", exception.ParamName);
    }

    #endregion

    #region Menu Navigation Tests

    [TestMethod]
    public void MonsterMainMenu_Back_ReturnsImmediately()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyChoices(1);
        VerifyMenuHeading(1);

        _output.Verify(o => o.Clear(), Times.Exactly(2));

        VerifyNoUnexpectedCalls();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_DisplaysAvailableOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("1. Browse Monsters");
        VerifyMessage("2. Search by Name");
        VerifyMessage("3. Create Monster");
        VerifyMessage("4. Edit Monster");
        VerifyMessage("5. Delete Monster");
        VerifyMessage("0. Back");

        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_DoesNotDisplayRemovedFilteringOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("View by Threat Level")),
            It.IsAny<ConsoleColor>()), Times.Never);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("View by Damage Type")),
            It.IsAny<ConsoleColor>()), Times.Never);

        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Browsing Tests

    [TestMethod]
    public void MonsterMainMenu_BrowseEmptyCollection_DisplaysMessage()
    {
        // Arrange
        SetupChoices(1, 0);

        _dao.Setup(d => d.GetAllMonsters()).Returns([]);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("=== All Monsters ===");

        _output.Verify(o => o.WriteLine("No monsters found.", ConsoleColor.Yellow), Times.Once);

        _dao.Verify(d => d.GetAllMonsters(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_BrowseExistingMonsters_DisplaysCollection()
    {
        // Arrange
        var monsters = CreateMonsters();

        SetupChoices(1, 0);
        SetupViewer(monsters);

        _dao.Setup(d => d.GetAllMonsters()).Returns(monsters);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("=== All Monsters ===");
        VerifyMessage($"Monsters found: {monsters.Count}");

        _dao.Verify(d => d.GetAllMonsters(), Times.Once);

        VerifyViewer(monsters);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_BrowseExistingMonsters_UsesExpectedFormatting()
    {
        // Arrange
        var monsters = CreateMonsters();

        SetupChoices(1, 0);

        _dao.Setup(d => d.GetAllMonsters()).Returns(monsters);

        Func<Monster, string>? displayFormatter = null;
        Func<Monster, ConsoleColor>? colorFormatter = null;

        _input.Setup(i => i.Viewer(
                monsters,
                It.IsAny<Func<Monster, string>>(),
                "",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Callback<List<Monster>, Func<Monster, string>, string, Func<Monster, ConsoleColor>?>(
                (_, formatter, _, color) =>
                {
                    displayFormatter = formatter;
                    colorFormatter = color;
                })
            .Returns((Monster?)null);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        Assert.IsNotNull(displayFormatter);
        Assert.IsNotNull(colorFormatter);

        Assert.AreEqual(
            (Func<Monster, string>)ColorfulToStringHelper.MonsterDefinitionToString,
            displayFormatter);

        Assert.AreEqual(
            (Func<Monster, ConsoleColor>)ColorfulToStringHelper.GetMonsterColor,
            colorFormatter);

        _dao.Verify(d => d.GetAllMonsters(), Times.Once);

        VerifyViewer(monsters);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_BrowseMultipleTimes_RetrievesCurrentCollection()
    {
        // Arrange
        var firstCollection = new List<Monster>
        {
            new() { Id = 1, Name = "Goblin" }
        };

        var secondCollection = new List<Monster>
        {
            new() { Id = 1, Name = "Goblin" },
            new() { Id = 2, Name = "Skeleton" }
        };

        SetupChoices(1, 1, 0);

        SetupViewer(firstCollection);
        SetupViewer(secondCollection);

        _dao.SetupSequence(d => d.GetAllMonsters())
            .Returns(firstCollection)
            .Returns(secondCollection)
            .Throws(new InvalidOperationException("Unexpected additional DAO query."));

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("Monsters found: 1");
        VerifyMessage("Monsters found: 2");

        _dao.Verify(d => d.GetAllMonsters(), Times.Exactly(2));

        VerifyViewer(firstCollection);
        VerifyViewer(secondCollection);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_BrowseExistingMonsters_DoesNotClearResultsBeforeNextMenu()
    {
        // Arrange
        var monsters = CreateMonsters();
        var operations = new List<string>();
        var choices = new Queue<int>([1, 0]);

        _dao.Setup(d => d.GetAllMonsters()).Returns(monsters);

        _output.Setup(o => o.Clear())
            .Callback(() => operations.Add("Clear"));

        _input.Setup(i => i.ReadMenuChoice(5, true))
            .Returns(() =>
            {
                operations.Add("ReadMenuChoice");

                if (choices.Count == 0)
                    throw new InvalidOperationException("Unexpected additional menu input.");

                return choices.Dequeue();
            });

        _input.Setup(i => i.Viewer(
                monsters,
                It.IsAny<Func<Monster, string>>(),
                "",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Callback(() => operations.Add("Viewer"))
            .Returns((Monster?)null);

        // Act
        _menu.MonsterMainMenu();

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

        _dao.Verify(d => d.GetAllMonsters(), Times.Once);

        VerifyViewer(monsters);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Search Tests

    [TestMethod]
    public void MonsterMainMenu_SearchMatchingName_DisplaysResults()
    {
        // Arrange
        var monsters = new List<Monster>
        {
            new() { Id = 1, Name = "Goblin Warrior" },
            new() { Id = 2, Name = "Goblin Shaman" }
        };

        SetupChoices(2, 0);
        SetupSearch("Goblin");
        SetupViewer(monsters);

        _dao.Setup(d => d.GetMonstersByName("Goblin")).Returns(monsters);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("=== Monsters Matching [Goblin] ===");
        VerifyMessage("Monsters found: 2");

        _dao.Verify(d => d.GetMonstersByName("Goblin"), Times.Once);

        VerifySearch();
        VerifyViewer(monsters);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_SearchNoMatches_DisplaysMessage()
    {
        // Arrange
        SetupChoices(2, 0);
        SetupSearch("Missing");

        _dao.Setup(d => d.GetMonstersByName("Missing")).Returns([]);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("=== Monsters Matching [Missing] ===");

        _output.Verify(o => o.WriteLine("No monsters found.", ConsoleColor.Yellow), Times.Once);

        _dao.Verify(d => d.GetMonstersByName("Missing"), Times.Once);

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_SearchCancelled_DoesNotQueryDao()
    {
        // Arrange
        SetupChoices(2, 0);
        SetupSearch(null);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("Monster search cancelled.");

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_SearchMultipleTimes_UsesCurrentSearchCriteria()
    {
        // Arrange
        var goblins = new List<Monster>
        {
            new() { Id = 1, Name = "Goblin Warrior" }
        };

        var skeletons = new List<Monster>
        {
            new() { Id = 2, Name = "Skeleton Archer" }
        };

        SetupChoices(2, 2, 0);

        _input.SetupSequence(i => i.ReadOptionalString("Enter monster name to find", null))
            .Returns("Goblin")
            .Returns("Skeleton")
            .Throws(new InvalidOperationException("Unexpected additional search input."));

        _dao.Setup(d => d.GetMonstersByName("Goblin")).Returns(goblins);
        _dao.Setup(d => d.GetMonstersByName("Skeleton")).Returns(skeletons);

        SetupViewer(goblins);
        SetupViewer(skeletons);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("=== Monsters Matching [Goblin] ===");
        VerifyMessage("=== Monsters Matching [Skeleton] ===");
        VerifyMessage("Monsters found: 1", 2);

        _dao.Verify(d => d.GetMonstersByName("Goblin"), Times.Once);
        _dao.Verify(d => d.GetMonstersByName("Skeleton"), Times.Once);

        VerifySearch(2);
        VerifyViewer(goblins);
        VerifyViewer(skeletons);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_SearchCancelledThenBrowse_DisplaysCollection()
    {
        // Arrange
        var monsters = CreateMonsters();

        SetupChoices(2, 1, 0);
        SetupSearch(null);
        SetupViewer(monsters);

        _dao.Setup(d => d.GetAllMonsters()).Returns(monsters);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("Monster search cancelled.");
        VerifyMessage("=== All Monsters ===");
        VerifyMessage($"Monsters found: {monsters.Count}");

        _dao.Verify(d => d.GetAllMonsters(), Times.Once);

        VerifySearch();
        VerifyViewer(monsters);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_BrowseThenSearch_DisplaysCorrectCollections()
    {
        // Arrange
        var allMonsters = CreateMonsters();

        var matchingMonsters = new List<Monster>
        {
            allMonsters[0]
        };

        SetupChoices(1, 2, 0);
        SetupSearch("Goblin");

        _dao.Setup(d => d.GetAllMonsters()).Returns(allMonsters);
        _dao.Setup(d => d.GetMonstersByName("Goblin")).Returns(matchingMonsters);

        SetupViewer(allMonsters);
        SetupViewer(matchingMonsters);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("=== All Monsters ===");
        VerifyMessage("=== Monsters Matching [Goblin] ===");
        VerifyMessage($"Monsters found: {allMonsters.Count}");
        VerifyMessage("Monsters found: 1");

        _dao.Verify(d => d.GetAllMonsters(), Times.Once);
        _dao.Verify(d => d.GetMonstersByName("Goblin"), Times.Once);

        VerifySearch();
        VerifyViewer(allMonsters);
        VerifyViewer(matchingMonsters);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_SearchResults_DoesNotClearResultsBeforeNextMenu()
    {
        // Arrange
        var monsters = new List<Monster>
        {
            new() { Id = 1, Name = "Goblin Warrior" }
        };

        var operations = new List<string>();
        var choices = new Queue<int>([2, 0]);

        _dao.Setup(d => d.GetMonstersByName("Goblin")).Returns(monsters);

        _output.Setup(o => o.Clear())
            .Callback(() => operations.Add("Clear"));

        _input.Setup(i => i.ReadMenuChoice(5, true))
            .Returns(() =>
            {
                operations.Add("ReadMenuChoice");

                if (choices.Count == 0)
                    throw new InvalidOperationException("Unexpected additional menu input.");

                return choices.Dequeue();
            });

        _input.Setup(i => i.ReadOptionalString("Enter monster name to find", null))
            .Returns(() =>
            {
                operations.Add("Search");
                return "Goblin";
            });

        _input.Setup(i => i.Viewer(
                monsters,
                It.IsAny<Func<Monster, string>>(),
                "",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Callback(() => operations.Add("Viewer"))
            .Returns((Monster?)null);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                "Clear",
                "ReadMenuChoice",
                "Search",
                "Viewer",
                "ReadMenuChoice",
                "Clear"
            },
            operations.ToArray(),
            "Search results should not be cleared before the next menu selection.");

        _dao.Verify(d => d.GetMonstersByName("Goblin"), Times.Once);

        VerifySearch();
        VerifyViewer(monsters);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Exception Handling Tests

    [TestMethod]
    public void MonsterMainMenu_BrowseDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(1);

        var expectedException = new InvalidOperationException("Database unavailable.");

        _dao.Setup(d => d.GetAllMonsters()).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.MonsterMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _dao.Verify(d => d.GetAllMonsters(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_SearchDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(2);
        SetupSearch("Goblin");

        var expectedException = new InvalidOperationException("Database unavailable.");

        _dao.Setup(d => d.GetMonstersByName("Goblin")).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.MonsterMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _dao.Verify(d => d.GetMonstersByName("Goblin"), Times.Once);

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Helpers

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(5, true));

        foreach (int choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new InvalidOperationException("Unexpected additional menu input."));
    }

    private void VerifyChoices(int count)
    {
        _input.Verify(i => i.ReadMenuChoice(5, true), Times.Exactly(count));
    }

    private void SetupSearch(string? name)
    {
        _input.Setup(i => i.ReadOptionalString("Enter monster name to find", null))
            .Returns(name);
    }

    private void VerifySearch(int count = 1)
    {
        _input.Verify(i => i.ReadOptionalString("Enter monster name to find", null), Times.Exactly(count));
    }

    private void SetupViewer(List<Monster> monsters)
    {
        _input.Setup(i => i.Viewer(
                monsters,
                It.IsAny<Func<Monster, string>>(),
                "",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((Monster?)null);
    }

    private void VerifyViewer(List<Monster> monsters)
    {
        _input.Verify(i => i.Viewer(
            monsters,
            It.IsAny<Func<Monster, string>>(),
            "",
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Once);
    }

    private void VerifyViewerNotCalled()
    {
        _input.Verify(i => i.Viewer(
            It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Never);
    }

    private void VerifyMenuHeading(int count)
    {
        _output.Verify(o => o.WriteLine(
            "\n=== Monster Management ===",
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
        _dao.VerifyNoOtherCalls();
    }

    private static List<Monster> CreateMonsters()
    {
        return
        [
            new Monster { Id = 1, Name = "Goblin Warrior" },
            new Monster { Id = 2, Name = "Skeleton Archer" },
            new Monster { Id = 3, Name = "Forest Troll" }
        ];
    }

    #endregion

    [TestMethod]
    public void MonsterMainMenu_CreateMonster_Cancelled_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(3, 0);

        _input.Setup(i => i.ReadOptionalString("Enter monster name", null))
            .Returns((string?)null);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("Monster creation cancelled.");

        _input.Verify(i => i.ReadOptionalString("Enter monster name", null), Times.Once);

        _dao.Verify(d => d.AddMonster(It.IsAny<Monster>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    [DataRow(4, "edit")]
    [DataRow(5, "delete")]
    public void MonsterMainMenu_ManagementAction_NoCustomMonsters_ReturnsToParentMenu(
        int managementChoice, string action)
    {
        // Arrange
        SetupChoices(managementChoice, 0);

        _dao.Setup(d => d.GetAllNonCoreMonsters()).Returns([]);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage($"No monsters available to {action}.");

        _dao.Verify(d => d.GetAllNonCoreMonsters(), Times.Once);
        _dao.Verify(d => d.UpdateMonster(It.IsAny<Monster>()), Times.Never);
        _dao.Verify(d => d.DeleteMonster(It.IsAny<Monster>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    [DataRow(4, "edit")]
    [DataRow(5, "delete")]
    public void MonsterMainMenu_ManagementAction_SelectionCancelled_ReturnsToParentMenu(
        int managementChoice, string action)
    {
        // Arrange
        var monsters = CreateMonsters();

        SetupChoices(managementChoice, 0);

        _dao.Setup(d => d.GetAllNonCoreMonsters()).Returns(monsters);

        _input.Setup(i => i.Selector(
                monsters,
                It.IsAny<Func<Monster, string>>(),
                $"Select a monster to {action}",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((Monster?)null);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("Monster selection cancelled.");

        _dao.Verify(d => d.GetAllNonCoreMonsters(), Times.Once);

        _input.Verify(i => i.Selector(
            monsters,
            It.IsAny<Func<Monster, string>>(),
            $"Select a monster to {action}",
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Once);

        _dao.Verify(d => d.UpdateMonster(It.IsAny<Monster>()), Times.Never);
        _dao.Verify(d => d.DeleteMonster(It.IsAny<Monster>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_BrowseMonsters_IncludesCoreAndCustomMonsters()
    {
        // Arrange
        var monsters = new List<Monster>
        {
            new() { Id = 1, Name = "Core Goblin", IsCore = true },
            new() { Id = 2, Name = "Custom Goblin", IsCore = false }
        };

        SetupChoices(1, 0);
        SetupViewer(monsters);

        _dao.Setup(d => d.GetAllMonsters()).Returns(monsters);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("=== All Monsters ===");
        VerifyMessage("Monsters found: 2");

        _dao.Verify(d => d.GetAllMonsters(), Times.Once);
        _dao.Verify(d => d.GetAllNonCoreMonsters(), Times.Never);

        VerifyViewer(monsters);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void MonsterMainMenu_SearchMonsters_IncludesCoreAndCustomMonsters()
    {
        // Arrange
        var monsters = new List<Monster>
        {
            new() { Id = 1, Name = "Core Goblin", IsCore = true },
            new() { Id = 2, Name = "Custom Goblin", IsCore = false }
        };

        SetupChoices(2, 0);
        SetupSearch("Goblin");
        SetupViewer(monsters);

        _dao.Setup(d => d.GetMonstersByName("Goblin")).Returns(monsters);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("=== Monsters Matching [Goblin] ===");
        VerifyMessage("Monsters found: 2");

        _dao.Verify(d => d.GetMonstersByName("Goblin"), Times.Once);
        _dao.Verify(d => d.GetAllNonCoreMonsters(), Times.Never);

        VerifySearch();
        VerifyViewer(monsters);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    [DataRow(4, "edit")]
    [DataRow(5, "delete")]
    public void MonsterMainMenu_ManagementAction_CoreMonsterSelected_RejectsAction(
        int managementChoice, string action)
    {
        // Arrange
        var monster = new Monster
        {
            Id = 1,
            Name = "Protected Goblin",
            IsCore = true
        };

        var monsters = new List<Monster> { monster };

        SetupChoices(managementChoice, 0);

        // Simulate an incorrect DAO response.
        _dao.Setup(d => d.GetAllNonCoreMonsters()).Returns(monsters);

        _input.Setup(i => i.Selector(
                monsters,
                It.IsAny<Func<Monster, string>>(),
                $"Select a monster to {action}",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns(monster);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("Core game monsters cannot be modified.");

        Assert.IsTrue(monster.IsCore);
        Assert.AreEqual("Protected Goblin", monster.Name);

        _dao.Verify(d => d.GetAllNonCoreMonsters(), Times.Once);
        _dao.Verify(d => d.UpdateMonster(It.IsAny<Monster>()), Times.Never);
        _dao.Verify(d => d.DeleteMonster(It.IsAny<Monster>()), Times.Never);

        _input.Verify(i => i.Selector(
            monsters,
            It.IsAny<Func<Monster, string>>(),
            $"Select a monster to {action}",
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Once);

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void MonsterMainMenu_DeleteMonster_ThenBrowse_DisplaysCurrentCollection(
        bool confirmDeletion)
    {
        // Arrange
        var monster = new Monster
        {
            Id = 1,
            Name = "Custom Goblin",
            Description = "A custom monster definition.",
            Level = 1
        };

        var monsters = new List<Monster> { monster };

        SetupChoices(5, 1, 0);

        _dao.Setup(d => d.GetAllNonCoreMonsters()).Returns(monsters);

        _input.Setup(i => i.Selector(
                monsters,
                It.IsAny<Func<Monster, string>>(),
                "Select a monster to delete",
                It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns(monster);

        string confirmation = $"deletion of monster [{monster.Name}] (ID: {monster.Id})";

        _input.Setup(i => i.ConfirmAction(confirmation))
            .Returns(confirmDeletion);

        if (confirmDeletion)
        {
            _dao.Setup(d => d.DeleteMonster(monster))
                .Callback(() => monsters.Remove(monster));
        }
        else
        {
            SetupViewer(monsters);
        }

        _dao.Setup(d => d.GetAllMonsters()).Returns(() => monsters);

        // Act
        _menu.MonsterMainMenu();

        // Assert
        VerifyMessage("=== All Monsters ===");

        if (confirmDeletion)
        {
            VerifyMessage("Monster [Custom Goblin] deleted successfully.");
            VerifyMessage("No monsters found.");

            Assert.AreEqual(0, monsters.Count);

            VerifyViewerNotCalled();
        }
        else
        {
            VerifyMessage("Monster deletion cancelled. No monster was deleted.");
            VerifyMessage("Monsters found: 1");

            Assert.AreEqual(1, monsters.Count);

            VerifyViewer(monsters);
        }

        _dao.Verify(d => d.GetAllNonCoreMonsters(), Times.Once);
        _dao.Verify(d => d.GetAllMonsters(), Times.Once);

        _dao.Verify(d => d.DeleteMonster(monster),
            confirmDeletion ? Times.Once() : Times.Never());

        _input.Verify(i => i.Selector(
            It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(),
            "Select a monster to delete",
            It.IsAny<Func<Monster, ConsoleColor>?>()), Times.Once);

        _input.Verify(i => i.ConfirmAction(confirmation), Times.Once);

        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }
}