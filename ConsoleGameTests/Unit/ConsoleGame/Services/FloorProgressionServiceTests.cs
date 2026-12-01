using ConsoleGame.Factories;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class FloorProgressionServiceTests
{
    // Mock the floor factory so tests don't depend on actual map generation.
    private readonly Mock<IFloorFactory> _floorFactoryMock = new();
    
    private Mock<IItemFactory> _itemFactory = new();
    private Mock<ILootService> _lootService = new();
    private Mock<IRandomProvider> _randomProvider = new();

    // The service being tested.
    private readonly FloorProgressionService _service;

    public FloorProgressionServiceTests()
    {
        // Inject the mocked factory into the service.
        _service = new FloorProgressionService(_floorFactoryMock.Object, _lootService.Object);
    }

    // Creates a player with the dependencies required by Player.LevelUp().
    private static Player CreatePlayer()
    {
        var player = new Player
        {
            Name = "Test Player",
            Archetype = new Archetype
            {
                Name = "Warrior",
                HealthBase = 10,
                ArchetypeType = ModelEnums.ArchetypeType.Martial
            }
        };

        // Initialize health, inventory, and starting level.
        player.Initialize();

        return player;
    }

    // Creates a floor containing the entrance room required by GetEntrance().
    private Floor CreateFloor()
    {
        return new Floor(_itemFactory.Object, _randomProvider.Object)
        {
            Rooms =
            [
                new Room("Entrance", "The entrance to the floor.")
            ]
        };
    }

    [TestMethod]
    public void AdvanceToNextFloor_IncreasesPlayerLevel()
    {
        // Arrange
        var player = CreatePlayer();
        var initialLevel = player.Level;

        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor();

        var session = new GameSession(player, currentFloor, false);

        // Return the prepared floor when the service requests the next floor.
        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                initialLevel + 1,
                false,
                false))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.AreEqual(initialLevel + 1, player.Level);

        // Verify the next floor was generated using the updated player level.
        _floorFactoryMock.Verify(factory => factory.CreateFloor(
                initialLevel + 1,
                false,
                false),
            Times.Once);
    }

    [TestMethod]
    public void AdvanceToNextFloor_MovesPlayerToNewFloorEntrance()
    {
        // Arrange
        var player = CreatePlayer();

        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor();

        var session = new GameSession(player, currentFloor, false);

        // Return the prepared floor when the service requests the next floor.
        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                player.Level + 1,
                false,
                false))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        Assert.AreSame(nextFloor, session.CurrentFloor);
    }

    [TestMethod]
    public void AdvanceToNextFloor_DelegatesMonsterLootToLootService()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor();

        var monster = new Monster
        {
            Name = "Goblin",
            Treasure = new Weapon
            {
                Name = "Test Sword",
                Weight = 5,
                Value = 10
            }
        };

        currentFloor.Monsters.Add(monster);

        var session = new GameSession(player, currentFloor, false);

        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                player.Level + 1,
                false,
                false))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        _lootService.Verify(
            service => service.LootMonster(session, monster),
            Times.Once);
    }

    [TestMethod]
    public void AdvanceToNextFloor_CompletesWhenNoMonstersHaveTreasure()
    {
        // Arrange
        var player = CreatePlayer();

        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor();

        // Add a monster without treasure.
        currentFloor.Monsters.Add(new Monster
        {
            Name = "Goblin",
            Treasure = null
        });

        var session = new GameSession(player, currentFloor, false);

        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                player.Level + 1,
                false,
                false))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.AreSame(nextFloor, session.CurrentFloor);
    }

    [TestMethod]
    public void AdvanceToNextFloor_PreservesMerchantProgressWhenMerchantWasMet()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor();

        // Mark the merchant as already encountered on the current floor.
        currentFloor.HasMetMerchant = true;

        var session = new GameSession(player, currentFloor, false);

        // Return the prepared next floor.
        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                player.Level + 1,
                false,
                false))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.IsTrue(nextFloor.HasMetMerchant);
    }

    [TestMethod]
    public void AdvanceToNextFloor_PreservesMerchantProgressWhenMerchantWasNotMet()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor();

        // Explicitly confirm the merchant hasn't been encountered.
        currentFloor.HasMetMerchant = false;

        var session = new GameSession(player, currentFloor, false);

        // Return the prepared next floor.
        _floorFactoryMock
            .Setup(factory => factory.CreateFloor(
                player.Level + 1,
                false,
                false))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.IsFalse(nextFloor.HasMetMerchant);
    }
    
    [TestMethod]
    public void AdvanceToNextFloor_WhenLootRemovesMonsters_DoesNotThrow()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor();

        var monsters = new[]
        {
            new Monster { Name = "Goblin" },
            new Monster { Name = "Orc" },
            new Monster { Name = "Skeleton" }
        };

        currentFloor.Monsters.AddRange(monsters);

        var session = new GameSession(player, currentFloor, false);

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                player.Level + 1,
                false,
                false))
            .Returns(nextFloor);

        _lootService
            .Setup(l => l.LootMonster(
                session,
                It.IsAny<IMonster>()))
            .Callback<GameSession, IMonster>((s, monster) =>
            {
                s.CurrentFloor.Monsters.RemoveAll(
                    m => ReferenceEquals(m, monster));
            });

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert
        Assert.AreEqual(0, currentFloor.Monsters.Count);
        Assert.AreSame(nextFloor, session.CurrentFloor);

        _lootService.Verify(l => l.LootMonster(
                session,
                It.IsAny<IMonster>()),
            Times.Exactly(3));
    }
    
    [TestMethod]
    public void AdvanceToNextFloor_NullSession_ThrowsArgumentNullException()
    {
        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => _service.AdvanceToNextFloor(null!, false));

        // Assert
        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                It.IsAny<bool>(),
                It.IsAny<bool>()),
            Times.Never);

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>()),
            Times.Never);
    }
    
    [TestMethod]
