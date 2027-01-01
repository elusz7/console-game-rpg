using ConsoleGame.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MapHelperTests;

[TestClass]
public class RoomDistancesTests
{
    private Mock<IRandomProvider> _randomProvider = null!;
    private MapHelper _mapHelper = null!;

    [TestInitialize]
    public void Setup()
    {
        _randomProvider = new Mock<IRandomProvider>(MockBehavior.Strict);
        _mapHelper = new MapHelper(_randomProvider.Object);
    }

    [TestCleanup]
    public void Cleanup()
    {
        // Every expected random selection must be explicitly verified.
        // Validation failures and empty candidate sets must not roll.
        _randomProvider.VerifyNoOtherCalls();
    }

    private static Room CreateRoom(string name, int id = 0)
        => new Room(name, $"{name} description") { Id = id };

    private void Link(Room from, Room to, string direction)
        => _mapHelper.LinkRooms(from, to, direction);

    // Exercise the shared private selection algorithm through its public contracts.
    private Room? Select(bool singleLinkedOnly, List<Room> rooms)
        => singleLinkedOnly
            ? _mapHelper.GetRandomFurthestSingleLinkedRoomFromEntrance(rooms)
            : _mapHelper.SelectRandomRoomFurthestFromEntrance(rooms);

    private void AssertSelection(bool singleLinkedOnly, List<Room> rooms, Room expected, int candidateCount = 1, int selectedIndex = 0)
    {
        _randomProvider.Setup(r => r.Next(candidateCount)).Returns(selectedIndex);

        var result = Select(singleLinkedOnly, rooms);

        Assert.AreSame(expected, result);
        _randomProvider.Verify(r => r.Next(candidateCount), Times.Once());
    }

    private (Room Entrance, Room East, Room South, Room Southeast, List<Room> Rooms) CreateSquare()
    {
        var entrance = CreateRoom("Entrance");
        var east = CreateRoom("East");
        var south = CreateRoom("South");
        var southeast = CreateRoom("Southeast");

        Link(entrance, east, "East");
        Link(entrance, south, "South");
        Link(south, southeast, "East");
        Link(east, southeast, "South");

        return (entrance, east, south, southeast, [entrance, east, south, southeast]);
    }

