using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Services;

[TestClass]
public class GameEngineTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IAdventureService> _adventureService = null!;
    private GameEngine _engine = null!;

    private const string Welcome = "Welcome to the RPG Game!";
    private const string MenuHeading = "\n=== Main Menu ===";
    private const string CampaignOption = "1. Start Campaign";
    private const string AdventureOption = "2. Start Adventure";
    private const string ExitOption = "0. Exit Game";

    private const string CampaignDescription = "   Create a new character and save your progression.";
    private const string AdventureDescription = "   Play with an existing character without permanently changing their saved progression.";

    private const string CampaignPrompt = "\nPress any key to begin the campaign!";
    private const string AdventurePrompt = "\nPress any key to begin your adventure!";
    private const string Farewell = "\nUntil next time, intrepid adventurer!";

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _adventureService = new Mock<IAdventureService>(MockBehavior.Strict);

        _engine = new GameEngine(_input.Object, _output.Object, _adventureService.Object);
    }

    #region Constructor Tests

    [DataTestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("adventureService")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        // Act
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new GameEngine(
            parameter == "inputManager" ? null! : _input.Object,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "adventureService" ? null! : _adventureService.Object));

        // Assert
        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Main Menu and Exit Tests

    [TestMethod]
    public void Run_ExitSelected_ReturnsImmediatelyWithoutStartingGame()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _engine.Run();

        // Assert
        VerifyChoices(1);
        VerifyWelcome();
        VerifyMenuHeading(1);
        VerifyFarewell();

        _output.Verify(o => o.Clear(), Times.Once);
        _output.Verify(o => o.Display(), Times.Once);

        VerifyNoSessionInitialization();
        VerifyNoGameplay();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_DisplaysAllAvailableMenuOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _engine.Run();

        // Assert
        VerifyMessage(CampaignOption, ConsoleColor.Yellow);
        VerifyMessage(AdventureOption, ConsoleColor.Yellow);
        VerifyMessage(ExitOption, ConsoleColor.Yellow);

        VerifyChoices(1);
        VerifyNoSessionInitialization();
        VerifyNoGameplay();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_DisplaysContextualGameModeDescriptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _engine.Run();

        // Assert
        VerifyMessage(CampaignDescription);
        VerifyMessage(AdventureDescription);

        VerifyChoices(1);
        VerifyNoSessionInitialization();
        VerifyNoGameplay();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_DisplaysMenuOptionsInExpectedOrder()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _engine.Run();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                Welcome,
                MenuHeading,
                CampaignOption,
                CampaignDescription,
                AdventureOption,
                AdventureDescription,
                ExitOption,
                Farewell
            },
            WrittenMessages());

        VerifyChoices(1);
        VerifyNoSessionInitialization();
        VerifyNoGameplay();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_DoesNotDisplayAdministrationOrLegacyStartMenu()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _engine.Run();

        // Assert
        var messages = WrittenMessages();

        Assert.IsFalse(messages.Any(message =>
            message.Contains("Administration", StringComparison.OrdinalIgnoreCase)));

        Assert.IsFalse(messages.Any(message =>
            message.Contains("Administrator", StringComparison.OrdinalIgnoreCase)));

        Assert.IsFalse(messages.Any(message =>
            message.Contains("1. Start Game", StringComparison.OrdinalIgnoreCase)));

        VerifyChoices(1);
        VerifyNoSessionInitialization();
        VerifyNoGameplay();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_ExitSelected_DoesNotRequestAdditionalInput()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _engine.Run();

        // Assert
        VerifyChoices(1);

        _input.Verify(i => i.ReadKey(), Times.Never);
        _input.Verify(i => i.ReadMenuKey(It.IsAny<int>()), Times.Never);
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

        VerifyNoSessionInitialization();
        VerifyNoGameplay();
        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Successful Game Initialization Tests

    [TestMethod]
    public void Run_CampaignSelected_InitializesCampaignAndStartsGameplay()
    {
        // Arrange
        SetupChoices(1, 0);

        _adventureService.Setup(s => s.SetUpCampaign()).Returns(true);
        SetupGameplay();

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Once);
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Never);
        _adventureService.Verify(s => s.Adventure(), Times.Once);

        VerifyMessage(CampaignPrompt, ConsoleColor.Cyan);
        VerifyMessageNotWritten(AdventurePrompt);

        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);
        VerifyWelcome();
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_AdventureSelected_InitializesAdventureAndStartsGameplay()
    {
        // Arrange
        SetupChoices(2, 0);

        _adventureService.Setup(s => s.SetUpAdventure()).Returns(true);
        SetupGameplay();

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Once);
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Never);
        _adventureService.Verify(s => s.Adventure(), Times.Once);

        VerifyMessage(AdventurePrompt, ConsoleColor.Cyan);
        VerifyMessageNotWritten(CampaignPrompt);

        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);
        VerifyWelcome();
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Run_SuccessfulInitialization_DisplaysStartPromptBeforeReadingKey(int choice)
    {
        // Arrange
        SetupChoices(choice, 0);
        SetupInitialization(choice, true);

        var expectedPrompt = choice == 1 ? CampaignPrompt : AdventurePrompt;
        var operations = new List<string>();

        _output.Setup(o => o.WriteLine(expectedPrompt, ConsoleColor.Cyan))
            .Callback(() => operations.Add("Prompt"));

        _output.Setup(o => o.Display())
            .Callback(() => operations.Add("Display"));

        _input.Setup(i => i.ReadKey()).Returns(() =>
        {
            operations.Add("ReadKey");
            return default(ConsoleKeyInfo);
        });

        _adventureService.Setup(s => s.Adventure())
            .Callback(() => operations.Add("Gameplay"));

        // Act
        _engine.Run();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                "Prompt",
                "Display",
                "ReadKey",
                "Gameplay",
                "Display"
            },
            operations.ToArray());

        VerifyInitialization(choice, Times.Once());

        _adventureService.Verify(s => s.Adventure(), Times.Once);
        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyChoices(2);
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Run_SuccessfulInitialization_ExecutesOperationsInExpectedOrder(int choice)
    {
        // Arrange
        var sequence = new MockSequence();

        _input.InSequence(sequence)
            .Setup(i => i.ReadMenuChoice(2, true))
            .Returns(choice);

        if (choice == 1)
        {
            _adventureService.InSequence(sequence)
                .Setup(s => s.SetUpCampaign())
                .Returns(true);
        }
        else
        {
            _adventureService.InSequence(sequence)
                .Setup(s => s.SetUpAdventure())
                .Returns(true);
        }

        _input.InSequence(sequence)
            .Setup(i => i.ReadKey())
            .Returns(default(ConsoleKeyInfo));

        _adventureService.InSequence(sequence)
            .Setup(s => s.Adventure());

        _input.InSequence(sequence)
            .Setup(i => i.ReadMenuChoice(2, true))
            .Returns(0);

        // Act
        _engine.Run();

        // Assert
        VerifyInitialization(choice, Times.Once());
        _adventureService.Verify(s => s.Adventure(), Times.Once);
        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Cancelled and Unavailable Initialization Tests

    [TestMethod]
    public void Run_CampaignInitializationCancelled_ReturnsToMainMenuWithoutGameplay()
    {
        // Arrange
        SetupChoices(1, 0);

        _adventureService.Setup(s => s.SetUpCampaign()).Returns(false);

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Once);
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Never);

        VerifyNoGameplay();
        VerifyNoStartPrompts();

        VerifyChoices(2);
        VerifyMenuHeading(2);
        VerifyWelcome();
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_AdventureInitializationCancelled_ReturnsToMainMenuWithoutGameplay()
    {
        // Arrange
        SetupChoices(2, 0);

        _adventureService.Setup(s => s.SetUpAdventure()).Returns(false);

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Once);
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Never);

        VerifyNoGameplay();
        VerifyNoStartPrompts();

        VerifyChoices(2);
        VerifyMenuHeading(2);
        VerifyWelcome();
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Run_InitializationReturnsFalse_DoesNotPauseForGameplay(int choice)
    {
        // Arrange
        SetupChoices(choice, 0);
        SetupInitialization(choice, false);

        // Act
        _engine.Run();

        // Assert
        VerifyInitialization(choice, Times.Once());
        VerifyNoGameplay();
        VerifyNoStartPrompts();

        _output.Verify(o => o.Display(), Times.Once,
            "Only the exit message should require an explicit display call from GameEngine.");

        VerifyChoices(2);
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_AdventureUnavailable_PreservesContextualFeedbackBeforeNextMenu()
    {
        // Arrange
        const string feedback =
            "No saved characters are available. Start a Campaign to create your first character.";

        SetupChoices(2, 0);

        _adventureService.Setup(s => s.SetUpAdventure()).Returns(() =>
        {
            _output.Object.WriteLine(feedback, ConsoleColor.Yellow);
            return false;
        });

        // Act
        _engine.Run();

        // Assert
        var messages = WrittenMessages();

        var feedbackIndex = Array.IndexOf(messages, feedback);
        var secondMenuIndex = Array.LastIndexOf(messages, MenuHeading);

        Assert.IsTrue(feedbackIndex >= 0);
        Assert.IsTrue(secondMenuIndex > feedbackIndex);

        // GameEngine must not erase initialization feedback.
        _output.Verify(o => o.Clear(), Times.Once);

        VerifyMessage(feedback, ConsoleColor.Yellow);

        VerifyInitialization(2, Times.Once());
        VerifyNoGameplay();
        VerifyNoStartPrompts();

        VerifyChoices(2);
        VerifyMenuHeading(2);
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_CampaignCancelled_PreservesContextualFeedbackBeforeNextMenu()
    {
        // Arrange
        const string feedback =
            "Character creation cancelled. Returning to the main menu.";

        SetupChoices(1, 0);

        _adventureService.Setup(s => s.SetUpCampaign()).Returns(() =>
        {
            _output.Object.WriteLine(feedback, ConsoleColor.Yellow);
            return false;
        });

        // Act
        _engine.Run();

        // Assert
        var messages = WrittenMessages();

        var feedbackIndex = Array.IndexOf(messages, feedback);
        var secondMenuIndex = Array.LastIndexOf(messages, MenuHeading);

        Assert.IsTrue(feedbackIndex >= 0);
        Assert.IsTrue(secondMenuIndex > feedbackIndex);

        _output.Verify(o => o.Clear(), Times.Once);

        VerifyMessage(feedback, ConsoleColor.Yellow);

        VerifyInitialization(1, Times.Once());
        VerifyNoGameplay();
        VerifyNoStartPrompts();

        VerifyChoices(2);
        VerifyMenuHeading(2);
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_MultipleCancelledInitializations_ContinuesDisplayingMainMenu()
    {
        // Arrange
        SetupChoices(1, 2, 1, 2, 0);

        _adventureService.Setup(s => s.SetUpCampaign()).Returns(false);
        _adventureService.Setup(s => s.SetUpAdventure()).Returns(false);

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Exactly(2));
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Exactly(2));

        VerifyNoGameplay();
        VerifyNoStartPrompts();

        VerifyChoices(5);
        VerifyMenuHeading(5);
        VerifyWelcome();
        VerifyFarewell();

        _output.Verify(o => o.Clear(), Times.Once);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Initialization Recovery Tests

    [TestMethod]
    public void Run_CampaignCancelledThenRetried_StartsGameplayAfterSuccessfulInitialization()
    {
        // Arrange
        SetupChoices(1, 1, 0);

        _adventureService.SetupSequence(s => s.SetUpCampaign())
            .Returns(false)
            .Returns(true)
            .Throws(new InvalidOperationException("Unexpected additional campaign initialization."));

        SetupGameplay();

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Exactly(2));
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Never);
        _adventureService.Verify(s => s.Adventure(), Times.Once);

        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyMessage(CampaignPrompt, ConsoleColor.Cyan);
        VerifyMessageNotWritten(AdventurePrompt);

        VerifyChoices(3);
        VerifyMenuHeading(3);
        VerifyWelcome();
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_AdventureCancelledThenRetried_StartsGameplayAfterSuccessfulInitialization()
    {
        // Arrange
        SetupChoices(2, 2, 0);

        _adventureService.SetupSequence(s => s.SetUpAdventure())
            .Returns(false)
            .Returns(true)
            .Throws(new InvalidOperationException("Unexpected additional adventure initialization."));

        SetupGameplay();

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Exactly(2));
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Never);
        _adventureService.Verify(s => s.Adventure(), Times.Once);

        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyMessage(AdventurePrompt, ConsoleColor.Cyan);
        VerifyMessageNotWritten(CampaignPrompt);

        VerifyChoices(3);
        VerifyMenuHeading(3);
        VerifyWelcome();
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_AdventureUnavailableThenCampaignSelected_StartsCampaignSuccessfully()
    {
        // Arrange
        SetupChoices(2, 1, 0);

        _adventureService.Setup(s => s.SetUpAdventure()).Returns(false);
        _adventureService.Setup(s => s.SetUpCampaign()).Returns(true);

        SetupGameplay();

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Once);
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Once);
        _adventureService.Verify(s => s.Adventure(), Times.Once);

        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyMessage(CampaignPrompt, ConsoleColor.Cyan);
        VerifyMessageNotWritten(AdventurePrompt);

        VerifyChoices(3);
        VerifyMenuHeading(3);
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_CampaignCancelledThenAdventureSelected_StartsAdventureSuccessfully()
    {
        // Arrange
        SetupChoices(1, 2, 0);

        _adventureService.Setup(s => s.SetUpCampaign()).Returns(false);
        _adventureService.Setup(s => s.SetUpAdventure()).Returns(true);

        SetupGameplay();

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Once);
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Once);
        _adventureService.Verify(s => s.Adventure(), Times.Once);

        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyMessage(AdventurePrompt, ConsoleColor.Cyan);
        VerifyMessageNotWritten(CampaignPrompt);

        VerifyChoices(3);
        VerifyMenuHeading(3);
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Multiple Session and Mode Switching Tests

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Run_SameModeSelectedTwice_InitializesEachSessionIndependently(int choice)
    {
        // Arrange
        SetupChoices(choice, choice, 0);
        SetupInitialization(choice, true);
        SetupGameplay();

        // Act
        _engine.Run();

        // Assert
        VerifyInitialization(choice, Times.Exactly(2));

        _adventureService.Verify(s => s.Adventure(), Times.Exactly(2));
        _input.Verify(i => i.ReadKey(), Times.Exactly(2));

        var expectedPrompt = choice == 1 ? CampaignPrompt : AdventurePrompt;

        VerifyMessage(expectedPrompt, ConsoleColor.Cyan, 2);

        VerifyChoices(3);
        VerifyMenuHeading(3);
        VerifyWelcome();
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [DataTestMethod]
    [DataRow(1, 2)]
    [DataRow(2, 1)]
    public void Run_SwitchingGameModes_InitializesAndRunsCorrectSessionsInOrder(
        int firstChoice, int secondChoice)
    {
        // Arrange
        SetupChoices(firstChoice, secondChoice, 0);

        var operations = new List<string>();

        _adventureService.Setup(s => s.SetUpCampaign()).Returns(() =>
        {
            operations.Add("Campaign");
            return true;
        });

        _adventureService.Setup(s => s.SetUpAdventure()).Returns(() =>
        {
            operations.Add("Adventure");
            return true;
        });

        _input.Setup(i => i.ReadKey()).Returns(() =>
        {
            operations.Add("ReadKey");
            return default(ConsoleKeyInfo);
        });

        _adventureService.Setup(s => s.Adventure())
            .Callback(() => operations.Add("Gameplay"));

        // Act
        _engine.Run();

        // Assert
        var firstMode = firstChoice == 1 ? "Campaign" : "Adventure";
        var secondMode = secondChoice == 1 ? "Campaign" : "Adventure";

        CollectionAssert.AreEqual(
            new[]
            {
                firstMode,
                "ReadKey",
                "Gameplay",
                secondMode,
                "ReadKey",
                "Gameplay"
            },
            operations.ToArray());

        _adventureService.Verify(s => s.SetUpCampaign(), Times.Once);
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Once);
        _adventureService.Verify(s => s.Adventure(), Times.Exactly(2));

        _input.Verify(i => i.ReadKey(), Times.Exactly(2));

        VerifyMessage(CampaignPrompt, ConsoleColor.Cyan);
        VerifyMessage(AdventurePrompt, ConsoleColor.Cyan);

        VerifyChoices(3);
        VerifyMenuHeading(3);
        VerifyWelcome();
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_SuccessfulCampaignThenCancelledAdventure_DoesNotRestartPreviousGameplay()
    {
        // Arrange
        SetupChoices(1, 2, 0);

        _adventureService.Setup(s => s.SetUpCampaign()).Returns(true);
        _adventureService.Setup(s => s.SetUpAdventure()).Returns(false);

        SetupGameplay();

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Once);
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Once);

        // Only the successfully initialized campaign may be executed.
        _adventureService.Verify(s => s.Adventure(), Times.Once);
        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyMessage(CampaignPrompt, ConsoleColor.Cyan);
        VerifyMessageNotWritten(AdventurePrompt);

        VerifyChoices(3);
        VerifyMenuHeading(3);
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_SuccessfulAdventureThenCancelledCampaign_DoesNotRestartPreviousGameplay()
    {
        // Arrange
        SetupChoices(2, 1, 0);

        _adventureService.Setup(s => s.SetUpAdventure()).Returns(true);
        _adventureService.Setup(s => s.SetUpCampaign()).Returns(false);

        SetupGameplay();

        // Act
        _engine.Run();

        // Assert
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Once);
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Once);

        _adventureService.Verify(s => s.Adventure(), Times.Once);
        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyMessage(AdventurePrompt, ConsoleColor.Cyan);
        VerifyMessageNotWritten(CampaignPrompt);

        VerifyChoices(3);
        VerifyMenuHeading(3);
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_GameplayReturns_PreservesGameplayOutputBeforeDisplayingMainMenu()
    {
        // Arrange
        const string gameplayResult = "Adventure completed.";

        SetupChoices(2, 0);
        _adventureService.Setup(s => s.SetUpAdventure()).Returns(true);
        _input.Setup(i => i.ReadKey()).Returns(default(ConsoleKeyInfo));

        _adventureService.Setup(s => s.Adventure()).Callback(() =>
        {
            _output.Object.WriteLine(gameplayResult, ConsoleColor.Green);
        });

        // Act
        _engine.Run();

        // Assert
        var messages = WrittenMessages();

        var gameplayResultIndex = Array.IndexOf(messages, gameplayResult);
        var secondMenuIndex = Array.LastIndexOf(messages, MenuHeading);

        Assert.IsTrue(gameplayResultIndex >= 0);
        Assert.IsTrue(secondMenuIndex > gameplayResultIndex);

        // Only the initial entry into GameEngine clears the console.
        _output.Verify(o => o.Clear(), Times.Once);

        VerifyInitialization(2, Times.Once());

        _adventureService.Verify(s => s.Adventure(), Times.Once);
        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);
        VerifyFarewell();
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_CalledAgainAfterExit_PresentsNewMainMenu()
    {
        // Arrange
        SetupChoices(0, 0);

        // Act
        _engine.Run();
        _engine.Run();

        // Assert
        VerifyChoices(2);
        VerifyWelcome(2);
        VerifyMenuHeading(2);
        VerifyFarewell(2);

        _output.Verify(o => o.Clear(), Times.Exactly(2));
        _output.Verify(o => o.Display(), Times.Exactly(2));

        VerifyNoSessionInitialization();
        VerifyNoGameplay();
        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Exception Propagation Tests

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Run_UnexpectedInitializationFailure_PropagatesWithoutStartingGameplay(int choice)
    {
        // Arrange
        SetupChoices(choice);

        var expected = new InvalidOperationException("Unexpected game initialization failure.");

        if (choice == 1)
            _adventureService.Setup(s => s.SetUpCampaign()).Throws(expected);
        else
            _adventureService.Setup(s => s.SetUpAdventure()).Throws(expected);

        // Act
        var actual = Assert.ThrowsException<InvalidOperationException>(() => _engine.Run());

        // Assert
        Assert.AreSame(expected, actual);

        VerifyInitialization(choice, Times.Once());
        VerifyNoGameplay();
        VerifyNoStartPrompts();
        VerifyMessageNotWritten(Farewell);

        VerifyChoices(1);
        VerifyMenuHeading(1);
        VerifyNoUnexpectedCalls();
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Run_UnexpectedGameplayFailure_PropagatesWithoutRestartingSession(int choice)
    {
        // Arrange
        SetupChoices(choice);
        SetupInitialization(choice, true);

        _input.Setup(i => i.ReadKey()).Returns(default(ConsoleKeyInfo));

        var expected = new InvalidOperationException("Unexpected gameplay failure.");

        _adventureService.Setup(s => s.Adventure()).Throws(expected);

        // Act
        var actual = Assert.ThrowsException<InvalidOperationException>(() => _engine.Run());

        // Assert
        Assert.AreSame(expected, actual);

        VerifyInitialization(choice, Times.Once());

        _adventureService.Verify(s => s.Adventure(), Times.Once);
        _input.Verify(i => i.ReadKey(), Times.Once);

        VerifyChoices(1);
        VerifyMenuHeading(1);

        VerifyMessageNotWritten(Farewell);
        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void Run_MainMenuInputFailure_PropagatesWithoutInitializingSession()
    {
        // Arrange
        var expected = new InvalidOperationException("Unable to read main menu input.");

        _input.Setup(i => i.ReadMenuChoice(2, true)).Throws(expected);

        // Act
        var actual = Assert.ThrowsException<InvalidOperationException>(() => _engine.Run());

        // Assert
        Assert.AreSame(expected, actual);

        VerifyChoices(1);
        VerifyWelcome();
        VerifyMenuHeading(1);

        VerifyNoSessionInitialization();
        VerifyNoGameplay();
        VerifyNoStartPrompts();
        VerifyMessageNotWritten(Farewell);
        VerifyNoUnexpectedCalls();
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Run_StartPromptInputFailure_PropagatesWithoutExecutingGameplay(int choice)
    {
        // Arrange
        SetupChoices(choice);
        SetupInitialization(choice, true);

        var expected = new InvalidOperationException("Unable to read start confirmation key.");

        _input.Setup(i => i.ReadKey()).Throws(expected);

        // Act
        var actual = Assert.ThrowsException<InvalidOperationException>(() => _engine.Run());

        // Assert
        Assert.AreSame(expected, actual);

        VerifyInitialization(choice, Times.Once());

        _input.Verify(i => i.ReadKey(), Times.Once);
        _adventureService.Verify(s => s.Adventure(), Times.Never);

        var expectedPrompt = choice == 1 ? CampaignPrompt : AdventurePrompt;

        VerifyMessage(expectedPrompt, ConsoleColor.Cyan);
        VerifyMessageNotWritten(Farewell);

        VerifyChoices(1);
        VerifyMenuHeading(1);
        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Helpers

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(2, true));

        foreach (var choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new InvalidOperationException("Unexpected additional main menu input."));
    }

    private void SetupInitialization(int choice, bool success)
    {
        switch (choice)
        {
            case 1:
                _adventureService.Setup(s => s.SetUpCampaign()).Returns(success);
                break;

            case 2:
                _adventureService.Setup(s => s.SetUpAdventure()).Returns(success);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(choice));
        }
    }

    private void SetupGameplay()
    {
        _input.Setup(i => i.ReadKey()).Returns(default(ConsoleKeyInfo));
        _adventureService.Setup(s => s.Adventure());
    }

    private void VerifyInitialization(int choice, Times times)
    {
        switch (choice)
        {
            case 1:
                _adventureService.Verify(s => s.SetUpCampaign(), times);
                _adventureService.Verify(s => s.SetUpAdventure(), Times.Never);
                break;

            case 2:
                _adventureService.Verify(s => s.SetUpAdventure(), times);
                _adventureService.Verify(s => s.SetUpCampaign(), Times.Never);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(choice));
        }
    }

    private void VerifyChoices(int count)
    {
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Exactly(count));
    }

    private void VerifyWelcome(int count = 1)
    {
        VerifyMessage(Welcome, ConsoleColor.Yellow, count);
    }

    private void VerifyMenuHeading(int count)
    {
        VerifyMessage(MenuHeading, ConsoleColor.Cyan, count);
    }

    private void VerifyFarewell(int count = 1)
    {
        VerifyMessage(Farewell, ConsoleColor.Cyan, count);
    }

    private void VerifyMessage(string message, ConsoleColor color = ConsoleColor.White, int count = 1)
    {
        _output.Verify(o => o.WriteLine(message, color), Times.Exactly(count));
    }

    private void VerifyMessageNotWritten(string message)
    {
        _output.Verify(o => o.WriteLine(message, It.IsAny<ConsoleColor>()), Times.Never);
    }

    private void VerifyNoStartPrompts()
    {
        VerifyMessageNotWritten(CampaignPrompt);
        VerifyMessageNotWritten(AdventurePrompt);
    }

    private void VerifyNoSessionInitialization()
    {
        _adventureService.Verify(s => s.SetUpCampaign(), Times.Never);
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Never);
    }

    private void VerifyNoGameplay()
    {
        _adventureService.Verify(s => s.Adventure(), Times.Never);
        _input.Verify(i => i.ReadKey(), Times.Never);
    }

    private string[] WrittenMessages()
    {
        return _output.Invocations
            .Where(invocation =>
                invocation.Method.Name == nameof(IOutputManager.WriteLine) &&
                invocation.Arguments.Count == 2)
            .Select(invocation => (string)invocation.Arguments[0])
            .ToArray();
    }

    private void VerifyNoUnexpectedCalls()
    {
        _input.VerifyNoOtherCalls();
        _adventureService.VerifyNoOtherCalls();
    }

    #endregion
}