public void AdvanceToNextFloor_FloorGenerationThrows_DoesNotModifyPlayerOrSession()
{
    // Arrange
    var player = CreatePlayer();
    var currentFloor = CreateFloor();
    var session = new GameSession(player, currentFloor, false);

    var monster = new Monster { Name = "Goblin" };
    currentFloor.Monsters.Add(monster);

    var originalLevel = player.Level;
    var originalHealth = player.CurrentHealth;
    var originalMaxHealth = player.MaxHealth;
    var originalGold = player.Inventory.Gold;
    var originalCapacity = player.Inventory.Capacity;
    var originalRoom = player.CurrentRoom;
    var originalInventory = player.Inventory;

    _floorFactoryMock
        .Setup(f => f.CreateFloor(
            originalLevel + 1,
            false,
            false))
        .Throws(new InvalidOperationException(
            "Simulated floor generation failure."));

    // Act
    var exception = Assert.ThrowsException<InvalidOperationException>(
        () => _service.AdvanceToNextFloor(session, false));

    // Assert
    StringAssert.Contains(
        exception.Message,
        "Simulated floor generation failure");

    Assert.AreEqual(originalLevel, player.Level);
    Assert.AreEqual(originalHealth, player.CurrentHealth);
    Assert.AreEqual(originalMaxHealth, player.MaxHealth);
    Assert.AreEqual(originalGold, player.AvailableGold());
    Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

    Assert.AreSame(originalRoom, player.CurrentRoom);
    Assert.AreSame(originalInventory, player.Inventory);
    Assert.AreSame(currentFloor, session.CurrentFloor);
    Assert.AreSame(player, session.Player);

    Assert.AreEqual(1, currentFloor.Monsters.Count);
    Assert.AreSame(monster, currentFloor.Monsters[0]);

    _lootService.Verify(
        l => l.LootMonster(
            It.IsAny<GameSession>(),
            It.IsAny<IMonster>()),
        Times.Never);

    _floorFactoryMock.Verify(
        f => f.CreateFloor(
            originalLevel + 1,
            false,
            false),
        Times.Once);
}

    [TestMethod]
    public void AdvanceToNextFloor_MissingEntrance_DoesNotModifyPlayerOrSession()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();

        var invalidFloor = new Floor(
            _itemFactory.Object,
            _randomProvider.Object)
        {
            Rooms =
            [
                new Room("Battle Room", "No entrance here.")
            ]
        };

        var session = new GameSession(player, currentFloor, false);
        var monster = new Monster { Name = "Goblin" };
        currentFloor.Monsters.Add(monster);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalRoom = player.CurrentRoom;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                false,
                false))
            .Returns(invalidFloor);

        // Act
        Assert.ThrowsException<InvalidOperationException>(
            () => _service.AdvanceToNextFloor(session, false));

        // Assert
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(player, session.Player);

        Assert.IsTrue(currentFloor.Monsters.Contains(monster));

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>()),
            Times.Never);
    }
    
    [TestMethod]
    public void AdvanceToNextFloor_LevelOverflow_DoesNotModifyPlayerOrSession()
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = int.MaxValue;

        var currentFloor = CreateFloor();
        var session = new GameSession(player, currentFloor, false);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalRoom = player.CurrentRoom;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => _service.AdvanceToNextFloor(session, false));

        // Assert
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(currentFloor, session.CurrentFloor);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                It.IsAny<int>(),
                It.IsAny<bool>(),
                It.IsAny<bool>()),
            Times.Never);

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>()),
            Times.Never);
    }
    
    [TestMethod]
    public void AdvanceToNextFloor_LootThrows_DoesNotChangeCurrentFloor()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor();

        var monster = new Monster { Name = "Goblin" };
        currentFloor.Monsters.Add(monster);

        var session = new GameSession(player, currentFloor, false);

        var originalLevel = player.Level;
        var originalRoom = player.CurrentRoom;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                false,
                false))
            .Returns(nextFloor);

        _lootService
            .Setup(l => l.LootMonster(session, monster))
            .Throws(new InvalidOperationException(
                "Simulated loot failure."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => _service.AdvanceToNextFloor(session, false));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated loot failure");

        // The floor transition was not committed.
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);

        // The monster remains on the previous floor.
        Assert.IsTrue(currentFloor.Monsters.Contains(monster));

        // Leveling happened before looting in the revised implementation.
        Assert.AreEqual(originalLevel, player.Level);

        _lootService.Verify(
            l => l.LootMonster(session, monster),
            Times.Once);

        _floorFactoryMock.Verify(
            f => f.CreateFloor(
                originalLevel + 1,
                false,
                false),
            Times.Once);
    }
    
    [TestMethod]
    public void AdvanceToNextFloor_Success_PreservesPlayerAndInventoryReferences()
    {
        // Arrange
        var player = CreatePlayer();
        var currentFloor = CreateFloor();
        var nextFloor = CreateFloor();

        var session = new GameSession(player, currentFloor, false);

        var originalPlayer = session.Player;
        var originalInventory = session.Player.Inventory;
        var originalItems = originalInventory.Items;
        var originalRunes = originalInventory.Runes;
        var originalIngredients = originalInventory.Ingredients;
        var originalLevel = player.Level;

        _floorFactoryMock
            .Setup(f => f.CreateFloor(
                originalLevel + 1,
                false,
                false))
            .Returns(nextFloor);

        // Act
        _service.AdvanceToNextFloor(session, false);

        // Assert - same player and inventory instances.
        Assert.AreSame(originalPlayer, session.Player);
        Assert.AreSame(originalInventory, session.Player.Inventory);

        Assert.AreSame(originalItems, session.Player.Inventory.Items);
        Assert.AreSame(originalRunes, session.Player.Inventory.Runes);
        Assert.AreSame(
            originalIngredients,
            session.Player.Inventory.Ingredients);

        // Floor progression still completes normally.
        Assert.AreEqual(originalLevel + 1, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
    }
    
    [TestMethod]
    public void AdvanceToNextFloor_CampaignLevelLimit_DoesNotModifyPlayer()
    {
        // Arrange
        var player = CreatePlayer();
        player.Level = 20;

        var currentFloor = CreateFloor();
        var session = new GameSession(player, currentFloor, true);

        var floorFactory = new FloorFactory(
            new Mock<IMapFactory>().Object,
            new Mock<IMonsterFactory>().Object,
            _itemFactory.Object,
            _randomProvider.Object);

        var service = new FloorProgressionService(
            floorFactory,
            _lootService.Object);

        var originalLevel = player.Level;
        var originalHealth = player.CurrentHealth;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => service.AdvanceToNextFloor(session, false));

        // Assert
        Assert.AreEqual(20, player.Level);
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalHealth, player.CurrentHealth);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalGold, player.AvailableGold());
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(currentFloor, session.CurrentFloor);

        _lootService.Verify(
            l => l.LootMonster(
                It.IsAny<GameSession>(),
                It.IsAny<IMonster>()),
            Times.Never);
    }
    
    
