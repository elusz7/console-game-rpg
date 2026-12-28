using ConsoleGame.Exceptions;
using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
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
        _terminal.SetupGet(t => t.IsInputRedirected).Returns(false);
        _output = new Mock<IOutputManager>();
        _manager = new InputManager(_output.Object, _terminal.Object);
    }

    private void Lines(params string?[] values)
    {
        var queue = new Queue<string?>(values);
        _terminal.Setup(t => t.ReadLine()).Returns(() => queue.Count > 0 ? queue.Dequeue() : throw new InvalidOperationException("Unexpected additional read."));
    }

    private void Keys(params ConsoleKeyInfo[] values)
    {
        var queue = new Queue<ConsoleKeyInfo>(values);
        _terminal.Setup(t => t.ReadKey(true)).Returns(() => queue.Count > 0 ? queue.Dequeue() : throw new InvalidOperationException("Unexpected additional key read."));
    }

    private static ConsoleKeyInfo Key(char c, ConsoleKey key) => new(c, key, false, false, false);

    [TestMethod]
    public void Constructor_NullOutput_Throws()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new InputManager(null!, _terminal.Object));
    }

    [TestMethod]
    public void Constructor_NullTerminal_Throws()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new InputManager(_output.Object, null!));
    }

    [TestMethod]
    public void ReadKey_PreservesKey()
    {
        var expected = Key('a', ConsoleKey.A);
        Keys(expected);
        Assert.AreEqual(expected, _manager.ReadKey());
    }

    [TestMethod]
    public void ReadKey_RedirectedArrow()
    {
        _terminal.SetupGet(t => t.IsInputRedirected).Returns(true);
        Lines("right");
        Assert.AreEqual(ConsoleKey.RightArrow, _manager.ReadKey().Key);
    }

    [TestMethod]
    public void ReadKey_RedirectedEmptyLine_IsEnter()
    {
        _terminal.SetupGet(t => t.IsInputRedirected).Returns(true);
        Lines("");
        Assert.AreEqual(ConsoleKey.Enter, _manager.ReadKey().Key);
    }

    [TestMethod]
    public void ReadKey_RedirectedClosed_Throws()
    {
        _terminal.SetupGet(t => t.IsInputRedirected).Returns(true);
        Lines((string?)null);
        Assert.ThrowsException<InputClosedException>(() => _manager.ReadKey());
    }

    [TestMethod]
    public void ReadKey_FailurePropagates()
    {
        _terminal.Setup(t => t.ReadKey(true)).Throws(new IOException());
        Assert.ThrowsException<IOException>(() => _manager.ReadKey());
    }

    [TestMethod]
    public void ReadMenuChoice_OptInBack()
    {
        Lines("0");

        Assert.AreEqual(0, _manager.ReadMenuChoice(3, true));

        _terminal.Verify(t => t.ReadLine(), Times.Once);
        _terminal.Verify(t => t.ReadKey(It.IsAny<bool>()), Times.Never);
    }
    
    [TestMethod]
    public void ReadMenuChoice_SingleDigitMenu_UsesLineInput()
    {
        Lines("3");

        Assert.AreEqual(3, _manager.ReadMenuChoice(5));

        _terminal.Verify(t => t.ReadLine(), Times.Once);
        _terminal.Verify(t => t.ReadKey(It.IsAny<bool>()), Times.Never);
    }

    [TestMethod]
    public void ReadMenuChoice_MultipleDigitMenu_UsesLineInput()
    {
        Lines("12");

        Assert.AreEqual(12, _manager.ReadMenuChoice(15));

        _terminal.Verify(t => t.ReadLine(), Times.Once);
        _terminal.Verify(t => t.ReadKey(It.IsAny<bool>()), Times.Never);
    }

    [TestMethod]
    public void ReadMenuChoice_BackNotAllowed_RejectsZero()
    {
        Lines("0", "2");

        Assert.AreEqual(2, _manager.ReadMenuChoice(3));

        _terminal.Verify(t => t.ReadLine(), Times.Exactly(2));
    }

    [TestMethod]
    public void ReadMenuChoice_InvalidInputs_RetriesUntilValid()
    {
        Lines("", "abc", "-1", "6", "2");

        Assert.AreEqual(2, _manager.ReadMenuChoice(5));

        _terminal.Verify(t => t.ReadLine(), Times.Exactly(5));
    }

    [TestMethod]
    public void ReadMenuChoice_RedirectedInput_UsesSameBehavior()
    {
        _terminal.SetupGet(t => t.IsInputRedirected).Returns(true);

        Lines("4");

        Assert.AreEqual(4, _manager.ReadMenuChoice(5));

        _terminal.Verify(t => t.ReadLine(), Times.Once);
        _terminal.Verify(t => t.ReadKey(It.IsAny<bool>()), Times.Never);
    }

    [TestMethod]
    public void ReadMenuChoice_ClosedInput_ThrowsInputClosedException()
    {
        Lines((string?)null);

        Assert.ThrowsException<InputClosedException>(() =>
            _manager.ReadMenuChoice(5));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void ReadMenuChoice_InvalidMaximum_ThrowsArgumentOutOfRangeException(int maximum)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _manager.ReadMenuChoice(maximum));

        _terminal.Verify(t => t.ReadLine(), Times.Never);
        _terminal.Verify(t => t.ReadKey(It.IsAny<bool>()), Times.Never);
    }

    [TestMethod]
    public void ReadBoundedInt_ZeroAllowed()
    {
        Lines("-1", "0");
        Assert.AreEqual(0, _manager.ReadBoundedInt("Number", 0, 5));
    }

    [TestMethod]
    public void ReadBoundedInt_NegativeAllowed()
    {
        Lines("-3", "-2");
        Assert.AreEqual(-2, _manager.ReadBoundedInt("Number", -2, 2));
    }

    [TestMethod]
    public void ReadBoundedInt_InvalidRange()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _manager.ReadBoundedInt("Number", 5, 4));
    }

    [TestMethod]
    public void ReadBoundedDecimal_RejectsOutsideRange()
    {
        Lines("0", "6", "5");
        Assert.AreEqual(5M, _manager.ReadBoundedDecimal("Number", 1M, 5M));
    }

    [TestMethod]
    public void ReadBoundedDecimal_InvalidRange()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _manager.ReadBoundedDecimal("Number", 5M, 4M));
    }

    [TestMethod]
    public void ReadString_TrimAndValidation()
    {
        Lines("", "no", " Y ");
        Assert.AreEqual("Y", _manager.ReadString("Text", ["y", "n"]));
    }

    [TestMethod]
    public void ReadString_EmptyValidationRejected()
    {
        Assert.ThrowsException<ArgumentException>(() => _manager.ReadString("Text", []));
    }

    [TestMethod]
    public void ReadString_CancelLiteralPreserved()
    {
        Lines("/cancel");
        Assert.AreEqual("/cancel", _manager.ReadString("Text"));
    }

    [TestMethod]
    public void ReadOptionalString_CancelReturnsNull()
    {
        Lines(" /CANCEL ");
        Assert.IsNull(_manager.ReadOptionalString("Text"));
    }

    [TestMethod]
    public void ReadOptionalString_ZeroIsText()
    {
        Lines("0");
        Assert.AreEqual("0", _manager.ReadOptionalString("Text"));
    }

    [TestMethod]
    public void ReadOptionalString_ReservedValidationRejected()
    {
        Assert.ThrowsException<ArgumentException>(() => _manager.ReadOptionalString("Text", ["/cancel"]));
    }

    [TestMethod]
    public void ReadString_ClosedAfterInvalidInputThrows()
    {
        Lines("", null);
        Assert.ThrowsException<InputClosedException>(() => _manager.ReadString("Text"));
    }

    [TestMethod]
    public void ReadString_UnexpectedFailurePropagates()
    {
        _terminal.Setup(t => t.ReadLine()).Throws(new IOException());
        Assert.ThrowsException<IOException>(() => _manager.ReadString("Text"));
    }

    [TestMethod]
    public void ConfirmAction_YesAndNo()
    {
        Lines("invalid", "Y", "N");
        Assert.IsTrue(_manager.ConfirmAction("delete"));
        Assert.IsFalse(_manager.ConfirmAction("delete"));
    }

    [TestMethod]
    public void LoopAgain_YesAndNo()
    {
        Lines("Y", "n");
        Assert.IsTrue(_manager.LoopAgain("create"));
        Assert.IsFalse(_manager.LoopAgain("create"));
    }
}
