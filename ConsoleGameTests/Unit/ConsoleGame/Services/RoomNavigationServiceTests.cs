using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class RoomNavigationServiceTests
{
    // Item factory and random provider are required by Floor, but navigation must not use them.
    private readonly Mock<IItemFactory> _itemFactoryMock = new();
    private readonly Mock<IRandomProvider> _randomProvider = new();
    private readonly Mock<ILogger<RoomNavigationService>> _loggerMock = new();
    private RoomNavigationService _service = null!;
    private Merchant _merchant = null!;

    [TestInitialize]
    public void Setup()
    {
        _itemFactoryMock.Reset();
        _merchant = new Merchant(_itemFactoryMock.Object);
        _randomProvider.Reset();
        _loggerMock.Reset();
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        _service = new RoomNavigationService(_loggerMock.Object);
    }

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
                ArchetypeType = ArchetypeType.Martial
            }
        };

        player.Initialize();
        return player;
    }

    // Creates a floor with its entrance room and mocked item factory.
    private Floor CreateFloor()
    {
        return new Floor(_randomProvider.Object, _merchant)
        {
            Rooms =
            [
                new Room("Entrance", "The entrance to the floor.")
            ],
            Level = 1
        };
    }

    private DungeonSession CreateDungeonNavigationSession(int level = 10)
    {
        var player = CreatePlayer();

        while (player.Level < level)
            player.LevelUp();

        var entrance = new Room("Entrance", "The dungeon entrance.");
        var north = new Room("North Room", "North");
        var south = new Room("South Room", "South");
        var east = new Room("East Room", "East");
        var west = new Room("West Room", "West");

        entrance.North = north;
        entrance.South = south;
        entrance.East = east;
        entrance.West = west;

        north.South = entrance;
        south.North = entrance;
        east.West = entrance;
        west.East = entrance;

        var dungeon = new Dungeon(_randomProvider.Object);

        dungeon.SetParameters(level, DungeonSize.Small,
            DungeonBalance.Balanced, MythosType.Olympian);

        dungeon.Rooms = [entrance, north, south, east, west];
        dungeon.Monsters = [];
        dungeon.Merchant = _merchant;

        player.CurrentRoom = entrance;

        return new DungeonSession(player, dungeon);
    }

    private static void AddToDungeonCollections(DungeonSession session, Room room, Monster monster)
    {
        monster.Room = room;
        room.Monsters.Add(monster);
        session.Dungeon.Monsters.Add(monster);
    }

    private static void AssertDungeonMonsterRemoved(DungeonSession session, Room room, Monster monster)
    {
        Assert.IsFalse(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(session.Dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private static Monster AddDungeonMonster(DungeonSession session, Room room,
        int health = 0, bool ingredientsLooted = true, bool treasureLooted = true)
    {
        var monster = new Monster
        {
            Name = "Dungeon Goblin",
            CurrentHealth = health,
            IngredientsLooted = ingredientsLooted,
            TreasureLooted = treasureLooted,
            Room = room
        };

        room.Monsters.Add(monster);
        session.Dungeon.Monsters.Add(monster);

        return monster;
    }

    private static void AssertDungeonMonsterPresent(DungeonSession session, Room room, Monster monster)
    {
        Assert.IsTrue(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsTrue(session.Dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.AreSame(room, monster.Room);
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

        var floor = new Floor(_randomProvider.Object, _merchant)
        {
            Rooms = [entrance, northRoom],
            Level = 1
        };

        player.CurrentRoom = entrance;

        var session = new GameSession(player, floor, false);

        // Act
        var moved = _service.ChangeCurrentRoom(session, "North");

        // Assert
        Assert.IsTrue(moved);
        Assert.AreSame(northRoom, player.CurrentRoom);
    }

    [TestMethod]
    public void ChangeCurrentRoom_InvalidDirection_ThrowsException()
    {
        // Arrange
        var player = CreatePlayer();
        var entrance = new Room("Entrance", "The entrance.");

        var floor = new Floor(_randomProvider.Object, _merchant)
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

        var floor = new Floor(_randomProvider.Object, _merchant)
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
        Assert.ThrowsException<ArgumentNullException>(() => _service.ChangeCurrentRoom((GameSession)null!, "North"));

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
        _service.CleanUpDeadMonsters(session);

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
        _service.CleanUpDeadMonsters(session);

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
        _service.CleanUpDeadMonsters(session);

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
        _service.CleanUpDeadMonsters(session);

        Assert.AreEqual(2, entrance.Monsters.Count);
        Assert.AreEqual(2, floor.Monsters.Count);
    }

    // ---------- Navigation validation and isolation ----------

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() => new RoomNavigationService(null!));
        Assert.AreEqual("logger", error.ParamName);
    }

    [DataTestMethod]
    [DataRow("North")]
    [DataRow("South")]
    [DataRow("East")]
    [DataRow("West")]
    public void ChangeCurrentRoom_ConnectedDirection_MovesToCorrectRoom(string direction)
    {
        var session = CreateNavigationSession();
        var original = session.Player.CurrentRoom!;
        var expected = original.GetConnections()[direction];
        var floor = session.CurrentFloor;
        var inventory = session.Player.Inventory;
        var gold = inventory.Gold;
        var health = session.Player.CurrentHealth;
        var status = session.Status;

        Assert.IsTrue(_service.ChangeCurrentRoom(session, direction));

        Assert.AreSame(expected, session.Player.CurrentRoom);
        Assert.AreSame(floor, session.CurrentFloor);
        Assert.AreSame(inventory, session.Player.Inventory);
        Assert.AreEqual(gold, inventory.Gold);
        Assert.AreEqual(health, session.Player.CurrentHealth);
        Assert.AreEqual(status, session.Status);
        Assert.AreEqual(4, original.GetConnections().Count);
        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t")]
    public void ChangeCurrentRoom_NullOrBlankDirection_RejectsWithoutCleanup(string? direction)
    {
        var session = CreateNavigationSession();
        var original = session.Player.CurrentRoom!;
        var monster = AddMonster(session, original);

        var error = direction is null
            ? Assert.ThrowsException<ArgumentNullException>(() => _service.ChangeCurrentRoom(session, direction!))
            : Assert.ThrowsException<ArgumentException>(() => _service.ChangeCurrentRoom(session, direction));

        Assert.AreEqual("direction", error.ParamName);
        Assert.AreSame(original, session.Player.CurrentRoom);
        AssertPresent(session, original, monster);
        _itemFactoryMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow("Up")]
    [DataRow("north")]
    [DataRow("North ")]
    public void ChangeCurrentRoom_UnknownOrNonCanonicalDirection_RejectsWithoutCleanup(string direction)
    {
        var session = CreateNavigationSession();
        var original = session.Player.CurrentRoom!;
        var monster = AddMonster(session, original);

        var error = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.ChangeCurrentRoom(session, direction));

        Assert.AreEqual($"No room found in direction: {direction}", error.Message);
        Assert.AreSame(original, session.Player.CurrentRoom);
        AssertPresent(session, original, monster);
    }

    [TestMethod]
    public void ChangeCurrentRoom_NoCurrentRoom_RejectsWithoutChangingFloor()
    {
        var session = CreateNavigationSession();
        var entrance = session.Player.CurrentRoom!;
        var monster = AddMonster(session, entrance);
        session.Player.CurrentRoom = null;

        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));

        Assert.IsNull(session.Player.CurrentRoom);
        AssertPresent(session, entrance, monster);
    }

    [TestMethod]
    public void ChangeCurrentRoom_Success_CleansOnlyDepartingRoom()
    {
        var session = CreateNavigationSession();
        var original = session.Player.CurrentRoom!;
        var destination = original.North!;
        var completed = AddMonster(session, original);
        var pending = AddMonster(session, original, ingredientsLooted: false);
        var destinationMonster = AddMonster(session, destination);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(destination, session.Player.CurrentRoom);
        AssertRemoved(session, original, completed);
        AssertPresent(session, original, pending);
        AssertPresent(session, destination, destinationMonster);

        // The destination is cleaned only when the player subsequently leaves it.
        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));

        Assert.AreSame(original, session.Player.CurrentRoom);
        AssertRemoved(session, destination, destinationMonster);
        AssertPresent(session, original, pending);
        _itemFactoryMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_RoundTripThroughEntrance_DoesNotRefreshMerchantStock()
    {
        var session = CreateNavigationSession();
        var original = session.Player.CurrentRoom!;

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));
        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));

        Assert.AreSame(original, session.Player.CurrentRoom);
        _itemFactoryMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_CleanupThrows_PropagatesOriginalExceptionWithoutMoving()
    {
        var session = CreateNavigationSession();
        var original = new Mock<Room>("Original", "Original room") { CallBase = true };
        var destination = session.Player.CurrentRoom!.North!;
        original.SetupGet(r => r.North).Returns(destination);
        var error = new InvalidOperationException("Monster collection unavailable.");
        original.SetupGet(r => r.Monsters).Throws(error);
        session.Player.CurrentRoom = original.Object;
        session.CurrentFloor.Rooms.Add(original.Object);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North")));

        Assert.AreSame(original.Object, session.Player.CurrentRoom);
        _itemFactoryMock.VerifyNoOtherCalls();
    }

    // ---------- Eligibility and reference integrity ----------

    [TestMethod]
    public void CleanUpDeadMonsters_NullSession_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.CleanUpDeadMonsters((GameSession)null!));

        Assert.AreEqual("session", error.ParamName);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_NoCurrentRoom_LeavesFloorUntouched()
    {
        var session = CreateNavigationSession();
        var room = session.Player.CurrentRoom!;
        var monster = AddMonster(session, room);
        session.Player.CurrentRoom = null;

        _service.CleanUpDeadMonsters(session);

        AssertPresent(session, room, monster);
        Assert.IsNull(session.Player.CurrentRoom);
    }

    [DataTestMethod]
    [DataRow(false, 0, true, true, true)]
    [DataRow(false, -3, true, true, true)]
    [DataRow(false, 1, true, true, false)]
    [DataRow(false, 0, true, false, false)]
    [DataRow(false, 0, false, true, false)]
    [DataRow(false, 0, false, false, false)]
    [DataRow(true, 0, true, true, true)]
    [DataRow(true, 0, true, false, false)]
    [DataRow(true, 0, false, true, false)]
    [DataRow(true, 1, true, true, false)]
    public void CleanUpDeadMonsters_RegularOrElite_RequiresDefeatAndBothLootFlags(bool elite, int health,
        bool ingredients, bool treasure, bool shouldRemove)
    {
        var session = CreateNavigationSession();
        var room = session.Player.CurrentRoom!;
        Monster monster = elite ? new EliteMonster() : new Monster();
        monster.Name = "Test monster";
        monster.CurrentHealth = health;
        monster.IngredientsLooted = ingredients;
        monster.TreasureLooted = treasure;
        AddToCollections(session, room, monster);

        _service.CleanUpDeadMonsters(session);

        if (shouldRemove)
            AssertRemoved(session, room, monster);
        else
            AssertPresent(session, room, monster);
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(ingredients, monster.IngredientsLooted);
        Assert.AreEqual(treasure, monster.TreasureLooted);
        Assert.AreSame(room, session.Player.CurrentRoom);
    }

    [DataTestMethod]
    [DataRow(0, true, true, true, true)]
    [DataRow(-5, true, true, true, true)]
    [DataRow(1, true, true, true, false)]
    [DataRow(0, false, true, true, false)]
    [DataRow(0, true, false, true, false)]
    [DataRow(0, true, true, false, false)]
    [DataRow(0, false, false, false, false)]
    public void CleanUpDeadMonsters_Boss_RequiresDefeatAndAllThreeLootFlags(int health, bool ingredients, bool treasure,
        bool gold, bool shouldRemove)
    {
        var session = CreateNavigationSession();
        var room = session.Player.CurrentRoom!;
        var boss = new BossMonster
        {
            Name = "Boss", Level = 10, CurrentHealth = health,
            IngredientsLooted = ingredients, TreasureLooted = treasure, GoldLooted = gold
        };
        AddToCollections(session, room, boss);

        _service.CleanUpDeadMonsters(session);

        if (shouldRemove)
            AssertRemoved(session, room, boss);
        else
            AssertPresent(session, room, boss);
        Assert.AreEqual(gold, boss.GoldLooted);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_NoPhysicalTreasureButTreasureFlagPending_PreservesMonster()
    {
        var session = CreateNavigationSession();
        var room = session.Player.CurrentRoom!;
        var monster = AddMonster(session, room, treasureLooted: false);
        monster.Treasure = null;

        _service.CleanUpDeadMonsters(session);

        AssertPresent(session, room, monster);
        Assert.IsFalse(monster.TreasureLooted, "Cleanup does not process outstanding loot.");
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DuplicateReferences_RemovesAllOccurrencesButNotDistinctMonsterWithSameId()
    {
        var session = CreateNavigationSession();
        var room = session.Player.CurrentRoom!;
        var removed = AddMonster(session, room);
        var retained = AddMonster(session, room, ingredientsLooted: false);
        removed.Id = retained.Id = 17;
        removed.Name = retained.Name = "Same monster";
        room.Monsters.Add(removed);
        session.CurrentFloor.Monsters.Add(removed);
        session.CurrentFloor.Monsters.Add(removed);

        _service.CleanUpDeadMonsters(session);

        Assert.AreSame(retained, room.Monsters.Single());
        Assert.AreSame(retained, session.CurrentFloor.Monsters.Single());
    }

    [TestMethod]
    public void CleanUpDeadMonsters_RoomOnlyReference_RemovesMonsterWithoutAffectingFloorOnlyEntries()
    {
        var session = CreateNavigationSession();
        var room = session.Player.CurrentRoom!;
        var roomOnly = AddMonster(session, room);
        session.CurrentFloor.Monsters.Remove(roomOnly);
        var floorOnly = AddMonster(session, room);
        room.Monsters.Remove(floorOnly);

        _service.CleanUpDeadMonsters(session);

        Assert.AreEqual(0, room.Monsters.Count);
        Assert.AreSame(floorOnly, session.CurrentFloor.Monsters.Single());
    }

    [TestMethod]
    public void CleanUpDeadMonsters_RepeatedCalls_AfterPendingRewardsComplete_RemovesOnlyThen()
    {
        var session = CreateNavigationSession();
        var room = session.Player.CurrentRoom!;
        var boss = new BossMonster
            { Name = "Boss", Level = 10, IngredientsLooted = true, TreasureLooted = true, GoldLooted = false };
        AddToCollections(session, room, boss);

        _service.CleanUpDeadMonsters(session);
        AssertPresent(session, room, boss);

        boss.GoldLooted = true;
        _service.CleanUpDeadMonsters(session);
        AssertRemoved(session, room, boss);

        _service.CleanUpDeadMonsters(session);
        Assert.AreEqual(0, room.Monsters.Count);
        Assert.AreEqual(0, session.CurrentFloor.Monsters.Count);
    }

    private GameSession CreateNavigationSession()
    {
        var player = CreatePlayer();
        var entrance = new Room("Entrance", "Origin");
        var north = new Room("North Room", "North");
        var south = new Room("South Room", "South");
        var east = new Room("East Room", "East");
        var west = new Room("West Room", "West");
        entrance.North = north;
        entrance.South = south;
        entrance.East = east;
        entrance.West = west;
        north.South = entrance;
        south.North = entrance;
        east.West = entrance;
        west.East = entrance;
        player.CurrentRoom = entrance;
        var floor = new Floor(_randomProvider.Object, _merchant)
        {
            Level = 7, Rooms = [entrance, north, south, east, west]
        };
        return new GameSession(player, floor, false);
    }

    private static Monster AddMonster(GameSession session, Room room, int health = 0, bool ingredientsLooted = true,
        bool treasureLooted = true)
    {
        var monster = new Monster
        {
            Name = "Goblin", CurrentHealth = health, IngredientsLooted = ingredientsLooted,
            TreasureLooted = treasureLooted
        };
        AddToCollections(session, room, monster);
        return monster;
    }

    private static void AddToCollections(GameSession session, Room room, Monster monster)
    {
        monster.Room = room;
        room.Monsters.Add(monster);
        session.CurrentFloor.Monsters.Add(monster);
    }

    private static void AssertPresent(GameSession session, Room room, Monster monster)
    {
        Assert.IsTrue(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsTrue(session.CurrentFloor.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private static void AssertRemoved(GameSession session, Room room, Monster monster)
    {
        Assert.IsFalse(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(session.CurrentFloor.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    #region Dungeon navigation

    [TestMethod]
    public void ChangeCurrentRoom_NullDungeonSession_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.ChangeCurrentRoom((DungeonSession)null!, "North"));

        Assert.AreEqual("session", error.ParamName);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow("North")]
    [DataRow("South")]
    [DataRow("East")]
    [DataRow("West")]
    public void ChangeCurrentRoom_DungeonConnectedDirection_MovesToCorrectRoom(string direction)
    {
        var session = CreateDungeonNavigationSession();
        var original = session.Player.CurrentRoom!;
        var expected = original.GetConnections()[direction];

        Assert.IsTrue(_service.ChangeCurrentRoom(session, direction));

        Assert.AreSame(expected, session.Player.CurrentRoom);
        Assert.AreEqual(4, original.GetConnections().Count);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t")]
    public void ChangeCurrentRoom_DungeonNullOrBlankDirection_RejectsWithoutMoving(string? direction)
    {
        var session = CreateDungeonNavigationSession();
        var original = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session, original);

        var error = direction is null
            ? Assert.ThrowsException<ArgumentNullException>(() => _service.ChangeCurrentRoom(session, direction!))
            : Assert.ThrowsException<ArgumentException>(() => _service.ChangeCurrentRoom(session, direction));

        Assert.AreEqual("direction", error.ParamName);
        Assert.AreSame(original, session.Player.CurrentRoom);

        AssertDungeonMonsterPresent(session, original, monster);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow("Up")]
    [DataRow("Down")]
    [DataRow("north")]
    [DataRow("North ")]
    public void ChangeCurrentRoom_DungeonUnknownDirection_RejectsWithoutMoving(string direction)
    {
        var session = CreateDungeonNavigationSession();
        var original = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session, original);

        var error = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.ChangeCurrentRoom(session, direction));

        Assert.AreEqual($"No room found in direction: {direction}", error.Message);
        Assert.AreSame(original, session.Player.CurrentRoom);

        AssertDungeonMonsterPresent(session, original, monster);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonDisconnectedDirection_RejectsWithoutMoving()
    {
        var session = CreateDungeonNavigationSession();
        var original = session.Player.CurrentRoom!;
        original.North = null;

        var error =
            Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));

        Assert.AreEqual("No room found in direction: North", error.Message);
        Assert.AreSame(original, session.Player.CurrentRoom);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonNoCurrentRoom_RejectsWithoutChangingDungeon()
    {
        var session = CreateDungeonNavigationSession();
        var dungeon = session.Dungeon;
        var entrance = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session, entrance);

        session.Player.CurrentRoom = null;

        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));

        Assert.IsNull(session.Player.CurrentRoom);
        Assert.AreSame(dungeon, session.Dungeon);

        AssertDungeonMonsterPresent(session, entrance, monster);
    }

    [TestMethod]
    [DataRow("North", "South")]
    [DataRow("South", "North")]
    [DataRow("East", "West")]
    [DataRow("West", "East")]
    public void ChangeCurrentRoom_DungeonRoundTrip_ReturnsToOriginalRoom(string outbound, string inbound)
    {
        var session = CreateDungeonNavigationSession();
        var original = session.Player.CurrentRoom!;
        var destination = original.GetConnections()[outbound];

        Assert.IsTrue(_service.ChangeCurrentRoom(session, outbound));
        Assert.AreSame(destination, session.Player.CurrentRoom);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, inbound));
        Assert.AreSame(original, session.Player.CurrentRoom);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonMultipleMovements_UsesCurrentRoomConnections()
    {
        var session = CreateDungeonNavigationSession();

        var entrance = session.Player.CurrentRoom!;
        var north = entrance.North!;
        var chamber = new Room("Hidden Chamber", "A chamber east of the north room.");

        north.East = chamber;
        chamber.West = north;

        session.Dungeon.Rooms.Add(chamber);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));
        Assert.AreSame(north, session.Player.CurrentRoom);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "East"));
        Assert.AreSame(chamber, session.Player.CurrentRoom);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "West"));
        Assert.AreSame(north, session.Player.CurrentRoom);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));
        Assert.AreSame(entrance, session.Player.CurrentRoom);
    }

    #endregion

    #region Dungeon navigation state isolation

    [TestMethod]
    public void ChangeCurrentRoom_DungeonMovement_PreservesPlayerState()
    {
        var session = CreateDungeonNavigationSession();
        var player = session.Player;

        var inventory = player.Inventory;
        var archetype = player.Archetype;
        var level = player.Level;
        var health = player.CurrentHealth;
        var maxHealth = player.MaxHealth;
        var gold = inventory.Gold;
        var status = session.Status;

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(inventory, player.Inventory);
        Assert.AreSame(archetype, player.Archetype);

        Assert.AreEqual(level, player.Level);
        Assert.AreEqual(health, player.CurrentHealth);
        Assert.AreEqual(maxHealth, player.MaxHealth);
        Assert.AreEqual(gold, player.Inventory.Gold);
        Assert.AreEqual(status, session.Status);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonMovement_PreservesDungeonConfiguration()
    {
        var session = CreateDungeonNavigationSession(level: 15);
        var dungeon = session.Dungeon;

        var level = dungeon.Level;
        var size = dungeon.Size;
        var balance = dungeon.Balance;
        var mythos = dungeon.Mythos;
        var family = dungeon.Family;

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(dungeon, session.Dungeon);
        Assert.AreEqual(level, dungeon.Level);
        Assert.AreEqual(size, dungeon.Size);
        Assert.AreEqual(balance, dungeon.Balance);
        Assert.AreEqual(mythos, dungeon.Mythos);
        Assert.AreEqual(family, dungeon.Family);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonMovement_PreservesRoomCollectionsAndConnections()
    {
        var session = CreateDungeonNavigationSession();
        var dungeon = session.Dungeon;

        var rooms = dungeon.Rooms.ToArray();
        var connections = rooms.ToDictionary(room => room, room => room.GetConnections());

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreEqual(rooms.Length, dungeon.Rooms.Count);

        for (var i = 0; i < rooms.Length; i++)
        {
            Assert.AreSame(rooms[i], dungeon.Rooms[i]);

            var originalConnections = connections[rooms[i]];
            var currentConnections = rooms[i].GetConnections();

            Assert.AreEqual(originalConnections.Count, currentConnections.Count);

            foreach (var connection in originalConnections)
            {
                Assert.IsTrue(currentConnections.TryGetValue(connection.Key, out var destination));
                Assert.AreSame(connection.Value, destination);
            }
        }
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonReturningToEntrance_DoesNotRefreshMerchantStock()
    {
        var session = CreateDungeonNavigationSession();
        var entrance = session.Player.CurrentRoom!;
        var merchant = session.Dungeon.Merchant;

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));
        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));

        Assert.AreSame(entrance, session.Player.CurrentRoom);
        Assert.AreSame(merchant, session.Dungeon.Merchant);

        _itemFactoryMock.Verify(
            factory => factory.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonNavigation_DoesNotAffectAnotherSession()
    {
        var first = CreateDungeonNavigationSession();
        var second = CreateDungeonNavigationSession();

        var firstDestination = first.Player.CurrentRoom!.North;
        var secondOrigin = second.Player.CurrentRoom;

        Assert.IsTrue(_service.ChangeCurrentRoom(first, "North"));

        Assert.AreSame(firstDestination, first.Player.CurrentRoom);
        Assert.AreSame(secondOrigin, second.Player.CurrentRoom);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonNavigation_DoesNotAffectAdventureSession()
    {
        var adventure = CreateNavigationSession();
        var dungeon = CreateDungeonNavigationSession();

        var adventureOrigin = adventure.Player.CurrentRoom!;
        var adventureMonster = AddMonster(adventure, adventureOrigin);

        Assert.IsTrue(_service.ChangeCurrentRoom(dungeon, "North"));

        Assert.AreSame(adventureOrigin, adventure.Player.CurrentRoom);
        AssertPresent(adventure, adventureOrigin, adventureMonster);

        // Confirm that Adventure still performs its existing cleanup.
        Assert.IsTrue(_service.ChangeCurrentRoom(adventure, "North"));

        AssertRemoved(adventure, adventureOrigin, adventureMonster);
    }

    #endregion

    #region Dungeon monster preservation

    [TestMethod]
    public void ChangeCurrentRoom_DungeonEnteringRoomWithLivingMonsters_AllowsMovement()
    {
        var session = CreateDungeonNavigationSession();
        var destination = session.Player.CurrentRoom!.North!;

        var monster = AddDungeonMonster(session, destination, health: 50,
            ingredientsLooted: false, treasureLooted: false);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(destination, session.Player.CurrentRoom);

        AssertDungeonMonsterPresent(session, destination, monster);
        Assert.AreEqual(50, monster.CurrentHealth);
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonLeavingRoomWithLivingMonsters_AllowsMovement()
    {
        var session = CreateDungeonNavigationSession();

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        var original = session.Player.CurrentRoom!;
        var entrance = original.South!;

        var monster = AddDungeonMonster(session, original, health: 50,
            ingredientsLooted: false, treasureLooted: false);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));

        Assert.AreSame(entrance, session.Player.CurrentRoom);

        AssertDungeonMonsterPresent(session, original, monster);
        Assert.AreEqual(50, monster.CurrentHealth);
    }

    [TestMethod]
    [DataRow(0, true, true)]
    [DataRow(0, false, true)]
    [DataRow(0, true, false)]
    [DataRow(0, false, false)]
    [DataRow(30, false, false)]
    [DataRow(-5, true, true)]
    public void ChangeCurrentRoom_DungeonMovement_PreservesMonstersRegardlessOfLootState(
        int health, bool ingredientsLooted, bool treasureLooted)
    {
        var session = CreateDungeonNavigationSession();

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        var original = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session, original, health, ingredientsLooted, treasureLooted);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));

        AssertDungeonMonsterPresent(session, original, monster);

        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(ingredientsLooted, monster.IngredientsLooted);
        Assert.AreEqual(treasureLooted, monster.TreasureLooted);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ChangeCurrentRoom_DungeonMovement_PreservesDefeatedBoss(bool goldLooted)
    {
        var session = CreateDungeonNavigationSession();

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        var original = session.Player.CurrentRoom!;

        var boss = new BossMonster
        {
            Name = "Dungeon Boss",
            Level = 10,
            CurrentHealth = 0,
            IngredientsLooted = true,
            TreasureLooted = true,
            GoldLooted = goldLooted,
            Room = original
        };

        original.Monsters.Add(boss);
        session.Dungeon.Monsters.Add(boss);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));

        AssertDungeonMonsterPresent(session, original, boss);
        Assert.AreEqual(goldLooted, boss.GoldLooted);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonRoundTrip_PreservesMonstersInBothRooms()
    {
        var session = CreateDungeonNavigationSession();

        var original = session.Player.CurrentRoom!;
        var destination = original.North!;

        var first = AddDungeonMonster(session, original);
        var second = AddDungeonMonster(session, destination);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        AssertDungeonMonsterPresent(session, original, first);
        AssertDungeonMonsterPresent(session, destination, second);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));

        AssertDungeonMonsterPresent(session, original, first);
        AssertDungeonMonsterPresent(session, destination, second);

        Assert.AreEqual(2, session.Dungeon.Monsters.Count);
        Assert.AreEqual(1, original.Monsters.Count);
        Assert.AreEqual(1, destination.Monsters.Count);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonInvalidMovement_PreservesAllMonsterCollections()
    {
        var session = CreateDungeonNavigationSession();
        var original = session.Player.CurrentRoom!;
        var destination = original.North!;

        var first = AddDungeonMonster(session, original);
        var second = AddDungeonMonster(session, destination);

        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "Up"));

        Assert.AreSame(original, session.Player.CurrentRoom);

        AssertDungeonMonsterPresent(session, original, first);
        AssertDungeonMonsterPresent(session, destination, second);

        Assert.AreEqual(2, session.Dungeon.Monsters.Count);
    }

    #endregion

    #region Dungeon dead monster cleanup

    [TestMethod]
    public void CleanUpDeadMonsters_NullDungeonSession_ThrowsArgumentNullException()
    {
        var error = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.CleanUpDeadMonsters((DungeonSession)null!));

        Assert.AreEqual("session", error.ParamName);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonNoCurrentRoom_LeavesDungeonUntouched()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var dungeon = session.Dungeon;
        var entrance = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session, entrance);
        var otherMonster = AddDungeonMonster(session, entrance.North!);

        session.Player.CurrentRoom = null;

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        Assert.IsNull(session.Player.CurrentRoom);
        Assert.AreSame(dungeon, session.Dungeon);

        AssertDungeonMonsterPresent(session, entrance, monster);
        AssertDungeonMonsterPresent(session, entrance.North!, otherMonster);

        Assert.AreEqual(2, dungeon.Monsters.Count);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonEmptyRoom_DoesNotRemoveMonstersFromOtherRooms()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var entrance = session.Player.CurrentRoom!;

        var northMonster = AddDungeonMonster(session, entrance.North!);
        var southMonster = AddDungeonMonster(session, entrance.South!);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        Assert.AreEqual(0, entrance.Monsters.Count);
        Assert.AreEqual(2, session.Dungeon.Monsters.Count);

        AssertDungeonMonsterPresent(session, entrance.North!, northMonster);
        AssertDungeonMonsterPresent(session, entrance.South!, southMonster);

        Assert.AreSame(entrance, session.Player.CurrentRoom);
    }

    [TestMethod]
    [DataRow(false, 0, true, true, true)]
    [DataRow(false, -5, true, true, true)]
    [DataRow(false, 1, true, true, false)]
    [DataRow(false, 50, false, false, false)]
    [DataRow(false, 0, false, true, false)]
    [DataRow(false, 0, true, false, false)]
    [DataRow(false, 0, false, false, false)]
    [DataRow(true, 0, true, true, true)]
    [DataRow(true, -5, true, true, true)]
    [DataRow(true, 1, true, true, false)]
    [DataRow(true, 50, false, false, false)]
    [DataRow(true, 0, false, true, false)]
    [DataRow(true, 0, true, false, false)]
    [DataRow(true, 0, false, false, false)]
    public void CleanUpDeadMonsters_DungeonRegularOrElite_RequiresDefeatAndBothLootFlags(
        bool elite, int health, bool ingredientsLooted, bool treasureLooted, bool shouldRemove)
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        Monster monster = elite ? new EliteMonster() : new Monster();

        monster.Name = elite ? "Dungeon Elite" : "Dungeon Goblin";
        monster.CurrentHealth = health;
        monster.IngredientsLooted = ingredientsLooted;
        monster.TreasureLooted = treasureLooted;

        AddToDungeonCollections(session, room, monster);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        if (shouldRemove)
        {
            AssertDungeonMonsterRemoved(session, room, monster);

            Assert.AreEqual(0, room.Monsters.Count);
            Assert.AreEqual(0, session.Dungeon.Monsters.Count);
        }
        else
        {
            AssertDungeonMonsterPresent(session, room, monster);

            Assert.AreEqual(1, room.Monsters.Count);
            Assert.AreEqual(1, session.Dungeon.Monsters.Count);
        }

        // Cleanup must not modify health or reward-processing flags.
        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(ingredientsLooted, monster.IngredientsLooted);
        Assert.AreEqual(treasureLooted, monster.TreasureLooted);

        Assert.AreSame(room, session.Player.CurrentRoom);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(0, true, true, true, true)]
    [DataRow(-5, true, true, true, true)]
    [DataRow(1, true, true, true, false)]
    [DataRow(50, false, false, false, false)]
    [DataRow(0, false, true, true, false)]
    [DataRow(0, true, false, true, false)]
    [DataRow(0, true, true, false, false)]
    [DataRow(0, false, false, true, false)]
    [DataRow(0, false, true, false, false)]
    [DataRow(0, true, false, false, false)]
    [DataRow(0, false, false, false, false)]
    public void CleanUpDeadMonsters_DungeonBoss_RequiresDefeatAndAllThreeLootFlags(
        int health, bool ingredientsLooted, bool treasureLooted, bool goldLooted, bool shouldRemove)
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var boss = new BossMonster
        {
            Name = "Dungeon Boss",
            Level = 10,
            CurrentHealth = health,
            IngredientsLooted = ingredientsLooted,
            TreasureLooted = treasureLooted,
            GoldLooted = goldLooted
        };

        AddToDungeonCollections(session, room, boss);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        if (shouldRemove)
        {
            AssertDungeonMonsterRemoved(session, room, boss);

            Assert.AreEqual(0, room.Monsters.Count);
            Assert.AreEqual(0, session.Dungeon.Monsters.Count);
        }
        else
        {
            AssertDungeonMonsterPresent(session, room, boss);

            Assert.AreEqual(1, room.Monsters.Count);
            Assert.AreEqual(1, session.Dungeon.Monsters.Count);
        }

        Assert.AreEqual(health, boss.CurrentHealth);
        Assert.AreEqual(ingredientsLooted, boss.IngredientsLooted);
        Assert.AreEqual(treasureLooted, boss.TreasureLooted);
        Assert.AreEqual(goldLooted, boss.GoldLooted);

        Assert.AreSame(room, session.Player.CurrentRoom);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonNoPhysicalTreasureButTreasureFlagPending_PreservesMonster()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session, room, treasureLooted: false);

        monster.Treasure = null;

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterPresent(session, room, monster);

        Assert.IsTrue(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted,
            "Cleanup must not process outstanding rewards.");
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonMixedEncounter_RemovesOnlyFullyLootedDefeatedMonsters()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var completed = AddDungeonMonster(session, room);
        var pendingIngredients = AddDungeonMonster(session, room, ingredientsLooted: false);
        var pendingTreasure = AddDungeonMonster(session, room, treasureLooted: false);

        var living = AddDungeonMonster(session, room, health: 50,
            ingredientsLooted: false, treasureLooted: false);

        var completedElite = new EliteMonster
        {
            Name = "Defeated Elite",
            CurrentHealth = 0,
            IngredientsLooted = true,
            TreasureLooted = true
        };

        var pendingBoss = new BossMonster
        {
            Name = "Boss With Outstanding Gold",
            Level = 10,
            CurrentHealth = 0,
            IngredientsLooted = true,
            TreasureLooted = true,
            GoldLooted = false
        };

        var completedBoss = new BossMonster
        {
            Name = "Fully Looted Boss",
            Level = 10,
            CurrentHealth = 0,
            IngredientsLooted = true,
            TreasureLooted = true,
            GoldLooted = true
        };

        AddToDungeonCollections(session, room, completedElite);
        AddToDungeonCollections(session, room, pendingBoss);
        AddToDungeonCollections(session, room, completedBoss);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, completed);
        AssertDungeonMonsterRemoved(session, room, completedElite);
        AssertDungeonMonsterRemoved(session, room, completedBoss);

        AssertDungeonMonsterPresent(session, room, pendingIngredients);
        AssertDungeonMonsterPresent(session, room, pendingTreasure);
        AssertDungeonMonsterPresent(session, room, living);
        AssertDungeonMonsterPresent(session, room, pendingBoss);

        Assert.AreEqual(4, room.Monsters.Count);
        Assert.AreEqual(4, session.Dungeon.Monsters.Count);

        Assert.AreEqual(50, living.CurrentHealth);
        Assert.IsFalse(pendingBoss.GoldLooted);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonDuplicateReferences_RemovesAllOccurrences()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session, room);

        room.Monsters.Add(monster);
        room.Monsters.Add(monster);

        session.Dungeon.Monsters.Add(monster);
        session.Dungeon.Monsters.Add(monster);

        Assert.AreEqual(3, room.Monsters.Count);
        Assert.AreEqual(3, session.Dungeon.Monsters.Count);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, monster);

        Assert.AreEqual(0, room.Monsters.Count);
        Assert.AreEqual(0, session.Dungeon.Monsters.Count);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonDistinctMonstersWithSameId_RemovesOnlyEligibleInstance()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var completed = AddDungeonMonster(session, room);
        var retained = AddDungeonMonster(session, room, ingredientsLooted: false);

        completed.Id = retained.Id = 17;
        completed.Name = retained.Name = "Identical Monster";

        Assert.AreNotSame(completed, retained);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, completed);
        AssertDungeonMonsterPresent(session, room, retained);

        Assert.AreSame(retained, room.Monsters.Single());
        Assert.AreSame(retained, session.Dungeon.Monsters.Single());
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonRoomOnlyReference_RemovesMonsterFromRoom()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session, room);

        session.Dungeon.Monsters.Clear();

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, monster);

        Assert.AreEqual(0, room.Monsters.Count);
        Assert.AreEqual(0, session.Dungeon.Monsters.Count);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonOnlyReference_PreservesMonsterOutsideCurrentRoomCollection()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session, room);

        room.Monsters.Clear();

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        Assert.AreEqual(0, room.Monsters.Count);
        Assert.AreEqual(1, session.Dungeon.Monsters.Count);

        Assert.AreSame(monster, session.Dungeon.Monsters.Single());
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonRepeatedCalls_AreIdempotent()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var completed = AddDungeonMonster(session, room);

        var retained = AddDungeonMonster(session, room, health: 50,
            ingredientsLooted: false, treasureLooted: false);

        // Act
        _service.CleanUpDeadMonsters(session);
        _service.CleanUpDeadMonsters(session);
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, completed);
        AssertDungeonMonsterPresent(session, room, retained);

        Assert.AreEqual(1, room.Monsters.Count);
        Assert.AreEqual(1, session.Dungeon.Monsters.Count);

        Assert.AreEqual(50, retained.CurrentHealth);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonPendingRewardsCompletedBetweenCalls_RemovesOnlyWhenEligible()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session, room,
            ingredientsLooted: false, treasureLooted: false);

        // Act - neither reward has been processed.
        _service.CleanUpDeadMonsters(session);

        AssertDungeonMonsterPresent(session, room, monster);

        // Act - only ingredients have been processed.
        monster.IngredientsLooted = true;

        _service.CleanUpDeadMonsters(session);

        AssertDungeonMonsterPresent(session, room, monster);

        // Act - all rewards have now been processed.
        monster.TreasureLooted = true;

        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, monster);

        Assert.AreEqual(0, room.Monsters.Count);
        Assert.AreEqual(0, session.Dungeon.Monsters.Count);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonBossGoldProcessedBetweenCalls_RemovesOnlyAfterGoldLooted()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var boss = new BossMonster
        {
            Name = "Dungeon Boss",
            Level = 10,
            CurrentHealth = 0,
            IngredientsLooted = true,
            TreasureLooted = true,
            GoldLooted = false
        };

        AddToDungeonCollections(session, room, boss);

        // Act - gold has not yet been processed.
        _service.CleanUpDeadMonsters(session);

        AssertDungeonMonsterPresent(session, room, boss);

        // Act - gold reward is now finished.
        boss.GoldLooted = true;

        _service.CleanUpDeadMonsters(session);

        AssertDungeonMonsterRemoved(session, room, boss);

        // Repeated cleanup must remain harmless.
        _service.CleanUpDeadMonsters(session);

        Assert.AreEqual(0, room.Monsters.Count);
        Assert.AreEqual(0, session.Dungeon.Monsters.Count);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonOnlyCleansCurrentRoom()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();

        var entrance = session.Player.CurrentRoom!;
        var north = entrance.North!;
        var south = entrance.South!;

        var entranceMonster = AddDungeonMonster(session, entrance);
        var northMonster = AddDungeonMonster(session, north);
        var southMonster = AddDungeonMonster(session, south);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, entrance, entranceMonster);

        AssertDungeonMonsterPresent(session, north, northMonster);
        AssertDungeonMonsterPresent(session, south, southMonster);

        Assert.AreEqual(0, entrance.Monsters.Count);
        Assert.AreEqual(1, north.Monsters.Count);
        Assert.AreEqual(1, south.Monsters.Count);
        Assert.AreEqual(2, session.Dungeon.Monsters.Count);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonAfterMovement_CleansNewCurrentRoom()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();

        var entrance = session.Player.CurrentRoom!;
        var north = entrance.North!;

        var entranceMonster = AddDungeonMonster(session, entrance);
        var northMonster = AddDungeonMonster(session, north);

        // Clean the entrance.
        _service.CleanUpDeadMonsters(session);

        AssertDungeonMonsterRemoved(session, entrance, entranceMonster);
        AssertDungeonMonsterPresent(session, north, northMonster);

        // Navigation does not automatically clean dungeon monsters.
        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        AssertDungeonMonsterPresent(session, north, northMonster);

        // Act - explicitly clean the new room.
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, north, northMonster);

        Assert.AreSame(north, session.Player.CurrentRoom);
        Assert.AreEqual(0, session.Dungeon.Monsters.Count);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonSameMonsterIdInDifferentRooms_PreservesOtherRoomInstance()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();

        var entrance = session.Player.CurrentRoom!;
        var north = entrance.North!;

        var first = AddDungeonMonster(session, entrance);
        var second = AddDungeonMonster(session, north);

        first.Id = second.Id = 42;
        first.Name = second.Name = "Identical Dungeon Monster";

        Assert.AreNotSame(first, second);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, entrance, first);
        AssertDungeonMonsterPresent(session, north, second);

        Assert.AreSame(second, session.Dungeon.Monsters.Single());
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonPreservesRelativeOrderOfRemainingMonsters()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var room = session.Player.CurrentRoom!;

        var first = AddDungeonMonster(session, room, health: 30);
        var completedFirst = AddDungeonMonster(session, room);
        var second = AddDungeonMonster(session, room, ingredientsLooted: false);
        var completedSecond = AddDungeonMonster(session, room);
        var third = AddDungeonMonster(session, room, health: 50);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, completedFirst);
        AssertDungeonMonsterRemoved(session, room, completedSecond);

        Assert.AreEqual(3, room.Monsters.Count);
        Assert.AreEqual(3, session.Dungeon.Monsters.Count);

        Assert.AreSame(first, room.Monsters[0]);
        Assert.AreSame(second, room.Monsters[1]);
        Assert.AreSame(third, room.Monsters[2]);

        Assert.AreSame(first, session.Dungeon.Monsters[0]);
        Assert.AreSame(second, session.Dungeon.Monsters[1]);
        Assert.AreSame(third, session.Dungeon.Monsters[2]);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonPreservesPlayerState()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();
        var player = session.Player;
        var room = player.CurrentRoom!;

        var monster = AddDungeonMonster(session, room);

        var inventory = player.Inventory;
        var archetype = player.Archetype;
        var level = player.Level;
        var health = player.CurrentHealth;
        var maxHealth = player.MaxHealth;
        var gold = inventory.Gold;
        var capacity = inventory.Capacity;
        var items = inventory.Items.ToArray();
        var ingredients = inventory.Ingredients.ToArray();
        var runes = inventory.Runes.ToArray();

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, monster);

        Assert.AreSame(inventory, player.Inventory);
        Assert.AreSame(archetype, player.Archetype);
        Assert.AreSame(room, player.CurrentRoom);

        Assert.AreEqual(level, player.Level);
        Assert.AreEqual(health, player.CurrentHealth);
        Assert.AreEqual(maxHealth, player.MaxHealth);
        Assert.AreEqual(gold, inventory.Gold);
        Assert.AreEqual(capacity, inventory.Capacity);

        CollectionAssert.AreEqual(items, inventory.Items.ToArray());
        CollectionAssert.AreEqual(ingredients, inventory.Ingredients.ToArray());
        CollectionAssert.AreEqual(runes, inventory.Runes.ToArray());

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonFinalMonsterRemoved_DoesNotCompleteSession()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();

        session.Initialize();

        var room = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session, room);

        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        var originalNotice = session.DungeonCompletionNotice;
        var originalLevel = session.Player.Level;
        var originalGold = session.Player.Inventory.Gold;

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, monster);

        Assert.AreEqual(0, session.Dungeon.Monsters.Count);
        Assert.IsTrue(session.IsDungeonCleared);

        // DungeonService owns notification and completion.
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        Assert.AreEqual(originalNotice, session.DungeonCompletionNotice);

        Assert.AreEqual(originalLevel, session.Player.Level);
        Assert.AreEqual(originalGold, session.Player.Inventory.Gold);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonPreservesConfigurationAndMerchant()
    {
        // Arrange
        var session = CreateDungeonNavigationSession(level: 15);

        var dungeon = session.Dungeon;
        var room = session.Player.CurrentRoom!;
        var merchant = dungeon.Merchant;

        var level = dungeon.Level;
        var size = dungeon.Size;
        var balance = dungeon.Balance;
        var mythos = dungeon.Mythos;
        var family = dungeon.Family;

        var rooms = dungeon.Rooms.ToArray();

        var monster = AddDungeonMonster(session, room);

        // Act
        _service.CleanUpDeadMonsters(session);

        // Assert
        AssertDungeonMonsterRemoved(session, room, monster);

        Assert.AreSame(dungeon, session.Dungeon);
        Assert.AreSame(merchant, dungeon.Merchant);

        Assert.AreEqual(level, dungeon.Level);
        Assert.AreEqual(size, dungeon.Size);
        Assert.AreEqual(balance, dungeon.Balance);
        Assert.AreEqual(mythos, dungeon.Mythos);
        Assert.AreEqual(family, dungeon.Family);

        CollectionAssert.AreEqual(rooms, dungeon.Rooms.ToArray());

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonDoesNotAffectAnotherDungeonSession()
    {
        // Arrange
        var first = CreateDungeonNavigationSession();
        var second = CreateDungeonNavigationSession();

        var firstRoom = first.Player.CurrentRoom!;
        var secondRoom = second.Player.CurrentRoom!;

        var firstMonster = AddDungeonMonster(first, firstRoom);
        var secondMonster = AddDungeonMonster(second, secondRoom);

        // Give both monsters the same persisted identity.
        firstMonster.Id = secondMonster.Id = 17;

        // Act
        _service.CleanUpDeadMonsters(first);

        // Assert
        AssertDungeonMonsterRemoved(first, firstRoom, firstMonster);
        AssertDungeonMonsterPresent(second, secondRoom, secondMonster);

        Assert.AreEqual(0, first.Dungeon.Monsters.Count);
        Assert.AreEqual(1, second.Dungeon.Monsters.Count);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonDoesNotAffectAdventureSession()
    {
        // Arrange
        var dungeon = CreateDungeonNavigationSession();
        var adventure = CreateNavigationSession();

        var dungeonRoom = dungeon.Player.CurrentRoom!;
        var adventureRoom = adventure.Player.CurrentRoom!;

        var dungeonMonster = AddDungeonMonster(dungeon, dungeonRoom);
        var adventureMonster = AddMonster(adventure, adventureRoom);

        // Act - clean only the dungeon.
        _service.CleanUpDeadMonsters(dungeon);

        AssertDungeonMonsterRemoved(dungeon, dungeonRoom, dungeonMonster);
        AssertPresent(adventure, adventureRoom, adventureMonster);

        // Confirm that the shared implementation still works for Adventure.
        _service.CleanUpDeadMonsters(adventure);

        // Assert
        AssertRemoved(adventure, adventureRoom, adventureMonster);

        Assert.AreEqual(0, dungeon.Dungeon.Monsters.Count);
        Assert.AreEqual(0, adventure.CurrentFloor.Monsters.Count);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonMonsterCollectionThrows_PropagatesOriginalException()
    {
        // Arrange
        var session = CreateDungeonNavigationSession();

        var originalRoom = session.Player.CurrentRoom!;
        var retainedMonster = AddDungeonMonster(session, originalRoom);

        var room = new Mock<Room>("Invalid Room", "Monster collection unavailable.")
        {
            CallBase = true
        };

        var error = new InvalidOperationException("Monster collection unavailable.");

        room.SetupGet(r => r.Monsters).Throws(error);

        session.Player.CurrentRoom = room.Object;
        session.Dungeon.Rooms.Add(room.Object);

        var status = session.Status;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.CleanUpDeadMonsters(session));

        // Assert
        Assert.AreSame(error, exception);
        Assert.AreSame(room.Object, session.Player.CurrentRoom);
        Assert.AreEqual(status, session.Status);

        AssertDungeonMonsterPresent(session, originalRoom, retainedMonster);

        Assert.AreEqual(1, session.Dungeon.Monsters.Count);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    #endregion

    #region Boss room navigation

    private (DungeonSession Session, Room Origin, BossRoom Chamber, BossMonster Boss)
        CreateBossRoomNavigationSession()
    {
        var session = CreateDungeonNavigationSession();
        var entrance = session.Player.CurrentRoom!;
        var origin = entrance.North!;

        var chamber = new BossRoom("Olympian Chamber", "A powerful creature awaits.")
        {
            Mythos = MythosType.Olympian
        };

        origin.North = chamber;
        chamber.South = origin;

        session.Dungeon.Rooms.Add(chamber);

        var boss = new BossMonster
        {
            Name = "Olympian Boss",
            Level = 10,
            CurrentHealth = 100
        };

        AddToDungeonCollections(session, chamber, boss);

        origin.Visit();
        session.Player.CurrentRoom = origin;

        return (session, origin, chamber, boss);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ChangeCurrentRoom_DungeonBossRoomWithLivingNonBossMonster_Throws(bool elite)
    {
        var (session, origin, chamber, boss) = CreateBossRoomNavigationSession();

        var otherRoom = session.Dungeon.GetEntrance().South!;

        Monster monster = elite ? new EliteMonster() : new Monster();

        monster.Name = "Remaining Monster";
        monster.CurrentHealth = 50;

        AddToDungeonCollections(session, otherRoom, monster);

        Assert.ThrowsException<BossRoomMovementException>(() =>
            _service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(origin, session.Player.CurrentRoom);
        Assert.IsFalse(chamber.Visited());
        Assert.IsTrue(origin.Visited());

        AssertDungeonMonsterPresent(session, chamber, boss);
        AssertDungeonMonsterPresent(session, otherRoom, monster);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonBossRoomWithOnlyBossAlive_AllowsEntry()
    {
        var (session, origin, chamber, boss) = CreateBossRoomNavigationSession();

        Assert.IsFalse(chamber.Visited());

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(chamber, session.Player.CurrentRoom);
        Assert.IsTrue(chamber.Visited());
        Assert.IsTrue(origin.Visited());

        AssertDungeonMonsterPresent(session, chamber, boss);
        Assert.AreEqual(100, boss.CurrentHealth);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(0, false, false)]
    [DataRow(0, true, false)]
    [DataRow(0, false, true)]
    [DataRow(0, true, true)]
    [DataRow(-5, false, false)]
    public void ChangeCurrentRoom_DungeonBossRoomWithDefeatedMonsters_AllowsEntry(
        int health, bool ingredientsLooted, bool treasureLooted)
    {
        var (session, _, chamber, boss) = CreateBossRoomNavigationSession();

        var otherRoom = session.Dungeon.GetEntrance().South!;

        var monster = AddDungeonMonster(
            session, otherRoom, health, ingredientsLooted, treasureLooted);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(chamber, session.Player.CurrentRoom);
        Assert.IsTrue(chamber.Visited());

        AssertDungeonMonsterPresent(session, chamber, boss);
        AssertDungeonMonsterPresent(session, otherRoom, monster);

        Assert.AreEqual(health, monster.CurrentHealth);
        Assert.AreEqual(ingredientsLooted, monster.IngredientsLooted);
        Assert.AreEqual(treasureLooted, monster.TreasureLooted);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonBossRoomWithDefeatedElite_AllowsEntry()
    {
        var (session, _, chamber, _) = CreateBossRoomNavigationSession();

        var otherRoom = session.Dungeon.GetEntrance().South!;

        var elite = new EliteMonster
        {
            Name = "Defeated Elite",
            CurrentHealth = 0,
            IngredientsLooted = false,
            TreasureLooted = false
        };

        AddToDungeonCollections(session, otherRoom, elite);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(chamber, session.Player.CurrentRoom);
        Assert.IsTrue(chamber.Visited());

        AssertDungeonMonsterPresent(session, otherRoom, elite);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonBossRoomEntryDenied_PreservesPlayerState()
    {
        var (session, origin, chamber, _) = CreateBossRoomNavigationSession();

        var player = session.Player;
        var inventory = player.Inventory;
        var health = player.CurrentHealth;
        var gold = inventory.Gold;
        var level = player.Level;
        var status = session.Status;

        AddDungeonMonster(session, origin, health: 50);

        Assert.ThrowsException<BossRoomMovementException>(() =>
            _service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(origin, player.CurrentRoom);
        Assert.AreSame(inventory, player.Inventory);

        Assert.AreEqual(health, player.CurrentHealth);
        Assert.AreEqual(gold, inventory.Gold);
        Assert.AreEqual(level, player.Level);
        Assert.AreEqual(status, session.Status);

        Assert.IsFalse(chamber.Visited());

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonBossRoomEntryDenied_DoesNotCleanUpDefeatedMonsters()
    {
        var (session, origin, chamber, _) = CreateBossRoomNavigationSession();

        var completed = AddDungeonMonster(session, origin);
        var living = AddDungeonMonster(session, origin, health: 50);

        Assert.ThrowsException<BossRoomMovementException>(() =>
            _service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(origin, session.Player.CurrentRoom);
        Assert.IsFalse(chamber.Visited());

        AssertDungeonMonsterPresent(session, origin, completed);
        AssertDungeonMonsterPresent(session, origin, living);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonLastNonBossMonsterDefeated_AllowsPreviouslyBlockedEntry()
    {
        var (session, origin, chamber, _) = CreateBossRoomNavigationSession();

        var monster = AddDungeonMonster(
            session, origin, health: 50,
            ingredientsLooted: false, treasureLooted: false);

        Assert.ThrowsException<BossRoomMovementException>(() =>
            _service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(origin, session.Player.CurrentRoom);
        Assert.IsFalse(chamber.Visited());

        monster.CurrentHealth = 0;

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(chamber, session.Player.CurrentRoom);
        Assert.IsTrue(chamber.Visited());

        // The defeated monster does not need to be looted first.
        AssertDungeonMonsterPresent(session, origin, monster);

        _itemFactoryMock.VerifyNoOtherCalls();
        _randomProvider.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonBossRoomRoundTrip_AllowsLeavingAndReentering()
    {
        var (session, origin, chamber, boss) = CreateBossRoomNavigationSession();

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));
        Assert.AreSame(chamber, session.Player.CurrentRoom);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));
        Assert.AreSame(origin, session.Player.CurrentRoom);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));
        Assert.AreSame(chamber, session.Player.CurrentRoom);

        Assert.IsTrue(chamber.Visited());
        AssertDungeonMonsterPresent(session, chamber, boss);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonOrdinaryRoomWithLivingMonsters_DoesNotApplyBossRestriction()
    {
        var (session, _, _, _) = CreateBossRoomNavigationSession();

        var entrance = session.Dungeon.GetEntrance();

        var monster = AddDungeonMonster(session, entrance, health: 50);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));

        Assert.AreSame(entrance, session.Player.CurrentRoom);
        AssertDungeonMonsterPresent(session, entrance, monster);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonBossRoomWithNoRemainingMonsters_AllowsEntry()
    {
        var (session, _, chamber, boss) = CreateBossRoomNavigationSession();

        chamber.Monsters.Remove(boss);
        session.Dungeon.Monsters.Remove(boss);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(chamber, session.Player.CurrentRoom);
        Assert.IsTrue(chamber.Visited());
        Assert.AreEqual(0, chamber.Monsters.Count);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonBossRoomEntryDenied_LogsRejection()
    {
        var (session, origin, _, _) = CreateBossRoomNavigationSession();

        AddDungeonMonster(session, origin, health: 50);

        Assert.ThrowsException<BossRoomMovementException>(() =>
            _service.ChangeCurrentRoom(session, "North"));

        _loggerMock.Verify(logger => logger.Log(
            LogLevel.Debug,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, _) =>
                state.ToString()!.Contains("Boss room entry denied") &&
                state.ToString()!.Contains("Living non-boss monsters remain")),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    #endregion
}