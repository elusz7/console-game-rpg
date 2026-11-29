
using ConsoleGame.Services;
using Microsoft.Extensions.Logging;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class GameExecutionTests
{
    private Mock<ILogger> _logger = null!;

    [TestInitialize]
    public void Setup()
    {
        _logger = new Mock<ILogger>();
    }

    [TestMethod]
    public void Run_SuccessfulExecution_ReturnsZero()
    {
        // Arrange
        var wasExecuted = false;

        // Act
        var result = GameExecution.Run(
            () => wasExecuted = true,
            _logger.Object);

        // Assert
        Assert.AreEqual(0, result);
        Assert.IsTrue(wasExecuted);

        _logger.Verify(
            logger => logger.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);
    }

    [TestMethod]
    public void Run_UnhandledException_ReturnsFailureCode()
    {
        // Arrange
        var exception = new InvalidOperationException(
            "Unexpected game failure.");

        // Act
        var result = GameExecution.Run(
            () => throw exception,
            _logger.Object);

        // Assert
        Assert.AreEqual(1, result);
    }

    [TestMethod]
    public void Run_UnhandledException_LogsCriticalWithOriginalException()
    {
        // Arrange
        var exception = new InvalidOperationException(
            "Unexpected game failure.");

        // Act
        GameExecution.Run(
            () => throw exception,
            _logger.Object);

        // Assert
        _logger.Verify(
            logger => logger.Log(
                LogLevel.Critical,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>(
                    (state, type) =>
                        state.ToString()!.Contains(
                            "An unhandled exception terminated the game.")),
                It.Is<Exception?>(
                    ex => ReferenceEquals(ex, exception)),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [TestMethod]
    public void Run_NullArguments_ThrowArgumentNullException()
    {
        // Arrange
        Action validAction = () => { };

        // Act & Assert
        Assert.ThrowsException<ArgumentNullException>(
            () => GameExecution.Run(
                null!,
                _logger.Object));

        Assert.ThrowsException<ArgumentNullException>(
            () => GameExecution.Run(
                validAction,
                null!));
    }
}
