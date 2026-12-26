using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGameEntities.Models.Entities;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Menus;

[TestClass]
public class PlayerMenuTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;
    private Mock<IInventoryDao> _inventoryDao = null!;

    private InventoryManagement _inventoryManagement = null!;
    private PlayerManagement _management = null!;
    private PlayerMenu _menu = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _playerDao = new Mock<IPlayerDao>(MockBehavior.Strict);
        _archetypeDao = new Mock<IArchetypeDao>(MockBehavior.Strict);
        _inventoryDao = new Mock<IInventoryDao>(MockBehavior.Strict);

        _inventoryManagement = new InventoryManagement(_input.Object, _output.Object, _playerDao.Object, _inventoryDao.Object);

        _management = new PlayerManagement(_input.Object, _output.Object, _playerDao.Object, _archetypeDao.Object, _inventoryManagement);

        _menu = new PlayerMenu(_input.Object, _output.Object, _management, _playerDao.Object);
    }

    #region Constructor Tests

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new PlayerMenu(null!, _output.Object, _management, _playerDao.Object));

        Assert.AreEqual("inputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new PlayerMenu(_input.Object, null!, _management, _playerDao.Object));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullPlayerManagement_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new PlayerMenu(_input.Object, _output.Object, null!, _playerDao.Object));

        Assert.AreEqual("playerManagementMenu", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullPlayerDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new PlayerMenu(_input.Object, _output.Object, _management, null!));

        Assert.AreEqual("playerDao", exception.ParamName);
    }

    #endregion

    #region Menu Navigation Tests

    [TestMethod]
    public void PlayerMainMenu_Back_ReturnsImmediately()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyChoices(1);
        VerifyMenuHeading(1);

        _output.Verify(o => o.Clear(), Times.Exactly(2));

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_DisplaysAvailableOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("1. Browse Players");
        VerifyMessage("2. Search by Name");
        VerifyMessage("3. Create Player");
        VerifyMessage("4. Edit Player");
        VerifyMessage("5. Delete Player");
        VerifyMessage("0. Back");

        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_DoesNotDisplayRemovedFilteringOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("by Archetype", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<ConsoleColor>()), Times.Never);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("by Level", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<ConsoleColor>()), Times.Never);

        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void PlayerMainMenu_CreatePlayer_NoArchetypes_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(3, 0);

        _archetypeDao.Setup(d => d.GetAllArchetypes()).Returns([]);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("Cannot create player: No archetypes available.");

        _archetypeDao.Verify(d => d.GetAllArchetypes(), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void PlayerMainMenu_EditPlayer_NoPlayers_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(4, 0);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("No players available to edit.");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void PlayerMainMenu_DeletePlayer_NoPlayers_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(5, 0);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("No players available to delete.");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void PlayerMainMenu_MultipleManagementActions_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(3, 4, 5, 0);

        _archetypeDao.Setup(d => d.GetAllArchetypes()).Returns([]);
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("Cannot create player: No archetypes available.");
        VerifyMessage("No players available to edit.");
        VerifyMessage("No players available to delete.");

        _archetypeDao.Verify(d => d.GetAllArchetypes(), Times.Once);
        _playerDao.Verify(d => d.GetAllPlayers(), Times.Exactly(2));

        VerifyChoices(4);
        VerifyMenuHeading(4);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void PlayerMainMenu_DoesNotDisplayRemovedManagementSubmenu()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("Manage Players")),
            It.IsAny<ConsoleColor>()), Times.Never);

        _input.Verify(i => i.ReadMenuKey(It.IsAny<int>()), Times.Never);

        VerifyChoices(1);
        VerifyMenuHeading(1);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Browsing Tests

    [TestMethod]
    public void PlayerMainMenu_BrowseEmptyCollection_DisplaysMessage()
    {
        // Arrange
        SetupChoices(1, 0);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("=== All Players ===");

        _output.Verify(o => o.WriteLine("No players found.", ConsoleColor.Yellow), Times.Once);

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_BrowseExistingPlayers_DisplaysCollection()
    {
        // Arrange
        var players = CreatePlayers();

        SetupChoices(1, 0);
        SetupViewer(players);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns(players);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("=== All Players ===");
        VerifyMessage($"Players found: {players.Count}");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifyViewer(players);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_BrowseExistingPlayers_UsesExpectedFormatting()
    {
        // Arrange
        var players = CreatePlayers();

        SetupChoices(1, 0);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns(players);

        Func<Player, string>? displayFormatter = null;
        Func<Player, ConsoleColor>? colorFormatter = null;

        _input.Setup(i => i.Viewer(
                players,
                It.IsAny<Func<Player, string>>(),
                "",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Callback<List<Player>, Func<Player, string>, string, Func<Player, ConsoleColor>?>(
                (_, formatter, _, color) =>
                {
                    displayFormatter = formatter;
                    colorFormatter = color;
                })
            .Returns((Player?)null);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        Assert.IsNotNull(displayFormatter);
        Assert.IsNotNull(colorFormatter);

        Assert.AreEqual(
            (Func<Player, string>)ColorfulToStringHelper.PlayerToString,
            displayFormatter);

        foreach (var player in players)
        {
            Assert.AreEqual(
                ColorfulToStringHelper.GetArchetypeColor(player.Archetype),
                colorFormatter(player),
                $"Unexpected display color for {player.Name}.");
        }

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifyViewer(players);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_BrowseMultipleTimes_RetrievesCurrentCollection()
    {
        // Arrange
        var firstCollection = new List<Player>
        {
            CreatePlayer(1, "Test Warrior", ArchetypeType.Martial)
        };

        var secondCollection = new List<Player>
        {
            CreatePlayer(1, "Test Warrior", ArchetypeType.Martial),
            CreatePlayer(2, "Test Mage", ArchetypeType.Magical)
        };

        SetupChoices(1, 1, 0);

        SetupViewer(firstCollection);
        SetupViewer(secondCollection);

        _playerDao.SetupSequence(d => d.GetAllPlayers())
            .Returns(firstCollection)
            .Returns(secondCollection)
            .Throws(new InvalidOperationException("Unexpected additional DAO query."));

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("Players found: 1");
        VerifyMessage("Players found: 2");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Exactly(2));

        VerifyViewer(firstCollection);
        VerifyViewer(secondCollection);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_BrowseExistingPlayers_DoesNotClearResultsBeforeNextMenu()
    {
        // Arrange
        var players = CreatePlayers();
        var operations = new List<string>();
        var choices = new Queue<int>([1, 0]);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns(players);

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
                players,
                It.IsAny<Func<Player, string>>(),
                "",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Callback(() => operations.Add("Viewer"))
            .Returns((Player?)null);

        // Act
        _menu.PlayerMainMenu();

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

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifyViewer(players);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Search Tests

    [TestMethod]
    public void PlayerMainMenu_SearchMatchingName_DisplaysResults()
    {
        // Arrange
        var players = new List<Player>
        {
            CreatePlayer(1, "Alex Warrior", ArchetypeType.Martial),
            CreatePlayer(2, "Alex Mage", ArchetypeType.Magical)
        };

        SetupChoices(2, 0);
        SetupSearch("Alex");
        SetupViewer(players);

        _playerDao.Setup(d => d.GetAllPlayers("Alex")).Returns(players);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("=== Players Matching [Alex] ===");
        VerifyMessage("Players found: 2");

        _playerDao.Verify(d => d.GetAllPlayers("Alex"), Times.Once);

        VerifySearch();
        VerifyViewer(players);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_SearchNoMatches_DisplaysMessage()
    {
        // Arrange
        SetupChoices(2, 0);
        SetupSearch("Missing");

        _playerDao.Setup(d => d.GetAllPlayers("Missing")).Returns([]);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("=== Players Matching [Missing] ===");

        _output.Verify(o => o.WriteLine("No players found.", ConsoleColor.Yellow), Times.Once);

        _playerDao.Verify(d => d.GetAllPlayers("Missing"), Times.Once);

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_SearchCancelled_DoesNotQueryDao()
    {
        // Arrange
        SetupChoices(2, 0);
        SetupSearch(null);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("Player search cancelled.");

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_SearchMultipleTimes_UsesCurrentSearchCriteria()
    {
        // Arrange
        var firstResults = new List<Player>
        {
            CreatePlayer(1, "Alex", ArchetypeType.Martial)
        };

        var secondResults = new List<Player>
        {
            CreatePlayer(2, "Morgan", ArchetypeType.Magical)
        };

        SetupChoices(2, 2, 0);

        _input.SetupSequence(i => i.ReadOptionalString("Enter player name to find", null))
            .Returns("Alex")
            .Returns("Morgan")
            .Throws(new InvalidOperationException("Unexpected additional search input."));

        _playerDao.Setup(d => d.GetAllPlayers("Alex")).Returns(firstResults);
        _playerDao.Setup(d => d.GetAllPlayers("Morgan")).Returns(secondResults);

        SetupViewer(firstResults);
        SetupViewer(secondResults);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("=== Players Matching [Alex] ===");
        VerifyMessage("=== Players Matching [Morgan] ===");
        VerifyMessage("Players found: 1", 2);

        _playerDao.Verify(d => d.GetAllPlayers("Alex"), Times.Once);
        _playerDao.Verify(d => d.GetAllPlayers("Morgan"), Times.Once);

        VerifySearch(2);
        VerifyViewer(firstResults);
        VerifyViewer(secondResults);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_SearchCancelledThenBrowse_DisplaysCollection()
    {
        // Arrange
        var players = CreatePlayers();

        SetupChoices(2, 1, 0);
        SetupSearch(null);
        SetupViewer(players);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns(players);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("Player search cancelled.");
        VerifyMessage("=== All Players ===");
        VerifyMessage($"Players found: {players.Count}");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifySearch();
        VerifyViewer(players);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_BrowseThenSearch_DisplaysCorrectCollections()
    {
        // Arrange
        var allPlayers = CreatePlayers();

        var matchingPlayers = new List<Player>
        {
            allPlayers[0]
        };

        SetupChoices(1, 2, 0);
        SetupSearch("Warrior");

        _playerDao.Setup(d => d.GetAllPlayers()).Returns(allPlayers);
        _playerDao.Setup(d => d.GetAllPlayers("Warrior")).Returns(matchingPlayers);

        SetupViewer(allPlayers);
        SetupViewer(matchingPlayers);

        // Act
        _menu.PlayerMainMenu();

        // Assert
        VerifyMessage("=== All Players ===");
        VerifyMessage("=== Players Matching [Warrior] ===");
        VerifyMessage($"Players found: {allPlayers.Count}");
        VerifyMessage("Players found: 1");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);
        _playerDao.Verify(d => d.GetAllPlayers("Warrior"), Times.Once);

        VerifySearch();
        VerifyViewer(allPlayers);
        VerifyViewer(matchingPlayers);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_SearchResults_DoesNotClearResultsBeforeNextMenu()
    {
        // Arrange
        var players = new List<Player>
        {
            CreatePlayer(1, "Alex", ArchetypeType.Martial)
        };

        var operations = new List<string>();
        var choices = new Queue<int>([2, 0]);

        _playerDao.Setup(d => d.GetAllPlayers("Alex")).Returns(players);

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

        _input.Setup(i => i.ReadOptionalString("Enter player name to find", null))
            .Returns(() =>
            {
                operations.Add("Search");
                return "Alex";
            });

        _input.Setup(i => i.Viewer(
                players,
                It.IsAny<Func<Player, string>>(),
                "",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Callback(() => operations.Add("Viewer"))
            .Returns((Player?)null);

        // Act
        _menu.PlayerMainMenu();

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

        _playerDao.Verify(d => d.GetAllPlayers("Alex"), Times.Once);

        VerifySearch();
        VerifyViewer(players);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Exception Handling Tests

    [TestMethod]
    public void PlayerMainMenu_BrowseDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(1);

        var expectedException = new InvalidOperationException("Database unavailable.");

        _playerDao.Setup(d => d.GetAllPlayers()).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.PlayerMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void PlayerMainMenu_SearchDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(2);
        SetupSearch("Alex");

        var expectedException = new InvalidOperationException("Database unavailable.");

        _playerDao.Setup(d => d.GetAllPlayers("Alex")).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.PlayerMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _playerDao.Verify(d => d.GetAllPlayers("Alex"), Times.Once);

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
        _input.Setup(i => i.ReadOptionalString("Enter player name to find", null))
            .Returns(name);
    }

    private void VerifySearch(int count = 1)
    {
        _input.Verify(i => i.ReadOptionalString("Enter player name to find", null), Times.Exactly(count));
    }

    private void SetupViewer(List<Player> players)
    {
        _input.Setup(i => i.Viewer(
                players,
                It.IsAny<Func<Player, string>>(),
                "",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((Player?)null);
    }

    private void VerifyViewer(List<Player> players)
    {
        _input.Verify(i => i.Viewer(
                players,
                It.IsAny<Func<Player, string>>(),
                "",
                It.IsAny<Func<Player, ConsoleColor>?>()), Times.Once);
    }

    private void VerifyViewerNotCalled()
    {
        _input.Verify(i => i.Viewer(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>?>()), Times.Never);
    }

    private void VerifyMenuHeading(int count)
    {
        _output.Verify(o => o.WriteLine(
            "\n=== Player Management ===",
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
        _playerDao.VerifyNoOtherCalls();
        _archetypeDao.VerifyNoOtherCalls();
        _inventoryDao.VerifyNoOtherCalls();
    }

    private static Player CreatePlayer(int id, string name, ArchetypeType archetypeType)
    {
        return new Player
        {
            Id = id,
            Name = name,
            ArchetypeId = id,
            Archetype = new Archetype
            {
                Id = id,
                Name = archetypeType.ToString(),
                ArchetypeType = archetypeType
            }
        };
    }

    private static List<Player> CreatePlayers()
    {
        return
        [
            CreatePlayer(1, "Test Warrior", ArchetypeType.Martial),
            CreatePlayer(2, "Test Mage", ArchetypeType.Magical),
            CreatePlayer(3, "Test Hybrid", ArchetypeType.Hybrid)
        ];
    }

    #endregion
}