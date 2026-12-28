using ConsoleGame.Exceptions;
using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using Moq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace ConsoleGameTests.Unit.ConsoleGame.Managers;

[TestClass]
public class InputManagerSelectionTests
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
    public void ReadSelection_ZeroCancels()
    {
        Lines("0");
        Assert.IsNull(_manager.ReadSelection("Choose", 3));
    }

    [TestMethod]
    public void ReadSelection_LegacyCancel()
    {
        Lines("-1");
        Assert.IsNull(_manager.ReadSelection("Choose", 3));
    }

    [TestMethod]
    public void ReadSelection_RejectsInvalidIndex()
    {
        Lines("-2", "4", "3");
        Assert.AreEqual<int?>(3, _manager.ReadSelection("Choose", 3));
    }

    [TestMethod]
    public void ReadSelection_EmptyDoesNotRead()
    {
        Assert.IsNull(_manager.ReadSelection("Choose", 0));
        _terminal.Verify(t => t.ReadLine(), Times.Never);
    }

    [TestMethod]
    public void ReadSelection_NegativeCountThrows()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _manager.ReadSelection("Choose", -1));
    }

    [TestMethod]
    public void Selector_EmptyDoesNotRead()
    {
        Assert.IsNull(_manager.Selector(new List<string>(), x => x, "Choose"));
        _output.Verify(o => o.WriteLine("No items available to select.", ConsoleColor.Yellow), Times.Once);
        _terminal.Verify(t => t.ReadLine(), Times.Never);
    }

    [TestMethod]
    public void Viewer_EmptyDoesNotRead()
    {
        Assert.IsNull(_manager.Viewer(new List<string>(), x => x, ""));
        _output.Verify(o => o.WriteLine("No items available to display.", ConsoleColor.Yellow), Times.Once);
        _terminal.Verify(t => t.ReadLine(), Times.Never);
    }

    [TestMethod]
    public void Selector_ZeroCancels()
    {
        Lines("0");
        Assert.IsNull(_manager.Selector(new List<string>{"a", "b"}, x => x, "Choose"));
    }

    [TestMethod]
    public void Selector_LegacyCancel()
    {
        Lines("-1");
        Assert.IsNull(_manager.Selector(new List<string>{"a", "b"}, x => x, "Choose"));
    }

    [TestMethod]
    public void Selector_TwelfthItem()
    {
        Lines("12");
        Assert.AreEqual("12", _manager.Selector(Enumerable.Range(1, 12).Select(x => x.ToString()).ToList(), x => x, "Choose"));
    }

    [TestMethod]
    public void Selector_InvalidThenValid()
    {
        Lines("3", "2");
        Assert.AreEqual("b", _manager.Selector(new List<string>{"a", "b"}, x => x, "Choose"));
    }

    [TestMethod]
    public void Viewer_SmallListRemainsBuffered()
    {
        Assert.IsNull(_manager.Viewer(new List<string>{"a"}, x => x, ""));
        _output.Verify(o => o.WriteLine("1. a", ConsoleColor.White), Times.Once);
        _output.Verify(o => o.Display(), Times.Never);
    }

    [TestMethod]
    public void GetEnumChoice_LegacySelection()
    {
        Lines("1");
        Assert.AreEqual(DayOfWeek.Sunday, _manager.GetEnumChoice<DayOfWeek>("Choose"));
    }

    [TestMethod]
    public void GetOptionalEnumChoice_ZeroCancels()
    {
        Lines("0");
        Assert.IsNull(_manager.GetOptionalEnumChoice<DayOfWeek>("Choose"));
    }

    [TestMethod]
    public void GetOptionalEnumChoice_ZeroValuedEnumCanBeSelected()
    {
        Lines("1");
        Assert.AreEqual<DayOfWeek?>(DayOfWeek.Sunday, _manager.GetOptionalEnumChoice<DayOfWeek>("Choose"));
    }

    [TestMethod]
    public void DisplayEditMenu_EmptyPropertiesRetainsExit()
    {
        Lines("1");
        Assert.AreEqual(1, _manager.DisplayEditMenu([]));
    }

}
