using ConsoleGame.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MapHelperTests;

[TestClass]
public class CreateDungeonMapTests
{
    private Mock<IRandomProvider> _random = null!;
    private MapHelper _helper = null!;

    private static readonly string[] Directions =
    [
        "North",
        "South",
        "East",
        "West"
    ];

    [TestInitialize]
    public void Setup()
    {
        _random = new Mock<IRandomProvider>();

        _random.Setup(r => r.Next()).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _random.Setup(r => r.NextDouble()).Returns(0.0);

        _helper = new MapHelper(_random.Object);
    }

    private static List<Room> CreateRooms(int combatRoomCount)
    {
        var rooms = new List<Room>
        {
            new Room
            {
                Id = 1,
                Name = "Entrance"
            }
        };

        for (var i = 0; i < combatRoomCount; i++)
        {
            rooms.Add(new Room
            {
                Id = i + 2,
                Name = $"Room {i + 1}"
            });
        }

        return rooms;
    }

    private static void AssertDisconnected(IEnumerable<Room> rooms)
    {
        foreach (var room in rooms)
        {
            Assert.IsNull(room.North, $"{room.Name} has a North connection.");
            Assert.IsNull(room.South, $"{room.Name} has a South connection.");
            Assert.IsNull(room.East, $"{room.Name} has an East connection.");
            Assert.IsNull(room.West, $"{room.Name} has a West connection.");
        }
    }

    private void AssertValidMap(List<Room> rooms, Room entrance, int expectedCount)
    {
        Assert.AreEqual(expectedCount, rooms.Count);

        Assert.AreSame(entrance, rooms[0]);

        Assert.AreEqual(
            rooms.Count,
            rooms.Distinct<Room>(ReferenceEqualityComparer.Instance).Count());

        // Every room must be reachable from the entrance.
        var grid = _helper.GetRoomGrid(entrance);

        Assert.AreEqual(expectedCount, grid.Count);
        Assert.AreSame(entrance, grid[(0, 0)]);

        foreach (var room in rooms)
        {
            Assert.IsTrue(
                grid.Values.Any(r => ReferenceEquals(r, room)),
                $"{room.Name} is not reachable from the entrance.");
        }

        foreach (var (position, room) in grid)
        {
            foreach (var direction in Directions)
            {
                var neighbor = _helper.GetNeighbor(room, direction);

                if (neighbor == null)
                    continue;

                // No self-referencing connections.
                Assert.AreNotSame(room, neighbor);

                // Every connection must reference a generated room.
                Assert.IsTrue(
                    rooms.Any(r => ReferenceEquals(r, neighbor)),
                    $"{room.Name} connects to a room outside the dungeon.");

                // Every connection must be reciprocal.
                var reverse = _helper.GetReverseDirection(direction);

                Assert.AreSame(
                    room,
                    _helper.GetNeighbor(neighbor, reverse));

                // Every connection must be spatially consistent.
                var (dx, dy) = _helper.GetDirectionOffset(direction);

                var expectedPosition = (position.x + dx, position.y + dy);

                Assert.IsTrue(grid.ContainsKey(expectedPosition));

                Assert.AreSame(neighbor, grid[expectedPosition]);
            }
        }
    }

    #region Room count validation

