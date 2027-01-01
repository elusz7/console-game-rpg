using ConsoleGame.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MapHelperTests;

[TestClass]
public class UnlinkTests
{
    private Mock<IRandomProvider> _randomProvider = null!;
    private MapHelper _mapHelper = null!;

    [TestInitialize]
    public void Setup()
    {
        _randomProvider = new Mock<IRandomProvider>();
        _mapHelper = new MapHelper(_randomProvider.Object);
    }

    private static Room CreateRoom(string name, int id = 0)
    {
        return new Room(name, $"{name} description") { Id = id };
    }

    [TestMethod]
    public void UnlinkRoom_RoomHasFourConnections_ClearsAllConnections()
    {
        // Arrange
        var room = CreateRoom("Room");
        var north = CreateRoom("North");
        var south = CreateRoom("South");
        var east = CreateRoom("East");
        var west = CreateRoom("West");

        room.North = north;
        room.South = south;
        room.East = east;
        room.West = west;

        north.South = room;
        south.North = room;
        east.West = room;
        west.East = room;

        // Act
        _mapHelper.UnlinkRoom(room);

        // Assert
        Assert.IsNull(room.North);
        Assert.IsNull(room.South);
        Assert.IsNull(room.East);
        Assert.IsNull(room.West);

        Assert.IsNull(north.South);
        Assert.IsNull(south.North);
        Assert.IsNull(east.West);
        Assert.IsNull(west.East);
    }

    [TestMethod]
    public void UnlinkRoom_RoomHasPartialConnections_ClearsExistingConnections()
    {
        // Arrange
        var room = CreateRoom("Room");
        var north = CreateRoom("North");
        var east = CreateRoom("East");

        room.North = north;
        room.East = east;

        north.South = room;
        east.West = room;

        // Act
        _mapHelper.UnlinkRoom(room);

        // Assert
        Assert.IsNull(room.North);
        Assert.IsNull(room.South);
        Assert.IsNull(room.East);
        Assert.IsNull(room.West);

        Assert.IsNull(north.South);
        Assert.IsNull(east.West);
    }

    [TestMethod]
    public void UnlinkRoom_RoomHasNoConnections_RemainsUnchanged()
    {
        // Arrange
        var room = CreateRoom("Room");

        // Act
        _mapHelper.UnlinkRoom(room);

        // Assert
        Assert.IsNull(room.North);
        Assert.IsNull(room.South);
        Assert.IsNull(room.East);
        Assert.IsNull(room.West);
    }

    [TestMethod]
    public void UnlinkDirection_North_ClearsBothEndsOfConnection()
    {
        AssertDirectionUnlinked("North", "South");
    }

    [TestMethod]
    public void UnlinkDirection_South_ClearsBothEndsOfConnection()
    {
        AssertDirectionUnlinked("South", "North");
    }

    [TestMethod]
    public void UnlinkDirection_East_ClearsBothEndsOfConnection()
    {
        AssertDirectionUnlinked("East", "West");
    }

    [TestMethod]
    public void UnlinkDirection_West_ClearsBothEndsOfConnection()
    {
        AssertDirectionUnlinked("West", "East");
    }

    [TestMethod]
    public void UnlinkDirection_InvalidDirection_ThrowsAndDoesNotModifyConnections()
    {
        // Arrange
        var room = CreateRoom("Room");
        var neighbor = CreateRoom("Neighbor");

        _mapHelper.LinkRooms(room, neighbor, "North");

        // Act & Assert
        Assert.ThrowsException<ArgumentException>(() => _mapHelper.UnlinkDirection(room, neighbor, "Invalid"));

        Assert.AreSame(neighbor, room.North);
        Assert.AreSame(room, neighbor.South);
    }

    [TestMethod]
    public void CheckForDisconnectedRooms_NoDisconnectedRooms_ReturnsEmptyList()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var roomB = CreateRoom("Room B", 3);

        entrance.East = roomA;
        roomA.West = entrance;
        roomA.East = roomB;
        roomB.West = roomA;

        var rooms = new List<Room> { entrance, roomA, roomB };

        // Act
        var disconnected = _mapHelper.CheckForDisconnectedRooms(rooms);

