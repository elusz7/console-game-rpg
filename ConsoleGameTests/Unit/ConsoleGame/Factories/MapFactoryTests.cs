using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories;

[TestClass]
public class MapFactoryTests
{
    private Mock<IRoomDao> _roomDaoMock = null!;
    private MapFactory _mapFactory = null!;
    private Mock<IRandomProvider> _randomProvider = null!;
    private Mock<ILogger<MapFactory>> _loggerMock = null!;

    [TestInitialize]
    public void Setup()
    {
        _roomDaoMock = new Mock<IRoomDao>();
        _randomProvider = new Mock<IRandomProvider>();
        _loggerMock = new Mock<ILogger<MapFactory>>();
        _mapFactory = new MapFactory(
            _roomDaoMock.Object,
            new MapHelper(_randomProvider.Object), _loggerMock.Object);
    }

    [TestMethod]
    public void GenerateMap_ZeroLevel_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _mapFactory.GenerateMap(0, true, false));
    }

    [TestMethod]
    public void GenerateMap_NegativeLevel_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _mapFactory.GenerateMap(-5, true, false));
    }

    [TestMethod]
    public void GenerateMap_NoEntranceFound_ThrowsInvalidOperationException()
    {
        // Arrange
        var throne = new Room { Name = "Throne" };
        var chamber = new Room { Name = "Chamber" };
        var rooms = new List<Room> { throne, chamber };

        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act/Assert
        Assert.ThrowsException<InvalidOperationException>(() => _mapFactory.GenerateMap(5, true, true));
    }

    [TestMethod]
    public void GenerateMap_CampaignMode_UsesCreateCampaignMap()
    {
        // Arrange
        var entrance = new Room { Name = "Entrance" };
        var chamber = new Room { Name = "Chamber" };
        var rooms = new List<Room> { entrance, chamber };

        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        var result = _mapFactory.GenerateMap(level: 1, campaign: true, randomMap: false);

        // Assert
        _roomDaoMock.Verify(d => d.GetAllRooms(), Times.Once);

        Assert.AreEqual(2, result.Count);
    }

    [TestMethod]
    public void GenerateMap_StandardMode_RemovesUnconnectedRooms()
    {
        // Arrange
        var entrance = new Room { Name = "Entrance" };
        var hall = new Room { Name = "Hall" };
        var rooms = new List<Room> { entrance, hall };

        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        var result = _mapFactory.GenerateMap(level: 1, campaign: false, randomMap: false);

        // Assert
        _roomDaoMock.Verify(d => d.GetAllRooms(), Times.Once);

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("Entrance", result[0].Name);
    }

    [TestMethod]
    public void GenerateMap_MissingEntrance_Throws()
    {
        // Arrange
        var rooms = new List<Room> { new Room { Name = "SomethingElse" } };
        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        Assert.ThrowsException<InvalidOperationException>(() =>
            _mapFactory.GenerateMap(level: 1, campaign: false, randomMap: false));
    }


    [TestMethod]
    public void GenerateMap_RandomMapMode_GeneratesMap()
    {
        // Arrange
        var entrance = new Room { Name = "Entrance", Id = 1 };
        var hall = new Room { Name = "Hall", Id = 2 };

        entrance.East = hall;
        hall.West = entrance;

        var rooms = new List<Room> { entrance, hall };
        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        var result = _mapFactory.GenerateMap(
            level: 1,
            campaign: false,
            randomMap: true);

        // Assert
        Assert.AreEqual(2, result.Count);
        Assert.IsTrue(result.Any(r => r.Name == "Entrance"));
        Assert.IsTrue(result.Any(r => r.Name == "Hall"));
    }

    [TestMethod]
    public void GenerateMap_CampaignMode_ClonesRooms()
    {
        // Arrange
        var entrance = new Room { Name = "Entrance", Id = 1 };
        var hall = new Room { Name = "Hall", Id = 2 };

        entrance.East = hall;
        hall.West = entrance;

        var rooms = new List<Room> { entrance, hall };
        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        var result = _mapFactory.GenerateMap(
            level: 1,
            campaign: true,
            randomMap: false);

        // Assert
        Assert.AreEqual(2, result.Count);
        Assert.IsFalse(result.Contains(entrance));
        Assert.IsFalse(result.Contains(hall));
    }

    [TestMethod]
    public void GenerateMap_RandomMapMode_ClonesRooms()
    {
        // Arrange
        var entrance = new Room { Name = "Entrance", Id = 1 };
        var hall = new Room { Name = "Hall", Id = 2 };

        entrance.East = hall;
        hall.West = entrance;

        var rooms = new List<Room> { entrance, hall };
        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        var result = _mapFactory.GenerateMap(
            level: 1,
            campaign: false,
            randomMap: true);

        // Assert
        Assert.AreEqual(2, result.Count);
        Assert.IsFalse(result.Contains(entrance));
        Assert.IsFalse(result.Contains(hall));
    }

    [TestMethod]
    public void GenerateMap_StandardMode_CreatesIndependentRoomInstances()
    {
        // Arrange
        var entrance = new Room
        {
            Name = "Entrance",
            Description = "The dungeon entrance.",
            Id = 1,
            IsCore = true
        };

        var hall = new Room
        {
            Name = "Hall",
            Description = "A long hallway.",
            Id = 2
        };

        entrance.East = hall;
        entrance.EastId = hall.Id;

        hall.West = entrance;
        hall.WestId = entrance.Id;

        var rooms = new List<Room> { entrance, hall };

        _roomDaoMock
            .Setup(d => d.GetAllRooms())
            .Returns(rooms);

        // Act
        var result = _mapFactory.GenerateMap(
            level: 1,
            campaign: false,
            randomMap: false);

        // Assert
        Assert.AreEqual(2, result.Count);

        var generatedEntrance = result.Single(r => r.Name == "Entrance");

        var generatedHall = result.Single(r => r.Name == "Hall");

        Assert.AreNotSame(entrance, generatedEntrance);
        Assert.AreNotSame(hall, generatedHall);

        // Room metadata must be preserved.
        Assert.AreEqual(entrance.Id, generatedEntrance.Id);
        Assert.AreEqual(hall.Id, generatedHall.Id);

        Assert.AreEqual(
            entrance.Description,
            generatedEntrance.Description);

        Assert.AreEqual(
            hall.Description,
            generatedHall.Description);

        Assert.AreEqual(
            entrance.IsCore,
            generatedEntrance.IsCore);

        Assert.AreEqual(
            hall.IsCore,
            generatedHall.IsCore);

        // Monster collections must not be shared.
        Assert.AreNotSame(
            entrance.Monsters,
            generatedEntrance.Monsters);

        Assert.AreNotSame(
            hall.Monsters,
            generatedHall.Monsters);
    }

    [TestMethod]
    public void GenerateMap_StandardMode_PreservesConnectionsBetweenClonedRooms()
    {
        // Arrange
        var entrance = new Room("Entrance", "The entrance.")
        {
            Id = 1
        };

        var north = new Room("North Chamber", "North room.")
        {
            Id = 2
        };

        var east = new Room("East Chamber", "East room.")
        {
            Id = 3
        };

        var south = new Room("South Chamber", "South room.")
        {
            Id = 4
        };

        var west = new Room("West Chamber", "West room.")
        {
            Id = 5
        };

        entrance.North = north;
        entrance.NorthId = north.Id;

        north.South = entrance;
        north.SouthId = entrance.Id;

        entrance.East = east;
        entrance.EastId = east.Id;

        east.West = entrance;
        east.WestId = entrance.Id;

        entrance.South = south;
        entrance.SouthId = south.Id;

        south.North = entrance;
        south.NorthId = entrance.Id;

        entrance.West = west;
        entrance.WestId = west.Id;

        west.East = entrance;
        west.EastId = entrance.Id;

        var originalRooms = new List<Room>
        {
            entrance,
            north,
            east,
            south,
            west
        };

        _roomDaoMock
            .Setup(d => d.GetAllRooms())
            .Returns(originalRooms);

        // Act
        var result = _mapFactory.GenerateMap(
            level: 1,
            campaign: false,
            randomMap: false);

        // Assert
        Assert.AreEqual(5, result.Count);

        var clonedEntrance = result.Single(r => r.Id == 1);
        var clonedNorth = result.Single(r => r.Id == 2);
        var clonedEast = result.Single(r => r.Id == 3);
        var clonedSouth = result.Single(r => r.Id == 4);
        var clonedWest = result.Single(r => r.Id == 5);

        // All connections must point to the cloned room graph.
        Assert.AreSame(clonedNorth, clonedEntrance.North);
        Assert.AreSame(clonedEast, clonedEntrance.East);
        Assert.AreSame(clonedSouth, clonedEntrance.South);
        Assert.AreSame(clonedWest, clonedEntrance.West);

        // Reverse connections must also be preserved.
        Assert.AreSame(clonedEntrance, clonedNorth.South);
        Assert.AreSame(clonedEntrance, clonedEast.West);
        Assert.AreSame(clonedEntrance, clonedSouth.North);
        Assert.AreSame(clonedEntrance, clonedWest.East);

        // Connection IDs must remain consistent.
        Assert.AreEqual(clonedNorth.Id, clonedEntrance.NorthId);
        Assert.AreEqual(clonedEast.Id, clonedEntrance.EastId);
        Assert.AreEqual(clonedSouth.Id, clonedEntrance.SouthId);
        Assert.AreEqual(clonedWest.Id, clonedEntrance.WestId);

        // No generated room or connection may reference
        // an original database room.
        foreach (var room in result)
        {
            Assert.IsFalse(originalRooms.Any(original => ReferenceEquals(original, room)));

            foreach (var connectedRoom in room.GetConnections().Values)
            {
                Assert.IsFalse(originalRooms.Any(original => ReferenceEquals(original, connectedRoom)));

                Assert.IsTrue(result.Any(generated => ReferenceEquals(generated, connectedRoom)));
            }
        }
    }

    [TestMethod]
    public void GenerateMap_StandardMode_ConsecutiveMapsDoNotShareRuntimeState()
    {
        // Arrange
        var entrance = new Room("Entrance", "The entrance.")
        {
            Id = 1
        };

        var hall = new Room("Hall", "A connected hallway.")
        {
            Id = 2
        };

        entrance.East = hall;
        entrance.EastId = hall.Id;

        hall.West = entrance;
        hall.WestId = entrance.Id;

        var originalRooms = new List<Room>
        {
            entrance,
            hall
        };

        // Simulate EF Core returning the same tracked
        // room instances on successive DAO calls.
        _roomDaoMock
            .Setup(d => d.GetAllRooms())
            .Returns(originalRooms);

        var firstMap = _mapFactory.GenerateMap(
            level: 1,
            campaign: false,
            randomMap: false);

        var firstEntrance = firstMap.Single(r => r.Id == 1);
        var firstHall = firstMap.Single(r => r.Id == 2);

        var defeatedMonster = new Monster
        {
            Name = "Defeated Goblin",
            CurrentHealth = 0,
            MaxHealth = 10,
            Room = firstHall
        };

        firstHall.Monsters.Add(defeatedMonster);

        // Act
        var secondMap = _mapFactory.GenerateMap(
            level: 2,
            campaign: false,
            randomMap: false);

        var secondEntrance = secondMap.Single(r => r.Id == 1);
        var secondHall = secondMap.Single(r => r.Id == 2);

        // Assert
        Assert.AreNotSame(firstMap, secondMap);

        Assert.AreNotSame(firstEntrance, secondEntrance);
        Assert.AreNotSame(firstHall, secondHall);

        Assert.AreNotSame(
            firstHall.Monsters,
            secondHall.Monsters);

        // The defeated monster remains on its original floor.
        Assert.AreEqual(1, firstHall.Monsters.Count);

        Assert.AreSame(
            defeatedMonster,
            firstHall.Monsters.Single());

        Assert.AreSame(firstHall, defeatedMonster.Room);

        // The newly generated map starts without runtime monsters.
        Assert.AreEqual(0, secondHall.Monsters.Count);
        Assert.AreEqual(0, secondEntrance.Monsters.Count);

        // Each map maintains its own directional connections.
        Assert.AreSame(firstHall, firstEntrance.East);
        Assert.AreSame(firstEntrance, firstHall.West);

        Assert.AreSame(secondHall, secondEntrance.East);
        Assert.AreSame(secondEntrance, secondHall.West);

        // The original database room templates remain untouched.
        Assert.AreEqual(0, entrance.Monsters.Count);
        Assert.AreEqual(0, hall.Monsters.Count);

        Assert.AreSame(hall, entrance.East);
        Assert.AreSame(entrance, hall.West);

        _roomDaoMock.Verify(
            d => d.GetAllRooms(),
            Times.Exactly(2));
    }

    [TestMethod]
    public void GenerateMap_StandardMode_DoesNotCopyExistingRoomMonsters()
    {
        // Arrange
        var entrance = new Room("Entrance", "The entrance.")
        {
            Id = 1
        };

        var hall = new Room("Hall", "A connected hallway.")
        {
            Id = 2
        };

        entrance.East = hall;
        entrance.EastId = hall.Id;

        hall.West = entrance;
        hall.WestId = entrance.Id;

        var existingMonster = new Monster
        {
            Name = "Existing Goblin",
            CurrentHealth = 10,
            MaxHealth = 10,
            Room = hall
        };

        hall.Monsters.Add(existingMonster);

        _roomDaoMock
            .Setup(d => d.GetAllRooms())
            .Returns([
                entrance,
                hall
            ]);

        // Act
        var result = _mapFactory.GenerateMap(
            level: 1,
            campaign: false,
            randomMap: false);

        // Assert
        Assert.AreEqual(2, result.Count);

        foreach (var room in result)
        {
            Assert.AreEqual(
                0,
                room.Monsters.Count,
                $"Room '{room.Name}' contains existing monster state.");
        }

        // Generating the runtime map must not modify
        // the original room collection.
        Assert.AreEqual(1, hall.Monsters.Count);

        Assert.AreSame(
            existingMonster,
            hall.Monsters.Single());

        Assert.AreSame(hall, existingMonster.Room);

        Assert.AreEqual(10, existingMonster.CurrentHealth);
    }

    [TestMethod]
    public void GenerateMap_CampaignMode_LimitsRoomCountBasedOnLevel()
    {
        // Arrange
        var entrance = new Room { Name = "Entrance", Id = 1 };
        var roomA = new Room { Name = "Room A", Id = 2 };
        var roomB = new Room { Name = "Room B", Id = 3 };
        var roomC = new Room { Name = "Room C", Id = 4 };
        var roomD = new Room { Name = "Room D", Id = 5 };

        var rooms = new List<Room>
        {
            entrance,
            roomA,
            roomB,
            roomC,
            roomD
        };

        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        var result = _mapFactory.GenerateMap(
            level: 1,
            campaign: true,
            randomMap: false);

        // Assert
        Assert.AreEqual(5, result.Count);
        Assert.IsTrue(result.Any(r => r.Name == "Entrance"));
    }
    
    [TestMethod]
    public void GenerateMap_ProceduralMap_LogsGenerationParameters()
    {
        // Arrange
        var entrance = new Room { Name = "Entrance", Id = 1 };
        var hall = new Room { Name = "Hall", Id = 2 };
        var rooms = new List<Room> { entrance, hall };

        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        _mapFactory.GenerateMap(2, true, false);

        // Assert
        _loggerMock.Verify(logger => logger.Log(
                LogLevel.Debug,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) =>
                    state.ToString()!.Contains("Generating map for floor 2") &&
                    state.ToString()!.Contains("Campaign: True") &&
                    state.ToString()!.Contains("Random map: False") &&
                    state.ToString()!.Contains("Procedural: True")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
    
    [TestMethod]
    public void GenerateMap_ProceduralMap_LogsRoomLimit()
    {
        // Arrange
        var rooms = new List<Room>
        {
            new Room { Name = "Entrance", Id = 1 },
            new Room { Name = "Room A", Id = 2 },
            new Room { Name = "Room B", Id = 3 },
            new Room { Name = "Room C", Id = 4 },
            new Room { Name = "Room D", Id = 5 },
            new Room { Name = "Room E", Id = 6 }
        };

        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        _mapFactory.GenerateMap(1, true, false);

        // Assert
        _loggerMock.Verify(logger => logger.Log(
                LogLevel.Debug,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) =>
                    state.ToString()!.Contains("Generating procedural map for floor 1 with a room limit of 5.")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
    
    [TestMethod]
    public void GenerateMap_ConfiguredMap_LogsRemovedRoomCount()
    {
        // Arrange
        var entrance = new Room { Name = "Entrance", Id = 1 };
        var hall = new Room { Name = "Hall", Id = 2 };
        var chamber = new Room { Name = "Chamber", Id = 3 };
        var storage = new Room { Name = "Storage", Id = 4 };

        entrance.East = hall;
        hall.West = entrance;

        var rooms = new List<Room> { entrance, hall, chamber, storage };

        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        var result = _mapFactory.GenerateMap(2, false, false);

        // Assert
        Assert.AreEqual(2, result.Count);
        Assert.IsTrue(result.Any(r => r.Name == "Entrance"));
        Assert.IsTrue(result.Any(r => r.Name == "Hall"));

        _loggerMock.Verify(logger => logger.Log(
                LogLevel.Debug,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) =>
                    state.ToString()!.Contains("Removed 2 unconnected rooms from configured map for floor 2.")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
    
    [TestMethod]
    [DataRow(true, false, "procedural")]
    [DataRow(false, true, "procedural")]
    [DataRow(true, true, "procedural")]
    [DataRow(false, false, "configured")]
    public void GenerateMap_Success_LogsFinalRoomCount(bool campaign, bool randomMap, string expectedMapType)
    {
        // Arrange
        var entrance = new Room { Name = "Entrance", Id = 1 };
        var hall = new Room { Name = "Hall", Id = 2 };

        entrance.East = hall;
        hall.West = entrance;

        var rooms = new List<Room> { entrance, hall };

        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        var result = _mapFactory.GenerateMap(2, campaign, randomMap);

        // Assert
        Assert.AreEqual(2, result.Count);

        var expectedMessage = $"Completed {expectedMapType} map generation for floor 2 with 2 rooms.";

        _loggerMock.Verify(logger => logger.Log(
                LogLevel.Debug,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => state.ToString()!.Contains(expectedMessage)),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
    
    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void GenerateMap_NoEntrance_DoesNotLogCompletion(bool campaign, bool randomMap)
    {
        // Arrange
        var rooms = new List<Room>
        {
            new Room { Name = "Hall", Id = 1 },
            new Room { Name = "Chamber", Id = 2 }
        };

        _roomDaoMock.Setup(d => d.GetAllRooms()).Returns(rooms);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _mapFactory.GenerateMap(2, campaign, randomMap));

        // Assert
        Assert.AreEqual("Cannot generate a map without an entrance", exception.Message);

        _loggerMock.Verify(logger => logger.Log(
                LogLevel.Debug,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) => state.ToString()!.StartsWith("Completed")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);
    }
    
    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void GenerateMap_InvalidLevel_DoesNotLogGeneration(int level)
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentOutOfRangeException>(() => _mapFactory.GenerateMap(level, true, false));

        // Assert
        Assert.AreEqual("level", exception.ParamName);

        _roomDaoMock.Verify(d => d.GetAllRooms(), Times.Never);

        _loggerMock.Verify(logger => logger.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);
    }
}