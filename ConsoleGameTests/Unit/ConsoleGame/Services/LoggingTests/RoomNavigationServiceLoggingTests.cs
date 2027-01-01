using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class RoomNavigationServiceLoggingTests
{
    private readonly Mock<IItemFactory> _itemFactoryMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private readonly Mock<ILogger<RoomNavigationService>> _loggerMock = new();
    private RoomNavigationService _service = null!;

    private const string NavigationAttempt =
        "Player {PlayerName} requested room navigation on floor {FloorLevel}. Current room: {CurrentRoomName}, Direction: {Direction}";

    private const string Rejection =
        "Room navigation rejected for player {PlayerName}. No room found in direction {Direction} from room {RoomName}.";

    private const string Resolved =
        "Resolved room navigation destination for player {PlayerName}. Current room: {CurrentRoomName}, Destination room: {DestinationRoomName}, Direction: {Direction}";

    private const string Movement =
        "Player {PlayerName} moved from room {PreviousRoomName} to room {CurrentRoomName} on floor {FloorLevel}. Direction: {Direction}";

    private const string CleanupStart =
        "Starting dead monster cleanup in {ExplorationType} {ExplorationLevel} in room {RoomName}. Monsters present: {MonsterCount}";

    private const string NoEligible =
        "No defeated monsters eligible for cleanup in room {RoomName} in {ExplorationType} {ExplorationLevel}.";

    private const string Removal =
        "Cleaned up fully looted monster {MonsterName} from room {RoomName} in {ExplorationType} {ExplorationLevel}.";

    private const string CleanupComplete =
        "Completed dead monster cleanup in room {RoomName} in {ExplorationType} {ExplorationLevel}. Unique monsters removed: {MonsterCount}, Room removals: {RoomRemovalCount}, Exploration removals: {ExplorationRemovalCount}";

    private const string CleanupSkipped =
        "Skipping dead monster cleanup for player {PlayerName}: Player has no current room.";

    private const string DungeonNavigationAttempt =
        "Player {PlayerName} requested room navigation in dungeon {DungeonLevel}. Current room: {CurrentRoomName}, Direction: {Direction}";

    private const string DungeonMovement =
        "Player {PlayerName} moved from room {PreviousRoomName} to room {CurrentRoomName} in dungeon {DungeonLevel}. Direction: {Direction}";

    [TestInitialize]
    public void Setup()
    {
        _loggerMock.Reset();
        _itemFactoryMock.Reset();
        _randomProviderMock.Reset();
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        _service = new RoomNavigationService(_loggerMock.Object);
    }

    private GameSession CreateSession(bool connected = true, int floorLevel = 1)
    {
        var player = new Player
        {
            Name = "Test Player",
            Archetype = new Archetype
                { Name = "Warrior", HealthBase = 10, ArchetypeType = ArchetypeType.Martial }
        };
        player.Initialize();
        var entrance = new Room("Entrance", "The entrance.");
        var destination = new Room("North Room", "A room to the north.");
        if (connected)
        {
            entrance.North = destination;
            destination.South = entrance;
        }

        var merchant = new Merchant(_itemFactoryMock.Object);
        var floor = new Floor(_randomProviderMock.Object, merchant)
            { Rooms = [entrance, destination], Level = floorLevel };
        player.CurrentRoom = entrance;
        return new GameSession(player, floor, false);
    }

    private DungeonSession CreateDungeonSession(bool connected = true, int dungeonLevel = 10)
    {
        var player = new Player
        {
            Name = "Dungeon Test Player",
            Archetype = new Archetype
            {
                Name = "Warrior",
                HealthBase = 10,
                ArchetypeType = ArchetypeType.Martial
            }
        };

        player.Initialize();

        while (player.Level < dungeonLevel)
            player.LevelUp();

        var entrance = new Room("Entrance", "The dungeon entrance.");
        var destination = new Room("North Room", "A room to the north.");

        if (connected)
        {
            entrance.North = destination;
            destination.South = entrance;
        }

        var dungeon = new Dungeon(_randomProviderMock.Object);

        dungeon.SetParameters(dungeonLevel, DungeonSize.Small,
            DungeonBalance.Balanced, MythosType.Olympian);

        dungeon.Rooms = [entrance, destination];
        dungeon.Monsters = [];
        dungeon.Merchant = new Merchant(_itemFactoryMock.Object);

        player.CurrentRoom = entrance;

        return new DungeonSession(player, dungeon);
    }

    private static Monster AddMonster(GameSession session, string name = "Goblin", int health = 0,
        bool ingredientsLooted = true, bool treasureLooted = true, Room? room = null)
    {
        var monster = new Monster
        {
            Name = name, CurrentHealth = health, IngredientsLooted = ingredientsLooted, TreasureLooted = treasureLooted
        };
        AddToCollections(session, monster, room ?? session.Player.CurrentRoom!);
        return monster;
    }

    private static BossMonster AddBoss(GameSession session, bool goldLooted)
    {
        var boss = new BossMonster
        {
            Name = "Boss", Level = 10, CurrentHealth = 0, IngredientsLooted = true, TreasureLooted = true,
            GoldLooted = goldLooted
        };
        AddToCollections(session, boss, session.Player.CurrentRoom!);
        return boss;
    }

    private static void AddToCollections(GameSession session, Monster monster, Room room)
    {
        monster.Room = room;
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

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object?> State, Exception? Exception)
    {
        public string Template => (string)State["{OriginalFormat}"]!;
    }

    private List<LogEntry> Logs() => _loggerMock.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new LogEntry((LogLevel)i.Arguments[0],
            ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value),
            (Exception?)i.Arguments[3])).ToList();

    private static bool MatchesLog(object state, string template, (string Key, object? Value)[] properties)
    {
        if (state is not IEnumerable<KeyValuePair<string, object?>> values)
            return false;
        var entries = values.ToDictionary(p => p.Key, p => p.Value);
        return entries.TryGetValue("{OriginalFormat}", out var format) && Equals(format, template)
                                                                       && properties.All(p =>
                                                                           entries.TryGetValue(p.Key, out var value) &&
                                                                           Equals(value, p.Value));
    }

    private void AssertLog(LogLevel level, string template, int expectedCount,
        params (string Key, object? Value)[] properties)
    {
        var entries = Logs().Where(e => string.Equals(e.Template, template, StringComparison.Ordinal))
            .Where(e => properties.All(p => e.State.TryGetValue(p.Key, out var value) && Equals(p.Value, value)))
            .ToList();
        Assert.AreEqual(expectedCount, entries.Count, $"Unexpected log count: {template}");
        foreach (var entry in entries)
        {
            Assert.AreEqual(level, entry.Level, template);
            Assert.IsNull(entry.Exception, $"Unexpected exception payload: {template}");
        }
    }

    private void AssertOrder(params string[] templates)
    {
        var logs = Logs();
        var previous = -1;
        foreach (var template in templates)
        {
            var index = logs.FindIndex(previous + 1,
                e => string.Equals(e.Template, template, StringComparison.Ordinal));
            Assert.IsTrue(index > previous, $"Missing or out-of-order event: {template}");
            previous = index;
        }
    }

    private void AssertNoLogging() => Assert.AreEqual(0, Logs().Count);

    private void AssertNoCleanup()
    {
        AssertLog(LogLevel.Trace, CleanupStart, 0);
        AssertLog(LogLevel.Trace, CleanupSkipped, 0);
        AssertLog(LogLevel.Trace, NoEligible, 0);
        AssertLog(LogLevel.Trace, Removal, 0);
        AssertLog(LogLevel.Debug, CleanupComplete, 0);
    }

    private void AssertNoEligible(GameSession session)
    {
        AssertNoEligible("floor", session.CurrentFloor.Level, session.Player.CurrentRoom!.Name);
    }

    private void AssertNoEligible(DungeonSession session)
    {
        AssertNoEligible("dungeon", session.Dungeon.Level, session.Player.CurrentRoom!.Name);
    }

    private void AssertNoEligible(string explorationType, int explorationLevel, string roomName)
    {
        AssertLog(LogLevel.Trace, NoEligible, 1,
            ("RoomName", roomName),
            ("ExplorationType", explorationType),
            ("ExplorationLevel", explorationLevel));

        AssertLog(LogLevel.Trace, Removal, 0);
        AssertLog(LogLevel.Debug, CleanupComplete, 0);
    }

    private void AssertSummary(int unique, int roomCount, int floorCount,
        string explorationType = "floor", int explorationLevel = 1, string roomName = "Entrance")
    {
        AssertLog(LogLevel.Debug, CleanupComplete, 1,
            ("RoomName", roomName),
            ("ExplorationType", explorationType),
            ("ExplorationLevel", explorationLevel),
            ("MonsterCount", unique),
            ("RoomRemovalCount", roomCount),
            ("ExplorationRemovalCount", floorCount));
    }

    private void AssertDungeonSummary(DungeonSession session, int unique, int roomCount, int dungeonCount)
    {
        AssertSummary(unique, roomCount, dungeonCount,
            explorationType: "dungeon",
            explorationLevel: session.Dungeon.Level,
            roomName: session.Player.CurrentRoom!.Name);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new RoomNavigationService(null!));
        Assert.AreEqual("logger", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void ChangeCurrentRoom_NullSession_DoesNotLogNavigation()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.ChangeCurrentRoom((GameSession)null!, "North"));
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
        AssertLog(LogLevel.Debug, NavigationAttempt, 1, ("PlayerName", session.Player.Name), ("FloorLevel", 1),
            ("CurrentRoomName", "Entrance"), ("Direction", "North"));
    }

    [TestMethod]
    public void ChangeCurrentRoom_NoCurrentRoom_LogsRejection()
    {
        var session = CreateSession();
        session.Player.CurrentRoom = null;
        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));
        AssertLog(LogLevel.Debug, Rejection, 1, ("PlayerName", session.Player.Name), ("Direction", "North"),
            ("RoomName", null));
        AssertNoCleanup();
        AssertLog(LogLevel.Debug, Movement, 0);
        Assert.IsNull(session.Player.CurrentRoom);
    }

    [TestMethod]
    public void ChangeCurrentRoom_NoConnectedRoom_LogsRejection()
    {
        var session = CreateSession(false);
        var original = session.Player.CurrentRoom;
        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));
        AssertLog(LogLevel.Debug, Rejection, 1, ("PlayerName", session.Player.Name), ("Direction", "North"),
            ("RoomName", "Entrance"));
        Assert.AreSame(original, session.Player.CurrentRoom);
        AssertLog(LogLevel.Debug, NavigationAttempt, 1);
        AssertOrder(NavigationAttempt, Rejection);
        AssertNoCleanup();
        AssertLog(LogLevel.Trace, Resolved, 0);
        AssertLog(LogLevel.Debug, Movement, 0);
    }

    [TestMethod]
    public void ChangeCurrentRoom_ValidDestination_LogsResolvedRoom()
    {
        var session = CreateSession();
        _service.ChangeCurrentRoom(session, "North");
        AssertLog(LogLevel.Trace, Resolved, 1, ("PlayerName", session.Player.Name), ("CurrentRoomName", "Entrance"),
            ("DestinationRoomName", "North Room"), ("Direction", "North"));
    }

    [TestMethod]
    public void ChangeCurrentRoom_Success_LogsRoomTransition()
    {
        var session = CreateSession();
        var destination = session.Player.CurrentRoom!.North;
        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));
        Assert.AreSame(destination, session.Player.CurrentRoom);
        AssertLog(LogLevel.Debug, Movement, 1, ("PlayerName", session.Player.Name), ("PreviousRoomName", "Entrance"),
            ("CurrentRoomName", "North Room"), ("FloorLevel", 1), ("Direction", "North"));
    }

    [TestMethod]
    public void ChangeCurrentRoom_InvalidDestination_DoesNotLogCleanupOrSuccess()
    {
        var session = CreateSession(false);
        var original = session.Player.CurrentRoom;
        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));
        AssertNoCleanup();
        AssertLog(LogLevel.Trace, Resolved, 0);
        AssertLog(LogLevel.Debug, Movement, 0);
        Assert.AreSame(original, session.Player.CurrentRoom);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_NullSession_DoesNotLogCleanup()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.CleanUpDeadMonsters((GameSession)null!));

        Assert.AreEqual("session", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void CleanUpDeadMonsters_NoCurrentRoom_LogsSkippedCleanup()
    {
        var session = CreateSession();
        session.Player.CurrentRoom = null;
        _service.CleanUpDeadMonsters(session);
        AssertLog(LogLevel.Trace, CleanupSkipped, 1, ("PlayerName", session.Player.Name));
        AssertLog(LogLevel.Trace, CleanupStart, 0);
        AssertLog(LogLevel.Debug, CleanupComplete, 0);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_ValidRoom_LogsCleanupAttempt()
    {
        var session = CreateSession();

        AddMonster(session, "First");
        AddMonster(session, "Second", health: 30);

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("ExplorationType", "floor"),
            ("ExplorationLevel", session.CurrentFloor.Level),
            ("RoomName", "Entrance"),
            ("MonsterCount", 2));
    }

    [TestMethod]
    public void CleanUpDeadMonsters_EmptyRoom_LogsNoEligibleMonsters()
    {
        var session = CreateSession();
        _service.CleanUpDeadMonsters(session);
        AssertNoEligible(session);
        AssertLog(LogLevel.Trace, CleanupStart, 1, ("MonsterCount", 0));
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
    public void CleanUpDeadMonsters_PartiallyLootedMonster_LogsNoEligibleMonsters(bool ingredientsLooted,
        bool treasureLooted)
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

        AssertLog(LogLevel.Trace, Removal, 1,
            ("MonsterName", monster.Name),
            ("RoomName", "Entrance"),
            ("ExplorationType", "floor"),
            ("ExplorationLevel", session.CurrentFloor.Level));

        AssertRemoved(session, session.Player.CurrentRoom!, monster);
        AssertSummary(1, 1, 1);

        AssertOrder(CleanupStart, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_FullyLootedBoss_LogsRemoval()
    {
        var session = CreateSession();
        var boss = AddBoss(session, true);

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, Removal, 1,
            ("MonsterName", boss.Name),
            ("RoomName", "Entrance"),
            ("ExplorationType", "floor"),
            ("ExplorationLevel", session.CurrentFloor.Level));

        AssertRemoved(session, session.Player.CurrentRoom!, boss);
        AssertSummary(1, 1, 1);

        AssertOrder(CleanupStart, Removal, CleanupComplete);
    }

    [DataTestMethod]
    [DataRow(false, 2, 2)]
    [DataRow(true, 3, 4)]
    public void CleanUpDeadMonsters_MultipleEligibleMonsters_LogsCleanupSummary(bool duplicateReferences, int roomCount,
        int floorCount)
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
        AssertLog(LogLevel.Trace, Removal, 2);
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", first.Name));
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", second.Name));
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
        AssertLog(LogLevel.Trace, Removal, 0);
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
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", monster.Name));
        AssertSummary(1, 1, 1);
        AssertLog(LogLevel.Trace, CleanupStart, 2);
        AssertLog(LogLevel.Trace, NoEligible, 1);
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
        _loggerMock.Setup(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>())).Callback(
            new InvocationAction(invocation =>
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
        AssertLog(LogLevel.Debug, Movement, 1);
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
        AssertLog(LogLevel.Debug, Movement, 0);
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
        AssertLog(LogLevel.Trace, CleanupStart, 1, ("RoomName", "Entrance"), ("MonsterCount", 1));
        AssertLog(LogLevel.Trace, CleanupStart, 0, ("RoomName", "North Room"));
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", previousMonster.Name), ("RoomName", "Entrance"));
        AssertLog(LogLevel.Trace, Removal, 0, ("MonsterName", destinationMonster.Name));
        AssertSummary(1, 1, 1);
    }

    // ---------- Event sequencing and isolation regressions ----------

    [TestMethod]
    public void ChangeCurrentRoom_SuccessWithoutEligibleMonsters_LogsFullOrderedSequence()
    {
        var session = CreateSession(floorLevel: 7);

        AddMonster(session, "Living", health: 10);

        _service.ChangeCurrentRoom(session, "North");

        AssertLog(LogLevel.Debug, NavigationAttempt, 1,
            ("FloorLevel", 7),
            ("CurrentRoomName", "Entrance"));

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("ExplorationType", "floor"),
            ("ExplorationLevel", 7),
            ("RoomName", "Entrance"),
            ("MonsterCount", 1));

        AssertLog(LogLevel.Trace, NoEligible, 1,
            ("ExplorationType", "floor"),
            ("ExplorationLevel", 7),
            ("RoomName", "Entrance"));

        AssertLog(LogLevel.Debug, Movement, 1,
            ("FloorLevel", 7),
            ("CurrentRoomName", "North Room"));

        AssertOrder(NavigationAttempt, Resolved, CleanupStart, NoEligible, Movement);

        AssertLog(LogLevel.Debug, CleanupComplete, 0);
        AssertLog(LogLevel.Trace, Removal, 0);
    }

    [TestMethod]
    public void ChangeCurrentRoom_SuccessWithCleanup_LogsFullOrderedSequence()
    {
        var session = CreateSession();
        AddMonster(session, "Completed");

        _service.ChangeCurrentRoom(session, "North");

        AssertOrder(NavigationAttempt, Resolved, CleanupStart, Removal, CleanupComplete, Movement);
        AssertLog(LogLevel.Trace, NoEligible, 0);
        AssertLog(LogLevel.Debug, Rejection, 0);
    }

    [TestMethod]
    public void ChangeCurrentRoom_RoundTrip_LogsAccurateRoomNamesForEachMove()
    {
        var session = CreateSession(floorLevel: 9);
        var origin = session.Player.CurrentRoom!;
        AddMonster(session, "First", room: origin);
        AddMonster(session, "Second", room: origin.North!);

        _service.ChangeCurrentRoom(session, "North");
        _service.ChangeCurrentRoom(session, "South");

        AssertLog(LogLevel.Debug, Movement, 2);
        AssertLog(LogLevel.Debug, Movement, 1, ("PreviousRoomName", "Entrance"), ("CurrentRoomName", "North Room"),
            ("Direction", "North"), ("FloorLevel", 9));
        AssertLog(LogLevel.Debug, Movement, 1, ("PreviousRoomName", "North Room"), ("CurrentRoomName", "Entrance"),
            ("Direction", "South"), ("FloorLevel", 9));
        AssertLog(LogLevel.Debug, CleanupComplete, 1, ("RoomName", "Entrance"), ("MonsterCount", 1));
        AssertLog(LogLevel.Debug, CleanupComplete, 1, ("RoomName", "North Room"), ("MonsterCount", 1));
        AssertOrder(NavigationAttempt, Resolved, CleanupStart, Removal, CleanupComplete, Movement,
            NavigationAttempt, Resolved, CleanupStart, Removal, CleanupComplete, Movement);
    }

    [TestMethod]
    public void ChangeCurrentRoom_CleanupThrows_DoesNotLogMovementOrCleanupCompletion()
    {
        var session = CreateSession();
        var original = new Mock<Room>("Original", "Original room") { CallBase = true };
        var destination = session.Player.CurrentRoom!.North!;
        original.SetupGet(r => r.North).Returns(destination);
        var error = new InvalidOperationException("Monster collection unavailable.");
        original.SetupGet(r => r.Monsters).Throws(error);
        session.Player.CurrentRoom = original.Object;
        session.CurrentFloor.Rooms.Add(original.Object);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North")));

        AssertLog(LogLevel.Debug, NavigationAttempt, 1, ("CurrentRoomName", "Original"));
        AssertLog(LogLevel.Trace, Resolved, 1, ("DestinationRoomName", destination.Name));
        AssertLog(LogLevel.Debug, Movement, 0);
        AssertLog(LogLevel.Debug, CleanupComplete, 0);
        AssertLog(LogLevel.Trace, Removal, 0);
        AssertLog(LogLevel.Debug, Rejection, 0);
        AssertOrder(NavigationAttempt, Resolved);
        Assert.AreSame(original.Object, session.Player.CurrentRoom);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_RoomOnlyMonster_LogsZeroFloorRemovals()
    {
        var session = CreateSession();
        var monster = AddMonster(session);
        session.CurrentFloor.Monsters.Remove(monster);

        _service.CleanUpDeadMonsters(session);

        AssertSummary(1, 1, 0);
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", monster.Name));
        AssertOrder(CleanupStart, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_FloorOnlyMonster_DoesNotLogRemoval()
    {
        var session = CreateSession();
        var monster = AddMonster(session);
        session.Player.CurrentRoom!.Monsters.Remove(monster);

        _service.CleanUpDeadMonsters(session);

        AssertNoEligible(session);
        AssertLog(LogLevel.Trace, CleanupStart, 1, ("MonsterCount", 0));
        Assert.IsTrue(session.CurrentFloor.Monsters.Contains(monster));
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DistinctMonstersWithSameNameAndId_LogsEachUniqueReference()
    {
        var session = CreateSession();
        var first = AddMonster(session, "Same");
        var second = AddMonster(session, "Same");
        first.Id = second.Id = 17;

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, Removal, 2, ("MonsterName", "Same"));
        AssertSummary(2, 2, 2);
        AssertOrder(CleanupStart, Removal, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_BossPendingThenGoldCollected_LogsRemovalOnlyOnSecondAttempt()
    {
        var session = CreateSession();
        var boss = AddBoss(session, false);

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, NoEligible, 1);
        AssertLog(LogLevel.Trace, Removal, 0);
        AssertLog(LogLevel.Debug, CleanupComplete, 0);

        boss.GoldLooted = true;
        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 2);
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", boss.Name));
        AssertSummary(1, 1, 1);
        AssertOrder(CleanupStart, NoEligible, CleanupStart, Removal, CleanupComplete);
    }

    [TestMethod]
    public void ChangeCurrentRoom_TraceDisabled_StillLogsMovementAndCleanupSummary()
    {
        _loggerMock.Setup(x => x.IsEnabled(LogLevel.Trace)).Returns(false);
        var session = CreateSession();
        AddMonster(session);

        _service.ChangeCurrentRoom(session, "North");

        AssertLog(LogLevel.Trace, Removal, 0);
        AssertSummary(1, 1, 1);
        AssertLog(LogLevel.Debug, Movement, 1);
        AssertOrder(NavigationAttempt, CleanupComplete, Movement);
    }

    #region Dungeon navigation logging

    [TestMethod]
    public void ChangeCurrentRoom_NullDungeonSession_DoesNotLogNavigation()
    {
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() =>
                _service.ChangeCurrentRoom((DungeonSession)null!, "North"));

        Assert.AreEqual("session", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void ChangeCurrentRoom_DungeonInvalidDirection_DoesNotLogNavigation(string? direction)
    {
        var session = CreateDungeonSession();
        var original = session.Player.CurrentRoom;

        if (direction is null)
            Assert.ThrowsException<ArgumentNullException>(() => _service.ChangeCurrentRoom(session, direction!));
        else
            Assert.ThrowsException<ArgumentException>(() => _service.ChangeCurrentRoom(session, direction));

        AssertNoLogging();
        Assert.AreSame(original, session.Player.CurrentRoom);
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(25)]
    public void ChangeCurrentRoom_DungeonValidRequest_LogsNavigationAttempt(int dungeonLevel)
    {
        var session = CreateDungeonSession(dungeonLevel: dungeonLevel);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        AssertLog(LogLevel.Debug, DungeonNavigationAttempt, 1,
            ("PlayerName", session.Player.Name),
            ("DungeonLevel", dungeonLevel),
            ("CurrentRoomName", "Entrance"),
            ("Direction", "North"));

        AssertLog(LogLevel.Debug, NavigationAttempt, 0);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonNoCurrentRoom_LogsRejection()
    {
        var session = CreateDungeonSession();
        session.Player.CurrentRoom = null;

        Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));

        AssertLog(LogLevel.Debug, DungeonNavigationAttempt, 1,
            ("PlayerName", session.Player.Name),
            ("DungeonLevel", 10),
            ("CurrentRoomName", null),
            ("Direction", "North"));

        AssertLog(LogLevel.Debug, Rejection, 1,
            ("PlayerName", session.Player.Name),
            ("Direction", "North"),
            ("RoomName", null));

        AssertOrder(DungeonNavigationAttempt, Rejection);

        AssertLog(LogLevel.Trace, Resolved, 0);
        AssertLog(LogLevel.Debug, DungeonMovement, 0);
        AssertLog(LogLevel.Debug, Movement, 0);
        AssertNoCleanup();

        Assert.IsNull(session.Player.CurrentRoom);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonNoConnectedRoom_LogsRejection()
    {
        var session = CreateDungeonSession(connected: false);
        var original = session.Player.CurrentRoom;

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.ChangeCurrentRoom(session, "North"));

        Assert.AreEqual("No room found in direction: North", exception.Message);

        AssertLog(LogLevel.Debug, DungeonNavigationAttempt, 1);

        AssertLog(LogLevel.Debug, Rejection, 1,
            ("PlayerName", session.Player.Name),
            ("Direction", "North"),
            ("RoomName", "Entrance"));

        AssertOrder(DungeonNavigationAttempt, Rejection);

        AssertLog(LogLevel.Trace, Resolved, 0);
        AssertLog(LogLevel.Debug, DungeonMovement, 0);
        AssertNoCleanup();

        Assert.AreSame(original, session.Player.CurrentRoom);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonValidDestination_LogsResolvedRoom()
    {
        var session = CreateDungeonSession();

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        AssertLog(LogLevel.Trace, Resolved, 1,
            ("PlayerName", session.Player.Name),
            ("CurrentRoomName", "Entrance"),
            ("DestinationRoomName", "North Room"),
            ("Direction", "North"));
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonSuccess_LogsRoomTransition()
    {
        var session = CreateDungeonSession(dungeonLevel: 15);
        var destination = session.Player.CurrentRoom!.North;

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(destination, session.Player.CurrentRoom);

        AssertLog(LogLevel.Debug, DungeonMovement, 1,
            ("PlayerName", session.Player.Name),
            ("PreviousRoomName", "Entrance"),
            ("CurrentRoomName", "North Room"),
            ("DungeonLevel", 15),
            ("Direction", "North"));

        AssertLog(LogLevel.Debug, Movement, 0);
        AssertLog(LogLevel.Debug, Rejection, 0);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonSuccess_LogsFullOrderedSequence()
    {
        var session = CreateDungeonSession();

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        AssertOrder(DungeonNavigationAttempt, Resolved, DungeonMovement);

        AssertLog(LogLevel.Debug, DungeonNavigationAttempt, 1);
        AssertLog(LogLevel.Trace, Resolved, 1);
        AssertLog(LogLevel.Debug, DungeonMovement, 1);
        AssertLog(LogLevel.Debug, Rejection, 0);

        AssertNoCleanup();

        Assert.AreEqual(3, Logs().Count);
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonRoundTrip_LogsAccurateRoomNamesForEachMove()
    {
        var session = CreateDungeonSession(dungeonLevel: 20);
        var original = session.Player.CurrentRoom;

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));
        Assert.IsTrue(_service.ChangeCurrentRoom(session, "South"));

        Assert.AreSame(original, session.Player.CurrentRoom);

        AssertLog(LogLevel.Debug, DungeonNavigationAttempt, 2);
        AssertLog(LogLevel.Trace, Resolved, 2);
        AssertLog(LogLevel.Debug, DungeonMovement, 2);

        AssertLog(LogLevel.Debug, DungeonMovement, 1,
            ("PreviousRoomName", "Entrance"),
            ("CurrentRoomName", "North Room"),
            ("Direction", "North"),
            ("DungeonLevel", 20));

        AssertLog(LogLevel.Debug, DungeonMovement, 1,
            ("PreviousRoomName", "North Room"),
            ("CurrentRoomName", "Entrance"),
            ("Direction", "South"),
            ("DungeonLevel", 20));

        AssertOrder(
            DungeonNavigationAttempt, Resolved, DungeonMovement,
            DungeonNavigationAttempt, Resolved, DungeonMovement);

        AssertNoCleanup();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonWithLivingMonsters_LogsSuccessfulMovement()
    {
        var session = CreateDungeonSession();
        var original = session.Player.CurrentRoom!;
        var destination = original.North!;

        var monster = new Monster
        {
            Name = "Living Goblin",
            CurrentHealth = 30,
            Room = original
        };

        original.Monsters.Add(monster);
        session.Dungeon.Monsters.Add(monster);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.AreSame(destination, session.Player.CurrentRoom);
        Assert.IsTrue(original.Monsters.Contains(monster));
        Assert.IsTrue(session.Dungeon.Monsters.Contains(monster));
        Assert.AreEqual(30, monster.CurrentHealth);

        AssertLog(LogLevel.Debug, DungeonMovement, 1);
        AssertLog(LogLevel.Debug, Rejection, 0);
        AssertNoCleanup();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonWithFullyLootedMonster_DoesNotPerformAdventureCleanup()
    {
        var session = CreateDungeonSession();
        var original = session.Player.CurrentRoom!;

        var monster = new Monster
        {
            Name = "Defeated Goblin",
            CurrentHealth = 0,
            IngredientsLooted = true,
            TreasureLooted = true,
            Room = original
        };

        original.Monsters.Add(monster);
        session.Dungeon.Monsters.Add(monster);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        Assert.IsTrue(original.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsTrue(session.Dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));

        AssertLog(LogLevel.Debug, DungeonMovement, 1);
        AssertNoCleanup();
    }

    [TestMethod]
    public void ChangeCurrentRoom_DungeonSuccess_LogsCommittedMovement()
    {
        var session = CreateDungeonSession();
        var original = session.Player.CurrentRoom!;
        var destination = original.North!;

        _loggerMock.Setup(l => l.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
            .Callback(new InvocationAction(invocation =>
            {
                var state = invocation.Arguments[2];

                if (MatchesLog(state, DungeonNavigationAttempt, []))
                    Assert.AreSame(original, session.Player.CurrentRoom);

                if (MatchesLog(state, Resolved, []))
                    Assert.AreSame(original, session.Player.CurrentRoom);

                if (MatchesLog(state, DungeonMovement, []))
                    Assert.AreSame(destination, session.Player.CurrentRoom);
            }));

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        AssertOrder(DungeonNavigationAttempt, Resolved, DungeonMovement);
        Assert.AreSame(destination, session.Player.CurrentRoom);
        AssertNoCleanup();
    }

    [TestMethod]
    public void ChangeCurrentRoom_AdventureAndDungeon_UseSeparateLoggingTemplates()
    {
        var adventureSession = CreateSession(floorLevel: 7);
        var dungeonSession = CreateDungeonSession(dungeonLevel: 15);

        Assert.IsTrue(_service.ChangeCurrentRoom(adventureSession, "North"));
        Assert.IsTrue(_service.ChangeCurrentRoom(dungeonSession, "North"));

        AssertLog(LogLevel.Debug, NavigationAttempt, 1,
            ("FloorLevel", 7));

        AssertLog(LogLevel.Debug, Movement, 1,
            ("FloorLevel", 7));

        AssertLog(LogLevel.Debug, DungeonNavigationAttempt, 1,
            ("DungeonLevel", 15));

        AssertLog(LogLevel.Debug, DungeonMovement, 1,
            ("DungeonLevel", 15));

        AssertLog(LogLevel.Trace, Resolved, 2);
        AssertLog(LogLevel.Trace, CleanupStart, 1);
        AssertLog(LogLevel.Trace, NoEligible, 1);

        AssertOrder(
            NavigationAttempt, Resolved, CleanupStart, NoEligible, Movement,
            DungeonNavigationAttempt, Resolved, DungeonMovement);
    }

    #endregion

    private static Monster AddDungeonMonster(DungeonSession session, string name = "Dungeon Goblin",
        int health = 0, bool ingredientsLooted = true, bool treasureLooted = true, Room? room = null)
    {
        var monster = new Monster
        {
            Name = name,
            CurrentHealth = health,
            IngredientsLooted = ingredientsLooted,
            TreasureLooted = treasureLooted
        };

        AddToDungeonCollections(session, monster, room ?? session.Player.CurrentRoom!);

        return monster;
    }

    private static BossMonster AddDungeonBoss(DungeonSession session, bool goldLooted)
    {
        var boss = new BossMonster
        {
            Name = "Dungeon Boss",
            Level = session.Dungeon.Level,
            CurrentHealth = 0,
            IngredientsLooted = true,
            TreasureLooted = true,
            GoldLooted = goldLooted
        };

        AddToDungeonCollections(session, boss, session.Player.CurrentRoom!);

        return boss;
    }

    private static void AddToDungeonCollections(DungeonSession session, Monster monster, Room room)
    {
        monster.Room = room;
        room.Monsters.Add(monster);
        session.Dungeon.Monsters.Add(monster);
    }

    private static void AssertPresent(DungeonSession session, Room room, IMonster monster)
    {
        Assert.IsTrue(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsTrue(session.Dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private static void AssertRemoved(DungeonSession session, Room room, IMonster monster)
    {
        Assert.IsFalse(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(session.Dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    #region Dungeon cleanup logging

    [TestMethod]
    public void CleanUpDeadMonsters_NullDungeonSession_DoesNotLogCleanup()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _service.CleanUpDeadMonsters((DungeonSession)null!));

        Assert.AreEqual("session", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonNoCurrentRoom_LogsSkippedCleanup()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session);

        session.Player.CurrentRoom = null;

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupSkipped, 1,
            ("PlayerName", session.Player.Name));

        AssertLog(LogLevel.Trace, CleanupStart, 0);
        AssertLog(LogLevel.Trace, NoEligible, 0);
        AssertLog(LogLevel.Trace, Removal, 0);
        AssertLog(LogLevel.Debug, CleanupComplete, 0);

        AssertPresent(session, room, monster);

        Assert.IsNull(session.Player.CurrentRoom);
        Assert.AreEqual(1, Logs().Count);
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(25)]
    public void CleanUpDeadMonsters_DungeonValidRoom_LogsActualDungeonLevel(int dungeonLevel)
    {
        var session = CreateDungeonSession(dungeonLevel: dungeonLevel);

        AddDungeonMonster(session, "First");
        AddDungeonMonster(session, "Second", health: 30);

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("ExplorationType", "dungeon"),
            ("ExplorationLevel", dungeonLevel),
            ("RoomName", "Entrance"),
            ("MonsterCount", 2));

        AssertDungeonSummary(session, 1, 1, 1);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonEmptyRoom_LogsNoEligibleMonsters()
    {
        var session = CreateDungeonSession();

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("ExplorationType", "dungeon"),
            ("ExplorationLevel", session.Dungeon.Level),
            ("RoomName", "Entrance"),
            ("MonsterCount", 0));

        AssertNoEligible(session);
        AssertOrder(CleanupStart, NoEligible);

        Assert.AreEqual(2, Logs().Count);
    }

    [TestMethod]
    [DataRow(30, true, true)]
    [DataRow(30, false, false)]
    [DataRow(0, false, true)]
    [DataRow(0, true, false)]
    [DataRow(0, false, false)]
    public void CleanUpDeadMonsters_DungeonIneligibleMonster_LogsNoEligibleMonsters(
        int health, bool ingredientsLooted, bool treasureLooted)
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session,
            health: health,
            ingredientsLooted: ingredientsLooted,
            treasureLooted: treasureLooted);

        _service.CleanUpDeadMonsters(session);

        AssertNoEligible(session);
        AssertPresent(session, room, monster);

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("ExplorationType", "dungeon"),
            ("ExplorationLevel", session.Dungeon.Level),
            ("MonsterCount", 1));

        AssertOrder(CleanupStart, NoEligible);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonBossGoldNotLooted_LogsNoEligibleMonsters()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;
        var boss = AddDungeonBoss(session, false);

        _service.CleanUpDeadMonsters(session);

        AssertNoEligible(session);
        AssertPresent(session, room, boss);

        Assert.IsFalse(boss.GoldLooted);
        AssertOrder(CleanupStart, NoEligible);
    }

    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(false, -5)]
    [DataRow(true, 0)]
    [DataRow(true, -5)]
    public void CleanUpDeadMonsters_DungeonFullyLootedRegularOrElite_LogsRemoval(bool elite, int health)
    {
        var session = CreateDungeonSession(dungeonLevel: 15);
        var room = session.Player.CurrentRoom!;

        Monster monster = elite ? new EliteMonster() : new Monster();

        monster.Name = elite ? "Dungeon Elite" : "Dungeon Goblin";
        monster.CurrentHealth = health;
        monster.IngredientsLooted = true;
        monster.TreasureLooted = true;

        AddToDungeonCollections(session, monster, room);

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, Removal, 1,
            ("MonsterName", monster.Name),
            ("RoomName", room.Name),
            ("ExplorationType", "dungeon"),
            ("ExplorationLevel", 15));

        AssertRemoved(session, room, monster);
        AssertDungeonSummary(session, 1, 1, 1);

        AssertOrder(CleanupStart, Removal, CleanupComplete);
        AssertLog(LogLevel.Trace, NoEligible, 0);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonFullyLootedBoss_LogsRemoval()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;
        var boss = AddDungeonBoss(session, true);

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, Removal, 1,
            ("MonsterName", boss.Name),
            ("RoomName", room.Name),
            ("ExplorationType", "dungeon"),
            ("ExplorationLevel", session.Dungeon.Level));

        AssertRemoved(session, room, boss);
        AssertDungeonSummary(session, 1, 1, 1);

        AssertOrder(CleanupStart, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonMixedEncounter_LogsOnlyEligibleMonsterRemovals()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;

        var completed = AddDungeonMonster(session, "Completed Goblin");
        var living = AddDungeonMonster(session, "Living Goblin", health: 30);
        var pending = AddDungeonMonster(session, "Pending Goblin", ingredientsLooted: false);
        var boss = AddDungeonBoss(session, false);

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("MonsterCount", 4),
            ("ExplorationType", "dungeon"),
            ("ExplorationLevel", session.Dungeon.Level));

        AssertLog(LogLevel.Trace, Removal, 1);
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", completed.Name));

        AssertLog(LogLevel.Trace, Removal, 0, ("MonsterName", living.Name));
        AssertLog(LogLevel.Trace, Removal, 0, ("MonsterName", pending.Name));
        AssertLog(LogLevel.Trace, Removal, 0, ("MonsterName", boss.Name));

        AssertDungeonSummary(session, 1, 1, 1);

        AssertRemoved(session, room, completed);
        AssertPresent(session, room, living);
        AssertPresent(session, room, pending);
        AssertPresent(session, room, boss);

        Assert.AreEqual(3, room.Monsters.Count);
        Assert.AreEqual(3, session.Dungeon.Monsters.Count);
    }

    [TestMethod]
    [DataRow(false, 2, 2)]
    [DataRow(true, 3, 4)]
    public void CleanUpDeadMonsters_DungeonMultipleEligibleMonsters_LogsAccurateSummary(
        bool duplicateReferences, int roomCount, int dungeonCount)
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;

        var first = AddDungeonMonster(session, "First");
        var second = AddDungeonMonster(session, "Second");
        var pending = AddDungeonMonster(session, "Pending", treasureLooted: false);

        if (duplicateReferences)
        {
            room.Monsters.Add(first);
            session.Dungeon.Monsters.Add(first);
            session.Dungeon.Monsters.Add(second);
        }

        _service.CleanUpDeadMonsters(session);

        AssertDungeonSummary(session, 2, roomCount, dungeonCount);

        AssertLog(LogLevel.Trace, Removal, 2);
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", first.Name));
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", second.Name));
        AssertLog(LogLevel.Trace, Removal, 0, ("MonsterName", pending.Name));

        AssertRemoved(session, room, first);
        AssertRemoved(session, room, second);
        AssertPresent(session, room, pending);

        Assert.AreEqual(1, room.Monsters.Count);
        Assert.AreEqual(1, session.Dungeon.Monsters.Count);

        AssertOrder(CleanupStart, Removal, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonDistinctMonstersWithSameNameAndId_LogsEachUniqueReference()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;

        var first = AddDungeonMonster(session, "Identical Monster");
        var second = AddDungeonMonster(session, "Identical Monster");

        first.Id = second.Id = 17;

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, Removal, 2,
            ("MonsterName", "Identical Monster"),
            ("ExplorationType", "dungeon"));

        AssertDungeonSummary(session, 2, 2, 2);

        AssertRemoved(session, room, first);
        AssertRemoved(session, room, second);

        AssertOrder(CleanupStart, Removal, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonTraceDisabled_DoesNotLogIndividualRemovals()
    {
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(false);

        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session);

        _service.CleanUpDeadMonsters(session);

        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Trace), Times.Once());

        AssertLog(LogLevel.Trace, Removal, 0);
        AssertDungeonSummary(session, 1, 1, 1);

        AssertRemoved(session, room, monster);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonRepeatedCleanup_DoesNotLogDuplicateRemoval()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session);

        _service.CleanUpDeadMonsters(session);
        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 2);
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", monster.Name));
        AssertLog(LogLevel.Trace, NoEligible, 1);

        AssertDungeonSummary(session, 1, 1, 1);
        AssertRemoved(session, room, monster);

        AssertOrder(CleanupStart, Removal, CleanupComplete, CleanupStart, NoEligible);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonPendingRewards_LogsRemovalOnlyAfterAllRewardsProcessed()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session,
            ingredientsLooted: false, treasureLooted: false);

        // Neither reward is processed.
        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, NoEligible, 1);
        AssertLog(LogLevel.Trace, Removal, 0);
        AssertLog(LogLevel.Debug, CleanupComplete, 0);

        AssertPresent(session, room, monster);

        // Only one reward is processed.
        monster.IngredientsLooted = true;

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, NoEligible, 2);
        AssertLog(LogLevel.Trace, Removal, 0);

        AssertPresent(session, room, monster);

        // All rewards are processed.
        monster.TreasureLooted = true;

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 3);
        AssertLog(LogLevel.Trace, NoEligible, 2);
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", monster.Name));

        AssertDungeonSummary(session, 1, 1, 1);
        AssertRemoved(session, room, monster);

        AssertOrder(
            CleanupStart, NoEligible,
            CleanupStart, NoEligible,
            CleanupStart, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonBossPendingThenGoldCollected_LogsRemovalOnlyOnSecondAttempt()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;
        var boss = AddDungeonBoss(session, false);

        _service.CleanUpDeadMonsters(session);

        AssertNoEligible(session);
        AssertPresent(session, room, boss);

        boss.GoldLooted = true;

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 2);
        AssertLog(LogLevel.Trace, NoEligible, 1);
        AssertLog(LogLevel.Trace, Removal, 1, ("MonsterName", boss.Name));

        AssertDungeonSummary(session, 1, 1, 1);
        AssertRemoved(session, room, boss);

        AssertOrder(CleanupStart, NoEligible, CleanupStart, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonRoomOnlyMonster_LogsZeroDungeonRemovals()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session);

        session.Dungeon.Monsters.Clear();

        _service.CleanUpDeadMonsters(session);

        AssertDungeonSummary(session, 1, 1, 0);

        AssertLog(LogLevel.Trace, Removal, 1,
            ("MonsterName", monster.Name),
            ("ExplorationType", "dungeon"));

        AssertRemoved(session, room, monster);

        AssertOrder(CleanupStart, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonOnlyMonster_DoesNotLogRemoval()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session);

        room.Monsters.Clear();

        _service.CleanUpDeadMonsters(session);

        AssertNoEligible(session);

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("MonsterCount", 0),
            ("ExplorationType", "dungeon"));

        Assert.AreSame(monster, session.Dungeon.Monsters.Single());
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonLogsCleanupOfCurrentRoomOnly()
    {
        var session = CreateDungeonSession();
        var original = session.Player.CurrentRoom!;
        var destination = original.North!;

        var currentMonster = AddDungeonMonster(session, "Current Monster", room: original);
        var destinationMonster = AddDungeonMonster(session, "Destination Monster", room: destination);

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("ExplorationType", "dungeon"),
            ("RoomName", original.Name),
            ("MonsterCount", 1));

        AssertLog(LogLevel.Trace, CleanupStart, 0,
            ("RoomName", destination.Name));

        AssertLog(LogLevel.Trace, Removal, 1,
            ("MonsterName", currentMonster.Name),
            ("RoomName", original.Name));

        AssertLog(LogLevel.Trace, Removal, 0,
            ("MonsterName", destinationMonster.Name));

        AssertDungeonSummary(session, 1, 1, 1);

        AssertRemoved(session, original, currentMonster);
        AssertPresent(session, destination, destinationMonster);

        Assert.AreSame(original, session.Player.CurrentRoom);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonAfterMovement_LogsNewCurrentRoom()
    {
        var session = CreateDungeonSession();
        var original = session.Player.CurrentRoom!;
        var destination = original.North!;

        var originalMonster = AddDungeonMonster(session, "Entrance Monster", room: original);
        var destinationMonster = AddDungeonMonster(session, "North Monster", room: destination);

        Assert.IsTrue(_service.ChangeCurrentRoom(session, "North"));

        // Movement alone must not perform cleanup.
        AssertNoCleanup();

        _service.CleanUpDeadMonsters(session);

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("RoomName", destination.Name),
            ("ExplorationType", "dungeon"),
            ("MonsterCount", 1));

        AssertLog(LogLevel.Trace, Removal, 0,
            ("MonsterName", originalMonster.Name));

        AssertLog(LogLevel.Trace, Removal, 1,
            ("MonsterName", destinationMonster.Name));

        AssertDungeonSummary(session, 1, 1, 1);

        AssertPresent(session, original, originalMonster);
        AssertRemoved(session, destination, destinationMonster);

        AssertOrder(
            DungeonNavigationAttempt, Resolved, DungeonMovement,
            CleanupStart, Removal, CleanupComplete);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonSuccess_LogsCommittedCleanup()
    {
        var session = CreateDungeonSession();
        var room = session.Player.CurrentRoom!;

        var monster = AddDungeonMonster(session);

        _loggerMock.Setup(l => l.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
            .Callback(new InvocationAction(invocation =>
            {
                var state = invocation.Arguments[2];

                if (MatchesLog(state, CleanupStart, []))
                {
                    AssertPresent(session, room, monster);
                    Assert.AreSame(room, session.Player.CurrentRoom);
                }

                if (MatchesLog(state, Removal, []))
                {
                    AssertRemoved(session, room, monster);
                    Assert.AreSame(room, session.Player.CurrentRoom);
                }

                if (MatchesLog(state, CleanupComplete, []))
                {
                    AssertRemoved(session, room, monster);

                    Assert.AreEqual(0, room.Monsters.Count);
                    Assert.AreEqual(0, session.Dungeon.Monsters.Count);

                    Assert.AreSame(room, session.Player.CurrentRoom);
                }
            }));

        _service.CleanUpDeadMonsters(session);

        AssertOrder(CleanupStart, Removal, CleanupComplete);
        AssertDungeonSummary(session, 1, 1, 1);
    }

    [TestMethod]
    public void CleanUpDeadMonsters_DungeonCleanupThrows_DoesNotLogSuccessfulRemoval()
    {
        var session = CreateDungeonSession();
        var original = session.Player.CurrentRoom!;
        var monster = AddDungeonMonster(session);

        var room = new Mock<Room>("Invalid Room", "Invalid monster collection.")
        {
            CallBase = true
        };

        var error = new InvalidOperationException("Monster collection unavailable.");

        room.SetupGet(r => r.Monsters).Throws(error);

        session.Player.CurrentRoom = room.Object;
        session.Dungeon.Rooms.Add(room.Object);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.CleanUpDeadMonsters(session));

        Assert.AreSame(error, exception);
        Assert.AreSame(room.Object, session.Player.CurrentRoom);

        AssertLog(LogLevel.Trace, CleanupSkipped, 0);
        AssertLog(LogLevel.Trace, CleanupStart, 0);
        AssertLog(LogLevel.Trace, NoEligible, 0);
        AssertLog(LogLevel.Trace, Removal, 0);
        AssertLog(LogLevel.Debug, CleanupComplete, 0);

        AssertPresent(session, original, monster);

        AssertNoLogging();
    }

    [TestMethod]
    public void CleanUpDeadMonsters_AdventureAndDungeon_UseSharedTemplatesWithCorrectExplorationContext()
    {
        var adventure = CreateSession(floorLevel: 7);
        var dungeon = CreateDungeonSession(dungeonLevel: 15);

        var adventureRoom = adventure.Player.CurrentRoom!;
        var dungeonRoom = dungeon.Player.CurrentRoom!;

        var adventureMonster = AddMonster(adventure, "Adventure Goblin");
        var dungeonMonster = AddDungeonMonster(dungeon, "Dungeon Goblin");

        _service.CleanUpDeadMonsters(adventure);
        _service.CleanUpDeadMonsters(dungeon);

        AssertLog(LogLevel.Trace, CleanupStart, 2);
        AssertLog(LogLevel.Trace, Removal, 2);
        AssertLog(LogLevel.Debug, CleanupComplete, 2);

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("ExplorationType", "floor"),
            ("ExplorationLevel", 7),
            ("RoomName", adventureRoom.Name),
            ("MonsterCount", 1));

        AssertLog(LogLevel.Trace, CleanupStart, 1,
            ("ExplorationType", "dungeon"),
            ("ExplorationLevel", 15),
            ("RoomName", dungeonRoom.Name),
            ("MonsterCount", 1));

        AssertLog(LogLevel.Trace, Removal, 1,
            ("MonsterName", adventureMonster.Name),
            ("ExplorationType", "floor"),
            ("ExplorationLevel", 7));

        AssertLog(LogLevel.Trace, Removal, 1,
            ("MonsterName", dungeonMonster.Name),
            ("ExplorationType", "dungeon"),
            ("ExplorationLevel", 15));

        AssertSummary(1, 1, 1, explorationType: "floor", explorationLevel: 7);

        AssertDungeonSummary(dungeon, 1, 1, 1);

        AssertRemoved(adventure, adventureRoom, adventureMonster);
        AssertRemoved(dungeon, dungeonRoom, dungeonMonster);

        AssertOrder(
            CleanupStart, Removal, CleanupComplete,
            CleanupStart, Removal, CleanupComplete);
    }

    #endregion
}