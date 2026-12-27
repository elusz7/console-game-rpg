using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Entities;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Managers;

[TestClass]
public class MapManagerTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private MapManager _manager = null!;

    private const int GridRows = 9;
    private const int GridCols = 9;
    private const int CellWidth = 8;
    private const int CenterRow = 4;
    private const int CenterCol = 4;

    private const string Controls = "Arrow keys to browse. Press 0 or Esc to return.";
    private const string NoCurrentRoom = "No current room is available to display.";

    private readonly List<RenderedText> _pendingCells = [];
    private readonly List<RenderedText> _pendingMessages = [];
    private readonly List<RenderedFrame> _frames = [];

    private int _pendingRowCount;

    private sealed record RenderedText(string Text, ConsoleColor Color);

    private sealed record RenderedFrame(
        RenderedText[] Cells,
        RenderedText[] Messages,
        int RowCount);

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();

        _pendingCells.Clear();
        _pendingMessages.Clear();
        _frames.Clear();
        _pendingRowCount = 0;

        _output.Setup(o => o.Write(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((text, color) =>
                _pendingCells.Add(new RenderedText(text, color)));

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((text, color) =>
                _pendingMessages.Add(new RenderedText(text, color)));

        _output.Setup(o => o.WriteLine())
            .Callback(() => _pendingRowCount++);

        _output.Setup(o => o.Display())
            .Callback(CaptureFrame);

        _output.Setup(o => o.Clear())
            .Callback(ClearPendingOutput);

        _manager = new MapManager(_output.Object, _input.Object);
    }

    #region Constructor and Current Room Validation

    [DataTestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new MapManager(
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "inputManager" ? null! : _input.Object));

        // Assert
        Assert.AreEqual(parameter, exception.ParamName);
    }

    [TestMethod]
    public void UpdateCurrentRoom_NullRoom_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(
            () => _manager.UpdateCurrentRoom(null!));

        Assert.AreEqual("currentRoom", exception.ParamName);

        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TraverseMap_NullRoom_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(
            () => _manager.TraverseMap(null!));

        Assert.AreEqual("currentRoom", exception.ParamName);

        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayMap_NoCurrentRoom_DisplaysContextualMessage()
    {
        // Act
        _manager.DisplayMap();

        // Assert
        Assert.AreEqual(1, _frames.Count);
        Assert.AreEqual(0, _frames[0].Cells.Length);

        VerifyMessage(NoCurrentRoom, ConsoleColor.Yellow);

        _output.Verify(o => o.Display(), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UpdateCurrentRoom_ValidRoom_DoesNotRenderImmediately()
    {
        // Arrange
        var room = CreateRoom("Entrance");

        // Act
        _manager.UpdateCurrentRoom(room);

        // Assert
        Assert.AreEqual(0, _frames.Count);

        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void UpdateCurrentRoom_NullRoom_PreservesPreviouslyAssignedRoom()
    {
        // Arrange
        var room = CreateRoom("Entrance");
        _manager.UpdateCurrentRoom(room);

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => _manager.UpdateCurrentRoom(null!));

        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, CenterRow, CenterCol, "[Entra]*", ConsoleColor.Green);
        AssertMessage(frame, "\nCurrent room: Entrance", ConsoleColor.Cyan);

        _input.VerifyNoOtherCalls();
    }

    #endregion

    #region Room Name Formatting

    [DataTestMethod]
    [DataRow("A", "[A    ]*")]
    [DataRow("Den", "[Den  ]*")]
    [DataRow("Cave", "[Cave ]*")]
    [DataRow("Vault", "[Vault]*")]
    [DataRow("Entrance", "[Entra]*")]
    [DataRow("Treasure Room", "[Treas]*")]
    public void DisplayMap_CurrentRoomName_FormatsSafely(string name, string expected)
    {
        // Arrange
        _manager.UpdateCurrentRoom(CreateRoom(name));

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, CenterRow, CenterCol, expected, ConsoleColor.Green);
        AssertMessage(frame, $"\nCurrent room: {name}", ConsoleColor.Cyan);

        AssertSingleCurrentRoomMarker(frame);

        _input.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t")]
    public void DisplayMap_UnnamedRoom_DisplaysFallbackName(string? name)
    {
        // Arrange
        var room = CreateRoom("Temporary");
        room.Name = name!;

        _manager.UpdateCurrentRoom(room);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, CenterRow, CenterCol, "[(unna]*", ConsoleColor.Green);
        AssertMessage(frame, "\nCurrent room: (unnamed room)", ConsoleColor.Cyan);

        AssertSingleCurrentRoomMarker(frame);
    }

    [TestMethod]
    public void DisplayMap_AdjacentRoomsWithDifferentNameLengths_UsesConsistentCellWidths()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");

        Connect(entrance, CreateRoom("A"), "North");
        Connect(entrance, CreateRoom("Den"), "South");
        Connect(entrance, CreateRoom("Vault"), "East");
        Connect(entrance, CreateRoom("Treasure Room"), "West");

        _manager.UpdateCurrentRoom(entrance);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frame, 2, 4, "[A    ] ");
        AssertCell(frame, 6, 4, "[Den  ] ");
        AssertCell(frame, 4, 6, "[Vault] ");
        AssertCell(frame, 4, 2, "[Treas] ");

        Assert.AreEqual(5, RoomCells(frame).Length);

        Assert.IsTrue(frame.Cells.All(cell => cell.Text.Length == CellWidth));

        AssertSingleCurrentRoomMarker(frame);
    }

    [TestMethod]
    public void DisplayMap_LongRoomName_AbbreviatesCellButDisplaysCompleteHeading()
    {
        // Arrange
        var name = "The Forgotten Chamber Beneath the Ancient Temple";

        _manager.UpdateCurrentRoom(CreateRoom(name));

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, CenterRow, CenterCol, "[The F]*", ConsoleColor.Green);
        AssertMessage(frame, $"\nCurrent room: {name}", ConsoleColor.Cyan);
    }

    #endregion

    #region Current Room Identity and Accessibility

    [TestMethod]
    public void DisplayMap_RoomsWithIdenticalPrefixes_HighlightsOnlyActualCurrentRoom()
    {
        // Arrange
        var current = CreateRoom("North Hall");
        var neighbor = CreateRoom("North Tower");

        Connect(current, neighbor, "North");

        _manager.UpdateCurrentRoom(current);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, 4, 4, "[North]*", ConsoleColor.Green);
        AssertCell(frame, 2, 4, "[North] ", ConsoleColor.White);

        AssertSingleCurrentRoomMarker(frame);
    }

    [TestMethod]
    public void DisplayMap_RoomsWithIdenticalNames_HighlightsOnlyActualCurrentRoom()
    {
        // Arrange
        var current = CreateRoom("Hall");
        var neighbor = CreateRoom("Hall");

        Assert.AreNotSame(current, neighbor);

        Connect(current, neighbor, "East");

        _manager.UpdateCurrentRoom(current);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, 4, 4, "[Hall ]*", ConsoleColor.Green);
        AssertCell(frame, 4, 6, "[Hall ] ", ConsoleColor.White);

        Assert.AreEqual(2, RoomCells(frame).Length);
        AssertSingleCurrentRoomMarker(frame);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(42)]
    public void DisplayMap_RoomsWithIdenticalIds_UsesReferenceIdentity(int id)
    {
        // Arrange
        var current = CreateRoom("Center", id);
        var north = CreateRoom("North", id);
        var south = CreateRoom("South", id);

        Connect(current, north, "North");
        Connect(current, south, "South");

        _manager.UpdateCurrentRoom(current);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, 4, 4, "[Cente]*", ConsoleColor.Green);
        AssertCell(frame, 2, 4, "[North] ");
        AssertCell(frame, 6, 4, "[South] ");

        Assert.AreEqual(3, RoomCells(frame).Length);
        AssertSingleCurrentRoomMarker(frame);
    }

    [TestMethod]
    public void DisplayMap_CurrentRoom_HasNonColorMarkerAndLegend()
    {
        // Arrange
        _manager.UpdateCurrentRoom(CreateRoom("Entrance"));

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        Assert.AreEqual("[Entra]*", CellAt(frame, 4, 4).Text);
        AssertMessage(frame, "* Current room", ConsoleColor.White);

        AssertSingleCurrentRoomMarker(frame);
    }

    [TestMethod]
    public void DisplayMap_CurrentRoomChanged_MovesMarkerToNewRoom()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");

        Connect(entrance, hall, "North");

        _manager.UpdateCurrentRoom(entrance);
        _manager.DisplayMap();

        // Act
        _manager.UpdateCurrentRoom(hall);
        _manager.DisplayMap();

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(2, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[0], 2, 4, "[Hall ] ");

        AssertCell(frames[1], 4, 4, "[Hall ]*", ConsoleColor.Green);
        AssertCell(frames[1], 6, 4, "[Entra] ");

        AssertSingleCurrentRoomMarker(frames[0]);
        AssertSingleCurrentRoomMarker(frames[1]);
    }

    #endregion

    #region Map Layout and Connections

    [TestMethod]
    public void DisplayMap_IsolatedRoom_RendersCenteredRoomAndEmptySurroundings()
    {
        // Arrange
        _manager.UpdateCurrentRoom(CreateRoom("Entrance"));

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        Assert.AreEqual(GridRows * GridCols, frame.Cells.Length);
        Assert.AreEqual(GridRows, frame.RowCount);

        AssertCell(frame, CenterRow, CenterCol, "[Entra]*", ConsoleColor.Green);

        Assert.AreEqual(1, RoomCells(frame).Length);
        Assert.AreEqual(80, frame.Cells.Count(cell => string.IsNullOrWhiteSpace(cell.Text)));

        AssertSingleCurrentRoomMarker(frame);
    }

    [TestMethod]
    public void DisplayMap_FourConnectedRooms_RendersCorrectDirectionalPositions()
    {
        // Arrange
        var center = CreateRoom("Center");

        Connect(center, CreateRoom("North"), "North");
        Connect(center, CreateRoom("South"), "South");
        Connect(center, CreateRoom("East"), "East");
        Connect(center, CreateRoom("West"), "West");

        _manager.UpdateCurrentRoom(center);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, 4, 4, "[Cente]*", ConsoleColor.Green);
        AssertCell(frame, 2, 4, "[North] ");
        AssertCell(frame, 6, 4, "[South] ");
        AssertCell(frame, 4, 6, "[East ] ");
        AssertCell(frame, 4, 2, "[West ] ");

        AssertCell(frame, 3, 4, "   |    ");
        AssertCell(frame, 5, 4, "   |    ");
        AssertCell(frame, 4, 5, "  ----  ");
        AssertCell(frame, 4, 3, "  ----  ");

        Assert.AreEqual(5, RoomCells(frame).Length);
        AssertSingleCurrentRoomMarker(frame);
    }

    [DataTestMethod]
    [DataRow("North", 0, 4, 1, 4)]
    [DataRow("South", 8, 4, 7, 4)]
    [DataRow("East", 4, 8, 4, 7)]
    [DataRow("West", 4, 0, 4, 1)]
    public void DisplayMap_ViewportBoundary_DisplaysTwoRoomsInEveryDirection(
        string direction, int boundaryRow, int boundaryCol, int connectorRow, int connectorCol)
    {
        // Arrange
        var center = CreateRoom("Center");
        var first = CreateRoom("First");
        var second = CreateRoom("Outer");
        var outside = CreateRoom("Outside");

        Connect(center, first, direction);
        Connect(first, second, direction);
        Connect(second, outside, direction);

        _manager.UpdateCurrentRoom(center);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, boundaryRow, boundaryCol, "[Outer] ");

        var expectedConnector = direction is "North" or "South"
            ? "   |    "
            : "  ----  ";

        AssertCell(frame, connectorRow, connectorCol, expectedConnector);

        Assert.AreEqual(3, RoomCells(frame).Length);

        Assert.IsFalse(frame.Cells.Any(cell =>
            cell.Text.Contains("[Outsi]", StringComparison.Ordinal)));

        AssertSingleCurrentRoomMarker(frame);

        // Rendering must not remove connections outside the viewport.
        Assert.AreSame(outside, GetNeighbor(second, direction));
        Assert.AreSame(second, GetNeighbor(outside, ReverseDirection(direction)));
    }

    [TestMethod]
    public void DisplayMap_CircularConnections_RendersEachRoomExactlyOnce()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var north = CreateRoom("North");
        var east = CreateRoom("East");
        var corner = CreateRoom("Corner");

        Connect(entrance, north, "North");
        Connect(entrance, east, "East");
        Connect(north, corner, "East");
        Connect(east, corner, "North");

        _manager.UpdateCurrentRoom(entrance);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        Assert.AreEqual(4, RoomCells(frame).Length);

        AssertCell(frame, 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frame, 2, 4, "[North] ");
        AssertCell(frame, 4, 6, "[East ] ");
        AssertCell(frame, 2, 6, "[Corne] ");

        AssertCell(frame, 3, 4, "   |    ");
        AssertCell(frame, 4, 5, "  ----  ");
        AssertCell(frame, 2, 5, "  ----  ");
        AssertCell(frame, 3, 6, "   |    ");

        AssertSingleCurrentRoomMarker(frame);
    }

    [TestMethod]
    public void DisplayMap_MultiplePathsToSameRoom_DoesNotDuplicateRoom()
    {
        // Arrange
        var center = CreateRoom("Center");
        var north = CreateRoom("North");
        var east = CreateRoom("East");
        var shared = CreateRoom("Shared");

        Connect(center, north, "North");
        Connect(center, east, "East");
        Connect(north, shared, "East");
        Connect(east, shared, "North");

        _manager.UpdateCurrentRoom(center);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        Assert.AreEqual(1, RoomCells(frame).Count(cell => cell.Text == "[Share] "));
        Assert.AreEqual(4, RoomCells(frame).Length);

        AssertCell(frame, 2, 6, "[Share] ");
    }

    [TestMethod]
    public void DisplayMap_ConflictingRoomCoordinates_DoesNotOverwritePlacedRoom()
    {
        // Arrange
        var center = CreateRoom("Center");
        var north = CreateRoom("North");
        var east = CreateRoom("East");
        var first = CreateRoom("First");
        var conflict = CreateRoom("Conflict");

        Connect(center, north, "North");
        Connect(center, east, "East");

        // These distinct rooms occupy the same logical map coordinate.
        Connect(north, first, "East");
        Connect(east, conflict, "North");

        _manager.UpdateCurrentRoom(center);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, 2, 6, "[First] ");
        Assert.IsFalse(RoomCells(frame).Any(cell => cell.Text == "[Confl] "));

        // Do not draw a connection to the skipped conflicting room.
        AssertCell(frame, 3, 6, new string(' ', CellWidth));

        Assert.AreEqual(4, RoomCells(frame).Length);
        AssertSingleCurrentRoomMarker(frame);

        // The display must not attempt to repair the actual graph.
        Assert.AreSame(first, north.East);
        Assert.AreSame(conflict, east.North);
        Assert.AreSame(east, conflict.South);
    }

    [TestMethod]
    public void DisplayMap_SelfReferencingRoom_DoesNotDuplicateRoomOrDrawInvalidConnection()
    {
        // Arrange
        var room = CreateRoom("Center");

        room.North = room;

        _manager.UpdateCurrentRoom(room);

        // Act
        _manager.DisplayMap();

        // Assert
        var frame = SingleMapFrame();

        Assert.AreEqual(1, RoomCells(frame).Length);
        AssertCell(frame, 4, 4, "[Cente]*", ConsoleColor.Green);
        AssertCell(frame, 3, 4, new string(' ', CellWidth));

        Assert.AreSame(room, room.North);
        AssertSingleCurrentRoomMarker(frame);
    }

    [TestMethod]
    public void DisplayMap_DisconnectedRoomChange_DoesNotRetainPreviousMapContents()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");

        Connect(entrance, hall, "East");

        _manager.UpdateCurrentRoom(entrance);
        _manager.DisplayMap();

        var disconnected = CreateRoom("Vault");

        // Act
        _manager.UpdateCurrentRoom(disconnected);
        _manager.DisplayMap();

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(2, frames.Length);
        Assert.AreEqual(2, RoomCells(frames[0]).Length);
        Assert.AreEqual(1, RoomCells(frames[1]).Length);

        AssertCell(frames[1], 4, 4, "[Vault]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 5, new string(' ', CellWidth));
        AssertCell(frames[1], 4, 6, new string(' ', CellWidth));

        AssertSingleCurrentRoomMarker(frames[1]);
    }

    [TestMethod]
    public void DisplayMap_RepeatedRendering_ProducesIdenticalOutput()
    {
        // Arrange
        var center = CreateRoom("Center");

        Connect(center, CreateRoom("North"), "North");
        Connect(center, CreateRoom("East"), "East");

        _manager.UpdateCurrentRoom(center);

        // Act
        _manager.DisplayMap();
        _manager.DisplayMap();

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(2, frames.Length);

        CollectionAssert.AreEqual(frames[0].Cells, frames[1].Cells);
        CollectionAssert.AreEqual(frames[0].Messages, frames[1].Messages);

        Assert.AreEqual(frames[0].RowCount, frames[1].RowCount);

        _output.Verify(o => o.Display(), Times.Exactly(2));
        _input.VerifyNoOtherCalls();
    }

    #endregion

    #region Map Traversal and Exit Controls

    [DataTestMethod]
    [DataRow(ConsoleKey.D0, '0')]
    [DataRow(ConsoleKey.NumPad0, '0')]
    [DataRow(ConsoleKey.Escape, '\u001b')]
    public void TraverseMap_ExitKey_ReturnsWithoutAdditionalInput(ConsoleKey key, char character)
    {
        // Arrange
        var room = CreateRoom("Entrance");

        SetupKeys(new ConsoleKeyInfo(character, key, false, false, false));

        // Act
        _manager.TraverseMap(room);

        // Assert
        var frame = SingleMapFrame();

        AssertCell(frame, 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertMessage(frame, "\nViewing room: Entrance", ConsoleColor.Cyan);
        AssertMessage(frame, "* Viewed room", ConsoleColor.White);
        AssertMessage(frame, $"\n{Controls}", ConsoleColor.Cyan);

        _output.Verify(o => o.Clear(), Times.Exactly(2));
        _output.Verify(o => o.Display(), Times.Once);

        VerifyKeyReads(1);
    }

    [DataTestMethod]
    [DataRow(ConsoleKey.UpArrow, "North")]
    [DataRow(ConsoleKey.DownArrow, "South")]
    [DataRow(ConsoleKey.LeftArrow, "West")]
    [DataRow(ConsoleKey.RightArrow, "East")]
    public void TraverseMap_AvailableDirection_CentersMapOnDestination(
        ConsoleKey key, string direction)
    {
        // Arrange
        var start = CreateRoom("Entrance");
        var destination = CreateRoom("Vault");

        Connect(start, destination, direction);

        SetupKeys(Key(key), ExitKey());

        // Act
        _manager.TraverseMap(start);

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(2, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Vault]*", ConsoleColor.Green);

        AssertMessage(frames[0], "\nViewing room: Entrance", ConsoleColor.Cyan);
        AssertMessage(frames[1], "\nViewing room: Vault", ConsoleColor.Cyan);

        AssertSingleCurrentRoomMarker(frames[0]);
        AssertSingleCurrentRoomMarker(frames[1]);

        _output.Verify(o => o.Clear(), Times.Exactly(3));
        _output.Verify(o => o.Display(), Times.Exactly(2));

        VerifyKeyReads(2);
    }

    [DataTestMethod]
    [DataRow(ConsoleKey.UpArrow, "North")]
    [DataRow(ConsoleKey.DownArrow, "South")]
    [DataRow(ConsoleKey.LeftArrow, "West")]
    [DataRow(ConsoleKey.RightArrow, "East")]
    public void TraverseMap_UnavailableDirection_DisplaysFeedbackWithoutMoving(
        ConsoleKey key, string direction)
    {
        // Arrange
        var start = CreateRoom("Entrance");

        SetupKeys(Key(key), ExitKey());

        // Act
        _manager.TraverseMap(start);

        // Assert
        Assert.AreEqual(1, MapFrames().Length);

        AssertCell(SingleMapFrame(), 4, 4, "[Entra]*", ConsoleColor.Green);

        VerifyMessage($"No room to the {direction}.", ConsoleColor.Yellow);

        // No redraw or movement occurred.
        _output.Verify(o => o.Clear(), Times.Exactly(2));
        _output.Verify(o => o.Display(), Times.Exactly(2));

        VerifyKeyReads(2);
    }

    [TestMethod]
    public void TraverseMap_MultipleMoves_UsesCurrentViewedRoomForNavigation()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");
        var vault = CreateRoom("Vault");

        Connect(entrance, hall, "North");
        Connect(hall, vault, "East");

        SetupKeys(Key(ConsoleKey.UpArrow), Key(ConsoleKey.RightArrow), ExitKey());

        // Act
        _manager.TraverseMap(entrance);

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(3, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Hall ]*", ConsoleColor.Green);
        AssertCell(frames[2], 4, 4, "[Vault]*", ConsoleColor.Green);

        CollectionAssert.AreEqual(
            new[]
            {
                "\nViewing room: Entrance",
                "\nViewing room: Hall",
                "\nViewing room: Vault"
            },
            ViewingRoomHeadings());

        VerifyKeyReads(3);
    }

    [TestMethod]
    public void TraverseMap_ReverseDirection_ReturnsToPreviouslyViewedRoom()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");

        Connect(entrance, hall, "North");

        SetupKeys(Key(ConsoleKey.UpArrow), Key(ConsoleKey.DownArrow), ExitKey());

        // Act
        _manager.TraverseMap(entrance);

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(3, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Hall ]*", ConsoleColor.Green);
        AssertCell(frames[2], 4, 4, "[Entra]*", ConsoleColor.Green);

        CollectionAssert.AreEqual(frames[0].Cells, frames[2].Cells);

        VerifyKeyReads(3);
    }

    [TestMethod]
    public void TraverseMap_UnavailableDirectionThenValidDirection_ContinuesBrowsing()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");

        Connect(entrance, hall, "East");

        SetupKeys(Key(ConsoleKey.UpArrow), Key(ConsoleKey.RightArrow), ExitKey());

        // Act
        _manager.TraverseMap(entrance);

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(2, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Hall ]*", ConsoleColor.Green);

        VerifyMessage("No room to the North.", ConsoleColor.Yellow);

        VerifyKeyReads(3);
    }

    [TestMethod]
    public void TraverseMap_UnavailableDirectionAfterMovement_RemainsAtNewLocation()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");
        var vault = CreateRoom("Vault");

        Connect(entrance, hall, "North");
        Connect(hall, vault, "East");

        SetupKeys(
            Key(ConsoleKey.UpArrow),
            Key(ConsoleKey.UpArrow),
            Key(ConsoleKey.RightArrow),
            ExitKey());

        // Act
        _manager.TraverseMap(entrance);

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(3, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Hall ]*", ConsoleColor.Green);
        AssertCell(frames[2], 4, 4, "[Vault]*", ConsoleColor.Green);

        VerifyMessage("No room to the North.", ConsoleColor.Yellow);

        VerifyKeyReads(4);
    }

    [DataTestMethod]
    [DataRow(ConsoleKey.Enter, '\r')]
    [DataRow(ConsoleKey.Spacebar, ' ')]
    [DataRow(ConsoleKey.X, 'x')]
    [DataRow(ConsoleKey.D1, '1')]
    [DataRow(ConsoleKey.Backspace, '\b')]
    public void TraverseMap_InvalidKey_DisplaysControlsAndDoesNotExit(
        ConsoleKey key, char character)
    {
        // Arrange
        var start = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");

        Connect(start, hall, "East");

        SetupKeys(
            new ConsoleKeyInfo(character, key, false, false, false),
            Key(ConsoleKey.RightArrow),
            ExitKey());

        // Act
        _manager.TraverseMap(start);

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(2, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Hall ]*", ConsoleColor.Green);

        VerifyMessage($"Invalid map navigation input. {Controls}", ConsoleColor.Yellow);

        VerifyKeyReads(3);
    }

    [TestMethod]
    public void TraverseMap_MultipleInvalidInputs_ContinuesUntilExplicitExit()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");

        SetupKeys(
            new ConsoleKeyInfo('x', ConsoleKey.X, false, false, false),
            new ConsoleKeyInfo('1', ConsoleKey.D1, false, false, false),
            Key(ConsoleKey.UpArrow),
            ExitKey());

        // Act
        _manager.TraverseMap(entrance);

        // Assert
        Assert.AreEqual(1, MapFrames().Length);

        VerifyMessage($"Invalid map navigation input. {Controls}", ConsoleColor.Yellow, 2);
        VerifyMessage("No room to the North.", ConsoleColor.Yellow);

        VerifyKeyReads(4);
    }

    [TestMethod]
    public void TraverseMap_Redraw_DisplaysConsistentNavigationControls()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");

        Connect(entrance, hall, "North");

        SetupKeys(Key(ConsoleKey.UpArrow), Key(ConsoleKey.DownArrow), ExitKey());

        // Act
        _manager.TraverseMap(entrance);

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(3, frames.Length);

        foreach (var frame in frames)
        {
            AssertMessage(frame, $"\n{Controls}", ConsoleColor.Cyan);
            AssertMessage(frame, "* Viewed room", ConsoleColor.White);
            AssertSingleCurrentRoomMarker(frame);
        }

        VerifyMessage($"\n{Controls}", ConsoleColor.Cyan, 3);

        VerifyKeyReads(3);
    }

    [TestMethod]
    public void TraverseMap_CanBrowseBeyondOriginalViewport()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var first = CreateRoom("First");
        var second = CreateRoom("Second");
        var third = CreateRoom("Third");

        Connect(entrance, first, "North");
        Connect(first, second, "North");
        Connect(second, third, "North");

        SetupKeys(
            Key(ConsoleKey.UpArrow),
            Key(ConsoleKey.UpArrow),
            Key(ConsoleKey.UpArrow),
            ExitKey());

        // Act
        _manager.TraverseMap(entrance);

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(4, frames.Length);

        Assert.IsFalse(RoomCells(frames[0]).Any(cell =>
            cell.Text.StartsWith("[Third]", StringComparison.Ordinal)));

        AssertCell(frames[3], 4, 4, "[Third]*", ConsoleColor.Green);

        VerifyKeyReads(4);
    }

    #endregion

    #region Browsing State Isolation

    [DataTestMethod]
    [DataRow(ConsoleKey.D0, '0')]
    [DataRow(ConsoleKey.Escape, '\u001b')]
    public void TraverseMap_MovementThenExit_PreservesGameplayCurrentRoom(
        ConsoleKey exit, char character)
    {
        // Arrange
        var gameplayRoom = CreateRoom("Entrance");
        var browsedRoom = CreateRoom("Vault");

        Connect(gameplayRoom, browsedRoom, "North");

        _manager.UpdateCurrentRoom(gameplayRoom);

        SetupKeys(
            Key(ConsoleKey.UpArrow),
            new ConsoleKeyInfo(character, exit, false, false, false));

        // Act
        _manager.TraverseMap(gameplayRoom);

        // Resume normal gameplay map rendering.
        _manager.DisplayMap();

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(3, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Vault]*", ConsoleColor.Green);
        AssertCell(frames[2], 4, 4, "[Entra]*", ConsoleColor.Green);

        AssertMessage(frames[1], "\nViewing room: Vault", ConsoleColor.Cyan);
        AssertMessage(frames[2], "\nCurrent room: Entrance", ConsoleColor.Cyan);

        AssertMessage(frames[2], "* Current room", ConsoleColor.White);

        VerifyKeyReads(2);
    }

    [TestMethod]
    public void TraverseMap_DifferentStartingRoom_DoesNotReplaceGameplayCurrentRoom()
    {
        // Arrange
        var gameplayRoom = CreateRoom("Dungeon");
        var browsingRoom = CreateRoom("Entrance");
        var neighbor = CreateRoom("Hall");

        Connect(browsingRoom, neighbor, "East");

        _manager.UpdateCurrentRoom(gameplayRoom);

        SetupKeys(Key(ConsoleKey.RightArrow), ExitKey());

        // Act
        _manager.TraverseMap(browsingRoom);
        _manager.DisplayMap();

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(3, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Hall ]*", ConsoleColor.Green);
        AssertCell(frames[2], 4, 4, "[Dunge]*", ConsoleColor.Green);

        AssertMessage(frames[2], "\nCurrent room: Dungeon", ConsoleColor.Cyan);

        VerifyKeyReads(2);
    }

    [TestMethod]
    public void TraverseMap_NoPreviouslyAssignedGameplayRoom_DoesNotInitializeGameplayLocation()
    {
        // Arrange
        var browsingRoom = CreateRoom("Entrance");
        SetupKeys(ExitKey());

        // Act
        _manager.TraverseMap(browsingRoom);
        _manager.DisplayMap();

        // Assert
        Assert.AreEqual(1, MapFrames().Length);

        VerifyMessage(NoCurrentRoom, ConsoleColor.Yellow);

        VerifyKeyReads(1);
    }

    [TestMethod]
    public void TraverseMap_ConsecutiveInvocations_StartAtSuppliedRoom()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");

        Connect(entrance, hall, "North");

        SetupKeys(
            Key(ConsoleKey.UpArrow),
            ExitKey(),
            ExitKey());

        // Act
        _manager.TraverseMap(entrance);
        _manager.TraverseMap(entrance);

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(3, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Hall ]*", ConsoleColor.Green);
        AssertCell(frames[2], 4, 4, "[Entra]*", ConsoleColor.Green);

        VerifyKeyReads(3);
    }

    [TestMethod]
    public void DisplayMap_Rendering_DoesNotModifyRoomConnectionsOrProperties()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var hall = CreateRoom("Hall", 2);
        var vault = CreateRoom("Vault", 3);

        Connect(entrance, hall, "North");
        Connect(hall, vault, "East");

        var rooms = new[] { entrance, hall, vault };
        var original = rooms.Select(Snapshot).ToArray();

        _manager.UpdateCurrentRoom(entrance);

        // Act
        _manager.DisplayMap();

        // Assert
        CollectionAssert.AreEqual(original, rooms.Select(Snapshot).ToArray());

        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TraverseMap_Browsing_DoesNotModifyRoomConnectionsOrProperties()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var hall = CreateRoom("Hall", 2);
        var vault = CreateRoom("Vault", 3);

        Connect(entrance, hall, "North");
        Connect(hall, vault, "East");

        var rooms = new[] { entrance, hall, vault };
        var original = rooms.Select(Snapshot).ToArray();

        SetupKeys(
            Key(ConsoleKey.UpArrow),
            Key(ConsoleKey.RightArrow),
            Key(ConsoleKey.LeftArrow),
            Key(ConsoleKey.DownArrow),
            ExitKey());

        // Act
        _manager.TraverseMap(entrance);

        // Assert
        CollectionAssert.AreEqual(original, rooms.Select(Snapshot).ToArray());

        VerifyKeyReads(5);
    }

    #endregion

    #region Exception Propagation

    [TestMethod]
    public void TraverseMap_InputFailure_PropagatesOriginalException()
    {
        // Arrange
        var room = CreateRoom("Entrance");
        var expected = new InvalidOperationException("Unable to read map input.");

        _input.Setup(i => i.ReadKey()).Throws(expected);

        // Act
        var actual = Assert.ThrowsException<InvalidOperationException>(
            () => _manager.TraverseMap(room));

        // Assert
        Assert.AreSame(expected, actual);

        Assert.AreEqual(1, MapFrames().Length);

        VerifyKeyReads(1);
    }

    [TestMethod]
    public void TraverseMap_InputFailureAfterMovement_PreservesGameplayLocation()
    {
        // Arrange
        var entrance = CreateRoom("Entrance");
        var hall = CreateRoom("Hall");

        Connect(entrance, hall, "North");

        _manager.UpdateCurrentRoom(entrance);

        var expected = new InvalidOperationException("Map input failed.");

        _input.SetupSequence(i => i.ReadKey())
            .Returns(Key(ConsoleKey.UpArrow))
            .Throws(expected);

        // Act
        var actual = Assert.ThrowsException<InvalidOperationException>(
            () => _manager.TraverseMap(entrance));

        Assert.AreSame(expected, actual);

        _manager.DisplayMap();

        // Assert
        var frames = MapFrames();

        Assert.AreEqual(3, frames.Length);

        AssertCell(frames[0], 4, 4, "[Entra]*", ConsoleColor.Green);
        AssertCell(frames[1], 4, 4, "[Hall ]*", ConsoleColor.Green);
        AssertCell(frames[2], 4, 4, "[Entra]*", ConsoleColor.Green);

        VerifyKeyReads(2);
    }

    #endregion

    #region Output Capture Helpers

    private void CaptureFrame()
    {
        _frames.Add(new RenderedFrame(
            _pendingCells.ToArray(),
            _pendingMessages.ToArray(),
            _pendingRowCount));

        ClearPendingOutput();
    }

    private void ClearPendingOutput()
    {
        _pendingCells.Clear();
        _pendingMessages.Clear();
        _pendingRowCount = 0;
    }

    private RenderedFrame[] MapFrames()
    {
        var frames = _frames.Where(frame => frame.Cells.Length > 0).ToArray();

        foreach (var frame in frames)
        {
            Assert.AreEqual(GridRows * GridCols, frame.Cells.Length);
            Assert.AreEqual(GridRows, frame.RowCount);

            Assert.IsTrue(frame.Cells.All(cell => cell.Text.Length == CellWidth),
                "Every map cell must use a consistent display width.");
        }

        return frames;
    }

    private RenderedFrame SingleMapFrame()
    {
        var frames = MapFrames();

        Assert.AreEqual(1, frames.Length);

        return frames.Single();
    }

    private static RenderedText CellAt(RenderedFrame frame, int row, int col)
    {
        Assert.IsTrue(row >= 0 && row < GridRows);
        Assert.IsTrue(col >= 0 && col < GridCols);

        return frame.Cells[row * GridCols + col];
    }

    private static RenderedText[] RoomCells(RenderedFrame frame) =>
        frame.Cells.Where(cell => cell.Text.StartsWith("[", StringComparison.Ordinal)).ToArray();

    private static void AssertCell(
        RenderedFrame frame, int row, int col, string expected, ConsoleColor color = ConsoleColor.White)
    {
        var cell = CellAt(frame, row, col);

        Assert.AreEqual(expected, cell.Text, $"Incorrect cell content at ({row}, {col}).");
        Assert.AreEqual(color, cell.Color, $"Incorrect cell color at ({row}, {col}).");
    }

    private static void AssertSingleCurrentRoomMarker(RenderedFrame frame)
    {
        var rooms = RoomCells(frame);

        var marked = rooms
            .Where(cell => cell.Text.EndsWith('*'))
            .ToArray();

        var highlighted = rooms
            .Where(cell => cell.Color == ConsoleColor.Green)
            .ToArray();

        Assert.AreEqual(1, marked.Length, "Exactly one room must have the current-room marker.");
        Assert.AreEqual(1, highlighted.Length, "Exactly one room must be highlighted.");
        Assert.AreEqual(marked.Single(), highlighted.Single());

        Assert.AreEqual(marked.Single(), CellAt(frame, CenterRow, CenterCol));
    }

    private static void AssertMessage(RenderedFrame frame, string message, ConsoleColor color)
    {
        Assert.IsTrue(frame.Messages.Any(entry =>
            entry.Text == message && entry.Color == color),
            $"Expected rendered message: '{message}'.");
    }

    private void VerifyMessage(
        string message, ConsoleColor color = ConsoleColor.White, int count = 1)
    {
        _output.Verify(o => o.WriteLine(message, color), Times.Exactly(count));
    }

    private string[] ViewingRoomHeadings() =>
        _frames.SelectMany(frame => frame.Messages)
            .Where(message => message.Text.StartsWith("\nViewing room:", StringComparison.Ordinal))
            .Select(message => message.Text)
            .ToArray();

    #endregion

    #region Input Helpers

    private void SetupKeys(params ConsoleKeyInfo[] keys)
    {
        var sequence = _input.SetupSequence(i => i.ReadKey());

        foreach (var key in keys)
            sequence.Returns(key);

        sequence.Throws(new InvalidOperationException("Unexpected additional map navigation input."));
    }

    private static ConsoleKeyInfo Key(ConsoleKey key) =>
        new('\0', key, false, false, false);

    private static ConsoleKeyInfo ExitKey() =>
        new('0', ConsoleKey.D0, false, false, false);

    private void VerifyKeyReads(int count)
    {
        _input.Verify(i => i.ReadKey(), Times.Exactly(count));
        _input.VerifyNoOtherCalls();
    }

    #endregion

    #region Room Graph Helpers

    private static Room CreateRoom(string name, int id = 0)
    {
        return new Room(name, $"Description for {name}.")
        {
            Id = id
        };
    }

    private static void Connect(Room from, Room to, string direction)
    {
        switch (direction)
        {
            case "North":
                from.North = to;
                to.South = from;
                break;

            case "South":
                from.South = to;
                to.North = from;
                break;

            case "East":
                from.East = to;
                to.West = from;
                break;

            case "West":
                from.West = to;
                to.East = from;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(direction));
        }
    }

    private static Room? GetNeighbor(Room room, string direction) => direction switch
    {
        "North" => room.North,
        "South" => room.South,
        "East" => room.East,
        "West" => room.West,
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };

    private static string ReverseDirection(string direction) => direction switch
    {
        "North" => "South",
        "South" => "North",
        "East" => "West",
        "West" => "East",
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };

    private static (
        int Id,
        string Name,
        string Description,
        bool IsCore,
        Room? North,
        Room? South,
        Room? East,
        Room? West,
        int? NorthId,
        int? SouthId,
        int? EastId,
        int? WestId) Snapshot(Room room)
    {
        return (
            room.Id,
            room.Name,
            room.Description,
            room.IsCore,
            room.North,
            room.South,
            room.East,
            room.West,
            room.NorthId,
            room.SouthId,
            room.EastId,
            room.WestId);
    }

    #endregion
}