using ConsoleGame.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class RoomAdministrationRulesTests
{
    private Mock<IRandomProvider> _randomProvider = null!;
    private MapHelper _mapHelper = null!;

    [TestInitialize]
    public void Initialize()
    {
        _randomProvider = new(MockBehavior.Strict);
        _mapHelper = new MapHelper(_randomProvider.Object);
    }

    #region Entrance Identification

    [TestMethod]
    [DataRow(1, "Entrance", true)]
    [DataRow(1, "Renamed Room", true)]
    [DataRow(2, "Entrance", true)]
    [DataRow(2, "ENTRANCE", true)]
    [DataRow(2, "entrance", true)]
    [DataRow(2, "Hall", false)]
    [DataRow(2, "Entrance Hall", false)]
    public void IsEntrance_UsesReservedIdOrName(int id, string name, bool expected)
    {
        var room = NewRoom(id, name);

        Assert.AreEqual(expected, RoomAdministrationRules.IsEntrance(room));
    }

    [TestMethod]
    public void IsEntrance_CoreRoomWithDifferentIdAndName_ReturnsFalse()
    {
        var room = NewRoom(2, "Core Hall", isCore: true);

        Assert.IsFalse(RoomAdministrationRules.IsEntrance(room));
    }

    [TestMethod]
    public void IsEntrance_EntranceWithoutCoreFlag_ReturnsTrue()
    {
        var entrance = NewRoom(1, "Entrance", isCore: false);

        Assert.IsTrue(RoomAdministrationRules.IsEntrance(entrance));
    }

    [TestMethod]
    public void Entrance_ReturnsConfiguredEntranceRegardlessOfCollectionOrder()
    {
        var entrance = NewRoom(1, "Entrance");
        var hall = NewRoom(2, "Hall");
        var vault = NewRoom(3, "Vault");

        var result = RoomAdministrationRules.Entrance([hall, vault, entrance]);

        Assert.AreSame(entrance, result);
    }

    [TestMethod]
    [DataRow("Entrance")]
    [DataRow("ENTRANCE")]
    [DataRow("entrance")]
    public void Entrance_ConfiguredName_IsCaseInsensitive(string name)
    {
        var entrance = NewRoom(1, name);

        Assert.AreSame(entrance, RoomAdministrationRules.Entrance([entrance]));
    }

    [TestMethod]
    public void Entrance_EmptyCollection_Throws()
    {
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.Entrance([]));

        StringAssert.Contains(exception.Message, "Entrance (ID: 1) is missing");
    }

    [TestMethod]
    [DataRow(1, "Hall")]
    [DataRow(2, "Entrance")]
    [DataRow(2, "Hall")]
    public void Entrance_InvalidConfiguration_Throws(int id, string name)
    {
        var room = NewRoom(id, name);

        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.Entrance([room]));
    }

    [TestMethod]
    public void Entrance_IdAndNameBelongToDifferentRooms_Throws()
    {
        var reservedId = NewRoom(1, "Hall");
        var reservedName = NewRoom(2, "Entrance");

        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.Entrance([reservedId, reservedName]));
    }

    #endregion

    #region Room Labels

    [TestMethod]
    public void Label_OrdinaryRoom_DisplaysNameAndId()
    {
        var room = NewRoom(2, "Hall");

        Assert.AreEqual("Hall (ID: 2)", RoomAdministrationRules.Label(room));
    }

    [TestMethod]
    public void Label_CoreRoom_ExplicitlyDescribesDeletionRestriction()
    {
        var room = NewRoom(2, "Hall", isCore: true);

        Assert.AreEqual(
            "Hall (ID: 2) [Core: cannot delete]",
            RoomAdministrationRules.Label(room));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Label_Entrance_ExplicitlyDescribesAllRestrictions(bool isCore)
    {
        var entrance = NewRoom(1, "Entrance", isCore);

        Assert.AreEqual(
            "Entrance (ID: 1) [Entrance: cannot edit, move or delete]",
            RoomAdministrationRules.Label(entrance));
    }

    [TestMethod]
    public void Label_ReservedEntranceName_UsesEntranceRestrictions()
    {
        var room = NewRoom(5, "ENTRANCE", isCore: true);

        Assert.AreEqual(
            "ENTRANCE (ID: 5) [Entrance: cannot edit, move or delete]",
            RoomAdministrationRules.Label(room));
    }

    #endregion

    #region Room Definition Validation

    [TestMethod]
    public void ValidateDefinition_ValidNameAndDescription_DoesNotThrow()
    {
        RoomAdministrationRules.ValidateDefinition(
            "Ancient Library",
            "A quiet room filled with books.");
    }

    [TestMethod]
    public void ValidateDefinition_MinimumNameLength_IsAccepted()
    {
        RoomAdministrationRules.ValidateDefinition("A", "Description.");
    }

    [TestMethod]
    public void ValidateDefinition_MaximumNameLength_IsAccepted()
    {
        var name = new string('A', Room.MaxNameLength);

        RoomAdministrationRules.ValidateDefinition(name, "Description.");
    }

    [TestMethod]
    public void ValidateDefinition_NameExceedsMaximumLength_Throws()
    {
        var name = new string('A', Room.MaxNameLength + 1);

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateDefinition(name, "Description."));

        StringAssert.Contains(exception.Message, $"1 to {Room.MaxNameLength} characters");
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("\t")]
    [DataRow("\r\n")]
    [DataRow(" Hall")]
    [DataRow("Hall ")]
    [DataRow(" Hall ")]
    public void ValidateDefinition_InvalidName_Throws(string name)
    {
        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateDefinition(name, "Description."));
    }

    [TestMethod]
    public void ValidateDefinition_NullName_Throws()
    {
        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateDefinition(null!, "Description."));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("\t")]
    [DataRow("\r\n")]
    public void ValidateDefinition_InvalidDescription_Throws(string description)
    {
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateDefinition("Hall", description));

        Assert.AreEqual("Room description cannot be empty.", exception.Message);
    }

    [TestMethod]
    [DataRow("Description.")]
    [DataRow(" A description with surrounding whitespace. ")]
    [DataRow("First line.\nSecond line.")]
    public void ValidateDescription_NonEmptyDescription_IsAccepted(string description)
    {
        RoomAdministrationRules.ValidateDescription(description);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("\t")]
    [DataRow("\r\n")]
    public void ValidateDescription_EmptyOrWhitespace_Throws(string description)
    {
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateDescription(description));

        Assert.AreEqual("Room description cannot be empty.", exception.Message);
    }

    [TestMethod]
    public void ValidateDescription_NullDescription_Throws()
    {
        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateDescription(null!));
    }

    #endregion

    #region Creation Placements

    [TestMethod]
    public void Placements_OnlyEntranceExists_ReturnsAllFourDirections()
    {
        var entrance = NewRoom(1, "Entrance");
        var rooms = new List<Room> { entrance };

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms);

        Assert.AreEqual(1, result.Count);
        Assert.IsTrue(result.ContainsKey(entrance));

        AssertDirections(result, entrance, "North", "South", "East", "West");

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_EntranceNotFirst_UsesCorrectRoot()
    {
        var entrance = NewRoom(1, "Entrance");
        var hall = NewRoom(2, "Hall");

        Connect(entrance, hall, "North");

        var rooms = new List<Room> { hall, entrance };

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms);

        AssertDirections(result, entrance, "South", "East", "West");
        AssertDirections(result, hall, "North", "East", "West");

        // The supplied collection should retain its original order.
        Assert.AreSame(hall, rooms[0]);
        Assert.AreSame(entrance, rooms[1]);
    }

    [TestMethod]
    public void Placements_ExistingConnection_ExcludesOccupiedDirections()
    {
        var entrance = NewRoom(1, "Entrance");
        var hall = NewRoom(2, "Hall");

        Connect(entrance, hall, "North");

        var rooms = new List<Room> { entrance, hall };
        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms);

        Assert.IsFalse(result[entrance].Contains("North"));
        Assert.IsFalse(result[hall].Contains("South"));

        AssertDirections(result, entrance, "South", "East", "West");
        AssertDirections(result, hall, "North", "East", "West");

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_OccupiedCoordinateWithoutConnection_IsExcluded()
    {
        var rooms = CreateOpenSquare();

        var east = rooms.Single(r => r.Id == 3);
        var corner = rooms.Single(r => r.Id == 4);

        var before = Snapshot(rooms);

        Assert.IsNull(east.North);
        Assert.IsNull(corner.South);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms);

        // The direction is unlinked, but its physical position is occupied.
        Assert.IsFalse(result[east].Contains("North"));
        Assert.IsFalse(result[corner].Contains("South"));

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_UnreachableRooms_AreNotEligibleParents()
    {
        var entrance = NewRoom(1, "Entrance");
        var orphan = NewRoom(2, "Orphan");
        var orphanNeighbor = NewRoom(3, "Orphan Neighbor");

        Connect(orphan, orphanNeighbor, "East");

        var rooms = new List<Room> { entrance, orphan, orphanNeighbor };
        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms);

        Assert.AreEqual(1, result.Count);
        Assert.IsTrue(result.ContainsKey(entrance));
        Assert.IsFalse(result.ContainsKey(orphan));
        Assert.IsFalse(result.ContainsKey(orphanNeighbor));

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_ParentWithFourConnections_IsExcluded()
    {
        var entrance = NewRoom(1, "Entrance");
        var north = NewRoom(2, "North Room");
        var south = NewRoom(3, "South Room");
        var east = NewRoom(4, "East Room");
        var west = NewRoom(5, "West Room");

        Connect(entrance, north, "North");
        Connect(entrance, south, "South");
        Connect(entrance, east, "East");
        Connect(entrance, west, "West");

        var rooms = new List<Room> { entrance, north, south, east, west };

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms);

        Assert.IsFalse(result.ContainsKey(entrance));
        Assert.AreEqual(4, result.Count);

        Assert.IsTrue(result.ContainsKey(north));
        Assert.IsTrue(result.ContainsKey(south));
        Assert.IsTrue(result.ContainsKey(east));
        Assert.IsTrue(result.ContainsKey(west));
    }

    [TestMethod]
    public void Placements_MissingEntrance_Throws()
    {
        var room = NewRoom(2, "Hall");

        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.Placements(_mapHelper, [room]));
    }

    [TestMethod]
    public void Placements_NonReciprocalMap_ThrowsWithoutMutatingMap()
    {
        var entrance = NewRoom(1, "Entrance");
        var hall = NewRoom(2, "Hall");

        entrance.North = hall;
        entrance.NorthId = hall.Id;

        var rooms = new List<Room> { entrance, hall };
        var before = Snapshot(rooms);

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.Placements(_mapHelper, rooms));

        StringAssert.Contains(exception.Message, "non-reciprocal");

        AssertUnchanged(before, rooms);
    }

    #endregion

    #region Movement and Reconnection Placements

    [TestMethod]
    public void Placements_MovingEntrance_Throws()
    {
        var entrance = NewRoom(1, "Entrance");

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.Placements(
                _mapHelper, [entrance], entrance));

        Assert.AreEqual("The entrance cannot be moved.", exception.Message);
    }

    [TestMethod]
    public void Placements_MovingRoomWithReservedEntranceName_Throws()
    {
        var entrance = NewRoom(1, "Entrance");
        var reservedRoom = NewRoom(2, "ENTRANCE");

        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.Placements(
                _mapHelper, [entrance, reservedRoom], reservedRoom));
    }

    [TestMethod]
    public void Placements_MovingLeaf_ExcludesCurrentPlacementAndSelf()
    {
        var entrance = NewRoom(1, "Entrance");
        var hall = NewRoom(2, "Hall");

        Connect(entrance, hall, "North");

        var rooms = new List<Room> { entrance, hall };
        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms, hall);

        Assert.AreEqual(1, result.Count);
        Assert.IsFalse(result.ContainsKey(hall));

        // Moving back to the existing single connection would be a no-op.
        AssertDirections(result, entrance, "South", "East", "West");

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_MovingRoom_ExcludesDirectionsOccupiedByOtherRooms()
    {
        var entrance = NewRoom(1, "Entrance");
        var moving = NewRoom(2, "Moving Room");
        var east = NewRoom(3, "East Room");

        Connect(entrance, moving, "North");
        Connect(entrance, east, "East");

        var rooms = new List<Room> { entrance, moving, east };
        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms, moving);

        AssertDirections(result, entrance, "South", "West");

        Assert.IsFalse(result[entrance].Contains("East"));
        Assert.IsFalse(result[east].Contains("West"));

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_MovingBridge_ExcludesParentsThatWouldBecomeUnreachable()
    {
        var rooms = CreateChain();

        var entrance = rooms.Single(r => r.Id == 1);
        var bridge = rooms.Single(r => r.Id == 2);
        var hall = rooms.Single(r => r.Id == 3);
        var vault = rooms.Single(r => r.Id == 4);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms, bridge);

        Assert.IsTrue(result.ContainsKey(entrance));
        Assert.IsFalse(result.ContainsKey(bridge));
        Assert.IsFalse(result.ContainsKey(hall));
        Assert.IsFalse(result.ContainsKey(vault));

        AssertDirections(result, entrance, "North", "South", "East", "West");

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_MovingRoomWithMultipleConnections_CurrentParentMayRemainEligible()
    {
        var rooms = CreateChain();

        var entrance = rooms.Single(r => r.Id == 1);
        var bridge = rooms.Single(r => r.Id == 2);

        Assert.AreEqual(2, bridge.GetConnections().Count);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms, bridge);

        // Reconnecting the bridge to its current parent would still remove
        // its other connection, so the operation is not a no-op.
        Assert.IsTrue(result[entrance].Contains("North"));

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_MoveIntoUnlinkedButOccupiedCoordinate_IsExcluded()
    {
        var rooms = CreateOpenSquare();

        var entrance = rooms.Single(r => r.Id == 1);
        var east = rooms.Single(r => r.Id == 3);
        var moving = NewRoom(5, "Moving Room");

        Connect(entrance, moving, "West");
        rooms.Add(moving);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms, moving);

        Assert.IsNull(east.North);
        Assert.IsTrue(result.ContainsKey(east));

        // The corner room physically occupies this position.
        Assert.IsFalse(result[east].Contains("North"));

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_MovingLeaf_CanReuseOldCoordinateWithDifferentParent()
    {
        var rooms = CreateOpenSquare();

        var north = rooms.Single(r => r.Id == 2);
        var east = rooms.Single(r => r.Id == 3);
        var corner = rooms.Single(r => r.Id == 4);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms, corner);

        // The corner is currently east of the north room.
        Assert.IsFalse(result[north].Contains("East"));

        // Removing the corner's original connection frees its coordinate.
        // It may then be reattached north of the east room.
        Assert.IsTrue(result[east].Contains("North"));

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_ReconnectingUnreachableRoom_OffersReachableParentsOnly()
    {
        var entrance = NewRoom(1, "Entrance");
        var hall = NewRoom(2, "Hall");
        var orphan = NewRoom(3, "Orphan");
        var orphanNeighbor = NewRoom(4, "Orphan Neighbor");

        Connect(entrance, hall, "North");
        Connect(orphan, orphanNeighbor, "East");

        var rooms = new List<Room> { entrance, hall, orphan, orphanNeighbor };
        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms, orphan);

        Assert.AreEqual(2, result.Count);

        Assert.IsTrue(result.ContainsKey(entrance));
        Assert.IsTrue(result.ContainsKey(hall));
        Assert.IsFalse(result.ContainsKey(orphan));
        Assert.IsFalse(result.ContainsKey(orphanNeighbor));

        AssertDirections(result, entrance, "South", "East", "West");
        AssertDirections(result, hall, "North", "East", "West");

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void Placements_MovingNonEntranceCoreRoom_IsAllowed()
    {
        var entrance = NewRoom(1, "Entrance", isCore: true);
        var coreRoom = NewRoom(2, "Core Hall", isCore: true);

        Connect(entrance, coreRoom, "North");

        var rooms = new List<Room> { entrance, coreRoom };

        var result = RoomAdministrationRules.Placements(_mapHelper, rooms, coreRoom);

        AssertDirections(result, entrance, "South", "East", "West");
        Assert.IsTrue(coreRoom.IsCore);
    }

    #endregion

    #region Unlinked Neighbor Detection

    [TestMethod]
    public void UnlinkedNeighbors_OnlyEntranceExists_ReturnsEmptyCollection()
    {
        var entrance = NewRoom(1, "Entrance");

        var result = RoomAdministrationRules.UnlinkedNeighbors(
            _mapHelper, [entrance]);

        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void UnlinkedNeighbors_OpenSquare_ReturnsMissingConnectionExactlyOnce()
    {
        var rooms = CreateOpenSquare();

        var east = rooms.Single(r => r.Id == 3);
        var corner = rooms.Single(r => r.Id == 4);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.UnlinkedNeighbors(_mapHelper, rooms);

        Assert.AreEqual(1, result.Count);

        // The rule enumerates only East and South to avoid duplicate pairs.
        Assert.AreSame(corner, result[0].From);
        Assert.AreSame(east, result[0].To);
        Assert.AreEqual("South", result[0].Direction);

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void UnlinkedNeighbors_HorizontalMissingConnection_ReturnsEastDirection()
    {
        var entrance = NewRoom(1, "Entrance");
        var north = NewRoom(2, "North Room");
        var east = NewRoom(3, "East Room");
        var corner = NewRoom(4, "Corner");

        Connect(entrance, north, "North");
        Connect(entrance, east, "East");
        Connect(east, corner, "North");

        var rooms = new List<Room> { entrance, north, east, corner };

        var result = RoomAdministrationRules.UnlinkedNeighbors(_mapHelper, rooms);

        Assert.AreEqual(1, result.Count);
        Assert.AreSame(north, result[0].From);
        Assert.AreSame(corner, result[0].To);
        Assert.AreEqual("East", result[0].Direction);
    }

    [TestMethod]
    public void UnlinkedNeighbors_CompleteSquare_ReturnsEmptyCollection()
    {
        var rooms = CreateClosedSquare();
        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.UnlinkedNeighbors(_mapHelper, rooms);

        Assert.AreEqual(0, result.Count);
        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void UnlinkedNeighbors_LinearMap_DoesNotOfferNonAdjacentRooms()
    {
        var rooms = CreateChain();

        var result = RoomAdministrationRules.UnlinkedNeighbors(_mapHelper, rooms);

        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void UnlinkedNeighbors_UnreachableRooms_AreExcluded()
    {
        var rooms = CreateOpenSquare();

        var orphan = NewRoom(5, "Orphan");
        var orphanNeighbor = NewRoom(6, "Orphan Neighbor");

        Connect(orphan, orphanNeighbor, "North");

        rooms.AddRange([orphan, orphanNeighbor]);

        var result = RoomAdministrationRules.UnlinkedNeighbors(_mapHelper, rooms);

        Assert.AreEqual(1, result.Count);

        Assert.IsFalse(result.Any(c =>
            c.From == orphan ||
            c.To == orphan ||
            c.From == orphanNeighbor ||
            c.To == orphanNeighbor));
    }

    [TestMethod]
    public void UnlinkedNeighbors_MissingEntrance_Throws()
    {
        var hall = NewRoom(2, "Hall");

        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.UnlinkedNeighbors(_mapHelper, [hall]));
    }

    #endregion

    #region Disconnection Preview - Room Removal

    [TestMethod]
    public void DisconnectedByRemoval_BridgeRoom_ReturnsNewlyUnreachableRooms()
    {
        var rooms = CreateChain();

        var bridge = rooms.Single(r => r.Id == 2);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, removedRoom: bridge);

        AssertRoomIds(result, 3, 4);

        Assert.IsFalse(result.Contains(bridge));

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_LeafRoom_ReturnsEmptyCollection()
    {
        var rooms = CreateChain();
        var vault = rooms.Single(r => r.Id == 4);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, removedRoom: vault);

        Assert.AreEqual(0, result.Count);
        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_PreviouslyUnreachableRooms_AreNotReported()
    {
        var rooms = CreateChain();

        var bridge = rooms.Single(r => r.Id == 2);
        var orphan = NewRoom(5, "Orphan");
        var orphanNeighbor = NewRoom(6, "Orphan Neighbor");

        Connect(orphan, orphanNeighbor, "East");

        rooms.AddRange([orphan, orphanNeighbor]);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, removedRoom: bridge);

        AssertRoomIds(result, 3, 4);

        Assert.IsFalse(result.Contains(orphan));
        Assert.IsFalse(result.Contains(orphanNeighbor));

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_RoomWithAlternativePath_DoesNotDisconnectSurvivors()
    {
        var rooms = CreateClosedSquare();

        var north = rooms.Single(r => r.Id == 2);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, removedRoom: north);

        Assert.AreEqual(0, result.Count);

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_AlreadyUnreachableRoom_ReturnsEmptyCollection()
    {
        var rooms = CreateChain();
        var orphan = NewRoom(5, "Orphan");

        rooms.Add(orphan);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, removedRoom: orphan);

        Assert.AreEqual(0, result.Count);
        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_NoRemovalSpecified_ReturnsEmptyCollection()
    {
        var rooms = CreateChain();
        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(rooms);

        Assert.AreEqual(0, result.Count);
        AssertUnchanged(before, rooms);
    }

    #endregion

    #region Disconnection Preview - Connection Removal

    [TestMethod]
    public void DisconnectedByRemoval_BridgeConnection_ReturnsDisconnectedComponent()
    {
        var rooms = CreateChain();

        var entrance = rooms.Single(r => r.Id == 1);
        var bridge = rooms.Single(r => r.Id == 2);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, from: entrance, to: bridge);

        AssertRoomIds(result, 2, 3, 4);

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_ReversedEndpoints_ProducesSameResult()
    {
        var rooms = CreateChain();

        var entrance = rooms.Single(r => r.Id == 1);
        var bridge = rooms.Single(r => r.Id == 2);

        var before = Snapshot(rooms);

        var forward = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, from: entrance, to: bridge);

        var reverse = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, from: bridge, to: entrance);

        CollectionAssert.AreEquivalent(
            forward.Select(r => r.Id).ToArray(),
            reverse.Select(r => r.Id).ToArray());

        AssertRoomIds(reverse, 2, 3, 4);
        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_LeafConnection_ReturnsOnlyLeafRoom()
    {
        var rooms = CreateChain();

        var hall = rooms.Single(r => r.Id == 3);
        var vault = rooms.Single(r => r.Id == 4);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, from: hall, to: vault);

        AssertRoomIds(result, 4);
        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_ConnectionWithAlternativePath_ReturnsEmptyCollection()
    {
        var rooms = CreateClosedSquare();

        var entrance = rooms.Single(r => r.Id == 1);
        var north = rooms.Single(r => r.Id == 2);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, from: entrance, to: north);

        Assert.AreEqual(0, result.Count);
        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_ConnectionInUnreachableComponent_ReturnsEmptyCollection()
    {
        var rooms = CreateChain();

        var orphan = NewRoom(5, "Orphan");
        var orphanNeighbor = NewRoom(6, "Orphan Neighbor");

        Connect(orphan, orphanNeighbor, "East");

        rooms.AddRange([orphan, orphanNeighbor]);

        var before = Snapshot(rooms);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, from: orphan, to: orphanNeighbor);

        Assert.AreEqual(0, result.Count);
        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void DisconnectedByRemoval_NonexistentConnection_ReturnsEmptyCollection()
    {
        var rooms = CreateChain();

        var entrance = rooms.Single(r => r.Id == 1);
        var vault = rooms.Single(r => r.Id == 4);

        var result = RoomAdministrationRules.DisconnectedByRemoval(
            rooms, from: entrance, to: vault);

        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void DisconnectedByRemoval_MissingEntrance_Throws()
    {
        var hall = NewRoom(2, "Hall");

        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.DisconnectedByRemoval(
                [hall], removedRoom: hall));
    }

    #endregion

    #region Reciprocal Graph Validation

    [TestMethod]
    public void ValidateReciprocalGraph_EmptyCollection_IsAccepted()
    {
        RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, []);
    }

    [TestMethod]
    public void ValidateReciprocalGraph_StandaloneRoom_IsAccepted()
    {
        var room = NewRoom(2, "Hall");

        RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, [room]);
    }

    [TestMethod]
    public void ValidateReciprocalGraph_ValidConnectedMap_IsAccepted()
    {
        var rooms = CreateChain();
        var before = Snapshot(rooms);

        RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, rooms);

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void ValidateReciprocalGraph_ValidCycle_IsAccepted()
    {
        var rooms = CreateClosedSquare();
        var before = Snapshot(rooms);

        RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, rooms);

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void ValidateReciprocalGraph_MultipleValidDisconnectedComponents_AreAccepted()
    {
        var rooms = CreateChain();

        var orphan = NewRoom(5, "Orphan");
        var orphanNeighbor = NewRoom(6, "Orphan Neighbor");
        var standalone = NewRoom(7, "Standalone");

        Connect(orphan, orphanNeighbor, "East");

        rooms.AddRange([orphan, orphanNeighbor, standalone]);

        var before = Snapshot(rooms);

        RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, rooms);

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void ValidateReciprocalGraph_OneWayConnection_Throws()
    {
        var entrance = NewRoom(1, "Entrance");
        var hall = NewRoom(2, "Hall");

        entrance.North = hall;
        entrance.NorthId = hall.Id;

        var rooms = new List<Room> { entrance, hall };

        var before = Snapshot(rooms);

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, rooms));

        StringAssert.Contains(exception.Message, "non-reciprocal");

        AssertUnchanged(before, rooms);
    }

    [TestMethod]
    public void ValidateReciprocalGraph_MalformedDisconnectedComponent_Throws()
    {
        var rooms = CreateChain();

        var orphan = NewRoom(5, "Orphan");
        var orphanNeighbor = NewRoom(6, "Orphan Neighbor");

        orphan.East = orphanNeighbor;
        orphan.EastId = orphanNeighbor.Id;

        rooms.AddRange([orphan, orphanNeighbor]);

        Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, rooms));
    }

    [TestMethod]
    public void ValidateReciprocalGraph_ConnectionToRoomOutsideCollection_Throws()
    {
        var entrance = NewRoom(1, "Entrance");
        var externalRoom = NewRoom(2, "External Room");

        Connect(entrance, externalRoom, "North");

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateReciprocalGraph(
                _mapHelper, [entrance]));

        Assert.AreEqual(
            "A room connection points outside the stored map.",
            exception.Message);
    }

    [TestMethod]
    public void ValidateReciprocalGraph_OverlappingRoomCoordinates_Throws()
    {
        var entrance = NewRoom(1, "Entrance");
        var north = NewRoom(2, "North");
        var east = NewRoom(3, "East");
        var firstCorner = NewRoom(4, "First Corner");
        var secondCorner = NewRoom(5, "Second Corner");

        Connect(entrance, north, "North");
        Connect(entrance, east, "East");

        // Both corner rooms occupy the same physical grid coordinate.
        Connect(north, firstCorner, "East");
        Connect(east, secondCorner, "North");

        var rooms = new List<Room>
        {
            entrance, north, east, firstCorner, secondCorner
        };

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, rooms));

        StringAssert.Contains(exception.Message, "same grid coordinates");
    }

    [TestMethod]
    public void ValidateReciprocalGraph_ConflictingCoordinatesInCycle_Throws()
    {
        var entrance = NewRoom(1, "Entrance");
        var first = NewRoom(2, "First");
        var second = NewRoom(3, "Second");
        var third = NewRoom(4, "Third");

        // Every connection is reciprocal, but the cycle cannot be
        // represented consistently on the two-dimensional grid.
        Connect(entrance, first, "North");
        Connect(first, second, "East");
        Connect(second, third, "East");
        Connect(third, entrance, "North");

        var rooms = new List<Room> { entrance, first, second, third };

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, rooms));

        StringAssert.Contains(exception.Message, "conflicting grid coordinates");
    }

    #endregion

    #region RoomMapState Tests

    [TestMethod]
    public void Capture_EmptyCollection_ReturnsEmptySnapshot()
    {
        var result = RoomMapState.Capture([]);

        Assert.AreEqual(0, result.Length);
    }

    [TestMethod]
    public void Capture_UnsortedRooms_ReturnsSnapshotOrderedById()
    {
        var entrance = NewRoom(1, "Entrance");
        var hall = NewRoom(2, "Hall");
        var vault = NewRoom(3, "Vault");

        var result = RoomMapState.Capture([vault, entrance, hall]);

        CollectionAssert.AreEqual(
            new[] { 1, 2, 3 },
            result.Select(r => r.Id).ToArray());
    }

    [TestMethod]
    public void Capture_PreservesRoomPropertiesAndAllConnectionIds()
    {
        var center = NewRoom(5, "Center", isCore: true);
        var north = NewRoom(2, "North");
        var south = NewRoom(3, "South");
        var east = NewRoom(4, "East");
        var west = NewRoom(6, "West");

        Connect(center, north, "North");
        Connect(center, south, "South");
        Connect(center, east, "East");
        Connect(center, west, "West");

        var result = RoomMapState.Capture(
            [center, north, south, east, west]);

        var state = result.Single(r => r.Id == center.Id);

        Assert.AreEqual(center.Id, state.Id);
        Assert.AreEqual(center.Name, state.Name);
        Assert.AreEqual(center.Description, state.Description);
        Assert.IsTrue(state.IsCore);

        Assert.AreEqual((int?)north.Id, state.NorthId);
        Assert.AreEqual((int?)south.Id, state.SouthId);
        Assert.AreEqual((int?)east.Id, state.EastId);
        Assert.AreEqual((int?)west.Id, state.WestId);
    }

    [TestMethod]
    public void Capture_RoomWithoutConnections_PreservesNullConnectionIds()
    {
        var room = NewRoom(2, "Hall");

        var result = RoomMapState.Capture([room]).Single();

        Assert.IsNull(result.NorthId);
        Assert.IsNull(result.SouthId);
        Assert.IsNull(result.EastId);
        Assert.IsNull(result.WestId);
    }

    [TestMethod]
    public void Capture_UsesPersistedForeignKeyValuesWithoutNavigationProperties()
    {
        var room = NewRoom(2, "Hall");

        room.NorthId = 3;
        room.SouthId = 4;
        room.EastId = 5;
        room.WestId = 6;

        Assert.IsNull(room.North);
        Assert.IsNull(room.South);
        Assert.IsNull(room.East);
        Assert.IsNull(room.West);

        var snapshot = RoomMapState.Capture([room]).Single();

        Assert.AreEqual((int?)3, snapshot.NorthId);
        Assert.AreEqual((int?)4, snapshot.SouthId);
        Assert.AreEqual((int?)5, snapshot.EastId);
        Assert.AreEqual((int?)6, snapshot.WestId);
    }

    [TestMethod]
    public void Capture_SubsequentEntityMutation_DoesNotChangeOriginalSnapshot()
    {
        var entrance = NewRoom(1, "Entrance", isCore: true);
        var hall = NewRoom(2, "Hall");

        Connect(entrance, hall, "North");

        var rooms = new List<Room> { entrance, hall };

        var original = RoomMapState.Capture(rooms);

        hall.Name = "Changed Hall";
        hall.Description = "Changed description.";
        hall.IsCore = true;

        entrance.North = null;
        entrance.NorthId = null;

        hall.South = null;
        hall.SouthId = null;

        var originalEntrance = original.Single(r => r.Id == 1);
        var originalHall = original.Single(r => r.Id == 2);

        Assert.AreEqual("Hall", originalHall.Name);
        Assert.AreEqual(OriginalDescription, originalHall.Description);
        Assert.IsFalse(originalHall.IsCore);

        Assert.AreEqual((int?)2, originalEntrance.NorthId);
        Assert.AreEqual((int?)1, originalHall.SouthId);
    }

    [TestMethod]
    public void Capture_EquivalentDetachedGraphs_ProduceEqualSnapshots()
    {
        var first = CreateChain();
        var second = CreateChain();

        Assert.AreNotSame(first[0], second[0]);

        CollectionAssert.AreEqual(
            RoomMapState.Capture(first),
            RoomMapState.Capture(second));
    }

    [TestMethod]
    public void Capture_DifferentCollectionOrder_DoesNotChangeSnapshotEquality()
    {
        var rooms = CreateChain();

        var before = RoomMapState.Capture(rooms);

        rooms.Reverse();

        var after = RoomMapState.Capture(rooms);

        CollectionAssert.AreEqual(before, after);
    }

    [TestMethod]
    [DataRow("name")]
    [DataRow("description")]
    [DataRow("core")]
    [DataRow("north")]
    [DataRow("south")]
    [DataRow("east")]
    [DataRow("west")]
    public void Capture_ChangedRoomProperty_ProducesDifferentSnapshot(string property)
    {
        var rooms = CreateChain();
        var room = rooms.Single(r => r.Id == 2);

        var before = RoomMapState.Capture(rooms);

        switch (property)
        {
            case "name":
                room.Name = "Changed Name";
                break;

            case "description":
                room.Description = "Changed description.";
                break;

            case "core":
                room.IsCore = !room.IsCore;
                break;

            case "north":
                room.NorthId = null;
                break;

            case "south":
                room.SouthId = null;
                break;

            case "east":
                room.EastId = 99;
                break;

            case "west":
                room.WestId = 99;
                break;
        }

        var after = RoomMapState.Capture(rooms);

        Assert.IsFalse(before.SequenceEqual(after));
    }

    [TestMethod]
    public void Capture_AddedRoom_ProducesDifferentSnapshot()
    {
        var rooms = CreateChain();

        var before = RoomMapState.Capture(rooms);

        rooms.Add(NewRoom(5, "New Room"));

        var after = RoomMapState.Capture(rooms);

        Assert.IsFalse(before.SequenceEqual(after));
        Assert.AreEqual(before.Length + 1, after.Length);
    }

    [TestMethod]
    public void Capture_RemovedRoom_ProducesDifferentSnapshot()
    {
        var rooms = CreateChain();

        var before = RoomMapState.Capture(rooms);

        rooms.Remove(rooms.Single(r => r.Id == 4));

        var after = RoomMapState.Capture(rooms);

        Assert.IsFalse(before.SequenceEqual(after));
        Assert.AreEqual(before.Length - 1, after.Length);
    }

    #endregion

    #region Helpers

    private const string OriginalDescription = "Original description.";

    private static Room NewRoom(int id, string name, bool isCore = false) =>
        new(name, OriginalDescription)
        {
            Id = id,
            IsCore = isCore
        };

    private void Connect(Room from, Room to, string direction)
    {
        _mapHelper.LinkRooms(from, to, direction);

        // These are detached entities, so EF Core relationship fixup
        // is not available. Populate the foreign keys explicitly.
        SynchronizeConnectionIds(from);
        SynchronizeConnectionIds(to);
    }

    private static void SynchronizeConnectionIds(Room room)
    {
        room.NorthId = room.North?.Id;
        room.SouthId = room.South?.Id;
        room.EastId = room.East?.Id;
        room.WestId = room.West?.Id;
    }

    private List<Room> CreateChain()
    {
        var entrance = NewRoom(1, "Entrance", isCore: true);
        var bridge = NewRoom(2, "Bridge");
        var hall = NewRoom(3, "Hall");
        var vault = NewRoom(4, "Vault");

        Connect(entrance, bridge, "North");
        Connect(bridge, hall, "North");
        Connect(hall, vault, "North");

        return [entrance, bridge, hall, vault];
    }

    private List<Room> CreateOpenSquare()
    {
        var entrance = NewRoom(1, "Entrance", isCore: true);
        var north = NewRoom(2, "North Room");
        var east = NewRoom(3, "East Room");
        var corner = NewRoom(4, "Corner");

        Connect(entrance, north, "North");
        Connect(entrance, east, "East");
        Connect(north, corner, "East");

        return [entrance, north, east, corner];
    }

    private List<Room> CreateClosedSquare()
    {
        var rooms = CreateOpenSquare();

        var east = rooms.Single(r => r.Id == 3);
        var corner = rooms.Single(r => r.Id == 4);

        Connect(east, corner, "North");

        return rooms;
    }

    private static RoomMapState[] Snapshot(IEnumerable<Room> rooms) =>
        RoomMapState.Capture(rooms);

    private static void AssertUnchanged(
        RoomMapState[] before, List<Room> rooms)
    {
        CollectionAssert.AreEqual(before, Snapshot(rooms),
            "The rule must not mutate persisted room properties or connection IDs.");

        var roomsById = rooms.ToDictionary(r => r.Id);

        foreach (var room in rooms)
        {
            var original = before.Single(r => r.Id == room.Id);

            Assert.AreEqual(original.NorthId, room.North?.Id);
            Assert.AreEqual(original.SouthId, room.South?.Id);
            Assert.AreEqual(original.EastId, room.East?.Id);
            Assert.AreEqual(original.WestId, room.West?.Id);

            if (original.NorthId.HasValue)
                Assert.AreSame(roomsById[original.NorthId.Value], room.North);

            if (original.SouthId.HasValue)
                Assert.AreSame(roomsById[original.SouthId.Value], room.South);

            if (original.EastId.HasValue)
                Assert.AreSame(roomsById[original.EastId.Value], room.East);

            if (original.WestId.HasValue)
                Assert.AreSame(roomsById[original.WestId.Value], room.West);
        }
    }

    private static void AssertDirections(
        Dictionary<Room, List<string>> placements,
        Room parent,
        params string[] expected)
    {
        Assert.IsTrue(placements.ContainsKey(parent),
            $"Expected [{parent.Name}] to be an eligible parent.");

        CollectionAssert.AreEquivalent(
            expected,
            placements[parent].ToArray());
    }

    private static void AssertRoomIds(
        IEnumerable<Room> rooms, params int[] expectedIds)
    {
        CollectionAssert.AreEquivalent(
            expectedIds,
            rooms.Select(r => r.Id).ToArray());
    }

    #endregion
}