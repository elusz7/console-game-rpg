using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Menus;

[TestClass]
public class RoomMenuTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRoomDao> _dao = null!;
    private Mock<IMapManager> _mapManager = null!;
    private Mock<IMapHelper> _mapHelper = null!;

    private RoomManagement _management = null!;
    private RoomConnectionManagement _connectionManagement = null!;
    private RoomMenu _menu = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _dao = new Mock<IRoomDao>(MockBehavior.Strict);
        _mapManager = new Mock<IMapManager>(MockBehavior.Strict);
        _mapHelper = new Mock<IMapHelper>(MockBehavior.Strict);

        _management = new RoomManagement(_input.Object, _output.Object, _dao.Object, _mapHelper.Object);
        _connectionManagement = new RoomConnectionManagement(_input.Object, _output.Object, _dao.Object, _mapHelper.Object);

        _menu = new RoomMenu(_input.Object, _output.Object, _mapManager.Object,
            _dao.Object, _management, _connectionManagement);
    }

    #region Constructor Tests

    [TestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("mapManager")]
    [DataRow("roomDao")]
    [DataRow("roomManagement")]
    [DataRow("roomConnectionManagement")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new RoomMenu(
            parameter == "inputManager" ? null! : _input.Object,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "mapManager" ? null! : _mapManager.Object,
            parameter == "roomDao" ? null! : _dao.Object,
            parameter == "roomManagement" ? null! : _management,
            parameter == "roomConnectionManagement" ? null! : _connectionManagement));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Menu Navigation Tests

    [TestMethod]
    public void RoomMainMenu_Back_ReturnsImmediately()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyChoices(1);
        VerifyMenuHeading(1);

        _output.Verify(o => o.Clear(), Times.Exactly(2));

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_DisplaysAvailableOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("1. Browse Rooms");
        VerifyMessage("2. View Map");
        VerifyMessage("3. Manage Rooms");
        VerifyMessage("4. Manage Room Connections");
        VerifyMessage("0. Back");

        VerifyChoices(1);
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ManageRooms_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(3, 0);

        _input.Setup(i => i.ReadMenuChoice(3, true)).Returns(0);

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("1. Create Room");
        VerifyMessage("2. Edit Room Description");
        VerifyMessage("3. Delete Room");

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Once);

        VerifyChoices(2);

        // Both RoomMenu and RoomManagement use the same heading.
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ManageRoomConnections_ReturnsToParentMenu()
    {
        // Arrange
        // Both the parent and connection submenu use ReadMenuChoice(4, true).
        SetupChoices(4, 0, 0);

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== Room Connection Management ===");
        VerifyMessage("1. Move Room");
        VerifyMessage("2. Reconnect Unreachable Room");
        VerifyMessage("3. Link Adjacent Rooms");
        VerifyMessage("4. Remove Connection");

        VerifyChoices(3);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ManageRoomsThenManageConnections_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(3, 4, 0, 0);

        _input.Setup(i => i.ReadMenuChoice(3, true)).Returns(0);

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("1. Create Room");
        VerifyMessage("=== Room Connection Management ===");

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Once);

        VerifyChoices(4);

        // Three parent headings and one RoomManagement heading.
        VerifyMenuHeading(4);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Browsing Tests

    [TestMethod]
    public void RoomMainMenu_BrowseEmptyCollection_DisplaysMessage()
    {
        // Arrange
        SetupChoices(1, 0);

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns([]);

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== All Rooms ===");

        _output.Verify(o => o.WriteLine("No rooms found.", ConsoleColor.Yellow), Times.Once);

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_BrowseExistingRooms_DisplaysCollection()
    {
        // Arrange
        var rooms = CreateRooms();

        SetupChoices(1, 0);
        SetupViewer(rooms);

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(rooms);

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== All Rooms ===");
        VerifyMessage($"Rooms found: {rooms.Count}");

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);

        VerifyViewer(rooms);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_BrowseExistingRooms_UsesExpectedFormatting()
    {
        // Arrange
        var rooms = CreateRooms();
        Func<Room, string>? displayFormatter = null;

        SetupChoices(1, 0);

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(rooms);

        _input.Setup(i => i.Viewer(
                rooms,
                It.IsAny<Func<Room, string>>(),
                "",
                null))
            .Callback<List<Room>, Func<Room, string>, string, Func<Room, ConsoleColor>?>(
                (_, formatter, _, _) => displayFormatter = formatter)
            .Returns((Room?)null);

        // Act
        _menu.RoomMainMenu();

        // Assert
        Assert.IsNotNull(displayFormatter);

        Assert.AreEqual(
            (Func<Room, string>)ColorfulToStringHelper.RoomToString,
            displayFormatter);

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);

        VerifyViewer(rooms);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_BrowseMultipleTimes_RetrievesCurrentCollection()
    {
        // Arrange
        var firstCollection = new List<Room>
        {
            CreateRoom(1, "Entrance")
        };

        var secondCollection = new List<Room>
        {
            CreateRoom(1, "Entrance"),
            CreateRoom(2, "Hallway")
        };

        SetupChoices(1, 1, 0);

        SetupViewer(firstCollection);
        SetupViewer(secondCollection);

        _dao.SetupSequence(d => d.GetRoomsForAdministration())
            .Returns(firstCollection)
            .Returns(secondCollection)
            .Throws(new InvalidOperationException("Unexpected additional DAO query."));

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("Rooms found: 1");
        VerifyMessage("Rooms found: 2");

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Exactly(2));

        VerifyViewer(firstCollection);
        VerifyViewer(secondCollection);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_BrowseExistingRooms_DoesNotClearResultsBeforeNextMenu()
    {
        // Arrange
        var rooms = CreateRooms();
        var operations = new List<string>();
        var choices = new Queue<int>([1, 0]);

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(rooms);

        _output.Setup(o => o.Clear())
            .Callback(() => operations.Add("Clear"));

        _input.Setup(i => i.ReadMenuChoice(4, true))
            .Returns(() =>
            {
                operations.Add("ReadMenuChoice");

                if (choices.Count == 0)
                    throw new InvalidOperationException("Unexpected additional menu input.");

                return choices.Dequeue();
            });

        _input.Setup(i => i.Viewer(
                rooms,
                It.IsAny<Func<Room, string>>(),
                "",
                null))
            .Callback(() => operations.Add("Viewer"))
            .Returns((Room?)null);

        // Act
        _menu.RoomMainMenu();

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

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);

        VerifyViewer(rooms);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_BrowseRoomsWithoutEntrance_DisplaysCollection()
    {
        // Arrange
        var rooms = new List<Room>
        {
            CreateRoom(2, "Hallway"),
            CreateRoom(3, "Treasure Room")
        };

        SetupChoices(1, 0);
        SetupViewer(rooms);

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(rooms);

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== All Rooms ===");
        VerifyMessage("Rooms found: 2");

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);
        _dao.Verify(d => d.GetEntrance(), Times.Never);

        VerifyViewer(rooms);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_BrowseDisconnectedRooms_IncludesAllRooms()
    {
        // Arrange
        var entrance = CreateRoom(1, "Entrance");
        var hallway = CreateRoom(2, "Hallway");
        var disconnectedRoom = CreateRoom(3, "Disconnected Room");

        entrance.North = hallway;
        entrance.NorthId = hallway.Id;

        hallway.South = entrance;
        hallway.SouthId = entrance.Id;

        var rooms = new List<Room>
        {
            entrance,
            hallway,
            disconnectedRoom
        };

        SetupChoices(1, 0);

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(rooms);

        _input.Setup(i => i.Viewer(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                "",
                null))
            .Returns((List<Room> available, Func<Room, string> formatter,
                string prompt, Func<Room, ConsoleColor>? color) =>
            {
                Assert.AreEqual(3, available.Count);
                Assert.IsTrue(available.Contains(disconnectedRoom));
                return null;
            });

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("Rooms found: 3");

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);

        VerifyViewer(rooms);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Map Navigation Tests

    [TestMethod]
    public void RoomMainMenu_ViewMap_EntranceExists_TraversesMap()
    {
        // Arrange
        var entrance = CreateRoom(1, "Entrance");
        var hallway = CreateRoom(2, "Hallway");

        entrance.North = hallway;
        hallway.South = entrance;

        SetupChoices(2, 0);

        _dao.Setup(d => d.GetEntrance()).Returns(entrance);
        _mapManager.Setup(m => m.TraverseMap(entrance));

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== Room Map ===");

        _dao.Verify(d => d.GetEntrance(), Times.Once);
        _mapManager.Verify(m => m.TraverseMap(entrance), Times.Once);

        VerifyNoRoomCollectionQueries();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMap_OnlyEntranceExists_TraversesMap()
    {
        // Arrange
        var entrance = CreateRoom(1, "Entrance");

        SetupChoices(2, 0);

        _dao.Setup(d => d.GetEntrance()).Returns(entrance);
        _mapManager.Setup(m => m.TraverseMap(entrance));

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== Room Map ===");

        _dao.Verify(d => d.GetEntrance(), Times.Once);
        _mapManager.Verify(m => m.TraverseMap(entrance), Times.Once);

        VerifyNoRoomCollectionQueries();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMap_EntranceMissing_DisplaysErrorWithoutTraversingMap()
    {
        // Arrange
        SetupChoices(2, 0);

        _dao.Setup(d => d.GetEntrance())
            .Throws(new InvalidOperationException("Entrance room not found."));

        // Act
        _menu.RoomMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            "Unable to display map: Entrance room not found.",
            ConsoleColor.Red), Times.Once);

        _dao.Verify(d => d.GetEntrance(), Times.Once);

        _mapManager.Verify(m => m.TraverseMap(It.IsAny<Room>()), Times.Never);

        VerifyNoRoomCollectionQueries();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMap_MultipleTimes_RetrievesCurrentEntrance()
    {
        // Arrange
        var firstEntrance = CreateRoom(1, "Entrance");
        var secondEntrance = CreateRoom(1, "Entrance");
        var hallway = CreateRoom(2, "Hallway");

        secondEntrance.North = hallway;
        hallway.South = secondEntrance;

        SetupChoices(2, 2, 0);

        _dao.SetupSequence(d => d.GetEntrance())
            .Returns(firstEntrance)
            .Returns(secondEntrance)
            .Throws(new InvalidOperationException("Unexpected additional entrance query."));

        _mapManager.Setup(m => m.TraverseMap(firstEntrance));
        _mapManager.Setup(m => m.TraverseMap(secondEntrance));

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== Room Map ===", 2);

        _dao.Verify(d => d.GetEntrance(), Times.Exactly(2));

        _mapManager.Verify(m => m.TraverseMap(firstEntrance), Times.Once);
        _mapManager.Verify(m => m.TraverseMap(secondEntrance), Times.Once);

        VerifyNoRoomCollectionQueries();
        VerifyViewerNotCalled();
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMap_ExpectedFailure_AllowsRetry()
    {
        // Arrange
        var entrance = CreateRoom(1, "Entrance");

        SetupChoices(2, 2, 0);

        _dao.SetupSequence(d => d.GetEntrance())
            .Throws(new InvalidOperationException("Entrance room not found."))
            .Returns(entrance)
            .Throws(new InvalidOperationException("Unexpected additional entrance query."));

        _mapManager.Setup(m => m.TraverseMap(entrance));

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("Unable to display map: Entrance room not found.");
        VerifyMessage("=== Room Map ===");

        _dao.Verify(d => d.GetEntrance(), Times.Exactly(2));
        _mapManager.Verify(m => m.TraverseMap(entrance), Times.Once);

        VerifyNoRoomCollectionQueries();
        VerifyViewerNotCalled();
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Combined Navigation Tests

    [TestMethod]
    public void RoomMainMenu_BrowseThenViewMap_ExecutesBothActions()
    {
        // Arrange
        var rooms = CreateRooms();
        var entrance = rooms[0];

        SetupChoices(1, 2, 0);
        SetupViewer(rooms);

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(rooms);
        _dao.Setup(d => d.GetEntrance()).Returns(entrance);

        _mapManager.Setup(m => m.TraverseMap(entrance));

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== All Rooms ===");
        VerifyMessage($"Rooms found: {rooms.Count}");
        VerifyMessage("=== Room Map ===");

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);
        _dao.Verify(d => d.GetEntrance(), Times.Once);

        _mapManager.Verify(m => m.TraverseMap(entrance), Times.Once);

        VerifyViewer(rooms);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMapThenBrowse_ExecutesBothActions()
    {
        // Arrange
        var rooms = CreateRooms();
        var entrance = rooms[0];

        SetupChoices(2, 1, 0);
        SetupViewer(rooms);

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(rooms);
        _dao.Setup(d => d.GetEntrance()).Returns(entrance);

        _mapManager.Setup(m => m.TraverseMap(entrance));

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== Room Map ===");
        VerifyMessage("=== All Rooms ===");
        VerifyMessage($"Rooms found: {rooms.Count}");

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);
        _dao.Verify(d => d.GetEntrance(), Times.Once);

        _mapManager.Verify(m => m.TraverseMap(entrance), Times.Once);

        VerifyViewer(rooms);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMapUnavailableThenBrowse_DisplaysRooms()
    {
        // Arrange
        var rooms = new List<Room>
        {
            CreateRoom(2, "Hallway"),
            CreateRoom(3, "Treasure Room")
        };

        SetupChoices(2, 1, 0);
        SetupViewer(rooms);

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(rooms);

        _dao.Setup(d => d.GetEntrance())
            .Throws(new InvalidOperationException("Entrance room not found."));

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("Unable to display map: Entrance room not found.");
        VerifyMessage("=== All Rooms ===");
        VerifyMessage("Rooms found: 2");

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);
        _dao.Verify(d => d.GetEntrance(), Times.Once);

        _mapManager.Verify(m => m.TraverseMap(It.IsAny<Room>()), Times.Never);

        VerifyViewer(rooms);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Exception Handling Tests

    [TestMethod]
    public void RoomMainMenu_BrowseDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(1);

        var expectedException = new InvalidOperationException("Database unavailable.");

        _dao.Setup(d => d.GetRoomsForAdministration()).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _menu.RoomMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMapEntranceQueryFailure_DisplaysErrorAndReturnsToMenu()
    {
        // Arrange
        SetupChoices(2, 0);

        _dao.Setup(d => d.GetEntrance())
            .Throws(new InvalidOperationException("Entrance query failed."));

        // Act
        _menu.RoomMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            "Unable to display map: Entrance query failed.",
            ConsoleColor.Red), Times.Once);

        _dao.Verify(d => d.GetEntrance(), Times.Once);

        _mapManager.Verify(m => m.TraverseMap(It.IsAny<Room>()), Times.Never);

        VerifyNoRoomCollectionQueries();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMapTraversalFailure_DisplaysErrorAndReturnsToMenu()
    {
        // Arrange
        var entrance = CreateRoom(1, "Entrance");

        SetupChoices(2, 0);

        _dao.Setup(d => d.GetEntrance()).Returns(entrance);

        _mapManager.Setup(m => m.TraverseMap(entrance))
            .Throws(new InvalidOperationException("Map traversal failed."));

        // Act
        _menu.RoomMainMenu();

        // Assert
        VerifyMessage("=== Room Map ===");

        _output.Verify(o => o.WriteLine(
            "Unable to display map: Map traversal failed.",
            ConsoleColor.Red), Times.Once);

        _dao.Verify(d => d.GetEntrance(), Times.Once);
        _mapManager.Verify(m => m.TraverseMap(entrance), Times.Once);

        VerifyNoRoomCollectionQueries();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMapUnexpectedEntranceQueryFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(2);

        var expectedException = new ApplicationException("Unexpected entrance query failure.");

        _dao.Setup(d => d.GetEntrance()).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<ApplicationException>(() => _menu.RoomMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _dao.Verify(d => d.GetEntrance(), Times.Once);

        _mapManager.Verify(m => m.TraverseMap(It.IsAny<Room>()), Times.Never);

        VerifyNoRoomCollectionQueries();
        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void RoomMainMenu_ViewMapUnexpectedTraversalFailure_PropagatesException()
    {
        // Arrange
        var entrance = CreateRoom(1, "Entrance");
        var expectedException = new ApplicationException("Unexpected map traversal failure.");

        SetupChoices(2);

        _dao.Setup(d => d.GetEntrance()).Returns(entrance);
        _mapManager.Setup(m => m.TraverseMap(entrance)).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<ApplicationException>(() => _menu.RoomMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _dao.Verify(d => d.GetEntrance(), Times.Once);
        _mapManager.Verify(m => m.TraverseMap(entrance), Times.Once);

        VerifyNoRoomCollectionQueries();
        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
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

    private void VerifyChoices(int count) =>
        _input.Verify(i => i.ReadMenuChoice(4, true), Times.Exactly(count));

    private void SetupViewer(List<Room> rooms) =>
        _input.Setup(i => i.Viewer(
                rooms,
                It.IsAny<Func<Room, string>>(),
                "",
                null))
            .Returns((Room?)null);

    private void VerifyViewer(List<Room> rooms) =>
        _input.Verify(i => i.Viewer(
            rooms,
            It.IsAny<Func<Room, string>>(),
            "",
            null), Times.Once);

    private void VerifyViewerNotCalled() =>
        _input.Verify(i => i.Viewer(
            It.IsAny<List<Room>>(),
            It.IsAny<Func<Room, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Room, ConsoleColor>?>()), Times.Never);

    private void VerifyNoRoomCollectionQueries()
    {
        _dao.Verify(d => d.GetAllRooms(), Times.Never);
        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Never);
    }

    private void VerifyMenuHeading(int count) =>
        _output.Verify(o => o.WriteLine(
            "\n=== Room Management ===",
            ConsoleColor.Cyan), Times.Exactly(count));

    private void VerifyMessage(string expected, int count = 1) =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.Exactly(count));

    private void VerifyNoUnexpectedCalls()
    {
        _input.VerifyNoOtherCalls();
        _dao.VerifyNoOtherCalls();
        _mapManager.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
    }

    private static Room CreateRoom(int id, string name) => new()
    {
        Id = id,
        Name = name,
        Description = $"Description for {name}."
    };

    private static List<Room> CreateRooms() =>
    [
        CreateRoom(1, "Entrance"),
        CreateRoom(2, "Hallway"),
        CreateRoom(3, "Treasure Room")
    ];

    #endregion
}