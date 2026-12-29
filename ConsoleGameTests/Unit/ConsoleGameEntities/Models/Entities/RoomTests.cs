using ConsoleGameEntities.Models.Entities;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Entities;

[TestClass]
public class RoomTests
{
    [TestMethod]
    public void Clone_ReturnsCopyWithSameProperties()
    {
        var original = new Room("Hall", "A long, dark hallway") { Id = 1 };
        var clone = original.Clone();

        Assert.AreEqual(original.Id, clone.Id);
        Assert.AreEqual(original.Name, clone.Name);
        Assert.AreEqual(original.Description, clone.Description);
        Assert.AreNotSame(original, clone);
    }

    [TestMethod]
    public void GetConnections_ReturnsOnlyNonNullConnections()
    {
        var northRoom = new Room("North Room", "North description");
        var room = new Room("Center", "Center room") { North = northRoom };

        var connections = room.GetConnections();

        Assert.AreEqual(1, connections.Count);
        Assert.IsTrue(connections.ContainsKey("North"));
        Assert.AreSame(northRoom, connections["North"]);
    }

    [TestMethod]
    public void Clone_CopiesCoreStatusWithoutConnections()
    {
        var northRoom = new Room("North", "Northern room");

        var original = new Room("Hall", "Hallway")
        {
            Id = 1,
            IsCore = true,
            NorthId = 2,
            North = northRoom
        };

        var clone = original.Clone();

        Assert.AreNotSame(original, clone);
        Assert.IsTrue(clone.IsCore);
        Assert.IsNull(clone.NorthId);
        Assert.IsNull(clone.North);
        Assert.AreEqual(0, clone.Monsters.Count);
    }

    [TestMethod]
    public void GetConnections_AllDirections_ReturnsFourConnections()
    {
        var room = new Room("Center", "Center room")
        {
            North = new Room("North", ""),
            South = new Room("South", ""),
            East = new Room("East", ""),
            West = new Room("West", "")
        };

        var connections = room.GetConnections();

        Assert.AreEqual(4, connections.Count);
        Assert.AreSame(room.North, connections["North"]);
        Assert.AreSame(room.South, connections["South"]);
        Assert.AreSame(room.East, connections["East"]);
        Assert.AreSame(room.West, connections["West"]);
    }

    [TestMethod]
    public void GetConnections_NoConnections_ReturnsEmptyDictionary()
    {
        var room = new Room("Isolated", "No exits");

        var connections = room.GetConnections();

        Assert.IsNotNull(connections);
        Assert.AreEqual(0, connections.Count);
    }

    #region Room Visitation

    [TestMethod]
    public void Constructor_NewRoom_IsNotVisited()
    {
        var room = new Room();

        Assert.IsFalse(room.Visited());
    }

    [TestMethod]
    public void Constructor_ParameterizedRoom_IsNotVisited()
    {
        var room = new Room("Hall", "A long hallway.");

        Assert.IsFalse(room.Visited());
    }

    [TestMethod]
    public void Visit_UnvisitedRoom_MarksRoomAsVisited()
    {
        var room = new Room("Hall", "A long hallway.");

        Assert.IsFalse(room.Visited());

        room.Visit();

        Assert.IsTrue(room.Visited());
    }

    [TestMethod]
    public void Visit_AlreadyVisitedRoom_RemainsVisited()
    {
        var room = new Room("Hall", "A long hallway.");

        room.Visit();
        room.Visit();
        room.Visit();

        Assert.IsTrue(room.Visited());
    }

    [TestMethod]
    public void Visit_ConnectedRoom_DoesNotMarkAdjacentRoomsVisited()
    {
        var room = new Room("Center", "Center room")
        {
            North = new Room("North", "Northern room"),
            South = new Room("South", "Southern room"),
            East = new Room("East", "Eastern room"),
            West = new Room("West", "Western room")
        };

        room.Visit();

        Assert.IsTrue(room.Visited());
        Assert.IsFalse(room.North.Visited());
        Assert.IsFalse(room.South.Visited());
        Assert.IsFalse(room.East.Visited());
        Assert.IsFalse(room.West.Visited());
    }

