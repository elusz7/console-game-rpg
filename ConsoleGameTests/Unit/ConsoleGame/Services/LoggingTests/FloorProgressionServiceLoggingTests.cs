using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class FloorProgressionServiceLoggingTests
{
    private readonly Mock<IFloorFactory> _floorFactoryMock = new();
    private readonly Mock<IItemFactory> _itemFactoryMock = new();
    private readonly Mock<ILootService> _lootServiceMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private readonly Mock<ILogger<FloorProgressionService>> _loggerMock = new();
    private readonly Mock<IMonsterScalingProfileService> _scalingServiceMock = new();
    private readonly MonsterScalingProfile _scalingProfile = new(10, 50);
    private FloorProgressionService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        _scalingServiceMock.Setup(s => s.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()))
            .Returns(_scalingProfile);

        _service = new FloorProgressionService(_floorFactoryMock.Object, _lootServiceMock.Object, _loggerMock.Object,
            _scalingServiceMock.Object);
    }

    private Floor CreateFloor(int level, bool hasEntrance = true)
    {
        var merchant = new Merchant(_itemFactoryMock.Object)
        {
            HasMetMerchant = true
        };
        return new Floor(_randomProviderMock.Object, merchant)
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
        _floorFactoryMock
            .Setup(f => f.CreateFloor(session.Player.Level + 1, session.IsCampaign, randomMap, _scalingProfile))
            .Returns(nextFloor);
        return nextFloor;
    }

    private sealed record Entry(
        LogLevel Level,
        string Template,
        IReadOnlyDictionary<string, object?> Properties,
        Exception? Exception);

    private List<Entry> Logs() => _loggerMock.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i =>
        {
            var state = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key,
                p => p.Value);
            return new Entry((LogLevel)i.Arguments[0], (string)state["{OriginalFormat}"]!, state,
                (Exception?)i.Arguments[3]);
        }).ToList();

    private void AssertLog(LogLevel level, string template, Times times,
        params (string Key, object? Value)[] properties)
    {
        _loggerMock.Verify(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, type) => MatchesTemplate(state, template)),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), times);

        foreach (var log in Logs().Where(l => l.Template == template))
        {
            Assert.AreEqual(level, log.Level, template);
            Assert.IsNull(log.Exception, template);
            foreach (var (key, value) in properties)
            {
                Assert.IsTrue(log.Properties.TryGetValue(key, out var actual), $"Missing {key}: {template}");
                Assert.AreEqual(value, actual, $"Incorrect {key}: {template}");
            }
        }
    }

    private static bool MatchesTemplate(object state, string template) =>
        state is IEnumerable<KeyValuePair<string, object?>> values &&
        values.Any(e => e.Key == "{OriginalFormat}" && Equals(e.Value, template));

    private void AssertNoLogging() => Assert.AreEqual(0, Logs().Count);

    private void AssertNoSuccessLogging()
    {
        Assert.IsFalse(Logs().Any(l => l.Level == LogLevel.Information || l.Template is Advanced or CampaignComplete),
            "Unexpected successful progression event.");
    }

    private void AssertEventSequence(params string[] expected) =>
        CollectionAssert.AreEqual(expected, Logs().Select(l => l.Template).ToArray());

    private void AssertNoRewardCalls()
    {
        _lootServiceMock.Verify(l => l.CollectRemainingRewards(It.IsAny<GameSession>()), Times.Never());
        _lootServiceMock.VerifyNoOtherCalls();
    }

    private void AssertRewardCollection(GameSession session, int count = 1)
    {
        _lootServiceMock.Verify(l => l.CollectRemainingRewards(session), Times.Exactly(count));
        _lootServiceMock.VerifyNoOtherCalls();
    }

    private void AssertNoRewardLogging()
    {
        AssertLog(LogLevel.Debug, RewardsStart, Times.Never());
        AssertLog(LogLevel.Debug, RewardsComplete, Times.Never());
    }

    private void AssertNoFloorCalls() => _floorFactoryMock.Verify(
        f => f.CreateFloor(It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<MonsterScalingProfile>()),
        Times.Never());

    private void AssertNoScalingCalls()
    {
        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(It.IsAny<Player>(), It.IsAny<int>()), Times.Never());
        _scalingServiceMock.Verify(s => s.CreateProfile(It.IsAny<Player>()), Times.Never());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    private const string Attempt =
        "Attempting floor advancement for player {PlayerName}. Current floor: {FloorLevel}, Campaign: {Campaign}, Random map: {RandomMap}";

    private const string Preparing =
        "Preparing floor {NextFloorLevel} for player {PlayerName}. Current floor: {CurrentFloorLevel}";

    private const string Scaling =
        "Monster scaling profile for floor {NextFloorLevel}. Base damage: {BaseDamage}, Expected maximum health: {MaxHealth}";

    private const string Prepared = "Prepared floor {NextFloorLevel} for player {PlayerName}. Entrance: {RoomName}";

    private const string Transferred =
        "Transferred merchant state to floor {NextFloorLevel}. Has met merchant: {HasMetMerchant}, Has received starter pack: {HasReceivedStarterPack}";

    private const string RewardsStart =
        "Collecting remaining rewards for player {PlayerName} on floor {FloorLevel}. Monsters to process: {MonsterCount}";

    private const string RewardsComplete =
        "Completed remaining reward collection for player {PlayerName} on floor {FloorLevel}. Monsters processed: {MonsterCount}";

    private const string Advanced =
        "Player {PlayerName} advanced from floor {PreviousFloorLevel} to floor {CurrentFloorLevel}. Player level: {PreviousPlayerLevel} -> {CurrentPlayerLevel}";

    private const string FinalAttempt =
        "Final campaign floor cleared by player {PlayerName}. Collecting remaining rewards before campaign completion.";

    private const string CampaignComplete =
        "Player {PlayerName} completed the campaign on floor {FloorLevel}. Player level: {PlayerLevel}";

    // Constructor validation

    [TestMethod]
    public void Constructor_NullFloorFactory_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new FloorProgressionService(null!, _lootServiceMock.Object, _loggerMock.Object,
                _scalingServiceMock.Object));
        Assert.AreEqual("floorFactory", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLootService_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new FloorProgressionService(_floorFactoryMock.Object, null!, _loggerMock.Object,
                _scalingServiceMock.Object));
        Assert.AreEqual("lootService", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new FloorProgressionService(_floorFactoryMock.Object, _lootServiceMock.Object, null!,
                _scalingServiceMock.Object));
        Assert.AreEqual("logger", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullScalingService_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new FloorProgressionService(_floorFactoryMock.Object, _lootServiceMock.Object, _loggerMock.Object, null!));

        Assert.AreEqual("monsterScalingProfileService", exception.ParamName);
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
        AssertNoScalingCalls();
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
        _floorFactoryMock.Setup(f => f.CreateFloor(6, campaign, randomMap, _scalingProfile)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, Attempt, Times.Once(), ("PlayerName", session.Player.Name), ("FloorLevel", 5),
                ("Campaign", campaign), ("RandomMap", randomMap));
            AssertNoSuccessLogging();
        }).Returns(nextFloor);

        _service.AdvanceToNextFloor(session, randomMap);

        _floorFactoryMock.Verify(f => f.CreateFloor(6, campaign, randomMap, _scalingProfile), Times.Once());

        AssertRewardCollection(session);
        AssertNoRewardLogging();
    }

    [TestMethod]
    [DataRow(ExplorationStatus.Quit)]
    [DataRow(ExplorationStatus.PlayerDead)]
    [DataRow(ExplorationStatus.Completed)]
    public void AdvanceToNextFloor_InactiveSession_LogsRejection(ExplorationStatus status)
    {
        var session = CreateSession();
        session.End(status);

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual("The adventure is no longer running.", exception.Message);
        AssertLog(LogLevel.Debug,
            "Floor advancement rejected for player {PlayerName}: Session status {SessionStatus} is not running.",
            Times.Once(), ("PlayerName", session.Player.Name), ("SessionStatus", status));
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoRewardCalls();
        AssertNoScalingCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_DefeatedPlayer_LogsRejection()
    {
        var session = CreateSession();
        session.Player.CurrentHealth = 0;

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual("A defeated player cannot advance.", exception.Message);
        AssertLog(LogLevel.Debug,
            "Floor advancement rejected for player {PlayerName}: Player is defeated. Current health: {CurrentHealth}",
            Times.Once(), ("PlayerName", session.Player.Name), ("CurrentHealth", session.Player.CurrentHealth));
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoRewardCalls();
        AssertNoScalingCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_UnclearedFloor_LogsRejection()
    {
        var session = CreateSession();
        AddMonster(session, 10);

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual("All monsters must be defeated before advancing.", exception.Message);
        AssertLog(LogLevel.Debug,
            "Floor advancement rejected for player {PlayerName}: Floor {FloorLevel} is not cleared.", Times.Once(),
            ("PlayerName", session.Player.Name), ("FloorLevel", 1));
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoRewardCalls();
        AssertNoScalingCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_NotAtEntrance_LogsRejection()
    {
        var session = CreateSession();
        session.Player.CurrentRoom = new Room("Battle Room", "Not the entrance");

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreEqual("You must return to the entrance before advancing.", exception.Message);
        AssertLog(LogLevel.Debug,
            "Floor advancement rejected for player {PlayerName}: Player has not returned to the entrance. Current room: {RoomName}",
            Times.Once(), ("PlayerName", session.Player.Name), ("RoomName", "Battle Room"));
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoRewardCalls();
        AssertNoScalingCalls();
    }

    // Successful advancement

    [TestMethod]
    public void AdvanceToNextFloor_Success_LogsNextFloorPreparation()
    {
        var session = CreateSession(5, true);
        var nextFloor = CreateFloor(6);

        _scalingServiceMock.Setup(s => s.CreateProfileAtLevel(session.Player, 6)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, Preparing, Times.Never());
            AssertLog(LogLevel.Debug, Scaling, Times.Never());

            AssertLog(LogLevel.Debug, Prepared, Times.Never());
            AssertNoSuccessLogging();

            Assert.AreEqual(5, session.Player.Level);
        }).Returns(_scalingProfile);

        _floorFactoryMock.Setup(f => f.CreateFloor(6, true, false, _scalingProfile)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, Preparing, Times.Once(), ("NextFloorLevel", 6),
                ("PlayerName", session.Player.Name), ("CurrentFloorLevel", 5));

            AssertLog(LogLevel.Debug, Prepared, Times.Never());

            AssertLog(LogLevel.Debug, Scaling, Times.Once(), ("NextFloorLevel", 6),
                ("BaseDamage", _scalingProfile.BaseDamage), ("MaxHealth", _scalingProfile.MaxHealth));
            _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(session.Player, 6), Times.Once());
        }).Returns(nextFloor);

        _service.AdvanceToNextFloor(session, false);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(session.Player, 6), Times.Once());
        _floorFactoryMock.Verify(f => f.CreateFloor(6, true, false, _scalingProfile), Times.Once());

        AssertRewardCollection(session);
        AssertNoRewardLogging();
    }

    [TestMethod]
    public void AdvanceToNextFloor_Success_LogsPreparedFloor()
    {
        var session = CreateSession(5);
        var nextFloor = SetupNextFloor(session);

        _service.AdvanceToNextFloor(session, false);

        AssertLog(LogLevel.Debug, Prepared, Times.Once(), ("NextFloorLevel", 6), ("PlayerName", session.Player.Name),
            ("RoomName", nextFloor.GetEntrance().Name));

        AssertRewardCollection(session);
        AssertNoRewardLogging();
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void AdvanceToNextFloor_Success_LogsTransferredMerchantState(bool hasMetMerchant,
        bool hasReceivedStarterPack)
    {
        var session = CreateSession();
        session.CurrentFloor.Merchant.HasMetMerchant = hasMetMerchant;
        session.CurrentFloor.Merchant.HasReceivedStarterPack = hasReceivedStarterPack;
        var nextFloor = SetupNextFloor(session);

        _service.AdvanceToNextFloor(session, false);

        Assert.AreEqual(hasMetMerchant, nextFloor.Merchant.HasMetMerchant);
        Assert.AreEqual(hasReceivedStarterPack, nextFloor.Merchant.HasReceivedStarterPack);
        AssertLog(LogLevel.Debug, Transferred, Times.Once(), ("NextFloorLevel", 2), ("HasMetMerchant", hasMetMerchant),
            ("HasReceivedStarterPack", hasReceivedStarterPack));

        AssertRewardCollection(session);
        AssertNoRewardLogging();
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(5)]
    public void AdvanceToNextFloor_Success_DelegatesRewardCollectionWithoutDuplicateLogging(int monsterCount)
    {
        var session = CreateSession();

        for (var index = 0; index < monsterCount; index++)
            AddMonster(session, name: $"Goblin {index + 1}");

        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;

        var nextFloor = SetupNextFloor(session);

        _lootServiceMock.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                // Floor preparation and merchant transfer are complete,
                // but progression has not yet been committed.
                AssertEventSequence(Attempt, Preparing, Scaling, Prepared, Transferred);

                AssertNoSuccessLogging();
                AssertNoRewardLogging();

                Assert.AreSame(originalFloor, session.CurrentFloor);
                Assert.AreSame(originalRoom, session.Player.CurrentRoom);

                Assert.AreEqual(1, session.Player.Level);
                Assert.AreEqual(monsterCount, session.CurrentFloor.Monsters.Count);
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
            });

        _service.AdvanceToNextFloor(session, false);

        AssertEventSequence(Attempt, Preparing, Scaling, Prepared, Transferred, Advanced);

        AssertNoRewardLogging();
        AssertRewardCollection(session);

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), session.Player.CurrentRoom);
        Assert.AreEqual(2, session.Player.Level);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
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
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        AssertLog(LogLevel.Information, Advanced, Times.Once(), ("PlayerName", session.Player.Name),
            ("PreviousFloorLevel", 5), ("CurrentFloorLevel", 6), ("PreviousPlayerLevel", 5), ("CurrentPlayerLevel", 6));

        AssertRewardCollection(session);
        AssertNoRewardLogging();
    }

    // Campaign completion

    [TestMethod]
    public void AdvanceToNextFloor_FinalCampaignFloor_LogsCompletionAttempt()
    {
        var session = CreateSession(20, true);

        AddMonster(session);

        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;

        _lootServiceMock.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                AssertLog(LogLevel.Debug, FinalAttempt, Times.Once(),
                    ("PlayerName", session.Player.Name));

                AssertEventSequence(Attempt, FinalAttempt);

                AssertNoRewardLogging();
                AssertNoSuccessLogging();

                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(20, session.Player.Level);

                Assert.AreSame(originalFloor, session.CurrentFloor);
                Assert.AreSame(originalRoom, session.Player.CurrentRoom);
            });

        _service.AdvanceToNextFloor(session, false);

        AssertRewardCollection(session);
        AssertNoRewardLogging();

        Assert.AreEqual(ExplorationStatus.Completed, session.Status);

        AssertNoFloorCalls();
        AssertNoScalingCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_FinalCampaignFloor_LogsCampaignCompletion()
    {
        var session = CreateSession(20, true);
        var originalFloor = session.CurrentFloor;

        AddMonster(session);

        _service.AdvanceToNextFloor(session, false);

        Assert.AreEqual(ExplorationStatus.Completed, session.Status);
        Assert.AreEqual(20, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);

        AssertLog(LogLevel.Information, CampaignComplete, Times.Once(),
            ("PlayerName", session.Player.Name),
            ("FloorLevel", 20),
            ("PlayerLevel", 20));

        AssertLog(LogLevel.Information, Advanced, Times.Never());

        AssertRewardCollection(session);
        AssertNoRewardLogging();

        AssertNoFloorCalls();
        AssertNoScalingCalls();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AdvanceToNextFloor_FinalCampaignFloor_DoesNotLogNextFloorPreparation(bool randomMap)
    {
        var session = CreateSession(20, true);

        _service.AdvanceToNextFloor(session, randomMap);

        AssertNoFloorCalls();
        AssertNoScalingCalls();

        AssertLog(LogLevel.Debug, Preparing, Times.Never());
        AssertLog(LogLevel.Debug, Scaling, Times.Never());
        AssertLog(LogLevel.Debug, Prepared, Times.Never());
        AssertLog(LogLevel.Debug, Transferred, Times.Never());

        AssertLog(LogLevel.Information, Advanced, Times.Never());

        AssertNoRewardLogging();
        AssertRewardCollection(session);

        Assert.AreEqual(ExplorationStatus.Completed, session.Status);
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
        _floorFactoryMock.Setup(f => f.CreateFloor(2, false, false, _scalingProfile)).Throws(failure);

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));
        Assert.AreSame(failure, exception);

        AssertNoSuccessLogging();
        AssertLog(LogLevel.Debug, RewardsComplete, Times.Never());
        AssertLog(LogLevel.Debug, Prepared, Times.Never());
        AssertNoRewardLogging();
        Assert.AreEqual(1, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(session.Player, 2), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_NextFloorMissingEntrance_DoesNotLogSuccess()
    {
        var session = CreateSession();
        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;
        AddMonster(session);
        var invalidFloor = CreateFloor(2, false);
        _floorFactoryMock.Setup(f => f.CreateFloor(2, false, false, _scalingProfile)).Returns(invalidFloor);

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));
        Assert.AreEqual("Floor is missing an entrance!", exception.Message);

        AssertNoSuccessLogging();
        AssertLog(LogLevel.Debug, RewardsComplete, Times.Never());
        AssertLog(LogLevel.Debug, Prepared, Times.Never());
        AssertNoRewardLogging();
        Assert.AreEqual(1, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(session.Player, 2), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_RewardCollectionFails_DoesNotLogSuccess()
    {
        var session = CreateSession();

        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;

        AddMonster(session);

        SetupNextFloor(session);

        var failure = new InvalidOperationException("Reward collection failed.");

        _lootServiceMock.Setup(l => l.CollectRemainingRewards(session))
            .Throws(failure);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.AdvanceToNextFloor(session, false));

        Assert.AreSame(failure, exception);

        AssertEventSequence(Attempt, Preparing, Scaling, Prepared, Transferred);

        AssertNoSuccessLogging();
        AssertNoRewardLogging();

        AssertRewardCollection(session);

        Assert.AreEqual(1, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(session.Player, 2), Times.Once());
        _scalingServiceMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_FinalCampaignRewardCollectionFails_DoesNotLogCompletion()
    {
        var session = CreateSession(20, true);

        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;

        AddMonster(session);

        var failure = new InvalidOperationException("Reward collection failed.");

        _lootServiceMock.Setup(l => l.CollectRemainingRewards(session))
            .Throws(failure);

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.AdvanceToNextFloor(session, false));

        Assert.AreSame(failure, exception);

        AssertLog(LogLevel.Debug, FinalAttempt, Times.Once());

        AssertEventSequence(Attempt, FinalAttempt);

        AssertNoRewardLogging();
        AssertNoSuccessLogging();

        AssertRewardCollection(session);

        AssertNoFloorCalls();
        AssertNoScalingCalls();

        Assert.AreEqual(ExplorationStatus.Running, session.Status);
        Assert.AreEqual(20, session.Player.Level);

        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
    }

    [TestMethod]
    public void AdvanceToNextFloor_ScalingProfileCreationFails_DoesNotLogSuccess()
    {
        var session = CreateSession();
        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;
        var originalInventory = session.Player.Inventory;

        var startingHealth = session.Player.CurrentHealth;
        var startingMaxHealth = session.Player.MaxHealth;
        var startingGold = session.Player.Inventory.Gold;
        var startingCapacity = session.Player.Inventory.Capacity;

        AddMonster(session);

        var failure = new InvalidOperationException("Scaling profile creation failed.");

        _scalingServiceMock.Setup(s => s.CreateProfileAtLevel(session.Player, 2)).Throws(failure);

        var exception =
            Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        Assert.AreSame(failure, exception);

        AssertLog(LogLevel.Debug, Attempt, Times.Once(), ("PlayerName", session.Player.Name), ("FloorLevel", 1),
            ("Campaign", false), ("RandomMap", false));

        AssertLog(LogLevel.Debug, Preparing, Times.Never());
        AssertLog(LogLevel.Debug, Scaling, Times.Never());

        AssertLog(LogLevel.Debug, Prepared, Times.Never());
        AssertLog(LogLevel.Debug, Transferred, Times.Never());
        AssertLog(LogLevel.Debug, RewardsStart, Times.Never());
        AssertLog(LogLevel.Debug, RewardsComplete, Times.Never());

        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoRewardLogging();

        Assert.AreEqual(1, session.Player.Level);
        Assert.AreEqual(startingHealth, session.Player.CurrentHealth);
        Assert.AreEqual(startingMaxHealth, session.Player.MaxHealth);
        Assert.AreEqual(startingGold, session.Player.Inventory.Gold);
        Assert.AreEqual(startingCapacity, session.Player.Inventory.Capacity);

        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
        Assert.AreSame(originalInventory, session.Player.Inventory);

        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        _scalingServiceMock.Verify(s => s.CreateProfileAtLevel(session.Player, 2), Times.Once());
    }

    [TestMethod]
    public void AdvanceToNextFloor_Success_LogsEntireLifecycleInOrder()
    {
        var session = CreateSession(5, true);

        AddMonster(session);

        SetupNextFloor(session, true);

        _service.AdvanceToNextFloor(session, true);

        AssertEventSequence(
            Attempt,
            Preparing,
            Scaling,
            Prepared,
            Transferred,
            Advanced);

        AssertLog(LogLevel.Debug, Scaling, Times.Once(),
            ("NextFloorLevel", 6),
            ("BaseDamage", 10M),
            ("MaxHealth", 50));

        AssertNoRewardLogging();
        AssertRewardCollection(session);
    }

    [TestMethod]
    public void AdvanceToNextFloor_FinalCampaignFloor_LogsEntireLifecycleInOrder()
    {
        var session = CreateSession(20, true);

        AddMonster(session);

        _service.AdvanceToNextFloor(session, true);

        AssertEventSequence(
            Attempt,
            FinalAttempt,
            CampaignComplete);

        AssertNoRewardLogging();
        AssertRewardCollection(session);

        AssertNoScalingCalls();
        AssertNoFloorCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_NullCurrentRoom_LogsNullRoomName()
    {
        var session = CreateSession();
        session.Player.CurrentRoom = null!;

        Assert.ThrowsException<InvalidOperationException>(() => _service.AdvanceToNextFloor(session, false));

        const string rejection =
            "Floor advancement rejected for player {PlayerName}: Player has not returned to the entrance. Current room: {RoomName}";
        AssertEventSequence(Attempt, rejection);
        AssertLog(LogLevel.Debug, rejection, Times.Once(), ("PlayerName", session.Player.Name), ("RoomName", null));
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoScalingCalls();
        AssertNoRewardCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_LevelOverflow_LogsOnlyAttempt()
    {
        var session = CreateSession(int.MaxValue);

        Assert.ThrowsException<OverflowException>(() => _service.AdvanceToNextFloor(session, false));

        AssertEventSequence(Attempt);
        AssertNoSuccessLogging();
        AssertNoFloorCalls();
        AssertNoScalingCalls();
        AssertNoRewardCalls();
    }

    [TestMethod]
    public void AdvanceToNextFloor_LevelUpFailsAfterRewardCollection_DoesNotLogCompletedAdvancement()
    {
        var session = CreateSession();

        session.Player.MaxHealth = int.MaxValue;

        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;

        AddMonster(session);

        SetupNextFloor(session);

        var rewardsCollected = false;

        _lootServiceMock.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                Assert.AreEqual(1, session.Player.Level);
                Assert.AreSame(originalFloor, session.CurrentFloor);

                AssertNoSuccessLogging();

                rewardsCollected = true;
            });

        Assert.ThrowsException<OverflowException>(() =>
            _service.AdvanceToNextFloor(session, false));

        Assert.IsTrue(rewardsCollected);

        AssertEventSequence(
            Attempt,
            Preparing,
            Scaling,
            Prepared,
            Transferred);

        AssertNoRewardLogging();
        AssertNoSuccessLogging();

        AssertRewardCollection(session);

        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);

        Assert.AreEqual(1, session.Player.Level);
        Assert.AreEqual(int.MaxValue, session.Player.MaxHealth);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
    }

    [TestMethod]
    public void AdvanceToNextFloor_PartialRewardFailure_DoesNotLogCompletedAdvancement()
    {
        var session = CreateSession();

        var boss = new BossMonster
        {
            Name = "Defeated Boss",
            Level = 10,
            CurrentHealth = 0,
            Room = session.CurrentFloor.GetEntrance()
        };

        session.CurrentFloor.Monsters.Add(boss);
        boss.Room.Monsters.Add(boss);

        var second = AddMonster(session, name: "Second Monster");
        var third = AddMonster(session, name: "Third Monster");

        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;
        var originalGold = session.Player.Inventory.Gold;

        SetupNextFloor(session);

        var error = new InvalidOperationException("Second monster reward failed.");

        _lootServiceMock.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                // Simulate rewards committed by LootService before a later failure.
                session.Player.Inventory.Gold += 150M;

                boss.GoldLooted = true;
                boss.IngredientsLooted = true;

                throw error;
            });

        var actual = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.AdvanceToNextFloor(session, false));

        Assert.AreSame(error, actual);

        AssertEventSequence(
            Attempt,
            Preparing,
            Scaling,
            Prepared,
            Transferred);

        AssertNoRewardLogging();
        AssertNoSuccessLogging();

        AssertRewardCollection(session);

        // Previously committed rewards remain intact.
        Assert.AreEqual(originalGold + 150M, session.Player.Inventory.Gold);

        Assert.IsTrue(boss.GoldLooted);
        Assert.IsTrue(boss.IngredientsLooted);

        Assert.IsFalse(second.IngredientsLooted);
        Assert.IsFalse(third.IngredientsLooted);

        // Progression was not committed.
        Assert.AreEqual(1, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, session.Status);
    }

    [TestMethod]
    public void AdvanceToNextFloor_ConsecutiveAdvancements_LogDistinctProjectedScalingProfiles()
    {
        var session = CreateSession();
        var second = CreateFloor(2);
        var third = CreateFloor(3);
        var firstProfile = new MonsterScalingProfile(12.5m, 60);
        var secondProfile = new MonsterScalingProfile(17.75m, 80);
        _scalingServiceMock.Setup(s => s.CreateProfileAtLevel(session.Player, 2)).Returns(firstProfile);
        _scalingServiceMock.Setup(s => s.CreateProfileAtLevel(session.Player, 3)).Returns(secondProfile);
        _floorFactoryMock.Setup(f => f.CreateFloor(2, false, false, firstProfile)).Returns(second);
        _floorFactoryMock.Setup(f => f.CreateFloor(3, false, false, secondProfile)).Returns(third);

        _service.AdvanceToNextFloor(session, false);
        _service.AdvanceToNextFloor(session, false);

        AssertLog(LogLevel.Debug, Scaling, Times.Exactly(2));
        var profiles = Logs().Where(l => l.Template == Scaling).ToList();
        CollectionAssert.AreEqual(new[] { 2, 3 }, profiles.Select(l => (int)l.Properties["NextFloorLevel"]!).ToArray());
        CollectionAssert.AreEqual(new[] { 12.5m, 17.75m },
            profiles.Select(l => (decimal)l.Properties["BaseDamage"]!).ToArray());
        CollectionAssert.AreEqual(new[] { 60, 80 }, profiles.Select(l => (int)l.Properties["MaxHealth"]!).ToArray());
        AssertLog(LogLevel.Information, Advanced, Times.Exactly(2));
        Assert.AreSame(third, session.CurrentFloor);

        AssertRewardCollection(session, 2);
        AssertNoRewardLogging();
    }

    #region Reward collection progression logging regressions

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AdvanceToNextFloor_RewardCollectionFailureThenRetry_LogsAdvancementOnlyOnSuccessfulAttempt(
        bool campaign)
    {
        var session = CreateSession(5, campaign);

        AddMonster(session);

        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;

        var nextFloor = SetupNextFloor(session);

        var failure = new InvalidOperationException("Reward collection failed.");

        var attempts = 0;

        _lootServiceMock.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                Assert.AreEqual(5, session.Player.Level);
                Assert.AreSame(originalFloor, session.CurrentFloor);
                Assert.AreSame(originalRoom, session.Player.CurrentRoom);

                AssertNoSuccessLogging();
                AssertNoRewardLogging();

                if (++attempts == 1)
                    throw failure;
            });

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.AdvanceToNextFloor(session, false));

        Assert.AreSame(failure, exception);

        AssertEventSequence(
            Attempt,
            Preparing,
            Scaling,
            Prepared,
            Transferred);

        AssertNoSuccessLogging();

        Assert.AreEqual(5, session.Player.Level);
        Assert.AreSame(originalFloor, session.CurrentFloor);

        // Retry after the reward collection failure is resolved.
        _service.AdvanceToNextFloor(session, false);

        AssertEventSequence(
            Attempt,
            Preparing,
            Scaling,
            Prepared,
            Transferred,
            Attempt,
            Preparing,
            Scaling,
            Prepared,
            Transferred,
            Advanced);

        AssertLog(LogLevel.Information, Advanced, Times.Once(),
            ("PlayerName", session.Player.Name),
            ("PreviousFloorLevel", 5),
            ("CurrentFloorLevel", 6),
            ("PreviousPlayerLevel", 5),
            ("CurrentPlayerLevel", 6));

        Assert.AreEqual(2, attempts);
        Assert.AreEqual(6, session.Player.Level);

        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), session.Player.CurrentRoom);

        AssertNoRewardLogging();
        AssertRewardCollection(session, 2);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AdvanceToNextFloor_FinalCampaignRewardFailureThenRetry_LogsCompletionOnlyOnSuccessfulAttempt(
        bool randomMap)
    {
        var session = CreateSession(20, true);

        AddMonster(session);

        var originalFloor = session.CurrentFloor;
        var originalRoom = session.Player.CurrentRoom;

        var failure = new InvalidOperationException("Final reward collection failed.");

        var attempts = 0;

        _lootServiceMock.Setup(l => l.CollectRemainingRewards(session))
            .Callback(() =>
            {
                Assert.AreEqual(ExplorationStatus.Running, session.Status);
                Assert.AreEqual(20, session.Player.Level);

                Assert.AreSame(originalFloor, session.CurrentFloor);
                Assert.AreSame(originalRoom, session.Player.CurrentRoom);

                AssertNoSuccessLogging();
                AssertNoRewardLogging();

                if (++attempts == 1)
                    throw failure;
            });

        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _service.AdvanceToNextFloor(session, randomMap));

        Assert.AreSame(failure, exception);

        AssertEventSequence(Attempt, FinalAttempt);

        AssertNoSuccessLogging();

        Assert.AreEqual(ExplorationStatus.Running, session.Status);

        // Retry campaign completion.
        _service.AdvanceToNextFloor(session, randomMap);

        AssertEventSequence(
            Attempt,
            FinalAttempt,
            Attempt,
            FinalAttempt,
            CampaignComplete);

        AssertLog(LogLevel.Information, CampaignComplete, Times.Once(),
            ("PlayerName", session.Player.Name),
            ("FloorLevel", 20),
            ("PlayerLevel", 20));

        AssertLog(LogLevel.Information, Advanced, Times.Never());

        Assert.AreEqual(2, attempts);
        Assert.AreEqual(20, session.Player.Level);
        Assert.AreEqual(ExplorationStatus.Completed, session.Status);

        Assert.AreSame(originalFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, session.Player.CurrentRoom);

        AssertNoRewardLogging();
        AssertRewardCollection(session, 2);

        AssertNoFloorCalls();
        AssertNoScalingCalls();
    }

    #endregion
}