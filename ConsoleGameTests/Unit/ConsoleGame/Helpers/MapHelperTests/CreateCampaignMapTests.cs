using ConsoleGame.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MapHelperTests;

[TestClass]
public class CreateCampaignMapTests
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

    private static List<Room> CreateAvailableRooms(int count)
    {
        var rooms = new List<Room>
        {
            CreateRoom("Entrance", 1)
        };

        for (int i = 1; i <= count; i++)
        {
            rooms.Add(CreateRoom($"Room {i}", i + 1));
        }

        return rooms;
    }

    private static HashSet<Room> GetReachableRooms(Room entrance)
    {
        var visited = new HashSet<Room>();
        var queue = new Queue<Room>();

        queue.Enqueue(entrance);

        while (queue.Count > 0)
        {
            var room = queue.Dequeue();

            if (!visited.Add(room))
                continue;

            if (room.North != null) queue.Enqueue(room.North);
            if (room.South != null) queue.Enqueue(room.South);
            if (room.East != null) queue.Enqueue(room.East);
            if (room.West != null) queue.Enqueue(room.West);
        }

        return visited;
    }

    private static void AssertConnectionsAreReciprocal(List<Room> rooms)
    {
        var roomSet = rooms.ToHashSet();

        foreach (var room in rooms)
        {
            if (room.North != null)
            {
                Assert.IsTrue(roomSet.Contains(room.North));
                Assert.AreSame(room, room.North.South);
            }

            if (room.South != null)
            {
                Assert.IsTrue(roomSet.Contains(room.South));
                Assert.AreSame(room, room.South.North);
            }

            if (room.East != null)
            {
                Assert.IsTrue(roomSet.Contains(room.East));
                Assert.AreSame(room, room.East.West);
            }

            if (room.West != null)
            {
                Assert.IsTrue(roomSet.Contains(room.West));
                Assert.AreSame(room, room.West.East);
            }
        }
    }

    private static List<Room> CreateCampaignTestRooms(int count)
    {
        var rooms = new List<Room>();

        for (var i = 0; i < count; i++)
        {
            var name = i == 0 ? "Entrance" : $"Room {i}";

            rooms.Add(new Room(name, $"{name} description")
            {
                Id = i + 1
            });
        }

        return rooms;
    }

    private static MapHelper CreateDeterministicCampaignHelper(
        out Mock<IRandomProvider> randomMock)
    {
        randomMock = new Mock<IRandomProvider>();

        randomMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns(0);

        randomMock
            .Setup(r => r.Next())
            .Returns(0);

        randomMock
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        return new MapHelper(randomMock.Object);
    }

    private static void AssertRoomHasNoConnections(Room room)
    {
        Assert.IsNull(room.North, $"{room.Name} has a North connection.");
        Assert.IsNull(room.South, $"{room.Name} has a South connection.");
        Assert.IsNull(room.East, $"{room.Name} has an East connection.");
        Assert.IsNull(room.West, $"{room.Name} has a West connection.");
    }

    private static void AssertReciprocalConnections(IEnumerable<Room> rooms)
    {
        foreach (var room in rooms)
        {
            if (room.North != null)
                Assert.AreSame(room, room.North.South);

            if (room.South != null)
                Assert.AreSame(room, room.South.North);

            if (room.East != null)
                Assert.AreSame(room, room.East.West);

            if (room.West != null)
                Assert.AreSame(room, room.West.East);
        }
    }

    [TestMethod]
    public void CreateCampaignMap_RequestedRoomCount_ReturnsRequestedNumberOfRooms()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(10);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(6, entrance, availableRooms);

        // Assert
        Assert.AreEqual(6, result.Count);
    }

    [TestMethod]
    public void CreateCampaignMap_EntranceIsIncluded_ReturnsEntrance()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(5);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(4, entrance, availableRooms);

        // Assert
        Assert.IsTrue(result.Contains(entrance));
    }

    [TestMethod]
    public void CreateCampaignMap_OnlyEntranceAllowed_ReturnsOnlyEntrance()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(5);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(1, entrance, availableRooms);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreSame(entrance, result[0]);
    }

    [TestMethod]
    public void CreateCampaignMap_ZeroRoomsAllowed_ReturnsOnlyEntrance()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(5);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(0, entrance, availableRooms);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreSame(entrance, result[0]);
    }

    [TestMethod]
    public void CreateCampaignMap_NegativeRoomLimit_ReturnsOnlyEntrance()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(5);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(-5, entrance, availableRooms);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreSame(entrance, result[0]);
    }

    [TestMethod]
    public void CreateCampaignMap_RoomLimitExceedsAvailableRooms_ReturnsAllAvailableRooms()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(3);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(20, entrance, availableRooms);

        // Assert
        Assert.AreEqual(4, result.Count);
        Assert.IsTrue(result.Contains(entrance));
    }

    [TestMethod]
    public void CreateCampaignMap_EmptyAvailableRooms_ReturnsOnlyEntrance()
    {
        // Arrange
        var entrance = CreateRoom("Entrance", 1);
        var availableRooms = new List<Room>();

        // Act
        var result = _mapHelper.CreateCampaignMap(5, entrance, availableRooms);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreSame(entrance, result[0]);
    }

    [TestMethod]
    public void CreateCampaignMap_EntranceAlreadyInAvailableRooms_DoesNotDuplicateEntrance()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(5);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(5, entrance, availableRooms);

        // Assert
        Assert.AreEqual(1, result.Count(r => ReferenceEquals(r, entrance)));
        Assert.AreEqual(result.Count, result.Distinct().Count());
    }

    [TestMethod]
    public void CreateCampaignMap_GeneratedRoomsAreConnected_EveryRoomIsReachableFromEntrance()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(15);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(10, entrance, availableRooms);

        // Assert
        var reachableRooms = GetReachableRooms(entrance);

        Assert.AreEqual(result.Count, reachableRooms.Count);

        foreach (var room in result)
        {
            Assert.IsTrue(
                reachableRooms.Contains(room),
                $"{room.Name} should be reachable from the entrance.");
        }
    }

    [TestMethod]
    public void CreateCampaignMap_GeneratedRoomsHaveNoDuplicates()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(15);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(10, entrance, availableRooms);

        // Assert
        Assert.AreEqual(result.Count, result.Distinct().Count());
    }

    [TestMethod]
    public void CreateCampaignMap_GeneratedConnectionsAreReciprocal()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(15);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(10, entrance, availableRooms);

        // Assert
        AssertConnectionsAreReciprocal(result);
    }

    [TestMethod]
    public void CreateCampaignMap_GeneratedRoomsOccupyUniqueGridPositions()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(15);
        var entrance = availableRooms[0];

        // Act
        var result = _mapHelper.CreateCampaignMap(10, entrance, availableRooms);

        // Assert
        var grid = _mapHelper.GetRoomGrid(entrance);

        Assert.AreEqual(result.Count, grid.Count);
        Assert.AreEqual(result.Count, grid.Values.Distinct().Count());
    }

    [TestMethod]
    public void CreateCampaignMap_AvailableRoomsList_ContainsAllRemainingUnselectedRooms()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(10);
        var entrance = availableRooms[0];
        var originalRooms = availableRooms.ToList();

        // Act
        var result = _mapHelper.CreateCampaignMap(4, entrance, availableRooms);

        // Assert
        Assert.AreEqual(originalRooms.Count, availableRooms.Count);

        foreach (var room in availableRooms)
        {
            Assert.IsTrue(originalRooms.Contains(room));
        }

        Assert.AreEqual(4, result.Count);
    }


    [TestMethod]
    public void CreateCampaignMap_RandomProviderThrows_DoesNotModifyAvailableRooms()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(5);
        var entrance = availableRooms[0];

        var originalOrder = availableRooms.ToList();

        _randomProvider
            .Setup(r => r.Next(It.IsAny<int>()))
            .Throws(new InvalidOperationException(
                "Random generation failed."));

        // Act
        var ex = Assert.ThrowsException<InvalidOperationException>(() => _mapHelper.CreateCampaignMap(
            4, entrance, availableRooms));

        // Assert
        Assert.AreEqual("Random generation failed.", ex.Message);

        CollectionAssert.AreEqual(
            originalOrder,
            availableRooms,
            "Failed generation must preserve the caller's room list.");

        Assert.IsTrue(availableRooms.Contains(entrance));

        foreach (var room in availableRooms)
        {
            Assert.IsNull(room.North);
            Assert.IsNull(room.South);
            Assert.IsNull(room.East);
            Assert.IsNull(room.West);
        }
    }


    [TestMethod]
    public void CreateCampaignMap_FailureAfterPartialPlacement_DoesNotModifyConnections()
    {
        // Arrange
        var availableRooms = CreateAvailableRooms(8);
        var entrance = availableRooms[0];

        var originalOrder = availableRooms.ToList();

        // With 8 rooms including the entrance:
        // - Fisher-Yates shuffles 7 candidates using 6 Next(int) calls.
        // - The first frontier selection uses the 7th call.
        // - The next frontier selection uses the 8th call.
        //
        // By that point, the first room's connections have been
        // added to plannedConnections, but not applied to Room objects.
        var randomCalls = 0;

        _randomProvider
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int _) =>
            {
                randomCalls++;

                if (randomCalls == 8)
                {
                    throw new InvalidOperationException(
                        "Map generation interrupted after placement.");
                }

                return 0;
            });

        _randomProvider
            .Setup(r => r.Next())
            .Returns(0);

        _randomProvider
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        // Act
        var ex = Assert.ThrowsException<InvalidOperationException>(() => _mapHelper.CreateCampaignMap(
            7, entrance, availableRooms));

        // Assert
        Assert.AreEqual(
            "Map generation interrupted after placement.",
            ex.Message);

        Assert.AreEqual(
            8,
            randomCalls,
            "The failure should occur after the first placement decisions.");

        // The input collection must remain unchanged.
        CollectionAssert.AreEqual(
            originalOrder,
            availableRooms);

        // No planned connections should have been committed.
        foreach (var room in originalOrder)
        {
            Assert.IsNull(room.North,
                $"{room.Name} retained a North connection.");

            Assert.IsNull(room.South,
                $"{room.Name} retained a South connection.");

            Assert.IsNull(room.East,
                $"{room.Name} retained an East connection.");

            Assert.IsNull(room.West,
                $"{room.Name} retained a West connection.");
        }
    }


    [TestMethod]
    public void CreateCampaignMap_AvailableRoomsLessThanMaximum_UsesAllAvailableRooms()
    {
        // Arrange
        var helper = CreateDeterministicCampaignHelper(out _);
        var rooms = CreateCampaignTestRooms(4);

        var entrance = rooms[0];

        // Act
        var result = helper.CreateCampaignMap(
            20, entrance, rooms);

        // Assert
        Assert.AreEqual(4, result.Count);
        Assert.AreSame(entrance, result[0]);

        foreach (var room in rooms)
        {
            Assert.IsTrue(
                result.Any(r => ReferenceEquals(r, room)),
                $"{room.Name} was not included.");
        }

        var grid = helper.GetRoomGrid(entrance);

        Assert.AreEqual(4, grid.Count);
    }

    [TestMethod]
    public void CreateCampaignMap_DuplicateRoomReferences_DoesNotPlaceRoomTwice()
    {
        // Arrange
        var helper = CreateDeterministicCampaignHelper(out _);

        var entrance = new Room("Entrance", "Entrance description");
        var roomA = new Room("Room A", "Description A");
        var roomB = new Room("Room B", "Description B");

        var availableRooms = new List<Room>
        {
            entrance,
            roomA,
            roomA,
            roomB,
            roomB,
            entrance
        };

        // Act
        var result = helper.CreateCampaignMap(
            10, entrance, availableRooms);

        // Assert
        Assert.AreEqual(3, result.Count);

        Assert.AreEqual(
            3,
            result.Distinct<Room>(
                ReferenceEqualityComparer.Instance).Count());

        Assert.AreEqual(
            1,
            result.Count(r => ReferenceEquals(r, entrance)));

        Assert.AreEqual(
            1,
            result.Count(r => ReferenceEquals(r, roomA)));

        Assert.AreEqual(
            1,
            result.Count(r => ReferenceEquals(r, roomB)));

        // The caller's collection must remain unchanged.
        Assert.AreEqual(6, availableRooms.Count);
    }

    [TestMethod]
    public void CreateCampaignMap_OnlyEntranceAvailable_ReturnsSingleRoom()
    {
        // Arrange
        var helper = CreateDeterministicCampaignHelper(out var randomMock);

        var entrance = new Room(
            "Entrance",
            "Entrance description");

        // Act
        var result = helper.CreateCampaignMap(
            10, entrance, []);

        // Assert
        Assert.AreEqual(1, result.Count);
        Assert.AreSame(entrance, result[0]);

        AssertRoomHasNoConnections(entrance);

        // No additional neighbors exist to plan.
        randomMock.Verify(
            r => r.NextDouble(),
            Times.Never);
    }


    [TestMethod]
    public void CreateCampaignMap_RandomFailureDuringNeighborPlanning_DoesNotModifyConnections()
    {
        // Arrange
        var helper = CreateDeterministicCampaignHelper(out var randomMock);
        var rooms = CreateCampaignTestRooms(8);

        var entrance = rooms[0];
        var originalOrder = rooms.ToList();

        // With this deterministic layout, eight rooms produce
        // adjacent room pairs eligible for optional connections.
        // NextDouble() is called during neighbor planning.
        randomMock
            .Setup(r => r.NextDouble())
            .Throws(new InvalidOperationException(
                "Neighbor planning failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => helper.CreateCampaignMap(
            8, entrance, rooms));

        // Assert
        Assert.AreEqual(
            "Neighbor planning failed.",
            exception.Message);

        randomMock.Verify(
            r => r.NextDouble(),
            Times.Once);

        // No planned connections should have been committed.
        foreach (var room in rooms)
        {
            AssertRoomHasNoConnections(room);
        }

        // The supplied room list should also be unchanged.
        CollectionAssert.AreEqual(
            originalOrder,
            rooms);
    }


    [TestMethod]
    public void CreateCampaignMap_GeneratedConnections_AreBidirectional()
    {
        // Arrange
        var helper = CreateDeterministicCampaignHelper(out _);
        var rooms = CreateCampaignTestRooms(12);

        // Act
        var result = helper.CreateCampaignMap(
            12, rooms[0], rooms);

        // Assert
        Assert.AreEqual(12, result.Count);

        AssertReciprocalConnections(result);

        // Every connected room must belong to the generated map.
        var roomSet = result.ToHashSet<Room>(
            ReferenceEqualityComparer.Instance);

        foreach (var room in result)
        {
            Room?[] neighbors =
            [
                room.North,
                room.South,
                room.East,
                room.West
            ];

            foreach (var neighbor in neighbors.Where(n => n != null))
            {
                Assert.IsTrue(
                    roomSet.Contains(neighbor!),
                    $"{room.Name} connects to a room outside the map.");
            }
        }
    }

    [TestMethod]
    public void CreateCampaignMap_GeneratedRooms_HaveUniqueCoordinates()
    {
        // Arrange
        var helper = CreateDeterministicCampaignHelper(out _);
        var rooms = CreateCampaignTestRooms(12);

        // Act
        var result = helper.CreateCampaignMap(
            12, rooms[0], rooms);

        var grid = helper.GetRoomGrid(rooms[0]);

        // Assert
        Assert.AreEqual(result.Count, grid.Count);

        Assert.AreEqual(
            result.Count,
            grid.Values.Distinct<Room>(
                ReferenceEqualityComparer.Instance).Count());

        foreach (var room in result)
        {
            // FindRoomCoordinates throws if a room isn't in the grid.
            var coordinates = helper.FindRoomCoordinates(room, grid);

            Assert.IsTrue(
                grid.TryGetValue(coordinates, out var mappedRoom));

            Assert.AreSame(room, mappedRoom);
        }
    }


    [TestMethod]
    public void CreateCampaignMap_OptionalNeighborConnections_UseInjectedRandomProvider()
    {
        // Arrange
        var helper = CreateDeterministicCampaignHelper(out var randomMock);
        var rooms = CreateCampaignTestRooms(8);

        // Act
        var result = helper.CreateCampaignMap(
            8, rooms[0], rooms);

        // Assert
        Assert.AreEqual(8, result.Count);

        // The optional-neighbor calculation uses NextDouble().
        randomMock.Verify(
            r => r.NextDouble(),
            Times.Once);

        // The random provider also selects optional connections.
        randomMock.Verify(
            r => r.Next(It.IsAny<int>()),
            Times.AtLeastOnce);

        AssertReciprocalConnections(result);
    }

    [TestMethod]
    public void CreateCampaignMap_OptionalNeighborConnections_CreateAdditionalValidLinks()
    {
        // Arrange
        var helper = CreateDeterministicCampaignHelper(out _);
        var rooms = CreateCampaignTestRooms(8);

        // Act
        var result = helper.CreateCampaignMap(
            8, rooms[0], rooms);

        // Assert
        Assert.AreEqual(8, result.Count);

        // Count each bidirectional connection only once.
        var totalDirectionalConnections = result.Sum(room =>
            (room.North != null ? 1 : 0) +
            (room.South != null ? 1 : 0) +
            (room.East != null ? 1 : 0) +
            (room.West != null ? 1 : 0));

        Assert.AreEqual(
            0,
            totalDirectionalConnections % 2,
            "Every connection must have a reciprocal reference.");

        var uniqueConnections = totalDirectionalConnections / 2;

        // A connected tree with N rooms requires N-1 edges.
        // Optional neighbor planning should add at least one extra.
        Assert.IsTrue(
            uniqueConnections > result.Count - 1,
            "Expected at least one optional neighbor connection.");

        AssertReciprocalConnections(result);

        // A successful grid traversal verifies spatial consistency.
        var grid = helper.GetRoomGrid(rooms[0]);

        Assert.AreEqual(result.Count, grid.Count);
    }
}