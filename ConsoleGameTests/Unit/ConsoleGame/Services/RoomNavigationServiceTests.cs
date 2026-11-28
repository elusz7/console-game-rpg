using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class RoomNavigationServiceTests
{
    // Mocks the item factory used when refreshing merchant inventory.
    private readonly Mock<IItemFactory> _itemFactoryMock = new();
    private Mock<IRandomProvider> _randomProvider = new();

    // The service being tested.
    private readonly RoomNavigationService _service = new();

    // Creates a player with an initialized inventory and archetype.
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

        player.Initialize();
        return player;
    }

    // Creates a floor with its entrance room and mocked item factory.
    private Floor CreateFloor()
    {
        return new Floor(_itemFactoryMock.Object, _randomProvider.Object)
        {
            Rooms =
            [
                new Room("Entrance", "The entrance to the floor.")
            ],
            Level = 1
        };
    }

    [TestMethod]
    public void ChangeCurrentRoom_MovesPlayerToConnectedRoom()
    {
        // Arrange
        var player = CreatePlayer();
        var entrance = CreateFloor().GetEntrance();
        var northRoom = new Room("North Room", "A room to the north.");

        // Connect the rooms.
        entrance.North = northRoom;

        var floor = new Floor(_itemFactoryMock.Object, _randomProvider.Object)
        {
            Rooms = [entrance, northRoom],
            Level = 1
        };

        // Configure the merchant inventory response.
        _itemFactoryMock
            .Setup(factory => factory.CreateMerchantItems(1))
            .Returns(new List<Item>());

        player.CurrentRoom = entrance;

        var session = new GameSession(player, floor, false);

        // Act
        _service.ChangeCurrentRoom(session, "North");

        // Assert
        Assert.AreSame(northRoom, player.CurrentRoom);
        // Verify merchant inventory is refreshed when leaving the entrance.
        _itemFactoryMock.Verify(
            factory => factory.CreateMerchantItems(1),
            Times.Once);
    }

    [TestMethod]
    public void ChangeCurrentRoom_InvalidDirection_ThrowsException()
    {
        // Arrange
        var player = CreatePlayer();
        var entrance = new Room("Entrance", "The entrance.");

        var floor = new Floor(_itemFactoryMock.Object, _randomProvider.Object)
        {
            Rooms = [entrance],
            Level = 1
        };

        player.CurrentRoom = entrance;

        var session = new GameSession(player, floor, false);

        // Verify that invalid movement throws an InvalidOperationException.
        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));

        // Confirm the player remains in the original room.
        Assert.AreSame(entrance, player.CurrentRoom);
    }

    [TestMethod]
    public void ChangeCurrentRoom_WhenLeavingNonEntranceRoom_DoesNotRefreshMerchantItems()
    {
        // Arrange
        var player = CreatePlayer();

        var entrance = new Room("Entrance", "The entrance.");
        var currentRoom = new Room("Current Room", "A room in the dungeon.");
        var nextRoom = new Room("Next Room", "Another room.");

        // Connect the two non-entrance rooms.
        currentRoom.North = nextRoom;

        var floor = new Floor(_itemFactoryMock.Object, _randomProvider.Object)
        {
            Rooms = [entrance, currentRoom, nextRoom],
            Level = 1
        };

        player.CurrentRoom = currentRoom;

        var session = new GameSession(player, floor, false);

        // Act
        _service.ChangeCurrentRoom(session, "North");

        // Assert
        Assert.AreSame(nextRoom, player.CurrentRoom);

        // Merchant inventory should not be refreshed when leaving an ordinary room.
        _itemFactoryMock.Verify(
            factory => factory.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public void ChangeCurrentRoom_NullSession_ThrowsArgumentNullException()
    {
        // Act
        Assert.ThrowsException<ArgumentNullException>(() => _service.ChangeCurrentRoom(null!, "North"));

        // Assert
        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public void ChangeCurrentRoom_InvalidDirection_DoesNotRefreshMerchantOrCleanMonsters()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = CreateFloor();
        var entrance = floor.GetEntrance();

        player.CurrentRoom = entrance;

        var monster = new Monster
        {
            Name = "Defeated Goblin",
            CurrentHealth = 0,
            IngredientsLooted = true,
            TreasureLooted = true
        };

        entrance.Monsters.Add(monster);
        floor.Monsters.Add(monster);

        var session = new GameSession(player, floor, false);

        var originalRoom = player.CurrentRoom;
        var originalFloor = session.CurrentFloor;
        var originalInventory = player.Inventory;

        // Act
        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));

        // Assert
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalInventory, player.Inventory);

        // Invalid movement must not trigger cleanup.
        Assert.AreEqual(1, entrance.Monsters.Count);
        Assert.AreSame(monster, entrance.Monsters[0]);

        Assert.AreEqual(1, floor.Monsters.Count);
        Assert.AreSame(monster, floor.Monsters[0]);

        // Invalid movement must not refresh merchant stock.
        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
    }

    [TestMethod]
    public void ChangeCurrentRoom_MerchantRefreshThrows_DoesNotMoveOrCleanMonsters()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = CreateFloor();

        var entrance = floor.GetEntrance();
        var northRoom = new Room(
            "North Room",
            "A room north of the entrance.");

        entrance.North = northRoom;
        floor.Rooms.Add(northRoom);

        player.CurrentRoom = entrance;

        var monster = new Monster
        {
            Name = "Defeated Goblin",
            CurrentHealth = 0,
            IngredientsLooted = true,
            TreasureLooted = true
        };

        entrance.Monsters.Add(monster);
        floor.Monsters.Add(monster);

        var session = new GameSession(player, floor, false);

        var originalRoom = player.CurrentRoom;
        var originalFloor = session.CurrentFloor;

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(floor.Level))
            .Throws(new InvalidOperationException(
                "Merchant inventory generation failed."));

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Merchant inventory generation failed");

        // Player did not move.
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(entrance, player.CurrentRoom);
        Assert.AreSame(originalFloor, session.CurrentFloor);

        // Cleanup did not execute.
        Assert.AreEqual(1, entrance.Monsters.Count);
        Assert.AreSame(monster, entrance.Monsters[0]);

        Assert.AreEqual(1, floor.Monsters.Count);
        Assert.AreSame(monster, floor.Monsters[0]);

        // Destination room was not modified.
        Assert.AreEqual(0, northRoom.Monsters.Count);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_AliveWithoutTreasure_DoesNotRemove()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = CreateFloor();
        var entrance = floor.GetEntrance();

        player.CurrentRoom = entrance;

        var monster = new Monster
        {
            Name = "Living Goblin",
            CurrentHealth = 50,
            Treasure = null,
            IngredientsLooted = false,
            TreasureLooted = false
        };

        entrance.Monsters.Add(monster);
        floor.Monsters.Add(monster);

        var session = new GameSession(player, floor, false);

        // Act
        RoomNavigationService.CleanUpDeadMonsters(session);

        // Assert
        Assert.AreEqual(1, entrance.Monsters.Count);
        Assert.AreSame(monster, entrance.Monsters[0]);

        Assert.AreEqual(1, floor.Monsters.Count);
        Assert.AreSame(monster, floor.Monsters[0]);

        Assert.AreSame(entrance, player.CurrentRoom);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DeadWithUncollectedIngredients_DoesNotRemove()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = CreateFloor();
        var entrance = floor.GetEntrance();

        player.CurrentRoom = entrance;

        var monster = new Monster
        {
            Name = "Defeated Fire Goblin",
            CurrentHealth = 0,
            Treasure = null,

            // Treasure is finished, ingredients are not.
            TreasureLooted = true,
            IngredientsLooted = false
        };

        entrance.Monsters.Add(monster);
        floor.Monsters.Add(monster);

        var session = new GameSession(player, floor, false);

        // Act
        RoomNavigationService.CleanUpDeadMonsters(session);

        // Assert
        Assert.AreEqual(1, entrance.Monsters.Count);
        Assert.AreSame(monster, entrance.Monsters[0]);

        Assert.AreEqual(1, floor.Monsters.Count);
        Assert.AreSame(monster, floor.Monsters[0]);

        Assert.IsTrue(monster.TreasureLooted);
        Assert.IsFalse(monster.IngredientsLooted);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_FullyLootedDeadMonster_RemovesFromRoomAndFloor()
    {
        // Arrange
        var player = CreatePlayer();
        var floor = CreateFloor();
        var entrance = floor.GetEntrance();

        player.CurrentRoom = entrance;

        var completedMonster = new Monster
        {
            Name = "Fully Looted Goblin",
            CurrentHealth = 0,
            Treasure = null,
            IngredientsLooted = true,
            TreasureLooted = true
        };

        var pendingMonster = new Monster
        {
            Name = "Unlooted Goblin",
            CurrentHealth = 0,
            Treasure = null,
            IngredientsLooted = false,
            TreasureLooted = true
        };

        var livingMonster = new Monster
        {
            Name = "Living Goblin",
            CurrentHealth = 30,
            Treasure = null,
            IngredientsLooted = false,
            TreasureLooted = false
        };

        entrance.Monsters.AddRange(
        [
            completedMonster,
            pendingMonster,
            livingMonster
        ]);

        floor.Monsters.AddRange(
        [
            completedMonster,
            pendingMonster,
            livingMonster
        ]);

        var session = new GameSession(player, floor, false);

        // Act
        RoomNavigationService.CleanUpDeadMonsters(session);

        // Assert - completed monster removed from both collections.
        Assert.IsFalse(entrance.Monsters.Contains(completedMonster));
        Assert.IsFalse(floor.Monsters.Contains(completedMonster));

        // Monsters that still need attention remain.
        Assert.IsTrue(entrance.Monsters.Contains(pendingMonster));
        Assert.IsTrue(floor.Monsters.Contains(pendingMonster));

        Assert.IsTrue(entrance.Monsters.Contains(livingMonster));
        Assert.IsTrue(floor.Monsters.Contains(livingMonster));

        // Both collections remain synchronized.
        Assert.AreEqual(2, entrance.Monsters.Count);
        Assert.AreEqual(2, floor.Monsters.Count);

        // Repeated cleanup should be harmless.
        RoomNavigationService.CleanUpDeadMonsters(session);

        Assert.AreEqual(2, entrance.Monsters.Count);
        Assert.AreEqual(2, floor.Monsters.Count);
    }
}