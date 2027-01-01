using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace ConsoleGameTests.Integration.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class RoomConnectionManagementIntegrationTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<GameContext> _options = null!;
    private GameContext _context = null!;

    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;

    private RoomDao _dao = null!;
    private MapHelper _mapHelper = null!;
    private RoomConnectionManagement _management = null!;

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
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();

        _options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = NewContext();
        _context.Database.EnsureCreated();

        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();

        var random = new Mock<IRandomProvider>(MockBehavior.Strict);

        _mapHelper = new MapHelper(random.Object);
        _dao = new RoomDao(_context, _mapHelper);

        _management = new RoomConnectionManagement(
            _input.Object, _output.Object, _dao, _mapHelper);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Room Movement

    [TestMethod]
    public void Menu_MoveRoom_Confirmed_PersistsNewReciprocalConnection()
    {
        // Arrange
        SeedChain();

        SetupChoices(1, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "East");

        Confirm("moving [Bridge] (ID: 2) to the East of [Entrance] (ID: 1)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(4, rooms.Count);

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[1].NorthId);

        Assert.IsNull(rooms[2].North);
        Assert.IsNull(rooms[2].South);

        Assert.IsNull(rooms[3].South);
        Assert.IsNull(rooms[3].SouthId);

        AssertConnection(rooms[1], rooms[2], "East", "West");

        // Surviving disconnected rooms must retain their connection.
        AssertConnection(rooms[3], rooms[4], "North", "South");

        VerifyMessage("Room [Bridge] moved successfully.");
        VerifyMessage("Rooms that will lose their path to the entrance:");

        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_MoveRoom_Declined_PreservesCompleteMap()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        SetupChoices(1, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "East");

        Confirm("moving [Bridge] (ID: 2) to the East of [Entrance] (ID: 1)", false);

        // Act
        _management.Menu();

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());

        VerifyMessage(CancelledMessage);
        AssertNoPendingChanges();

        // Prove that abandoned changes cannot leak into
        // a subsequent unrelated SaveChanges call.
        FlushUnrelatedWrite(original);
    }

    [TestMethod]
    public void Menu_MoveRoom_DirectionCancelled_DoesNotPersistChanges()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        SetupChoices(1, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, null);

        // Act
        _management.Menu();

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

        VerifyMessage(CancelledMessage);
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_MoveRoom_CoreRoomOtherThanEntrance_CanBeMoved()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Core Hall", true));

        Connect(1, 2, "North");

        SetupChoices(1, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "East");

        Confirm("moving [Core Hall] (ID: 2) to the East of [Entrance] (ID: 1)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        Assert.IsTrue(rooms[1].IsCore);
        Assert.IsTrue(rooms[2].IsCore);

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[2].South);

        AssertConnection(rooms[1], rooms[2], "East", "West");
    }

    [TestMethod]
    public void Menu_MoveRoom_PreservesRoomDefinitionsAndIdentity()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        SetupChoices(1, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "East");

        Confirm("moving [Bridge] (ID: 2) to the East of [Entrance] (ID: 1)", true);

        // Act
        _management.Menu();

        // Assert
        var saved = Snapshot();

        Assert.AreEqual(original.Length, saved.Length);

        foreach (var before in original)
        {
            var after = saved.Single(r => r.Id == before.Id);

            Assert.AreEqual(before.Name, after.Name);
            Assert.AreEqual(before.Description, after.Description);
            Assert.AreEqual(before.IsCore, after.IsCore);
        }
    }

    #endregion

    #region Room Reconnection

    [TestMethod]
    public void Menu_ReconnectRoom_Confirmed_ReconnectsUnreachableRoom()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Disconnected Room", false));

        SetupChoices(2, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "North");

        Confirm("moving [Disconnected Room] (ID: 2) to the North of [Entrance] (ID: 1)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        AssertConnection(rooms[1], rooms[2], "North", "South");

        var disconnected = _mapHelper.FindUnconnectedRooms(rooms[1], rooms.Values.ToList());

        Assert.AreEqual(0, disconnected.Count);

        VerifyMessage("Room [Disconnected Room] moved successfully.");
    }

    [TestMethod]
    public void Menu_ReconnectRoom_Declined_PreservesDisconnectedState()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Disconnected Room", false));

        var original = Snapshot();

        SetupChoices(2, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "North");

        Confirm("moving [Disconnected Room] (ID: 2) to the North of [Entrance] (ID: 1)", false);

        // Act
        _management.Menu();

        // Assert
        FlushUnrelatedWrite(original);

        VerifyMessage(CancelledMessage);
    }

    [TestMethod]
    public void Menu_ReconnectRoom_OnlyUnreachableRoomsAreAvailable()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Connected Room", false),
            (3, "Disconnected Room", false));

        Connect(1, 2, "North");

        var original = Snapshot();

        SetupChoices(2, 0);

        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                MovePrompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> formatter,
                string prompt, Func<Room, ConsoleColor>? color) =>
            {
                CollectionAssert.AreEqual(
                    new[] { 3 },
                    rooms.Select(r => r.Id).ToArray());

                return null;
            });

        // Act
        _management.Menu();

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());

        VerifyMessage(CancelledMessage);
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_ReconnectRoom_DisconnectedGroup_PreservesUnaffectedConnections()
    {
        // Arrange
        SeedChain();

        _dao.UnlinkRooms(1, 2, "North", Snapshot());

        SetupChoices(2, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "East");

        Confirm("moving [Bridge] (ID: 2) to the East of [Entrance] (ID: 1)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        AssertConnection(rooms[1], rooms[2], "East", "West");
        AssertConnection(rooms[3], rooms[4], "North", "South");

        Assert.IsNull(rooms[2].North);
        Assert.IsNull(rooms[3].South);

        var disconnected = _mapHelper.FindUnconnectedRooms(rooms[1], rooms.Values.ToList());

        CollectionAssert.AreEquivalent(
            new[] { 3, 4 },
            disconnected.Select(r => r.Id).ToArray());
    }

    #endregion

    #region Linking Adjacent Rooms

    [TestMethod]
    public void Menu_LinkAdjacentRooms_Confirmed_PersistsBothDirections()
    {
        // Arrange
        SeedUnlinkedSquare();

        SetupChoices(3, 0);
        SelectLink(true);

        Confirm("linking [Corner Room] (ID: 4) to [East Room] (ID: 3)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(4, rooms.Count);

        AssertConnection(rooms[4], rooms[3], "South", "North");

        AssertConnection(rooms[1], rooms[2], "North", "South");
        AssertConnection(rooms[1], rooms[3], "East", "West");
        AssertConnection(rooms[2], rooms[4], "East", "West");

        VerifyMessage("Rooms linked successfully.");
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_LinkAdjacentRooms_ConfirmationDeclined_DoesNotPersistConnection()
    {
        // Arrange
        SeedUnlinkedSquare();
        var original = Snapshot();

        SetupChoices(3, 0);
        SelectLink(true);

        Confirm("linking [Corner Room] (ID: 4) to [East Room] (ID: 3)", false);

        // Act
        _management.Menu();

        // Assert
        FlushUnrelatedWrite(original);

        VerifyMessage(CancelledMessage);
    }

    [TestMethod]
    public void Menu_LinkAdjacentRooms_SelectionCancelled_DoesNotPersistConnection()
    {
        // Arrange
        SeedUnlinkedSquare();
        var original = Snapshot();

        SetupChoices(3, 0);
        SelectLink(false);

        // Act
        _management.Menu();

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_LinkAdjacentRooms_SecondAttempt_RefreshesAvailablePairs()
    {
        // Arrange
        SeedUnlinkedSquare();

        SetupChoices(3, 3, 0);
        SelectLink(true);

        Confirm("linking [Corner Room] (ID: 4) to [East Room] (ID: 3)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        AssertConnection(rooms[4], rooms[3], "South", "North");

        VerifyMessage("Rooms linked successfully.");
        VerifyMessage("No unlinked neighboring rooms are available.");

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once);
    }

    #endregion

    #region Connection Removal

    [TestMethod]
    public void Menu_RemoveConnection_Confirmed_PreservesRemainingDisconnectedGroup()
    {
        // Arrange
        SeedChain();

        SetupChoices(4, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");

        Confirm("removing the connection between [Entrance] (ID: 1) and [Bridge] (ID: 2)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(4, rooms.Count);

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[1].NorthId);

        Assert.IsNull(rooms[2].South);
        Assert.IsNull(rooms[2].SouthId);

        AssertConnection(rooms[2], rooms[3], "North", "South");
        AssertConnection(rooms[3], rooms[4], "North", "South");

        VerifyMessage("Room connection removed successfully.");
        VerifyMessage("Rooms that will lose their path to the entrance:");
        VerifyMessage("Their surviving connections will be preserved.");

        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_RemoveConnection_AlternatePathExists_PreservesFullReachability()
    {
        // Arrange
        SeedUnlinkedSquare();

        Connect(4, 3, "South");

        SetupChoices(4, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");

        Confirm("removing the connection between [Entrance] (ID: 1) and [North Room] (ID: 2)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[2].South);

        AssertConnection(rooms[1], rooms[3], "East", "West");
        AssertConnection(rooms[3], rooms[4], "North", "South");
        AssertConnection(rooms[4], rooms[2], "West", "East");

        Assert.AreEqual(0, _mapHelper.FindUnconnectedRooms(rooms[1], rooms.Values.ToList()).Count);

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("Rooms that will lose their path")),
            It.IsAny<ConsoleColor>()), Times.Never);
    }

    [TestMethod]
    public void Menu_RemoveConnection_ConfirmationDeclined_PreservesConnection()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        SetupChoices(4, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");

        Confirm("removing the connection between [Entrance] (ID: 1) and [Bridge] (ID: 2)", false);

        // Act
        _management.Menu();

        // Assert
        FlushUnrelatedWrite(original);

        VerifyMessage(CancelledMessage);
    }

    [TestMethod]
    public void Menu_RemoveConnection_DirectionCancelled_PreservesConnection()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        SetupChoices(4, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, null);

        // Act
        _management.Menu();

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_RemoveConnection_SecondAttempt_RefreshesCurrentConnections()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Hallway", false));

        Connect(1, 2, "North");

        SetupChoices(4, 4, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");

        Confirm("removing the connection between [Entrance] (ID: 1) and [Hallway] (ID: 2)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(0, rooms[1].GetConnections().Count);
        Assert.AreEqual(0, rooms[2].GetConnections().Count);

        VerifyMessage("Room connection removed successfully.");
        VerifyMessage("No room connections are available to remove.");

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once);
    }

    #endregion

    #region Combined Operations

    [TestMethod]
    public void Menu_RemoveConnectionThenReconnectRoom_PersistsBothOperations()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Hallway", false));

        Connect(1, 2, "North");

        SetupChoices(4, 2, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");

        Confirm("removing the connection between [Entrance] (ID: 1) and [Hallway] (ID: 2)", true);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "East");

        Confirm("moving [Hallway] (ID: 2) to the East of [Entrance] (ID: 1)", true);

        // Act
        _management.Menu();

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(2, rooms.Count);

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[2].South);

        AssertConnection(rooms[1], rooms[2], "East", "West");

        VerifyMessage("Room connection removed successfully.");
        VerifyMessage("Room [Hallway] moved successfully.");

        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_LinkThenUnlinkSameConnection_RestoresOriginalGraph()
    {
        // Arrange
        SeedUnlinkedSquare();

        var original = Snapshot();

        SetupChoices(3, 4, 0);

        SelectLink(true);

        Confirm("linking [Corner Room] (ID: 4) to [East Room] (ID: 3)", true);

        SelectRoom(RemoveRoomPrompt, 4);
        SelectDirection(RemoveDirectionPrompt, "South");

        Confirm("removing the connection between [Corner Room] (ID: 4) and [East Room] (ID: 3)", true);

        // Act
        _management.Menu();

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());

        VerifyMessage("Rooms linked successfully.");
        VerifyMessage("Room connection removed successfully.");

        AssertNoPendingChanges();
    }

    #endregion

    #region Database Failure and Stale Snapshot Recovery

    [TestMethod]
    [DataRow(1, "Room movement failed:")]
    [DataRow(2, "Room reconnection failed:")]
    [DataRow(3, "Room linking failed:")]
    [DataRow(4, "Connection removal failed:")]
    public void Menu_DatabaseFailure_RollsBackEntireOperation(int operation, string message)
    {
        // Arrange
        PrepareOperation(operation);
        var original = Snapshot();

        SetupChoices(operation, 0);

        _context.Database.ExecuteSqlRaw(
            "CREATE TRIGGER RejectRoomUpdate BEFORE UPDATE ON Rooms " +
            "BEGIN SELECT RAISE(ABORT, 'Injected room connection failure'); END;");

        // Act
        _management.Menu();

        // Assert
        VerifyMessage(message, ConsoleColor.Red);
        AssertNoPendingChanges();

        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomUpdate");

        // The failed graph mutation must not leak into a later write.
        FlushUnrelatedWrite(original);
    }

    [TestMethod]
    public void Menu_RemoveConnection_DatabaseFailure_AllowsSuccessfulRetry()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Hallway", false));

        Connect(1, 2, "North");

        var original = Snapshot();

        SetupChoices(4, 4, 0);

        SelectRoom(RemoveRoomPrompt, 1);
        SelectDirection(RemoveDirectionPrompt, "North");

        var prompt = "removing the connection between [Entrance] (ID: 1) and [Hallway] (ID: 2)";

        var confirmationCount = 0;

        _input.Setup(i => i.ConfirmAction(prompt)).Returns(() =>
        {
            confirmationCount++;

            if (confirmationCount == 2)
            {
                CollectionAssert.AreEqual(original, Snapshot());

                AssertNoPendingChanges();

                _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomUpdate");
            }

            return true;
        });

        _context.Database.ExecuteSqlRaw(
            "CREATE TRIGGER RejectRoomUpdate BEFORE UPDATE ON Rooms " +
            "BEGIN SELECT RAISE(ABORT, 'Injected room connection failure'); END;");

        // Act
        _management.Menu();

        // Assert
        Assert.AreEqual(2, confirmationCount);

        VerifyMessage("Connection removal failed:", ConsoleColor.Red);
        VerifyMessage("Room connection removed successfully.", ConsoleColor.Green);

        var rooms = LoadRooms();

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[1].NorthId);

        Assert.IsNull(rooms[2].South);
        Assert.IsNull(rooms[2].SouthId);

        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Menu_StaleSnapshotDetectedAfterConfirmation_DoesNotOverwriteNewerMap()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        SetupChoices(1, 0);

        SelectRoom(MovePrompt, 2);
        SelectRoom(ParentPrompt, 1);
        SelectDirection(DirectionPrompt, "East");

        _input.Setup(i => i.ConfirmAction(
            "moving [Bridge] (ID: 2) to the East of [Entrance] (ID: 1)"))
            .Returns(() =>
            {
                // Simulate an intervening write from a different context.
                using var db = NewContext();

                var room = db.Rooms.Single(r => r.Id == 3);
                room.Description = "Newer administrator update";

                db.SaveChanges();

                return true;
            });

        // Act
        _management.Menu();

        // Assert
        var expected = original.Select(r =>
            r.Id == 3
                ? r with { Description = "Newer administrator update" }
                : r).ToArray();

        CollectionAssert.AreEqual(expected, Snapshot());

        VerifyMessage("Room movement failed:", ConsoleColor.Red);
        VerifyMessage("The room map has changed.");

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("moved successfully")),
            ConsoleColor.Green), Times.Never);

        AssertNoPendingChanges();
    }

    #endregion

    #region Helpers

    private GameContext NewContext() => new(_options);

    private RoomMapState[] Snapshot()
    {
        using var db = NewContext();

        return RoomMapState.Capture(
            new RoomDao(db, _mapHelper).GetRoomsForAdministration());
    }

    private Dictionary<int, Room> LoadRooms()
    {
        using var db = NewContext();

        return new RoomDao(db, _mapHelper)
            .GetRoomsForAdministration()
            .ToDictionary(r => r.Id);
    }

    private void Seed(params (int Id, string Name, bool IsCore)[] definitions)
    {
        _context.Rooms.AddRange(definitions.Select(d => new Room(d.Name, "Original description")
        {
            Id = d.Id,
            IsCore = d.IsCore
        }));

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private void SeedChain()
    {
        Seed(
            (1, "Entrance", true),
            (2, "Bridge", false),
            (3, "Hall", false),
            (4, "Vault", false));

        Connect(1, 2, "North");
        Connect(2, 3, "North");
        Connect(3, 4, "North");
    }

    private void SeedUnlinkedSquare()
    {
        Seed(
            (1, "Entrance", true),
            (2, "North Room", false),
            (3, "East Room", false),
            (4, "Corner Room", false));

        Connect(1, 2, "North");
        Connect(1, 3, "East");
        Connect(2, 4, "East");
    }

    private void Connect(int fromId, int toId, string direction)
    {
        var from = _context.Rooms.Single(r => r.Id == fromId);
        var to = _context.Rooms.Single(r => r.Id == toId);

        _mapHelper.LinkRooms(from, to, direction);

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private void PrepareOperation(int choice)
    {
        switch (choice)
        {
            case 1:
                SeedChain();

                SelectRoom(MovePrompt, 2);
                SelectRoom(ParentPrompt, 1);
                SelectDirection(DirectionPrompt, "East");

                Confirm("moving [Bridge] (ID: 2) to the East of [Entrance] (ID: 1)", true);
                break;

            case 2:
                Seed(
                    (1, "Entrance", true),
                    (2, "Disconnected Room", false));

                SelectRoom(MovePrompt, 2);
                SelectRoom(ParentPrompt, 1);
                SelectDirection(DirectionPrompt, "North");

                Confirm("moving [Disconnected Room] (ID: 2) to the North of [Entrance] (ID: 1)", true);
                break;

            case 3:
                SeedUnlinkedSquare();
                SelectLink(true);

                Confirm("linking [Corner Room] (ID: 4) to [East Room] (ID: 3)", true);
                break;

            case 4:
                SeedChain();

                SelectRoom(RemoveRoomPrompt, 1);
                SelectDirection(RemoveDirectionPrompt, "North");

                Confirm("removing the connection between [Entrance] (ID: 1) and [Bridge] (ID: 2)", true);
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

    private void SelectRoom(string prompt, int? id) =>
        _input.Setup(i => i.Selector(
                It.IsAny<List<Room>>(),
                It.IsAny<Func<Room, string>>(),
                prompt,
                It.IsAny<Func<Room, ConsoleColor>?>()))
            .Returns((List<Room> rooms, Func<Room, string> formatter,
                string message, Func<Room, ConsoleColor>? color) =>
                id.HasValue ? rooms.Single(r => r.Id == id.Value) : null);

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

    private static void AssertConnection(Room from, Room to, string direction, string reverse)
    {
        Assert.AreSame(to, from.GetConnections()[direction]);
        Assert.AreSame(from, to.GetConnections()[reverse]);

        Assert.AreEqual((int?)to.Id, GetConnectionId(from, direction));
        Assert.AreEqual((int?)from.Id, GetConnectionId(to, reverse));
    }

    private static int? GetConnectionId(Room room, string direction) =>
        direction switch
        {
            "North" => room.NorthId,
            "South" => room.SouthId,
            "East" => room.EastId,
            "West" => room.WestId,
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };

    private void AssertNoPendingChanges()
    {
        _context.ChangeTracker.DetectChanges();

        Assert.IsFalse(_context.ChangeTracker.Entries()
            .Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted));
    }

    private void FlushUnrelatedWrite(RoomMapState[] original)
    {
        // Intentionally do not clear the original context.
        // Any failed or cancelled room edits must not leak into this save.

        var unrelated = new Room("Unrelated Room", "Unrelated description");

        _context.Rooms.Add(unrelated);
        _context.SaveChanges();

        var saved = Snapshot();

        Assert.AreEqual(original.Length + 1, saved.Length);

        Assert.IsTrue(saved.Any(r => r.Id == unrelated.Id && r.Name == "Unrelated Room"));

        var previousRooms = saved
            .Where(r => r.Id != unrelated.Id)
            .ToArray();

        CollectionAssert.AreEqual(original, previousRooms);

        AssertNoPendingChanges();
    }

    private void VerifyMessage(string expected) =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.AtLeastOnce);

    private void VerifyMessage(string expected, ConsoleColor color) =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            color), Times.AtLeastOnce);

    #endregion
}