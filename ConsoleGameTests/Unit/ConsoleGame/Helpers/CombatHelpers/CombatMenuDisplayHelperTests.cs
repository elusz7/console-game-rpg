using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
public class CombatMenuDisplayHelperTests
{
    private Mock<IOutputManager> _output = null!;
    private CombatMenuDisplayHelper _helper = null!;
    private List<(string Message, ConsoleColor Color)> _messages = null!;

    private const string Heading = "\n=== Combat Actions ===";
    private const string EmptyMessage = "No combat actions are available.";

    [TestInitialize]
    public void Setup()
    {
        _output = new Mock<IOutputManager>(MockBehavior.Strict);
        _messages = [];

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, color) => _messages.Add((message, color)));

        _helper = new CombatMenuDisplayHelper(_output.Object);
    }

    #region Constructor and Argument Validation

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatMenuDisplayHelper(null!));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void DisplayOptions_NullOptions_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.DisplayOptions(null!));

        Assert.AreEqual("options", exception.ParamName);

        Assert.AreEqual(0, _messages.Count);

        _output.VerifyNoOtherCalls();
    }

    #endregion

    #region Menu Presentation

    [TestMethod]
    public void DisplayOptions_DisplaysStandardCombatHeading()
    {
        _helper.DisplayOptions(["Basic Attack", "Skip Turn"]);

        _output.Verify(o => o.WriteLine(Heading, ConsoleColor.Cyan), Times.Once());

        Assert.AreEqual(Heading, _messages.First().Message);
        Assert.AreEqual(ConsoleColor.Cyan, _messages.First().Color);
    }

    [TestMethod]
    public void DisplayOptions_MultipleOptions_DisplaysSequentialNumbering()
    {
        _helper.DisplayOptions([
            "Basic Attack",
            "Use Skill",
            "Use Consumable",
            "Skip Turn"
        ]);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Basic Attack",
            "2. Use Skill",
            "3. Use Consumable",
            "4. Skip Turn"
        }, GetMessages());

        Assert.AreEqual(5, _messages.Count);
    }

    [TestMethod]
    public void DisplayOptions_SingleOption_StartsNumberingAtOne()
    {
        _helper.DisplayOptions(["Skip Turn"]);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Skip Turn"
        }, GetMessages());
    }

    [TestMethod]
    public void DisplayOptions_PreservesSuppliedOptionOrder()
    {
        _helper.DisplayOptions([
            "Use Consumable",
            "Basic Attack",
            "Change Equipment",
            "Use Skill",
            "Skip Turn"
        ]);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Use Consumable",
            "2. Basic Attack",
            "3. Change Equipment",
            "4. Use Skill",
            "5. Skip Turn"
        }, GetMessages());
    }

    [TestMethod]
    public void DisplayOptions_UsesYellowForActionOptions()
    {
        _helper.DisplayOptions([
            "Basic Attack",
            "Use Skill",
            "Skip Turn"
        ]);

        _output.Verify(o => o.WriteLine("1. Basic Attack", ConsoleColor.Yellow), Times.Once());
        _output.Verify(o => o.WriteLine("2. Use Skill", ConsoleColor.Yellow), Times.Once());
        _output.Verify(o => o.WriteLine("3. Skip Turn", ConsoleColor.Yellow), Times.Once());

        Assert.IsTrue(_messages.Skip(1).All(m => m.Color == ConsoleColor.Yellow));
    }

    [TestMethod]
    public void DisplayOptions_PreservesSuppliedOptionLabels()
    {
        _helper.DisplayOptions([
            "Basic Attack (Iron Sword)",
            "Use Skill (2 Available)",
            "Use Consumable (3 Available)",
            "Skip Turn"
        ]);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Basic Attack (Iron Sword)",
            "2. Use Skill (2 Available)",
            "3. Use Consumable (3 Available)",
            "4. Skip Turn"
        }, GetMessages());
    }

    [TestMethod]
    public void DisplayOptions_MoreThanNineOptions_ContinuesSequentialNumbering()
    {
        var options = Enumerable.Range(1, 12)
            .Select(number => $"Action {number}")
            .ToArray();

        _helper.DisplayOptions(options);

        Assert.AreEqual(13, _messages.Count);

        for (var i = 0; i < options.Length; i++)
        {
            Assert.AreEqual($"{i + 1}. {options[i]}", _messages[i + 1].Message);
            Assert.AreEqual(ConsoleColor.Yellow, _messages[i + 1].Color);
        }
    }

    #endregion

    #region Empty Option Collections

    [TestMethod]
    public void DisplayOptions_EmptyCollection_DisplaysFeedback()
    {
        _helper.DisplayOptions(Array.Empty<string>());

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            EmptyMessage
        }, GetMessages());

        _output.Verify(o => o.WriteLine(EmptyMessage, ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void DisplayOptions_EmptyCollection_DoesNotDisplayNumberedOptions()
    {
        _helper.DisplayOptions(Array.Empty<string>());

        Assert.AreEqual(0, _messages.Count(m => IsNumberedOption(m.Message)));
    }

    [TestMethod]
    public void DisplayOptions_NonEmptyCollection_DoesNotDisplayEmptyFeedback()
    {
        _helper.DisplayOptions(["Basic Attack", "Skip Turn"]);

        _output.Verify(o => o.WriteLine(EmptyMessage, It.IsAny<ConsoleColor>()), Times.Never());
    }

    #endregion

    #region Combat Action Integrity

    [TestMethod]
    public void DisplayOptions_DoesNotIntroduceBackOption()
    {
        _helper.DisplayOptions([
            "Basic Attack",
            "Use Skill",
            "Skip Turn"
        ]);

        Assert.IsFalse(_messages.Any(m =>
            m.Message.Contains("Back", StringComparison.OrdinalIgnoreCase)));

        Assert.IsFalse(_messages.Any(m =>
            m.Message.StartsWith("0.", StringComparison.Ordinal)));

        Assert.AreEqual(3, _messages.Count(m => IsNumberedOption(m.Message)));
    }

    [TestMethod]
    public void DisplayOptions_DoesNotIntroduceUnprovidedCombatActions()
    {
        _helper.DisplayOptions(["Basic Attack"]);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Basic Attack"
        }, GetMessages());
    }

    [TestMethod]
    public void DisplayOptions_SkipTurn_RemainsExplicitCombatAction()
    {
        _helper.DisplayOptions([
            "Basic Attack",
            "Use Skill",
            "Skip Turn"
        ]);

        Assert.AreEqual("3. Skip Turn", _messages.Last().Message);

        _output.Verify(o => o.WriteLine("3. Skip Turn", ConsoleColor.Yellow), Times.Once());

        Assert.IsFalse(_messages.Any(m =>
            m.Message.Contains("Cancel", StringComparison.OrdinalIgnoreCase)));
    }

    [TestMethod]
    public void DisplayOptions_DuplicateLabels_PreservesBothOptions()
    {
        _helper.DisplayOptions([
            "Use Skill",
            "Use Skill",
            "Skip Turn"
        ]);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Use Skill",
            "2. Use Skill",
            "3. Skip Turn"
        }, GetMessages());
    }

    [TestMethod]
    public void DisplayOptions_DoesNotModifyOriginalCollection()
    {
        var options = new List<string>
        {
            "Basic Attack",
            "Use Skill",
            "Use Consumable",
            "Skip Turn"
        };

        var originalOptions = options.ToArray();

        _helper.DisplayOptions(options);

        CollectionAssert.AreEqual(originalOptions, options.ToArray());
    }

    #endregion

    #region Repeated Menu Presentation

    [TestMethod]
    public void DisplayOptions_RepeatedCalls_RestartsNumberingAtOne()
    {
        _helper.DisplayOptions([
            "Basic Attack",
            "Use Skill",
            "Skip Turn"
        ]);

        _helper.DisplayOptions([
            "Basic Attack",
            "Skip Turn"
        ]);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Basic Attack",
            "2. Use Skill",
            "3. Skip Turn",

            Heading,
            "1. Basic Attack",
            "2. Skip Turn"
        }, GetMessages());

        _output.Verify(o => o.WriteLine(Heading, ConsoleColor.Cyan), Times.Exactly(2));
    }

    [TestMethod]
    public void DisplayOptions_OptionsChangeBetweenCalls_OnlyDisplaysCurrentOptions()
    {
        var options = new List<string>
        {
            "Basic Attack",
            "Use Skill",
            "Use Consumable",
            "Skip Turn"
        };

        _helper.DisplayOptions(options);

        _messages.Clear();

        options.Remove("Use Skill");
        options.Remove("Use Consumable");

        _helper.DisplayOptions(options);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Basic Attack",
            "2. Skip Turn"
        }, GetMessages());
    }

    [TestMethod]
    public void DisplayOptions_EmptyThenNonEmptyCollection_DisplaysNewOptionsNormally()
    {
        _helper.DisplayOptions(Array.Empty<string>());

        _helper.DisplayOptions([
            "Basic Attack",
            "Skip Turn"
        ]);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            EmptyMessage,

            Heading,
            "1. Basic Attack",
            "2. Skip Turn"
        }, GetMessages());
    }

    [TestMethod]
    public void DisplayOptions_NonEmptyThenEmptyCollection_DoesNotRetainPreviousOptions()
    {
        _helper.DisplayOptions([
            "Basic Attack",
            "Use Skill",
            "Skip Turn"
        ]);

        _messages.Clear();

        _helper.DisplayOptions(Array.Empty<string>());

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            EmptyMessage
        }, GetMessages());
    }

    #endregion

    #region Enumeration Safety

    [TestMethod]
    public void DisplayOptions_LazyEnumerable_DisplaysAllOptions()
    {
        IEnumerable<string> GetOptions()
        {
            yield return "Basic Attack";
            yield return "Use Skill";
            yield return "Skip Turn";
        }

        _helper.DisplayOptions(GetOptions());

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Basic Attack",
            "2. Use Skill",
            "3. Skip Turn"
        }, GetMessages());
    }

    [TestMethod]
    public void DisplayOptions_Enumerable_IsOnlyEnumeratedOnce()
    {
        var enumerationCount = 0;

        IEnumerable<string> GetOptions()
        {
            enumerationCount++;

            yield return "Basic Attack";
            yield return "Use Skill";
            yield return "Skip Turn";
        }

        _helper.DisplayOptions(GetOptions());

        Assert.AreEqual(1, enumerationCount);

        CollectionAssert.AreEqual(new[]
        {
            Heading,
            "1. Basic Attack",
            "2. Use Skill",
            "3. Skip Turn"
        }, GetMessages());
    }

    #endregion

    #region Test Helpers

    private string[] GetMessages() =>
        _messages.Select(m => m.Message).ToArray();

    private static bool IsNumberedOption(string message)
    {
        var separator = message.IndexOf(". ", StringComparison.Ordinal);

        return separator > 0 &&
               int.TryParse(message[..separator], out _);
    }

    #endregion
}