    #region Shared selection validation

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_NullRooms_ThrowsArgumentNullException(bool singleLinkedOnly)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => Select(singleLinkedOnly, null!));

        Assert.AreEqual("allRooms", exception.ParamName);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_EmptyCollection_ThrowsInvalidOperationException(bool singleLinkedOnly)
    {
        Assert.ThrowsException<InvalidOperationException>(() => Select(singleLinkedOnly, []));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_MissingEntrance_ThrowsInvalidOperationException(bool singleLinkedOnly)
    {
        var roomA = CreateRoom("Room A", 1);
        var roomB = CreateRoom("Room B", 2);
        Link(roomA, roomB, "East");

        Assert.ThrowsException<InvalidOperationException>(() => Select(singleLinkedOnly, [roomA, roomB]));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_MultipleEntrances_ThrowsInvalidOperationException(bool singleLinkedOnly)
    {
        var first = CreateRoom("Entrance", 1);
        var second = CreateRoom("Entrance", 2);
        Link(first, second, "East");

        Assert.ThrowsException<InvalidOperationException>(() => Select(singleLinkedOnly, [first, second]));
    }

    #endregion

    #region Shared distance calculation and random selection

    [TestMethod]
    [DataRow(true, "North")]
    [DataRow(true, "South")]
    [DataRow(true, "East")]
    [DataRow(true, "West")]
    [DataRow(false, "North")]
    [DataRow(false, "South")]
    [DataRow(false, "East")]
    [DataRow(false, "West")]
    public void SelectRandomFurthestRoom_TwoRooms_ExcludesEntrance(bool singleLinkedOnly, string direction)
    {
        var entrance = CreateRoom("Entrance", 1);
        var room = CreateRoom("Room", 2);
        Link(entrance, room, direction);

        AssertSelection(singleLinkedOnly, [entrance, room], room);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_LinearMap_ReturnsLastRoomRegardlessOfInputOrder(bool singleLinkedOnly)
    {
        var entrance = CreateRoom("Entrance", 1);
        var roomA = CreateRoom("Room A", 2);
        var roomB = CreateRoom("Room B", 3);
        var roomC = CreateRoom("Room C", 4);
        Link(entrance, roomA, "East");
        Link(roomA, roomB, "East");
        Link(roomB, roomC, "East");

        AssertSelection(singleLinkedOnly, [roomB, roomC, entrance, roomA], roomC);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_UnequalBranchLengths_SelectsFurthestEndpoint(bool singleLinkedOnly)
    {
        var entrance = CreateRoom("Entrance");
        var near = CreateRoom("Near");
        var middle = CreateRoom("Middle");
        var far = CreateRoom("Far");
        Link(entrance, near, "West");
        Link(entrance, middle, "East");
        Link(middle, far, "East");

        AssertSelection(singleLinkedOnly, [entrance, near, middle, far], far);
    }

    [TestMethod]
    [DataRow(true, 0)]
    [DataRow(true, 1)]
    [DataRow(false, 0)]
    [DataRow(false, 1)]
    public void SelectRandomFurthestRoom_EqualBranchLengths_RandomlySelectsOnlyAmongFurthestRooms(bool singleLinkedOnly, int selectedIndex)
    {
        var entrance = CreateRoom("Entrance");
        var west = CreateRoom("West");
        var east = CreateRoom("East");
        var westEnd = CreateRoom("West End");
        var eastEnd = CreateRoom("East End");
        var near = CreateRoom("Near");
        Link(entrance, west, "West");
        Link(west, westEnd, "West");
        Link(entrance, east, "East");
        Link(east, eastEnd, "East");
        Link(entrance, near, "North");

        // Candidate order follows the supplied collection: eastEnd, westEnd.
        List<Room> rooms = [near, eastEnd, entrance, west, westEnd, east];
        var expected = selectedIndex == 0 ? eastEnd : westEnd;

        AssertSelection(singleLinkedOnly, rooms, expected, candidateCount: 2, selectedIndex: selectedIndex);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_UsesTraversalDistanceRatherThanGridDistance(bool singleLinkedOnly)
    {
        // Winding End: four movements, two Manhattan units.
        // West End: three movements, three Manhattan units.
        var entrance = CreateRoom("Entrance");
        var north = CreateRoom("North");
        var northeast = CreateRoom("Northeast");
        var east = CreateRoom("East");
        var windingEnd = CreateRoom("Winding End");
        var west1 = CreateRoom("West 1");
        var west2 = CreateRoom("West 2");
        var westEnd = CreateRoom("West End");

        Link(entrance, north, "North");
        Link(north, northeast, "East");
        Link(northeast, east, "South");
        Link(east, windingEnd, "South");
        Link(entrance, west1, "West");
        Link(west1, west2, "West");
        Link(west2, westEnd, "West");

        AssertSelection(singleLinkedOnly, [entrance, north, northeast, east, windingEnd, west1, west2, westEnd], windingEnd);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_CycleWithShortcut_UsesShortestPath(bool singleLinkedOnly)
    {
        // Shortcut End is two movements away (not four via the cycle).
        // Deep End is three movements away and must be selected.
        var (_, east, south, _, rooms) = CreateSquare();
        var shortcutEnd = CreateRoom("Shortcut End");
        var south2 = CreateRoom("South 2");
        var deepEnd = CreateRoom("Deep End");

        Link(east, shortcutEnd, "East");
        Link(south, south2, "South");
        Link(south2, deepEnd, "South");
        rooms.AddRange([shortcutEnd, south2, deepEnd]);

        AssertSelection(singleLinkedOnly, rooms, deepEnd);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_DisconnectedDeadEnds_IgnoresUnreachableRooms(bool singleLinkedOnly)
    {
        var entrance = CreateRoom("Entrance");
        var reachable = CreateRoom("Reachable");
        var disconnectedA = CreateRoom("Disconnected A");
        var disconnectedB = CreateRoom("Disconnected B");

        Link(entrance, reachable, "East");
        Link(disconnectedA, disconnectedB, "East");

        AssertSelection(singleLinkedOnly, [entrance, disconnectedA, reachable, disconnectedB], reachable);
    }

    [TestMethod]
    [DataRow(true, 0)]
    [DataRow(true, 1)]
    [DataRow(false, 0)]
    [DataRow(false, 1)]
    public void SelectRandomFurthestRoom_SameNameAndId_PreservesDistinctRoomReferences(bool singleLinkedOnly, int selectedIndex)
    {
        var entrance = CreateRoom("Entrance");
        var first = CreateRoom("Chamber");
        var second = CreateRoom("Chamber");
        Link(entrance, first, "West");
        Link(entrance, second, "East");

        var expected = selectedIndex == 0 ? first : second;

        AssertSelection(singleLinkedOnly, [entrance, first, second], expected, candidateCount: 2, selectedIndex: selectedIndex);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_DuplicateCandidateReferences_DoNotBiasRandomSelection(bool singleLinkedOnly)
    {
        var entrance = CreateRoom("Entrance");
        var first = CreateRoom("First");
        var second = CreateRoom("Second");
        Link(entrance, first, "West");
        Link(entrance, second, "East");

        // Repeating the first reference must not increase the candidate count.
        AssertSelection(singleLinkedOnly, [entrance, first, first, second], second, candidateCount: 2, selectedIndex: 1);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_ConnectionsChange_RecalculatesDistances(bool singleLinkedOnly)
    {
        var entrance = CreateRoom("Entrance");
        var east = CreateRoom("East");
        var south = CreateRoom("South");
        var southeast = CreateRoom("Southeast");
        var west = CreateRoom("West");
        var westEnd = CreateRoom("West End");

        Link(entrance, south, "South");
        Link(south, southeast, "East");
        Link(southeast, east, "North");
        Link(entrance, west, "West");
        Link(west, westEnd, "West");

        List<Room> rooms = [entrance, east, south, southeast, west, westEnd];

        _randomProvider.Setup(r => r.Next(1)).Returns(0);
        Assert.AreSame(east, Select(singleLinkedOnly, rooms));

        // Shortcut: East drops from distance three to distance one.
        // Southeast and West End remain at distance two.
        Link(entrance, east, "East");

        if (singleLinkedOnly)
        {
            Assert.AreSame(westEnd, Select(true, rooms));
            _randomProvider.Verify(r => r.Next(1), Times.Exactly(2));
        }
        else
        {
            _randomProvider.Setup(r => r.Next(2)).Returns(1);
            Assert.AreSame(westEnd, Select(false, rooms));
            _randomProvider.Verify(r => r.Next(1), Times.Once());
            _randomProvider.Verify(r => r.Next(2), Times.Once());
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SelectRandomFurthestRoom_DoesNotModifyRoomCollectionOrConnections(bool singleLinkedOnly)
    {
        var entrance = CreateRoom("Entrance");
        var middle = CreateRoom("Middle");
        var end = CreateRoom("End");
        var near = CreateRoom("Near");

        Link(entrance, middle, "North");
        Link(middle, end, "East");
        Link(entrance, near, "South");

        List<Room> rooms = [end, entrance, near, middle];
        var before = rooms.Select(r => (Room: r, r.North, r.South, r.East, r.West, r.NorthId, r.SouthId, r.EastId, r.WestId)).ToArray();

        _randomProvider.Setup(r => r.Next(1)).Returns(0);

        Assert.AreSame(end, Select(singleLinkedOnly, rooms));
        Assert.AreSame(end, Select(singleLinkedOnly, rooms));

        Assert.AreEqual(before.Length, rooms.Count);
        for (var i = 0; i < before.Length; i++)
        {
            var snapshot = before[i];
            Assert.AreSame(snapshot.Room, rooms[i]);
            Assert.AreSame(snapshot.North, rooms[i].North);
            Assert.AreSame(snapshot.South, rooms[i].South);
            Assert.AreSame(snapshot.East, rooms[i].East);
            Assert.AreSame(snapshot.West, rooms[i].West);
            Assert.AreEqual(snapshot.NorthId, rooms[i].NorthId);
            Assert.AreEqual(snapshot.SouthId, rooms[i].SouthId);
            Assert.AreEqual(snapshot.EastId, rooms[i].EastId);
            Assert.AreEqual(snapshot.WestId, rooms[i].WestId);
        }

        _randomProvider.Verify(r => r.Next(1), Times.Exactly(2));
    }

    #endregion

    #region GetRandomFurthestSingleLinkedRoomFromEntrance

    [TestMethod]
    public void GetRandomFurthestSingleLinkedRoomFromEntrance_EntranceOnly_ReturnsNull()
    {
        var entrance = CreateRoom("Entrance");

        Assert.IsNull(_mapHelper.GetRandomFurthestSingleLinkedRoomFromEntrance([entrance]));
    }

    [TestMethod]
    public void GetRandomFurthestSingleLinkedRoomFromEntrance_CycleWithoutDeadEnds_ReturnsNull()
    {
        var (_, _, _, _, rooms) = CreateSquare();

        Assert.IsNull(_mapHelper.GetRandomFurthestSingleLinkedRoomFromEntrance(rooms));
    }

    [TestMethod]
    public void GetRandomFurthestSingleLinkedRoomFromEntrance_FurthestRoomHasMultipleLinks_SelectsEligibleDeadEnd()
    {
        var (entrance, _, _, _, rooms) = CreateSquare();
        var west = CreateRoom("West");
        Link(entrance, west, "West");
        rooms.Add(west);

        // Southeast is further away, but west is the only dead end.
        AssertSelection(true, rooms, west);
    }

    [TestMethod]
    public void GetRandomFurthestSingleLinkedRoomFromEntrance_NoReachableDeadEnds_ReturnsNull()
    {
        var entrance = CreateRoom("Entrance");
        var disconnectedA = CreateRoom("Disconnected A");
        var disconnectedB = CreateRoom("Disconnected B");
        Link(disconnectedA, disconnectedB, "East");

        Assert.IsNull(_mapHelper.GetRandomFurthestSingleLinkedRoomFromEntrance([entrance, disconnectedA, disconnectedB]));
    }

    #endregion

    #region SelectRandomRoomFurthestFromEntrance

    [TestMethod]
    public void SelectRandomRoomFurthestFromEntrance_EntranceOnly_ThrowsInvalidOperationException()
    {
        var entrance = CreateRoom("Entrance");

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _mapHelper.SelectRandomRoomFurthestFromEntrance([entrance]));

        Assert.AreEqual("No reachable non-entrance rooms are available.", exception.Message);
    }

    [TestMethod]
    public void SelectRandomRoomFurthestFromEntrance_NoReachableNonEntranceRooms_ThrowsInvalidOperationException()
    {
        var entrance = CreateRoom("Entrance");
        var disconnectedA = CreateRoom("Disconnected A");
        var disconnectedB = CreateRoom("Disconnected B");
        Link(disconnectedA, disconnectedB, "East");

        Assert.ThrowsException<InvalidOperationException>(
            () => _mapHelper.SelectRandomRoomFurthestFromEntrance([entrance, disconnectedA, disconnectedB]));
    }

    [TestMethod]
    public void SelectRandomRoomFurthestFromEntrance_CycleWithoutDeadEnds_SelectsFurthestMultiLinkedRoom()
    {
        var (_, _, _, southeast, rooms) = CreateSquare();

        Assert.AreEqual(2, southeast.GetConnections().Count);
        AssertSelection(false, rooms, southeast);
    }

    [TestMethod]
    public void SelectRandomRoomFurthestFromEntrance_FurthestRoomHasMultipleLinks_DoesNotPreferCloserDeadEnd()
    {
        var (entrance, _, _, southeast, rooms) = CreateSquare();
        var west = CreateRoom("West");
        Link(entrance, west, "West");
        rooms.Add(west);

        AssertSelection(false, rooms, southeast);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void SelectRandomRoomFurthestFromEntrance_TiedSingleAndMultiLinkedRooms_BothAreEligible(int selectedIndex)
    {
        var (entrance, _, _, southeast, rooms) = CreateSquare();
        var west = CreateRoom("West");
        var westEnd = CreateRoom("West End");
        Link(entrance, west, "West");
        Link(west, westEnd, "West");
        rooms.AddRange([west, westEnd]);

        // Southeast and West End are both at distance two.
        Assert.AreEqual(2, southeast.GetConnections().Count);
        Assert.AreEqual(1, westEnd.GetConnections().Count);
        var expected = selectedIndex == 0 ? southeast : westEnd;

        AssertSelection(false, rooms, expected, candidateCount: 2, selectedIndex: selectedIndex);
    }

    #endregion

    #region Boss room selection fallback

    [TestMethod]
    public void BossRoomSelection_DeadEndAvailable_UsesPreferredSelectionWithoutFallback()
    {
        var (entrance, _, _, _, rooms) = CreateSquare();
        var west = CreateRoom("West");
        Link(entrance, west, "West");
        rooms.Add(west);

        _randomProvider.Setup(r => r.Next(1)).Returns(0);

        var selected = _mapHelper.GetRandomFurthestSingleLinkedRoomFromEntrance(rooms)
                       ?? _mapHelper.SelectRandomRoomFurthestFromEntrance(rooms);

        Assert.AreSame(west, selected);
        _randomProvider.Verify(r => r.Next(1), Times.Once());
    }

    [TestMethod]
    public void BossRoomSelection_NoDeadEnds_FallsBackAndConsumesRandomnessOnlyOnce()
    {
        var (_, _, _, southeast, rooms) = CreateSquare();
        _randomProvider.Setup(r => r.Next(1)).Returns(0);

        var selected = _mapHelper.GetRandomFurthestSingleLinkedRoomFromEntrance(rooms)
                       ?? _mapHelper.SelectRandomRoomFurthestFromEntrance(rooms);

        Assert.AreSame(southeast, selected);
        _randomProvider.Verify(r => r.Next(1), Times.Once());
    }

    [TestMethod]
    public void BossRoomSelection_NoReachableNonEntranceRooms_ThrowsWithoutRandomSelection()
    {
        var entrance = CreateRoom("Entrance");
        var disconnected = CreateRoom("Disconnected");
        List<Room> rooms = [entrance, disconnected];

        Assert.ThrowsException<InvalidOperationException>(() =>
        {
            _ = _mapHelper.GetRandomFurthestSingleLinkedRoomFromEntrance(rooms)
                ?? _mapHelper.SelectRandomRoomFurthestFromEntrance(rooms);
        });
    }

    #endregion
}