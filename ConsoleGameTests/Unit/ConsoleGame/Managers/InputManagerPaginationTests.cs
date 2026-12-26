using ConsoleGame.Exceptions;
using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using Moq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ConsoleGameTests.Unit.ConsoleGame.Managers;

[TestClass]
public class InputManagerPaginationTests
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
    public void Selector_SecondPageSelection()
    {
        Keys(Key('\0', ConsoleKey.RightArrow), Key('1', ConsoleKey.D1));
        Assert.AreEqual("10", _manager.Selector(Items(13), x => x, "Choose"));
    }

    [TestMethod]
    public void Selector_LastPageRejectsMissingItem()
    {
        Keys(Key('\0', ConsoleKey.RightArrow), Key('9', ConsoleKey.D9), Key('4', ConsoleKey.D4));
        Assert.AreEqual("13", _manager.Selector(Items(13), x => x, "Choose"));
        _output.Verify(o => o.WriteLine("Invalid selection. Enter 1-4, an arrow, or 0/Q.", ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void Selector_FirstPageBoundary()
    {
        Keys(Key('\0', ConsoleKey.LeftArrow), Key('1', ConsoleKey.D1));
        Assert.AreEqual("1", _manager.Selector(Items(13), x => x, "Choose"));
        _output.Verify(o => o.WriteLine("Already on the first page.", ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void Selector_LastPageBoundary()
    {
        Keys(Key('\0', ConsoleKey.RightArrow), Key('\0', ConsoleKey.RightArrow), Key('1', ConsoleKey.D1));
        Assert.AreEqual("10", _manager.Selector(Items(13), x => x, "Choose"));
        _output.Verify(o => o.WriteLine("Already on the last page.", ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void Selector_ReturnToPreviousPage()
    {
        Keys(Key('\0', ConsoleKey.DownArrow), Key('\0', ConsoleKey.UpArrow), Key('9', ConsoleKey.D9));
        Assert.AreEqual("9", _manager.Selector(Items(13), x => x, "Choose"));
    }

    [TestMethod]
    public void Selector_ZeroCancels()
    {
        Keys(Key('0', ConsoleKey.D0));
        Assert.IsNull(_manager.Selector(Items(13), x => x, "Choose"));
    }

    [TestMethod]
    public void Selector_QCancels()
    {
        Keys(Key('q', ConsoleKey.Q));
        Assert.IsNull(_manager.Selector(Items(13), x => x, "Choose"));
    }

    [TestMethod]
    public void Selector_UnicodeDigitRejected()
    {
        Keys(Key('²', (ConsoleKey)0), Key('1', ConsoleKey.D1));
        Assert.AreEqual("1", _manager.Selector(Items(13), x => x, "Choose"));
    }

    [TestMethod]
    public void Viewer_DigitDoesNotSelect()
    {
        Keys(Key('1', ConsoleKey.D1), Key('q', ConsoleKey.Q));
        Assert.IsNull(_manager.Viewer(Items(13), x => x, ""));
        _output.Verify(o => o.WriteLine("Invalid input. Use an arrow or 0/Q.", ConsoleColor.Red), Times.Once);
    }

    [TestMethod]
    public void Selector_ExactPageMultiple()
    {
        Keys(Key('\0', ConsoleKey.RightArrow), Key('9', ConsoleKey.D9));
        Assert.AreEqual("18", _manager.Selector(Items(18), x => x, "Choose"));
    }

    [TestMethod]
    public void Selector_RedirectedNavigation()
    {
        _terminal.SetupGet(t => t.IsInputRedirected).Returns(true);
        Lines("right", "4");
        Assert.AreEqual("13", _manager.Selector(Items(13), x => x, "Choose"));
    }

    [TestMethod]
    public void Selector_RedirectedClosedInput()
    {
        _terminal.SetupGet(t => t.IsInputRedirected).Returns(true);
        Lines((string?)null);
        Assert.ThrowsException<InputClosedException>(() => _manager.Selector(Items(13), x => x, "Choose"));
    }

    private static List<string> Items(int count) => Enumerable.Range(1, count).Select(x => x.ToString()).ToList();
}
