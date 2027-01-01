using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.DungeonHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class DungeonConfigurationHelperTests
{
    private const int MinimumLevel = 10;
    private const string ThemePrompt = "Select the dungeon theme";
    private const string SizePrompt = "What size dungeon would you like to challenge?";
    private const string BalancePrompt = "How would you like your dungeon balanced?";

    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private DungeonConfigurationHelper _helper = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        _helper = new DungeonConfigurationHelper(_input.Object, _output.Object,
            _factory.Object, NullLogger<DungeonConfigurationHelper>.Instance);
    }

    #region Constructor validation

    [TestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("dungeonFactory")]
    [DataRow("logger")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new DungeonConfigurationHelper(
            parameter == "inputManager" ? null! : _input.Object,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "dungeonFactory" ? null! : _factory.Object,
            parameter == "logger" ? null! : NullLogger<DungeonConfigurationHelper>.Instance));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Configuration selection

    [TestMethod]
    public void EstablishDungeonConfiguration_MenuCancelled_DoesNotQueryEligibleThemes()
    {
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        Assert.IsNull(_helper.EstablishDungeonConfiguration(NewPlayer()));

        VerifyConfigurationMenu();
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
        VerifyNoFinalConfiguration();
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(17)]
    [DataRow(25)]
    public void EstablishDungeonConfiguration_Standard_PrefersOlympianAndUsesPlayerLevel(int level)
    {
        var player = NewPlayer(level);
        ArrangeMenu(1, level, [MythosType.Sunborn, MythosType.Primordial, MythosType.Olympian], [CreatureFamily.Beast]);

        var result = _helper.EstablishDungeonConfiguration(player);

        Assert.AreEqual(new DungeonConfiguration(level, MythosType.Olympian, null,
            DungeonSize.Small, DungeonBalance.Balanced), result);
        VerifyStandardOnly(level);
        VerifyConfigurationMenu();
        VerifyNoFinalConfiguration();
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_Standard_OlympianUnavailable_SelectsFirstOrderedMythos()
    {
        var mythos = new[] { MythosType.Sunborn, MythosType.Primordial };
        var expected = mythos.OrderBy(m => m).First();

        ArrangeMenu(1, MinimumLevel, mythos.OrderByDescending(m => m).ToList(), [CreatureFamily.Beast]);

        var result = _helper.EstablishDungeonConfiguration(NewPlayer());

        Assert.AreEqual(new DungeonConfiguration(MinimumLevel, expected, null,
            DungeonSize.Small, DungeonBalance.Balanced), result);
        VerifyStandardOnly(MinimumLevel);
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_Standard_NoEligibleMythos_FallsBackToFirstOrderedFamily()
    {
        var families = Enum.GetValues<CreatureFamily>().Distinct().OrderBy(f => f).Take(2).ToArray();

        ArrangeMenu(1, MinimumLevel, [], families.Reverse().ToList());

        var result = _helper.EstablishDungeonConfiguration(NewPlayer());

        Assert.AreEqual(new DungeonConfiguration(MinimumLevel, null, families[0],
            DungeonSize.Small, DungeonBalance.Balanced), result);
        VerifyStandardOnly(MinimumLevel);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void EstablishDungeonConfiguration_NoEligibleThemes_DisplaysFeedbackAndReturnsNull(int choice)
    {
        ArrangeMenu(choice, MinimumLevel, [], []);

        Assert.IsNull(_helper.EstablishDungeonConfiguration(NewPlayer()));

        VerifyEligibility(MinimumLevel);
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
        VerifyNoFinalConfiguration();
        _output.Verify(o => o.WriteLine($"No dungeon themes are currently available at level {MinimumLevel}.",
            ConsoleColor.Yellow), Times.Once);
    }

    #endregion

    #region Custom configuration

    [TestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun)]
    public void EstablishDungeonConfiguration_Custom_MythosSelected_UsesRequestedSizeAndBalance(
        DungeonSize size, DungeonBalance balance)
    {
        const int level = 12;
        ArrangeMenu(2, level, [MythosType.Olympian, MythosType.Sunborn], [CreatureFamily.Beast]);
        SelectTheme("Mythos: Sunborn");
        ChooseSizeAndBalance(size, balance);

        var result = _helper.EstablishDungeonConfiguration(NewPlayer(level));

        Assert.AreEqual(new DungeonConfiguration(level, MythosType.Sunborn, null, size, balance), result);
        VerifyCustomSelection(level);
        VerifyNoFinalConfiguration();
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_Custom_FamilySelected_DoesNotAlsoSelectMythos()
    {
        const int level = 15;
        ArrangeMenu(2, level, [MythosType.Olympian], [CreatureFamily.Beast]);
        SelectTheme("Creature Family: Beast");
        ChooseSizeAndBalance(DungeonSize.Large, DungeonBalance.Overrun);

        var result = _helper.EstablishDungeonConfiguration(NewPlayer(level));

        Assert.AreEqual(new DungeonConfiguration(level, null, CreatureFamily.Beast,
            DungeonSize.Large, DungeonBalance.Overrun), result);
        VerifyCustomSelection(level);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EstablishDungeonConfiguration_Custom_OnlyOneThemeTypeAvailable_CanSelectTheme(bool familyTheme)
    {
        var label = familyTheme ? "Creature Family: Beast" : "Mythos: Primordial";

        ArrangeMenu(2, MinimumLevel, familyTheme ? [] : [MythosType.Primordial],
            familyTheme ? [CreatureFamily.Beast] : []);
        SelectTheme(label, labels => CollectionAssert.AreEqual(new[] { label }, labels));
        ChooseSizeAndBalance(DungeonSize.Medium, DungeonBalance.Balanced);

        var result = _helper.EstablishDungeonConfiguration(NewPlayer());

        Assert.AreEqual(new DungeonConfiguration(MinimumLevel,
            familyTheme ? null : MythosType.Primordial,
            familyTheme ? CreatureFamily.Beast : null,
            DungeonSize.Medium, DungeonBalance.Balanced), result);
        VerifyCustomSelection(MinimumLevel);
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_Custom_EligibleThemesAreDistinctOrderedAndGroupedByThemeType()
    {
        var families = Enum.GetValues<CreatureFamily>().Distinct().OrderBy(f => f).Take(2).ToArray();
        var mythos = new[] { MythosType.Sunborn, MythosType.Olympian, MythosType.Sunborn, MythosType.Primordial };
        var familyOptions = families.Reverse().Append(families[0]).ToList();

        ArrangeMenu(2, MinimumLevel, mythos.ToList(), familyOptions);

        string[]? displayed = null;
        SelectTheme(null, labels => displayed = labels);

        Assert.IsNull(_helper.EstablishDungeonConfiguration(NewPlayer()));

        var expected = mythos.Distinct().OrderBy(m => m).Select(m => $"Mythos: {m}")
            .Concat(families.Select(f => $"Creature Family: {f}")).ToArray();
        Assert.IsNotNull(displayed);
        CollectionAssert.AreEqual(expected, displayed);
        VerifyEligibility(MinimumLevel);
        VerifyThemeSelectionOnly();
        VerifyNoFinalConfiguration();
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_Custom_ThemeSelectionCancelled_DoesNotRequestSizeBalanceOrConfirmation()
    {
        ArrangeMenu(2, MinimumLevel, [MythosType.Olympian], [CreatureFamily.Beast]);
        SelectTheme(null);

        Assert.IsNull(_helper.EstablishDungeonConfiguration(NewPlayer()));

        VerifyEligibility(MinimumLevel);
        VerifyThemeSelectionOnly();
        VerifyNoFinalConfiguration();
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_Custom_RequestsThemeThenSizeThenBalance()
    {
        var sequence = new MockSequence();
        _input.InSequence(sequence).Setup(i => i.ReadMenuChoice(2, true)).Returns(2);
        _factory.InSequence(sequence).Setup(f => f.GetEligibleDungeonMythos(MinimumLevel)).Returns([MythosType.Olympian]);
        _factory.InSequence(sequence).Setup(f => f.GetEligibleDungeonFamilies(MinimumLevel)).Returns([]);
        _input.InSequence(sequence).Setup(i => i.Selector(It.IsAny<List<DungeonTheme>>(),
            It.IsAny<Func<DungeonTheme, string>>(), ThemePrompt, It.IsAny<Func<DungeonTheme, ConsoleColor>?>()))
            .Returns((List<DungeonTheme> themes, Func<DungeonTheme, string> _, string _,
                Func<DungeonTheme, ConsoleColor>? _) => themes.Single());
        _input.InSequence(sequence).Setup(i => i.GetEnumChoice<DungeonSize>(SizePrompt)).Returns(DungeonSize.Small);
        _input.InSequence(sequence).Setup(i => i.GetEnumChoice<DungeonBalance>(BalancePrompt)).Returns(DungeonBalance.Balanced);

        var result = _helper.EstablishDungeonConfiguration(NewPlayer());

        Assert.AreEqual(new DungeonConfiguration(MinimumLevel, MythosType.Olympian, null,
            DungeonSize.Small, DungeonBalance.Balanced), result);
        VerifyCustomSelection(MinimumLevel);
        VerifyNoFinalConfiguration();
    }

    #endregion

    #region Confirmation and display

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ConfirmDungeonConfiguration_DisplaysAllConfigurationValuesAndReturnsSelection(
        bool familyTheme, bool confirmed)
    {
        var configuration = new DungeonConfiguration(15,
            familyTheme ? null : MythosType.Sunborn,
            familyTheme ? CreatureFamily.Beast : null,
            DungeonSize.Large, DungeonBalance.Overrun);
        _input.Setup(i => i.ReadMenuChoice(1, true)).Returns(confirmed ? 1 : 0);

        Assert.AreEqual(confirmed, _helper.ConfirmDungeonConfiguration(configuration));

        VerifyFinalConfiguration(configuration);
        _input.Verify(i => i.ReadMenuChoice(1, true), Times.Once);
        _input.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(DungeonSize.Small)]
    [DataRow(DungeonSize.Medium)]
    [DataRow(DungeonSize.Large)]
    public void ConfirmDungeonConfiguration_DisplaysCombatRoomCount(DungeonSize size)
    {
        var configuration = new DungeonConfiguration(MinimumLevel, MythosType.Olympian, null,
            size, DungeonBalance.Balanced);
        _input.Setup(i => i.ReadMenuChoice(1, true)).Returns(1);

        Assert.IsTrue(_helper.ConfirmDungeonConfiguration(configuration));

        VerifyFinalConfiguration(configuration);
        _factory.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EstablishThenConfirmDungeonConfiguration_DoesNotConfirmUntilExplicitlyRequested(bool custom)
    {
        if (custom)
        {
            ArrangeMenu(2, MinimumLevel, [MythosType.Olympian], [CreatureFamily.Beast]);
            SelectTheme("Creature Family: Beast");
            ChooseSizeAndBalance(DungeonSize.Medium, DungeonBalance.Overrun);
        }
        else
            ArrangeMenu(1, MinimumLevel, [MythosType.Olympian], []);

        var configuration = _helper.EstablishDungeonConfiguration(NewPlayer());

        Assert.IsNotNull(configuration);
        VerifyNoFinalConfiguration();
        _input.Verify(i => i.ReadMenuChoice(1, true), Times.Never);

        _input.Setup(i => i.ReadMenuChoice(1, true)).Returns(0);

        Assert.IsFalse(_helper.ConfirmDungeonConfiguration(configuration));

        VerifyFinalConfiguration(configuration);
    }

    #endregion

    #region Exceptions and recovery

    [TestMethod]
    [DataRow(1, true)]
    [DataRow(1, false)]
    [DataRow(2, true)]
    [DataRow(2, false)]
    public void EstablishDungeonConfiguration_EligibilityQueryFails_PropagatesOriginalException(
        int choice, bool failMythosQuery)
    {
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(choice);
        var expected = new InvalidOperationException("Eligibility query failed.");

        if (failMythosQuery)
            _factory.Setup(f => f.GetEligibleDungeonMythos(MinimumLevel)).Throws(expected);
        else
        {
            _factory.Setup(f => f.GetEligibleDungeonMythos(MinimumLevel)).Returns([MythosType.Olympian]);
            _factory.Setup(f => f.GetEligibleDungeonFamilies(MinimumLevel)).Throws(expected);
        }

        Assert.AreSame(expected, Assert.ThrowsException<InvalidOperationException>(
            () => _helper.EstablishDungeonConfiguration(NewPlayer())));

        _factory.Verify(f => f.GetEligibleDungeonMythos(MinimumLevel), Times.Once);
        _factory.Verify(f => f.GetEligibleDungeonFamilies(MinimumLevel),
            failMythosQuery ? Times.Never() : Times.Once());
        _factory.VerifyNoOtherCalls();
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
        VerifyNoFinalConfiguration();
    }

    [TestMethod]
    public void EstablishDungeonConfiguration_CustomCancelledThenRetried_UsesCurrentEligibleThemes()
    {
        ArrangeMenu(2, MinimumLevel, [MythosType.Olympian], []);
        SelectTheme(null);

        Assert.IsNull(_helper.EstablishDungeonConfiguration(NewPlayer()));

        ArrangeMenu(2, MinimumLevel, [], [CreatureFamily.Beast]);
        SelectTheme("Creature Family: Beast");
        ChooseSizeAndBalance(DungeonSize.Medium, DungeonBalance.Overrun);

        var configuration = _helper.EstablishDungeonConfiguration(NewPlayer());

        Assert.AreEqual(new DungeonConfiguration(MinimumLevel, null, CreatureFamily.Beast,
            DungeonSize.Medium, DungeonBalance.Overrun), configuration);
        _factory.Verify(f => f.GetEligibleDungeonMythos(MinimumLevel), Times.Exactly(2));
        _factory.Verify(f => f.GetEligibleDungeonFamilies(MinimumLevel), Times.Exactly(2));
        _factory.VerifyNoOtherCalls();
        VerifyNoFinalConfiguration();
    }

    #endregion

    #region Theme display names

    [TestMethod]
    public void DungeonTheme_Mythos_DisplaysMythosName()
        => Assert.AreEqual("Mythos: Olympian", new DungeonTheme(MythosType.Olympian, null).DisplayName);

    [TestMethod]
    public void DungeonTheme_Family_DisplaysFamilyName()
        => Assert.AreEqual("Creature Family: Beast", new DungeonTheme(null, CreatureFamily.Beast).DisplayName);

    #endregion

    #region Helpers

    private static IPlayer NewPlayer(int level = MinimumLevel)
    {
        var player = new Mock<IPlayer>();
        player.SetupGet(p => p.Level).Returns(level);
        return player.Object;
    }

    private void ArrangeMenu(int choice, int level, List<MythosType> mythos, List<CreatureFamily> families)
    {
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(choice);
        _factory.Setup(f => f.GetEligibleDungeonMythos(level)).Returns(mythos);
        _factory.Setup(f => f.GetEligibleDungeonFamilies(level)).Returns(families);
    }

    private void SelectTheme(string? label, Action<string[]>? inspect = null)
    {
        _input.Setup(i => i.Selector(It.IsAny<List<DungeonTheme>>(), It.IsAny<Func<DungeonTheme, string>>(),
            ThemePrompt, It.IsAny<Func<DungeonTheme, ConsoleColor>?>()))
            .Returns((List<DungeonTheme> themes, Func<DungeonTheme, string> display, string _,
                Func<DungeonTheme, ConsoleColor>? _) =>
            {
                inspect?.Invoke(themes.Select(display).ToArray());
                return label == null ? null : themes.Single(t => display(t) == label);
            });
    }

    private void ChooseSizeAndBalance(DungeonSize size, DungeonBalance balance)
    {
        _input.Setup(i => i.GetEnumChoice<DungeonSize>(SizePrompt)).Returns(size);
        _input.Setup(i => i.GetEnumChoice<DungeonBalance>(BalancePrompt)).Returns(balance);
    }

    private void VerifyEligibility(int level)
    {
        _factory.Verify(f => f.GetEligibleDungeonMythos(level), Times.Once);
        _factory.Verify(f => f.GetEligibleDungeonFamilies(level), Times.Once);
        _factory.VerifyNoOtherCalls();
    }

    private void VerifyStandardOnly(int level)
    {
        VerifyEligibility(level);
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    private void VerifyThemeSelectionOnly()
    {
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.Verify(i => i.Selector(It.IsAny<List<DungeonTheme>>(), It.IsAny<Func<DungeonTheme, string>>(),
            ThemePrompt, It.IsAny<Func<DungeonTheme, ConsoleColor>?>()), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    private void VerifyCustomSelection(int level)
    {
        VerifyEligibility(level);
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.Verify(i => i.Selector(It.IsAny<List<DungeonTheme>>(), It.IsAny<Func<DungeonTheme, string>>(),
            ThemePrompt, It.IsAny<Func<DungeonTheme, ConsoleColor>?>()), Times.Once);
        _input.Verify(i => i.GetEnumChoice<DungeonSize>(SizePrompt), Times.Once);
        _input.Verify(i => i.GetEnumChoice<DungeonBalance>(BalancePrompt), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    private void VerifyConfigurationMenu()
    {
        _output.Verify(o => o.WriteLine("\n=== Dungeon Configuration ===", ConsoleColor.Cyan), Times.Once);
        _output.Verify(o => o.WriteLine("1. Use Standard Dungeon Configuration", ConsoleColor.Yellow), Times.Once);
        _output.Verify(o => o.WriteLine("2. Configure Custom Dungeon", ConsoleColor.Yellow), Times.Once);
        _output.Verify(o => o.WriteLine("0. Return to Main Menu", ConsoleColor.Yellow), Times.Once);
    }

    private void VerifyNoFinalConfiguration()
        => _output.Verify(o => o.WriteLine("\n=== Final Configuration ===", ConsoleColor.Cyan), Times.Never);

    private void VerifyFinalConfiguration(DungeonConfiguration configuration)
    {
        _output.Verify(o => o.WriteLine("\n=== Final Configuration ===", ConsoleColor.Cyan), Times.Once);
        _output.Verify(o => o.WriteLine($"Level: {configuration.Level}", ConsoleColor.White), Times.Once);
        _output.Verify(o => o.WriteLine($"Size: {configuration.Size}", ConsoleColor.White), Times.Once);
        _output.Verify(o => o.WriteLine($"Balance: {configuration.Balance}", ConsoleColor.White), Times.Once);
        _output.Verify(o => o.WriteLine($"Combat rooms: {(int)configuration.Size}", ConsoleColor.White), Times.Once);

        if (configuration.Mythos.HasValue)
            _output.Verify(o => o.WriteLine($"Mythos: {configuration.Mythos.Value}", ConsoleColor.White), Times.Once);
        else
            _output.Verify(o => o.WriteLine(It.Is<string>(m => m.StartsWith("Mythos: ")),
                It.IsAny<ConsoleColor>()), Times.Never);

        if (configuration.Family.HasValue)
            _output.Verify(o => o.WriteLine($"Creature Family: {configuration.Family.Value}", ConsoleColor.White), Times.Once);
        else
            _output.Verify(o => o.WriteLine(It.Is<string>(m => m.StartsWith("Creature Family: ")),
                It.IsAny<ConsoleColor>()), Times.Never);

        _output.Verify(o => o.WriteLine("\n1. Proceed into the dungeon", ConsoleColor.Yellow), Times.Once);
        _output.Verify(o => o.WriteLine("0. Return to Main Menu", ConsoleColor.Yellow), Times.AtLeastOnce());
    }

    #endregion
}