    [DataTestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-10)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(1)]
    public void CreateDungeonMap_InvalidRoomCount_ThrowsArgumentOutOfRangeException(int roomCount)
    {
        var rooms = CreateRooms(30);

        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _helper.CreateDungeonMap(roomCount, rooms[0], rooms));

        Assert.AreEqual("roomCount", exception.ParamName);

        AssertDisconnected(rooms);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeonMap_NullEntrance_ThrowsArgumentNullException()
    {
        var rooms = CreateRooms(10);

        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.CreateDungeonMap(11, null!, rooms));

        Assert.AreEqual("entrance", exception.ParamName);

        AssertDisconnected(rooms);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeonMap_NullAvailableRooms_ThrowsArgumentNullException()
    {
        var entrance = new Room { Name = "Entrance" };

        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.CreateDungeonMap(11, entrance, null!));

        Assert.AreEqual("availableRooms", exception.ParamName);

        AssertDisconnected([entrance]);

        _random.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(2)]
    [DataRow(11)]
    [DataRow(21)]
    [DataRow(31)]
    public void CreateDungeonMap_ExactNumberOfAvailableRooms_GeneratesCompleteMap(int roomCount)
    {
        var rooms = CreateRooms(roomCount - 1);
        var entrance = rooms[0];

        var result = _helper.CreateDungeonMap(roomCount, entrance, rooms);

        AssertValidMap(result, entrance, roomCount);

        CollectionAssert.AreEquivalent(rooms, result);
    }

    [DataTestMethod]
    [DataRow(2)]
    [DataRow(11)]
    [DataRow(21)]
    [DataRow(31)]
    public void CreateDungeonMap_ExtraAvailableRooms_GeneratesExactRequestedCount(int roomCount)
    {
        var rooms = CreateRooms(50);
        var entrance = rooms[0];

        var result = _helper.CreateDungeonMap(roomCount, entrance, rooms);

        AssertValidMap(result, entrance, roomCount);

        Assert.AreEqual(51, rooms.Count);
    }

    [DataTestMethod]
    [DataRow(11, 9)]
    [DataRow(21, 19)]
    [DataRow(31, 29)]
    [DataRow(31, 10)]
    public void CreateDungeonMap_InsufficientRooms_ThrowsBeforeRandomSelection(
        int requestedRoomCount, int availableCombatRooms)
    {
        var rooms = CreateRooms(availableCombatRooms);
        var entrance = rooms[0];

        var availableRoomCount = rooms.Count;

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(requestedRoomCount, entrance, rooms));

        Assert.AreEqual(
            $"Insufficient rooms for dungeon generation. Required: {requestedRoomCount}, Available: {availableRoomCount}.",
            exception.Message);

        AssertDisconnected(rooms);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeonMap_EmptyAvailableRooms_ThrowsWithoutMutation()
    {
        var entrance = new Room { Name = "Entrance" };
        var rooms = new List<Room>();

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(2, entrance, rooms));

        Assert.AreEqual(
            "Insufficient rooms for dungeon generation. Required: 2, Available: 1.",
            exception.Message);

        AssertDisconnected([entrance]);

        Assert.AreEqual(0, rooms.Count);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeonMap_EntranceIsOnlyAvailableRoom_ThrowsWithoutMutation()
    {
        var entrance = new Room { Name = "Entrance" };

        var rooms = new List<Room> { entrance };

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(2, entrance, rooms));

        Assert.AreEqual(
            "Insufficient rooms for dungeon generation. Required: 2, Available: 1.",
            exception.Message);

        AssertDisconnected(rooms);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeonMap_ExtremeRequestedCount_ThrowsWithoutOverflow()
    {
        var rooms = CreateRooms(30);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(int.MaxValue, rooms[0], rooms));

        Assert.AreEqual(
            $"Insufficient rooms for dungeon generation. Required: {int.MaxValue}, Available: 31.",
            exception.Message);

        AssertDisconnected(rooms);

        _random.VerifyNoOtherCalls();
    }

    #endregion

    #region Entrance and room identity

    [TestMethod]
    public void CreateDungeonMap_EntranceNotIncludedInAvailableRooms_StillIncludesEntrance()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];

        rooms.RemoveAt(0);

        Assert.AreEqual(10, rooms.Count);

        var result = _helper.CreateDungeonMap(11, entrance, rooms);

        AssertValidMap(result, entrance, 11);

        Assert.AreSame(entrance, result[0]);

        Assert.AreEqual(10, rooms.Count);

        Assert.IsFalse(rooms.Any(r => ReferenceEquals(r, entrance)));
    }

    [TestMethod]
    public void CreateDungeonMap_EntranceNotFirstInAvailableRooms_StillPlacesEntranceFirst()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];

        rooms.RemoveAt(0);
        rooms.Add(entrance);

        var result = _helper.CreateDungeonMap(11, entrance, rooms);

        AssertValidMap(result, entrance, 11);

        Assert.AreSame(entrance, result[0]);
        Assert.AreSame(entrance, rooms.Last());
    }

    [TestMethod]
    public void CreateDungeonMap_RepeatedEntranceReference_IncludesEntranceOnlyOnce()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];

        rooms.Add(entrance);
        rooms.Add(entrance);

        var result = _helper.CreateDungeonMap(11, entrance, rooms);

        AssertValidMap(result, entrance, 11);

        Assert.AreEqual(
            1,
            result.Count(r => ReferenceEquals(r, entrance)));

        Assert.AreEqual(13, rooms.Count);
    }

    [TestMethod]
    public void CreateDungeonMap_RepeatedRoomReferences_DoesNotDuplicateRooms()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];

        rooms.Add(rooms[1]);
        rooms.Add(rooms[2]);
        rooms.Add(rooms[3]);

        var result = _helper.CreateDungeonMap(11, entrance, rooms);

        AssertValidMap(result, entrance, 11);

        Assert.AreEqual(14, rooms.Count);
    }

    [TestMethod]
    public void CreateDungeonMap_DuplicateReferencesDoNotIncreaseAvailableRoomCount()
    {
        var rooms = CreateRooms(5);
        var entrance = rooms[0];

        // The list contains enough entries, but insufficient unique rooms.
        for (var i = 0; i < 10; i++)
            rooms.Add(rooms[1]);

        Assert.IsTrue(rooms.Count >= 11);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(11, entrance, rooms));

        Assert.AreEqual(
            "Insufficient rooms for dungeon generation. Required: 11, Available: 6.",
            exception.Message);

        AssertDisconnected(rooms);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeonMap_ReturnsOriginalRoomInstances()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];

        var result = _helper.CreateDungeonMap(11, entrance, rooms);

        foreach (var room in result)
        {
            Assert.IsTrue(
                rooms.Any(original => ReferenceEquals(original, room)));
        }
    }

    #endregion

    #region Map integrity

    [DataTestMethod]
    [DataRow(11)]
    [DataRow(21)]
    [DataRow(31)]
    public void CreateDungeonMap_SupportedDungeonSizes_ProduceConnectedReciprocalMaps(int roomCount)
    {
        var rooms = CreateRooms(40);
        var entrance = rooms[0];

        var result = _helper.CreateDungeonMap(roomCount, entrance, rooms);

        AssertValidMap(result, entrance, roomCount);
    }

    [DataTestMethod]
    [DataRow(11)]
    [DataRow(21)]
    [DataRow(31)]
    public void CreateDungeonMap_UnusedRooms_RemainDisconnected(int roomCount)
    {
        var rooms = CreateRooms(40);
        var entrance = rooms[0];

        var result = _helper.CreateDungeonMap(roomCount, entrance, rooms);

        var unusedRooms = rooms
            .Where(room => !result.Any(r => ReferenceEquals(r, room)))
            .ToList();

        Assert.AreEqual(rooms.Count - roomCount, unusedRooms.Count);

        AssertDisconnected(unusedRooms);

        AssertValidMap(result, entrance, roomCount);
    }

    [TestMethod]
    public void CreateDungeonMap_DoesNotModifyAvailableRoomCollection()
    {
        var rooms = CreateRooms(30);
        var entrance = rooms[0];

        var originalOrder = rooms.ToList();

        var result = _helper.CreateDungeonMap(11, entrance, rooms);

        Assert.AreNotSame(rooms, result);

        CollectionAssert.AreEqual(originalOrder, rooms);

        Assert.AreEqual(31, rooms.Count);
        Assert.AreEqual(11, result.Count);
    }

    [TestMethod]
    public void CreateDungeonMap_DoesNotModifyRoomIdentityProperties()
    {
        var rooms = CreateRooms(30);

        var snapshots = rooms.Select(room => new
        {
            Room = room,
            room.Id,
            room.Name,
            room.Description
        }).ToList();

        _helper.CreateDungeonMap(21, rooms[0], rooms);

        foreach (var snapshot in snapshots)
        {
            Assert.AreEqual(snapshot.Id, snapshot.Room.Id);
            Assert.AreEqual(snapshot.Name, snapshot.Room.Name);
            Assert.AreEqual(snapshot.Description, snapshot.Room.Description);
        }
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CreateDungeonMap_DifferentRandomSelections_ProducesValidMap(bool selectLast)
    {
        var rooms = CreateRooms(40);
        var entrance = rooms[0];

        _random.Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int maximum) => selectLast ? maximum - 1 : 0);

        var result = _helper.CreateDungeonMap(31, entrance, rooms);

        AssertValidMap(result, entrance, 31);
    }

    [DataTestMethod]
    [DataRow(11, 42)]
    [DataRow(21, 42)]
    [DataRow(31, 42)]
    [DataRow(11, 100)]
    [DataRow(21, 100)]
    [DataRow(31, 100)]
    public void CreateDungeonMap_SeededRandomness_ProducesValidMap(int roomCount, int seed)
    {
        var random = new Random(seed);

        _random.Setup(r => r.Next())
            .Returns(() => random.Next());

        _random.Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => random.Next(max));

        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => random.Next(min, max));

        _random.Setup(r => r.NextDouble())
            .Returns(() => random.NextDouble());

        var rooms = CreateRooms(40);
        var entrance = rooms[0];

        var result = _helper.CreateDungeonMap(roomCount, entrance, rooms);

        AssertValidMap(result, entrance, roomCount);
    }

    [DataTestMethod]
    [DataRow(11)]
    [DataRow(21)]
    [DataRow(31)]
    public void CreateDungeonMap_SameSeedAndTemplates_ProducesEquivalentMap(int roomCount)
    {
        var random = new Random(42);

        _random.Setup(r => r.Next())
            .Returns(() => random.Next());

        _random.Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => random.Next(max));

        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int max) => random.Next(min, max));

        _random.Setup(r => r.NextDouble())
            .Returns(() => random.NextDouble());

        var firstRooms = CreateRooms(40);
        var firstEntrance = firstRooms[0];

        var firstMap = _helper.CreateDungeonMap(
            roomCount, firstEntrance, firstRooms);

        // Reset the random sequence and use fresh room instances.
        random = new Random(42);

        var secondRooms = CreateRooms(40);
        var secondEntrance = secondRooms[0];

        var secondMap = _helper.CreateDungeonMap(
            roomCount, secondEntrance, secondRooms);

        AssertValidMap(firstMap, firstEntrance, roomCount);
        AssertValidMap(secondMap, secondEntrance, roomCount);

        var firstGrid = _helper.GetRoomGrid(firstEntrance);
        var secondGrid = _helper.GetRoomGrid(secondEntrance);

        Assert.AreEqual(firstGrid.Count, secondGrid.Count);

        foreach (var (position, firstRoom) in firstGrid)
        {
            Assert.IsTrue(secondGrid.ContainsKey(position));

            var secondRoom = secondGrid[position];

            Assert.AreEqual(firstRoom.Id, secondRoom.Id);
            Assert.AreEqual(firstRoom.Name, secondRoom.Name);
            Assert.AreNotSame(firstRoom, secondRoom);

            foreach (var direction in Directions)
            {
                var firstNeighbor = _helper.GetNeighbor(firstRoom, direction);
                var secondNeighbor = _helper.GetNeighbor(secondRoom, direction);

                Assert.AreEqual(firstNeighbor?.Id, secondNeighbor?.Id);
            }
        }
    }

    #endregion

    #region Existing connection validation

    [TestMethod]
    public void CreateDungeonMap_PreconnectedRooms_ThrowsWithoutModifyingConnections()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];
        var firstRoom = rooms[1];

        entrance.North = firstRoom;
        firstRoom.South = entrance;

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(11, entrance, rooms));

        Assert.AreEqual(
            "Procedural map generation requires disconnected rooms.",
            exception.Message);

        Assert.AreSame(firstRoom, entrance.North);
        Assert.AreSame(entrance, firstRoom.South);

        AssertDisconnected(rooms.Skip(2));

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeonMap_DisconnectedEntranceButConnectedCombatRooms_RejectsMap()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];

        var firstRoom = rooms[1];
        var secondRoom = rooms[2];

        firstRoom.East = secondRoom;
        secondRoom.West = firstRoom;

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(11, entrance, rooms));

        Assert.AreEqual(
            "Procedural map generation requires disconnected rooms.",
            exception.Message);

        AssertDisconnected([entrance]);

        Assert.AreSame(secondRoom, firstRoom.East);
        Assert.AreSame(firstRoom, secondRoom.West);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeonMap_NonReciprocalExistingConnection_RejectsMap()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];

        entrance.North = rooms[1];

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(11, entrance, rooms));

        Assert.AreEqual(
            "Procedural map generation requires disconnected rooms.",
            exception.Message);

        Assert.AreSame(rooms[1], entrance.North);
        Assert.IsNull(rooms[1].South);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateDungeonMap_ReusingPreviouslyConnectedRooms_RejectsSecondGeneration()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];

        var firstMap = _helper.CreateDungeonMap(11, entrance, rooms);

        var originalGrid = _helper.GetRoomGrid(entrance);

        _random.Invocations.Clear();

        Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(11, entrance, rooms));

        AssertValidMap(firstMap, entrance, 11);

        var currentGrid = _helper.GetRoomGrid(entrance);

        foreach (var (position, room) in originalGrid)
        {
            Assert.AreSame(room, currentGrid[position]);
        }

        _random.VerifyNoOtherCalls();
    }

    #endregion

    #region Generation exception safety

    [TestMethod]
    public void CreateDungeonMap_RandomProviderThrowsDuringShuffle_LeavesRoomsDisconnected()
    {
        var rooms = CreateRooms(30);
        var entrance = rooms[0];

        var originalOrder = rooms.ToList();

        var expectedException = new InvalidOperationException(
            "Room shuffle failed.");

        _random.Setup(r => r.Next(It.IsAny<int>()))
            .Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(11, entrance, rooms));

        Assert.AreSame(expectedException, exception);

        AssertDisconnected(rooms);

        CollectionAssert.AreEqual(originalOrder, rooms);
    }

    [TestMethod]
    public void CreateDungeonMap_RandomProviderThrowsDuringPlacement_LeavesRoomsDisconnected()
    {
        var rooms = CreateRooms(30);
        var entrance = rooms[0];

        var originalOrder = rooms.ToList();

        var expectedException = new InvalidOperationException(
            "Room placement failed.");

        var directionSelections = 0;

        _random.Setup(r => r.Next())
            .Returns(() =>
            {
                directionSelections++;

                // The entrance's placements have already
                // been planned when the next room is processed.
                if (directionSelections == 5)
                    throw expectedException;

                return 0;
            });

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(11, entrance, rooms));

        Assert.AreSame(expectedException, exception);

        Assert.AreEqual(5, directionSelections);

        AssertDisconnected(rooms);

        CollectionAssert.AreEqual(originalOrder, rooms);
    }

    [TestMethod]
    public void CreateDungeonMap_RandomProviderThrowsDuringNeighborPlanning_LeavesRoomsDisconnected()
    {
        var rooms = CreateRooms(10);
        var entrance = rooms[0];

        var expectedException = new InvalidOperationException(
            "Neighbor connection planning failed.");

        // With the deterministic first-selection strategy and
        // seven rooms, optional neighboring links are available.
        _random.Setup(r => r.NextDouble())
            .Throws(expectedException);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(7, entrance, rooms));

        Assert.AreSame(expectedException, exception);

        AssertDisconnected(rooms);

        _random.Verify(r => r.NextDouble(), Times.Once);
    }

    [TestMethod]
    public void CreateDungeonMap_RoomsRemainDisconnectedUntilPlanningCompletes()
    {
        var rooms = CreateRooms(30);
        var entrance = rooms[0];

        _random.Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int _) =>
            {
                AssertDisconnected(rooms);

                return 0;
            });

        _random.Setup(r => r.Next())
            .Returns(() =>
            {
                AssertDisconnected(rooms);

                return 0;
            });

        _random.Setup(r => r.NextDouble())
            .Returns(() =>
            {
                AssertDisconnected(rooms);

                return 0.0;
            });

        var result = _helper.CreateDungeonMap(31, entrance, rooms);

        AssertValidMap(result, entrance, 31);
    }

    [TestMethod]
    public void CreateDungeonMap_GenerationFailureThenRetry_ProducesValidMap()
    {
        var rooms = CreateRooms(30);
        var entrance = rooms[0];

        var directionSelections = 0;

        _random.Setup(r => r.Next())
            .Returns(() =>
            {
                directionSelections++;

                if (directionSelections == 5)
                    throw new InvalidOperationException("Placement failed.");

                return 0;
            });

        Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(21, entrance, rooms));

        AssertDisconnected(rooms);

        // Restore a working random provider.
        _random.Setup(r => r.Next()).Returns(0);

        var result = _helper.CreateDungeonMap(21, entrance, rooms);

        AssertValidMap(result, entrance, 21);
    }

    [TestMethod]
    public void CreateDungeonMap_InsufficientRoomsThenRetry_ProducesValidMap()
    {
        var rooms = CreateRooms(5);
        var entrance = rooms[0];

        Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.CreateDungeonMap(11, entrance, rooms));

        AssertDisconnected(rooms);

        for (var i = 0; i < 5; i++)
        {
            rooms.Add(new Room
            {
                Id = rooms.Count + 1,
                Name = $"Additional Room {i + 1}"
            });
        }

        var result = _helper.CreateDungeonMap(11, entrance, rooms);

        AssertValidMap(result, entrance, 11);
    }

    #endregion
}