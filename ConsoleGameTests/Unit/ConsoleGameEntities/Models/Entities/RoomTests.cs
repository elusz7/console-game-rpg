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
    
}