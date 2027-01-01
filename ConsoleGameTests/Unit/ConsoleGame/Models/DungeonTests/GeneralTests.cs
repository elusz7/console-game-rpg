using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Models.DungeonTests;

[TestClass]
public class GeneralTests
{
    private readonly Mock<IRandomProvider> _random = new();
    private readonly Mock<IItemFactory> _items = new();

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new Dungeon(null!));

        Assert.AreEqual("randomProvider", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_DefaultConstructor_CreatesDungeon()
    {
        var dungeon = new Dungeon();

        Assert.IsNotNull(dungeon);
        Assert.IsNotNull(dungeon.Rooms);
        Assert.IsNotNull(dungeon.Monsters);
    }

    [TestMethod]
    public void Constructor_InitializesEmptyRooms()
    {
        var dungeon = new Dungeon(_random.Object);

        Assert.IsNotNull(dungeon.Rooms);
        Assert.AreEqual(0, dungeon.Rooms.Count);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Constructor_InitializesEmptyMonsters()
    {
        var dungeon = new Dungeon(_random.Object);

        Assert.IsNotNull(dungeon.Monsters);
        Assert.AreEqual(0, dungeon.Monsters.Count);

        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Constructor_MultipleInstances_HaveIndependentCollections()
    {
        var first = new Dungeon(_random.Object);
        var second = new Dungeon(_random.Object);

        Assert.AreNotSame(first.Rooms, second.Rooms);
        Assert.AreNotSame(first.Monsters, second.Monsters);

        first.Rooms.Add(new Room { Name = "Entrance" });

        Assert.AreEqual(1, first.Rooms.Count);
        Assert.AreEqual(0, second.Rooms.Count);
    }

    [TestMethod]
    public void Merchant_SetProperty_PreservesMerchantReference()
    {
        var merchant = new Merchant(_items.Object);

        var dungeon = new Dungeon(_random.Object)
        {
            Merchant = merchant
        };

        Assert.AreSame(merchant, dungeon.Merchant);

        _items.VerifyNoOtherCalls();
        _random.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void GetEntrance_ValidEntrance_ReturnsOriginalRoom()
    {
        var entrance = new Room { Name = "Entrance" };
        var combatRoom = new Room { Name = "Hall" };

        var dungeon = new Dungeon(_random.Object)
        {
            Rooms = [combatRoom, entrance]
        };

        Assert.AreSame(entrance, dungeon.GetEntrance());
    }

    [DataTestMethod]
    [DataRow("Entrance")]
    [DataRow("entrance")]
    [DataRow("ENTRANCE")]
    [DataRow("EnTrAnCe")]
    public void GetEntrance_DifferentCapitalization_ReturnsEntrance(string name)
    {
        var entrance = new Room { Name = name };

        var dungeon = new Dungeon(_random.Object)
        {
            Rooms = [entrance]
        };

        Assert.AreSame(entrance, dungeon.GetEntrance());
    }

    [TestMethod]
    public void GetEntrance_EmptyRooms_ThrowsInvalidOperationException()
    {
        var dungeon = new Dungeon(_random.Object);

        var exception = Assert.ThrowsException<InvalidOperationException>(dungeon.GetEntrance);

        Assert.AreEqual("Dungeon is missing an entrance.", exception.Message);
    }

    [TestMethod]
    public void GetEntrance_NoEntrance_ThrowsInvalidOperationException()
    {
        var dungeon = new Dungeon(_random.Object)
        {
            Rooms =
            [
                new Room { Name = "Hall" },
                new Room { Name = "Library" }
            ]
        };

        var exception = Assert.ThrowsException<InvalidOperationException>(dungeon.GetEntrance);

        Assert.AreEqual("Dungeon is missing an entrance.", exception.Message);
    }

    [TestMethod]
    public void GetEntrance_MultipleEntrances_ThrowsInvalidOperationException()
    {
        var dungeon = new Dungeon(_random.Object)
        {
            Rooms =
            [
                new Room { Name = "Entrance" },
                new Room { Name = "ENTRANCE" }
            ]
        };

        Assert.ThrowsException<InvalidOperationException>(dungeon.GetEntrance);
    }

    [TestMethod]
    public void GetEntrance_DoesNotModifyRoomCollection()
    {
        var entrance = new Room { Name = "Entrance" };
        var room = new Room { Name = "Hall" };

        var dungeon = new Dungeon(_random.Object)
        {
            Rooms = [room, entrance]
        };

        var originalRooms = dungeon.Rooms.ToList();

        dungeon.GetEntrance();

        CollectionAssert.AreEqual(originalRooms, dungeon.Rooms);

        _random.VerifyNoOtherCalls();
    }
    
    [TestMethod]
    public void GetEntrance_MultipleRoomsNamedEntrance_ThrowsInvalidOperationException()
    {
        // Arrange
        var dungeon = new Dungeon(Mock.Of<IRandomProvider>());

        var first = new Room("Entrance", "The first entrance.");
        var second = new Room("Entrance", "The second entrance.");

        dungeon.Rooms = [first, second];

        // Act and Assert
        Assert.ThrowsException<InvalidOperationException>(dungeon.GetEntrance);
    }
}