using ConsoleGame.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MapHelperTests;

[TestClass]
public class RoomMovementTests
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
        return new Room(name, $"{name} description")
        {
            Id = id
        };
    }

    private void Link(Room from, Room to, string direction)
    {
        _mapHelper.LinkRooms(from, to, direction);
    }

    [TestMethod]
    public void FindRoomsDisconnectedByMove_BridgeRoomMoved_ReportsOrphanedRooms()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var bridge = CreateRoom("Bridge", 2);
        var roomA = CreateRoom("Room A", 3);
        var roomB = CreateRoom("Room B", 4);
        var newParent = CreateRoom("New Parent", 5);

        // Entrance -- Bridge -- Room A -- Room B
        //    |
        // New Parent
        //
        // Move Bridge south of New Parent.
        // Room A and Room B lose their route to Entrance.

        Link(entrance, bridge, "East");
        Link(bridge, roomA, "East");
        Link(roomA, roomB, "East");
        Link(entrance, newParent, "South");

        var rooms = new List<Room>
        {
            entrance, bridge, roomA, roomB, newParent
        };

        // Act
        var result = _mapHelper.FindRoomsDisconnectedByMove(
            entrance,
            bridge,
            newParent,
            "South",
            rooms);

        // Assert
        CollectionAssert.AreEquivalent(
            new List<Room> { roomA, roomB },
            result);

        // The original graph must remain unchanged.
        Assert.AreSame(bridge, entrance.East);
        Assert.AreSame(roomA, bridge.East);
        Assert.AreSame(roomB, roomA.East);
        Assert.AreSame(newParent, entrance.South);

        Assert.IsNull(newParent.South);
    }


    [TestMethod]
    public void FindRoomsDisconnectedByMove_AlternatePathExists_ReturnsEmptyList()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var roomB = CreateRoom("Room B", 3);
        var roomC = CreateRoom("Room C", 4);
        var newParent = CreateRoom("New Parent", 5);

        // Entrance -- Room A
        //    |          |
        // Room B    -- Room C
        //
        // Additional room north of Entrance.
        // Moving Room A next to New Parent does not
        // disconnect Room C because it remains reachable
        // through Room B.

        Link(entrance, roomA, "East");
        Link(entrance, roomB, "South");
        Link(roomA, roomC, "South");
        Link(roomB, roomC, "East");
        Link(entrance, newParent, "North");

        var rooms = new List<Room>
        {
            entrance, roomA, roomB, roomC, newParent
        };

        // Act
        var result = _mapHelper.FindRoomsDisconnectedByMove(
            entrance,
            roomA,
            newParent,
            "North",
            rooms);

        // Assert
        Assert.AreEqual(0, result.Count);
    }


    [TestMethod]
    public void FindRoomsDisconnectedByMove_LeafRoomMoved_ReturnsEmptyList()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var leaf = CreateRoom("Leaf", 3);
        var newParent = CreateRoom("New Parent", 4);

        Link(entrance, roomA, "East");
        Link(roomA, leaf, "East");
        Link(entrance, newParent, "South");

        var rooms = new List<Room>
        {
            entrance, roomA, leaf, newParent
        };

        // Act
        var result = _mapHelper.FindRoomsDisconnectedByMove(
            entrance,
            leaf,
            newParent,
            "East",
            rooms);

        // Assert
        Assert.AreEqual(0, result.Count);

        Assert.AreSame(leaf, roomA.East);
        Assert.IsNull(newParent.East);
    }


    [TestMethod]
    public void FindRoomsDisconnectedByMove_PartialBranchDisconnection_ReturnsOnlyOrphanedRooms()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var bridge = CreateRoom("Bridge", 2);
        var orphan = CreateRoom("Orphan", 3);
        var alternate = CreateRoom("Alternate", 4);
        var shared = CreateRoom("Shared", 5);
        var newParent = CreateRoom("New Parent", 6);

        // Entrance -- Bridge -- Orphan
        //    |
        // Alternate -- Shared
        //                |
        //              Bridge
        //
        // The bridge has an alternate route through Shared,
        // but Orphan only connects through Bridge.

        Link(entrance, bridge, "East");
        Link(bridge, orphan, "East");

        Link(entrance, alternate, "South");
        Link(alternate, shared, "East");
        Link(bridge, shared, "South");

        Link(entrance, newParent, "North");

        var rooms = new List<Room>
        {
            entrance, bridge, orphan,
            alternate, shared, newParent
        };

        // Act
        var result = _mapHelper.FindRoomsDisconnectedByMove(
            entrance,
            bridge,
            newParent,
            "North",
            rooms);

        // Assert
        CollectionAssert.AreEquivalent(
            new List<Room> { orphan },
            result);

        Assert.AreSame(shared, alternate.East);
        Assert.AreSame(bridge, shared.North);
    }


    [TestMethod]
    public void FindRoomsDisconnectedByMove_SelfMove_ThrowsWithoutChangingConnections()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var room = CreateRoom("Room", 2);

        Link(entrance, room, "East");

        var rooms = new List<Room> { entrance, room };

        // Act & Assert
        Assert.ThrowsException<InvalidOperationException>(() => _mapHelper.FindRoomsDisconnectedByMove(
            entrance, room, room, "North", rooms));

        Assert.AreSame(room, entrance.East);
        Assert.AreSame(entrance, room.West);

        Assert.IsNull(room.North);
    }

    [TestMethod]
    public void FindRoomsDisconnectedByMove_EntranceMoved_ThrowsArgumentException()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);

        Link(entrance, roomA, "East");

        var rooms = new List<Room> { entrance, roomA };

        // Act & Assert
        Assert.ThrowsException<ArgumentException>(() => _mapHelper.FindRoomsDisconnectedByMove(
            entrance, entrance, roomA, "North", rooms));

        Assert.AreSame(roomA, entrance.East);
        Assert.AreSame(entrance, roomA.West);
    }

    [TestMethod]
    public void FindRoomsDisconnectedByMove_InvalidDirection_ThrowsArgumentException()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);

        Link(entrance, roomA, "East");

        var rooms = new List<Room> { entrance, roomA };

        // Act & Assert
        Assert.ThrowsException<ArgumentException>(() => _mapHelper.FindRoomsDisconnectedByMove(
            entrance, roomA, entrance, "Diagonal", rooms));

        Assert.AreSame(roomA, entrance.East);
        Assert.AreSame(entrance, roomA.West);
    }

    [TestMethod]
    public void FindRoomsDisconnectedByMove_OccupiedDirection_ThrowsWithoutModification()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomToMove = CreateRoom("Room To Move", 2);
        var newParent = CreateRoom("New Parent", 3);
        var existingNeighbor = CreateRoom("Existing Neighbor", 4);

        Link(entrance, roomToMove, "East");
        Link(entrance, newParent, "South");
        Link(newParent, existingNeighbor, "East");

        var rooms = new List<Room>
        {
            entrance, roomToMove, newParent, existingNeighbor
        };

        // Act & Assert
        Assert.ThrowsException<InvalidOperationException>(() => _mapHelper.FindRoomsDisconnectedByMove(
            entrance,
            roomToMove,
            newParent,
            "East",
            rooms));

        Assert.AreSame(existingNeighbor, newParent.East);
        Assert.AreSame(newParent, existingNeighbor.West);

        Assert.AreSame(roomToMove, entrance.East);
        Assert.AreSame(entrance, roomToMove.West);
    }

    [TestMethod]
    public void FindRoomsDisconnectedByMove_RoomOutsideCollection_ThrowsArgumentException()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var outsideRoom = CreateRoom("Outside", 3);

        Link(entrance, roomA, "East");

        var rooms = new List<Room> { entrance, roomA };

        // Act & Assert
        Assert.ThrowsException<ArgumentException>(() => _mapHelper.FindRoomsDisconnectedByMove(
            entrance,
            roomA,
            outsideRoom,
            "North",
            rooms));

        Assert.AreSame(roomA, entrance.East);
        Assert.AreSame(entrance, roomA.West);
    }


    [TestMethod]
    public void FindRoomsDisconnectedByMove_ValidMove_DoesNotModifyAnyRoomConnections()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var roomB = CreateRoom("Room B", 3);
        var newParent = CreateRoom("New Parent", 4);

        Link(entrance, roomA, "East");
        Link(roomA, roomB, "East");
        Link(entrance, newParent, "South");

        var rooms = new List<Room>
        {
            entrance, roomA, roomB, newParent
        };

        var originalConnections = rooms.ToDictionary(
            room => room,
            room => new
            {
                room.North,
                room.South,
                room.East,
                room.West
            });

        // Act
        _mapHelper.FindRoomsDisconnectedByMove(
            entrance,
            roomA,
            newParent,
            "East",
            rooms);

        // Assert
        foreach (var room in rooms)
        {
            var original = originalConnections[room];

            Assert.AreSame(original.North, room.North);
            Assert.AreSame(original.South, room.South);
            Assert.AreSame(original.East, room.East);
            Assert.AreSame(original.West, room.West);
        }
    }


    [TestMethod]
    public void FindRoomsDisconnectedByMove_SpatialValidationFailure_DoesNotModifyGraph()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomToMove = CreateRoom("Room To Move", 2);
        var roomA = CreateRoom("Room A", 3);
        var newParent = CreateRoom("New Parent", 4);
        var occupant = CreateRoom("Occupant", 5);

        Link(entrance, roomToMove, "North");
        Link(entrance, roomA, "East");
        Link(entrance, newParent, "South");
        Link(roomA, occupant, "South");

        var rooms = new List<Room>
        {
            entrance,
            roomToMove,
            roomA,
            newParent,
            occupant
        };

        // Capture all original directional references.
        var originalConnections = rooms.ToDictionary(
            room => room,
            room => (
                room.North,
                room.South,
                room.East,
                room.West));

        // Act
        Assert.ThrowsException<InvalidOperationException>(() => _mapHelper.FindRoomsDisconnectedByMove(
            entrance,
            roomToMove,
            newParent,
            "East",
            rooms));

        // Assert
        foreach (var room in rooms)
        {
            var original = originalConnections[room];

            Assert.AreSame(
                original.North,
                room.North,
                $"{room.Name}: North connection changed.");

            Assert.AreSame(
                original.South,
                room.South,
                $"{room.Name}: South connection changed.");

            Assert.AreSame(
                original.East,
                room.East,
                $"{room.Name}: East connection changed.");

            Assert.AreSame(
                original.West,
                room.West,
                $"{room.Name}: West connection changed.");
        }

        // The map should still pass coordinate validation.
        var grid = _mapHelper.GetRoomGrid(entrance);

        Assert.AreEqual(rooms.Count, grid.Count);
    }
}