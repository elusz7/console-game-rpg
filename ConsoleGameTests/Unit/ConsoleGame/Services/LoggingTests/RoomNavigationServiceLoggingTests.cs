using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class RoomNavigationServiceLoggingTests
{
    private readonly Mock<IItemFactory> _itemFactoryMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private readonly Mock<ILogger<RoomNavigationService>> _loggerMock = new();
    private RoomNavigationService _service = null!;

    private const string NavigationAttempt = "Player {PlayerName} requested room navigation";
    private const string Rejection = "Room navigation rejected";
    private const string Resolved = "Resolved room navigation destination";
    private const string Movement = "Player {PlayerName} moved from room";
    private const string CleanupStart = "Starting dead monster cleanup";
    private const string CleanupSkipped = "Skipping dead monster cleanup";
    private const string NoEligible = "No defeated monsters eligible for cleanup";
    private const string Removal = "Cleaned up fully looted monster";
    private const string CleanupComplete = "Completed dead monster cleanup";

    [TestInitialize]
    public void Setup()
    {
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        _service = new RoomNavigationService(_loggerMock.Object);
    }

    private GameSession CreateSession(bool connected = true)
    {
        var player = new Player { Name = "Test Player", Archetype = new Archetype { Name = "Warrior", HealthBase = 10, ArchetypeType = ModelEnums.ArchetypeType.Martial } };
        player.Initialize();
        var entrance = new Room("Entrance", "The entrance.");
        var destination = new Room("North Room", "A room to the north.");
        if (connected)
            entrance.North = destination;
        var floor = new Floor(_itemFactoryMock.Object, _randomProviderMock.Object) { Rooms = [entrance, destination], Level = 1 };
        player.CurrentRoom = entrance;
        return new GameSession(player, floor, false);
    }

    private static Monster AddMonster(GameSession session, string name = "Goblin", int health = 0, bool ingredientsLooted = true, bool treasureLooted = true, Room? room = null)
    {
        var monster = new Monster { Name = name, CurrentHealth = health, IngredientsLooted = ingredientsLooted, TreasureLooted = treasureLooted };
        AddToCollections(session, monster, room ?? session.Player.CurrentRoom!);
        return monster;
    }

    private static BossMonster AddBoss(GameSession session, bool goldLooted)
    {
        var boss = new BossMonster { Name = "Boss", Level = 10, CurrentHealth = 0, IngredientsLooted = true, TreasureLooted = true, GoldLooted = goldLooted };
        AddToCollections(session, boss, session.Player.CurrentRoom!);
        return boss;
    }

    private static void AddToCollections(GameSession session, Monster monster, Room room)
    {
        room.Monsters.Add(monster);
        session.CurrentFloor.Monsters.Add(monster);
    }

    private static void AssertPresent(GameSession session, Room room, IMonster monster)
    {
        Assert.IsTrue(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsTrue(session.CurrentFloor.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private static void AssertRemoved(GameSession session, Room room, IMonster monster)
    {
        Assert.IsFalse(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(session.CurrentFloor.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private static bool MatchesLog(object state, string prefix, (string Key, object? Value)[] properties)
    {
        if (state is not IEnumerable<KeyValuePair<string, object?>> values)
            return false;
        var entries = values.ToList();
        return entries.Any(e => e is { Key: "{OriginalFormat}", Value: string template } && template.StartsWith(prefix, StringComparison.Ordinal)) && properties.All(p => entries.Any(e => e.Key == p.Key && Equals(e.Value, p.Value)));
    }

    private void AssertLog(LogLevel level, string prefix, Times times, params (string Key, object? Value)[] properties)
    {
        _loggerMock.Verify(l => l.Log(level, It.IsAny<EventId>(), It.Is<It.IsAnyType>((state, type) => MatchesLog(state, prefix, properties)), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), times);
    }

    private void AssertNoLogging() => _loggerMock.Verify(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never());

    private void AssertNoCleanup()
    {
        AssertLog(LogLevel.Trace, CleanupStart, Times.Never());
        AssertLog(LogLevel.Trace, CleanupSkipped, Times.Never());
        AssertLog(LogLevel.Trace, NoEligible, Times.Never());
        AssertLog(LogLevel.Trace, Removal, Times.Never());
        AssertLog(LogLevel.Debug, CleanupComplete, Times.Never());
    }

    private void AssertNoEligible(GameSession session)
    {
        AssertLog(LogLevel.Trace, NoEligible, Times.Once(), ("RoomName", session.Player.CurrentRoom!.Name), ("FloorLevel", 1));
        AssertLog(LogLevel.Trace, Removal, Times.Never());
        AssertLog(LogLevel.Debug, CleanupComplete, Times.Never());
    }

    private void AssertSummary(int unique, int roomCount, int floorCount)
    {
        AssertLog(LogLevel.Debug, CleanupComplete, Times.Once(), ("RoomName", "Entrance"), ("FloorLevel", 1), ("MonsterCount", unique), ("RoomRemovalCount", roomCount), ("FloorRemovalCount", floorCount));
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new RoomNavigationService(null!));
        Assert.AreEqual("logger", exception.ParamName);
    }

    [TestMethod]
    public void ChangeCurrentRoom_NullSession_DoesNotLogNavigation()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.ChangeCurrentRoom(null!, "North"));
        AssertNoLogging();
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void ChangeCurrentRoom_InvalidDirection_DoesNotLogNavigation(string? direction)
    {
        var session = CreateSession();
        var original = session.Player.CurrentRoom;
        if (direction is null)
            Assert.ThrowsException<ArgumentNullException>(() => _service.ChangeCurrentRoom(session, direction!));
        else
            Assert.ThrowsException<ArgumentException>(() => _service.ChangeCurrentRoom(session, direction));
        AssertNoLogging();
        Assert.AreSame(original, session.Player.CurrentRoom);
    }

    [TestMethod]
    public void ChangeCurrentRoom_ValidRequest_LogsNavigationAttempt()
    {
        var session = CreateSession();
        _service.ChangeCurrentRoom(session, "North");
        AssertLog(LogLevel.Debug, NavigationAttempt, Times.Once(), ("PlayerName", session.Player.Name), ("FloorLevel", 1), ("CurrentRoomName", "Entrance"), ("Direction", "North"));
    }

    [TestMethod]
    public void ChangeCurrentRoom_NoCurrentRoom_LogsRejection()
    {
        var session = CreateSession();
        session.Player.CurrentRoom = null;
        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));
        AssertLog(LogLevel.Debug, Rejection, Times.Once(), ("PlayerName", session.Player.Name), ("Direction", "North"), ("RoomName", null));
        AssertNoCleanup();
        AssertLog(LogLevel.Debug, Movement, Times.Never());
        Assert.IsNull(session.Player.CurrentRoom);
    }

    [TestMethod]
    public void ChangeCurrentRoom_NoConnectedRoom_LogsRejection()
    {
        var session = CreateSession(false);
        var original = session.Player.CurrentRoom;
        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));
        AssertLog(LogLevel.Debug, Rejection, Times.Once(), ("PlayerName", session.Player.Name), ("Direction", "North"), ("RoomName", "Entrance"));
        Assert.AreSame(original, session.Player.CurrentRoom);
    }

    [TestMethod]
    public void ChangeCurrentRoom_ValidDestination_LogsResolvedRoom()
    {
        var session = CreateSession();
        _service.ChangeCurrentRoom(session, "North");
        AssertLog(LogLevel.Trace, Resolved, Times.Once(), ("PlayerName", session.Player.Name), ("CurrentRoomName", "Entrance"), ("DestinationRoomName", "North Room"), ("Direction", "North"));
    }

    [TestMethod]
    public void ChangeCurrentRoom_Success_LogsRoomTransition()
    {
        var session = CreateSession();
        var destination = session.Player.CurrentRoom!.North;
        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));
        Assert.AreSame(destination, session.Player.CurrentRoom);
        AssertLog(LogLevel.Debug, Movement, Times.Once(), ("PlayerName", session.Player.Name), ("PreviousRoomName", "Entrance"), ("CurrentRoomName", "North Room"), ("FloorLevel", 1), ("Direction", "North"));
    }

    [TestMethod]
    public void ChangeCurrentRoom_InvalidDestination_DoesNotLogCleanupOrSuccess()
    {
        var session = CreateSession(false);
        var original = session.Player.CurrentRoom;
        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));
        AssertNoCleanup();
        AssertLog(LogLevel.Trace, Resolved, Times.Never());
        AssertLog(LogLevel.Debug, Movement, Times.Never());
        Assert.AreSame(original, session.Player.CurrentRoom);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_NullSession_DoesNotLogCleanup()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.CleanUpDeadMonsters(null!));
        AssertNoLogging();
    }

    [TestMethod]
    public void CleanUpDeadMonsters_NoCurrentRoom_LogsSkippedCleanup()
    {
        var session = CreateSession();
        session.Player.CurrentRoom = null;
        _service.CleanUpDeadMonsters(session);
        AssertLog(LogLevel.Trace, CleanupSkipped, Times.Once(), ("PlayerName", session.Player.Name));
        AssertLog(LogLevel.Trace, CleanupStart, Times.Never());
        AssertLog(LogLevel.Debug, CleanupComplete, Times.Never());
    }

    [TestMethod]
    public void CleanUpDeadMonsters_ValidRoom_LogsCleanupAttempt()
    {
        var session = CreateSession();
        AddMonster(session, "First");
        AddMonster(session, "Second", health: 30);
        _service.CleanUpDeadMonsters(session);
        AssertLog(LogLevel.Trace, CleanupStart, Times.Once(), ("FloorLevel", 1), ("RoomName", "Entrance"), ("MonsterCount", 2));
    }

    [TestMethod]
    public void CleanUpDeadMonsters_EmptyRoom_LogsNoEligibleMonsters()
    {
        var session = CreateSession();
        _service.CleanUpDeadMonsters(session);
        AssertNoEligible(session);
        AssertLog(LogLevel.Trace, CleanupStart, Times.Once(), ("MonsterCount", 0));
    }

    [TestMethod]
    public void CleanUpDeadMonsters_LivingMonster_LogsNoEligibleMonsters()
    {
        var session = CreateSession();
        var monster = AddMonster(session, health: 30);
        _service.CleanUpDeadMonsters(session);
        AssertNoEligible(session);
        AssertPresent(session, session.Player.CurrentRoom!, monster);
    }

    [DataTestMethod]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(false, false)]
    public void CleanUpDeadMonsters_PartiallyLootedMonster_LogsNoEligibleMonsters(bool ingredientsLooted, bool treasureLooted)
    {
        var session = CreateSession();
        var monster = AddMonster(session, ingredientsLooted: ingredientsLooted, treasureLooted: treasureLooted);
        _service.CleanUpDeadMonsters(session);
        AssertNoEligible(session);
        AssertPresent(session, session.Player.CurrentRoom!, monster);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_BossGoldNotLooted_LogsNoEligibleMonsters()
    {
        var session = CreateSession();
        var boss = AddBoss(session, false);
        _service.CleanUpDeadMonsters(session);
        AssertNoEligible(session);
        AssertPresent(session, session.Player.CurrentRoom!, boss);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_FullyLootedMonster_LogsRemoval()
    {
        var session = CreateSession();
        var monster = AddMonster(session);
        _service.CleanUpDeadMonsters(session);
        AssertLog(LogLevel.Trace, Removal, Times.Once(), ("MonsterName", monster.Name), ("RoomName", "Entrance"), ("FloorLevel", 1));
        AssertRemoved(session, session.Player.CurrentRoom!, monster);
        AssertSummary(1, 1, 1);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_FullyLootedBoss_LogsRemoval()
    {
        var session = CreateSession();
        var boss = AddBoss(session, true);
        _service.CleanUpDeadMonsters(session);
        AssertLog(LogLevel.Trace, Removal, Times.Once(), ("MonsterName", boss.Name), ("RoomName", "Entrance"), ("FloorLevel", 1));
        AssertRemoved(session, session.Player.CurrentRoom!, boss);
        AssertSummary(1, 1, 1);
    }

    [DataTestMethod]
    [DataRow(false, 2, 2)]
    [DataRow(true, 3, 4)]
    public void CleanUpDeadMonsters_MultipleEligibleMonsters_LogsCleanupSummary(bool duplicateReferences, int roomCount, int floorCount)
    {
        var session = CreateSession();
        var room = session.Player.CurrentRoom!;
        var first = AddMonster(session, "First");
        var second = AddMonster(session, "Second");
        var pending = AddMonster(session, "Pending", ingredientsLooted: false);
        if (duplicateReferences)
        {
            room.Monsters.Add(first);
            session.CurrentFloor.Monsters.Add(first);
            session.CurrentFloor.Monsters.Add(second);
        }
        _service.CleanUpDeadMonsters(session);
        AssertSummary(2, roomCount, floorCount);
        AssertLog(LogLevel.Trace, Removal, Times.Exactly(2));
        AssertLog(LogLevel.Trace, Removal, Times.Once(), ("MonsterName", first.Name));
        AssertLog(LogLevel.Trace, Removal, Times.Once(), ("MonsterName", second.Name));
        AssertRemoved(session, room, first);
        AssertRemoved(session, room, second);
        AssertPresent(session, room, pending);
        Assert.AreEqual(1, room.Monsters.Count);
        Assert.AreEqual(1, session.CurrentFloor.Monsters.Count);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_TraceDisabled_DoesNotLogIndividualRemovals()
    {
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(false);
        var session = CreateSession();
        var monster = AddMonster(session);
        _service.CleanUpDeadMonsters(session);
        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Trace), Times.Once());
        AssertLog(LogLevel.Trace, Removal, Times.Never());
        AssertSummary(1, 1, 1);
        AssertRemoved(session, session.Player.CurrentRoom!, monster);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_RepeatedCleanup_DoesNotLogDuplicateRemoval()
    {
        var session = CreateSession();
        var monster = AddMonster(session);
        _service.CleanUpDeadMonsters(session);
        _service.CleanUpDeadMonsters(session);
        AssertLog(LogLevel.Trace, Removal, Times.Once(), ("MonsterName", monster.Name));
        AssertSummary(1, 1, 1);
        AssertLog(LogLevel.Trace, CleanupStart, Times.Exactly(2));
        AssertLog(LogLevel.Trace, NoEligible, Times.Once());
        AssertRemoved(session, session.Player.CurrentRoom!, monster);
    }

    [TestMethod]
    public void ChangeCurrentRoom_Success_LogsCleanupBeforeMovement()
    {
        var session = CreateSession();
        var original = session.Player.CurrentRoom!;
        var destination = original.North;
        var monster = AddMonster(session);
        // Inspect live state when each structured log is emitted, not just after the call.
        _loggerMock.Setup(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>())).Callback(new InvocationAction(invocation =>
        {
            var state = invocation.Arguments[2];
            if (MatchesLog(state, CleanupComplete, []))
            {
                Assert.AreSame(original, session.Player.CurrentRoom);
                AssertRemoved(session, original, monster);
            }
            if (MatchesLog(state, Movement, []))
            {
                Assert.AreSame(destination, session.Player.CurrentRoom);
                AssertRemoved(session, original, monster);
            }
        }));
        _service.ChangeCurrentRoom(session, "North");
        var logs = _loggerMock.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log)).ToList();
        var cleanupIndex = logs.FindIndex(i => MatchesLog(i.Arguments[2], CleanupComplete, []));
        var movementIndex = logs.FindIndex(i => MatchesLog(i.Arguments[2], Movement, []));
        Assert.IsTrue(cleanupIndex >= 0 && movementIndex > cleanupIndex);
        AssertSummary(1, 1, 1);
        AssertLog(LogLevel.Debug, Movement, Times.Once());
    }

    [TestMethod]
    public void ChangeCurrentRoom_InvalidDestination_PreservesEligibleMonsters()
    {
        var session = CreateSession(false);
        var original = session.Player.CurrentRoom!;
        var monster = AddMonster(session);
        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));
        AssertPresent(session, original, monster);
        Assert.AreSame(original, session.Player.CurrentRoom);
        AssertNoCleanup();
        AssertLog(LogLevel.Debug, Movement, Times.Never());
    }

    [TestMethod]
    public void ChangeCurrentRoom_Success_LogsCleanupOfPreviousRoomOnly()
    {
        var session = CreateSession();
        var original = session.Player.CurrentRoom!;
        var destination = original.North!;
        var previousMonster = AddMonster(session, "Previous Monster");
        var destinationMonster = AddMonster(session, "Destination Monster", room: destination);
        _service.ChangeCurrentRoom(session, "North");
        Assert.AreSame(destination, session.Player.CurrentRoom);
        AssertRemoved(session, original, previousMonster);
        AssertPresent(session, destination, destinationMonster);
        AssertLog(LogLevel.Trace, CleanupStart, Times.Once(), ("RoomName", "Entrance"), ("MonsterCount", 1));
        AssertLog(LogLevel.Trace, CleanupStart, Times.Never(), ("RoomName", "North Room"));
        AssertLog(LogLevel.Trace, Removal, Times.Once(), ("MonsterName", previousMonster.Name), ("RoomName", "Entrance"));
        AssertLog(LogLevel.Trace, Removal, Times.Never(), ("MonsterName", destinationMonster.Name));
        AssertSummary(1, 1, 1);
    }
}