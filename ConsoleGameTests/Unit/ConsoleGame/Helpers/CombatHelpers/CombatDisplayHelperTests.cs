using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers;

[TestClass]
public class CombatDisplayHelperTests
{
    private Mock<IOutputManager> _output = null!;
    private CombatActionDisplayHelper _actionDisplayHelper = null!;
    private CombatMenuDisplayHelper _menuDisplayHelper = null!;
    private CombatDisplayHelper _helper = null!;

    private List<(string Message, ConsoleColor Color)> _messages = null!;

    private const string MenuHeading = "\n=== Combat Actions ===";
    private const string EmptyMenuMessage = "No combat actions are available.";

    [TestInitialize]
    public void Setup()
    {
        _output = new Mock<IOutputManager>(MockBehavior.Strict);
        _messages = [];

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, color) => _messages.Add((message, color)));

        _actionDisplayHelper = new CombatActionDisplayHelper(_output.Object);
        _menuDisplayHelper = new CombatMenuDisplayHelper(_output.Object);

        _helper = new CombatDisplayHelper(_actionDisplayHelper, _menuDisplayHelper);
    }

    #region Constructor Validation

    [TestMethod]
    public void Constructor_NullActionDisplayHelper_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatDisplayHelper(null!, _menuDisplayHelper));

        Assert.AreEqual("actionDisplayHelper", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullMenuDisplayHelper_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatDisplayHelper(_actionDisplayHelper, null!));

        Assert.AreEqual("menuDisplayHelper", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_ValidDependencies_DoesNotProduceOutput()
    {
        var helper = new CombatDisplayHelper(_actionDisplayHelper, _menuDisplayHelper);

        Assert.IsNotNull(helper);
        Assert.AreEqual(0, _messages.Count);

        _output.VerifyNoOtherCalls();
    }

    #endregion

    #region Argument Validation

    [TestMethod]
    public void DisplayActionItems_NullPlayer_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.DisplayActionItems(null!, []));

        Assert.AreEqual("player", exception.ParamName);
        Assert.AreEqual(0, _messages.Count);

        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayActionItems_NullMonsters_ThrowsArgumentNullException()
    {
        var player = new Player();

        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.DisplayActionItems(player, null!));

        Assert.AreEqual("monsters", exception.ParamName);
        Assert.AreEqual(0, _messages.Count);

        _output.VerifyNoOtherCalls();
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

    #region Menu Delegation

    [TestMethod]
    public void DisplayOptions_ValidOptions_DisplaysCombatMenu()
    {
        _helper.DisplayOptions([
            "Basic Attack",
            "Use Skill",
            "Use Consumable",
            "Skip Turn"
        ]);

        CollectionAssert.AreEqual(new[]
        {
            MenuHeading,
            "1. Basic Attack",
            "2. Use Skill",
            "3. Use Consumable",
            "4. Skip Turn"
        }, GetMessages());
    }

    [TestMethod]
    public void DisplayOptions_EmptyOptions_DisplaysEmptyMenuFeedback()
    {
        _helper.DisplayOptions(Array.Empty<string>());

        CollectionAssert.AreEqual(new[]
        {
            MenuHeading,
            EmptyMenuMessage
        }, GetMessages());

        _output.Verify(o => o.WriteLine(EmptyMenuMessage, ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void DisplayOptions_MatchesDirectMenuDisplayOutput()
    {
        var options = new[]
        {
            "Basic Attack",
            "Use Skill",
            "Change Equipment",
            "Skip Turn"
        };

        // Capture the direct helper output.
        _menuDisplayHelper.DisplayOptions(options);

        var expectedMessages = _messages.ToArray();

        _messages.Clear();

        // Capture the coordinated helper output.
        _helper.DisplayOptions(options);

        CollectionAssert.AreEqual(expectedMessages, _messages.ToArray());
    }

    [TestMethod]
    public void DisplayOptions_RepeatedCalls_DisplaysEachMenuIndependently()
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
            MenuHeading,
            "1. Basic Attack",
            "2. Use Skill",
            "3. Skip Turn",

            MenuHeading,
            "1. Basic Attack",
            "2. Skip Turn"
        }, GetMessages());

        _output.Verify(o => o.WriteLine(MenuHeading, ConsoleColor.Cyan), Times.Exactly(2));
    }

    #endregion

    #region State Integrity

    [TestMethod]
    public void DisplayOptions_DoesNotModifySuppliedOptions()
    {
        var options = new List<string>
        {
            "Basic Attack",
            "Use Skill",
            "Skip Turn"
        };

        var originalOptions = options.ToArray();

        _helper.DisplayOptions(options);

        CollectionAssert.AreEqual(originalOptions, options.ToArray());
    }

    [TestMethod]
    public void DisplayOptions_DoesNotIntroduceAdditionalMenuActions()
    {
        _helper.DisplayOptions(["Skip Turn"]);

        CollectionAssert.AreEqual(new[]
        {
            MenuHeading,
            "1. Skip Turn"
        }, GetMessages());
    }

    #endregion

    #region Exception Propagation

    [TestMethod]
    public void DisplayOptions_OutputThrows_PropagatesOriginalException()
    {
        var error = new InvalidOperationException("Unable to display combat menu.");

        _output.Setup(o => o.WriteLine(MenuHeading, ConsoleColor.Cyan))
            .Throws(error);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _helper.DisplayOptions(["Basic Attack", "Skip Turn"])));

        Assert.AreEqual(0, _messages.Count);

        _output.Verify(o => o.WriteLine(MenuHeading, ConsoleColor.Cyan), Times.Once());

        _output.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void DisplayOptions_EnumerationThrows_PropagatesOriginalException()
    {
        var error = new InvalidOperationException("Unable to enumerate combat options.");

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _helper.DisplayOptions(GetOptions())));

        CollectionAssert.AreEqual(new[]
        {
            MenuHeading,
            "1. Basic Attack"
        }, GetMessages());
        return;

        IEnumerable<string> GetOptions()
        {
            yield return "Basic Attack";

            throw error;
        }
    }

    #endregion

    #region Test Helpers

    private string[] GetMessages() =>
        [.. _messages.Select(m => m.Message)];

    #endregion

    #region Action Display Delegation

