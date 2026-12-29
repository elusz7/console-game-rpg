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
    private Mock<IDungeonService> _dungeonService = null!;
    private GameEngine _engine = null!;

    private const int Campaign = 1;
    private const int Adventure = 2;
    private const int Dungeon = 3;
    private const int Exit = 0;
    private const int MenuOptionCount = 3;

    private const string Welcome = "Welcome to the RPG Game!";
    private const string MenuHeading = "\n=== Main Menu ===";
    private const string CampaignOption = "1. Start Campaign";
    private const string AdventureOption = "2. Start Adventure";
    private const string DungeonOption = "3. Start Dungeon";
    private const string ExitOption = "0. Exit Game";

    private const string CampaignDescription = "   Create a new character and save your progression.";
    private const string AdventureDescription = "   Play with an existing character without permanently changing their saved progression.";
    private const string DungeonDescription = "   Create a new character or play with an existing character and tackle a themed dungeon. Progression saves.";

    private const string CampaignPrompt = "\nPress any key to begin the campaign!";
    private const string AdventurePrompt = "\nPress any key to begin your adventure!";
    private const string DungeonPrompt = "\nPress any key to begin the dungeon!";
    private const string Farewell = "\nUntil next time, intrepid adventurer!";

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _adventureService = new Mock<IAdventureService>(MockBehavior.Strict);
        _dungeonService = new Mock<IDungeonService>(MockBehavior.Strict);

        _engine = new GameEngine(_input.Object, _output.Object, _adventureService.Object, _dungeonService.Object);
    }

    #region Constructor Tests

    [DataTestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("adventureService")]
    [DataRow("dungeonService")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new GameEngine(
            parameter == "inputManager" ? null! : _input.Object,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "adventureService" ? null! : _adventureService.Object,
            parameter == "dungeonService" ? null! : _dungeonService.Object));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Main Menu and Exit Tests

    [TestMethod]
    public void Run_ExitSelected_ReturnsImmediatelyWithoutStartingGame()
    {
        SetupChoices(Exit);

        _engine.Run();

        VerifyNormalExit(menuCount: 1);
        VerifyInteractions(menuReads: 1, keyReads: 0, initialized: [], played: []);
        VerifyPrompts();
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void Run_DisplaysAllAvailableMenuOptionsAndDescriptions()
    {
        SetupChoices(Exit);

        _engine.Run();

        VerifyMessage(CampaignOption, ConsoleColor.Yellow);
        VerifyMessage(AdventureOption, ConsoleColor.Yellow);
        VerifyMessage(DungeonOption, ConsoleColor.Yellow);
        VerifyMessage(ExitOption, ConsoleColor.Yellow);
        VerifyMessage(CampaignDescription);
        VerifyMessage(AdventureDescription);
        VerifyMessage(DungeonDescription);

        VerifyInteractions(1, 0, [], []);
    }

    [TestMethod]
    public void Run_DisplaysMenuOptionsInExpectedOrder()
    {
        SetupChoices(Exit);

        _engine.Run();

        CollectionAssert.AreEqual(new[]
        {
            Welcome,
            MenuHeading,
            CampaignOption,
            CampaignDescription,
            AdventureOption,
            AdventureDescription,
            DungeonOption,
            DungeonDescription,
            ExitOption,
            Farewell
        }, WrittenMessages());

        VerifyInteractions(1, 0, [], []);
    }

    [TestMethod]
    public void Run_DoesNotDisplayAdministrationOrLegacyStartMenu()
    {
        SetupChoices(Exit);

        _engine.Run();

        var messages = WrittenMessages();

        Assert.IsFalse(messages.Any(message => message.Contains("Administration", StringComparison.OrdinalIgnoreCase)));
        Assert.IsFalse(messages.Any(message => message.Contains("Administrator", StringComparison.OrdinalIgnoreCase)));
        Assert.IsFalse(messages.Any(message => message.Contains("1. Start Game", StringComparison.OrdinalIgnoreCase)));

        VerifyInteractions(1, 0, [], []);
    }

    #endregion

    #region Successful Game Initialization Tests

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_ModeSelected_InitializesAndStartsCorrectGameplay(int choice)
    {
        SetupChoices(choice, Exit);
        SetupInitialization(choice, true);
        SetupGameplay(choice);

        _engine.Run();

        VerifyNormalExit(menuCount: 2, gameplayCount: 1);
        VerifyInteractions(2, 1, [choice], [choice]);
        VerifyPrompts(choice);
    }

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_SuccessfulInitialization_DisplaysStartPromptBeforeReadingKey(int choice)
    {
        SetupChoices(choice, Exit);
        SetupInitialization(choice, true);

        var operations = new List<string>();

        _output.Setup(o => o.WriteLine(GetPrompt(choice), ConsoleColor.Cyan))
            .Callback(() => operations.Add("Prompt"));

        _output.Setup(o => o.Display()).Callback(() => operations.Add("Display"));

        _input.Setup(i => i.ReadKey()).Returns(() =>
        {
            operations.Add("ReadKey");
            return default(ConsoleKeyInfo);
        });

        SetupGameplayCall(choice, () => operations.Add("Gameplay"));

        _engine.Run();

        CollectionAssert.AreEqual(new[] { "Prompt", "Display", "ReadKey", "Gameplay", "Display" }, operations.ToArray());

        VerifyNormalExit(2, 1);
        VerifyInteractions(2, 1, [choice], [choice]);
        VerifyPrompts(choice);
    }

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_SuccessfulInitialization_ExecutesOperationsInExpectedOrder(int choice)
    {
        var sequence = new MockSequence();

        _input.InSequence(sequence).Setup(i => i.ReadMenuChoice(MenuOptionCount, true)).Returns(choice);

        switch (choice)
        {
            case Campaign:
                _adventureService.InSequence(sequence).Setup(s => s.SetUpCampaign()).Returns(true);
                break;
            case Adventure:
                _adventureService.InSequence(sequence).Setup(s => s.SetUpAdventure()).Returns(true);
                break;
            case Dungeon:
                _dungeonService.InSequence(sequence).Setup(s => s.SetUpDungeon()).Returns(true);
                break;
        }

        _input.InSequence(sequence).Setup(i => i.ReadKey()).Returns(default(ConsoleKeyInfo));

        if (choice == Dungeon)
            _dungeonService.InSequence(sequence).Setup(s => s.EnterDungeon());
        else
            _adventureService.InSequence(sequence).Setup(s => s.Adventure());

        _input.InSequence(sequence).Setup(i => i.ReadMenuChoice(MenuOptionCount, true)).Returns(Exit);

        _engine.Run();

        VerifyNormalExit(2, 1);
        VerifyInteractions(2, 1, [choice], [choice]);
        VerifyPrompts(choice);
    }

    #endregion

    #region Cancelled and Unavailable Initialization Tests

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_InitializationCancelled_ReturnsToMainMenuWithoutGameplay(int choice)
    {
        SetupChoices(choice, Exit);
        SetupInitialization(choice, false);

        _engine.Run();

        VerifyNormalExit(menuCount: 2);
        VerifyInteractions(2, 0, [choice], []);
        VerifyPrompts();
    }

    [DataTestMethod]
    [DataRow(Campaign, "Character creation cancelled. Returning to the main menu.")]
    [DataRow(Adventure, "No saved characters are available. Start a Campaign to create your first character.")]
    [DataRow(Dungeon, "Dungeon configuration cancelled. Returning to the main menu.")]
    public void Run_InitializationCancelled_PreservesContextualFeedbackBeforeNextMenu(int choice, string feedback)
    {
        SetupChoices(choice, Exit);

        SetupInitialization(choice, () =>
        {
            _output.Object.WriteLine(feedback, ConsoleColor.Yellow);
            return false;
        });

        _engine.Run();

        AssertMessageBeforeNextMenu(feedback);
        VerifyMessage(feedback, ConsoleColor.Yellow);

        VerifyNormalExit(2);
        VerifyInteractions(2, 0, [choice], []);
        VerifyPrompts();
    }

    [TestMethod]
    public void Run_MultipleCancelledInitializations_ContinuesDisplayingMainMenu()
    {
        SetupChoices(Campaign, Adventure, Dungeon, Campaign, Adventure, Dungeon, Exit);

        SetupInitialization(Campaign, false);
        SetupInitialization(Adventure, false);
        SetupInitialization(Dungeon, false);

        _engine.Run();

        VerifyNormalExit(7);
        VerifyInteractions(7, 0, [Campaign, Adventure, Dungeon, Campaign, Adventure, Dungeon], []);
        VerifyPrompts();
    }

    #endregion

    #region Initialization Recovery Tests

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_InitializationCancelledThenRetried_StartsGameplayOnlyAfterSuccess(int choice)
    {
        SetupChoices(choice, choice, Exit);

        var attempts = 0;
        SetupInitialization(choice, () => ++attempts switch
        {
            1 => false,
            2 => true,
            _ => throw new InvalidOperationException("Unexpected additional initialization.")
        });

        SetupGameplay(choice);

        _engine.Run();

        Assert.AreEqual(2, attempts);

        VerifyNormalExit(3, 1);
        VerifyInteractions(3, 1, [choice, choice], [choice]);
        VerifyPrompts(choice);

        var messages = WrittenMessages();
        Assert.IsTrue(Array.IndexOf(messages, GetPrompt(choice)) > Array.IndexOf(messages, MenuHeading));
        Assert.IsTrue(Array.IndexOf(messages, GetPrompt(choice)) < Array.LastIndexOf(messages, MenuHeading));
        // The prompt must occur after the second menu heading, not during the cancelled attempt.
        var secondMenuIndex = Array.IndexOf(messages, MenuHeading, Array.IndexOf(messages, MenuHeading) + 1);
        Assert.IsTrue(Array.IndexOf(messages, GetPrompt(choice)) > secondMenuIndex);
    }

    [DataTestMethod]
    [DataRow(Campaign, Adventure)]
    [DataRow(Campaign, Dungeon)]
    [DataRow(Adventure, Campaign)]
    [DataRow(Adventure, Dungeon)]
    [DataRow(Dungeon, Campaign)]
    [DataRow(Dungeon, Adventure)]
    public void Run_ModeCancelledThenDifferentModeSelected_StartsOnlySuccessfulMode(int firstChoice, int secondChoice)
    {
        SetupChoices(firstChoice, secondChoice, Exit);
        SetupInitialization(firstChoice, false);
        SetupInitialization(secondChoice, true);
        SetupGameplay(secondChoice);

        _engine.Run();

        VerifyNormalExit(3, 1);
        VerifyInteractions(3, 1, [firstChoice, secondChoice], [secondChoice]);
        VerifyPrompts(secondChoice);
    }

    #endregion

    #region Multiple Session and Mode Switching Tests

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_SameModeSelectedTwice_InitializesEachSessionIndependently(int choice)
    {
        SetupChoices(choice, choice, Exit);

        var operations = new List<string>();
        SetupInitialization(choice, () => { operations.Add("Initialize"); return true; });

        _input.Setup(i => i.ReadKey()).Returns(() =>
        {
            operations.Add("ReadKey");
            return default(ConsoleKeyInfo);
        });

        SetupGameplayCall(choice, () => operations.Add("Gameplay"));

        _engine.Run();

        CollectionAssert.AreEqual(new[]
        {
            "Initialize", "ReadKey", "Gameplay",
            "Initialize", "ReadKey", "Gameplay"
        }, operations.ToArray());

        VerifyNormalExit(3, 2);
        VerifyInteractions(3, 2, [choice, choice], [choice, choice]);
        VerifyPrompts(choice, choice);
    }

    [DataTestMethod]
    [DataRow(Campaign, Adventure)]
    [DataRow(Campaign, Dungeon)]
    [DataRow(Adventure, Campaign)]
    [DataRow(Adventure, Dungeon)]
    [DataRow(Dungeon, Campaign)]
    [DataRow(Dungeon, Adventure)]
    public void Run_SwitchingGameModes_InitializesAndRunsCorrectSessionsInOrder(int firstChoice, int secondChoice)
    {
        SetupChoices(firstChoice, secondChoice, Exit);

        var operations = new List<string>();

        foreach (var choice in new[] { firstChoice, secondChoice })
        {
            SetupInitialization(choice, () =>
            {
                operations.Add($"Initialize:{choice}");
                return true;
            });
        }

        _input.Setup(i => i.ReadKey()).Returns(() =>
        {
            operations.Add("ReadKey");
            return default(ConsoleKeyInfo);
        });

        _adventureService.Setup(s => s.Adventure()).Callback(() => operations.Add("AdventureGameplay"));
        _dungeonService.Setup(s => s.EnterDungeon()).Callback(() => operations.Add("DungeonGameplay"));

        _engine.Run();

        CollectionAssert.AreEqual(new[]
        {
            $"Initialize:{firstChoice}", "ReadKey", GameplayName(firstChoice),
            $"Initialize:{secondChoice}", "ReadKey", GameplayName(secondChoice)
        }, operations.ToArray());

        VerifyNormalExit(3, 2);
        VerifyInteractions(3, 2, [firstChoice, secondChoice], [firstChoice, secondChoice]);
        VerifyPrompts(firstChoice, secondChoice);
    }

    [TestMethod]
    public void Run_AllThreeModesSelected_RunsEachSessionAndReturnsToMainMenu()
    {
        SetupChoices(Campaign, Adventure, Dungeon, Exit);
        SetupInitialization(Campaign, true);
        SetupInitialization(Adventure, true);
        SetupInitialization(Dungeon, true);
        SetupGameplay(Campaign, Adventure, Dungeon);

        _engine.Run();

        VerifyNormalExit(4, 3);
        VerifyInteractions(4, 3, [Campaign, Adventure, Dungeon], [Campaign, Adventure, Dungeon]);
        VerifyPrompts(Campaign, Adventure, Dungeon);
    }

    [DataTestMethod]
    [DataRow(Campaign, Campaign)]
    [DataRow(Campaign, Adventure)]
    [DataRow(Campaign, Dungeon)]
    [DataRow(Adventure, Campaign)]
    [DataRow(Adventure, Adventure)]
    [DataRow(Adventure, Dungeon)]
    [DataRow(Dungeon, Campaign)]
    [DataRow(Dungeon, Adventure)]
    [DataRow(Dungeon, Dungeon)]
    public void Run_SuccessfulSessionThenCancelledSession_DoesNotRestartPreviousGameplay(int firstChoice, int secondChoice)
    {
        SetupChoices(firstChoice, secondChoice, Exit);

        if (firstChoice == secondChoice)
        {
            var attempts = 0;
            SetupInitialization(firstChoice, () => ++attempts switch
            {
                1 => true,
                2 => false,
                _ => throw new InvalidOperationException("Unexpected additional initialization.")
            });
        }
        else
        {
            SetupInitialization(firstChoice, true);
            SetupInitialization(secondChoice, false);
        }

        SetupGameplay(firstChoice);

        _engine.Run();

        VerifyNormalExit(3, 1);
        VerifyInteractions(3, 1, [firstChoice, secondChoice], [firstChoice]);
        VerifyPrompts(firstChoice);
    }

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_GameplayReturns_PreservesGameplayOutputBeforeDisplayingMainMenu(int choice)
    {
        const string gameplayResult = "Session completed.";

        SetupChoices(choice, Exit);
        SetupInitialization(choice, true);
        _input.Setup(i => i.ReadKey()).Returns(default(ConsoleKeyInfo));
        SetupGameplayCall(choice, () => _output.Object.WriteLine(gameplayResult, ConsoleColor.Green));

        _engine.Run();

        AssertMessageBeforeNextMenu(gameplayResult);
        VerifyMessage(gameplayResult, ConsoleColor.Green);

        VerifyNormalExit(2, 1);
        VerifyInteractions(2, 1, [choice], [choice]);
        VerifyPrompts(choice);
    }

    [TestMethod]
    public void Run_CalledAgainAfterExit_PresentsNewMainMenu()
    {
        SetupChoices(Exit, Exit);

        _engine.Run();
        _engine.Run();

        VerifyNormalExit(menuCount: 2, runCount: 2);
        VerifyInteractions(2, 0, [], []);
        VerifyPrompts();
    }

    #endregion

    #region Exception Propagation Tests

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_UnexpectedInitializationFailure_PropagatesWithoutStartingGameplay(int choice)
    {
        SetupChoices(choice);
        var expected = new InvalidOperationException("Unexpected game initialization failure.");
        SetupInitialization(choice, () => throw expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _engine.Run());

        Assert.AreSame(expected, actual);

        VerifyAbortedRun(displayCount: 0);
        VerifyInteractions(1, 0, [choice], []);
        VerifyPrompts();
    }

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_UnexpectedGameplayFailure_PropagatesWithoutRestartingSession(int choice)
    {
        SetupChoices(choice);
        SetupInitialization(choice, true);
        _input.Setup(i => i.ReadKey()).Returns(default(ConsoleKeyInfo));

        var expected = new InvalidOperationException("Unexpected gameplay failure.");
        SetupGameplayCall(choice, () => throw expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _engine.Run());

        Assert.AreSame(expected, actual);

        VerifyAbortedRun(displayCount: 1);
        VerifyInteractions(1, 1, [choice], [choice]);
        VerifyPrompts(choice);
    }

    [TestMethod]
    public void Run_MainMenuInputFailure_PropagatesWithoutInitializingSession()
    {
        var expected = new InvalidOperationException("Unable to read main menu input.");
        _input.Setup(i => i.ReadMenuChoice(MenuOptionCount, true)).Throws(expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _engine.Run());

        Assert.AreSame(expected, actual);

        VerifyAbortedRun(displayCount: 0);
        VerifyInteractions(1, 0, [], []);
        VerifyPrompts();
    }

    [DataTestMethod]
    [DataRow(Campaign)]
    [DataRow(Adventure)]
    [DataRow(Dungeon)]
    public void Run_StartPromptInputFailure_PropagatesWithoutExecutingGameplay(int choice)
    {
        SetupChoices(choice);
        SetupInitialization(choice, true);

        var expected = new InvalidOperationException("Unable to read start confirmation key.");
        _input.Setup(i => i.ReadKey()).Throws(expected);

        var actual = Assert.ThrowsException<InvalidOperationException>(() => _engine.Run());

        Assert.AreSame(expected, actual);

        VerifyAbortedRun(displayCount: 1);
        VerifyInteractions(1, 1, [choice], []);
        VerifyPrompts(choice);
    }

    #endregion

    #region Helpers

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(MenuOptionCount, true));

        foreach (var choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new InvalidOperationException("Unexpected additional main menu input."));
    }

    private void SetupInitialization(int choice, bool success) => SetupInitialization(choice, () => success);

    private void SetupInitialization(int choice, Func<bool> initialize)
    {
        switch (choice)
        {
            case Campaign:
                _adventureService.Setup(s => s.SetUpCampaign()).Returns(initialize);
                break;
            case Adventure:
                _adventureService.Setup(s => s.SetUpAdventure()).Returns(initialize);
                break;
            case Dungeon:
                _dungeonService.Setup(s => s.SetUpDungeon()).Returns(initialize);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(choice));
        }
    }

    private void SetupGameplay(params int[] choices)
    {
        _input.Setup(i => i.ReadKey()).Returns(default(ConsoleKeyInfo));

        if (choices.Any(choice => choice is Campaign or Adventure))
            _adventureService.Setup(s => s.Adventure());

        if (choices.Contains(Dungeon))
            _dungeonService.Setup(s => s.EnterDungeon());
    }

    private void SetupGameplayCall(int choice, Action gameplay)
    {
        if (choice == Dungeon)
            _dungeonService.Setup(s => s.EnterDungeon()).Callback(gameplay);
        else if (choice is Campaign or Adventure)
            _adventureService.Setup(s => s.Adventure()).Callback(gameplay);
        else
            throw new ArgumentOutOfRangeException(nameof(choice));
    }

    private void VerifyInteractions(int menuReads, int keyReads, int[] initialized, int[] played)
    {
        _input.Verify(i => i.ReadMenuChoice(MenuOptionCount, true), Times.Exactly(menuReads));
        _input.Verify(i => i.ReadKey(), Times.Exactly(keyReads));

        _adventureService.Verify(s => s.SetUpCampaign(), Times.Exactly(initialized.Count(c => c == Campaign)));
        _adventureService.Verify(s => s.SetUpAdventure(), Times.Exactly(initialized.Count(c => c == Adventure)));
        _adventureService.Verify(s => s.Adventure(), Times.Exactly(played.Count(c => c is Campaign or Adventure)));

        _dungeonService.Verify(s => s.SetUpDungeon(), Times.Exactly(initialized.Count(c => c == Dungeon)));
        _dungeonService.Verify(s => s.EnterDungeon(), Times.Exactly(played.Count(c => c == Dungeon)));

        _input.VerifyNoOtherCalls();
        _adventureService.VerifyNoOtherCalls();
        _dungeonService.VerifyNoOtherCalls();
    }

    private void VerifyNormalExit(int menuCount, int gameplayCount = 0, int runCount = 1)
    {
        VerifyMessage(Welcome, ConsoleColor.Yellow, runCount);
        VerifyMessage(MenuHeading, ConsoleColor.Cyan, menuCount);
        VerifyMessage(Farewell, ConsoleColor.Cyan, runCount);

        _output.Verify(o => o.Clear(), Times.Exactly(runCount));
        _output.Verify(o => o.Display(), Times.Exactly(gameplayCount + runCount));
    }

    private void VerifyAbortedRun(int displayCount)
    {
        VerifyMessage(Welcome, ConsoleColor.Yellow);
        VerifyMessage(MenuHeading, ConsoleColor.Cyan);
        _output.Verify(o => o.WriteLine(Farewell, It.IsAny<ConsoleColor>()), Times.Never);
        _output.Verify(o => o.Clear(), Times.Once);
        _output.Verify(o => o.Display(), Times.Exactly(displayCount));
    }

    private void VerifyPrompts(params int[] played)
    {
        foreach (var choice in new[] { Campaign, Adventure, Dungeon })
        {
            var prompt = GetPrompt(choice);
            var count = played.Count(c => c == choice);

            if (count == 0)
                _output.Verify(o => o.WriteLine(prompt, It.IsAny<ConsoleColor>()), Times.Never);
            else
                VerifyMessage(prompt, ConsoleColor.Cyan, count);
        }

        var actualPrompts = WrittenMessages()
            .Where(message => message is CampaignPrompt or AdventurePrompt or DungeonPrompt)
            .ToArray();

        CollectionAssert.AreEqual(played.Select(GetPrompt).ToArray(), actualPrompts);
    }

    private static string GetPrompt(int choice) => choice switch
    {
        Campaign => CampaignPrompt,
        Adventure => AdventurePrompt,
        Dungeon => DungeonPrompt,
        _ => throw new ArgumentOutOfRangeException(nameof(choice))
    };

    private static string GameplayName(int choice) => choice == Dungeon ? "DungeonGameplay" : "AdventureGameplay";

    private void VerifyMessage(string message, ConsoleColor color = ConsoleColor.White, int count = 1)
    {
        _output.Verify(o => o.WriteLine(message, color), Times.Exactly(count));
    }

    private void AssertMessageBeforeNextMenu(string message)
    {
        var messages = WrittenMessages();
        var messageIndex = Array.IndexOf(messages, message);
        var secondMenuIndex = Array.LastIndexOf(messages, MenuHeading);

        Assert.IsTrue(messageIndex >= 0);
        Assert.IsTrue(secondMenuIndex > messageIndex);
    }

    private string[] WrittenMessages()
    {
        return
        [
            .. _output.Invocations
                .Where(invocation => invocation.Method.Name == nameof(IOutputManager.WriteLine) &&
                                     invocation.Arguments.Count == 2)
                .Select(invocation => (string)invocation.Arguments[0])
        ];
    }

    #endregion
}