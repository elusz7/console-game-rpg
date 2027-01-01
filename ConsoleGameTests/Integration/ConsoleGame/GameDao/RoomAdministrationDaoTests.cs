using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

[TestClass]
public class RoomAdministrationDaoTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private RoomDao _dao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();

        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);
        _context.Database.EnsureCreated();

        _dao = new RoomDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Constructor Tests

    [TestMethod]
    public void Constructor_NullContext_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new RoomDao(null!));

        Assert.AreEqual("context", exception.ParamName);
    }

    #endregion

    #region Administration Queries

    [TestMethod]
    public void GetRoomsForAdministration_NoRooms_ReturnsEmptyCollection()
    {
        var rooms = _dao.GetRoomsForAdministration();

        Assert.IsNotNull(rooms);
        Assert.AreEqual(0, rooms.Count);
    }

    [TestMethod]
    public void GetRoomsForAdministration_IncludesCoreCustomAndDisconnectedRooms()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Core Hall", true),
            (3, "Custom Room", false));

        Connect(1, 2, "North");

        // Act
        var rooms = _dao.GetRoomsForAdministration();

        // Assert
        Assert.AreEqual(3, rooms.Count);

        CollectionAssert.AreEqual(
            new[] { 1, 2, 3 },
            rooms.Select(r => r.Id).ToArray());

        Assert.IsTrue(rooms.Single(r => r.Id == 1).IsCore);
        Assert.IsTrue(rooms.Single(r => r.Id == 2).IsCore);
        Assert.IsFalse(rooms.Single(r => r.Id == 3).IsCore);

        Assert.AreEqual(0, rooms.Single(r => r.Id == 3).GetConnections().Count);
    }

    [TestMethod]
    public void GetRoomsForAdministration_ReconstructsReciprocalGraph()
    {
        // Arrange
        SeedChain();

        // Act
        var rooms = LoadRooms();

        // Assert
        AssertConnection(rooms[1], rooms[2], "North", "South");
        AssertConnection(rooms[2], rooms[3], "North", "South");
        AssertConnection(rooms[3], rooms[4], "North", "South");

        Assert.IsNull(rooms[1].South);
        Assert.IsNull(rooms[4].North);
    }

    [TestMethod]
    public void GetRoomsForAdministration_ReturnsDetachedGraph()
    {
        // Arrange
        SeedChain();

        // Act
        var rooms = _dao.GetRoomsForAdministration();

        // Assert
        foreach (var room in rooms)
        {
            Assert.AreEqual(EntityState.Detached, _context.Entry(room).State);
        }

        Assert.IsFalse(_context.ChangeTracker.Entries().Any());
    }

    [TestMethod]
    public void GetRoomsForAdministration_SnapshotChanges_DoNotPersist()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        var rooms = LoadRooms();

        rooms[2].Name = "Changed Bridge";
        rooms[2].Description = "Changed description";
        rooms[2].IsCore = true;

        rooms[1].North = null;
        rooms[1].NorthId = null;

        rooms[2].South = null;
        rooms[2].SouthId = null;

        _context.SaveChanges();

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
    }

    [TestMethod]
    public void GetRoomsForAdministration_RepeatedQueries_ReturnIndependentGraphs()
    {
        // Arrange
        SeedChain();

        // Act
        var first = LoadRooms();
        var second = LoadRooms();

        first[2].Description = "Runtime change";
        first[1].North = null;

        // Assert
        Assert.AreNotSame(first[1], second[1]);
        Assert.AreNotSame(first[2], second[2]);

        Assert.AreEqual("Original description", second[2].Description);
        Assert.AreSame(second[2], second[1].North);
    }

    [TestMethod]
    public void GetRoomsForAdministration_IgnoresUnsavedTrackedChanges()
    {
        // Arrange
        SeedChain();

        var trackedRoom = _context.Rooms.Single(r => r.Id == 2);
        trackedRoom.Description = "Unsaved change";

        // Act
        var result = LoadRooms();

        // Assert
        Assert.AreEqual("Original description", result[2].Description);
        Assert.AreEqual("Unsaved change", trackedRoom.Description);
    }

    #endregion

    #region Entrance Queries

    [TestMethod]
    public void GetEntrance_LoadsCompleteConnectedGraphWithoutLazyLoading()
    {
        // Arrange
        SeedChain();

        // Act
        var entrance = _dao.GetEntrance();

        // Assert
        Assert.AreEqual(1, entrance.Id);

        Assert.IsNotNull(entrance.North);
        Assert.AreEqual(2, entrance.North.Id);
        Assert.AreSame(entrance, entrance.North.South);

        Assert.IsNotNull(entrance.North.North);
        Assert.AreEqual(3, entrance.North.North.Id);

        Assert.IsNotNull(entrance.North.North.North);
        Assert.AreEqual(4, entrance.North.North.North.Id);

        Assert.AreEqual(EntityState.Detached, _context.Entry(entrance).State);
    }

    [TestMethod]
    public void GetEntrance_NameComparison_IsCaseInsensitive()
    {
        // Arrange
        Seed((1, "eNtRaNcE", true));

        // Act
        var entrance = _dao.GetEntrance();

        // Assert
        Assert.AreEqual(1, entrance.Id);
    }

    [TestMethod]
    public void GetEntrance_RoomNamedEntranceWithWrongId_ThrowsException()
    {
        // Arrange
        Seed((2, "Entrance", true));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _dao.GetEntrance());

        // Assert
        Assert.AreEqual("Entrance room not found.", exception.Message);
    }

    [TestMethod]
    public void GetEntrance_RoomWithIdOneButWrongName_ThrowsException()
    {
        // Arrange
        Seed((1, "Hallway", true));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _dao.GetEntrance());

        // Assert
        Assert.AreEqual("Entrance room not found.", exception.Message);
    }

    #endregion

    #region Connected Room Creation

    [TestMethod]
    [DataRow("North", "South")]
    [DataRow("South", "North")]
    [DataRow("East", "West")]
    [DataRow("West", "East")]
    public void CreateConnectedRoom_ValidDirection_PersistsReciprocalConnection(string direction, string reverse)
    {
        // Arrange
        Seed((1, "Entrance", true));

        // Act
        _dao.CreateConnectedRoom("New Hall", "New description", 1, direction, Snapshot());

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(2, rooms.Count);

        var entrance = rooms[1];
        var created = rooms.Values.Single(r => r.Name == "New Hall");

        Assert.AreEqual("New description", created.Description);
        Assert.IsTrue(created.Id > 0);
        Assert.IsFalse(created.IsCore);
        Assert.IsTrue(entrance.IsCore);

        AssertConnection(entrance, created, direction, reverse);
    }

    [TestMethod]
    public void CreateConnectedRoom_DuplicateName_IsRejectedCaseInsensitively()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.CreateConnectedRoom("bRiDgE", "New description", 1, "East", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void CreateConnectedRoom_OccupiedDirection_DoesNotInsertRoom()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.CreateConnectedRoom("New Room", "Description", 1, "North", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void CreateConnectedRoom_MissingParent_DoesNotInsertRoom()
    {
        // Arrange
        Seed((1, "Entrance", true));
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.CreateConnectedRoom("New Room", "Description", 999, "North", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void CreateConnectedRoom_DisconnectedParent_IsRejected()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Disconnected Room", false));

        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.CreateConnectedRoom("New Room", "Description", 2, "North", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    [DataRow("", "Description")]
    [DataRow("   ", "Description")]
    [DataRow(" Leading Space", "Description")]
    [DataRow("Trailing Space ", "Description")]
    [DataRow("Valid Name", "")]
    [DataRow("Valid Name", "   ")]
    public void CreateConnectedRoom_InvalidDefinition_DoesNotInsertRoom(string name, string description)
    {
        // Arrange
        Seed((1, "Entrance", true));
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.CreateConnectedRoom(name, description, 1, "North", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void CreateConnectedRoom_NameExceedsMaximumLength_DoesNotInsertRoom()
    {
        // Arrange
        Seed((1, "Entrance", true));
        var original = Snapshot();

        var name = new string('A', Room.MaxNameLength + 1);

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.CreateConnectedRoom(name, "Description", 1, "North", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void CreateConnectedRoom_FailedParentUpdate_RollsBackInsertAndLink()
    {
        // Arrange
        Seed((1, "Entrance", true));
        var original = Snapshot();

        _context.Database.ExecuteSqlRaw(
            "CREATE TRIGGER RejectRoomUpdate BEFORE UPDATE ON Rooms " +
            "BEGIN SELECT RAISE(ABORT, 'Injected update failure'); END;");

        // Act
        Assert.ThrowsException<DbUpdateException>(() =>
            _dao.CreateConnectedRoom("New Hall", "Description", 1, "North", original));

        // Assert
        AssertNoPendingChanges();

        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomUpdate");

        _context.SaveChanges();

        CollectionAssert.AreEqual(original, Snapshot());

        // A subsequent valid operation must still succeed.
        _dao.CreateConnectedRoom("Accepted Hall", "Description", 1, "East", Snapshot());

        var rooms = LoadRooms();
        Assert.AreEqual(2, rooms.Count);

        Assert.IsFalse(rooms.Values.Any(r => r.Name == "New Hall"));
        Assert.IsTrue(rooms.Values.Any(r => r.Name == "Accepted Hall"));
    }

    #endregion

    #region Room Description Updates

    [TestMethod]
    public void UpdateRoomDescription_PersistsDescriptionOnly()
    {
        // Arrange
        SeedChain();

        var original = Snapshot();
        var target = original.Single(r => r.Id == 2);

        // Act
        _dao.UpdateRoomDescription(2, target.Description, "Updated description");

        // Assert
        var expected = original.Select(r =>
            r.Id == 2 ? r with { Description = "Updated description" } : r).ToArray();

        CollectionAssert.AreEqual(expected, Snapshot());
    }

    [TestMethod]
    public void UpdateRoomDescription_CoreRoomOtherThanEntrance_IsAllowed()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Core Hall", true));

        Connect(1, 2, "North");

        // Act
        _dao.UpdateRoomDescription(2, "Original description", "Updated core description");

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual("Updated core description", rooms[2].Description);
        Assert.AreEqual("Core Hall", rooms[2].Name);
        Assert.IsTrue(rooms[2].IsCore);

        AssertConnection(rooms[1], rooms[2], "North", "South");
    }

    [TestMethod]
    public void UpdateRoomDescription_Entrance_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.UpdateRoomDescription(1, "Original description", "Changed entrance"));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void UpdateRoomDescription_StaleDescription_IsRejected()
    {
        // Arrange
        SeedChain();

        _dao.UpdateRoomDescription(2, "Original description", "Previously updated");

        var current = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.UpdateRoomDescription(2, "Original description", "Stale update"));

        // Assert
        CollectionAssert.AreEqual(current, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void UpdateRoomDescription_EmptyDescription_IsRejected(string description)
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.UpdateRoomDescription(2, "Original description", description));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void UpdateRoomDescription_MissingRoom_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.UpdateRoomDescription(999, "Original description", "Updated description"));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    #endregion

    #region Room Movement

    [TestMethod]
    public void MoveRoom_DisconnectsOldNeighbors_PreservesRemainingConnections()
    {
        // Arrange
        SeedChain();

        // Act
        _dao.MoveRoom(2, 1, "East", Snapshot());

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
        AssertConnection(rooms[3], rooms[4], "North", "South");
    }

    [TestMethod]
    public void MoveRoom_DisconnectedRoom_ReconnectsToReachableRoom()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Disconnected Room", false));

        // Act
        _dao.MoveRoom(2, 1, "West", Snapshot());

        // Assert
        var rooms = LoadRooms();

        AssertConnection(rooms[1], rooms[2], "West", "East");
    }

    [TestMethod]
    public void MoveRoom_DisconnectedGroup_PreservesUnaffectedConnections()
    {
        // Arrange
        SeedChain();

        _dao.UnlinkRooms(1, 2, "North", Snapshot());

        // Act
        _dao.MoveRoom(2, 1, "East", Snapshot());

        // Assert
        var rooms = LoadRooms();

        AssertConnection(rooms[1], rooms[2], "East", "West");
        AssertConnection(rooms[3], rooms[4], "North", "South");

        Assert.IsNull(rooms[2].North);
        Assert.IsNull(rooms[3].South);
    }

    [TestMethod]
    public void MoveRoom_Entrance_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.MoveRoom(1, 2, "East", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void MoveRoom_CoreRoomOtherThanEntrance_IsAllowed()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Core Hall", true));

        Connect(1, 2, "North");

        // Act
        _dao.MoveRoom(2, 1, "East", Snapshot());

        // Assert
        var rooms = LoadRooms();

        Assert.IsTrue(rooms[2].IsCore);
        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[2].South);

        AssertConnection(rooms[1], rooms[2], "East", "West");
    }

    [TestMethod]
    public void MoveRoom_NextToItself_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.MoveRoom(2, 2, "East", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void MoveRoom_ParentWouldBecomeDisconnected_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Moving Bridge next to Vault would remove the only
        // path connecting Vault to the Entrance.

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.MoveRoom(2, 4, "East", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void MoveRoom_OccupiedDirection_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.MoveRoom(4, 1, "North", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    #endregion

    #region Room Linking

    [TestMethod]
    [DataRow(3, 4, "North", "South")]
    [DataRow(4, 3, "South", "North")]
    public void LinkRooms_AdjacentRooms_PersistsReciprocalLink(int fromId, int toId, string direction, string reverse)
    {
        // Arrange
        SeedUnlinkedSquare();

        // Act
        _dao.LinkRooms(fromId, toId, direction, Snapshot());

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(4, rooms.Count);

        AssertConnection(rooms[fromId], rooms[toId], direction, reverse);

        // Existing connections must remain intact.
        AssertConnection(rooms[1], rooms[2], "North", "South");
        AssertConnection(rooms[1], rooms[3], "East", "West");
        AssertConnection(rooms[2], rooms[4], "East", "West");
    }

    [TestMethod]
    public void LinkRooms_NonAdjacentRooms_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.LinkRooms(1, 4, "East", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void LinkRooms_AlreadyConnectedRooms_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.LinkRooms(1, 2, "North", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void LinkRooms_AdjacentRoomsWrongDirection_IsRejected()
    {
        // Arrange
        SeedUnlinkedSquare();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.LinkRooms(3, 4, "West", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    #endregion

    #region Connection Removal

    [TestMethod]
    public void UnlinkRooms_RemovesOnlyRequestedReciprocalConnection()
    {
        // Arrange
        SeedChain();

        // Act
        _dao.UnlinkRooms(1, 2, "North", Snapshot());

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(4, rooms.Count);

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[1].NorthId);

        Assert.IsNull(rooms[2].South);
        Assert.IsNull(rooms[2].SouthId);

        AssertConnection(rooms[2], rooms[3], "North", "South");
        AssertConnection(rooms[3], rooms[4], "North", "South");
    }

    [TestMethod]
    public void UnlinkRooms_CoreRooms_AreAllowed()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Core Hall", true));

        Connect(1, 2, "North");

        // Act
        _dao.UnlinkRooms(1, 2, "North", Snapshot());

        // Assert
        var rooms = LoadRooms();

        Assert.IsTrue(rooms[1].IsCore);
        Assert.IsTrue(rooms[2].IsCore);

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[2].South);
    }

    [TestMethod]
    public void UnlinkRooms_WrongDirection_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.UnlinkRooms(1, 2, "East", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void UnlinkRooms_NotConnected_IsRejected()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.UnlinkRooms(1, 4, "North", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void UnlinkRooms_OneWayConnection_IsRejectedWithoutModifyingGraph()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Hallway", false));

        var entrance = _context.Rooms.Single(r => r.Id == 1);
        entrance.NorthId = 2;

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.UnlinkRooms(1, 2, "North", original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    #endregion

    #region Administrative Deletion

    [TestMethod]
    public void DeleteRoomForAdministration_PreservesSurvivingDisconnectedGroup()
    {
        // Arrange
        SeedChain();

        // Act
        _dao.DeleteRoomForAdministration(2, Snapshot());

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(3, rooms.Count);
        Assert.IsFalse(rooms.ContainsKey(2));

        Assert.IsNull(rooms[1].North);
        Assert.IsNull(rooms[1].NorthId);

        Assert.IsNull(rooms[3].South);
        Assert.IsNull(rooms[3].SouthId);

        AssertConnection(rooms[3], rooms[4], "North", "South");
    }

    [TestMethod]
    public void DeleteRoomForAdministration_DisconnectedRoom_DeletesOnlySelectedRoom()
    {
        // Arrange
        SeedChain();

        Seed((5, "Disconnected Room", false));

        // Act
        _dao.DeleteRoomForAdministration(5, Snapshot());

        // Assert
        var rooms = LoadRooms();

        Assert.AreEqual(4, rooms.Count);
        Assert.IsFalse(rooms.ContainsKey(5));

        AssertConnection(rooms[1], rooms[2], "North", "South");
        AssertConnection(rooms[2], rooms[3], "North", "South");
        AssertConnection(rooms[3], rooms[4], "North", "South");
    }

    [TestMethod]
    public void DeleteRoomForAdministration_CoreRoom_IsRejected()
    {
        // Arrange
        Seed(
            (1, "Entrance", true),
            (2, "Core Hall", true));

        Connect(1, 2, "North");

        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.DeleteRoomForAdministration(2, original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void DeleteRoomForAdministration_EntranceNotMarkedCore_IsStillRejected()
    {
        // Arrange
        Seed((1, "Entrance", false));

        var original = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.DeleteRoomForAdministration(1, original));

        // Assert
        CollectionAssert.AreEqual(original, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void DeleteRoomForAdministration_MalformedIncomingReferences_AreCleared()
    {
        // Arrange
        SeedChain();

        var extra = new Room("Extra Room", "Description")
        {
            Id = 5,
            EastId = 2
        };

        _context.Rooms.Add(extra);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        // Act
        _dao.DeleteRoomForAdministration(2, Snapshot());

        // Assert
        var rooms = LoadRooms();

        Assert.IsFalse(rooms.ContainsKey(2));
        Assert.IsNull(rooms[5].East);
        Assert.IsNull(rooms[5].EastId);

        AssertConnection(rooms[3], rooms[4], "North", "South");
    }

    [TestMethod]
    public void DeleteRoomForAdministration_PreservesAssociatedPlayersAndMonsters()
    {
        // Arrange
        SeedChain();

        var player = CreatePlayer("Hero",
            CreateArchetype("Warrior", ArchetypeType.Martial),
            CreateInventory(100));

        player.MaxHealth = 100;
        player.RoomId = 2;

        var monster = CreateMonster(
            "Goblin",
            ThreatLevel.Low,
            DamageType.Martial,
            TestMonsterType.Common);

        monster.RoomId = 2;

        _context.Players.Add(player);
        _context.Monsters.Add(monster);
        _context.SaveChanges();

        var playerId = player.Id;
        var monsterId = monster.Id;
        var inventoryId = player.Inventory.Id;

        _context.ChangeTracker.Clear();

        // Act
        _dao.DeleteRoomForAdministration(2, Snapshot());

        // Assert
        Assert.IsFalse(_context.Rooms.Any(r => r.Id == 2));

        var savedPlayer = _context.Players.AsNoTracking().Single(p => p.Id == playerId);
        var savedMonster = _context.Monsters.AsNoTracking().Single(m => m.Id == monsterId);

        Assert.AreEqual("Hero", savedPlayer.Name);
        Assert.AreEqual("Goblin", savedMonster.Name);

        Assert.IsNull(savedPlayer.RoomId);
        Assert.IsNull(savedMonster.RoomId);

        Assert.IsTrue(_context.Inventories.Any(i => i.Id == inventoryId));
    }

    [TestMethod]
    public void DeleteRoomForAdministration_DatabaseFailure_RollsBackConnectionCleanup()
    {
        // Arrange
        SeedChain();
        var original = Snapshot();

        _context.Database.ExecuteSqlRaw(
            "CREATE TRIGGER RejectRoomDeletion BEFORE DELETE ON Rooms " +
            "BEGIN SELECT RAISE(ABORT, 'Injected deletion failure'); END;");

        // Act
        Assert.ThrowsException<DbUpdateException>(() =>
            _dao.DeleteRoomForAdministration(2, original));

        // Assert
        AssertNoPendingChanges();

        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomDeletion");

        _context.SaveChanges();

        CollectionAssert.AreEqual(original, Snapshot());
    }

    #endregion

    #region Stale Snapshots and Transaction Safety

    [TestMethod]
    [DataRow("create")]
    [DataRow("move")]
    [DataRow("link")]
    [DataRow("unlink")]
    [DataRow("delete")]
    public void Administration_StaleSnapshot_RejectsOperationWithoutOverwritingCurrentMap(string operation)
    {
        // Arrange
        SeedUnlinkedSquare();

        var stale = Snapshot();

        // Introduce an intervening persisted change.
        _dao.UpdateRoomDescription(2, "Original description", "Newer description");

        var current = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
        {
            switch (operation)
            {
                case "create":
                    _dao.CreateConnectedRoom("New Room", "Description", 1, "West", stale);
                    break;

                case "move":
                    _dao.MoveRoom(4, 1, "West", stale);
                    break;

                case "link":
                    _dao.LinkRooms(3, 4, "North", stale);
                    break;

                case "unlink":
                    _dao.UnlinkRooms(1, 2, "North", stale);
                    break;

                case "delete":
                    _dao.DeleteRoomForAdministration(2, stale);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(operation));
            }
        });

        // Assert
        CollectionAssert.AreEqual(current, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void Administration_StaleTopology_RejectsOperationWithoutChangingCurrentConnections()
    {
        // Arrange
        SeedChain();

        var stale = Snapshot();

        _dao.UnlinkRooms(1, 2, "North", stale);

        var current = Snapshot();

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.MoveRoom(2, 1, "East", stale));

        // Assert
        CollectionAssert.AreEqual(current, Snapshot());
        AssertNoPendingChanges();
    }

    [TestMethod]
    [DataRow("move")]
    [DataRow("unlink")]
    [DataRow("description")]
    public void Administration_DatabaseUpdateFailure_RollsBackAllChanges(string operation)
    {
        // Arrange
        SeedChain();

        var original = Snapshot();

        _context.Database.ExecuteSqlRaw(
            "CREATE TRIGGER RejectRoomUpdate BEFORE UPDATE ON Rooms " +
            "BEGIN SELECT RAISE(ABORT, 'Injected update failure'); END;");

        // Act
        Assert.ThrowsException<DbUpdateException>(() =>
        {
            switch (operation)
            {
                case "move":
                    _dao.MoveRoom(2, 1, "East", original);
                    break;

                case "unlink":
                    _dao.UnlinkRooms(1, 2, "North", original);
                    break;

                case "description":
                    _dao.UpdateRoomDescription(2, "Original description", "Changed description");
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(operation));
            }
        });

        // Assert
        AssertNoPendingChanges();

        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomUpdate");

        _context.SaveChanges();

        CollectionAssert.AreEqual(original, Snapshot());

        // Verify recovery on the same context.
        _dao.UpdateRoomDescription(3, "Original description", "Successful later update");

        var rooms = LoadRooms();

        Assert.AreEqual("Original description", rooms[2].Description);
        Assert.AreEqual("Successful later update", rooms[3].Description);

        AssertConnection(rooms[1], rooms[2], "North", "South");
        AssertConnection(rooms[2], rooms[3], "North", "South");
        AssertConnection(rooms[3], rooms[4], "North", "South");
    }

    [TestMethod]
    public void LinkRooms_DatabaseFailure_RollsBackBothConnections()
    {
        // Arrange
        SeedUnlinkedSquare();
        var original = Snapshot();

        _context.Database.ExecuteSqlRaw(
            "CREATE TRIGGER RejectRoomUpdate BEFORE UPDATE ON Rooms " +
            "BEGIN SELECT RAISE(ABORT, 'Injected link failure'); END;");

        // Act
        Assert.ThrowsException<DbUpdateException>(() =>
            _dao.LinkRooms(3, 4, "North", original));

        // Assert
        AssertNoPendingChanges();

        _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectRoomUpdate");

        _context.SaveChanges();

        CollectionAssert.AreEqual(original, Snapshot());
    }

    [TestMethod]
    public void Administration_PendingUnrelatedChanges_RejectsOperationWithoutPersistingThem()
    {
        // Arrange
        SeedChain();

        var original = Snapshot();

        var trackedRoom = _context.Rooms.Single(r => r.Id == 3);
        trackedRoom.Description = "Pending unrelated change";

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _dao.MoveRoom(2, 1, "East", original));

        // Assert
        StringAssert.Contains(exception.Message, "clean persistence checkpoint");

        CollectionAssert.AreEqual(original, Snapshot());

        // Pending caller changes must not be silently discarded.
        Assert.AreEqual("Pending unrelated change", trackedRoom.Description);
        Assert.AreEqual(EntityState.Modified, _context.Entry(trackedRoom).State);
    }

    #endregion

    #region Helpers

    private RoomMapState[] Snapshot() =>
        RoomMapState.Capture(_dao.GetRoomsForAdministration());

    private Dictionary<int, Room> LoadRooms() =>
        _dao.GetRoomsForAdministration().ToDictionary(r => r.Id);

    private void Seed(params (int Id, string Name, bool IsCore)[] definitions)
    {
        var rooms = definitions.Select(d => new Room(d.Name, "Original description")
        {
            Id = d.Id,
            IsCore = d.IsCore
        });

        _context.Rooms.AddRange(rooms);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private void SeedChain()
    {
        // Entrance -- Bridge -- Hall -- Vault
        // All three connections extend north.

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
        // North ----- Corner
        //   |            :
        // Entrance --- East
        //
        // Corner and East are adjacent but not linked.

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

        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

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

    #endregion
}