[TestMethod]
public void DisplayActionItems_ValidCombatants_DelegatesToActionDisplayHelper()
{
    var player = new Player { Name = "Test Hero" };
    var monster = new Monster { Name = "Test Monster" };

    player.AddActionItem("Player attacks.");
    monster.AddActionItem("Monster takes damage.");

    _helper.DisplayActionItems(player, [monster]);

    CollectionAssert.AreEqual(new[]
    {
        "\n=== Combat Results ===",
        "Player attacks.",
        "Monster takes damage."
    }, GetMessages());

    Assert.AreEqual(0, player.ActionItems.Count);
    Assert.AreEqual(0, monster.ActionItems.Count);
}

[TestMethod]
public void DisplayActionItems_EmptyMonsters_HandlesCollectionSafely()
{
    var player = new Player { Name = "Test Hero" };

    player.AddActionItem("Player action.");

    _helper.DisplayActionItems(player, []);

    CollectionAssert.AreEqual(new[]
    {
        "\n=== Combat Results ===",
        "Player action."
    }, GetMessages());

    Assert.AreEqual(0, player.ActionItems.Count);
}

[TestMethod]
public void DisplayActionItems_MatchesDirectActionDisplayOutput()
{
    var player = new Player { Name = "Test Hero" };
    var monster = new Monster { Name = "Test Monster" };

    player.AddActionItem("Player attacks.");
    monster.AddActionItem("Monster takes damage.");

    _actionDisplayHelper.DisplayActionItems(player, [monster]);

    var expectedMessages = _messages.ToArray();

    _messages.Clear();

    player.AddActionItem("Player attacks.");
    monster.AddActionItem("Monster takes damage.");

    _helper.DisplayActionItems(player, [monster]);

    CollectionAssert.AreEqual(expectedMessages, _messages.ToArray());
}

[TestMethod]
public void DisplayActionItems_DoesNotModifyCombatantState()
{
    var player = new Player
    {
        Name = "Test Hero",
        Level = 5,
        CurrentHealth = 75,
        MaxHealth = 100
    };

    var monster = new Monster
    {
        Name = "Test Monster",
        Level = 4,
        CurrentHealth = 30,
        MaxHealth = 50,
        AttackPower = 10m
    };

    player.AddActionItem("Player attacks.");
    monster.AddActionItem("Monster takes damage.");

    _helper.DisplayActionItems(player, [monster]);

    Assert.AreEqual(75, player.CurrentHealth);
    Assert.AreEqual(100, player.MaxHealth);
    Assert.AreEqual(5, player.Level);

    Assert.AreEqual(30, monster.CurrentHealth);
    Assert.AreEqual(50, monster.MaxHealth);
    Assert.AreEqual(4, monster.Level);
    Assert.AreEqual(10m, monster.AttackPower);
}

[TestMethod]
public void DisplayActionItems_OutputThrows_PropagatesOriginalException()
{
    var player = new Player { Name = "Test Hero" };
    var monster = new Monster { Name = "Test Monster" };

    player.AddActionItem("Player attacks.");
    monster.AddActionItem("Monster takes damage.");

    var error = new InvalidOperationException("Unable to display combat action.");

    _output.Setup(o => o.WriteLine("Monster takes damage.", ConsoleColor.Cyan))
        .Throws(error);

    Assert.AreSame(error,
        Assert.ThrowsException<InvalidOperationException>(() =>
            _helper.DisplayActionItems(player, [monster])));

    Assert.AreEqual(1, player.ActionItems.Count);
    Assert.AreEqual(1, monster.ActionItems.Count);
}

#endregion
}