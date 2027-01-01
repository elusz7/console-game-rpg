using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class CampaignPersistenceLoggingTests
{
    private readonly Mock<IPlayerDao> _playerDao = new();
    private readonly Mock<IItemFactory> _itemFactory = new();
    private readonly Mock<IRandomProvider> _random = new();
    private readonly Mock<ILogger<CampaignService>> _logger = new();
    private PlayerHelper _playerHelper = null!;
    private CampaignService _service = null!;

    private const string SkipAdventureSave = "Skipping terminal campaign save: Session is not a campaign.";
    private const string SkipActiveSave = "Skipping terminal campaign save: Session status {SessionStatus} is not terminal.";
    private const string SaveAttempt = "Saving terminal campaign for player {PlayerName}. Session status: {SessionStatus}";
    private const string SaveSuccess = "Saved terminal campaign for player {PlayerName}. Session status: {SessionStatus}";
    private const string SkipAdventureCheckpoint = "Skipping campaign checkpoint: Session is not a campaign.";
    private const string SkipInactiveCheckpoint = "Skipping campaign checkpoint: Session status {SessionStatus} is not active.";
    private const string CheckpointAttempt = "Saving campaign checkpoint for player {PlayerName}.";
    private const string CheckpointSuccess = "Saved campaign checkpoint for player {PlayerName}.";

    [TestInitialize]
    public void Setup()
    {
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _playerHelper = new PlayerHelper(new Mock<IInputManager>().Object, new Mock<IOutputManager>().Object, _playerDao.Object, new Mock<IArchetypeDao>().Object, NullLogger<PlayerHelper>.Instance);
        _service = new CampaignService(_playerHelper, _logger.Object);
    }

    private GameSession CreateSession(bool campaign = true, ExplorationStatus status = ExplorationStatus.Running, string name = "Campaign Test Hero")
    {
        var player = new Player
        {
            Name = name,
            Archetype = new Archetype { Name = "Warrior", HealthBase = 10, ArchetypeType = ArchetypeType.Martial }
        };
        player.Initialize();
        var merchant = new Merchant(_itemFactory.Object);
        var floor = new Floor(_random.Object, merchant) { Level = 5, Rooms = [new Room("Entrance", "Test entrance")] };
        player.CurrentRoom = floor.GetEntrance();
        var session = new GameSession(player, floor, campaign);
        if (status != ExplorationStatus.Running) session.End(status);
        return session;
    }

    private sealed record Entry(LogLevel Level, string Template, IReadOnlyDictionary<string, object?> Properties, Exception? Exception);

    private List<Entry> Logs() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i =>
        {
            var state = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value);
            return new Entry((LogLevel)i.Arguments[0], (string)state["{OriginalFormat}"]!, state, (Exception?)i.Arguments[3]);
        }).ToList();

    private static void CheckEntry(Entry entry, string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        Assert.AreEqual(template, entry.Template);
        Assert.AreEqual(level, entry.Level, template);
        Assert.IsNull(entry.Exception, template);
        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(entry.Properties.TryGetValue(key, out var actual), $"Missing {key}: {template}");
            Assert.AreEqual(value, actual, $"Incorrect {key}: {template}");
        }
    }

    private void CheckOnly(string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        var logs = Logs();
        Assert.AreEqual(1, logs.Count, "Expected exactly one event.");
        CheckEntry(logs.Single(), template, level, properties);
    }

    private void CheckSaveSequence(GameSession session, bool checkpoint)
    {
        var logs = Logs();
        Assert.AreEqual(2, logs.Count, "Expected an attempt followed by successful persistence.");
        if (checkpoint)
        {
            CheckEntry(logs[0], CheckpointAttempt, LogLevel.Debug, ("PlayerName", session.Player.Name));
            CheckEntry(logs[1], CheckpointSuccess, LogLevel.Information, ("PlayerName", session.Player.Name));
        }
        else
        {
            CheckEntry(logs[0], SaveAttempt, LogLevel.Debug, ("PlayerName", session.Player.Name), ("SessionStatus", session.Status));
            CheckEntry(logs[1], SaveSuccess, LogLevel.Information, ("PlayerName", session.Player.Name), ("SessionStatus", session.Status));
        }
    }

    private void CheckAttempt(GameSession session, bool checkpoint)
    {
        if (checkpoint) CheckOnly(CheckpointAttempt, LogLevel.Debug, ("PlayerName", session.Player.Name));
        else CheckOnly(SaveAttempt, LogLevel.Debug, ("PlayerName", session.Player.Name), ("SessionStatus", session.Status));
    }

    private void Execute(GameSession session, bool checkpoint)
    {
        if (checkpoint) _service.Checkpoint(session);
        else _service.SaveIfCampaign(session);
    }

    private void VerifySave(GameSession session, int expectedCount)
    {
        _playerDao.Verify(d => d.SavePlayerState(It.Is<Player>(p => ReferenceEquals(p, session.Player))), Times.Exactly(expectedCount));
        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Constructor_NullPlayerHelper_DoesNotLog()
    {
        Assert.AreEqual("playerHelper", Assert.ThrowsException<ArgumentNullException>(() => new CampaignService(null!, _logger.Object)).ParamName);
        Assert.AreEqual(0, Logs().Count);
        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        Assert.AreEqual("logger", Assert.ThrowsException<ArgumentNullException>(() => new CampaignService(_playerHelper, null!)).ParamName);
        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SaveIfCampaign_NullSession_DoesNotLogOrSave()
    {
        Assert.AreEqual("session", Assert.ThrowsException<ArgumentNullException>(() => _service.SaveIfCampaign(null!)).ParamName);
        Assert.AreEqual(0, Logs().Count);
        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Checkpoint_NullSession_DoesNotLogOrSave()
    {
        Assert.AreEqual("session", Assert.ThrowsException<ArgumentNullException>(() => _service.Checkpoint(null!)).ParamName);
        Assert.AreEqual(0, Logs().Count);
        _playerDao.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(ExplorationStatus.Running)]
    [DataRow(ExplorationStatus.Quit)]
    [DataRow(ExplorationStatus.PlayerDead)]
    [DataRow(ExplorationStatus.Completed)]
    public void SaveIfCampaign_AdventureSession_LogsOnlyNonCampaignSkip(ExplorationStatus status)
    {
        var session = CreateSession(false, status);

        _service.SaveIfCampaign(session);

        CheckOnly(SkipAdventureSave, LogLevel.Debug);
        VerifySave(session, 0);
    }

    [TestMethod]
    public void SaveIfCampaign_RunningCampaign_LogsOnlyStatusSkip()
    {
        var session = CreateSession();

        _service.SaveIfCampaign(session);

        CheckOnly(SkipActiveSave, LogLevel.Debug, ("SessionStatus", ExplorationStatus.Running));
        VerifySave(session, 0);
    }

    [DataTestMethod]
    [DataRow(ExplorationStatus.Quit)]
    [DataRow(ExplorationStatus.PlayerDead)]
    [DataRow(ExplorationStatus.Completed)]
    public void SaveIfCampaign_TerminalCampaign_LogsAttemptBeforePersistenceAndSuccessAfterwards(ExplorationStatus status)
    {
        var session = CreateSession(true, status);
        _playerDao.Setup(d => d.SavePlayerState(session.Player)).Callback(() => CheckAttempt(session, false));

        _service.SaveIfCampaign(session);

        VerifySave(session, 1);
        CheckSaveSequence(session, false);
    }

    [DataTestMethod]
    [DataRow(ExplorationStatus.Running)]
    [DataRow(ExplorationStatus.Quit)]
    [DataRow(ExplorationStatus.PlayerDead)]
    [DataRow(ExplorationStatus.Completed)]
    public void Checkpoint_AdventureSession_LogsOnlyNonCampaignSkip(ExplorationStatus status)
    {
        var session = CreateSession(false, status);

        _service.Checkpoint(session);

        CheckOnly(SkipAdventureCheckpoint, LogLevel.Debug);
        VerifySave(session, 0);
    }

    [DataTestMethod]
    [DataRow(ExplorationStatus.Quit)]
    [DataRow(ExplorationStatus.PlayerDead)]
    [DataRow(ExplorationStatus.Completed)]
    public void Checkpoint_InactiveCampaign_LogsOnlyStatusSkip(ExplorationStatus status)
    {
        var session = CreateSession(true, status);

        _service.Checkpoint(session);

        CheckOnly(SkipInactiveCheckpoint, LogLevel.Debug, ("SessionStatus", status));
        VerifySave(session, 0);
    }

    [TestMethod]
    public void Checkpoint_RunningCampaign_LogsAttemptBeforePersistenceAndSuccessAfterwards()
    {
        var session = CreateSession();
        _playerDao.Setup(d => d.SavePlayerState(session.Player)).Callback(() => CheckAttempt(session, true));

        _service.Checkpoint(session);

        VerifySave(session, 1);
        CheckSaveSequence(session, true);
    }

    [DataTestMethod]
    [DataRow(false, ExplorationStatus.Quit)]
    [DataRow(false, ExplorationStatus.PlayerDead)]
    [DataRow(false, ExplorationStatus.Completed)]
    [DataRow(true, ExplorationStatus.Running)]
    public void PersistenceFails_LogsOnlyAttemptAndPropagatesOriginalException(bool checkpoint, ExplorationStatus status)
    {
        var session = CreateSession(true, status);
        var error = new InvalidOperationException("Persistence failed.");
        _playerDao.Setup(d => d.SavePlayerState(session.Player)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => Execute(session, checkpoint)));

        // CampaignService does not catch or log the propagated exception itself.
        CheckAttempt(session, checkpoint);
        VerifySave(session, 1);
        Assert.AreEqual(status, session.Status);
    }

    [DataTestMethod]
    [DataRow(false, ExplorationStatus.Quit)]
    [DataRow(false, ExplorationStatus.PlayerDead)]
    [DataRow(false, ExplorationStatus.Completed)]
    [DataRow(true, ExplorationStatus.Running)]
    public void PersistenceFailsThenRetry_LogsTwoAttemptsAndOnlyOneSuccess(bool checkpoint, ExplorationStatus status)
    {
        var session = CreateSession(true, status);
        var error = new InvalidOperationException("Transient failure.");
        var calls = 0;
        _playerDao.Setup(d => d.SavePlayerState(session.Player)).Callback(() =>
        {
            if (++calls == 1) throw error;
        });

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => Execute(session, checkpoint)));
        CheckAttempt(session, checkpoint);

        Execute(session, checkpoint);

        VerifySave(session, 2);
        var logs = Logs();
        Assert.AreEqual(3, logs.Count);
        var attempt = checkpoint ? CheckpointAttempt : SaveAttempt;
        var success = checkpoint ? CheckpointSuccess : SaveSuccess;
        var properties = checkpoint
            ? new (string Key, object? Value)[] { ("PlayerName", session.Player.Name) }
            : new (string Key, object? Value)[] { ("PlayerName", session.Player.Name), ("SessionStatus", status) };
        CheckEntry(logs[0], attempt, LogLevel.Debug, properties);
        CheckEntry(logs[1], attempt, LogLevel.Debug, properties);
        CheckEntry(logs[2], success, LogLevel.Information, properties);
    }

    [DataTestMethod]
    [DataRow(ExplorationStatus.Quit)]
    [DataRow(ExplorationStatus.PlayerDead)]
    [DataRow(ExplorationStatus.Completed)]
    public void CampaignLifecycle_LogsSkipCheckpointAndTerminalSaveInExecutionOrder(ExplorationStatus status)
    {
        var session = CreateSession();

        _service.SaveIfCampaign(session);
        _service.Checkpoint(session);
        session.End(status);
        _service.Checkpoint(session);
        _service.SaveIfCampaign(session);

        VerifySave(session, 2);
        var logs = Logs();
        Assert.AreEqual(6, logs.Count);
        CheckEntry(logs[0], SkipActiveSave, LogLevel.Debug, ("SessionStatus", ExplorationStatus.Running));
        CheckEntry(logs[1], CheckpointAttempt, LogLevel.Debug, ("PlayerName", session.Player.Name));
        CheckEntry(logs[2], CheckpointSuccess, LogLevel.Information, ("PlayerName", session.Player.Name));
        CheckEntry(logs[3], SkipInactiveCheckpoint, LogLevel.Debug, ("SessionStatus", status));
        CheckEntry(logs[4], SaveAttempt, LogLevel.Debug, ("PlayerName", session.Player.Name), ("SessionStatus", status));
        CheckEntry(logs[5], SaveSuccess, LogLevel.Information, ("PlayerName", session.Player.Name), ("SessionStatus", status));
    }

    [TestMethod]
    public void Checkpoint_DifferentSessions_LogsCorrectPlayerNameForEveryEvent()
    {
        var first = CreateSession(name: "First Hero");
        var second = CreateSession(name: "Second Hero");

        _service.Checkpoint(first);
        _service.Checkpoint(second);

        _playerDao.Verify(d => d.SavePlayerState(It.Is<Player>(p => ReferenceEquals(p, first.Player))), Times.Once());
        _playerDao.Verify(d => d.SavePlayerState(It.Is<Player>(p => ReferenceEquals(p, second.Player))), Times.Once());
        _playerDao.VerifyNoOtherCalls();
        var logs = Logs();
        Assert.AreEqual(4, logs.Count);
        CheckEntry(logs[0], CheckpointAttempt, LogLevel.Debug, ("PlayerName", "First Hero"));
        CheckEntry(logs[1], CheckpointSuccess, LogLevel.Information, ("PlayerName", "First Hero"));
        CheckEntry(logs[2], CheckpointAttempt, LogLevel.Debug, ("PlayerName", "Second Hero"));
        CheckEntry(logs[3], CheckpointSuccess, LogLevel.Information, ("PlayerName", "Second Hero"));
    }
}