
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Entities;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class PlayerHelperTests
{
    private Mock<IInputManager> _inputManager = null!;
    private Mock<IOutputManager> _outputManager = null!;
    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;

    private PlayerHelper _helper = null!;

    [TestInitialize]
    public void Initialize()
    {
        _inputManager = new Mock<IInputManager>();
        _outputManager = new Mock<IOutputManager>();
        _playerDao = new Mock<IPlayerDao>();
        _archetypeDao = new Mock<IArchetypeDao>();

        _helper = new PlayerHelper(
            _inputManager.Object,
            _outputManager.Object,
            _playerDao.Object,
            _archetypeDao.Object);
    }

    [TestMethod]
    public void SavePlayer_ValidPlayer_CallsSavePlayerState()
    {
        // Arrange
        var player = new Player
        {
            Name = "Test Player"
        };

        // Act
        _helper.SavePlayer(player);

        // Assert
        _playerDao.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);
    }

    [TestMethod]
    public void SavePlayer_ValidPlayer_DoesNotCallLegacyPersistenceMethods()
    {
        // Arrange
        var player = new Player
        {
            Name = "Test Player"
        };

        // Act
        _helper.SavePlayer(player);

        // Assert
        _playerDao.Verify(
            dao => dao.GetPlayerByName(It.IsAny<string>()),
            Times.Never);

        _playerDao.Verify(
            dao => dao.AddPlayer(It.IsAny<Player>()),
            Times.Never);

        _playerDao.Verify(
            dao => dao.UpdatePlayer(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void SavePlayer_CalledTwice_CallsSavePlayerStateTwice()
    {
        // Arrange
        var player = new Player
        {
            Name = "Test Player"
        };

        // Act
        _helper.SavePlayer(player);
        _helper.SavePlayer(player);

        // Assert
        _playerDao.Verify(
            dao => dao.SavePlayerState(player),
            Times.Exactly(2));
    }
}
