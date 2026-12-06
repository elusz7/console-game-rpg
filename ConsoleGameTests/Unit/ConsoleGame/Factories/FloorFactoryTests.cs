using ConsoleGame.Factories;
using ConsoleGame.Factories.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories;

[TestClass]
public class FloorFactoryTests
{
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private Mock<ILogger<FloorFactory>> _loggerMock = null!;
    private Mock<IMapFactory> _mockMapFactory;
    private Mock<IMonsterFactory> _mockMonsterFactory;
    private Mock<IItemFactory> _mockItemFactory;
    private FloorFactory _floorFactory;

    private List<Room> _rooms;
    private List<Monster> _monsters;
    private List<Item> _loot;

    [TestInitialize]
    public void Setup()
    {
        _mockMapFactory = new Mock<IMapFactory>();
        _mockMonsterFactory = new Mock<IMonsterFactory>();
        _mockItemFactory = new Mock<IItemFactory>();
        _loggerMock = new Mock<ILogger<FloorFactory>>();
        
        var elementIndex = 0;

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => elementIndex++ % max);

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _floorFactory = new FloorFactory(
            _mockMapFactory.Object,
            _mockMonsterFactory.Object,
            _mockItemFactory.Object,
            _randomProviderMock.Object,
            _loggerMock.Object
        );

        _rooms =
        [
            new Room { Id = 1, Name = "Entrance" },
            new Room { Id = 2, Name = "Test Room" }
        ];
        _monsters = [new Monster { Name = "Goblin", MaxHealth = 10 }];
        _loot = [new Weapon { Name = "Sword", Value = 10 }];

        _mockMapFactory
            .Setup(m => m.GenerateMap(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns(_rooms);

        _mockMonsterFactory
            .Setup(m => m.GenerateMonsters(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns(_monsters);

        _mockItemFactory
            .Setup(m => m.GenerateLoot(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>()))
            .Returns(_loot);
    }
    
    [TestMethod]
    public void CreateFloor_ZeroLevel_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _floorFactory.CreateFloor(0, true, false));
    }

    [TestMethod]
    public void CreateFloor_NegativeLevel_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _floorFactory.CreateFloor(-5, true, false));
    }
    
    [TestMethod]
    public void CreateFloor_Campaign_Level21_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _floorFactory.CreateFloor(21, true, false));
    }

    [TestMethod]
    public void CreateFloor_CreatesFloorWithExpectedValues()
    {
        // Act
        var floor = _floorFactory.CreateFloor(2, true, false);

        // Assert
        Assert.AreEqual(2, floor.Level);
        CollectionAssert.AreEqual(_rooms, floor.Rooms);
        CollectionAssert.AreEqual(_monsters, floor.Monsters);
        CollectionAssert.AreEqual(_loot, floor.Loot);
    }

    [TestMethod]
    public void CreateFloor_CallsAllFactoriesWithExpectedArguments()
    {
        // Act
        _floorFactory.CreateFloor(5, false, true);

        // Assert
        _mockMapFactory.Verify(m => m.GenerateMap(5, false, true), Times.Once);
        _mockMonsterFactory.Verify(m => m.GenerateMonsters(5, false, 2), Times.Once);
        _mockItemFactory.Verify(m => m.GenerateLoot(5, _monsters.Count, false), Times.Once);
    }
    
    [TestMethod]
    public void CreateFloor_UsesInjectedRandomProvider()
    {
        // Act
        _floorFactory.CreateFloor(2, true, false);

        // Assert
        _randomProviderMock.Verify(
            r => r.Next(It.IsAny<int>(), It.IsAny<int>()),
            Times.Once);
    }
    
    [TestMethod]
    public void CreateFloor_Success_LogsInformation()
    {
        // Act
        _floorFactory.CreateFloor(2, true, false);

        // Assert
        _loggerMock.Verify(
            logger => logger.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, type) =>
                    state.ToString()!.Contains("Created floor 2")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
    
    [TestMethod]
    public void CreateFloor_Success_LogsGenerationDiagnostics()
    {
        // Act
        _floorFactory.CreateFloor(2, true, false);

        // Assert
        _loggerMock.Verify(
            logger => logger.Log(
                LogLevel.Debug,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Exactly(4));
    }
    
    [TestMethod]
    public void CreateFloor_MapGenerationFails_DoesNotLogSuccess()
    {
        // Arrange
        var exception = new InvalidOperationException(
            "Map generation failed.");

        _mockMapFactory
            .Setup(m => m.GenerateMap(2, true, false))
            .Throws(exception);

        // Act
        var actualException =
            Assert.ThrowsException<InvalidOperationException>(
                () => _floorFactory.CreateFloor(2, true, false));

        // Assert
        Assert.AreSame(exception, actualException);

        _loggerMock.Verify(
            logger => logger.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);
    }
}