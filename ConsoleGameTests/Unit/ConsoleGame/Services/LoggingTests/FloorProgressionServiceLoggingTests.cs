using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class FloorProgressionServiceLoggingTests
{
    private readonly Mock<IFloorFactory> _floorFactoryMock = new();
    private readonly Mock<IItemFactory> _itemFactoryMock = new();
    private readonly Mock<ILootService> _lootServiceMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private readonly Mock<ILogger<FloorProgressionService>> _loggerMock = new();
    private FloorProgressionService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        _service = new FloorProgressionService(_floorFactoryMock.Object, _lootServiceMock.Object, _loggerMock.Object);
    }

    private Floor CreateFloor(int level, bool hasEntrance = true)
    {
        return new Floor(_itemFactoryMock.Object, _randomProviderMock.Object)
        {
            Level = level,
            Rooms = [new Room(hasEntrance ? "Entrance" : "Battle Room", "Test room")]
        };
    }

    private GameSession CreateSession(int level = 1, bool campaign = false)
    {
        var player = new Player
        {
            Name = "Test Player",
            Archetype = new Archetype { Name = "Warrior", HealthBase = 10, ArchetypeType = ArchetypeType.Martial }
        };
        player.Initialize();
        player.Level = level;
        var floor = CreateFloor(level);
        player.CurrentRoom = floor.GetEntrance();
        return new GameSession(player, floor, campaign);
    }

    private static Monster AddMonster(GameSession session, int health = 0, string name = "Goblin")
    {
        var room = session.CurrentFloor.GetEntrance();
        var monster = new Monster { Name = name, CurrentHealth = health, Room = room };
        room.Monsters.Add(monster);
        session.CurrentFloor.Monsters.Add(monster);
        return monster;
    }

    private Floor SetupNextFloor(GameSession session, bool randomMap = false)
    {
        var nextFloor = CreateFloor(session.Player.Level + 1);
        _floorFactoryMock.Setup(f => f.CreateFloor(session.Player.Level + 1, session.IsCampaign, randomMap)).Returns(nextFloor);
        return nextFloor;
    }

    private void AssertLog(LogLevel level, string template, Times times, params (string Key, object? Value)[] properties)
    {
        _loggerMock.Verify(l => l.Log(level, It.IsAny<EventId>(), It.Is<It.IsAnyType>((state, type) => MatchesLog(state, template, properties)),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), times);
    }

    private static bool MatchesLog(object state, string template, (string Key, object? Value)[] properties)
    {
        if (state is not IEnumerable<KeyValuePair<string, object?>> values)
            return false;

        var entries = values.ToList();
        return entries.Any(e => e.Key == "{OriginalFormat}" && Equals(e.Value, template)) &&
            properties.All(p => entries.Any(e => e.Key == p.Key && Equals(e.Value, p.Value)));
    }

    private void AssertNoLogging()
    {
        _loggerMock.Verify(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never());
    }

    private void AssertNoSuccessLogging()
    {
        _loggerMock.Verify(l => l.Log(LogLevel.Information, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never());
    }

    private void AssertNoRewardCalls() => _lootServiceMock.Verify(l => l.LootMonster(It.IsAny<GameSession>(), It.IsAny<IMonster>(), It.IsAny<bool>()), Times.Never());
    private void AssertNoFloorCalls() => _floorFactoryMock.Verify(f => f.CreateFloor(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never());

    private const string Attempt = "Attempting floor advancement for player {PlayerName}. Current floor: {FloorLevel}, Campaign: {Campaign}, Random map: {RandomMap}";
    private const string Preparing = "Preparing floor {NextFloorLevel} for player {PlayerName}. Current floor: {CurrentFloorLevel}";
    private const string Prepared = "Prepared floor {NextFloorLevel} for player {PlayerName}. Entrance: {RoomName}";
    private const string Transferred = "Transferred merchant state to floor {NextFloorLevel}. Has met merchant: {HasMetMerchant}, Has received starter pack: {HasReceivedStarterPack}";
    private const string RewardsStart = "Collecting remaining rewards for player {PlayerName} on floor {FloorLevel}. Monsters to process: {MonsterCount}";
    private const string RewardsComplete = "Completed remaining reward collection for player {PlayerName} on floor {FloorLevel}. Monsters processed: {MonsterCount}";
    private const string Advanced = "Player {PlayerName} advanced from floor {PreviousFloorLevel} to floor {CurrentFloorLevel}. Player level: {PreviousPlayerLevel} -> {CurrentPlayerLevel}";
    private const string FinalAttempt = "Final campaign floor cleared by player {PlayerName}. Collecting remaining rewards before campaign completion.";
    private const string CampaignComplete = "Player {PlayerName} completed the campaign on floor {FloorLevel}. Player level: {PlayerLevel}";

    // Constructor validation

    [TestMethod]
    public void Constructor_NullFloorFactory_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new FloorProgressionService(null!, _lootServiceMock.Object, _loggerMock.Object));
        Assert.AreEqual("floorFactory", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLootService_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new FloorProgressionService(_floorFactoryMock.Object, null!, _loggerMock.Object));
        Assert.AreEqual("lootService", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new FloorProgressionService(_floorFactoryMock.Object, _lootServiceMock.Object, null!));
        Assert.AreEqual("logger", exception.ParamName);
    }

    // Advancement validation

    [TestMethod]
    public void AdvanceToNextFloor_NullSession_DoesNotLogAdvancement()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _service.AdvanceToNextFloor(null!, false));
        Assert.AreEqual("session", exception.ParamName);
        AssertNoLogging();
        AssertNoFloorCalls();
        AssertNoRewardCalls();
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AdvanceToNextFloor_ValidSession_LogsAdvancementAttempt(bool campaign, bool randomMap)
    {
        var session = CreateSession(5, campaign);
        var nextFloor = CreateFloor(6);
        _floorFactoryMock.Setup(f => f.CreateFloor(6, campaign, randomMap)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, Attempt, Times.Once(), ("PlayerName", session.Player.Name), ("FloorLevel", 5), ("Campaign", campaign), ("RandomMap", randomMap));
            AssertNoSuccessLogging();
        }).Returns(nextFloor);

        _service.AdvanceToNextFloor(session, randomMap);

        _floorFactoryMock.Verify(f => f.CreateFloor(6, campaign, randomMap), Times.Once());
    }

    [TestMethod]
    [DataRow(AdventureStatus.Quit)]
    [DataRow(AdventureStatus.PlayerDead)]
    [DataRow(AdventureStatus.Completed)]
    public void AdvanceToNextFloor_InactiveSession_LogsRejection(AdventureStatus status)
    {
        var session = CreateSession();
        session.End(status);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual("The adventure is no longer running.", exception.Message);
        AssertLog(LogLevel.Debug, "Floor advancement rejected for player {PlayerName}: Session status {SessionStatus} is not running.", Times.Once(), ("PlayerName", session.Player.Name), ("SessionStatus", status));
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoRewardCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_DefeatedPlayer_LogsRejection()
    {
        var session = CreateSession();
        session.Player.CurrentHealth = 0;

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual("A defeated player cannot advance.", exception.Message);
        AssertLog(LogLevel.Debug, "Floor advancement rejected for player {PlayerName}: Player is defeated. Current health: {CurrentHealth}", Times.Once(), ("PlayerName", session.Player.Name), ("CurrentHealth", session.Player.CurrentHealth));
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoRewardCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_UnclearedFloor_LogsRejection()
    {
        var session = CreateSession();
        AddMonster(session, 10);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual("All monsters must be defeated before advancing.", exception.Message);
        AssertLog(LogLevel.Debug, "Floor advancement rejected for player {PlayerName}: Floor {FloorLevel} is not cleared.", Times.Once(), ("PlayerName", session.Player.Name), ("FloorLevel", 1));
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoRewardCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_NotAtEntrance_LogsRejection()
    {
        var session = CreateSession();
        session.Player.CurrentRoom = new Room("Battle Room", "Not the entrance");

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual("You must return to the entrance before advancing.", exception.Message);
        AssertLog(LogLevel.Debug, "Floor advancement rejected for player {PlayerName}: Player has not returned to the entrance. Current room: {RoomName}", Times.Once(), ("PlayerName", session.Player.Name), ("RoomName", "Battle Room"));
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoRewardCalls();
    }

    // Successful advancement

    [TestMethod]
    public void AdvanceToNextFloor_Success_LogsNextFloorPreparation()
    {
        var session = CreateSession(5, true);
        var nextFloor = CreateFloor(6);
        _floorFactoryMock.Setup(f => f.CreateFloor(6, true, false)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, Preparing, Times.Once(), ("NextFloorLevel", 6), ("PlayerName", session.Player.Name), ("CurrentFloorLevel", 5));
            AssertLog(LogLevel.Debug, Prepared, Times.Never());
        }).Returns(nextFloor);

        _service.AdvanceToNextFloor(session, false);

        _floorFactoryMock.Verify(f => f.CreateFloor(6, true, false), Times.Once());
    }

    [TestMethod]
    public void AdvanceToNextFloor_Success_LogsPreparedFloor()
    {
        var session = CreateSession(5);
        var nextFloor = SetupNextFloor(session);

        _service.AdvanceToNextFloor(session, false);

        AssertLog(LogLevel.Debug, Prepared, Times.Once(), ("NextFloorLevel", 6), ("PlayerName", session.Player.Name), ("RoomName", nextFloor.GetEntrance().Name));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AdvanceToNextFloor_Success_LogsTransferredMerchantState(bool hasMetMerchant, bool hasReceivedStarterPack)
    {
        var session = CreateSession();
        session.CurrentFloor.HasMetMerchant = hasMetMerchant;
        session.CurrentFloor.HasReceivedStarterPack = hasReceivedStarterPack;
        var nextFloor = SetupNextFloor(session);

        _service.AdvanceToNextFloor(session, false);

        Assert.AreEqual(hasMetMerchant, nextFloor.HasMetMerchant);
        Assert.AreEqual(hasReceivedStarterPack, nextFloor.HasReceivedStarterPack);
        AssertLog(LogLevel.Debug, Transferred, Times.Once(), ("NextFloorLevel", 2), ("HasMetMerchant", hasMetMerchant), ("HasReceivedStarterPack", hasReceivedStarterPack));
    }

    [TestMethod]
    public void AdvanceToNextFloor_Success_LogsRewardCollectionStart()
    {
        var session = CreateSession();
        var monster = AddMonster(session);
        SetupNextFloor(session);
        _lootServiceMock.Setup(l => l.LootMonster(session, monster, false)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, RewardsStart, Times.Once(), ("PlayerName", session.Player.Name), ("FloorLevel", 1), ("MonsterCount", 1));
            AssertLog(LogLevel.Debug, RewardsComplete, Times.Never());
            AssertNoSuccessLogging();
        });

        _service.AdvanceToNextFloor(session, false);

        _lootServiceMock.Verify(l => l.LootMonster(session, monster, false), Times.Once());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void AdvanceToNextFloor_Success_LogsRewardCollectionCompletion(int monsterCount)
    {
        var session = CreateSession();
        var monsters = Enumerable.Range(0, monsterCount).Select(i => AddMonster(session, name: $"Goblin {i}")).ToList();
        SetupNextFloor(session);

        _service.AdvanceToNextFloor(session, false);

        AssertLog(LogLevel.Debug, RewardsComplete, Times.Once(), ("PlayerName", session.Player.Name), ("FloorLevel", 1), ("MonsterCount", monsterCount));
        foreach (var monster in monsters)
            _lootServiceMock.Verify(l => l.LootMonster(session, monster, false), Times.Once());
        _lootServiceMock.Verify(l => l.LootMonster(session, It.IsAny<IMonster>(), false), Times.Exactly(monsterCount));
    }

    [TestMethod]
    public void AdvanceToNextFloor_Success_LogsCompletedAdvancement()
    {
        var session = CreateSession(5, true);
        var nextFloor = SetupNextFloor(session);

        _service.AdvanceToNextFloor(session, false);

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), session.Player.CurrentRoom);
        Assert.AreEqual(6, session.Player.Level);
        Assert.AreEqual(AdventureStatus.Running, session.Status);
        AssertLog(LogLevel.Information, Advanced, Times.Once(), ("PlayerName", session.Player.Name), ("PreviousFloorLevel", 5), ("CurrentFloorLevel", 6), ("PreviousPlayerLevel", 5), ("CurrentPlayerLevel", 6));
    }

    // Campaign completion

    [TestMethod]
    public void AdvanceToNextFloor_FinalCampaignFloor_LogsCompletionAttempt()
    {
        var session = CreateSession(20, true);
        var monster = AddMonster(session);
        _lootServiceMock.Setup(l => l.LootMonster(session, monster, false)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, FinalAttempt, Times.Once(), ("PlayerName", session.Player.Name));
            AssertNoSuccessLogging();
            Assert.AreEqual(AdventureStatus.Running, session.Status);
        });

        _service.AdvanceToNextFloor(session, false);

        _lootServiceMock.Verify(l => l.LootMonster(session, monster, false), Times.Once());
    }

    [TestMethod]
    public void AdvanceToNextFloor_FinalCampaignFloor_LogsCampaignCompletion()
    {
        var session = CreateSession(20, true);
        var originalFloor = session.CurrentFloor;
        var monster = AddMonster(session);

        _service.AdvanceToNextFloor(session, false);

        Assert.AreEqual(AdventureStatus.Completed, session.Status);
        Assert.AreEqual(20, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        AssertLog(LogLevel.Information, CampaignComplete, Times.Once(), ("PlayerName", session.Player.Name), ("FloorLevel", 20), ("PlayerLevel", 20));
        AssertLog(LogLevel.Information, Advanced, Times.Never());
        _lootServiceMock.Verify(l => l.LootMonster(session, monster, false), Times.Once());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AdvanceToNextFloor_FinalCampaignFloor_DoesNotLogNextFloorPreparation(bool randomMap)
    {
        var session = CreateSession(20, true);

        _service.AdvanceToNextFloor(session, randomMap);

        AssertNoFloorCalls();
        AssertLog(LogLevel.Debug, Preparing, Times.Never());
        AssertLog(LogLevel.Debug, Prepared, Times.Never());
        AssertLog(LogLevel.Debug, Transferred, Times.Never());
        Assert.AreEqual(AdventureStatus.Completed, session.Status);
    }

    // Failure handling

    [TestMethod]
    public void AdvanceToNextFloor_FloorGenerationFails_DoesNotLogSuccess()
    {
        var session = CreateSession();
        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;
        AddMonster(session);
        var failure = new InvalidOperationException("Generation failed.");
        _floorFactoryMock.Setup(f => f.CreateFloor(2, false, false)).Throws(failure);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));
        Assert.AreSame(failure, exception);

        AssertNoSuccessLogging();
        AssertLog(LogLevel.Debug, RewardsComplete, Times.Never());
        AssertLog(LogLevel.Debug, Prepared, Times.Never());
        AssertNoRewardCalls();
        Assert.AreEqual(1, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
        Assert.AreEqual(AdventureStatus.Running, session.Status);
    }

    [TestMethod]
    public void AdvanceToNextFloor_NextFloorMissingEntrance_DoesNotLogSuccess()
    {
        var session = CreateSession();
        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;
        AddMonster(session);
        var invalidFloor = CreateFloor(2, false);
        _floorFactoryMock.Setup(f => f.CreateFloor(2, false, false)).Returns(invalidFloor);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));
        Assert.AreEqual("Floor is missing an entrance!", exception.Message);

        AssertNoSuccessLogging();
        AssertLog(LogLevel.Debug, RewardsComplete, Times.Never());
        AssertLog(LogLevel.Debug, Prepared, Times.Never());
        AssertNoRewardCalls();
        Assert.AreEqual(1, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
        Assert.AreEqual(AdventureStatus.Running, session.Status);
    }

    [TestMethod]
    public void AdvanceToNextFloor_RewardCollectionFails_DoesNotLogSuccess()
    {
        var session = CreateSession();
        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;
        var monster = AddMonster(session);
        SetupNextFloor(session);
        var failure = new InvalidOperationException("Reward collection failed.");
        _lootServiceMock.Setup(l => l.LootMonster(session, monster, false)).Throws(failure);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));
        Assert.AreSame(failure, exception);

        AssertNoSuccessLogging();
        AssertLog(LogLevel.Debug, RewardsComplete, Times.Never());
        AssertLog(LogLevel.Debug, RewardsStart, Times.Once(), ("MonsterCount", 1));
        _lootServiceMock.Verify(l => l.LootMonster(session, monster, false), Times.Once());
        Assert.AreEqual(1, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
        Assert.AreEqual(AdventureStatus.Running, session.Status);
    }

    [TestMethod]
    public void AdvanceToNextFloor_FinalCampaignRewardCollectionFails_DoesNotLogCompletion()
    {
        var session = CreateSession(20, true);
        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;
        var monster = AddMonster(session);
        var failure = new InvalidOperationException("Reward collection failed.");
        _lootServiceMock.Setup(l => l.LootMonster(session, monster, false)).Throws(failure);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreSame(failure, exception);
        AssertLog(LogLevel.Debug, FinalAttempt, Times.Once());
        AssertLog(LogLevel.Debug, RewardsStart, Times.Once(), ("MonsterCount", 1));
        AssertLog(LogLevel.Debug, RewardsComplete, Times.Never());
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        Assert.AreEqual(AdventureStatus.Running, session.Status);
        Assert.AreEqual(20, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
    }
}