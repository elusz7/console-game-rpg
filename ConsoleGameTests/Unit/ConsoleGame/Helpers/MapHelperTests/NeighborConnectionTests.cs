using ConsoleGame.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MapHelperTests;

[TestClass]
public class NeighborConnectionTests
{
    private Mock<IRandomProvider> _randomProvider = null!;
    private MapHelper _mapHelper = null!;

    [TestInitialize]
    public void TestInitialize()
    {
        _randomProvider = new Mock<IRandomProvider>();
        _mapHelper = new MapHelper(_randomProvider.Object);
    }

    private static Room CreateRoom(string name, int id = 0)
    {
        return new Room(name, $"{name} description") { Id = id };
    }

    private void Link(Room from, Room to, string direction)
    {
        _mapHelper.LinkRooms(from, to, direction);
    }

    // Creates a square:
    //
    // Entrance -- Room A
    //    |          |
    // Room B  -- Room C
    //
    // The Entrance-to-Room A, Entrance-to-Room B,
    // and Room B-to-Room C connections already exist.
    // Room A-to-Room C is the one unlinked adjacency.

    private (Room entrance, Room roomA, Room roomB, Room roomC, List<Room> rooms)
        CreateSquareWithOneUnlinkedConnection()
    {
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var roomB = CreateRoom("Room B", 3);
        var roomC = CreateRoom("Room C", 4);

        Link(entrance, roomA, "East");
        Link(entrance, roomB, "South");
        Link(roomB, roomC, "East");

        return (
            entrance,
            roomA,
            roomB,
            roomC,
            [entrance, roomA, roomB, roomC]);
    }

    // FindUnlinkedNeighbors
    [TestMethod]
    public void FindUnlinkedNeighbors_OneUnlinkedAdjacentPair_ReturnsThatPair()
    {
        // Arrange
        var (_, roomA, _, roomC, rooms) =
            CreateSquareWithOneUnlinkedConnection();

        // Act
        var result = _mapHelper.FindUnlinkedNeighbors(rooms);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreSame(roomC, result[(roomA, "South")]);
    }