[TestMethod]
public void AdvanceToNextFloor_LootFailureThenRetry_LevelsPlayerOnlyOnce()
{
    // Arrange
    var player = CreatePlayer();
    var currentFloor = CreateFloor();
    var nextFloor = CreateFloor();

    var monster = new Monster
    {
        Name = "Goblin",
        CurrentHealth = 0
    };

    currentFloor.Monsters.Add(monster);

    var session = new GameSession(
        player,
        currentFloor,
        false);

    var originalLevel = player.Level;
    var originalFloor = session.CurrentFloor;
    var originalRoom = player.CurrentRoom;
    var originalInventory = player.Inventory;

    _floorFactoryMock
        .Setup(f => f.CreateFloor(
            originalLevel + 1,
            false,
            false))
        .Returns(nextFloor);

    var lootAttempts = 0;

    _lootService
        .Setup(l => l.LootMonster(session, monster))
        .Callback(() =>
        {
            lootAttempts++;

            if (lootAttempts == 1)
            {
                throw new InvalidOperationException(
                    "Simulated loot failure.");
            }
        });

    // Act - first attempt fails.
    Assert.ThrowsException<InvalidOperationException>(
        () => _service.AdvanceToNextFloor(session, false));

    // Assert - the player was not leveled up.
    Assert.AreEqual(originalLevel, player.Level);
    Assert.AreSame(originalFloor, session.CurrentFloor);
    Assert.AreSame(originalRoom, player.CurrentRoom);
    Assert.AreSame(originalInventory, player.Inventory);

    Assert.IsTrue(currentFloor.Monsters.Contains(monster));

    // Act - retry after the loot failure.
    _service.AdvanceToNextFloor(session, false);

    // Assert - exactly one level was awarded.
    Assert.AreEqual(originalLevel + 1, player.Level);

    Assert.AreSame(nextFloor, session.CurrentFloor);
    Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);

    Assert.AreSame(player, session.Player);
    Assert.AreSame(originalInventory, player.Inventory);

    Assert.AreEqual(2, lootAttempts);

    _lootService.Verify(
        l => l.LootMonster(session, monster),
        Times.Exactly(2));

    _floorFactoryMock.Verify(
        f => f.CreateFloor(
            originalLevel + 1,
            false,
            false),
        Times.Exactly(2));
}

}