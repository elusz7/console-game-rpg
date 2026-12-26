using ConsoleGame.Helpers;
using ConsoleGame.Models;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Entities;
using static ConsoleGame.Helpers.AdventureEnums;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Items;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Services;

public class AdventureService(
    IOutputManager outputManager,
    IInputManager inputManager,
    PlayerHelper playerHelper,
    IMapManager mapManager,
    IRoomNavigationService roomNavigationService,
    CombatHelper combatHelper,
    MerchantHelper merchantHelper,
    EquipmentHelper equipmentHelper,
    IFloorFactory floorFactory,
    FloorProgressionService floorProgressionService,
    ILootService lootService,
    CampaignService campaignService,
    CraftMenu craftMenu,
    IMonsterScalingProfileService monsterScalingProfileService,
    ILogger<AdventureService> logger)
{
    private readonly ILogger<AdventureService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly PlayerHelper _playerHelper = playerHelper ?? throw new ArgumentNullException(nameof(playerHelper));
    private readonly IMapManager _mapManager = mapManager ?? throw new ArgumentNullException(nameof(mapManager));
    private readonly IRoomNavigationService _roomNavigationService = roomNavigationService ?? throw new ArgumentNullException(nameof(roomNavigationService));
    private readonly CombatHelper _combatHelper = combatHelper ?? throw new ArgumentNullException(nameof(combatHelper));
    private readonly EquipmentHelper _equipmentHelper = equipmentHelper ?? throw new ArgumentNullException(nameof(equipmentHelper));
    private readonly MerchantHelper _merchantHelper = merchantHelper ?? throw new ArgumentNullException(nameof(merchantHelper));
    private readonly CraftMenu _craftMenu = craftMenu ?? throw new ArgumentNullException(nameof(craftMenu));
    private readonly IMonsterScalingProfileService _monsterScalingProfileService =
        monsterScalingProfileService ?? throw new ArgumentNullException(nameof(monsterScalingProfileService));

    private readonly IFloorFactory _floorFactory = floorFactory ?? throw new ArgumentNullException(nameof(floorFactory));

    // Handles leveling up, collecting leftover loot, and creating the next floor.
    private readonly FloorProgressionService _floorProgressionService = floorProgressionService ?? throw new ArgumentNullException(nameof(floorProgressionService));

    // Handles monster treasure collection and cleanup.
    private readonly ILootService _lootService = lootService ?? throw new ArgumentNullException(nameof(lootService));

    // Handles persistence of player upon quit or death
    private readonly CampaignService _campaignService = campaignService ?? throw new ArgumentNullException(nameof(campaignService));

    // Holds the state for the current adventure or campaign.
    private GameSession? _session;

    // Provides access to the active session.
    // Throws a clear exception if gameplay is accessed before setup succeeds.
    private GameSession Session =>
        _session ?? throw new InvalidOperationException("No active game session.");

    private bool _hasRested;
    private bool _floorCompletionNotice;

    private bool SetUp(bool isCampaign)
    {
        _logger.LogDebug("Game session initialization requested. Campaign mode: {IsCampaign}", isCampaign);
        // Clear any previous session before starting a new one.
        _session = null;
        _hasRested = false;
        _floorCompletionNotice = false;

        _outputManager.Clear();

        // Display the appropriate welcome message.
        if (isCampaign)
            _outputManager.WriteLine("Welcome to the Campaign!", ConsoleColor.Magenta);
        else
            _outputManager.WriteLine("Welcome to the Adventure!", ConsoleColor.Yellow);

        _outputManager.Display();

        // Initialize the player before creating the game session.
        Player? player;

        try
        {
            player = _playerHelper.InitializePlayer(isCampaign);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Game session initialization failed during player initialization. Campaign mode: {IsCampaign}", isCampaign);
            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
            return false;
        }

        if (player == null)
        {
            _logger.LogDebug("Game session initialization stopped because no player was selected or available. Campaign mode: {IsCampaign}", isCampaign);
            _outputManager.WriteLine("No player selected.", ConsoleColor.Red);
            return false;
        }

        // Introduce the selected player.
        _outputManager.WriteLine(
            isCampaign
                ? $"\nYou are starting a campaign with {player.Name}!"
                : $"\nYou are adventuring with {player.Name}!", ConsoleColor.Green);

        _outputManager.Display();

        // Let the player choose a map for adventure mode.
        var map = 1;
        if (!isCampaign)
        {
            map = GetAdventureMapOption();
        }

        var profile = _monsterScalingProfileService.CreateProfile(player);

        // Create the first floor.
        var floor = _floorFactory.CreateFloor(player.Level, isCampaign, map == 2, profile);

        // Place the player at the entrance.
        player.CurrentRoom = floor.GetEntrance();

        // Create the session after the player and floor are ready.
        _session = new GameSession(player, floor, isCampaign);

        _logger.LogInformation("Game session initialized for player {PlayerName}. Player ID: {PlayerId}, Campaign mode: {IsCampaign}, Floor: {FloorLevel}, Player level: {PlayerLevel}, Random map: {RandomMap}",
            player.Name, player.Id, isCampaign, floor.Level, player.Level, map == 2);

        return true;
    }

    public bool SetUpAdventure() => SetUp(false);
    public bool SetUpCampaign() => SetUp(true);

    private int GetAdventureMapOption()
    {
        _outputManager.Write("\n1. Use Map As Configured\n2. Generate Random Map");
        return _inputManager.ReadMenuKey(2);
    }

    public void Adventure()
    {
        while (Session.Status == AdventureStatus.Running)
        {
            if (Session.Player.CurrentHealth <= 0)
            {
                HandlePlayerDeath();
                return;
            }
            
            _outputManager.Clear();
            _outputManager.WriteLine($"Now adventuring on Floor {Session.CurrentFloor.Level}.\n", ConsoleColor.Yellow);

            bool floorCompleted = false;

            while (!floorCompleted && Session.Status == AdventureStatus.Running)
            {
                Move();

                if (Session.Player.CurrentHealth <= 0)
                {
                    HandlePlayerDeath();
                    return;
                }

                CheckFloorCompletion();

                bool roomChanged = false;

                while (!roomChanged && !floorCompleted && Session.Status == AdventureStatus.Running)
                {
                    CheckFloorCompletion();

                    var options = GetMenuOptions();

                    _outputManager.WriteLine();
                    var index = 1;
                    foreach (var option in options)
                    {
                        _outputManager.WriteLine($"{index}. {option.Key}", ConsoleColor.Yellow);
                        index++;
                    }

                    var choice = options.ElementAt(_inputManager.ReadInt("\tSelect an option: ", options.Count) - 1);

                    switch (choice.Value)
                    {
                        case AdventureOptions.Attack:
                            _outputManager.Clear();

                            var monsters = Session.Player.CurrentRoom?.Monsters
                                .Where(monster => monster.CurrentHealth > 0)
                                .ToList() ?? [];

                            _combatHelper.CombatRunner(Session.Player, monsters);

                            // Remove only defeated monsters whose applicable
                            // rewards have all been processed.
                            _roomNavigationService.CleanUpDeadMonsters(Session);

                            if (Session.Player.CurrentHealth <= 0)
                                break;

                            _outputManager.Clear();
                            _outputManager.WriteLine();

                            _mapManager.DisplayMap();

                            var livingMonstersRemain = Session.Player.CurrentRoom?.Monsters.Any(monster => monster.CurrentHealth > 0) ?? false;

                            if (!livingMonstersRemain)
                            {
                                _outputManager.WriteLine("\nYou have defeated all the monsters in the room!", ConsoleColor.Green);
                                _outputManager.WriteLine("You are now free to continue exploring.", ConsoleColor.Cyan);

                                CheckFloorCompletion();
                            }

                            break;
                        case AdventureOptions.Examine:
                            Examine();
                            break;
                        case AdventureOptions.Rest:
                            _outputManager.Clear();
                            _outputManager.WriteLine();
                            _mapManager.DisplayMap();
                            Rest();
                            _hasRested = true;
                            break;
                        case AdventureOptions.Merchant:
                            _merchantHelper.Meeting(Session.CurrentFloor, Session.Player);
                            _outputManager.Clear();
                            _outputManager.WriteLine();
                            _mapManager.DisplayMap();
                            break;
                        case AdventureOptions.Move:
                            var direction = choice.Key.Split(' ').Last();
                            // Delegate room movement and state updates to RoomNavigationService.
                            _roomNavigationService.ChangeCurrentRoom(Session, direction);
                            roomChanged = true;
                            _hasRested = false;
                            _outputManager.Clear();
                            _outputManager.WriteLine();
                            break;
                        case AdventureOptions.Equipment:
                            try
                            {
                                _equipmentHelper.ManageEquipment(Session.Player);
                            }
                            catch (PlayerDeathException)
                            {
                                // The normal post-switch health check handles player death.
                            }
                            _outputManager.Clear();
                            _outputManager.WriteLine();
                            _mapManager.DisplayMap();
                            break;
                        case AdventureOptions.Craft:
                            _outputManager.Clear();
                            _craftMenu.CraftingTable(Session.Player);
                            _outputManager.Clear();
                            _outputManager.WriteLine();
                            _mapManager.DisplayMap();
                            break;
                        case AdventureOptions.ChangeFloors:
                            if (TryAdvanceFloor())
                            {
                                if (Session.Status == AdventureStatus.Completed)
                                {
                                    HandleCampaignCompletion();
                                    return;
                                }

                                floorCompleted = true;
                            }

                            break;
                        case AdventureOptions.Quit:
                            var prompt = Session.IsCampaign ? "Quit Campaign" : "Quit Adventure";
                            bool quit = _inputManager.ConfirmAction(prompt);
                            if (quit)
                            {
                                // Record that the player chose to end the session.
                                Session.End(AdventureStatus.Quit);
                                LogSessionEnd();

                                _outputManager.WriteLine("\nThanks for playing!\n", ConsoleColor.Yellow);
                                _campaignService.SaveIfCampaign(Session);
                                return;
                            }

                            _outputManager.Clear();
                            _outputManager.WriteLine();
                            _mapManager.DisplayMap();
                            break;
                    }

                    if (Session.Player.CurrentHealth <= 0)
                    {
                        HandlePlayerDeath();
                        return;
                    }
                }
            }
        }
    }

    // Checks whether the current floor has been cleared and handles the console feedback.
    private void CheckFloorCompletion()
    {
        if (!Session.IsFloorCleared ||
            _floorCompletionNotice)
        {
            return;
        }

        _outputManager.WriteLine(
            "You have cleared the floor of monsters. Congratulations!",
            ConsoleColor.Green);

        _outputManager.WriteLine(
            Session is { IsCampaign: true, CurrentFloor.Level: >= 20 }
                ? "Please return to the entrance when you're ready to complete the campaign!"
                : "Please return to the entrance when you're ready to move to the next level!",
            ConsoleColor.Cyan);

        _outputManager.Display();

        _floorCompletionNotice = true;
    }

    private void Move()
    {
        var room = Session.Player.CurrentRoom ?? throw new InvalidOperationException("Current room is null.");

        _mapManager.UpdateCurrentRoom(room);
        _mapManager.DisplayMap();

        _outputManager.WriteLine($"You now are in {room.Name}.", ConsoleColor.Cyan);
        _outputManager.WriteLine($"\t{room.Description}", ConsoleColor.DarkCyan);

        if (ReferenceEquals(room, Session.CurrentFloor.GetEntrance()))
        {
            _outputManager.WriteLine("\tThere is a water fountain with a patch of moss next to it on your right.", ConsoleColor.Cyan);
            _outputManager.WriteLine($"\t{Session.CurrentFloor.GetMerchantName()} is sitting across the fountain, examining something shiny.", ConsoleColor.Cyan);
            if (!Session.CurrentFloor.HasMetMerchant)
            {
                _merchantHelper.Meeting(Session.CurrentFloor, Session.Player);
            }
        }

        var livingMonsters = room.Monsters
            .Where(m => m.CurrentHealth > 0)
            .ToList();

        if (livingMonsters.Count != 0)
        {
            var monsterNames = string.Join(", ", livingMonsters.Select(m => m.Name));

            _outputManager.WriteLine(
                $"\n{monsterNames} roar at you menacingly.\nPrepare to fight. Or die.",
                ConsoleColor.Red);
        }
    }

    private void Examine()
    {
        var monsters = Session.Player.CurrentRoom?.Monsters.Where(m => m.CurrentHealth <= 0).ToList() ?? [];

        if (monsters.Count == 0)
        {
            _outputManager.WriteLine("\nThere are no monsters to examine.", ConsoleColor.Yellow);
            return;
        }

        _outputManager.WriteLine();
        var selection = _inputManager.Selector(monsters, m => m.Name, "Select a monster to examine");

        if (selection == null)
        {
            _outputManager.WriteLine("\nNo monster selected.", ConsoleColor.Red);
            return;
        }

        try
        {
            _lootService.LootMonster(Session, selection, collectTreasure: true);
        }
        catch (TreasureException ex)
        {
            _logger.LogWarning(ex, "Treasure collection failed for player {PlayerName}. Player ID: {PlayerId}, Floor: {FloorLevel}, Room: {RoomName}, Monster: {MonsterName}",
                Session.Player.Name, Session.Player.Id, Session.CurrentFloor.Level, Session.Player.CurrentRoom?.Name, selection.Name);
            _outputManager.WriteLine($"\n{ex.Message}", ConsoleColor.Red);
        }
        finally
        {
            DisplayPlayerActionItems();

            _outputManager.Display();
        }
    }

    private void Rest()
    {
        _outputManager.WriteLine(
            "\nYou lay down on the soft moss next to the gently bubbling fountain and fall asleep.", ConsoleColor.Gray);

        Session.Player.CurrentHealth = Session.Player.MaxHealth;
        _campaignService.Checkpoint(Session);

        _outputManager.WriteLine("You wake up feeling refreshed and ready to take on the world!", ConsoleColor.Green);
    }

    private Dictionary<string, AdventureOptions> GetMenuOptions()
    {
        var options = new Dictionary<string, AdventureOptions>();

        var currentRoom = Session.Player.CurrentRoom ?? throw new InvalidOperationException("Current room is null.");
        var monsters = currentRoom.Monsters;
        var aliveMonsters = monsters.Where(m => m.CurrentHealth > 0).ToList();

        if (aliveMonsters.Count > 0)
        {
            AddMenuOption(options, "Fight Monsters", AdventureOptions.Attack);
        }
        else if (monsters.Count > 0)
        {
            AddMenuOption(options, "Examine Monsters", AdventureOptions.Examine);
        }

        if (!options.ContainsValue(AdventureOptions.Attack))
        {
            if (ReferenceEquals(currentRoom, Session.CurrentFloor.GetEntrance()))
            {
                if (!_hasRested)
                    AddMenuOption(options, "Rest", AdventureOptions.Rest);
                AddMenuOption(options, "Speak To Merchant", AdventureOptions.Merchant);
                AddMenuOption(options, "Manage Equipment", AdventureOptions.Equipment);
                AddMenuOption(options, "Craft Runes", AdventureOptions.Craft);
                if (Session.IsFloorCleared)
                {
                    var label = Session is { IsCampaign: true, CurrentFloor.Level: >= 20 }
                        ? "Complete Campaign"
                        : "Progress To Next Floor";

                    AddMenuOption(options, label, AdventureOptions.ChangeFloors);
                }
                    
            }

            var directions = currentRoom.GetConnections();
            foreach (var direction in directions)
            {
                AddMenuOption(options, $"Go {direction.Key}", AdventureOptions.Move);
            }
        }

        AddMenuOption(options, Session.IsCampaign ? "Quit Campaigning" : "Quit Adventuring", AdventureOptions.Quit);

        return options;
    }

    private static void AddMenuOption(Dictionary<string, AdventureOptions> options, string label,
        AdventureOptions option)
    {
        options.TryAdd(label, option);
    }

    // Handles the console interaction for advancing to the next floor.
    // The actual gameplay state changes are delegated to FloorProgressionService.
    private bool TryAdvanceFloor()
    {
        if (Session.Status != AdventureStatus.Running ||
            Session.Player.CurrentHealth <= 0 ||
            !Session.IsFloorCleared ||
            !ReferenceEquals(
                Session.Player.CurrentRoom,
                Session.CurrentFloor.GetEntrance()))
        {
            _outputManager.WriteLine(
                "You cannot advance at this time.",
                ConsoleColor.Red);

            _outputManager.Display();

            return false;
        }

        var completingCampaign =
            Session is { IsCampaign: true, CurrentFloor.Level: >= 20 };

        var uncollectedTreasures =
            Session.CurrentFloor.Monsters.Count(monster =>
                monster is { CurrentHealth: <= 0, TreasureLooted: false, Treasure: not null });

        if (uncollectedTreasures > 0)
        {
            var action = completingCampaign
                ? "complete the campaign"
                : "advance to the next floor";

            _outputManager.WriteLine(
                $"\nUncollected treasures: {uncollectedTreasures}",
                ConsoleColor.Yellow);

            _outputManager.WriteLine(
                "Outstanding boss gold and crafting ingredients " +
                "will be collected automatically.",
                ConsoleColor.Cyan);

            _outputManager.WriteLine(
                "Any remaining physical treasure will be left behind.",
                ConsoleColor.Yellow);

            _outputManager.Display();

            if (!_inputManager.ConfirmAction(
                    $"Leave the remaining treasure behind and {action}?"))
            {
                _outputManager.WriteLine(
                    "You may continue exploring the current floor.",
                    ConsoleColor.Cyan);

                _outputManager.Display();

                return false;
            }
        }

        // Adventure mode allows the player to choose
        // the map configuration for the next floor.
        var generateRandomMap = false;

        if (!Session.IsCampaign)
        {
            generateRandomMap =
                GetAdventureMapOption() == 2;
        }

        _outputManager.WriteLine(
            completingCampaign
                ? "Completing campaign..."
                : "Setting up next floor...",
            ConsoleColor.DarkGray);

        _outputManager.Display();

        try
        {
            _floorProgressionService.AdvanceToNextFloor(Session, generateRandomMap);
        }
        catch (Exception ex) when (ex is InvalidOperationException or OverflowException or TreasureException)
        {
            _logger.LogWarning(ex, "Floor advancement failed for player {PlayerName}. Player ID: {PlayerId}, Current floor: {FloorLevel}, Campaign mode: {IsCampaign}, Completing campaign: {CompletingCampaign}, Random map: {RandomMap}",
                Session.Player.Name, Session.Player.Id, Session.CurrentFloor.Level, Session.IsCampaign, completingCampaign, generateRandomMap);
            DisplayAdvancementFailure(ex);
            return false;
        }

        DisplayPlayerActionItems();

        if (Session.Status == AdventureStatus.Completed)
            return true;

        // Reset floor-specific state only after successful progression.
        _hasRested = false;
        _floorCompletionNotice = false;

        _outputManager.WriteLine($"You have advanced to Floor {Session.CurrentFloor.Level}!", ConsoleColor.Green);
        _outputManager.WriteLine("Press any key to continue...", ConsoleColor.DarkCyan);

        _outputManager.Display();
        _inputManager.ReadKey();

        return true;
    }

    private void HandleCampaignCompletion()
    {
        LogSessionEnd();

        _outputManager.WriteLine(
            "\nCongratulations!",
            ConsoleColor.Green);

        _outputManager.WriteLine(
            $"{Session.Player.Name} has successfully completed the campaign!",
            ConsoleColor.Magenta);

        _outputManager.WriteLine(
            $"Final Level: {Session.Player.Level}",
            ConsoleColor.Cyan);

        _outputManager.WriteLine(
            $"Final Gold: {Session.Player.AvailableGold():0.00}",
            ConsoleColor.Yellow);

        _campaignService.SaveIfCampaign(Session);

        _outputManager.WriteLine(
            "\nThanks for playing!",
            ConsoleColor.Yellow);

        _outputManager.WriteLine(
            "Press any key to continue...",
            ConsoleColor.Gray);

        _outputManager.Display();

        _inputManager.ReadKey();
        _outputManager.Clear();
    }
    
    private void DisplayAdvancementFailure(Exception exception)
    {
        DisplayPlayerActionItems();

        _outputManager.WriteLine(
            $"\nUnable to advance: {exception.Message}",
            ConsoleColor.Red);

        _outputManager.WriteLine(
            "Successfully collected rewards have been retained.",
            ConsoleColor.Yellow);

        _outputManager.WriteLine(
            "You may continue exploring or attempt advancement again.",
            ConsoleColor.Cyan);

        _outputManager.Display();
    }
    
    private void DisplayPlayerActionItems()
    {
        if (Session.Player.ActionItems.Count == 0)
            return;

        _outputManager.WriteLine();

        foreach (var kvp in Session.Player.ActionItems)
        {
            _outputManager.WriteLine(
                kvp.Value,
                ConsoleColor.Magenta);
        }

        Session.Player.ClearActionItems();
    }
    
    private void LogSessionEnd()
    {
        _logger.LogInformation("Game session ended for player {PlayerName}. Player ID: {PlayerId}, Campaign mode: {IsCampaign}, Session status: {SessionStatus}, Floor: {FloorLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}",
            Session.Player.Name, Session.Player.Id, Session.IsCampaign, Session.Status, Session.CurrentFloor.Level, Session.Player.Level, Session.Player.CurrentHealth);
    }

    private void HandlePlayerDeath()
    {
        Session.End(AdventureStatus.PlayerDead);
        LogSessionEnd();

        _outputManager.WriteLine(
            "You have died! Adventure is now over.",
            ConsoleColor.Red);

        _outputManager.WriteLine(
            "Press any key to continue...",
            ConsoleColor.Gray);

        _outputManager.Display();

        _campaignService.SaveIfCampaign(Session);

        _inputManager.ReadKey();
        _outputManager.Clear();
    }
}