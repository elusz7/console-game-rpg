using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class CampaignPersistenceLoggingTests
{
    private readonly Mock<IPlayerDao> _playerDaoMock = new();
    private readonly Mock<IItemFactory> _itemFactoryMock = new();
    private readonly Mock<IRandomProvider> _randomProviderMock = new();
    private readonly Mock<ILogger<CampaignService>> _loggerMock = new();

    private PlayerHelper _playerHelper = null!;
    private CampaignService _service = null!;

    [TestInitialize]
    public void Setup()
    {
        _playerHelper = new PlayerHelper(new Mock<IInputManager>().Object, new Mock<IOutputManager>().Object, _playerDaoMock.Object, new Mock<IArchetypeDao>().Object, NullLogger<PlayerHelper>.Instance);
        _service = new CampaignService(_playerHelper, _loggerMock.Object);
    }

    private GameSession CreateSession(bool campaign, AdventureStatus status = AdventureStatus.Running)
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

        var floor = new Floor(_itemFactoryMock.Object, _randomProviderMock.Object);
        var session = new GameSession(player, floor, campaign);

        if (status != AdventureStatus.Running)
            session.End(status);

        return session;
    }

    private void AssertLog(LogLevel level, string template, Times times, params (string Key, object Value)[] properties)
    {
        _loggerMock.Verify(logger => logger.Log(
            level,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, type) => MatchesLog(state, template, properties)),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), times);
    }

    private static bool MatchesLog(object state, string template, (string Key, object Value)[] properties)
    {
        if (state is not IEnumerable<KeyValuePair<string, object?>> values)
            return false;

        var entries = values.ToList();
        return entries.Any(entry => entry.Key == "{OriginalFormat}" && Equals(entry.Value, template)) &&
               properties.All(property => entries.Any(entry => entry.Key == property.Key && Equals(entry.Value, property.Value)));
    }

    private void AssertNoLogging()
    {
        _loggerMock.Verify(logger => logger.Log(
            It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never());
    }

    private void AssertNoSuccessLogging()
    {
        _loggerMock.Verify(logger => logger.Log(
            LogLevel.Information, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never());
    }

    private void AssertNoSave()
    {
        _playerDaoMock.Verify(dao => dao.SavePlayerState(It.IsAny<Player>()), Times.Never());
    }

    // Constructor validation

    [TestMethod]
    public void Constructor_NullPlayerHelper_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new CampaignService(null!, _loggerMock.Object));

        Assert.AreEqual("playerHelper", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new CampaignService(_playerHelper, null!));

        Assert.AreEqual("logger", exception.ParamName);
    }

    // Terminal campaign saves

    [TestMethod]
    public void SaveIfCampaign_NullSession_DoesNotLogSave()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _service.SaveIfCampaign(null!));

        Assert.AreEqual("session", exception.ParamName);
        AssertNoLogging();
        AssertNoSave();
    }

    [TestMethod]
    public void SaveIfCampaign_AdventureSession_LogsSkippedSave()
    {
        var session = CreateSession(false, AdventureStatus.Quit);

        _service.SaveIfCampaign(session);

        AssertLog(LogLevel.Debug, "Skipping terminal campaign save: Session is not a campaign.", Times.Once());
        AssertNoSuccessLogging();
        AssertNoSave();
    }

    [TestMethod]
    public void SaveIfCampaign_RunningCampaign_LogsSkippedSave()
    {
        var session = CreateSession(true);

        _service.SaveIfCampaign(session);

        AssertLog(LogLevel.Debug, "Skipping terminal campaign save: Session status {SessionStatus} is not terminal.", Times.Once(), ("SessionStatus", AdventureStatus.Running));
        AssertNoSuccessLogging();
        AssertNoSave();
    }

    [TestMethod]
    [DataRow(AdventureStatus.Quit)]
    [DataRow(AdventureStatus.PlayerDead)]
    [DataRow(AdventureStatus.Completed)]
    public void SaveIfCampaign_TerminalStatus_LogsSaveAttempt(AdventureStatus status)
    {
        var session = CreateSession(true, status);

        // Verify the attempt is already logged when persistence begins.
        _playerDaoMock.Setup(dao => dao.SavePlayerState(session.Player)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, "Saving terminal campaign for player {PlayerName}. Session status: {SessionStatus}", Times.Once(), ("PlayerName", session.Player.Name), ("SessionStatus", status));
            AssertNoSuccessLogging();
        });

        _service.SaveIfCampaign(session);

        _playerDaoMock.Verify(dao => dao.SavePlayerState(session.Player), Times.Once());
    }

    [TestMethod]
    [DataRow(AdventureStatus.Quit)]
    [DataRow(AdventureStatus.PlayerDead)]
    [DataRow(AdventureStatus.Completed)]
    public void SaveIfCampaign_TerminalStatus_LogsSuccessfulSave(AdventureStatus status)
    {
        var session = CreateSession(true, status);

        _service.SaveIfCampaign(session);

        _playerDaoMock.Verify(dao => dao.SavePlayerState(session.Player), Times.Once());
        AssertLog(LogLevel.Information, "Saved terminal campaign for player {PlayerName}. Session status: {SessionStatus}", Times.Once(), ("PlayerName", session.Player.Name), ("SessionStatus", status));
    }

    [TestMethod]
    public void SaveIfCampaign_SaveFails_DoesNotLogSuccess()
    {
        var session = CreateSession(true, AdventureStatus.Quit);
        var expectedException = new InvalidOperationException("Player persistence failed.");
        _playerDaoMock.Setup(dao => dao.SavePlayerState(session.Player)).Throws(expectedException);

        var actualException = Assert.ThrowsException<InvalidOperationException>(() => _service.SaveIfCampaign(session));

        Assert.AreSame(expectedException, actualException);
        _playerDaoMock.Verify(dao => dao.SavePlayerState(session.Player), Times.Once());
        AssertLog(LogLevel.Debug, "Saving terminal campaign for player {PlayerName}. Session status: {SessionStatus}", Times.Once(), ("PlayerName", session.Player.Name), ("SessionStatus", AdventureStatus.Quit));
        AssertNoSuccessLogging();
    }

    // Campaign checkpoints

    [TestMethod]
    public void Checkpoint_NullSession_DoesNotLogCheckpoint()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _service.Checkpoint(null!));

        Assert.AreEqual("session", exception.ParamName);
        AssertNoLogging();
        AssertNoSave();
    }

    [TestMethod]
    public void Checkpoint_AdventureSession_LogsSkippedCheckpoint()
    {
        var session = CreateSession(false);

        _service.Checkpoint(session);

        AssertLog(LogLevel.Debug, "Skipping campaign checkpoint: Session is not a campaign.", Times.Once());
        AssertNoSuccessLogging();
        AssertNoSave();
    }

    [TestMethod]
    [DataRow(AdventureStatus.Quit)]
    [DataRow(AdventureStatus.PlayerDead)]
    [DataRow(AdventureStatus.Completed)]
    public void Checkpoint_InactiveCampaign_LogsSkippedCheckpoint(AdventureStatus status)
    {
        var session = CreateSession(true, status);

        _service.Checkpoint(session);

        AssertLog(LogLevel.Debug, "Skipping campaign checkpoint: Session status {SessionStatus} is not active.", Times.Once(), ("SessionStatus", status));
        AssertNoSuccessLogging();
        AssertNoSave();
    }

    [TestMethod]
    public void Checkpoint_RunningCampaign_LogsSaveAttempt()
    {
        var session = CreateSession(true);

        _playerDaoMock.Setup(dao => dao.SavePlayerState(session.Player)).Callback(() =>
        {
            AssertLog(LogLevel.Debug, "Saving campaign checkpoint for player {PlayerName}.", Times.Once(), ("PlayerName", session.Player.Name));
            AssertNoSuccessLogging();
        });

        _service.Checkpoint(session);

        _playerDaoMock.Verify(dao => dao.SavePlayerState(session.Player), Times.Once());
    }

    [TestMethod]
    public void Checkpoint_RunningCampaign_LogsSuccessfulCheckpoint()
    {
        var session = CreateSession(true);

        _service.Checkpoint(session);

        _playerDaoMock.Verify(dao => dao.SavePlayerState(session.Player), Times.Once());
        AssertLog(LogLevel.Information, "Saved campaign checkpoint for player {PlayerName}.", Times.Once(), ("PlayerName", session.Player.Name));
    }

    [TestMethod]
    public void Checkpoint_SaveFails_DoesNotLogSuccess()
    {
        var session = CreateSession(true);
        var expectedException = new InvalidOperationException("Checkpoint persistence failed.");
        _playerDaoMock.Setup(dao => dao.SavePlayerState(session.Player)).Throws(expectedException);

        var actualException = Assert.ThrowsException<InvalidOperationException>(() => _service.Checkpoint(session));

        Assert.AreSame(expectedException, actualException);
        _playerDaoMock.Verify(dao => dao.SavePlayerState(session.Player), Times.Once());
        AssertLog(LogLevel.Debug, "Saving campaign checkpoint for player {PlayerName}.", Times.Once(), ("PlayerName", session.Player.Name));
        AssertNoSuccessLogging();
    }
}
