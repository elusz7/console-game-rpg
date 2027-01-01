using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.DungeonHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.LoggingTests;

[TestClass]
public class DungeonConfigurationHelperLoggingTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<ILogger<DungeonConfigurationHelper>> _logger = null!;
    private DungeonConfigurationHelper _helper = null!;
    private Mock<IPlayer> _player = null!;

    private const int Level = 10;
    private const string Menu = "Dungeon configuration menu selection: {MenuChoice}";
    private const string Standard = "Creating standard dungeon configuration at level {DungeonLevel}.";
    private const string StandardTheme = "Selected standard dungeon theme. Mythos: {Mythos}, Creature family: {CreatureFamily}";
    private const string Custom = "Creating custom dungeon configuration at level {DungeonLevel}.";
    private const string CustomCancelled = "Custom dungeon theme selection cancelled.";
    private const string CustomTheme = "Selected custom dungeon theme. Mythos: {Mythos}, Creature family: {CreatureFamily}";
    private const string CustomCreated = "Created custom dungeon configuration. Level: {DungeonLevel}, Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}";
    private const string Eligibility = "Retrieved eligible dungeon themes for level {DungeonLevel}. Mythos count: {MythosCount}, Creature family count: {FamilyCount}";
    private const string NoThemes = "No eligible dungeon themes are available for level {DungeonLevel}.";
    private const string Confirmation = "Dungeon configuration confirmation result: {Confirmed}";

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        _logger = new Mock<ILogger<DungeonConfigurationHelper>>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _player = new Mock<IPlayer>();
        _player.SetupGet(p => p.Level).Returns(Level);

        _helper = new DungeonConfigurationHelper(_input.Object, _output.Object, _factory.Object, _logger.Object);
    }

    #region Standard configuration

    [TestMethod]
    public void EstablishDungeonConfiguration_MenuCancelled_LogsMenuChoiceOnly()
    {
        ChooseMenu(0);

        Assert.IsNull(_helper.EstablishDungeonConfiguration(_player.Object));

        Check(Menu, LogLevel.Trace, ("MenuChoice", 0));
        Assert.AreEqual(1, Logs().Count);
        _factory.VerifyNoOtherCalls();
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_StandardOlympian_LogsSelectedTheme()
    {
        ChooseMenu(1);
        Eligible([MythosType.Primordial, MythosType.Olympian, MythosType.Sunborn], [CreatureFamily.Beast]);

        var result = _helper.EstablishDungeonConfiguration(_player.Object);

        Assert.AreEqual(new DungeonConfiguration(Level, MythosType.Olympian, null,
            DungeonSize.Small, DungeonBalance.Balanced), result);
        CheckStandardSelection(MythosType.Olympian, null, 3, 1);
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_StandardOlympianUnavailable_LogsFallbackMythos()
    {
        var options = new[] { MythosType.Sunborn, MythosType.Primordial };
        var expected = options.OrderBy(m => m).First();

        ChooseMenu(1);
        Eligible(options.OrderByDescending(m => m).ToList(), [CreatureFamily.Beast]);

        var result = _helper.EstablishDungeonConfiguration(_player.Object);

        Assert.AreEqual(new DungeonConfiguration(Level, expected, null,
            DungeonSize.Small, DungeonBalance.Balanced), result);
        CheckStandardSelection(expected, null, 2, 1);
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_StandardFamilyFallback_LogsNullMythosAndSelectedFamily()
    {
        ChooseMenu(1);
        Eligible([], [CreatureFamily.Beast]);

        var result = _helper.EstablishDungeonConfiguration(_player.Object);

        Assert.AreEqual(new DungeonConfiguration(Level, null, CreatureFamily.Beast,
            DungeonSize.Small, DungeonBalance.Balanced), result);
        CheckStandardSelection(null, CreatureFamily.Beast, 0, 1);
    }

    #endregion

    #region Custom configuration

    [TestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun)]
    public void EstablishDungeonConfiguration_CustomMythos_LogsRequestedSizeBalanceAndTheme(
        DungeonSize size, DungeonBalance balance)
    {
        Eligible([MythosType.Olympian, MythosType.Sunborn], [CreatureFamily.Beast]);
        ChooseCustom("Mythos: Sunborn", size, balance);

        var result = _helper.EstablishDungeonConfiguration(_player.Object);

        Assert.AreEqual(new DungeonConfiguration(Level, MythosType.Sunborn, null, size, balance), result);
        CheckCustomSelection(size, balance, MythosType.Sunborn, null, 2, 1);
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_CustomFamily_LogsNullMythosAndSelectedFamily()
    {
        Eligible([MythosType.Olympian], [CreatureFamily.Beast]);
        ChooseCustom("Creature Family: Beast", DungeonSize.Large, DungeonBalance.Overrun);

        var result = _helper.EstablishDungeonConfiguration(_player.Object);

        Assert.AreEqual(new DungeonConfiguration(Level, null, CreatureFamily.Beast,
            DungeonSize.Large, DungeonBalance.Overrun), result);
        CheckCustomSelection(DungeonSize.Large, DungeonBalance.Overrun, null, CreatureFamily.Beast, 1, 1);
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_DuplicateEligibilityResults_LogsRawCountsBeforeDeduplication()
    {
        Eligible([MythosType.Olympian, MythosType.Olympian], [CreatureFamily.Beast, CreatureFamily.Beast]);
        ChooseCustom("Mythos: Olympian", DungeonSize.Small, DungeonBalance.Balanced);

        var result = _helper.EstablishDungeonConfiguration(_player.Object);

        Assert.AreEqual(new DungeonConfiguration(Level, MythosType.Olympian, null,
            DungeonSize.Small, DungeonBalance.Balanced), result);
        CheckCustomSelection(DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null, 2, 2);
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_CustomThemeCancelled_LogsCancellationWithoutConfiguration()
    {
        ChooseMenu(2);
        Eligible([MythosType.Olympian], [CreatureFamily.Beast]);
        _input.Setup(i => i.Selector(It.IsAny<List<DungeonTheme>>(), It.IsAny<Func<DungeonTheme, string>>(),
            "Select the dungeon theme", It.IsAny<Func<DungeonTheme, ConsoleColor>?>())).Returns((DungeonTheme?)null);

        Assert.IsNull(_helper.EstablishDungeonConfiguration(_player.Object));

        Check(Menu, LogLevel.Trace, ("MenuChoice", 2));
        Check(Custom, LogLevel.Debug, ("DungeonLevel", Level));
        CheckEligibility(1, 1);
        Check(CustomCancelled, LogLevel.Debug);
        Order(Menu, Custom, Eligibility, CustomCancelled);
        Absent(Standard, StandardTheme, CustomTheme, CustomCreated, NoThemes, Confirmation);
        _input.Verify(i => i.GetEnumChoice<DungeonSize>(It.IsAny<string>()), Times.Never);
        _input.Verify(i => i.GetEnumChoice<DungeonBalance>(It.IsAny<string>()), Times.Never);
    }

    #endregion

    #region Eligibility and confirmation

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void EstablishDungeonConfiguration_NoEligibleThemes_LogsWarning(int menuChoice)
    {
        ChooseMenu(menuChoice);
        Eligible([], []);

        Assert.IsNull(_helper.EstablishDungeonConfiguration(_player.Object));

        var mode = menuChoice == 1 ? Standard : Custom;
        Check(Menu, LogLevel.Trace, ("MenuChoice", menuChoice));
        Check(mode, LogLevel.Debug, ("DungeonLevel", Level));
        CheckEligibility(0, 0);
        Check(NoThemes, LogLevel.Warning, ("DungeonLevel", Level));
        Order(Menu, mode, Eligibility, NoThemes);
        Absent(StandardTheme, CustomTheme, CustomCreated, CustomCancelled, Confirmation);
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
        _output.Verify(o => o.WriteLine($"No dungeon themes are currently available at level {Level}.",
            ConsoleColor.Yellow), Times.Once);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ConfirmDungeonConfiguration_LogsConfirmationResult(bool confirmed)
    {
        var configuration = new DungeonConfiguration(Level, MythosType.Olympian, null,
            DungeonSize.Small, DungeonBalance.Balanced);

        _input.Setup(i => i.ReadMenuChoice(1, true)).Returns(confirmed ? 1 : 0);

        Assert.AreEqual(confirmed, _helper.ConfirmDungeonConfiguration(configuration));

        Check(Confirmation, LogLevel.Trace, ("Confirmed", confirmed));
        Assert.AreEqual(1, Logs().Count);
        _factory.VerifyNoOtherCalls();
        _input.Verify(i => i.ReadMenuChoice(1, true), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EstablishThenConfirmDungeonConfiguration_LogsConfigurationBeforeConfirmation(bool custom)
    {
        Eligible([MythosType.Olympian], [CreatureFamily.Beast]);

        if (custom)
            ChooseCustom("Creature Family: Beast", DungeonSize.Medium, DungeonBalance.Overrun);
        else
            ChooseMenu(1);

        _input.Setup(i => i.ReadMenuChoice(1, true)).Returns(0);

        var configuration = _helper.EstablishDungeonConfiguration(_player.Object);
        Assert.IsNotNull(configuration);
        Assert.IsFalse(_helper.ConfirmDungeonConfiguration(configuration));

        Check(Confirmation, LogLevel.Trace, ("Confirmed", false));
        Order(Menu, custom ? Custom : Standard, Eligibility, custom ? CustomCreated : StandardTheme, Confirmation);
        Absent(NoThemes, CustomCancelled);
    }

    [TestMethod]
    [DataRow(1, true)]
    [DataRow(1, false)]
    [DataRow(2, true)]
    [DataRow(2, false)]
    public void EstablishDungeonConfiguration_EligibilityLookupFailure_DoesNotLogCompletedEligibility(
        int menuChoice, bool failMythos)
    {
        ChooseMenu(menuChoice);
        var error = new InvalidOperationException("Eligibility lookup failed.");

        if (failMythos)
            _factory.Setup(f => f.GetEligibleDungeonMythos(Level)).Throws(error);
        else
        {
            _factory.Setup(f => f.GetEligibleDungeonMythos(Level)).Returns([MythosType.Olympian]);
            _factory.Setup(f => f.GetEligibleDungeonFamilies(Level)).Throws(error);
        }

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(
            () => _helper.EstablishDungeonConfiguration(_player.Object)));

        var mode = menuChoice == 1 ? Standard : Custom;
        Check(Menu, LogLevel.Trace, ("MenuChoice", menuChoice));
        Check(mode, LogLevel.Debug, ("DungeonLevel", Level));
        Order(Menu, mode);
        Absent(Eligibility, NoThemes, StandardTheme, CustomTheme, CustomCancelled, CustomCreated, Confirmation);
        Assert.IsFalse(Logs().Any(l => l.Exception != null));

        if (failMythos)
            _factory.Verify(f => f.GetEligibleDungeonFamilies(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_CustomSizeSelectionFailure_DoesNotLogCompletedConfiguration()
    {
        Eligible([MythosType.Olympian], []);
        ChooseCustom("Mythos: Olympian", DungeonSize.Small, DungeonBalance.Balanced);

        var error = new InvalidOperationException("Size selection failed.");
        _input.Setup(i => i.GetEnumChoice<DungeonSize>("What size dungeon would you like to challenge?")).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(
            () => _helper.EstablishDungeonConfiguration(_player.Object)));

        Check(CustomTheme, LogLevel.Trace, ("Mythos", MythosType.Olympian), ("CreatureFamily", null));
        Order(Menu, Custom, Eligibility, CustomTheme);
        Absent(CustomCreated, CustomCancelled, Confirmation);
        _input.Verify(i => i.GetEnumChoice<DungeonBalance>(It.IsAny<string>()), Times.Never);
    }

    #endregion

    #region Fixtures

    private void ChooseMenu(int choice)
        => _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(choice);

    private void Eligible(List<MythosType> mythos, List<CreatureFamily> families)
    {
        _factory.Setup(f => f.GetEligibleDungeonMythos(Level)).Returns(mythos);
        _factory.Setup(f => f.GetEligibleDungeonFamilies(Level)).Returns(families);
    }

    private void ChooseCustom(string label, DungeonSize size, DungeonBalance balance)
    {
        ChooseMenu(2);

        _input.Setup(i => i.Selector(It.IsAny<List<DungeonTheme>>(), It.IsAny<Func<DungeonTheme, string>>(),
            "Select the dungeon theme", It.IsAny<Func<DungeonTheme, ConsoleColor>?>()))
            .Returns((List<DungeonTheme> themes, Func<DungeonTheme, string> display, string _,
                Func<DungeonTheme, ConsoleColor>? _) => themes.Single(t => display(t) == label));

        _input.Setup(i => i.GetEnumChoice<DungeonSize>("What size dungeon would you like to challenge?")).Returns(size);
        _input.Setup(i => i.GetEnumChoice<DungeonBalance>("How would you like your dungeon balanced?")).Returns(balance);
    }

    #endregion

    #region Log assertions

    private void CheckEligibility(int mythosCount, int familyCount)
        => Check(Eligibility, LogLevel.Trace, ("DungeonLevel", Level), ("MythosCount", mythosCount), ("FamilyCount", familyCount));

    private void CheckStandardSelection(MythosType? mythos, CreatureFamily? family, int mythosCount, int familyCount)
    {
        Check(Menu, LogLevel.Trace, ("MenuChoice", 1));
        Check(Standard, LogLevel.Debug, ("DungeonLevel", Level));
        CheckEligibility(mythosCount, familyCount);
        Check(StandardTheme, LogLevel.Trace, ("Mythos", mythos), ("CreatureFamily", family));
        Order(Menu, Standard, Eligibility, StandardTheme);
        Absent(Custom, CustomTheme, CustomCreated, CustomCancelled, NoThemes, Confirmation);
    }

    private void CheckCustomSelection(DungeonSize size, DungeonBalance balance, MythosType? mythos,
        CreatureFamily? family, int mythosCount, int familyCount)
    {
        Check(Menu, LogLevel.Trace, ("MenuChoice", 2));
        Check(Custom, LogLevel.Debug, ("DungeonLevel", Level));
        CheckEligibility(mythosCount, familyCount);
        Check(CustomTheme, LogLevel.Trace, ("Mythos", mythos), ("CreatureFamily", family));
        Check(CustomCreated, LogLevel.Debug, ("DungeonLevel", Level), ("DungeonSize", size),
            ("DungeonBalance", balance), ("Mythos", mythos), ("CreatureFamily", family));
        Order(Menu, Custom, Eligibility, CustomTheme, CustomCreated);
        Absent(Standard, StandardTheme, CustomCancelled, NoThemes, Confirmation);
    }

    private sealed record LogEntry(LogLevel Level, string Template, Dictionary<string, object?> Properties, Exception? Exception);

    private List<LogEntry> Logs()
    {
        return _logger.Invocations
            .Where(i => i.Method.Name == nameof(ILogger.Log))
            .Select(i =>
            {
                var properties = ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2])
                    .ToDictionary(p => p.Key, p => p.Value);
                var template = (string)properties["{OriginalFormat}"]!;
                properties.Remove("{OriginalFormat}");

                return new LogEntry((LogLevel)i.Arguments[0], template, properties, i.Arguments[3] as Exception);
            })
            .ToList();
    }

    private void Check(string template, LogLevel level, params (string Key, object? Value)[] properties)
        => CheckLog(template, level, null, properties);

    private void CheckLog(string template, LogLevel level, Exception? exception,
        params (string Key, object? Value)[] properties)
    {
        var matching = Logs().Where(l => l.Template == template).ToList();
        Assert.AreEqual(1, matching.Count, $"Expected exactly one log with template: {template}");

        var log = matching.Single();
        Assert.AreEqual(level, log.Level, template);
        Assert.AreSame(exception, log.Exception, $"Incorrect exception for: {template}");
        Assert.AreEqual(properties.Length, log.Properties.Count, $"Incorrect property count: {template}");

        foreach (var (key, expected) in properties)
        {
            Assert.IsTrue(log.Properties.TryGetValue(key, out var actual), $"Missing property {key}: {template}");
            Assert.AreEqual(expected, actual, $"Incorrect value for {key}: {template}");
        }
    }

    private void Absent(params string[] templates)
    {
        var logs = Logs();
        foreach (var template in templates)
            Assert.IsFalse(logs.Any(l => l.Template == template), $"Unexpected log: {template}");
    }

    private void Order(params string[] templates)
    {
        var logs = Logs();
        var previous = -1;

        foreach (var template in templates)
        {
            var next = logs.FindIndex(previous + 1, l => l.Template == template);
            Assert.IsTrue(next > previous, $"Missing or out-of-order log: {template}");
            previous = next;
        }
    }

    #endregion
}