    [TestMethod]
    public void FindUnlinkedNeighbors_AlreadyLinkedAdjacentRooms_ReturnsEmptyDictionary()
    {
        // Arrange
        var (_, roomA, _, roomC, rooms) =
            CreateSquareWithOneUnlinkedConnection();

        Link(roomA, roomC, "South");

        // Act
        var result = _mapHelper.FindUnlinkedNeighbors(rooms);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void FindUnlinkedNeighbors_LinearMapWithNoAdditionalAdjacencies_ReturnsEmptyDictionary()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var roomB = CreateRoom("Room B", 3);

        Link(entrance, roomA, "East");
        Link(roomA, roomB, "East");

        var rooms = new List<Room> { entrance, roomA, roomB };

        // Act
        var result = _mapHelper.FindUnlinkedNeighbors(rooms);

        // Assert
        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void FindUnlinkedNeighbors_DisconnectedRoomNotOnGrid_IgnoresDisconnectedRoom()
    {
        // Arrange
        var (_, roomA, _, roomC, rooms) = CreateSquareWithOneUnlinkedConnection();

        var disconnectedRoom = CreateRoom("Disconnected");
        rooms.Add(disconnectedRoom);

        // Act
        var result = _mapHelper.FindUnlinkedNeighbors(rooms);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreSame(roomC, result[(roomA, "South")]);
        Assert.IsFalse(result.Keys.Any(k => ReferenceEquals(k.From, disconnectedRoom)));
        Assert.IsFalse(result.Values.Any(r => ReferenceEquals(r, disconnectedRoom)));
    }

    [TestMethod]
    public void FindUnlinkedNeighbors_ReversePairIsNotDuplicated_ReturnsSingleEntry()
    {
        // Arrange
        var (_, roomA, _, roomC, rooms) =
            CreateSquareWithOneUnlinkedConnection();

        // Act
        var result = _mapHelper.FindUnlinkedNeighbors(rooms);

        // Assert
        Assert.AreEqual(1, result.Count);

        Assert.IsTrue(
            result.ContainsKey((roomA, "South")) ||
            result.ContainsKey((roomC, "North")));
    }

    [TestMethod]
    public void FindUnlinkedNeighbors_DoesNotModifyExistingConnections()
    {
        // Arrange
        var (entrance, roomA, roomB, roomC, rooms) =
            CreateSquareWithOneUnlinkedConnection();

        // Act
        _mapHelper.FindUnlinkedNeighbors(rooms);

        // Assert
        Assert.AreSame(roomA, entrance.East);
        Assert.AreSame(roomB, entrance.South);
        Assert.AreSame(roomC, roomB.East);

        Assert.IsNull(roomA.South);
        Assert.IsNull(roomC.North);
    }

    [TestMethod]
    public void FindUnlinkedNeighbors_EmptyRoomCollection_ThrowsInvalidOperationException()
    {
        // Arrange
        var rooms = new List<Room>();

        // Act & Assert
        Assert.ThrowsException<InvalidOperationException>(
            () => _mapHelper.FindUnlinkedNeighbors(rooms));
    }

    [TestMethod]
    public void FindUnlinkedNeighbors_EntranceMissing_ThrowsInvalidOperationException()
    {
        // Arrange
        var roomA = CreateRoom("Room A");
        var roomB = CreateRoom("Room B");

        Link(roomA, roomB, "East");

        var rooms = new List<Room> { roomA, roomB };

        // Act & Assert
        Assert.ThrowsException<InvalidOperationException>(
            () => _mapHelper.FindUnlinkedNeighbors(rooms));
    }

    [TestMethod]
    public void FindUnlinkedNeighbors_DuplicateRoomNames_UsesRoomReferences()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Treasure Room", 2);
        var roomB = CreateRoom("Treasure Room", 3);
        var roomC = CreateRoom("Boss Room", 4);

        // Entrance -- Room A
        //    |          |
        // Room B    . Room C
        //
        // The missing connection is Room B -> Room C.

        Link(entrance, roomA, "East");
        Link(entrance, roomB, "South");
        Link(roomA, roomC, "South");

        var rooms = new List<Room>
        {
            entrance,
            roomA,
            roomB,
            roomC
        };

        // Act
        var result = _mapHelper.FindUnlinkedNeighbors(rooms);

        // Assert
        Assert.AreEqual(1, result.Count);

        Assert.IsTrue(
            result.TryGetValue((roomB, "East"), out var neighbor));

        Assert.AreSame(roomC, neighbor);
    }


    [TestMethod]
    public void FindUnlinkedNeighbors_NeighborOutsideSuppliedCollection_IsExcluded()
    {
        // Arrange
        var (entrance, roomA, roomB, roomC, _) =
            CreateSquareWithOneUnlinkedConnection();

        // Full map:
        //
        // Entrance -- Room A
        //    |          .
        // Room B   -- Room C
        //
        // Room A and Room C are spatial neighbors,
        // but their South/North connection is missing.
        //
        // Exclude Room C from the allowed collection.

        var suppliedRooms = new List<Room>
        {
            entrance,
            roomA,
            roomB
        };

        // Act
        var result = _mapHelper.FindUnlinkedNeighbors(
            suppliedRooms);

        // Assert
        Assert.AreEqual(
            0,
            result.Count,
            "Connections to rooms outside the supplied collection should not be offered.");

        Assert.IsFalse(
            result.ContainsKey((roomA, "South")));

        Assert.IsFalse(
            result.Values.Any(r => ReferenceEquals(r, roomC)));

        // The original connections must remain unchanged.
        Assert.AreSame(roomA, entrance.East);
        Assert.AreSame(roomB, entrance.South);
        Assert.AreSame(roomC, roomB.East);

        Assert.IsNull(roomA.South);
        Assert.IsNull(roomC.North);
    }

}