    [TestMethod]
    public void Visit_RoomsWithSameIdAndName_MaintainIndependentVisitationState()
    {
        var first = new Room("Hall", "Hallway") { Id = 1 };
        var second = new Room("Hall", "Hallway") { Id = 1 };

        first.Visit();

        Assert.IsTrue(first.Visited());
        Assert.IsFalse(second.Visited());
    }

    [TestMethod]
    public void Visit_DoesNotModifyRoomPropertiesOrConnections()
    {
        var north = new Room("North", "Northern room") { Id = 2 };

        var room = new Room("Hall", "Hallway")
        {
            Id = 1,
            IsCore = true,
            NorthId = north.Id,
            North = north
        };

        var monsters = room.Monsters;

        room.Visit();

        Assert.IsTrue(room.Visited());
        Assert.AreEqual(1, room.Id);
        Assert.AreEqual("Hall", room.Name);
        Assert.AreEqual("Hallway", room.Description);
        Assert.IsTrue(room.IsCore);
        Assert.AreEqual(2, room.NorthId);
        Assert.AreSame(north, room.North);
        Assert.AreSame(monsters, room.Monsters);
    }

    [TestMethod]
    public void GetConnections_DoesNotModifyVisitationState()
    {
        var room = new Room("Center", "Center room")
        {
            North = new Room("North", "Northern room"),
            South = new Room("South", "Southern room")
        };

        room.Visit();
        room.North.Visit();

        var connections = room.GetConnections();

        Assert.AreEqual(2, connections.Count);
        Assert.IsTrue(room.Visited());
        Assert.IsTrue(room.North.Visited());
        Assert.IsFalse(room.South.Visited());
    }

    #endregion

    #region Clone Visitation Isolation

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Clone_AlwaysCreatesUnvisitedRoom(bool originalVisited)
    {
        var original = new Room("Hall", "Hallway") { Id = 1 };

        if (originalVisited)
            original.Visit();

        var clone = original.Clone();

        Assert.AreNotSame(original, clone);
        Assert.AreEqual(original.Id, clone.Id);
        Assert.AreEqual(originalVisited, original.Visited());
        Assert.IsFalse(clone.Visited());
    }

    [TestMethod]
    public void Clone_VisitingClone_DoesNotDiscoverOriginalRoom()
    {
        var original = new Room("Hall", "Hallway");
        var clone = original.Clone();

        clone.Visit();

        Assert.IsTrue(clone.Visited());
        Assert.IsFalse(original.Visited());
    }

    [TestMethod]
    public void Clone_VisitingOriginal_DoesNotDiscoverExistingClone()
    {
        var original = new Room("Hall", "Hallway");
        var clone = original.Clone();

        original.Visit();

        Assert.IsTrue(original.Visited());
        Assert.IsFalse(clone.Visited());
    }

    [TestMethod]
    public void Clone_MultipleRuntimeCopies_MaintainIndependentVisitationState()
    {
        var definition = new Room("Hall", "Hallway")
        {
            Id = 1,
            IsCore = true
        };

        var first = definition.Clone();
        var second = definition.Clone();

        first.Visit();

        Assert.IsTrue(first.Visited());
        Assert.IsFalse(second.Visited());
        Assert.IsFalse(definition.Visited());

        Assert.IsTrue(first.IsCore);
        Assert.IsTrue(second.IsCore);

        Assert.AreEqual(definition.Id, first.Id);
        Assert.AreEqual(definition.Id, second.Id);

        Assert.AreNotSame(first, second);
    }

    [TestMethod]
    public void Clone_PreviouslyVisitedRuntimeRoom_CreatesFreshUnvisitedCopy()
    {
        var definition = new Room("Hall", "Hallway");

        var firstSessionRoom = definition.Clone();
        firstSessionRoom.Visit();

        var secondSessionRoom = firstSessionRoom.Clone();

        Assert.IsFalse(definition.Visited());
        Assert.IsTrue(firstSessionRoom.Visited());
        Assert.IsFalse(secondSessionRoom.Visited());
    }

    #endregion
}