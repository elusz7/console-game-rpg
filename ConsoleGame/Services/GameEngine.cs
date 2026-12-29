using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Services.Interfaces;

namespace ConsoleGame.Services;

public class GameEngine(
    IInputManager inputManager,
    IOutputManager outputManager,
    IAdventureService adventureService,
    IDungeonService dungeonService)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IAdventureService _adventureService = adventureService ?? throw new ArgumentNullException(nameof(adventureService));
    private readonly IDungeonService _dungeonService = dungeonService ?? throw new ArgumentNullException(nameof(dungeonService));

    public void Run()
    {
        _outputManager.Clear();
        _outputManager.WriteLine("Welcome to the RPG Game!", ConsoleColor.Yellow);

        while (true)
        {
            DisplayMainMenu();

            switch (_inputManager.ReadMenuChoice(3, allowBack: true))
            {
                case 1:
                    StartCampaign();
                    break;

                case 2:
                    StartAdventure();
                    break;
                
                case 3:
                    StartDungeon();
                    break;

                case 0:
                    _outputManager.WriteLine("\nUntil next time, intrepid adventurer!", ConsoleColor.Cyan);
                    _outputManager.Display();
                    return;
            }
        }
    }

    private void DisplayMainMenu()
    {
        _outputManager.WriteLine("\n=== Main Menu ===", ConsoleColor.Cyan);

        _outputManager.WriteLine("1. Start Campaign", ConsoleColor.Yellow);
        _outputManager.WriteLine("   Create a new character and save your progression.");

        _outputManager.WriteLine("2. Start Adventure", ConsoleColor.Yellow);
        _outputManager.WriteLine("   Play with an existing character without permanently changing their saved progression.");
        
        _outputManager.WriteLine("3. Start Dungeon", ConsoleColor.Yellow);
        _outputManager.WriteLine("   Create a new character or play with an existing character and tackle a themed dungeon. Progression saves.");

        _outputManager.WriteLine("0. Exit Game", ConsoleColor.Yellow);
    }

    private void StartCampaign()
    {
        if (!_adventureService.SetUpCampaign())
            return;

        BeginGameplay("Press any key to begin the campaign!");
    }

    private void StartAdventure()
    {
        if (!_adventureService.SetUpAdventure())
            return;

        BeginGameplay("Press any key to begin your adventure!");
    }

    private void StartDungeon()
    {
        if (!_dungeonService.SetUpDungeon())
            return;
        
        BeginDungeon("Press any key to begin the dungeon!");
    }

    private void BeginGameplay(string message)
    {
        _outputManager.WriteLine($"\n{message}", ConsoleColor.Cyan);
        _outputManager.Display();

        _inputManager.ReadKey();

        _adventureService.Adventure();
    }

    private void BeginDungeon(string message)
    {
        _outputManager.WriteLine($"\n{message}", ConsoleColor.Cyan);
        _outputManager.Display();

        _inputManager.ReadKey();

        _dungeonService.EnterDungeon();
    }
}