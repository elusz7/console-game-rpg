using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Managers;

[TestClass]
public class OutputManagerTests
{
    private Mock<IConsoleTerminal> _terminal = null!;
    private OutputManager _manager = null!;

    [TestInitialize]
    public void Initialize()
    {
        _terminal = new Mock<IConsoleTerminal>();

        _terminal
            .Setup(t => t.TrySetForegroundColor(It.IsAny<ConsoleColor>()))
            .Returns(true);

        _terminal
            .Setup(t => t.TryResetColor())
            .Returns(true);

        _terminal
            .Setup(t => t.TryClear())
            .Returns(true);

        _manager = new OutputManager(_terminal.Object);
    }

    #region Constructor

    [TestMethod]
    public void Constructor_NullTerminal_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(
            () => new OutputManager(null!));
    }

    #endregion

    #region Write

    [TestMethod]
    public void Write_BuffersMessageWithoutWritingImmediately()
    {
        // Act
        _manager.Write("Test message");

        // Assert
        _terminal.Verify(
            t => t.Write(It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public void Write_DefaultColor_UsesWhite()
    {
        // Act
        _manager.Write("Test message");
        _manager.Display();

        // Assert
        _terminal.Verify(
            t => t.TrySetForegroundColor(ConsoleColor.White),
            Times.Once);
    }

    [TestMethod]
    public void Write_CustomColor_PreservesColor()
    {
        // Act
        _manager.Write("Warning", ConsoleColor.Yellow);
        _manager.Display();

        // Assert
        _terminal.Verify(
            t => t.TrySetForegroundColor(ConsoleColor.Yellow),
            Times.Once);

        _terminal.Verify(
            t => t.Write("Warning"),
            Times.Once);
    }

    #endregion

    #region WriteLine

    [TestMethod]
    public void WriteLine_AppendsNewLine()
    {
        // Act
        _manager.WriteLine("Test message");
        _manager.Display();

        // Assert
        _terminal.Verify(
            t => t.Write("Test message" + Environment.NewLine),
            Times.Once);
    }

    [TestMethod]
    public void WriteLine_CustomColor_PreservesColor()
    {
        // Act
        _manager.WriteLine("Error", ConsoleColor.Red);
        _manager.Display();

        // Assert
        _terminal.Verify(
            t => t.TrySetForegroundColor(ConsoleColor.Red),
            Times.Once);

        _terminal.Verify(
            t => t.Write("Error" + Environment.NewLine),
            Times.Once);
    }

    [TestMethod]
    public void WriteLine_NoMessage_WritesNewLine()
    {
        // Act
        _manager.WriteLine();
        _manager.Display();

        // Assert
        _terminal.Verify(
            t => t.Write(Environment.NewLine),
            Times.Once);
    }

    [TestMethod]
    public void WriteLine_BuffersMessageWithoutWritingImmediately()
    {
        // Act
        _manager.WriteLine("Test message");

        // Assert
        _terminal.Verify(
            t => t.Write(It.IsAny<string>()),
            Times.Never);
    }

    #endregion

    #region Display

    [TestMethod]
    public void Display_EmptyBuffer_DoesNotAccessTerminal()
    {
        // Act
        _manager.Display();

        // Assert
        _terminal.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void Display_WritesBufferedMessagesInOrder()
    {
        // Arrange
        var messages = new List<string>();

        _terminal
            .Setup(t => t.Write(It.IsAny<string>()))
            .Callback<string>(messages.Add);

        _manager.Write("First");
        _manager.WriteLine("Second");
        _manager.Write("Third");

        // Act
        _manager.Display();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                "First",
                "Second" + Environment.NewLine,
                "Third"
            },
            messages);
    }

    [TestMethod]
    public void Display_ClearsBufferAfterWriting()
    {
        // Arrange
        _manager.Write("Test message");

        // Act
        _manager.Display();
        _manager.Display();

        // Assert
        _terminal.Verify(
            t => t.Write("Test message"),
            Times.Once);
    }

    [TestMethod]
    public void Display_NewMessagesAfterDisplay_AreWrittenNormally()
    {
        // Act
        _manager.Write("First");
        _manager.Display();

        _manager.Write("Second");
        _manager.Display();

        // Assert
        _terminal.Verify(t => t.Write("First"), Times.Once);
        _terminal.Verify(t => t.Write("Second"), Times.Once);
    }

    [TestMethod]
    public void Display_MultipleColors_PreservesMessageColors()
    {
        // Arrange
        var colors = new List<ConsoleColor>();

        _terminal
            .Setup(t => t.TrySetForegroundColor(It.IsAny<ConsoleColor>()))
            .Callback<ConsoleColor>(colors.Add)
            .Returns(true);

        _manager.Write("Damage", ConsoleColor.Red);
        _manager.Write("Healing", ConsoleColor.Green);
        _manager.Write("Gold", ConsoleColor.Yellow);

        // Act
        _manager.Display();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                ConsoleColor.Red,
                ConsoleColor.Green,
                ConsoleColor.Yellow
            },
            colors);
    }

    [TestMethod]
    public void Display_AppliesColorBeforeWriteAndResetsAfterWrite()
    {
        // Arrange
        var sequence = new MockSequence();
        var terminal = new Mock<IConsoleTerminal>(MockBehavior.Strict);

        terminal
            .InSequence(sequence)
            .Setup(t => t.TrySetForegroundColor(ConsoleColor.Red))
            .Returns(true);

        terminal
            .InSequence(sequence)
            .Setup(t => t.Write("Damage"));

        terminal
            .InSequence(sequence)
            .Setup(t => t.TryResetColor())
            .Returns(true);

        var manager = new OutputManager(terminal.Object);
        manager.Write("Damage", ConsoleColor.Red);

        // Act
        manager.Display();

        // Assert
        terminal.Verify(
            t => t.TrySetForegroundColor(ConsoleColor.Red),
            Times.Once);

        terminal.Verify(t => t.Write("Damage"), Times.Once);
        terminal.Verify(t => t.TryResetColor(), Times.Once);
        terminal.VerifyNoOtherCalls();
    }

    #endregion

    #region Unsupported Terminal Colors

    [TestMethod]
    public void Display_UnsupportedColor_StillWritesMessage()
    {
        // Arrange
        _terminal
            .Setup(t => t.TrySetForegroundColor(It.IsAny<ConsoleColor>()))
            .Returns(false);

        _manager.Write("Important message", ConsoleColor.Red);

        // Act
        _manager.Display();

        // Assert
        _terminal.Verify(
            t => t.Write("Important message"),
            Times.Once);
    }

    [TestMethod]
    public void Display_UnsupportedColor_DoesNotResetColor()
    {
        // Arrange
        _terminal
            .Setup(t => t.TrySetForegroundColor(It.IsAny<ConsoleColor>()))
            .Returns(false);

        _manager.Write("Test message");

        // Act
        _manager.Display();

        // Assert
        _terminal.Verify(t => t.TryResetColor(), Times.Never);
    }

    [TestMethod]
    public void Display_UnsupportedColors_WritesAllMessages()
    {
        // Arrange
        _terminal
            .Setup(t => t.TrySetForegroundColor(It.IsAny<ConsoleColor>()))
            .Returns(false);

        _manager.Write("First", ConsoleColor.Red);
        _manager.Write("Second", ConsoleColor.Green);
        _manager.Write("Third", ConsoleColor.Blue);

        // Act
        _manager.Display();

        // Assert
        _terminal.Verify(t => t.Write("First"), Times.Once);
        _terminal.Verify(t => t.Write("Second"), Times.Once);
        _terminal.Verify(t => t.Write("Third"), Times.Once);
    }

    [TestMethod]
    public void Display_UnsupportedColorReset_ContinuesWriting()
    {
        // Arrange
        _terminal
            .Setup(t => t.TryResetColor())
            .Returns(false);

        _manager.Write("First", ConsoleColor.Red);
        _manager.Write("Second", ConsoleColor.Green);

        // Act
        _manager.Display();

        // Assert
        _terminal.Verify(t => t.Write("First"), Times.Once);
        _terminal.Verify(t => t.Write("Second"), Times.Once);
        _terminal.Verify(t => t.TryResetColor(), Times.Exactly(2));
    }

    [TestMethod]
    public void Display_WriteThrows_StillAttemptsColorReset()
    {
        // Arrange
        _terminal
            .Setup(t => t.Write("Test message"))
            .Throws(new IOException("Write failed."));

        _manager.Write("Test message", ConsoleColor.Red);

        // Act
        Assert.ThrowsException<IOException>(() => _manager.Display());

        // Assert
        _terminal.Verify(t => t.TryResetColor(), Times.Once);
    }

    [TestMethod]
    public void Display_WriteThrowsWithoutAppliedColor_DoesNotResetColor()
    {
        // Arrange
        _terminal
            .Setup(t => t.TrySetForegroundColor(It.IsAny<ConsoleColor>()))
            .Returns(false);

        _terminal
            .Setup(t => t.Write("Test message"))
            .Throws(new IOException("Write failed."));

        _manager.Write("Test message");

        // Act
        Assert.ThrowsException<IOException>(() => _manager.Display());

        // Assert
        _terminal.Verify(t => t.TryResetColor(), Times.Never);
    }

    #endregion

    #region Clear

    [TestMethod]
    public void Clear_AttemptsToClearTerminal()
    {
        // Act
        _manager.Clear();

        // Assert
        _terminal.Verify(t => t.TryClear(), Times.Once);
    }

    [TestMethod]
    public void Clear_RemovesBufferedMessages()
    {
        // Arrange
        _manager.Write("First");
        _manager.WriteLine("Second");

        // Act
        _manager.Clear();
        _manager.Display();

        // Assert
        _terminal.Verify(
            t => t.Write(It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public void Clear_UnsupportedTerminalClear_StillClearsBuffer()
    {
        // Arrange
        _terminal
            .Setup(t => t.TryClear())
            .Returns(false);

        _manager.Write("Buffered message");

        // Act
        _manager.Clear();
        _manager.Display();

        // Assert
        _terminal.Verify(t => t.TryClear(), Times.Once);

        _terminal.Verify(
            t => t.Write(It.IsAny<string>()),
            Times.Never);
    }

    [TestMethod]
    public void Clear_NewMessagesAfterClear_AreWrittenNormally()
    {
        // Arrange
        _manager.Write("Discarded");

        // Act
        _manager.Clear();
        _manager.Write("Retained");
        _manager.Display();

        // Assert
        _terminal.Verify(t => t.Write("Discarded"), Times.Never);
        _terminal.Verify(t => t.Write("Retained"), Times.Once);
    }

    #endregion
}