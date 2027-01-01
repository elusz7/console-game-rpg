using ConsoleGame.Exceptions;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class RoomNavigationHelperTests
{
    private const string DirectionPrompt = "Select a direction to move";

    private Mock<IIoManager> _io = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IMapManager> _map = null!;
    private Mock<IPlayer> _player = null!;
    private Mock<Func<string, bool>> _move = null!;
    private RoomNavigationHelper _helper = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Room _south = null!;
    private Room _east = null!;
    private Room _west = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _map = new Mock<IMapManager>();
        _io = new Mock<IIoManager>(MockBehavior.Strict);
        _io.SetupGet(i => i.InputManager).Returns(_input.Object);
        _io.SetupGet(i => i.OutputManager).Returns(_output.Object);

        _player = new Mock<IPlayer>();
        _move = new Mock<Func<string, bool>>(MockBehavior.Strict);

        _entrance = new Room("Entrance", "The dungeon entrance.");
        _entrance.Visit();
        _north = new Room("North Room", "A room to the north.");
        _south = new Room("South Room", "A room to the south.");
        _east = new Room("East Room", "A room to the east.");
        _west = new Room("West Room", "A room to the west.");

        _entrance.North = _north;
        _entrance.South = _south;
        _entrance.East = _east;
        _entrance.West = _west;
        _north.South = _entrance;
        _south.North = _entrance;
        _east.West = _entrance;
        _west.East = _entrance;

        _player.SetupProperty(p => p.CurrentRoom, _entrance);
        _helper = new RoomNavigationHelper(_io.Object, _map.Object);
    }

    #region Constructor validation

    [TestMethod]
    [DataRow("ioManager")]
    [DataRow("mapManager")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => new RoomNavigationHelper(
            parameter == "ioManager" ? null! : _io.Object,
            parameter == "mapManager" ? null! : _map.Object));

        Assert.AreEqual(parameter, error.ParamName);
    }

    #endregion

    #region Current room display

    [TestMethod]
    public void DisplayCurrentRoom_NullRoom_ThrowsWithoutOutputOrMapUpdates()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => _helper.DisplayCurrentRoom(null!));

        Assert.AreEqual("room", error.ParamName);
        VerifyNoInteraction();
    }

    [TestMethod]
    public void DisplayCurrentRoom_UpdatesMapBeforeDisplayingRoomDetails()
    {
        var events = new List<string>();

        _map.Setup(m => m.UpdateCurrentRoom(_north)).Callback(() => events.Add("Update"));
        _map.Setup(m => m.DisplayMap()).Callback(() => events.Add("Map"));
        _output.Setup(o => o.WriteLine("You are now in North Room.", ConsoleColor.Cyan))
            .Callback(() => events.Add("Name"));
        _output.Setup(o => o.WriteLine("\tA room to the north.", ConsoleColor.DarkCyan))
            .Callback(() => events.Add("Description"));

        _helper.DisplayCurrentRoom(_north);

        CollectionAssert.AreEqual(new[] { "Update", "Map", "Name", "Description" }, events);
        VerifyRoomDisplay(_north);
        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayCurrentRoom_RepeatedCalls_DisplayEachRequestedRoom()
    {
        _helper.DisplayCurrentRoom(_entrance);
        _helper.DisplayCurrentRoom(_east);

        VerifyRoomDisplay(_entrance, verifyMapDisplay: false);
        VerifyRoomDisplay(_east, verifyMapDisplay: false);
        _map.Verify(m => m.DisplayMap(), Times.Exactly(2));
        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayCurrentRoom_MapUpdateThrows_PropagatesWithoutDisplayingRoom()
    {
        var error = new InvalidOperationException("Map update failed.");
        _map.Setup(m => m.UpdateCurrentRoom(_north)).Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _helper.DisplayCurrentRoom(_north)));

        _map.Verify(m => m.UpdateCurrentRoom(_north), Times.Once);
        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayCurrentRoom_MapDisplayThrows_PropagatesWithoutDisplayingRoomDetails()
    {
        var error = new InvalidOperationException("Map display failed.");
        _map.Setup(m => m.DisplayMap()).Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _helper.DisplayCurrentRoom(_north)));

        _map.Verify(m => m.UpdateCurrentRoom(_north), Times.Once);
        _map.Verify(m => m.DisplayMap(), Times.Once);
        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
    }

    #endregion

    #region Entrance display

    [TestMethod]
    [DataRow("Ariadne")]
    [DataRow("Unknown Merchant")]
    public void DisplayEntrance_WritesFountainAndMerchantDescriptionWithoutInteraction(string merchantName)
    {
        var events = new List<string>();
        const string fountain = "\tThere is a water fountain with a patch of moss next to it.";
        var merchant = $"\t{merchantName} is sitting across the fountain, examining something shiny.";

        _output.Setup(o => o.WriteLine(fountain, ConsoleColor.Cyan)).Callback(() => events.Add("Fountain"));
        _output.Setup(o => o.WriteLine(merchant, ConsoleColor.Cyan)).Callback(() => events.Add("Merchant"));

        _helper.DisplayEntrance(merchantName);

        CollectionAssert.AreEqual(new[] { "Fountain", "Merchant" }, events);
        _output.Verify(o => o.WriteLine(fountain, ConsoleColor.Cyan), Times.Once);
        _output.Verify(o => o.WriteLine(merchant, ConsoleColor.Cyan), Times.Once);
        _output.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    #endregion

    #region Movement validation and selection

    [TestMethod]
    public void TryMoveRoom_NullPlayer_ThrowsWithoutInteraction()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => _helper.TryMoveRoom(null!, _move.Object));

        Assert.AreEqual("player", error.ParamName);
        VerifyNoInteraction();
    }

    [TestMethod]
    public void TryMoveRoom_NullMovementCallback_ThrowsWithoutInteraction()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => _helper.TryMoveRoom(_player.Object, null!));

        Assert.AreEqual("changeCurrentRoom", error.ParamName);
        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        VerifyNoInteraction();
    }

    [TestMethod]
    public void TryMoveRoom_NoCurrentRoom_ThrowsWithoutInteraction()
    {
        _player.Object.CurrentRoom = null;

        var error = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreEqual("Current room is null.", error.Message);
        Assert.IsNull(_player.Object.CurrentRoom);
        VerifyNoInteraction();
    }

    [TestMethod]
    public void TryMoveRoom_NoAvailableExits_DisplaysFeedbackWithoutSelection()
    {
        var isolated = new Room("Isolated Room", "No exits.");
        _player.Object.CurrentRoom = isolated;

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(isolated, _player.Object.CurrentRoom);
        VerifyWarning("There are no available exits from this room.");
        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow("North")]
    [DataRow("South")]
    [DataRow("East")]
    [DataRow("West")]
    public void TryMoveRoom_ValidSelection_DelegatesSelectedDirectionExactlyOnce(string direction)
    {
        var expected = _entrance.GetConnections()[direction];

        Select((options, display) =>
        {
            CollectionAssert.AreEquivalent(new[] { "North", "South", "East", "West" }, options);
            CollectionAssert.AreEquivalent(new[]
            {
                "North - ???", "South - ???", "East - ???", "West - ???"
            }, options.Select(display).ToArray());

            return direction;
        });

        _move.Setup(m => m(direction)).Returns(() =>
        {
            Assert.AreSame(_entrance, _player.Object.CurrentRoom);
            _player.Object.CurrentRoom = expected;
            return true;
        });

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(expected, _player.Object.CurrentRoom);
        VerifySelection();
        _move.Verify(m => m(direction), Times.Once);
        _move.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TryMoveRoom_OnlyConnectedDirectionsAreOffered()
    {
        _entrance.North = null;
        _entrance.West = null;

        Select((options, display) =>
        {
            CollectionAssert.AreEquivalent(new[] { "South", "East" }, options);
            CollectionAssert.AreEquivalent(new[] { "South - ???", "East - ???" },
                options.Select(display).ToArray());
            return "East";
        });

        _move.Setup(m => m("East")).Returns(() =>
        {
            _player.Object.CurrentRoom = _east;
            return true;
        });

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_east, _player.Object.CurrentRoom);
        VerifySelection();
        _move.Verify(m => m("East"), Times.Once);
        _move.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TryMoveRoom_SelectionCancelled_ReturnsFalseWithoutMovement()
    {
        Select((_, _) => null);

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        VerifySelection();
        VerifyWarning("Movement cancelled. You remain in Entrance.");
        _move.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow("Up")]
    [DataRow("north")]
    [DataRow("North ")]
    [DataRow("")]
    public void TryMoveRoom_SelectionNotOffered_RejectsWithoutMovement(string direction)
    {
        Select((_, _) => direction);

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        VerifyRejectedDirection(direction);
    }

    [TestMethod]
    public void TryMoveRoom_MovementDelegateReturnsFalse_DisplaysFailure()
    {
        Select((_, _) => "North");
        _move.Setup(m => m("North")).Returns(false);

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        VerifySelection();
        _move.Verify(m => m("North"), Times.Once);
        _move.VerifyNoOtherCalls();

        VerifyWarning("Unable to move North. You remain in Entrance.");
        _map.VerifyNoOtherCalls();

        Assert.IsTrue(_entrance.Visited());
        Assert.IsFalse(_north.Visited());
    }

    [TestMethod]
    public void TryMoveRoom_SuccessfulDelegateWithoutStateChange_DoesNotAssignRoomItself()
    {
        Select((_, _) => "North");
        _move.Setup(m => m("North")).Returns(true);

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));

        // The movement callback, not this presentation helper, owns the state change.
        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        VerifySelection();
        _move.Verify(m => m("North"), Times.Once);
        _move.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        Assert.IsTrue(_entrance.Visited());
        Assert.IsFalse(_north.Visited());
    }

    #endregion

    #region Connection revalidation

    [TestMethod]
    public void TryMoveRoom_SelectedConnectionRemovedDuringSelection_RejectsMovement()
    {
        Select((_, _) =>
        {
            _entrance.North = null;
            return "North";
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        Assert.IsNull(_entrance.North);
        VerifyRejectedDirection("North");
    }

    [TestMethod]
    public void TryMoveRoom_SelectedConnectionReplacedDuringSelection_RejectsMovement()
    {
        var replacement = new Room("Replacement", "A different room.");

        Select((_, _) =>
        {
            _entrance.North = replacement;
            return "North";
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        Assert.AreSame(replacement, _entrance.North);
        VerifyRejectedDirection("North");
    }

    [TestMethod]
    public void TryMoveRoom_DestinationReplacedWithSameIdAndName_RejectsMovement()
    {
        _north.Id = 27;
        var replacement = new Room(_north.Name, _north.Description) { Id = _north.Id };

        Select((_, _) =>
        {
            _entrance.North = replacement;
            return "North";
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        Assert.AreSame(replacement, _entrance.North);
        VerifyRejectedDirection("North");

        Assert.IsFalse(_north.Visited());
        Assert.IsFalse(replacement.Visited());
    }

    [TestMethod]
    public void TryMoveRoom_PreviouslyUnavailableDirectionAddedDuringSelection_RejectsMovement()
    {
        _entrance.North = null;

        Select((options, _) =>
        {
            CollectionAssert.DoesNotContain(options, "North");
            _entrance.North = _north;
            return "North";
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        VerifyRejectedDirection("North");
    }

    [TestMethod]
    public void TryMoveRoom_PlayerRoomChangedDuringSelection_RejectsWithoutOverwritingLocation()
    {
        Select((_, _) =>
        {
            _player.Object.CurrentRoom = _east;
            return "North";
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_east, _player.Object.CurrentRoom);
        VerifyRejectedDirection("North");
    }

    [TestMethod]
    public void TryMoveRoom_PlayerRoomClearedDuringSelection_RejectsWithoutRestoringLocation()
    {
        Select((_, _) =>
        {
            _player.Object.CurrentRoom = null;
            return "North";
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.IsNull(_player.Object.CurrentRoom);
        VerifyRejectedDirection("North");
    }

    [TestMethod]
    public void TryMoveRoom_UnrelatedConnectionRemovedDuringSelection_AllowsValidMovement()
    {
        Select((_, _) =>
        {
            _entrance.West = null;
            return "North";
        });

        _move.Setup(m => m("North")).Returns(() =>
        {
            _player.Object.CurrentRoom = _north;
            return true;
        });

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_north, _player.Object.CurrentRoom);
        Assert.IsNull(_entrance.West);
        VerifySelection();
        _move.Verify(m => m("North"), Times.Once);
        _move.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    #endregion

    #region Exceptions and repeated movement

    [TestMethod]
    public void TryMoveRoom_SelectorThrows_PropagatesOriginalExceptionWithoutMovement()
    {
        var error = new InvalidOperationException("Selection failed.");
        Select((_, _) => throw error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _helper.TryMoveRoom(_player.Object, _move.Object)));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        VerifySelection();
        _move.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TryMoveRoom_MovementDelegateThrows_PropagatesOriginalException()
    {
        var error = new InvalidOperationException("Movement failed.");
        Select((_, _) => "North");
        _move.Setup(m => m("North")).Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _helper.TryMoveRoom(_player.Object, _move.Object)));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        VerifySelection();
        _move.Verify(m => m("North"), Times.Once);
        _move.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();

        Assert.IsFalse(_north.Visited());
    }

    [TestMethod]
    public void TryMoveRoom_RepeatedCalls_OfferConnectionsFromLatestRoom()
    {
        var selectionCount = 0;

        Select((options, display) =>
        {
            selectionCount++;

            if (selectionCount == 1)
            {
                CollectionAssert.AreEquivalent(new[] { "North", "South", "East", "West" }, options);
                return "North";
            }

            CollectionAssert.AreEqual(new[] { "South" }, options);
            Assert.AreEqual("South - Entrance", display("South"));
            return "South";
        });

        _move.Setup(m => m("North")).Returns(() =>
        {
            _player.Object.CurrentRoom = _north;
            return true;
        });
        _move.Setup(m => m("South")).Returns(() =>
        {
            _player.Object.CurrentRoom = _entrance;
            return true;
        });

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));
        Assert.AreSame(_north, _player.Object.CurrentRoom);

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));
        Assert.AreSame(_entrance, _player.Object.CurrentRoom);

        Assert.AreEqual(2, selectionCount);
        VerifySelection(2);
        _move.Verify(m => m("North"), Times.Once);
        _move.Verify(m => m("South"), Times.Once);
        _move.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    #endregion

    #region Assertion and selection helpers

    private void Select(Func<List<string>, Func<string, string>, string?> select)
    {
        _input.Setup(i => i.Selector(It.IsAny<List<string>>(), It.IsAny<Func<string, string>>(),
                DirectionPrompt, It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> options, Func<string, string> display, string _,
                Func<string, ConsoleColor>? _) => select(options, display));
    }

    private void VerifySelection(int count = 1)
    {
        _input.Verify(i => i.Selector(It.IsAny<List<string>>(), It.IsAny<Func<string, string>>(),
            DirectionPrompt, It.IsAny<Func<string, ConsoleColor>?>()), Times.Exactly(count));

        _input.VerifyNoOtherCalls();
    }

    private void VerifyRoomDisplay(Room room, bool verifyMapDisplay = true)
    {
        _map.Verify(m => m.UpdateCurrentRoom(room), Times.Once);

        if (verifyMapDisplay)
            _map.Verify(m => m.DisplayMap(), Times.Once);

        _output.Verify(o => o.WriteLine($"You are now in {room.Name}.", ConsoleColor.Cyan), Times.Once);
        _output.Verify(o => o.WriteLine($"\t{room.Description}", ConsoleColor.DarkCyan), Times.Once);
    }

    private void VerifyWarning(string message)
    {
        _output.Verify(o => o.WriteLine(message, ConsoleColor.Yellow), Times.Once);
        _output.VerifyNoOtherCalls();
    }

    private void VerifyRejectedDirection(string direction)
    {
        VerifySelection();
        VerifyWarning($"The selected direction ({direction}) is no longer available.");
        _move.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    private void VerifyNoInteraction()
    {
        _io.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    #endregion

    #region Room discovery and visibility

    [TestMethod]
    public void TryMoveRoom_AllDestinationsVisited_DisplaysAllRoomNames()
    {
        _north.Visit();
        _south.Visit();
        _east.Visit();
        _west.Visit();

        Select((options, display) =>
        {
            CollectionAssert.AreEquivalent(new[]
            {
                "North - North Room",
                "South - South Room",
                "East - East Room",
                "West - West Room"
            }, options.Select(display).ToArray());

            return null;
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);

        VerifySelection();
        VerifyWarning("Movement cancelled. You remain in Entrance.");

        _move.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TryMoveRoom_MixedVisitedDestinations_RevealsOnlyVisitedRoomNames()
    {
        _north.Visit();
        _east.Visit();

        Select((options, display) =>
        {
            CollectionAssert.AreEquivalent(new[]
            {
                "North - North Room",
                "South - ???",
                "East - East Room",
                "West - ???"
            }, options.Select(display).ToArray());

            return null;
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.IsTrue(_north.Visited());
        Assert.IsTrue(_east.Visited());
        Assert.IsFalse(_south.Visited());
        Assert.IsFalse(_west.Visited());

        VerifySelection();
        VerifyWarning("Movement cancelled. You remain in Entrance.");

        _move.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TryMoveRoom_DestinationVisibility_DoesNotAffectMovement(bool visited)
    {
        if (visited)
            _north.Visit();

        Select((options, display) =>
        {
            CollectionAssert.Contains(options, "North");

            Assert.AreEqual(
                visited ? "North - North Room" : "North - ???",
                display("North"));

            return "North";
        });

        _move.Setup(m => m("North")).Returns(() =>
        {
            _north.Visit();
            _player.Object.CurrentRoom = _north;
            return true;
        });

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_north, _player.Object.CurrentRoom);
        Assert.IsTrue(_north.Visited());

        VerifySelection();

        _move.Verify(m => m("North"), Times.Once);
        _move.VerifyNoOtherCalls();

        _output.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TryMoveRoom_SuccessfulVisit_RevealsDestinationOnSubsequentSelection()
    {
        var selectionCount = 0;

        Select((_, display) =>
        {
            selectionCount++;

            switch (selectionCount)
            {
                case 1:
                    Assert.AreEqual("North - ???", display("North"));
                    return "North";

                case 2:
                    Assert.AreEqual("South - Entrance", display("South"));
                    return "South";

                case 3:
                    Assert.AreEqual("North - North Room", display("North"));
                    Assert.AreEqual("East - ???", display("East"));
                    Assert.AreEqual("West - ???", display("West"));
                    Assert.AreEqual("South - ???", display("South"));
                    return null;

                default:
                    throw new AssertFailedException("Unexpected direction selection.");
            }
        });

        _move.Setup(m => m("North")).Returns(() =>
        {
            _north.Visit();
            _player.Object.CurrentRoom = _north;
            return true;
        });

        _move.Setup(m => m("South")).Returns(() =>
        {
            _entrance.Visit();
            _player.Object.CurrentRoom = _entrance;
            return true;
        });

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));
        Assert.AreSame(_north, _player.Object.CurrentRoom);

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));
        Assert.AreSame(_entrance, _player.Object.CurrentRoom);

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreEqual(3, selectionCount);
        Assert.IsTrue(_entrance.Visited());
        Assert.IsTrue(_north.Visited());
        Assert.IsFalse(_south.Visited());
        Assert.IsFalse(_east.Visited());
        Assert.IsFalse(_west.Visited());

        VerifySelection(3);

        _move.Verify(m => m("North"), Times.Once);
        _move.Verify(m => m("South"), Times.Once);
        _move.VerifyNoOtherCalls();

        VerifyWarning("Movement cancelled. You remain in Entrance.");
        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TryMoveRoom_DisplayingAvailableDestinations_DoesNotMarkRoomsVisited()
    {
        Select((options, display) =>
        {
            // Evaluate every label to simulate displaying the complete menu.
            var labels = options.Select(display).ToArray();

            CollectionAssert.AreEquivalent(new[]
            {
                "North - ???",
                "South - ???",
                "East - ???",
                "West - ???"
            }, labels);

            Assert.IsFalse(_north.Visited());
            Assert.IsFalse(_south.Visited());
            Assert.IsFalse(_east.Visited());
            Assert.IsFalse(_west.Visited());

            return null;
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.IsTrue(_entrance.Visited());
        Assert.IsFalse(_north.Visited());
        Assert.IsFalse(_south.Visited());
        Assert.IsFalse(_east.Visited());
        Assert.IsFalse(_west.Visited());

        VerifySelection();
        VerifyWarning("Movement cancelled. You remain in Entrance.");

        _move.VerifyNoOtherCalls();
        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayCurrentRoom_UnvisitedRoom_DoesNotModifyVisitationState()
    {
        Assert.IsFalse(_north.Visited());

        _helper.DisplayCurrentRoom(_north);

        Assert.IsFalse(_north.Visited());
        Assert.AreSame(_entrance, _player.Object.CurrentRoom);

        VerifyRoomDisplay(_north);

        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    #endregion

    #region Map browsing

    [TestMethod]
    public void BrowseMap_NullRoom_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.BrowseMap(null!));

        Assert.AreEqual("room", error.ParamName);

        VerifyNoInteraction();
    }

    [TestMethod]
    public void BrowseMap_ValidRoom_DelegatesMapTraversal()
    {
        _helper.BrowseMap(_entrance);

        _map.Verify(m => m.TraverseMap(_entrance), Times.Once());
        _map.Verify(m => m.UpdateCurrentRoom(_entrance), Times.Once());
        _map.Verify(m => m.DisplayMap(), Times.Once());

        _map.VerifyNoOtherCalls();

        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
    }

    [TestMethod]
    public void BrowseMap_TraversalComplete_RestoresOriginalRoomDisplay()
    {
        var events = new List<string>();

        var displayedRoom = _entrance;

        _map.Setup(m => m.TraverseMap(_entrance))
            .Callback(() =>
            {
                events.Add("Traverse");

                // Simulate browsing to another room without moving the player.
                displayedRoom = _north;

                Assert.AreSame(_entrance, _player.Object.CurrentRoom);
            });

        _map.Setup(m => m.UpdateCurrentRoom(_entrance))
            .Callback(() =>
            {
                events.Add("Restore");

                Assert.AreSame(_north, displayedRoom);

                displayedRoom = _entrance;
            });

        _map.Setup(m => m.DisplayMap())
            .Callback(() =>
            {
                events.Add("Display");

                Assert.AreSame(_entrance, displayedRoom);
            });

        _helper.BrowseMap(_entrance);

        CollectionAssert.AreEqual(
            new[] { "Traverse", "Restore", "Display" },
            events);

        Assert.AreSame(_entrance, displayedRoom);
        Assert.AreSame(_entrance, _player.Object.CurrentRoom);

        _map.Verify(m => m.TraverseMap(_entrance), Times.Once());
        _map.Verify(m => m.UpdateCurrentRoom(_entrance), Times.Once());
        _map.Verify(m => m.DisplayMap(), Times.Once());

        _map.VerifyNoOtherCalls();

        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void BrowseMap_DisplaysOriginalRoomNameAndDescription()
    {
        var events = new List<string>();

        _map.Setup(m => m.TraverseMap(_entrance))
            .Callback(() => events.Add("Traverse"));

        _map.Setup(m => m.UpdateCurrentRoom(_entrance))
            .Callback(() => events.Add("Restore"));

        _map.Setup(m => m.DisplayMap())
            .Callback(() => events.Add("Display"));

        _output.Setup(o => o.WriteLine(
                "You are in Entrance.", ConsoleColor.Cyan))
            .Callback(() => events.Add("Name"));

        _output.Setup(o => o.WriteLine(
                "\tThe dungeon entrance.", ConsoleColor.DarkCyan))
            .Callback(() => events.Add("Description"));

        _helper.BrowseMap(_entrance);

        CollectionAssert.AreEqual(
            new[] { "Traverse", "Restore", "Display", "Name", "Description" },
            events);

        _map.Verify(m => m.TraverseMap(_entrance), Times.Once());
        _map.Verify(m => m.UpdateCurrentRoom(_entrance), Times.Once());
        _map.Verify(m => m.DisplayMap(), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You are in Entrance.", ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\tThe dungeon entrance.", ConsoleColor.DarkCyan), Times.Once());

        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    #endregion

    [TestMethod]
    public void BrowseMap_DoesNotModifyRoomVisitationState()
    {
        _north.Visit();

        Assert.IsTrue(_entrance.Visited());
        Assert.IsTrue(_north.Visited());

        Assert.IsFalse(_south.Visited());
        Assert.IsFalse(_east.Visited());
        Assert.IsFalse(_west.Visited());

        _helper.BrowseMap(_entrance);

        Assert.IsTrue(_entrance.Visited());
        Assert.IsTrue(_north.Visited());

        Assert.IsFalse(_south.Visited());
        Assert.IsFalse(_east.Visited());
        Assert.IsFalse(_west.Visited());

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);

        _map.Verify(m => m.TraverseMap(_entrance), Times.Once());
        _map.Verify(m => m.UpdateCurrentRoom(_entrance), Times.Once());
        _map.Verify(m => m.DisplayMap(), Times.Once());

        _map.VerifyNoOtherCalls();

        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void BrowseMap_RepeatedCalls_UsesLatestRequestedRoom()
    {
        _helper.BrowseMap(_entrance);

        _north.Visit();
        _player.Object.CurrentRoom = _north;

        _helper.BrowseMap(_north);

        _map.Verify(m => m.TraverseMap(_entrance), Times.Once());
        _map.Verify(m => m.TraverseMap(_north), Times.Once());

        _map.Verify(m => m.UpdateCurrentRoom(_entrance), Times.Once());
        _map.Verify(m => m.UpdateCurrentRoom(_north), Times.Once());

        _map.Verify(m => m.DisplayMap(), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            "You are in Entrance.", ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\tThe dungeon entrance.", ConsoleColor.DarkCyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            "You are in North Room.", ConsoleColor.Cyan), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\tA room to the north.", ConsoleColor.DarkCyan), Times.Once());

        Assert.AreSame(_north, _player.Object.CurrentRoom);

        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void BrowseMap_MapTraversalThrows_PropagatesOriginalException()
    {
        var error = new InvalidOperationException("Map traversal failed.");

        _map.Setup(m => m.TraverseMap(_entrance)).Throws(error);

        var actual = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.BrowseMap(_entrance));

        Assert.AreSame(error, actual);
        Assert.AreSame(_entrance, _player.Object.CurrentRoom);

        _map.Verify(m => m.TraverseMap(_entrance), Times.Once());

        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void BrowseMap_MapRestorationThrows_DoesNotDisplayRoomDetails()
    {
        var error = new InvalidOperationException("Map restoration failed.");

        _map.Setup(m => m.UpdateCurrentRoom(_entrance)).Throws(error);

        var actual = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.BrowseMap(_entrance));

        Assert.AreSame(error, actual);
        Assert.AreSame(_entrance, _player.Object.CurrentRoom);

        _map.Verify(m => m.TraverseMap(_entrance), Times.Once());
        _map.Verify(m => m.UpdateCurrentRoom(_entrance), Times.Once());

        _map.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _move.VerifyNoOtherCalls();
    }

    #region Boss room movement

    private BossRoom ConnectBossRoom()
    {
        var chamber = new BossRoom(
            "Boss Chamber", "A powerful creature awaits.");

        _entrance.North = chamber;
        chamber.South = _entrance;

        return chamber;
    }

    private void VerifyBossRoomWarning(int count = 1)
    {
        _output.Verify(o => o.WriteLine(
            "\nA powerful barrier seals the entrance to the boss chamber.",
            ConsoleColor.DarkYellow), Times.Exactly(count));

        _output.Verify(o => o.WriteLine(
            "You must defeat all other monsters in the dungeon before entering.",
            ConsoleColor.Yellow), Times.Exactly(count));
    }

    [TestMethod]
    public void TryMoveRoom_BossRoomMovementException_DisplaysBarrierMessageAndReturnsFalse()
    {
        var chamber = ConnectBossRoom();

        Select((_, _) => "North");

        _move.Setup(m => m("North"))
            .Throws(new BossRoomMovementException());

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);

        Assert.IsTrue(_entrance.Visited());
        Assert.IsFalse(chamber.Visited());

        VerifySelection();

        _move.Verify(m => m("North"), Times.Once);
        _move.VerifyNoOtherCalls();

        VerifyBossRoomWarning();
        _output.VerifyNoOtherCalls();

        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TryMoveRoom_BossRoomMovementException_DoesNotDisplayGenericMovementFailure()
    {
        ConnectBossRoom();

        Select((_, _) => "North");

        _move.Setup(m => m("North"))
            .Throws(new BossRoomMovementException());

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        _output.Verify(o => o.WriteLine(
            "Unable to move North. You remain in Entrance.",
            ConsoleColor.Yellow), Times.Never);

        VerifyBossRoomWarning();
        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TryMoveRoom_BossRoomInitiallyBlocked_CanRetrySuccessfully()
    {
        var chamber = ConnectBossRoom();

        Select((_, _) => "North");

        var attempts = 0;

        _move.Setup(m => m("North")).Returns(() =>
        {
            attempts++;

            if (attempts == 1)
                throw new BossRoomMovementException();

            chamber.Visit();
            _player.Object.CurrentRoom = chamber;

            return true;
        });

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        Assert.IsFalse(chamber.Visited());

        Assert.IsTrue(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(chamber, _player.Object.CurrentRoom);
        Assert.IsTrue(chamber.Visited());

        VerifySelection(2);

        _move.Verify(m => m("North"), Times.Exactly(2));
        _move.VerifyNoOtherCalls();

        VerifyBossRoomWarning();
        _output.VerifyNoOtherCalls();

        _map.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TryMoveRoom_BlockedBossRoom_RemainsUnvisitedOnSubsequentSelection()
    {
        var chamber = ConnectBossRoom();

        Select((options, display) =>
        {
            CollectionAssert.Contains(options, "North");
            Assert.AreEqual("North - ???", display("North"));

            return "North";
        });

        _move.Setup(m => m("North"))
            .Throws(new BossRoomMovementException());

        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));
        Assert.IsFalse(_helper.TryMoveRoom(_player.Object, _move.Object));

        Assert.AreSame(_entrance, _player.Object.CurrentRoom);
        Assert.IsFalse(chamber.Visited());

        VerifySelection(2);

        _move.Verify(m => m("North"), Times.Exactly(2));
        _move.VerifyNoOtherCalls();

        VerifyBossRoomWarning(2);
        _output.VerifyNoOtherCalls();

        _map.VerifyNoOtherCalls();
    }

    #endregion
}