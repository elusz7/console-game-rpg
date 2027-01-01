using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class RoomManagementTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRoomDao> _dao = null!;
    private Mock<IMapHelper> _mapHelper = null!;
    private RoomManagement _management = null!;

    private Room _entrance = null!;
    private Room _bridge = null!;
    private Room _hall = null!;
    private Room _vault = null!;
    private List<Room> _rooms = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new(MockBehavior.Strict);
        _output = new();
        _dao = new(MockBehavior.Strict);
        _mapHelper = new(MockBehavior.Strict);

        _management = new RoomManagement(
            _input.Object, _output.Object, _dao.Object, _mapHelper.Object);

        _entrance = NewRoom(1, "Entrance", true);
        _bridge = NewRoom(2, "Bridge");
        _hall = NewRoom(3, "Hall", true);
        _vault = NewRoom(4, "Vault");

        ConnectNorth(_entrance, _bridge);
        ConnectNorth(_bridge, _hall);
        ConnectNorth(_hall, _vault);

        _rooms = [_entrance, _bridge, _hall, _vault];
    }

    #region Constructor Tests

    [TestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("roomDao")]
    [DataRow("mapHelper")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new RoomManagement(
                parameter == "inputManager" ? null! : _input.Object,
                parameter == "outputManager" ? null! : _output.Object,
                parameter == "roomDao" ? null! : _dao.Object,
                parameter == "mapHelper" ? null! : _mapHelper.Object));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Menu Navigation

    [TestMethod]
    public void Menu_Back_ReturnsImmediately()
    {
        SetupChoices(0);

        _management.Menu();

        VerifyChoices(1);

        _output.Verify(o => o.Clear(), Times.Exactly(2));
        _dao.VerifyNoOtherCalls();
        _mapHelper.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Menu_DisplaysAvailableOptions()
    {
        SetupChoices(0);

        _management.Menu();

        VerifyMessage("=== Room Management ===");
        VerifyMessage("1. Create Room");
        VerifyMessage("2. Edit Room Description");
        VerifyMessage("3. Delete Room");
        VerifyMessage("0. Back");

        VerifyChoices(1);
        VerifyNoWrites();
    }

    #endregion

    #region Room Creation

    [TestMethod]
    public void Menu_CreateRoom_NoAvailablePlacements_DoesNotPromptOrWrite()
    {
        SetupChoices(1, 0);
        SetupPlacements([]);

        _management.Menu();

        VerifyMessage("No available room placements.");
        VerifyNoRoomSelection();
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_CreateRoom_MissingEntrance_DisplaysFailure()
    {
        SetupChoices(1, 0);

        _dao.Setup(d => d.GetRoomsForAdministration())
            .Returns([_bridge, _hall, _vault]);

        _management.Menu();

        VerifyMessage("Room creation failed:");
        VerifyMessage("Entrance (ID: 1) is missing");

        VerifyNoRoomSelection();
        VerifyNoConfirmation();
        VerifyNoWrites();
        VerifyChoices(2);
    }

    [TestMethod]
    public void Menu_CreateRoom_Confirmed_UsesExplicitCreationOperation()
    {
        var before = Snapshot();

        SetupChoices(1, 0);
        SetupCreation();

        _input.Setup(i => i.ConfirmAction("creation of room [Library]"))
            .Returns(() =>
            {
                AssertUnchanged(before);
                return true;
            });

        _dao.Setup(d => d.CreateConnectedRoom(
                "Library", "A quiet library.", _entrance.Id, "East",
                It.Is<IReadOnlyList<RoomMapState>>(s => s.SequenceEqual(before))))
            .Callback(() => AssertUnchanged(before));

        _management.Menu();

        _dao.Verify(d => d.CreateConnectedRoom(
            "Library", "A quiet library.", _entrance.Id, "East",
            It.Is<IReadOnlyList<RoomMapState>>(s => s.SequenceEqual(before))), Times.Once);

        VerifyMessage("Room names cannot be changed after creation.");
        VerifyMessage("Room [Library] created successfully.");
        AssertUnchanged(before);
        VerifyNoLegacyWrites();
    }

    [TestMethod]
    public void Menu_CreateRoom_SingleDirection_DoesNotPromptForDirection()
    {
        SetupChoices(1, 0);
        SetupCreation("East");

        Confirm("creation of room [Library]", true);

        _dao.Setup(d => d.CreateConnectedRoom(
            "Library", "A quiet library.", _entrance.Id, "East",
            It.IsAny<IReadOnlyList<RoomMapState>>()));

        _management.Menu();

        _input.Verify(i => i.Selector(
            It.IsAny<List<string>>(),
            It.IsAny<Func<string, string>>(),
            DirectionPrompt,
            It.IsAny<Func<string, ConsoleColor>?>()), Times.Never);

        _dao.Verify(d => d.CreateConnectedRoom(
            "Library", "A quiet library.", _entrance.Id, "East",
            It.IsAny<IReadOnlyList<RoomMapState>>()), Times.Once);
    }

    [TestMethod]
    public void Menu_CreateRoom_InvalidAndDuplicateNames_RetriesAndTrimsInput()
    {
        SetupChoices(1, 0);
        SetupCreation();

        _input.SetupSequence(i => i.ReadOptionalString(NamePrompt, null))
            .Returns("   ")
            .Returns(new string('X', Room.MaxNameLength + 1))
            .Returns(" Bridge ")
            .Returns(" Library ");

        _dao.Setup(d => d.RoomExists("Bridge")).Returns(true);

        SetupText(DescriptionPrompt, "  A quiet library.  ");
        Confirm("creation of room [Library]", true);

        _dao.Setup(d => d.CreateConnectedRoom(
            "Library", "A quiet library.", _entrance.Id, "East",
            It.IsAny<IReadOnlyList<RoomMapState>>()));

        _management.Menu();

        VerifyMessage($"Room name must contain 1 to {Room.MaxNameLength} characters.");
        VerifyMessage("A room with that name already exists.");

        _input.Verify(i => i.ReadOptionalString(NamePrompt, null), Times.Exactly(4));

        _dao.Verify(d => d.RoomExists(It.IsAny<string>()), Times.Exactly(2));
        _dao.Verify(d => d.RoomExists("Bridge"), Times.Once);
        _dao.Verify(d => d.RoomExists("Library"), Times.Once);

        _dao.Verify(d => d.CreateConnectedRoom(
            "Library", "A quiet library.", _entrance.Id, "East",
            It.IsAny<IReadOnlyList<RoomMapState>>()), Times.Once);
    }

    [TestMethod]
    public void Menu_CreateRoom_EmptyDescription_Retries()
    {
        SetupChoices(1, 0);
        SetupCreation();

        _input.SetupSequence(i => i.ReadOptionalString(DescriptionPrompt, null))
            .Returns("")
            .Returns("  ")
            .Returns("A quiet library.");

        Confirm("creation of room [Library]", true);

        _dao.Setup(d => d.CreateConnectedRoom(
            "Library", "A quiet library.", _entrance.Id, "East",
            It.IsAny<IReadOnlyList<RoomMapState>>()));

        _management.Menu();

        VerifyMessage("Room description cannot be empty.");

        _input.Verify(i => i.ReadOptionalString(DescriptionPrompt, null), Times.Exactly(3));

        _dao.Verify(d => d.CreateConnectedRoom(
            "Library", "A quiet library.", _entrance.Id, "East",
            It.IsAny<IReadOnlyList<RoomMapState>>()), Times.Once);
    }

    [TestMethod]
    public void Menu_CreateRoom_ParentFormatter_ExplicitlyIdentifiesEntrance()
    {
        SetupChoices(1, 0);
        SetupPlacements(new()
        {
            [_entrance] = ["East", "West"]
        });

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                ParentPrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> formatter,
                string _, Func<Room, ConsoleColor>? _) =>
            {
                CollectionAssert.AreEqual(new[] { _entrance }, rooms);

                var label = formatter(_entrance);

                StringAssert.Contains(label, "Entrance");
                StringAssert.Contains(label, "ID: 1");
                StringAssert.Contains(label, "cannot edit, move or delete");
                StringAssert.Contains(label, "East");
                StringAssert.Contains(label, "West");

                return null;
            });

        _management.Menu();

        VerifyNoWrites();
        VerifyNoConfirmation();
    }

    [TestMethod]
    [DataRow("parent")]
    [DataRow("direction")]
    [DataRow("name")]
    [DataRow("description")]
    [DataRow("confirmation")]
    public void Menu_CreateRoom_Cancelled_DoesNotWriteOrMutateGraph(string stage)
    {
        var before = Snapshot();

        SetupChoices(1, 0);
        SetupCreation();

        switch (stage)
        {
            case "parent":
                SelectRoom(ParentPrompt, null);
                break;

            case "direction":
                SelectDirection(null);
                break;

            case "name":
                SetupText(NamePrompt, null);
                break;

            case "description":
                SetupText(DescriptionPrompt, null);
                break;

            case "confirmation":
                Confirm("creation of room [Library]", false);
                break;
        }

        _management.Menu();

        VerifyMessage("Room creation cancelled.");
        AssertUnchanged(before);
        VerifyNoWrites();

        if (stage != "confirmation")
            VerifyNoConfirmation();

        if (stage is "parent" or "direction")
            _input.Verify(i => i.ReadOptionalString(NamePrompt, null), Times.Never);
    }

    #endregion

    #region Room Description Editing

    [TestMethod]
    public void Menu_EditRoom_OnlyEntranceExists_DoesNotPrompt()
    {
        SetupChoices(2, 0);
        _dao.Setup(d => d.GetRoomsForAdministration()).Returns([_entrance]);

        _management.Menu();

        VerifyMessage("The Entrance (ID: 1) cannot be edited.");
        VerifyMessage("No rooms available to edit.");
        VerifyNoRoomSelection();
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_EditRoom_ExcludesEntranceButAllowsOtherCoreRooms()
    {
        SetupChoices(2, 0);
        SetupRoomQuery();

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                EditPrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> formatter,
                string _, Func<Room, ConsoleColor>? _) =>
            {
                Assert.IsFalse(rooms.Contains(_entrance));
                Assert.IsTrue(rooms.Contains(_hall));
                Assert.IsTrue(rooms.Contains(_bridge));

                StringAssert.Contains(formatter(_hall), "Core: cannot delete");

                return null;
            });

        _management.Menu();

        VerifyNoWrites();
        VerifyNoConfirmation();
    }

    [TestMethod]
    public void Menu_EditRoom_EntranceReturnedBySelector_IsRejected()
    {
        SetupChoices(2, 0);
        SetupRoomQuery();
        SelectRoom(EditPrompt, _entrance);

        _management.Menu();

        VerifyMessage("Room update failed: The entrance cannot be edited.");
        VerifyNoConfirmation();
        VerifyNoWrites();

        _input.Verify(i => i.ReadOptionalString(It.IsAny<string>(), null), Times.Never);
    }

    [TestMethod]
    public void Menu_EditRoom_Confirmed_AppliesOnlyDescriptionOperation()
    {
        var before = Snapshot();

        SetupChoices(2, 0);
        SetupEdit(_bridge);

        _input.Setup(i => i.ConfirmAction(SavePrompt(_bridge)))
            .Returns(() =>
            {
                AssertUnchanged(before);
                return true;
            });

        _dao.Setup(d => d.UpdateRoomDescription(
                _bridge.Id, OriginalDescription, UpdatedDescription))
            .Callback(() => AssertUnchanged(before));

        _management.Menu();

        _dao.Verify(d => d.UpdateRoomDescription(
            _bridge.Id, OriginalDescription, UpdatedDescription), Times.Once);

        VerifyMessage("Room [Bridge] updated successfully.");
        AssertUnchanged(before);
        VerifyNoLegacyWrites();
    }

    [TestMethod]
    public void Menu_EditRoom_CoreRoom_DescriptionCanBeUpdated()
    {
        SetupChoices(2, 0);
        SetupEdit(_hall);
        Confirm(SavePrompt(_hall), true);

        _dao.Setup(d => d.UpdateRoomDescription(
            _hall.Id, OriginalDescription, UpdatedDescription));

        _management.Menu();

        _dao.Verify(d => d.UpdateRoomDescription(
            _hall.Id, OriginalDescription, UpdatedDescription), Times.Once);

        VerifyMessage("Room [Hall] updated successfully.");
        Assert.IsTrue(_hall.IsCore);
    }

    [TestMethod]
    public void Menu_EditRoom_EmptyDescription_RetriesAndTrimsInput()
    {
        SetupChoices(2, 0);
        SetupEdit(_bridge);

        _input.SetupSequence(i => i.ReadOptionalString(EditDescriptionPrompt, null))
            .Returns("")
            .Returns("   ")
            .Returns($"  {UpdatedDescription}  ");

        Confirm(SavePrompt(_bridge), true);

        _dao.Setup(d => d.UpdateRoomDescription(
            _bridge.Id, OriginalDescription, UpdatedDescription));

        _management.Menu();

        VerifyMessage("Room description cannot be empty.");

        _input.Verify(i => i.ReadOptionalString(EditDescriptionPrompt, null), Times.Exactly(3));

        _dao.Verify(d => d.UpdateRoomDescription(
            _bridge.Id, OriginalDescription, UpdatedDescription), Times.Once);
    }

    [TestMethod]
    public void Menu_EditRoom_UnchangedDescription_DoesNotConfirmOrWrite()
    {
        SetupChoices(2, 0);
        SetupEdit(_bridge);

        SetupText(EditDescriptionPrompt, $"  {OriginalDescription}  ");

        _management.Menu();

        VerifyMessage("No changes to save.");
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    [DataRow("selection")]
    [DataRow("description")]
    [DataRow("confirmation")]
    public void Menu_EditRoom_Cancelled_DoesNotMutateRoom(string stage)
    {
        var before = Snapshot();

        SetupChoices(2, 0);
        SetupEdit(_bridge);

        switch (stage)
        {
            case "selection":
                SelectRoom(EditPrompt, null);
                break;

            case "description":
                SetupText(EditDescriptionPrompt, null);
                break;

            case "confirmation":
                Confirm(SavePrompt(_bridge), false);
                break;
        }

        _management.Menu();

        VerifyMessage("Room editing cancelled.");
        AssertUnchanged(before);
        VerifyNoWrites();

        if (stage != "confirmation")
            VerifyNoConfirmation();
    }

    #endregion

    #region Room Deletion

    [TestMethod]
    public void Menu_DeleteRoom_OnlyProtectedRoomsExist_DoesNotPrompt()
    {
        SetupChoices(3, 0);

        _dao.Setup(d => d.GetRoomsForAdministration())
            .Returns([_entrance, _hall]);

        _management.Menu();

        VerifyMessage("Core rooms and the Entrance (ID: 1) cannot be deleted.");
        VerifyMessage("No rooms available to delete.");

        VerifyNoRoomSelection();
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_DeleteRoom_ExcludesEntranceAndCoreRooms()
    {
        SetupChoices(3, 0);
        SetupRoomQuery();

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                DeletePrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> _,
                string _, Func<Room, ConsoleColor>? _) =>
            {
                CollectionAssert.AreEquivalent(
                    new[] { _bridge, _vault }, rooms.ToArray());

                return null;
            });

        _management.Menu();

        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void Menu_DeleteRoom_ProtectedRoomReturnedBySelector_IsRejected(int id)
    {
        var before = Snapshot();

        SetupChoices(3, 0);
        SetupRoomQuery();

        SelectRoom(DeletePrompt, _rooms.Single(r => r.Id == id));

        _management.Menu();

        VerifyMessage("Room deletion failed: Core rooms and the entrance cannot be deleted.");

        AssertUnchanged(before);
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_DeleteRoom_Confirmed_UsesExplicitDeletionOperation()
    {
        var before = Snapshot();

        SetupChoices(3, 0);
        SetupDeletion(_bridge);

        _input.Setup(i => i.ConfirmAction(RemovePrompt(_bridge)))
            .Returns(() =>
            {
                AssertUnchanged(before);
                return true;
            });

        _dao.Setup(d => d.DeleteRoomForAdministration(
                _bridge.Id,
                It.Is<IReadOnlyList<RoomMapState>>(s => s.SequenceEqual(before))))
            .Callback(() => AssertUnchanged(before));

        _management.Menu();

        _dao.Verify(d => d.DeleteRoomForAdministration(
            _bridge.Id,
            It.Is<IReadOnlyList<RoomMapState>>(s => s.SequenceEqual(before))), Times.Once);

        VerifyMessage("Room [Bridge] deleted successfully.");
        VerifyMessage("Players and monsters are not deleted.");

        AssertUnchanged(before);
        VerifyNoLegacyWrites();
    }

    [TestMethod]
    public void Menu_DeleteRoom_Bridge_WarnsAboutNewlyDisconnectedRooms()
    {
        var orphan = NewRoom(5, "Orphan");
        _rooms.Add(orphan);

        SetupChoices(3, 0);
        SetupDeletion(_bridge);
        Confirm(RemovePrompt(_bridge), false);

        _management.Menu();

        _output.Verify(o => o.WriteLine(
            It.Is<string>(s =>
                s.Contains("Rooms that will lose their path to the entrance:") &&
                s.Contains("Hall") &&
                s.Contains("Vault") &&
                !s.Contains("Orphan") &&
                s.Contains("Their surviving connections will be preserved.")),
            ConsoleColor.Yellow), Times.Once);

        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_DeleteRoom_Leaf_DoesNotWarnAboutDisconnectedRooms()
    {
        SetupChoices(3, 0);
        SetupDeletion(_vault);
        Confirm(RemovePrompt(_vault), false);

        _management.Menu();

        _output.Verify(o => o.WriteLine(
            It.Is<string>(s => s.Contains("Rooms that will lose their path to the entrance:")),
            It.IsAny<ConsoleColor>()), Times.Never);

        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_DeleteRoom_SelectionCancelled_DoesNotWrite()
    {
        var before = Snapshot();

        SetupChoices(3, 0);
        SetupDeletion(null);

        _management.Menu();

        VerifyMessage("Room deletion cancelled.");
        AssertUnchanged(before);
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_DeleteRoom_ConfirmationDeclined_DoesNotMutateGraph()
    {
        var before = Snapshot();

        SetupChoices(3, 0);
        SetupDeletion(_bridge);
        Confirm(RemovePrompt(_bridge), false);

        _management.Menu();

        VerifyMessage("Room deletion cancelled.");
        AssertUnchanged(before);
        VerifyNoWrites();
    }

    #endregion

    #region Failure Handling

    [TestMethod]
    [DataRow(1, false, "Room creation")]
    [DataRow(1, true, "Room creation")]
    [DataRow(2, false, "Room update")]
    [DataRow(2, true, "Room update")]
    [DataRow(3, false, "Room deletion")]
    [DataRow(3, true, "Room deletion")]
    public void Menu_ExpectedPersistenceFailure_DisplaysErrorAndReturnsToMenu(
        int choice, bool databaseFailure, string operation)
    {
        var before = Snapshot();

        Exception expected = databaseFailure
            ? new DbUpdateException("Injected persistence failure")
            : new InvalidOperationException("Injected persistence failure");

        SetupChoices(choice, 0);
        SetupFailedOperation(choice, expected);

        _management.Menu();

        _output.Verify(o => o.WriteLine(
            $"{operation} failed: Injected persistence failure",
            ConsoleColor.Red), Times.Once);

        VerifyChoices(2);
        VerifyAttemptedWrite(choice);
        AssertUnchanged(before);
        VerifyNoLegacyWrites();
        VerifyNoSuccessMessage();
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Menu_UnexpectedPersistenceFailure_PropagatesException(int choice)
    {
        var before = Snapshot();
        var expected = new ApplicationException("Unexpected failure");

        SetupChoices(choice);
        SetupFailedOperation(choice, expected);

        var actual = Assert.ThrowsException<ApplicationException>(
            () => _management.Menu());

        Assert.AreSame(expected, actual);
        AssertUnchanged(before);
        VerifyAttemptedWrite(choice);
        VerifyNoSuccessMessage();
    }

    [TestMethod]
    public void Menu_EditRoom_SecondOperation_RetrievesFreshRoomCollection()
    {
        var refreshedRoom = NewRoom(_bridge.Id, _bridge.Name);
        refreshedRoom.Description = UpdatedDescription;

        SetupChoices(2, 2, 0);

        _dao.SetupSequence(d => d.GetRoomsForAdministration())
            .Returns(_rooms)
            .Returns([_entrance, refreshedRoom])
            .Throws(new InvalidOperationException("Unexpected additional room query."));

        _input.SetupSequence(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                EditPrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns(_bridge)
            .Returns(refreshedRoom);

        _input.SetupSequence(i => i.ReadOptionalString(EditDescriptionPrompt, null))
            .Returns(UpdatedDescription)
            .Returns("Second description.");

        Confirm(SavePrompt(_bridge), true);

        _dao.Setup(d => d.UpdateRoomDescription(
            _bridge.Id, OriginalDescription, UpdatedDescription));

        _dao.Setup(d => d.UpdateRoomDescription(
            _bridge.Id, UpdatedDescription, "Second description."));

        _management.Menu();

        _dao.Verify(d => d.GetRoomsForAdministration(), Times.Exactly(2));

        _dao.Verify(d => d.UpdateRoomDescription(
            _bridge.Id, OriginalDescription, UpdatedDescription), Times.Once);

        _dao.Verify(d => d.UpdateRoomDescription(
            _bridge.Id, UpdatedDescription, "Second description."), Times.Once);

        VerifyChoices(3);
    }

    #endregion

    #region Helpers

    private const string OriginalDescription = "Original description.";
    private const string UpdatedDescription = "Updated description.";

    private const string ParentPrompt = "Select the room to add onto";
    private const string DirectionPrompt = "Select the direction for the new room";
    private const string NamePrompt = "Enter room name";
    private const string DescriptionPrompt = "Enter room description";
    private const string EditPrompt = "Select room to edit";
    private const string EditDescriptionPrompt = "Enter new room description";
    private const string DeletePrompt = "Select room to delete";

    private static string SavePrompt(Room room) =>
        $"saving changes to room [{room.Name}] (ID: {room.Id})";

    private static string RemovePrompt(Room room) =>
        $"deletion of room [{room.Name}] (ID: {room.Id})";

    private static Room NewRoom(int id, string name, bool isCore = false) =>
        new(name, OriginalDescription)
        {
            Id = id,
            IsCore = isCore
        };

    private static void ConnectNorth(Room from, Room to)
    {
        from.North = to;
        from.NorthId = to.Id;

        to.South = from;
        to.SouthId = from.Id;
    }

    private RoomMapState[] Snapshot() => RoomMapState.Capture(_rooms);

    private void AssertUnchanged(RoomMapState[] before)
    {
        CollectionAssert.AreEqual(before, Snapshot());

        foreach (var room in _rooms)
        {
            Assert.AreEqual(room.NorthId, room.North?.Id);
            Assert.AreEqual(room.SouthId, room.South?.Id);
            Assert.AreEqual(room.EastId, room.East?.Id);
            Assert.AreEqual(room.WestId, room.West?.Id);
        }
    }

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(3, true));

        foreach (var choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new ApplicationException("Unexpected additional room menu input."));
    }

    private void SetupText(string prompt, string? value) =>
        _input.Setup(i => i.ReadOptionalString(prompt, null)).Returns(value);

    private void Confirm(string prompt, bool confirmed) =>
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(confirmed);

    private void SetupRoomQuery() =>
        _dao.Setup(d => d.GetRoomsForAdministration()).Returns(_rooms);

    private void SelectRoom(string prompt, Room? selected) =>
        _input.Setup(i => i.Selector(
            It.IsAny<List<Room>>(),
            It.IsAny<Func<Room, string>>(),
            prompt,
            It.IsAny<Func<Room, ConsoleColor>?>())).Returns(selected);

    private void SelectDirection(string? selected) =>
        _input.Setup(i => i.Selector(
            It.IsAny<List<string>>(),
            It.IsAny<Func<string, string>>(),
            DirectionPrompt,
            It.IsAny<Func<string, ConsoleColor>?>())).Returns(selected);

    private void SetupPlacements(Dictionary<Room, List<string>> placements)
    {
        SetupRoomQuery();

        _mapHelper.Setup(m => m.GetRoomGrid(_entrance))
            .Returns(new Dictionary<(int x, int y), Room>
            {
                [(0, 0)] = _entrance,
                [(0, 1)] = _bridge,
                [(0, 2)] = _hall,
                [(0, 3)] = _vault
            });

        _mapHelper.Setup(m => m.GetAvailableDirections2(
                It.Is<List<Room>>(rooms => rooms.SequenceEqual(_rooms)), null))
            .Returns(placements);
    }

    private void SetupCreation(params string[] directions)
    {
        if (directions.Length == 0)
            directions = ["East", "West"];

        SetupPlacements(new()
        {
            [_entrance] = directions.ToList()
        });

        SelectRoom(ParentPrompt, _entrance);

        if (directions.Length > 1)
            SelectDirection("East");

        SetupText(NamePrompt, "Library");
        SetupText(DescriptionPrompt, "A quiet library.");

        _dao.Setup(d => d.RoomExists("Library")).Returns(false);
    }

    private void SetupEdit(Room room)
    {
        SetupRoomQuery();
        SelectRoom(EditPrompt, room);
        SetupText(EditDescriptionPrompt, UpdatedDescription);
    }

    private void SetupDeletion(Room? room)
    {
        SetupRoomQuery();
        SelectRoom(DeletePrompt, room);
    }

    private void SetupFailedOperation(int choice, Exception exception)
    {
        switch (choice)
        {
            case 1:
                SetupCreation();
                Confirm("creation of room [Library]", true);

                _dao.Setup(d => d.CreateConnectedRoom(
                        "Library", "A quiet library.", _entrance.Id, "East",
                        It.IsAny<IReadOnlyList<RoomMapState>>()))
                    .Throws(exception);
                break;

            case 2:
                SetupEdit(_bridge);
                Confirm(SavePrompt(_bridge), true);

                _dao.Setup(d => d.UpdateRoomDescription(
                        _bridge.Id, OriginalDescription, UpdatedDescription))
                    .Throws(exception);
                break;

            case 3:
                SetupDeletion(_bridge);
                Confirm(RemovePrompt(_bridge), true);

                _dao.Setup(d => d.DeleteRoomForAdministration(
                        _bridge.Id, It.IsAny<IReadOnlyList<RoomMapState>>()))
                    .Throws(exception);
                break;
        }
    }

    private void VerifyAttemptedWrite(int choice)
    {
        _dao.Verify(d => d.CreateConnectedRoom(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<RoomMapState>>()),
            Times.Exactly(choice == 1 ? 1 : 0));

        _dao.Verify(d => d.UpdateRoomDescription(
            It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Exactly(choice == 2 ? 1 : 0));

        _dao.Verify(d => d.DeleteRoomForAdministration(
            It.IsAny<int>(), It.IsAny<IReadOnlyList<RoomMapState>>()),
            Times.Exactly(choice == 3 ? 1 : 0));
    }

    private void VerifyNoRoomSelection() =>
        _input.Verify(i => i.Selector(
            It.IsAny<List<Room>>(),
            It.IsAny<Func<Room, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Room, ConsoleColor>?>()), Times.Never);

    private void VerifyNoConfirmation() =>
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

    private void VerifyChoices(int count) =>
        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Exactly(count));

    private void VerifyMessage(string expected) =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(s => s.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.AtLeastOnce);

    private void VerifyNoSuccessMessage() =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(s => s.Contains("successfully")),
            ConsoleColor.Green), Times.Never);

    private void VerifyNoLegacyWrites()
    {
        _dao.Verify(d => d.AddRoom(It.IsAny<Room>()), Times.Never);
        _dao.Verify(d => d.UpdateRoom(It.IsAny<Room>()), Times.Never);
        _dao.Verify(d => d.UpdateAllRooms(It.IsAny<List<Room>>()), Times.Never);
        _dao.Verify(d => d.DeleteRoom(It.IsAny<Room>()), Times.Never);
    }

    private void VerifyNoWrites()
    {
        VerifyNoLegacyWrites();
        VerifyAttemptedWrite(0);
    }

    #endregion
}