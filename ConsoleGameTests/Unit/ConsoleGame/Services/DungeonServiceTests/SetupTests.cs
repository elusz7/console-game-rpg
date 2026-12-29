using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class SetupTests
{
    private const int MinimumLevel = 10;
    private const string ThemePrompt = "Select the dungeon theme";
    private const string SizePrompt = "What size dungeon would you like to challenge?";
    private const string BalancePrompt = "How would you like your dungeon balanced?";
    private const string EnteredMessage = "\nYou have successfully entered the dungeon!";
    private const string GenerationFailureMessage =
        "Unable to generate a dungeon using the selected configuration. Please try another theme.";

    private ScriptedInputManager _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _players = null!;
    private Mock<IArchetypeDao> _archetypes = null!;
    private Mock<IMonsterScalingProfileService> _scaling = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private PlayerHelper _playerHelper = null!;
    private DungeonService _service = null!;

    private readonly MonsterScalingProfile _profile = new(20M, 60);

    [TestInitialize]
    public void Initialize()
    {
        _input = new ScriptedInputManager();
        _output = new Mock<IOutputManager>();
        _players = new Mock<IPlayerDao>(MockBehavior.Strict);
        _archetypes = new Mock<IArchetypeDao>(MockBehavior.Strict);
        _scaling = new Mock<IMonsterScalingProfileService>(MockBehavior.Strict);
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);

        _playerHelper = new PlayerHelper(_input, _output.Object, _players.Object, _archetypes.Object,
            NullLogger<PlayerHelper>.Instance);

        _service = new DungeonService(_input, _output.Object, _playerHelper, _scaling.Object,
            _factory.Object, NullLogger<DungeonService>.Instance);
    }

    #region Constructor validation

    [DataTestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("playerHelper")]
    [DataRow("monsterScalingProfileService")]
    [DataRow("dungeonFactory")]
    [DataRow("logger")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new DungeonService(
            parameter == "inputManager" ? null! : _input,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "playerHelper" ? null! : _playerHelper,
            parameter == "monsterScalingProfileService" ? null! : _scaling.Object,
            parameter == "dungeonFactory" ? null! : _factory.Object,
            parameter == "logger" ? null! : NullLogger<DungeonService>.Instance));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Player initialization and early cancellation

    [TestMethod]
    public void SetUpDungeon_PlayerMenuCancelled_DoesNotRequestConfiguration()
    {
        _input.Menu(2, 0);

        Assert.IsFalse(_service.SetUpDungeon());

        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
        VerifyNoEligibilityOrGeneration();
        VerifyNoFinalConfiguration();
        _output.Verify(o => o.WriteLine("\n=== Dungeon Configuration ===", ConsoleColor.Cyan), Times.Never);
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_NoSavedCharacters_DoesNotRequestConfiguration()
    {
        _players.Setup(d => d.GetAllPlayers()).Returns([]);
        _input.Menu(2, 2);

        Assert.IsFalse(_service.SetUpDungeon());

        _players.Verify(d => d.GetAllPlayers(), Times.Once);
        _players.VerifyNoOtherCalls();
        VerifyNoEligibilityOrGeneration();
        VerifyNoFinalConfiguration();
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_ExistingCharacterSelectionCancelled_DoesNotGenerateDungeon()
    {
        var player = NewPlayer();
        _players.Setup(d => d.GetAllPlayers()).Returns([player]);

        _input.Menu(2, 2);
        _input.SelectPlayer(null);

        Assert.IsFalse(_service.SetUpDungeon());

        _players.Verify(d => d.GetAllPlayers(), Times.Once);
        _players.VerifyNoOtherCalls();
        VerifyNoEligibilityOrGeneration();
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_SelectedPlayerReloadsBelowMinimumLevel_RejectsEntry()
    {
        var listed = NewPlayer();
        var reloaded = NewPlayer(level: 4);

        _players.Setup(d => d.GetAllPlayers()).Returns([listed]);
        _players.Setup(d => d.GetPlayerByIdNoTracking(listed.Id)).Returns(reloaded);
        _input.Menu(2, 2);
        _input.SelectPlayer(0);

        Assert.IsFalse(_service.SetUpDungeon());

        VerifyNoEligibilityOrGeneration();
        VerifyNoFinalConfiguration();
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_NewCharacterNameCancelled_DoesNotGenerateDungeon()
    {
        _archetypes.Setup(d => d.GetAllArchetypes()).Returns([NewArchetype()]);
        _input.Menu(2, 1);
        _input.Name(null);

        Assert.IsFalse(_service.SetUpDungeon());

        _players.VerifyNoOtherCalls();
        VerifyNoEligibilityOrGeneration();
        VerifyNoFinalConfiguration();
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_NewCharacterStartsAtMinimumLevel_UsesLevelFiveForConfigurationAndScaling()
    {
        var definition = NewArchetype();
        _archetypes.Setup(d => d.GetAllArchetypes()).Returns([definition]);

        Player? created = null;
        _players.Setup(d => d.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                created = player;
                player.Id = 21;
                player.Inventory.Id = 34;
            });

        _input.Menu(2, 1);
        _input.Name("New Dungeon Hero");
        _input.SelectArchetype(0);
        _input.Menu(2, 1);
        _input.Menu(1, 1);

        SetupEligibility(MinimumLevel, [MythosType.Olympian], []);
        _scaling.Setup(s => s.CreateProfile(It.IsAny<Player>()))
            .Returns(() =>
            {
                Assert.IsNotNull(created);
                Assert.AreEqual(MinimumLevel, created.Level);
                return _profile;
            });

        SetupFactory(MinimumLevel, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);

        Assert.IsTrue(_service.SetUpDungeon());

        Assert.IsNotNull(created);
        Assert.AreEqual("New Dungeon Hero", created.Name);
        Assert.AreEqual(MinimumLevel, created.Level);
        _players.Verify(d => d.AddPlayer(created), Times.Once);
        _scaling.Verify(s => s.CreateProfile(created), Times.Once);
        VerifyEligibility(MinimumLevel);
        VerifyFactory(MinimumLevel, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_ConfigurationMenuCancelled_DoesNotQueryEligibleThemes()
    {
        QueueExistingPlayer(NewPlayer());
        _input.Menu(2, 0);

        Assert.IsFalse(_service.SetUpDungeon());

        VerifyNoEligibilityOrGeneration();
        VerifyNoFinalConfiguration();
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    #endregion

    #region Standard configuration

    [DataTestMethod]
    [DataRow(10)]
    [DataRow(17)]
    [DataRow(25)]
    public void SetUpDungeon_Standard_PrefersOlympianAndUsesPlayerLevel(int level)
    {
        var player = NewPlayer(level);

        QueueExistingPlayer(player);
        _input.Menu(2, 1);
        _input.Menu(1, 1);

        SetupEligibility(level, [MythosType.Sunborn, MythosType.Primordial, MythosType.Olympian], [CreatureFamily.Beast]);
        SetupGeneration(player, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        Assert.AreEqual(0, _input.ThemeSelections.Count);
        VerifyFinalConfiguration(level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_Standard_OlympianUnavailable_SelectsFirstOrderedMythos()
    {
        var player = NewPlayer();
        var mythos = new[] { MythosType.Sunborn, MythosType.Primordial };
        var expected = mythos.OrderBy(m => m).First();

        QueueExistingPlayer(player);
        _input.Menu(2, 1);
        _input.Menu(1, 1);

        SetupEligibility(player.Level, mythos.OrderByDescending(m => m).ToList(), [CreatureFamily.Beast]);
        SetupGeneration(player, DungeonSize.Small, DungeonBalance.Balanced, expected, null);

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, DungeonSize.Small, DungeonBalance.Balanced, expected, null);
        VerifyFinalConfiguration(player.Level, DungeonSize.Small, DungeonBalance.Balanced, expected, null);
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_Standard_NoEligibleMythos_FallsBackToFirstOrderedFamily()
    {
        var player = NewPlayer();
        var families = Enum.GetValues<CreatureFamily>().Distinct().OrderBy(f => f).Take(2).ToArray();
        var expected = families.First();

        QueueExistingPlayer(player);
        _input.Menu(2, 1);
        _input.Menu(1, 1);

        SetupEligibility(player.Level, [], families.Reverse().ToList());
        SetupGeneration(player, DungeonSize.Small, DungeonBalance.Balanced, null, expected);

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, DungeonSize.Small, DungeonBalance.Balanced, null, expected);
        VerifyFinalConfiguration(player.Level, DungeonSize.Small, DungeonBalance.Balanced, null, expected);
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void SetUpDungeon_NoEligibleThemes_DisplaysFeedbackAndDoesNotGenerate(int configurationChoice)
    {
        var player = NewPlayer(10);

        QueueExistingPlayer(player);
        _input.Menu(2, configurationChoice);
        SetupEligibility(player.Level, [], []);

        Assert.IsFalse(_service.SetUpDungeon());

        VerifyEligibility(player.Level);
        VerifyNoGeneration();
        _factory.VerifyNoOtherCalls();
        VerifyNoFinalConfiguration();
        _output.Verify(o => o.WriteLine("No dungeon themes are currently available at level 10.", ConsoleColor.Yellow), Times.Once);
        Assert.AreEqual(0, _input.ThemeSelections.Count);
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    #endregion

    #region Custom configuration

    [DataTestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun)]
    public void SetUpDungeon_Custom_MythosSelected_UsesRequestedSizeAndBalance(DungeonSize size, DungeonBalance balance)
    {
        var player = NewPlayer(12);

        QueueExistingPlayer(player);
        QueueCustomConfiguration("Mythos: Sunborn", size, balance, confirmed: true);

        SetupEligibility(player.Level, [MythosType.Olympian, MythosType.Sunborn], [CreatureFamily.Beast]);
        SetupGeneration(player, size, balance, MythosType.Sunborn, null);

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, size, balance, MythosType.Sunborn, null);
        VerifyFinalConfiguration(player.Level, size, balance, MythosType.Sunborn, null);
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_Custom_FamilySelected_DoesNotAlsoSelectMythos()
    {
        var player = NewPlayer(15);

        QueueExistingPlayer(player);
        QueueCustomConfiguration("Creature Family: Beast", DungeonSize.Large, DungeonBalance.Overrun, confirmed: true);

        SetupEligibility(player.Level, [MythosType.Olympian], [CreatureFamily.Beast]);
        SetupGeneration(player, DungeonSize.Large, DungeonBalance.Overrun, null, CreatureFamily.Beast);

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, DungeonSize.Large, DungeonBalance.Overrun, null, CreatureFamily.Beast);
        VerifyFinalConfiguration(player.Level, DungeonSize.Large, DungeonBalance.Overrun, null, CreatureFamily.Beast);
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_Custom_OnlyEligibleFamilyAvailable_CanSelectFamily()
    {
        var player = NewPlayer();

        QueueExistingPlayer(player);
        QueueCustomConfiguration("Creature Family: Beast", DungeonSize.Medium, DungeonBalance.Balanced, confirmed: true);

        SetupEligibility(player.Level, [], [CreatureFamily.Beast]);
        SetupGeneration(player, DungeonSize.Medium, DungeonBalance.Balanced, null, CreatureFamily.Beast);

        Assert.IsTrue(_service.SetUpDungeon());

        CollectionAssert.AreEqual(new[] { "Creature Family: Beast" }, _input.ThemeSelections.Single());
        VerifyGenerationAttempt(player, DungeonSize.Medium, DungeonBalance.Balanced, null, CreatureFamily.Beast);
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_Custom_OnlyEligibleMythosAvailable_CanSelectMythos()
    {
        var player = NewPlayer();

        QueueExistingPlayer(player);
        QueueCustomConfiguration("Mythos: Primordial", DungeonSize.Small, DungeonBalance.Balanced, confirmed: true);

        SetupEligibility(player.Level, [MythosType.Primordial], []);
        SetupGeneration(player, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Primordial, null);

        Assert.IsTrue(_service.SetUpDungeon());

        CollectionAssert.AreEqual(new[] { "Mythos: Primordial" }, _input.ThemeSelections.Single());
        VerifyGenerationAttempt(player, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Primordial, null);
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_Custom_EligibleThemesAreDistinctOrderedAndGroupedByThemeType()
    {
        var player = NewPlayer();
        var families = Enum.GetValues<CreatureFamily>().Distinct().OrderBy(f => f).Take(2).ToArray();
        var mythos = new[] { MythosType.Sunborn, MythosType.Olympian, MythosType.Sunborn, MythosType.Primordial };
        var familyOptions = families.Reverse().Append(families[0]).ToList();

        QueueExistingPlayer(player);
        _input.Menu(2, 2);
        _input.Theme(null);
        SetupEligibility(player.Level, mythos.ToList(), familyOptions);

        Assert.IsFalse(_service.SetUpDungeon());

        var expected = mythos.Distinct().OrderBy(m => m).Select(m => $"Mythos: {m}")
            .Concat(families.Select(f => $"Creature Family: {f}")).ToArray();

        CollectionAssert.AreEqual(expected, _input.ThemeSelections.Single());

        VerifyEligibility(player.Level);
        VerifyNoGeneration();
        _factory.VerifyNoOtherCalls();
        VerifyNoFinalConfiguration();
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_Custom_ThemeSelectionCancelled_DoesNotRequestSizeBalanceOrConfirmation()
    {
        var player = NewPlayer();

        QueueExistingPlayer(player);
        _input.Menu(2, 2);
        _input.Theme(null);
        SetupEligibility(player.Level, [MythosType.Olympian], [CreatureFamily.Beast]);

        Assert.IsFalse(_service.SetUpDungeon());

        // The input script contains no size, balance or confirmation steps.
        // Any attempted additional input causes the test to fail.
        VerifyEligibility(player.Level);
        VerifyNoGeneration();
        _factory.VerifyNoOtherCalls();
        VerifyNoFinalConfiguration();
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    #endregion

    #region Confirmation and generation

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_ConfirmationDeclined_DoesNotCreateScalingProfileOrDungeon(bool custom)
    {
        var player = NewPlayer(10);

        QueueExistingPlayer(player);
        SetupEligibility(player.Level, [MythosType.Olympian], [CreatureFamily.Beast]);

        if (custom)
            QueueCustomConfiguration("Creature Family: Beast", DungeonSize.Medium, DungeonBalance.Overrun, confirmed: false);
        else
        {
            _input.Menu(2, 1);
            _input.Menu(1, 0);
        }

        Assert.IsFalse(_service.SetUpDungeon());

        VerifyEligibility(player.Level);
        VerifyNoGeneration();
        _factory.VerifyNoOtherCalls();
        _output.Verify(o => o.WriteLine("\n=== Final Configuration ===", ConsoleColor.Cyan), Times.Once);

        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_ConfirmedConfiguration_CreatesProfileBeforeDungeon()
    {
        var player = NewPlayer(10);
        QueueStandard(player);

        var sequence = new MockSequence();

        _factory.InSequence(sequence).Setup(f => f.GetEligibleDungeonMythos(player.Level)).Returns([MythosType.Olympian]);
        _factory.InSequence(sequence).Setup(f => f.GetEligibleDungeonFamilies(player.Level)).Returns([]);
        _scaling.InSequence(sequence).Setup(s => s.CreateProfile(player)).Returns(_profile);
        _factory.InSequence(sequence)
            .Setup(f => f.CreateDungeon(player.Level, DungeonSize.Small, DungeonBalance.Balanced, _profile, MythosType.Olympian, null))
            .Returns(() => NewDungeon(player.Level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null));

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        VerifyNoExistingPlayerPersistence();
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_MonsterGenerationFails_DisplaysFeedbackAndReturnsFalse()
    {
        var player = NewPlayer();
        QueueStandard(player);

        SetupEligibility(player.Level, [MythosType.Olympian], []);
        _scaling.Setup(s => s.CreateProfile(player)).Returns(_profile);

        _factory.Setup(f => f.CreateDungeon(player.Level, DungeonSize.Small, DungeonBalance.Balanced, _profile, MythosType.Olympian, null))
            .Throws(new MonsterGenerationException("Missing eligible boss template."));

        Assert.IsFalse(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        _output.Verify(o => o.WriteLine(GenerationFailureMessage, ConsoleColor.Yellow), Times.Once);
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_UnexpectedGenerationFailure_PropagatesOriginalException()
    {
        var player = NewPlayer();
        QueueStandard(player);
        SetupEligibility(player.Level, [MythosType.Olympian], []);
        _scaling.Setup(s => s.CreateProfile(player)).Returns(_profile);

        var expected = new InvalidOperationException("Unexpected map generation failure.");
        _factory.Setup(f => f.CreateDungeon(player.Level, DungeonSize.Small, DungeonBalance.Balanced, _profile, MythosType.Olympian, null))
            .Throws(expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon());

        Assert.AreSame(expected, actual);
        VerifyGenerationAttempt(player, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        _output.Verify(o => o.WriteLine(GenerationFailureMessage, ConsoleColor.Yellow), Times.Never);
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_ScalingProfileCreationFails_PropagatesWithoutGeneratingDungeon()
    {
        var player = NewPlayer();
        QueueStandard(player);
        SetupEligibility(player.Level, [MythosType.Olympian], []);

        var expected = new InvalidOperationException("Unable to create scaling profile.");
        _scaling.Setup(s => s.CreateProfile(player)).Throws(expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon());

        Assert.AreSame(expected, actual);
        VerifyEligibility(player.Level);
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        _scaling.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SetUpDungeon_EligibilityQueryFails_PropagatesWithoutCreatingProfile(bool failMythosQuery)
    {
        var player = NewPlayer();
        QueueExistingPlayer(player);
        _input.Menu(2, 1);

        var expected = new InvalidOperationException("Eligibility query failed.");

        if (failMythosQuery)
            _factory.Setup(f => f.GetEligibleDungeonMythos(player.Level)).Throws(expected);
        else
        {
            _factory.Setup(f => f.GetEligibleDungeonMythos(player.Level)).Returns([MythosType.Olympian]);
            _factory.Setup(f => f.GetEligibleDungeonFamilies(player.Level)).Throws(expected);
        }

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon());

        Assert.AreSame(expected, actual);
        _factory.Verify(f => f.GetEligibleDungeonMythos(player.Level), Times.Once);
        _factory.Verify(f => f.GetEligibleDungeonFamilies(player.Level), failMythosQuery ? Times.Never() : Times.Once());
        VerifyNoGeneration();
        _factory.VerifyNoOtherCalls();
        AssertUnavailableSession();
        _input.AssertComplete();
    }

    #endregion

    #region Session isolation and recovery

    [TestMethod]
    public void EnterDungeon_BeforeSetup_ThrowsWithoutDisplayingEntryMessage()
    {
        AssertUnavailableSession();

        VerifyNoEligibilityOrGeneration();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_SuccessfulSetupThenPlayerInitializationCancelled_ClearsPreviousSession()
    {
        var player = NewPlayer();
        InitializeStandardSession(player);
        AssertAvailableSession();

        _output.Invocations.Clear();
        _input.Menu(2, 0);

        Assert.IsFalse(_service.SetUpDungeon());

        AssertUnavailableSession();
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        VerifyFactory(player.Level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_SuccessfulSetupThenConfirmationDeclined_ClearsPreviousSession()
    {
        var player = NewPlayer();
        InitializeStandardSession(player);
        AssertAvailableSession();

        _output.Invocations.Clear();
        QueueExistingPlayer(player);
        _input.Menu(2, 1);
        _input.Menu(1, 0);

        Assert.IsFalse(_service.SetUpDungeon());

        AssertUnavailableSession();
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        VerifyFactory(player.Level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        _input.AssertComplete();
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SetUpDungeon_SuccessfulSetupThenGenerationFails_ClearsPreviousSession(bool recoverable)
    {
        var player = NewPlayer();
        InitializeStandardSession(player);
        AssertAvailableSession();

        _output.Invocations.Clear();
        QueueStandard(player);

        Exception error = recoverable
            ? new MonsterGenerationException("Monster generation failed.")
            : new InvalidOperationException("Unexpected generation failure.");

        _factory.Setup(f => f.CreateDungeon(player.Level, DungeonSize.Small, DungeonBalance.Balanced, _profile, MythosType.Olympian, null))
            .Throws(error);

        if (recoverable)
            Assert.IsFalse(_service.SetUpDungeon());
        else
            Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon()));

        AssertUnavailableSession();
        _scaling.Verify(s => s.CreateProfile(player), Times.Exactly(2));
        VerifyFactory(player.Level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null, 2);
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_GenerationFailsThenRetried_CanCreateNewSession()
    {
        var player = NewPlayer();
        QueueStandard(player);
        SetupEligibility(player.Level, [MythosType.Olympian], []);
        _scaling.Setup(s => s.CreateProfile(player)).Returns(_profile);

        _factory.SetupSequence(f => f.CreateDungeon(player.Level, DungeonSize.Small, DungeonBalance.Balanced, _profile, MythosType.Olympian, null))
            .Throws(new MonsterGenerationException("Templates unavailable."))
            .Returns(NewDungeon(player.Level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null));

        Assert.IsFalse(_service.SetUpDungeon());
        AssertUnavailableSession();

        QueueStandard(player);

        Assert.IsTrue(_service.SetUpDungeon());

        _scaling.Verify(s => s.CreateProfile(player), Times.Exactly(2));
        VerifyFactory(player.Level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null, 2);
        AssertAvailableSession();
        _input.AssertComplete();
    }

    [TestMethod]
    public void SetUpDungeon_CompletedSetupThenDifferentPlayerAndTheme_UsesNewConfiguration()
    {
        var first = NewPlayer(10, 21);
        InitializeStandardSession(first);
        AssertAvailableSession();

        var second = NewPlayer(12, 22);
        QueueExistingPlayer(second);
        QueueCustomConfiguration("Creature Family: Beast", DungeonSize.Large, DungeonBalance.Overrun, confirmed: true);
        SetupEligibility(second.Level, [], [CreatureFamily.Beast]);
        SetupGeneration(second, DungeonSize.Large, DungeonBalance.Overrun, null, CreatureFamily.Beast);

        Assert.IsTrue(_service.SetUpDungeon());

        _scaling.Verify(s => s.CreateProfile(first), Times.Once);
        _scaling.Verify(s => s.CreateProfile(second), Times.Once);
        VerifyFactory(first.Level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        VerifyFactory(second.Level, DungeonSize.Large, DungeonBalance.Overrun, null, CreatureFamily.Beast);

        _output.Invocations.Clear();
        AssertAvailableSession();
        _input.AssertComplete();
    }

    #endregion

    #region Helpers

    private static Archetype NewArchetype()
    {
        var definition = CreateArchetype("Dungeon Warrior", ArchetypeType.Martial, 30);
        definition.Id = 7;
        definition.IsCore = true;
        return definition;
    }

    private static Player NewPlayer(int level = MinimumLevel, int id = 21)
    {
        var definition = NewArchetype();
        var player = new Player
        {
            Id = id,
            Name = $"Dungeon Hero {id}",
            ArchetypeId = definition.Id,
            Archetype = definition.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        while (player.Level < level)
            player.LevelUp();

        player.Inventory.Id = id + 100;
        return player;
    }

    private static Dungeon NewDungeon(int level, DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family)
    {
        // The factory is mocked: room layout, population and merchant stock are
        // covered by DungeonFactory tests, not duplicated here.
        var dungeon = new Dungeon(Mock.Of<IRandomProvider>());
        dungeon.SetParameters(level, size, balance, mythos, family);
        dungeon.Rooms = [CreateRoom("Entrance"), .. Enumerable.Range(1, (int)size).Select(i => CreateRoom($"Room {i}"))];
        dungeon.Monsters = [MonsterDefinitionRules.Create(ThreatLevel.Low), MonsterDefinitionRules.Create(ThreatLevel.Boss)];
        dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());
        return dungeon;
    }

    private void QueueExistingPlayer(Player player)
    {
        _players.Setup(d => d.GetAllPlayers()).Returns([player]);

        // Support the detached load used by the current PlayerHelper.
        _players.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns(player);

        _input.Menu(2, 2);
        _input.SelectPlayer(0);
    }

    private void QueueStandard(Player player)
    {
        QueueExistingPlayer(player);
        _input.Menu(2, 1);
        _input.Menu(1, 1);
    }

    private void QueueCustomConfiguration(string label, DungeonSize size, DungeonBalance balance, bool confirmed)
    {
        _input.Menu(2, 2);
        _input.Theme(label);
        _input.EnumChoice(SizePrompt, size);
        _input.EnumChoice(BalancePrompt, balance);
        _input.Menu(1, confirmed ? 1 : 0);
    }

    private void SetupEligibility(int level, List<MythosType> mythos, List<CreatureFamily> families)
    {
        _factory.Setup(f => f.GetEligibleDungeonMythos(level)).Returns(mythos);
        _factory.Setup(f => f.GetEligibleDungeonFamilies(level)).Returns(families);
    }

    private void SetupFactory(int level, DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family)
    {
        _factory.Setup(f => f.CreateDungeon(level, size, balance, _profile, mythos, family))
            .Returns(() => NewDungeon(level, size, balance, mythos, family));
    }

    private void SetupGeneration(Player player, DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family)
    {
        _scaling.Setup(s => s.CreateProfile(player)).Returns(_profile);
        SetupFactory(player.Level, size, balance, mythos, family);
    }

    private void InitializeStandardSession(Player player)
    {
        QueueStandard(player);
        SetupEligibility(player.Level, [MythosType.Olympian], []);
        SetupGeneration(player, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);

        Assert.IsTrue(_service.SetUpDungeon());
    }

    private void VerifyEligibility(int level)
    {
        _factory.Verify(f => f.GetEligibleDungeonMythos(level), Times.Once);
        _factory.Verify(f => f.GetEligibleDungeonFamilies(level), Times.Once);
    }

    private void VerifyFactory(int level, DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family, int count = 1)
    {
        _factory.Verify(f => f.CreateDungeon(level, size, balance, _profile, mythos, family), Times.Exactly(count));
    }

    private void VerifyGenerationAttempt(Player player, DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family)
    {
        VerifyEligibility(player.Level);
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        VerifyFactory(player.Level, size, balance, mythos, family);
        _scaling.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
    }

    private void VerifyNoGeneration()
    {
        _scaling.VerifyNoOtherCalls();
        _factory.Verify(f => f.CreateDungeon(It.IsAny<int>(), It.IsAny<DungeonSize>(), It.IsAny<DungeonBalance>(),
            It.IsAny<MonsterScalingProfile>(), It.IsAny<MythosType?>(), It.IsAny<CreatureFamily?>()), Times.Never);
    }

    private void VerifyNoEligibilityOrGeneration()
    {
        _scaling.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
    }

    private void VerifyNoExistingPlayerPersistence()
    {
        _players.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);
        _players.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
    }

    private void VerifyNoFinalConfiguration()
    {
        _output.Verify(o => o.WriteLine("\n=== Final Configuration ===", ConsoleColor.Cyan), Times.Never);
    }

    private void VerifyFinalConfiguration(int level, DungeonSize size, DungeonBalance balance, MythosType? mythos, CreatureFamily? family)
    {
        _output.Verify(o => o.WriteLine("\n=== Final Configuration ===", ConsoleColor.Cyan), Times.Once);
        _output.Verify(o => o.WriteLine($"Level: {level}", ConsoleColor.White), Times.Once);
        _output.Verify(o => o.WriteLine($"Size: {size}", ConsoleColor.White), Times.Once);
        _output.Verify(o => o.WriteLine($"Balance: {balance}", ConsoleColor.White), Times.Once);
        _output.Verify(o => o.WriteLine($"Combat rooms: {(int)size}", ConsoleColor.White), Times.Once);

        if (mythos.HasValue)
            _output.Verify(o => o.WriteLine($"Mythos: {mythos.Value}", ConsoleColor.White), Times.Once);
        else
            _output.Verify(o => o.WriteLine(It.Is<string>(m => m.StartsWith("Mythos: ")), It.IsAny<ConsoleColor>()), Times.Never);

        if (family.HasValue)
            _output.Verify(o => o.WriteLine($"Creature Family: {family.Value}", ConsoleColor.White), Times.Once);
        else
            _output.Verify(o => o.WriteLine(It.Is<string>(m => m.StartsWith("Creature Family: ")), It.IsAny<ConsoleColor>()), Times.Never);

        _output.Verify(o => o.WriteLine("\n1. Proceed into the dungeon", ConsoleColor.Yellow), Times.Once);
    }

    private void AssertAvailableSession()
    {
        // Verify public behavior rather than inspecting the private _session field.
        var displayCount = _output.Invocations.Count(i => i.Method.Name == nameof(IOutputManager.Display));
        _service.EnterDungeon();
        _output.Verify(o => o.WriteLine(EnteredMessage, ConsoleColor.Green), Times.Once);
        _output.Verify(o => o.Display(), Times.Exactly(displayCount + 1));
    }

    private void AssertUnavailableSession()
    {
        var displayCount = _output.Invocations.Count(i => i.Method.Name == nameof(IOutputManager.Display));
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon());
        Assert.AreEqual("A dungeon session must be initialized before entering the dungeon.", exception.Message);
        _output.Verify(o => o.WriteLine(EnteredMessage, It.IsAny<ConsoleColor>()), Times.Never);
        _output.Verify(o => o.Display(), Times.Exactly(displayCount));
    }

    #endregion

    #region Scripted input

    // Selector<T> operates on the real private DungeonTheme instances through
    // the display delegate. No reflection or production visibility change is needed.
    private sealed class ScriptedInputManager : IInputManager
    {
        private readonly Queue<(string Operation, object? Answer)> _steps = new();

        public List<string[]> ThemeSelections { get; } = [];

        public void Menu(int max, int choice) => _steps.Enqueue(($"Menu:{max}:True", choice));
        public void Name(string? name) => _steps.Enqueue(("Name", name));
        public void SelectPlayer(int? index) => _steps.Enqueue(("Player", index));
        public void SelectArchetype(int? index) => _steps.Enqueue(("Archetype", index));
        public void Theme(string? label) => _steps.Enqueue(("Theme", label));
        public void EnumChoice<T>(string prompt, T value) where T : Enum => _steps.Enqueue(($"Enum:{typeof(T).Name}:{prompt}", value));

        public void AssertComplete()
        {
            Assert.AreEqual(0, _steps.Count, "Some expected input steps were not consumed.");
        }

        private object? Take(string operation)
        {
            Assert.IsTrue(_steps.Count > 0, $"Unexpected input operation: {operation}");
            var step = _steps.Dequeue();
            Assert.AreEqual(step.Operation, operation, "Input operations occurred in an unexpected order.");
            return step.Answer;
        }

        public int ReadMenuChoice(int maxValue, bool allowBack = false) => (int)Take($"Menu:{maxValue}:{allowBack}")!;

        public string? ReadOptionalString(string prompt, string[]? validation = null) => (string?)Take("Name");

        public T GetEnumChoice<T>(string prompt) where T : Enum => (T)Take($"Enum:{typeof(T).Name}:{prompt}")!;

        public T? Selector<T>(List<T> items, Func<T, string> displayTextSelector, string prompt,
            Func<T, ConsoleColor>? colorSelector = null)
        {
            if (typeof(T) == typeof(Player) || typeof(T) == typeof(Archetype))
            {
                var index = (int?)Take(typeof(T).Name);
                return index.HasValue ? items[index.Value] : default;
            }

            Assert.AreEqual(ThemePrompt, prompt);

            var labels = items.Select(displayTextSelector).ToArray();
            ThemeSelections.Add(labels);

            var selectedLabel = (string?)Take("Theme");

            if (selectedLabel == null)
                return default;

            var selectedIndex = Array.IndexOf(labels, selectedLabel);
            Assert.IsTrue(selectedIndex >= 0, $"Requested theme '{selectedLabel}' was not offered.");
            return items[selectedIndex];
        }

        public ConsoleKeyInfo ReadKey() => throw Unexpected(nameof(ReadKey));
        public string ReadString(string prompt, string[]? validation = null) => throw Unexpected(nameof(ReadString));
        public int ReadBoundedInt(string prompt, int min, int max = int.MaxValue) => throw Unexpected(nameof(ReadBoundedInt));
        public decimal ReadBoundedDecimal(string prompt, decimal min, decimal max = decimal.MaxValue) => throw Unexpected(nameof(ReadBoundedDecimal));
        public int? ReadSelection(string prompt, int count) => throw Unexpected(nameof(ReadSelection));
        public T? GetOptionalEnumChoice<T>(string prompt) where T : struct, Enum => throw Unexpected(nameof(GetOptionalEnumChoice));
        public T? Viewer<T>(List<T> items, Func<T, string> displayTextSelector, string prompt,
            Func<T, ConsoleColor>? colorSelector = null) => throw Unexpected(nameof(Viewer));
        public Item? SelectItem(string prompt, List<Item> items, string? purpose = null) => throw Unexpected(nameof(SelectItem));
        public bool LoopAgain(string action) => throw Unexpected(nameof(LoopAgain));
        public bool ConfirmAction(string action) => throw Unexpected(nameof(ConfirmAction));
        public int DisplayEditMenu(List<string> properties) => throw Unexpected(nameof(DisplayEditMenu));

        private static AssertFailedException Unexpected(string operation) => new($"Unexpected input operation: {operation}");
    }

    #endregion
}