        // Assert
        Assert.AreEqual(0, disconnected.Count);
        Assert.AreSame(entrance, rooms[0]);
        Assert.AreSame(roomA, rooms[1]);
        Assert.AreSame(roomB, rooms[2]);
    }

    [TestMethod]
    public void CheckForDisconnectedRooms_DisconnectedRoom_ReturnsAndUnlinksRoom()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var disconnectedRoom = CreateRoom("Disconnected", 3);

        entrance.East = roomA;
        roomA.West = entrance;

        var rooms = new List<Room>
        {
            entrance,
            roomA,
            disconnectedRoom
        };

        // Act
        var disconnected = _mapHelper.CheckForDisconnectedRooms(rooms);

        // Assert
        Assert.AreEqual(1, disconnected.Count);
        Assert.AreSame(disconnectedRoom, disconnected[0]);

        Assert.IsNull(disconnectedRoom.North);
        Assert.IsNull(disconnectedRoom.South);
        Assert.IsNull(disconnectedRoom.East);
        Assert.IsNull(disconnectedRoom.West);

        Assert.AreSame(roomA, entrance.East);
        Assert.AreSame(entrance, roomA.West);
    }

    [TestMethod]
    public void CheckForDisconnectedRooms_DisconnectedGroup_UnlinksEachRoomAndPreservesConnectedMap()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var roomB = CreateRoom("Room B", 3);
        var roomC = CreateRoom("Room C", 4);
        var roomD = CreateRoom("Room D", 5);

        entrance.East = roomA;
        roomA.West = entrance;

        roomB.East = roomC;
        roomC.West = roomB;

        roomC.East = roomD;
        roomD.West = roomC;

        var rooms = new List<Room>
        {
            entrance,
            roomA,
            roomB,
            roomC,
            roomD
        };

        // Act
        var disconnected = _mapHelper.CheckForDisconnectedRooms(rooms);

        // Assert
        Assert.AreEqual(3, disconnected.Count);
        CollectionAssert.AreEquivalent(
            new List<Room> { roomB, roomC, roomD },
            disconnected);

        Assert.IsNull(roomB.East);
        Assert.IsNull(roomC.West);
        Assert.IsNull(roomC.East);
        Assert.IsNull(roomD.West);

        Assert.AreSame(roomA, entrance.East);
        Assert.AreSame(entrance, roomA.West);
    }

    private void AssertDirectionUnlinked(
        string direction,
        string reverseDirection)
    {
        // Arrange
        var room = CreateRoom("Room");
        var neighbor = CreateRoom("Neighbor");

        _mapHelper.LinkRooms(room, neighbor, direction);

        // Act
        _mapHelper.UnlinkDirection(room, neighbor, direction);

        // Assert
        Assert.IsNull(GetNeighbor(room, direction));
        Assert.IsNull(GetNeighbor(neighbor, reverseDirection));
    }

    private static Room? GetNeighbor(Room room, string direction)
    {
        return direction switch
        {
            "North" => room.North,
            "South" => room.South,
            "East" => room.East,
            "West" => room.West,
            _ => null
        };
    }


    [TestMethod]
    public void UnlinkDirection_UnrelatedRooms_DoesNotRemoveConnections()
    {
        // Arrange
        var roomA = CreateRoom("Room A", 1);
        var roomB = CreateRoom("Room B", 2);

        var northNeighbor = CreateRoom("North Neighbor", 3);
        var southNeighbor = CreateRoom("South Neighbor", 4);

        // A and B are each connected to a different room.
        _mapHelper.LinkRooms(roomA, northNeighbor, "North");
        _mapHelper.LinkRooms(southNeighbor, roomB, "North");

        Assert.AreSame(northNeighbor, roomA.North);
        Assert.AreSame(roomA, northNeighbor.South);

        Assert.AreSame(southNeighbor, roomB.South);
        Assert.AreSame(roomB, southNeighbor.North);

        // Act: A and B are not linked to one another.
        // Reject the operation without clearing either relationship.
        Assert.ThrowsException<InvalidOperationException>(() => _mapHelper.UnlinkDirection(
            roomA, roomB, "North"));

        // Assert: both original connections remain intact.
        Assert.AreSame(northNeighbor, roomA.North);
        Assert.AreSame(roomA, northNeighbor.South);

        Assert.AreSame(southNeighbor, roomB.South);
        Assert.AreSame(roomB, southNeighbor.North);
    }

    [TestMethod]
    public void CheckForDisconnectedRooms_EntranceWithNonDefaultId_UsesEntranceCorrectly()
    {
        // Arrange
        // Entrance deliberately does not have ID 1.
        var entrance = CreateRoom("Entrance", 42);
        var connectedRoom = CreateRoom("Connected Room", 43);
        var disconnectedRoom = CreateRoom("Disconnected Room", 44);

        _mapHelper.LinkRooms(
            entrance, connectedRoom, "East");

        var rooms = new List<Room>
        {
            entrance,
            connectedRoom,
            disconnectedRoom
        };

        // Act
        var result = _mapHelper.CheckForDisconnectedRooms(rooms);

        // Assert
        CollectionAssert.AreEqual(
            new List<Room> { disconnectedRoom },
            result);

        Assert.AreSame(connectedRoom, entrance.East);
        Assert.AreSame(entrance, connectedRoom.West);

        Assert.IsNull(disconnectedRoom.North);
        Assert.IsNull(disconnectedRoom.South);
        Assert.IsNull(disconnectedRoom.East);
        Assert.IsNull(disconnectedRoom.West);
    }


    [TestMethod]
    public void UnlinkRoom_NonReciprocalConnection_PreservesUnrelatedNeighbor()
    {
        // Arrange
        var room = CreateRoom("Room");
        var north = CreateRoom("North");
        var unrelated = CreateRoom("Unrelated");

        // An inconsistent connection:
        // Room points north, but North points south to someone else.
        room.North = north;
        north.South = unrelated;

        // Act
        _mapHelper.UnlinkRoom(room);

        // Assert
        Assert.IsNull(room.North);

        // The unrelated connection must not be removed.
        Assert.AreSame(unrelated, north.South);
    }

    [TestMethod]
    public void UnlinkRoom_MixedReciprocalAndNonReciprocalConnections_OnlyClearsValidReverseLinks()
    {
        // Arrange
        var room = CreateRoom("Room");
        var north = CreateRoom("North");
        var east = CreateRoom("East");
        var unrelated = CreateRoom("Unrelated");

        // Valid reciprocal connection.
        _mapHelper.LinkRooms(room, north, "North");

        // Invalid non-reciprocal connection.
        room.East = east;
        east.West = unrelated;

        // Act
        _mapHelper.UnlinkRoom(room);

        // Assert
        Assert.IsNull(room.North);
        Assert.IsNull(room.East);
        Assert.IsNull(room.South);
        Assert.IsNull(room.West);

        // The valid reverse link is removed.
        Assert.IsNull(north.South);

        // The unrelated link remains untouched.
        Assert.AreSame(unrelated, east.West);
    }

    [TestMethod]
    public void UnlinkRoom_AlreadyUnlinked_IsIdempotent()
    {
        // Arrange
        var room = CreateRoom("Room");

        // Act
        _mapHelper.UnlinkRoom(room);
        _mapHelper.UnlinkRoom(room);

        // Assert
        Assert.IsNull(room.North);
        Assert.IsNull(room.South);
        Assert.IsNull(room.East);
        Assert.IsNull(room.West);
    }


    [TestMethod]
    public void UnlinkDirection_NonReciprocalConnection_ThrowsWithoutModification()
    {
        // Arrange
        var roomA = CreateRoom("Room A");
        var roomB = CreateRoom("Room B");

        // Only one side is connected.
        roomA.North = roomB;

        // Act & Assert
        Assert.ThrowsException<InvalidOperationException>(
            () => _mapHelper.UnlinkDirection(
                roomA, roomB, "North"));

        // The incomplete connection remains unchanged.
        Assert.AreSame(roomB, roomA.North);
        Assert.IsNull(roomB.South);
    }

    [TestMethod]
    public void UnlinkDirection_ReverseConnectionPointsElsewhere_ThrowsWithoutModification()
    {
        // Arrange
        var roomA = CreateRoom("Room A");
        var roomB = CreateRoom("Room B");
        var unrelatedRoom = CreateRoom("Unrelated");

        roomA.North = roomB;
        roomB.South = unrelatedRoom;

        // Act & Assert
        Assert.ThrowsException<InvalidOperationException>(
            () => _mapHelper.UnlinkDirection(
                roomA, roomB, "North"));

        Assert.AreSame(roomB, roomA.North);
        Assert.AreSame(unrelatedRoom, roomB.South);
    }

    [TestMethod]
    public void UnlinkDirection_AlreadyUnlinked_ThrowsInvalidOperationException()
    {
        // Arrange
        var roomA = CreateRoom("Room A");
        var roomB = CreateRoom("Room B");

        // Neither room references the other.

        // Act & Assert
        Assert.ThrowsException<InvalidOperationException>(
            () => _mapHelper.UnlinkDirection(
                roomA, roomB, "East"));

        Assert.IsNull(roomA.East);
        Assert.IsNull(roomB.West);
    }


    [TestMethod]
    public void CheckForDisconnectedRooms_MultipleDisconnectedGroups_UnlinksOnlyThoseGroups()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var connected = CreateRoom("Connected", 2);

        var groupA1 = CreateRoom("Group A1", 3);
        var groupA2 = CreateRoom("Group A2", 4);

        var groupB1 = CreateRoom("Group B1", 5);
        var groupB2 = CreateRoom("Group B2", 6);

        // Entrance -- Connected
        _mapHelper.LinkRooms(entrance, connected, "East");

        // Disconnected group A.
        _mapHelper.LinkRooms(groupA1, groupA2, "East");

        // Disconnected group B.
        _mapHelper.LinkRooms(groupB1, groupB2, "South");

        var rooms = new List<Room>
        {
            entrance,
            connected,
            groupA1,
            groupA2,
            groupB1,
            groupB2
        };

        // Act
        var result = _mapHelper.CheckForDisconnectedRooms(rooms);

        // Assert
        CollectionAssert.AreEquivalent(
            new List<Room>
            {
                groupA1,
                groupA2,
                groupB1,
                groupB2
            },
            result);

        // All disconnected groups are fully unlinked.
        foreach (var room in result)
        {
            Assert.IsNull(room.North);
            Assert.IsNull(room.South);
            Assert.IsNull(room.East);
            Assert.IsNull(room.West);
        }

        // The connected portion remains intact.
        Assert.AreSame(connected, entrance.East);
        Assert.AreSame(entrance, connected.West);
    }
}