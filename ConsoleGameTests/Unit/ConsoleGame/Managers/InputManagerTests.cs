using System.Globalization;
using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Managers;

[TestClass]
public class InputManagerTests
{
    private Mock<IConsoleTerminal> _terminal = null!;
    private Mock<IOutputManager> _output = null!;
    private InputManager _manager = null!;

    [TestInitialize]
    public void Initialize()
    {
        _terminal = new Mock<IConsoleTerminal>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();

        _manager = new InputManager(_output.Object, _terminal.Object);
    }

    #region Constructor

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(
            () => new InputManager(null!, _terminal.Object));
    }

    [TestMethod]
    public void Constructor_NullTerminal_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(
            () => new InputManager(_output.Object, null!));
    }

    #endregion

    #region ReadKey

    [TestMethod]
    public void ReadKey_ReturnsKeyFromTerminal()
    {
        // Arrange
        var expected = CreateKey('a', ConsoleKey.A);

        _terminal
            .Setup(t => t.ReadKey(true))
            .Returns(expected);

        // Act
        var result = _manager.ReadKey();

        // Assert
        Assert.AreEqual(expected, result);

        _terminal.Verify(t => t.ReadKey(true), Times.Once);
    }

    [TestMethod]
    public void ReadKey_ArrowKey_PreservesConsoleKey()
    {
        // Arrange
        var expected = CreateKey('\0', ConsoleKey.RightArrow);

        _terminal
            .Setup(t => t.ReadKey(true))
            .Returns(expected);

        // Act
        var result = _manager.ReadKey();

        // Assert
        Assert.AreEqual(ConsoleKey.RightArrow, result.Key);
    }

    #endregion

    #region ReadMenuKey

    [TestMethod]
    public void ReadMenuKey_ValidSelection_ReturnsSelection()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadKey(true))
            .Returns(CreateKey('2', ConsoleKey.D2));

        // Act
        var result = _manager.ReadMenuKey(3);

        // Assert
        Assert.AreEqual(2, result);

        _output.Verify(o => o.Display(), Times.Once);
        _terminal.Verify(t => t.ReadKey(true), Times.Once);
    }

    [TestMethod]
    public void ReadMenuKey_InvalidSelection_RetriesUsingTerminal()
    {
        // Arrange
        _terminal
            .SetupSequence(t => t.ReadKey(true))
            .Returns(CreateKey('9', ConsoleKey.D9))
            .Returns(CreateKey('2', ConsoleKey.D2))
            .Throws(new InvalidOperationException("Unexpected additional read."));

        // Act
        var result = _manager.ReadMenuKey(3);

        // Assert
        Assert.AreEqual(2, result);

        _terminal.Verify(t => t.ReadKey(true), Times.Exactly(2));

        _output.Verify(
            o => o.WriteLine(
                "\nInvalid selection. Please enter a number between 1 and 3.",
                ConsoleColor.Red),
            Times.Once);
    }

    [TestMethod]
    public void ReadMenuKey_DisplaysOutputBeforeReadingKey()
    {
        // Arrange
        bool displayed = false;

        _output
            .Setup(o => o.Display())
            .Callback(() => displayed = true);

        _terminal
            .Setup(t => t.ReadKey(true))
            .Returns(() =>
            {
                Assert.IsTrue(displayed);
                return CreateKey('1', ConsoleKey.D1);
            });

        // Act
        var result = _manager.ReadMenuKey(3);

        // Assert
        Assert.AreEqual(1, result);
    }

    #endregion

    #region ReadInt

    [TestMethod]
    public void ReadInt_ValidInput_ReturnsInteger()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("5");

        // Act
        var result = _manager.ReadInt("Enter a number: ");

        // Assert
        Assert.AreEqual(5, result);

        _terminal.Verify(t => t.ReadLine(), Times.Once);

        _output.Verify(
            o => o.Write("Enter a number: ", ConsoleColor.White),
            Times.Once);
    }

    [TestMethod]
    public void ReadInt_InputContainsWhitespace_TrimsInput()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("  5  ");

        // Act
        var result = _manager.ReadInt("Enter a number: ");

        // Assert
        Assert.AreEqual(5, result);
    }

    [TestMethod]
    public void ReadInt_InvalidInput_RetriesUsingTerminal()
    {
        // Arrange
        _terminal
            .SetupSequence(t => t.ReadLine())
            .Returns("invalid")
            .Returns("3")
            .Throws(new InvalidOperationException("Unexpected additional read."));

        // Act
        var result = _manager.ReadInt("Enter a number: ");

        // Assert
        Assert.AreEqual(3, result);

        _terminal.Verify(t => t.ReadLine(), Times.Exactly(2));
    }

    [TestMethod]
    public void ReadInt_CancellationEnabled_ReturnsNegativeOne()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("-1");

        // Act
        var result = _manager.ReadInt("Select an item: ", 5, true);

        // Assert
        Assert.AreEqual(-1, result);
    }

    [TestMethod]
    public void ReadInt_DisplaysPromptBeforeReadingInput()
    {
        // Arrange
        bool displayed = false;

        _output
            .Setup(o => o.Display())
            .Callback(() => displayed = true);

        _terminal
            .Setup(t => t.ReadLine())
            .Returns(() =>
            {
                Assert.IsTrue(displayed);
                return "5";
            });

        // Act
        var result = _manager.ReadInt("Enter a number: ");

        // Assert
        Assert.AreEqual(5, result);
    }

    #endregion

    #region ReadDecimal

    [TestMethod]
    public void ReadDecimal_ValidInput_ReturnsDecimal()
    {
        // Arrange
        const decimal expected = 12.5M;

        _terminal
            .Setup(t => t.ReadLine())
            .Returns(expected.ToString(CultureInfo.CurrentCulture));

        // Act
        var result = _manager.ReadDecimal("Enter a value: ");

        // Assert
        Assert.AreEqual(expected, result);
    }

    [TestMethod]
    public void ReadDecimal_Zero_ReturnsZero()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("0");

        // Act
        var result = _manager.ReadDecimal("Enter a value: ");

        // Assert
        Assert.AreEqual(0M, result);
    }

    [TestMethod]
    public void ReadDecimal_InvalidInput_RetriesUsingTerminal()
    {
        // Arrange
        _terminal
            .SetupSequence(t => t.ReadLine())
            .Returns("invalid")
            .Returns("5")
            .Throws(new InvalidOperationException("Unexpected additional read."));

        // Act
        var result = _manager.ReadDecimal("Enter a value: ");

        // Assert
        Assert.AreEqual(5M, result);

        _terminal.Verify(t => t.ReadLine(), Times.Exactly(2));
    }

    #endregion

    #region ReadString

    [TestMethod]
    public void ReadString_ValidInput_ReturnsString()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("Test Hero");

        // Act
        var result = _manager.ReadString("Enter a name: ");

        // Assert
        Assert.AreEqual("Test Hero", result);
    }

    [TestMethod]
    public void ReadString_InputContainsWhitespace_TrimsInput()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("  Test Hero  ");

        // Act
        var result = _manager.ReadString("Enter a name: ");

        // Assert
        Assert.AreEqual("Test Hero", result);
    }

    [TestMethod]
    public void ReadString_EmptyInput_RetriesUsingTerminal()
    {
        // Arrange
        _terminal
            .SetupSequence(t => t.ReadLine())
            .Returns(string.Empty)
            .Returns("Test Hero")
            .Throws(new InvalidOperationException("Unexpected additional read."));

        // Act
        var result = _manager.ReadString("Enter a name: ");

        // Assert
        Assert.AreEqual("Test Hero", result);

        _terminal.Verify(t => t.ReadLine(), Times.Exactly(2));
    }

    [TestMethod]
    public void ReadString_ValidationIsCaseInsensitive()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("Y");

        // Act
        var result = _manager.ReadString("Continue? ", ["y", "n"]);

        // Assert
        Assert.AreEqual("Y", result);
    }

    #endregion

    #region Confirmation

    [TestMethod]
    public void ConfirmAction_Yes_ReturnsTrue()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("y");

        // Act
        var result = _manager.ConfirmAction("deletion");

        // Assert
        Assert.IsTrue(result);
    }

    [TestMethod]
    public void ConfirmAction_No_ReturnsFalse()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("n");

        // Act
        var result = _manager.ConfirmAction("deletion");

        // Assert
        Assert.IsFalse(result);
    }

    [TestMethod]
    public void LoopAgain_Yes_ReturnsTrue()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("y");

        // Act
        var result = _manager.LoopAgain("create");

        // Assert
        Assert.IsTrue(result);
    }

    [TestMethod]
    public void LoopAgain_No_ReturnsFalse()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Returns("n");

        // Act
        var result = _manager.LoopAgain("create");

        // Assert
        Assert.IsFalse(result);
    }

    #endregion

    #region Unexpected Failures

    [TestMethod]
    public void ReadKey_TerminalFailure_PropagatesException()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadKey(true))
            .Throws(new IOException("Terminal input failed."));

        // Act & Assert
        Assert.ThrowsException<IOException>(() => _manager.ReadKey());
    }

    [TestMethod]
    public void ReadString_TerminalFailure_PropagatesException()
    {
        // Arrange
        _terminal
            .Setup(t => t.ReadLine())
            .Throws(new IOException("Terminal input failed."));

        // Act & Assert
        Assert.ThrowsException<IOException>(
            () => _manager.ReadString("Enter a name: "));
    }

    #endregion

    #region Helpers

    private static ConsoleKeyInfo CreateKey(char character, ConsoleKey key)
    {
        return new ConsoleKeyInfo(character, key, false, false, false);
    }

    #endregion
}