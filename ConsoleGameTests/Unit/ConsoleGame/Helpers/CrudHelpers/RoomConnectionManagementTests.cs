using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class RoomConnectionManagementTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRoomDao> _dao = null!;
    private MapHelper _mapHelper = null!;
    private RoomConnectionManagement _management = null!;
    private List<Room> _rooms = null!;

    private const string MovePrompt = "Select room to move";
    private const string ParentPrompt = "Select the new parent room";
    private const string DirectionPrompt = "Select the new direction";
    private const string LinkPrompt = "Select rooms to link";
    private const string RemoveRoomPrompt = "Select room to remove a connection from";
    private const string RemoveDirectionPrompt = "Select connection to remove";
    private const string CancelledMessage = "Room connection operation cancelled.";

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _dao = new Mock<IRoomDao>(MockBehavior.Strict);

        // Administrative map operations must not require randomness.
        var random = new Mock<IRandomProvider>(MockBehavior.Strict);

        _mapHelper = new MapHelper(random.Object);
        _management = new RoomConnectionManagement(_input.Object, _output.Object, _dao.Object, _mapHelper);

        _rooms = [];

        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(() => _rooms);
    }

    #region Constructor Tests

    [TestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("roomDao")]
    [DataRow("mapHelper")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new RoomConnectionManagement(
            parameter == "inputManager" ? null! : _input.Object,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "roomDao" ? null! : _dao.Object,
            parameter == "mapHelper" ? null! : _mapHelper));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Navigation

    [TestMethod]
    public void Menu_Back_ReturnsWithoutQueryingRooms()
    {
        SetupChoices(0);

        _management.Menu();

        VerifyMessage("=== Room Connection Management ===");
        VerifyChoices(1);

        _output.Verify(o => o.Clear(), Times.Exactly(2));
        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Never);

        VerifyNoWrites();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Menu_DisplaysAvailableOptions()
    {
        SetupChoices(0);

        _management.Menu();

        VerifyMessage("1. Move Room");
        VerifyMessage("2. Reconnect Unreachable Room");
        VerifyMessage("3. Link Adjacent Rooms");
        VerifyMessage("4. Remove Connection");
        VerifyMessage("0. Back");

        VerifyNoWrites();
    }

    [TestMethod]
    [DataRow(1, "No eligible rooms to move.")]
    [DataRow(2, "No eligible rooms to move.")]
    [DataRow(3, "No unlinked neighboring rooms are available.")]
    [DataRow(4, "No room connections are available to remove.")]
    public void Menu_NoEligibleRoomsOrConnections_DoesNotPromptOrWrite(int choice, string message)
    {
        EntranceOnly();
        SetupChoices(choice, 0);

        _management.Menu();

        VerifyMessage(message);
        VerifyChoices(2);

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Once);

        VerifyNoRoomSelection();
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    [DataRow(1, "Room movement failed:")]
    [DataRow(2, "Room reconnection failed:")]
    [DataRow(3, "Room linking failed:")]
    [DataRow(4, "Connection removal failed:")]
    public void Menu_MissingEntrance_DisplaysFailureAndReturnsToMenu(int choice, string prefix)
    {
        _rooms.Add(NewRoom(2, "Hallway"));
        SetupChoices(choice, 0);

        _management.Menu();

        VerifyMessage(prefix, ConsoleColor.Red);
        VerifyMessage("The configured Entrance (ID: 1) is missing.");

        VerifyNoConfirmation();
        VerifyNoWrites();
        VerifyChoices(2);
    }

    #endregion

    #region Room Movement

    [TestMethod]
    public void MoveRoom_Selection_ExcludesEntranceAndUnreachableRooms()
    {
        Chain();
        _rooms.Add(NewRoom(5, "Disconnected Room"));

        SetupChoices(1, 0);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                MovePrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> formatter,
                string prompt, Func<Room, ConsoleColor>? color) =>
            {
                CollectionAssert.AreEquivalent(
                    new[] { 2, 3, 4 },
                    rooms.Select(r => r.Id).ToArray());

                return null;
            });

        _management.Menu();

        VerifyMessage("The Entrance (ID: 1) cannot be moved.");
        VerifyMessage(CancelledMessage);

        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    public void MoveRoom_Confirmed_PassesOriginalSnapshotToDaoWithoutMutatingGraph()
    {
        Chain();

        var original = Snapshot();

        SetupChoices(1, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "East");

        _input.Setup(i => i.ConfirmAction(MoveConfirmation(2, 1, "East")))
            .Returns(() =>
            {
                AssertUnchanged(original);
                return true;
            });

        _dao.Setup(d => d.MoveRoom(2, 1, "East", It.IsAny<IReadOnlyList<RoomMapState>>()))
            .Callback<int, int, string, IReadOnlyList<RoomMapState>>(
                (roomId, parentId, direction, expected) =>
                {
                    AssertUnchanged(original);
                    CollectionAssert.AreEqual(original, expected.ToArray());
                });

        _management.Menu();

        _dao.Verify(d => d.MoveRoom(
            2, 1, "East",
            It.Is<IReadOnlyList<RoomMapState>>(state => state.SequenceEqual(original))), Times.Once);

        VerifyMessage("Room [Bridge] moved successfully.", ConsoleColor.Green);
        VerifyMessage("Rooms that will lose their path to the entrance:", ConsoleColor.Yellow);
        VerifyMessage("Hall");
        VerifyMessage("Vault");
        VerifyMessage("Their surviving connections will be preserved.");

        // The mocked DAO does not mutate the graph.
        AssertUnchanged(original);

        VerifyNoLinkOrUnlink();
        VerifyNoLegacyWrites();
    }

    [TestMethod]
    public void MoveRoom_ParentSelection_ExcludesRoomsThatWouldBecomeUnreachable()
    {
        Chain();

        SetupChoices(1, 0);
        SelectRoom(MovePrompt, 2);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                ParentPrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> formatter,
                string prompt, Func<Room, ConsoleColor>? color) =>
            {
                CollectionAssert.AreEqual(
                    new[] { 1 },
                    rooms.Select(r => r.Id).ToArray());

                return null;
            });

        _management.Menu();

        VerifyMessage(CancelledMessage);
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    [DataRow("room")]
    [DataRow("parent")]
    [DataRow("direction")]
    [DataRow("confirmation")]
    public void MoveRoom_CancelledAtAnyStage_DoesNotMutateGraphOrWrite(string stage)
    {
        Chain();
        var original = Snapshot();

        SetupChoices(1, 0);

        SelectRoom(MovePrompt, stage == "room" ? null : 2);

        if (stage != "room")
            SelectRoom(ParentPrompt, stage == "parent" ? null : 1);

        if (stage is "direction" or "confirmation")
            SelectDirection(DirectionPrompt, stage == "direction" ? null : "East");

        if (stage == "confirmation")
            Confirm(MoveConfirmation(2, 1, "East"), false);

        _management.Menu();

        VerifyMessage(CancelledMessage);
        AssertUnchanged(original);
        VerifyNoWrites();

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            stage == "confirmation" ? Times.Once() : Times.Never());
    }

    [TestMethod]
    public void MoveRoom_EntranceReturnedBySelector_IsRejected()
    {
        Chain();
        var original = Snapshot();

        SetupChoices(1, 0);

        // Simulate a selector returning an invalid option.
        _input.Setup(i => i.Selector(
            It.IsAny<List<Room>>(),
            It.IsAny<Func<Room, string>>(),
            MovePrompt,
            It.IsAny<Func<Room, ConsoleColor>?>())).Returns(GetRoom(1));

        _management.Menu();

        VerifyMessage("Room movement failed: The entrance cannot be moved.", ConsoleColor.Red);

        VerifyNoConfirmation();
        VerifyNoWrites();
        AssertUnchanged(original);
    }

    [TestMethod]
    public void MoveRoom_NonReciprocalMap_IsRejectedBeforeSelection()
    {
        EntranceOnly();

        var hall = NewRoom(2, "Hall");
        _rooms.Add(hall);

        GetRoom(1).North = hall;
        GetRoom(1).NorthId = hall.Id;

        var original = Snapshot();

        SetupChoices(1, 0);

        _management.Menu();

        VerifyMessage("Room movement failed:", ConsoleColor.Red);

        VerifyNoRoomSelection();
        VerifyNoConfirmation();
        VerifyNoWrites();

        AssertUnchanged(original);
    }

    #endregion

    #region Room Reconnection

    [TestMethod]
    public void ReconnectRoom_OnlyUnreachableRoomsAreOffered()
    {
        Chain();
        _rooms.Add(NewRoom(5, "Disconnected Hall"));
        _rooms.Add(NewRoom(6, "Disconnected Vault"));

        SetupChoices(2, 0);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                MovePrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> formatter,
                string prompt, Func<Room, ConsoleColor>? color) =>
            {
                CollectionAssert.AreEquivalent(
                    new[] { 5, 6 },
                    rooms.Select(r => r.Id).ToArray());

                return null;
            });

        _management.Menu();

        VerifyMessage(CancelledMessage);
        VerifyNoWrites();
    }

    [TestMethod]
    public void ReconnectRoom_Confirmed_UsesMoveOperation()
    {
        EntranceOnly();
        _rooms.Add(NewRoom(2, "Disconnected Room"));

        var original = Snapshot();

        SetupChoices(2, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "North");

        Confirm(MoveConfirmation(2, 1, "North"), true);

        _dao.Setup(d => d.MoveRoom(2, 1, "North", It.IsAny<IReadOnlyList<RoomMapState>>()));

        _management.Menu();

        _dao.Verify(d => d.MoveRoom(
            2, 1, "North",
            It.Is<IReadOnlyList<RoomMapState>>(state => state.SequenceEqual(original))), Times.Once);

        VerifyMessage("Room [Disconnected Room] moved successfully.");
        AssertUnchanged(original);

        VerifyNoLinkOrUnlink();
        VerifyNoLegacyWrites();
    }

    [TestMethod]
    public void ReconnectRoom_OnlyOneDirectionAvailable_DoesNotPromptForDirection()
    {
        EntranceOnly();

        _rooms.AddRange(
        [
            NewRoom(2, "North Room"),
            NewRoom(3, "East Room"),
            NewRoom(4, "West Room"),
            NewRoom(5, "Disconnected Room")
        ]);

        Connect(1, 2, "North");
        Connect(1, 3, "East");
        Connect(1, 4, "West");

        SetupChoices(2, 0);

        SelectRoom(MovePrompt, 5);
        SelectRoom(ParentPrompt, 1);

        Confirm(MoveConfirmation(5, 1, "South"), true);

        _dao.Setup(d => d.MoveRoom(5, 1, "South", It.IsAny<IReadOnlyList<RoomMapState>>()));

        _management.Menu();

        _input.Verify(i => i.Selector(
            It.IsAny<List<string>>(),
            It.IsAny<Func<string, string>>(),
            DirectionPrompt,
            It.IsAny<Func<string, ConsoleColor>?>()), Times.Never);

        _dao.Verify(d => d.MoveRoom(5, 1, "South", It.IsAny<IReadOnlyList<RoomMapState>>()), Times.Once);

        VerifyNoLegacyWrites();
    }

    #endregion

    #region Linking Adjacent Rooms

    [TestMethod]
    public void LinkNeighbors_Selection_OffersEachUnlinkedAdjacentPairOnce()
    {
        UnlinkedSquare();

        SetupChoices(3, 0);

        _input.Setup(i => i.Selector(
                It.IsAny<List<RoomAdministrationRules.LinkChoice>>(),
                It.IsAny<Func<RoomAdministrationRules.LinkChoice, string>>(),
                LinkPrompt,
                It.IsAny<Func<RoomAdministrationRules.LinkChoice, ConsoleColor>?>()))
            .Returns((List<RoomAdministrationRules.LinkChoice> choices,
                Func<RoomAdministrationRules.LinkChoice, string> formatter,
                string prompt,
                Func<RoomAdministrationRules.LinkChoice, ConsoleColor>? color) =>
            {
                Assert.AreEqual(1, choices.Count);

                var choice = choices.Single();

                Assert.AreEqual(4, choice.From.Id);
                Assert.AreEqual(3, choice.To.Id);
                Assert.AreEqual("South", choice.Direction);

                StringAssert.Contains(formatter(choice), "East Room");
                StringAssert.Contains(formatter(choice), "Corner Room");

                return null;
            });

        _management.Menu();

        VerifyMessage(CancelledMessage);
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    public void LinkNeighbors_Confirmed_UsesExplicitDaoOperation()
    {
        UnlinkedSquare();
        var original = Snapshot();

        SetupChoices(3, 0);
        SelectLink(true);

        Confirm(LinkConfirmation(4, 3), true);

        _dao.Setup(d => d.LinkRooms(4, 3, "South", It.IsAny<IReadOnlyList<RoomMapState>>()))
            .Callback(() => AssertUnchanged(original));

        _management.Menu();

        _dao.Verify(d => d.LinkRooms(
            4, 3, "South",
            It.Is<IReadOnlyList<RoomMapState>>(state => state.SequenceEqual(original))), Times.Once);

        VerifyMessage("Rooms linked successfully.", ConsoleColor.Green);

        AssertUnchanged(original);
        VerifyNoLegacyWrites();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LinkNeighbors_CancelledOrDeclined_DoesNotWrite(bool selectPair)
    {
        UnlinkedSquare();
        var original = Snapshot();

        SetupChoices(3, 0);
        SelectLink(selectPair);

        if (selectPair)
            Confirm(LinkConfirmation(4, 3), false);

        _management.Menu();

        VerifyMessage(CancelledMessage);
        AssertUnchanged(original);

        VerifyNoWrites();

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            selectPair ? Times.Once() : Times.Never());
    }

    [TestMethod]
    public void LinkNeighbors_AllAdjacentRoomsAlreadyLinked_DoesNotPrompt()
    {
        UnlinkedSquare();

        Connect(4, 3, "South");

        SetupChoices(3, 0);

        _management.Menu();

        VerifyMessage("No unlinked neighboring rooms are available.");

        _input.Verify(i => i.Selector(
            It.IsAny<List<RoomAdministrationRules.LinkChoice>>(),
            It.IsAny<Func<RoomAdministrationRules.LinkChoice, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<RoomAdministrationRules.LinkChoice, ConsoleColor>?>()), Times.Never);

        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    #endregion

    #region Connection Removal

    [TestMethod]
    public void RemoveConnection_OnlyRoomsWithConnectionsAreOffered()
    {
        Chain();
        _rooms.Add(NewRoom(5, "Disconnected Room"));

        SetupChoices(4, 0);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                RemoveRoomPrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> formatter,
                string prompt, Func<Room, ConsoleColor>? color) =>
            {
                CollectionAssert.AreEquivalent(
                    new[] { 1, 2, 3, 4 },
                    rooms.Select(r => r.Id).ToArray());

                // Entrance connections can be removed.
                Assert.IsTrue(rooms.Any(r => r.Id == 1));

                return null;
            });

        _management.Menu();

        VerifyMessage(CancelledMessage);
        VerifyNoWrites();
    }

    [TestMethod]
    public void RemoveConnection_Confirmed_UsesExplicitDaoOperation()
    {
        Chain();
        var original = Snapshot();

        SetupChoices(4, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");

        _input.Setup(i => i.ConfirmAction(RemoveConfirmation(1, 2)))
            .Returns(() =>
            {
                AssertUnchanged(original);
                return true;
            });

        _dao.Setup(d => d.UnlinkRooms(1, 2, "North", It.IsAny<IReadOnlyList<RoomMapState>>()))
            .Callback(() => AssertUnchanged(original));

        _management.Menu();

        _dao.Verify(d => d.UnlinkRooms(
            1, 2, "North",
            It.Is<IReadOnlyList<RoomMapState>>(state => state.SequenceEqual(original))), Times.Once);

        VerifyMessage("Room connection removed successfully.", ConsoleColor.Green);
        VerifyMessage("Rooms that will lose their path to the entrance:", ConsoleColor.Yellow);
        VerifyMessage("Their surviving connections will be preserved.");

        AssertUnchanged(original);
        VerifyNoLegacyWrites();
    }

    [TestMethod]
    public void RemoveConnection_AlternatePathExists_DoesNotWarnOfDisconnectedRooms()
    {
        UnlinkedSquare();
        Connect(4, 3, "South");

        SetupChoices(4, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");

        Confirm(RemoveConfirmation(1, 2), true);

        _dao.Setup(d => d.UnlinkRooms(1, 2, "North", It.IsAny<IReadOnlyList<RoomMapState>>()));

        _management.Menu();

        _dao.Verify(d => d.UnlinkRooms(1, 2, "North", It.IsAny<IReadOnlyList<RoomMapState>>()), Times.Once);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(s => s.Contains("Rooms that will lose their path")),
            It.IsAny<ConsoleColor>()), Times.Never);

        VerifyNoLegacyWrites();
    }

    [TestMethod]
    [DataRow("room")]
    [DataRow("direction")]
    [DataRow("confirmation")]
    public void RemoveConnection_CancelledAtAnyStage_DoesNotWrite(string stage)
    {
        Chain();
        var original = Snapshot();

        SetupChoices(4, 0);

        SelectRoom(RemoveRoomPrompt, stage == "room" ? null : 1);

        if (stage != "room")
            SelectDirection(RemoveDirectionPrompt, stage == "direction" ? null : "North");

        if (stage == "confirmation")
            Confirm(RemoveConfirmation(1, 2), false);

        _management.Menu();

        VerifyMessage(CancelledMessage);
        AssertUnchanged(original);
        VerifyNoWrites();

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            stage == "confirmation" ? Times.Once() : Times.Never());
    }

    [TestMethod]
    public void RemoveConnection_NonReciprocalConnection_IsRejectedBeforeConfirmation()
    {
        EntranceOnly();

        var hall = NewRoom(2, "Hall");
        _rooms.Add(hall);

        GetRoom(1).North = hall;
        GetRoom(1).NorthId = hall.Id;

        var original = Snapshot();

        SetupChoices(4, 0);
        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");

        _management.Menu();

        VerifyMessage("Connection removal failed: The connection is not reciprocal.", ConsoleColor.Red);

        VerifyNoConfirmation();
        VerifyNoWrites();
        AssertUnchanged(original);
    }

    #endregion

    #region Failure Handling and Refresh Behavior

    [TestMethod]
    [DataRow(1, "Room movement failed:")]
    [DataRow(2, "Room reconnection failed:")]
    [DataRow(3, "Room linking failed:")]
    [DataRow(4, "Connection removal failed:")]
    public void Menu_ExpectedDaoFailure_DisplaysErrorAndReturnsToMenu(int choice, string prefix)
    {
        PrepareOperation(choice);
        SetupChoices(choice, 0);

        var original = Snapshot();
        var expected = new InvalidOperationException("Injected persistence rejection.");

        switch (choice)
        {
            case 1:
                _dao.Setup(d => d.MoveRoom(2, 1, "East", It.IsAny<IReadOnlyList<RoomMapState>>())).Throws(expected);
                break;

            case 2:
                _dao.Setup(d => d.MoveRoom(2, 1, "North", It.IsAny<IReadOnlyList<RoomMapState>>())).Throws(expected);
                break;

            case 3:
                _dao.Setup(d => d.LinkRooms(4, 3, "South", It.IsAny<IReadOnlyList<RoomMapState>>())).Throws(expected);
                break;

            case 4:
                _dao.Setup(d => d.UnlinkRooms(1, 2, "North", It.IsAny<IReadOnlyList<RoomMapState>>())).Throws(expected);
                break;
        }

        _management.Menu();

        VerifyMessage($"{prefix} Injected persistence rejection.", ConsoleColor.Red);

        AssertUnchanged(original);
        VerifyChoices(2);
        VerifyNoLegacyWrites();

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once);
    }

    [TestMethod]
    public void RemoveConnection_ExpectedFailure_NextOperationRefreshesRooms()
    {
        EntranceOnly();
        _rooms.Add(NewRoom(2, "Hallway"));

        Connect(1, 2, "North");

        var originalRooms = _rooms;

        var refreshedRooms = new List<Room>
        {
            NewRoom(1, "Entrance", true),
            NewRoom(2, "Hallway")
        };

        _dao.SetupSequence(d => d.GetRoomsForAdministration())
            .Returns(originalRooms)
            .Returns(refreshedRooms);

        SetupChoices(4, 4, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");
        Confirm(RemoveConfirmation(1, 2), true);

        _dao.Setup(d => d.UnlinkRooms(1, 2, "North", It.IsAny<IReadOnlyList<RoomMapState>>()))
            .Throws(new InvalidOperationException("The room map has changed."));

        _management.Menu();

        VerifyMessage("The room map has changed.");
        VerifyMessage("No room connections are available to remove.");

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Exactly(2));
        _dao.Verify(d => d.UnlinkRooms(1, 2, "North", It.IsAny<IReadOnlyList<RoomMapState>>()), Times.Once);

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once);

        VerifyChoices(3);
        VerifyNoLegacyWrites();
    }

    [TestMethod]
    public void MoveRoom_UnexpectedDaoFailure_PropagatesException()
    {
        PrepareOperation(1);
        SetupChoices(1);

        var original = Snapshot();
        var expected = new ApplicationException("Unexpected persistence failure.");

        _dao.Setup(d => d.MoveRoom(2, 1, "East", It.IsAny<IReadOnlyList<RoomMapState>>()))
            .Throws(expected);

        var actual = Assert.ThrowsException<ApplicationException>(() => _management.Menu());

        Assert.AreSame(expected, actual);
        AssertUnchanged(original);

        VerifyNoLegacyWrites();
        VerifyChoices(1);
    }

    #endregion

    #region Helpers

    private void PrepareOperation(int choice)
    {
        switch (choice)
        {
            case 1:
                Chain();
                SelectRoom(MovePrompt, 2);
                SelectRoom(ParentPrompt, 1);
                SelectDirection(DirectionPrompt, "East");
                Confirm(MoveConfirmation(2, 1, "East"), true);
                break;

            case 2:
                EntranceOnly();
                _rooms.Add(NewRoom(2, "Disconnected Room"));

                SelectRoom(MovePrompt, 2);
                SelectRoom(ParentPrompt, 1);
                SelectDirection(DirectionPrompt, "North");
                Confirm(MoveConfirmation(2, 1, "North"), true);
                break;

            case 3:
                UnlinkedSquare();
                SelectLink(true);
                Confirm(LinkConfirmation(4, 3), true);
                break;

            case 4:
                Chain();
                SelectRoom(RemoveRoomPrompt, 1);
                SelectDirection(RemoveDirectionPrompt, "North");
                Confirm(RemoveConfirmation(1, 2), true);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(choice));
        }
    }

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(4, true));

        foreach (var choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new ApplicationException("Unexpected additional menu input."));
    }

    private void SelectRoom(string prompt, int? roomId) =>
        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                prompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> formatter,
                string message, Func<Room, ConsoleColor>? color) =>
                roomId.HasValue ? rooms.Single(r => r.Id == roomId.Value) : null);

    private void SelectDirection(string prompt, string? direction) =>
        _input.Setup(i => i.Selector(
                It.IsAny<List<string>>(),
                It.IsAny<Func<string, string>>(),
                prompt,
                It.IsAny<Func<string, ConsoleColor>?>()))
            .Returns((List<string> directions, Func<string, string> formatter,
                string message, Func<string, ConsoleColor>? color) =>
                direction == null ? null : directions.Single(d => d == direction));

    private void SelectLink(bool select) =>
        _input.Setup(i => i.Selector(
                It.IsAny<List<RoomAdministrationRules.LinkChoice>>(),
                It.IsAny<Func<RoomAdministrationRules.LinkChoice, string>>(),
                LinkPrompt,
                It.IsAny<Func<RoomAdministrationRules.LinkChoice, ConsoleColor>?>()))
            .Returns((List<RoomAdministrationRules.LinkChoice> choices,
                Func<RoomAdministrationRules.LinkChoice, string> formatter,
                string message,
                Func<RoomAdministrationRules.LinkChoice, ConsoleColor>? color) =>
                select ? choices.Single() : null);

    private void Confirm(string prompt, bool confirmed) =>
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(confirmed);

    private string MoveConfirmation(int roomId, int parentId, string direction) =>
        $"moving [{GetRoom(roomId).Name}] (ID: {roomId}) to the {direction} of [{GetRoom(parentId).Name}] (ID: {parentId})";

    private string LinkConfirmation(int fromId, int toId) =>
        $"linking [{GetRoom(fromId).Name}] (ID: {fromId}) to [{GetRoom(toId).Name}] (ID: {toId})";

    private string RemoveConfirmation(int fromId, int toId) =>
        $"removing the connection between [{GetRoom(fromId).Name}] (ID: {fromId}) and [{GetRoom(toId).Name}] (ID: {toId})";

    private Room GetRoom(int id) => _rooms.Single(r => r.Id == id);

    private RoomMapState[] Snapshot() => RoomMapState.Capture(_rooms);

    private static Room NewRoom(int id, string name, bool isCore = false) => new(name, "Test description")
    {
        Id = id,
        IsCore = isCore
    };

    private void EntranceOnly()
    {
        _rooms = [NewRoom(1, "Entrance", true)];
    }

    private void Chain()
    {
        _rooms =
        [
            NewRoom(1, "Entrance", true),
            NewRoom(2, "Bridge"),
            NewRoom(3, "Hall"),
            NewRoom(4, "Vault")
        ];

        Connect(1, 2, "North");
        Connect(2, 3, "North");
        Connect(3, 4, "North");
    }

    private void UnlinkedSquare()
    {
        _rooms =
        [
            NewRoom(1, "Entrance", true),
            NewRoom(2, "North Room"),
            NewRoom(3, "East Room"),
            NewRoom(4, "Corner Room")
        ];

        Connect(1, 2, "North");
        Connect(1, 3, "East");
        Connect(2, 4, "East");
    }

    private void Connect(int fromId, int toId, string direction)
    {
        var from = GetRoom(fromId);
        var to = GetRoom(toId);

        _mapHelper.LinkRooms(from, to, direction);

        // A detached graph must synchronize its foreign keys explicitly.
        from.NorthId = from.North?.Id;
        from.SouthId = from.South?.Id;
        from.EastId = from.East?.Id;
        from.WestId = from.West?.Id;

        to.NorthId = to.North?.Id;
        to.SouthId = to.South?.Id;
        to.EastId = to.East?.Id;
        to.WestId = to.West?.Id;
    }

    private void AssertUnchanged(RoomMapState[] original)
    {
        CollectionAssert.AreEqual(original, Snapshot());

        foreach (var room in _rooms)
        {
            Assert.AreEqual(room.NorthId, room.North?.Id);
            Assert.AreEqual(room.SouthId, room.South?.Id);
            Assert.AreEqual(room.EastId, room.East?.Id);
            Assert.AreEqual(room.WestId, room.West?.Id);
        }
    }

    private void VerifyMessage(string expected) =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.AtLeastOnce);

    private void VerifyMessage(string expected, ConsoleColor color) =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            color), Times.AtLeastOnce);

    private void VerifyChoices(int count) =>
        _input.Verify(i => i.ReadMenuChoice(4, true), Times.Exactly(count));

    private void VerifyNoRoomSelection() =>
        _input.Verify(i => i.Selector(
            It.IsAny<List<Room>>(),
            It.IsAny<Func<Room, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Room, ConsoleColor>?>()), Times.Never);

    private void VerifyNoConfirmation() =>
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

    private void VerifyNoLinkOrUnlink()
    {
        _dao.Verify(d => d.LinkRooms(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<IReadOnlyList<RoomMapState>>()), Times.Never);

        _dao.Verify(d => d.UnlinkRooms(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<IReadOnlyList<RoomMapState>>()), Times.Never);
    }

    private void VerifyNoLegacyWrites()
    {
        _dao.Verify(d => d.AddRoom(It.IsAny<Room>()), Times.Never);
        _dao.Verify(d => d.UpdateRoom(It.IsAny<Room>()), Times.Never);
        _dao.Verify(d => d.UpdateAllRooms(It.IsAny<List<Room>>()), Times.Never);
        _dao.Verify(d => d.DeleteRoom(It.IsAny<Room>()), Times.Never);
    }

    private void VerifyNoWrites()
    {
        _dao.Verify(d => d.MoveRoom(
            It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<IReadOnlyList<RoomMapState>>()), Times.Never);

        VerifyNoLinkOrUnlink();
        VerifyNoLegacyWrites();
    }

    #endregion
}