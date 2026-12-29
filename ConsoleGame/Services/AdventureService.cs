using ConsoleGame.Helpers;
using ConsoleGame.Models;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Entities;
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
    CraftingHelper craftingHelper,
    IMonsterScalingProfileService monsterScalingProfileService,
    ILogger<AdventureService> logger) : IAdventureService
{
    private readonly ILogger<AdventureService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private readonly IOutputManager _outputManager =
        outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    private readonly IInputManager
        _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));

    private readonly PlayerHelper _playerHelper = playerHelper ?? throw new ArgumentNullException(nameof(playerHelper));
    private readonly IMapManager _mapManager = mapManager ?? throw new ArgumentNullException(nameof(mapManager));

    private readonly IRoomNavigationService _roomNavigationService =
        roomNavigationService ?? throw new ArgumentNullException(nameof(roomNavigationService));

    private readonly CombatHelper _combatHelper = combatHelper ?? throw new ArgumentNullException(nameof(combatHelper));

    private readonly EquipmentHelper _equipmentHelper =
        equipmentHelper ?? throw new ArgumentNullException(nameof(equipmentHelper));

    private readonly MerchantHelper _merchantHelper =
        merchantHelper ?? throw new ArgumentNullException(nameof(merchantHelper));

    private readonly CraftingHelper _craftingHelper = craftingHelper ?? throw new ArgumentNullException(nameof(craftingHelper));

    private readonly IMonsterScalingProfileService _monsterScalingProfileService =
        monsterScalingProfileService ?? throw new ArgumentNullException(nameof(monsterScalingProfileService));

    private readonly IFloorFactory
        _floorFactory = floorFactory ?? throw new ArgumentNullException(nameof(floorFactory));

    // Handles leveling up, collecting leftover loot, and creating the next floor.
    private readonly FloorProgressionService _floorProgressionService =
        floorProgressionService ?? throw new ArgumentNullException(nameof(floorProgressionService));

    // Handles monster treasure collection and cleanup.
    private readonly ILootService _lootService = lootService ?? throw new ArgumentNullException(nameof(lootService));

    // Handles persistence of player upon quit or death
    private readonly CampaignService _campaignService =
        campaignService ?? throw new ArgumentNullException(nameof(campaignService));

    private enum AdventureOptions
    {
        Attack = 0,
        Examine = 1,
        Rest = 3,
        Merchant = 4,
        Equipment = 5,
        Move = 6,
        Craft = 7,
        ChangeFloors = 8,
        Quit = 9,
        ViewMap = 10
    }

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

        // Clear any previous session before initializing a new one.
        _session = null;
        _hasRested = false;
        _floorCompletionNotice = false;

        _outputManager.Clear();

        _outputManager.WriteLine(
            isCampaign ? "Welcome to the Campaign!" : "Welcome to the Adventure!",
            isCampaign ? ConsoleColor.Magenta : ConsoleColor.Yellow);

        _outputManager.Display();

        Player? player;

        try
        {
            player = _playerHelper.InitializePlayer(isCampaign);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex,
                "Game session initialization failed during player initialization. Campaign mode: {IsCampaign}",
                isCampaign);
            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
            return false;
        }

        if (player == null)
        {
            _logger.LogDebug(
                "Game session initialization stopped because no player was selected or available. Campaign mode: {IsCampaign}",
                isCampaign);
            return false;
        }

        var generateRandomMap = false;

        if (!isCampaign)
        {
            var mapChoice = GetAdventureMapOption();

            if (mapChoice == 0)
            {
                _logger.LogDebug(
                    "Adventure initialization cancelled during map selection for player {PlayerName}. Player ID: {PlayerId}",
                    player.Name, player.Id);

                _outputManager.WriteLine(
                    "Map selection cancelled. Returning to the main menu.",
                    ConsoleColor.Yellow);

                return false;
            }

            generateRandomMap = mapChoice == 2;
        }

        _outputManager.WriteLine(
            isCampaign
                ? $"\nYou are starting a campaign with {player.Name}!"
                : $"\nYou are adventuring with {player.Name}!",
            ConsoleColor.Green);

        _outputManager.Display();

        var profile = _monsterScalingProfileService.CreateProfile(player);

        var floor = _floorFactory.CreateFloor(
            player.Level, isCampaign, generateRandomMap, profile);

        var entrance = floor.GetEntrance();
        entrance.Visit();

        player.CurrentRoom = entrance;

        _session = new GameSession(player, floor, isCampaign);

        _logger.LogInformation(
            "Game session initialized for player {PlayerName}. Player ID: {PlayerId}, Campaign mode: {IsCampaign}, Floor: {FloorLevel}, Player level: {PlayerLevel}, Random map: {RandomMap}",
            player.Name, player.Id, isCampaign, floor.Level, player.Level, generateRandomMap);

        return true;
    }

    public bool SetUpAdventure() => SetUp(false);
    public bool SetUpCampaign() => SetUp(true);

    private int GetAdventureMapOption(bool advancing = false)
    {
        _outputManager.WriteLine(
            advancing ? "\n=== Next Floor Map ===" : "\n=== Adventure Map ===",
            ConsoleColor.Cyan);

        _outputManager.WriteLine("1. Use Configured Map", ConsoleColor.Yellow);
        _outputManager.WriteLine("2. Generate Random Map", ConsoleColor.Yellow);

        _outputManager.WriteLine(
            advancing
                ? "0. Stay on Current Floor"
                : "0. Return to Main Menu",
            ConsoleColor.Yellow);

        return _inputManager.ReadMenuChoice(2, allowBack: true);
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

            _outputManager.WriteLine(
                $"Now adventuring on Floor {Session.CurrentFloor.Level}.\n",
                ConsoleColor.Yellow);

            var floorCompleted = false;

            while (!floorCompleted && Session.Status == AdventureStatus.Running)
            {
                DisplayCurrentRoom();

                if (Session.Player.CurrentHealth <= 0)
                {
                    HandlePlayerDeath();
                    return;
                }

                CheckFloorCompletion();

                var roomChanged = false;

                while (!roomChanged && !floorCompleted && Session.Status == AdventureStatus.Running)
                {
                    CheckFloorCompletion();

                    var options = GetMenuOptions();

                    _outputManager.WriteLine(
                        "\n=== Room Actions ===",
                        ConsoleColor.Cyan);

                    for (var index = 0; index < options.Count; index++)
                    {
                        _outputManager.WriteLine(
                            $"{index + 1}. {options[index].Label}",
                            ConsoleColor.Yellow);
                    }

                    _outputManager.WriteLine(
                        "0. Return to Main Menu",
                        ConsoleColor.Yellow);

                    var selection = _inputManager.ReadMenuChoice(
                        options.Count, allowBack: true);

                    var choice = selection == 0
                        ? AdventureOptions.Quit
                        : options[selection - 1].Action;

                    switch (choice)
                    {
                        case AdventureOptions.Attack:
                        {
                            _outputManager.Clear();

                            var monsters = Session.Player.CurrentRoom?.Monsters
                                .Where(monster => monster.CurrentHealth > 0)
                                .ToList() ?? [];

                            _combatHelper.CombatRunner(Session.Player, monsters);

                            // Remove only defeated monsters whose applicable
                            // rewards have all been processed.
                            _roomNavigationService.CleanUpDeadMonsters(Session);

                            // The existing death handler displays the remaining
                            // combat results and handles the terminal pause.
                            if (Session.Player.CurrentHealth <= 0)
                                break;

                            var livingMonstersRemain = Session.Player.CurrentRoom?.Monsters
                                .Any(monster => monster.CurrentHealth > 0) ?? false;

                            if (!livingMonstersRemain)
                            {
                                _outputManager.WriteLine(
                                    "\nYou have defeated all the monsters in the room!",
                                    ConsoleColor.Green);

                                _outputManager.WriteLine(
                                    "You are now free to continue exploring.",
                                    ConsoleColor.Cyan);

                                CheckFloorCompletion();
                            }

                            // Flush the final combat results before clearing the screen.
                            _outputManager.WriteLine(
                                "\nPress any key to continue...",
                                ConsoleColor.DarkCyan);

                            _outputManager.Display();
                            _inputManager.ReadKey();

                            _outputManager.Clear();
                            _outputManager.WriteLine();

                            _mapManager.DisplayMap();

                            break;
                        }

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
                            roomChanged = TryMoveRoom();

                            if (roomChanged)
                            {
                                _hasRested = false;
                                _outputManager.Clear();
                                _outputManager.WriteLine();
                            }

                            break;

                        case AdventureOptions.ViewMap:
                            BrowseMap();
                            break;

                        case AdventureOptions.Equipment:
                            try
                            {
                                _equipmentHelper.ManageEquipment(Session.Player);
                            }
                            catch (PlayerDeathException)
                            {
                                // The normal post-switch health check handles death.
                            }

                            _outputManager.Clear();
                            _outputManager.WriteLine();

                            _mapManager.DisplayMap();
                            break;

                        case AdventureOptions.Craft:
                            _outputManager.Clear();

                            _craftingHelper.CraftingTable(Session.Player);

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
                            if (TryQuit())
                                return;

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
        if (!Session.IsFloorCleared || _floorCompletionNotice)
            return;

        _outputManager.WriteLine(
            "You have cleared the floor of monsters. Congratulations!",
            ConsoleColor.Green);

        _outputManager.WriteLine(
            Session is { IsCampaign: true, CurrentFloor.Level: >= 20 }
                ? "Return to the entrance when you are ready to complete the campaign."
                : "Return to the entrance when you are ready to advance to the next floor.",
            ConsoleColor.Cyan);

        _outputManager.Display();

        _floorCompletionNotice = true;
    }

    private void DisplayCurrentRoom()
    {
        var room = Session.Player.CurrentRoom
                   ?? throw new InvalidOperationException("Current room is null.");

        _mapManager.UpdateCurrentRoom(room);
        _mapManager.DisplayMap();

        _outputManager.WriteLine(
            $"You are now in {room.Name}.",
            ConsoleColor.Cyan);

        _outputManager.WriteLine(
            $"\t{room.Description}",
            ConsoleColor.DarkCyan);

        if (ReferenceEquals(room, Session.CurrentFloor.GetEntrance()))
        {
            _outputManager.WriteLine(
                "\tThere is a water fountain with a patch of moss next to it.",
                ConsoleColor.Cyan);

            _outputManager.WriteLine(
                $"\t{Session.CurrentFloor.Merchant.GetMerchantName()} is sitting across the fountain, examining something shiny.",
                ConsoleColor.Cyan);

            if (!Session.CurrentFloor.Merchant.HasMetMerchant)
            {
                _merchantHelper.Meeting(Session.CurrentFloor, Session.Player);
            }
        }

        var livingMonsters = room.Monsters
            .Where(monster => monster.CurrentHealth > 0)
            .ToList();

        if (livingMonsters.Count > 0)
        {
            var monsterNames = string.Join(", ", livingMonsters.Select(monster => monster.Name));

            _outputManager.WriteLine(
                $"\nLiving monsters in this room: {monsterNames}.",
                ConsoleColor.Red);

            _outputManager.WriteLine(
                "Defeat the monsters before continuing your exploration.",
                ConsoleColor.Yellow);
        }
    }

    private bool TryMoveRoom()
    {
        var currentRoom = Session.Player.CurrentRoom
                          ?? throw new InvalidOperationException("Current room is null.");

        var connections = currentRoom.GetConnections();

        if (connections.Count == 0)
        {
            _outputManager.WriteLine(
                "There are no available exits from this room.",
                ConsoleColor.Yellow);

            return false;
        }

        var direction = _inputManager.Selector(
            [.. connections.Keys],
            key => $"{key} - {(connections[key].Visited() ? connections[key].Name : "???")}",
            "Select a direction to move");

        if (direction == null)
        {
            _outputManager.WriteLine(
                $"Movement cancelled. You remain in {currentRoom.Name}.",
                ConsoleColor.Yellow);

            return false;
        }

        // Revalidate the selected connection before committing movement.
        var currentConnections = currentRoom.GetConnections();

        if (!ReferenceEquals(Session.Player.CurrentRoom, currentRoom) ||
            !connections.TryGetValue(direction, out var selectedRoom) ||
            !currentConnections.TryGetValue(direction, out var destination) ||
            !ReferenceEquals(selectedRoom, destination))
        {
            _outputManager.WriteLine(
                $"The selected direction ({direction}) is no longer available.",
                ConsoleColor.Yellow);

            return false;
        }

        if (!_roomNavigationService.ChangeCurrentRoom(Session, direction))
        {
            _outputManager.WriteLine(
                $"Unable to move {direction}. You remain in {currentRoom.Name}.",
                ConsoleColor.Yellow);

            return false;
        }

        return true;
    }

    private void BrowseMap()
    {
        var room = Session.Player.CurrentRoom
                   ?? throw new InvalidOperationException("Current room is null.");

        _mapManager.TraverseMap(room);

        // Browsing does not change the actual gameplay location.
        _mapManager.UpdateCurrentRoom(room);
        _mapManager.DisplayMap();

        _outputManager.WriteLine(
            $"You are in {room.Name}.",
            ConsoleColor.Cyan);

        _outputManager.WriteLine(
            $"\t{room.Description}",
            ConsoleColor.DarkCyan);
    }

    private void Examine()
    {
        var currentRoom = Session.Player.CurrentRoom
                          ?? throw new InvalidOperationException("Current room is null.");

        var monsters = currentRoom.Monsters
            .Where(monster => monster.CurrentHealth <= 0)
            .ToList();

        if (monsters.Count == 0)
        {
            _outputManager.WriteLine(
                "\nThere are no monsters to examine.",
                ConsoleColor.Yellow);

            return;
        }

        _outputManager.WriteLine();

        var selection = _inputManager.Selector(
            monsters,
            monster => monster.Name,
            "Select a monster to examine");

        if (selection == null)
        {
            _outputManager.WriteLine(
                "\nMonster inspection cancelled.",
                ConsoleColor.Yellow);

            return;
        }

        var selectionAvailable =
            ReferenceEquals(Session.Player.CurrentRoom, currentRoom) &&
            monsters.Any(monster => ReferenceEquals(monster, selection)) &&
            currentRoom.Monsters.Any(monster => ReferenceEquals(monster, selection)) &&
            selection.CurrentHealth <= 0;

        if (!selectionAvailable)
        {
            _outputManager.WriteLine(
                "\nThe selected monster is no longer available to examine.",
                ConsoleColor.Yellow);

            return;
        }

        try
        {
            _lootService.LootMonster(Session, selection, collectTreasure: true);
        }
        catch (TreasureException ex)
        {
            _logger.LogWarning(ex,
                "Treasure collection failed for player {PlayerName}. Player ID: {PlayerId}, Floor: {FloorLevel}, Room: {RoomName}, Monster: {MonsterName}",
                Session.Player.Name, Session.Player.Id, Session.CurrentFloor.Level,
                Session.Player.CurrentRoom?.Name, selection.Name);

            _outputManager.WriteLine(
                $"\n{ex.Message}",
                ConsoleColor.Red);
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

    private List<(string Label, AdventureOptions Action)> GetMenuOptions()
    {
        var options = new List<(string Label, AdventureOptions Action)>();

        var currentRoom = Session.Player.CurrentRoom
                          ?? throw new InvalidOperationException("Current room is null.");

        var monsters = currentRoom.Monsters;

        var hasLivingMonsters = monsters.Any(monster =>
            monster.CurrentHealth > 0);

        if (hasLivingMonsters)
        {
            options.Add(("Fight Monsters", AdventureOptions.Attack));

            return options;
        }

        if (monsters.Any(monster => monster.CurrentHealth <= 0))
        {
            options.Add(("Examine Monsters", AdventureOptions.Examine));
        }

        var isEntrance = ReferenceEquals(
            currentRoom, Session.CurrentFloor.GetEntrance());

        if (isEntrance)
        {
            if (!_hasRested)
                options.Add(("Rest", AdventureOptions.Rest));

            options.Add(("Speak To Merchant", AdventureOptions.Merchant));
            options.Add(("Manage Equipment", AdventureOptions.Equipment));
            options.Add(("Craft Runes", AdventureOptions.Craft));
        }

        options.Add(("View Map", AdventureOptions.ViewMap));

        if (currentRoom.GetConnections().Count > 0)
        {
            options.Add(("Move to Another Room", AdventureOptions.Move));
        }

        if (isEntrance && Session.IsFloorCleared)
        {
            var label = Session is { IsCampaign: true, CurrentFloor.Level: >= 20 }
                ? "Complete Campaign"
                : "Progress To Next Floor";

            options.Add((label, AdventureOptions.ChangeFloors));
        }

        return options;
    }

    // Handles the console interaction for advancing to the next floor.
    // The actual gameplay state changes are delegated to FloorProgressionService.
    private bool TryAdvanceFloor()
    {
        if (Session.Status != AdventureStatus.Running ||
            Session.Player.CurrentHealth <= 0 ||
            !Session.IsFloorCleared ||
            !ReferenceEquals(Session.Player.CurrentRoom, Session.CurrentFloor.GetEntrance()))
        {
            _outputManager.WriteLine(
                "You cannot advance at this time.",
                ConsoleColor.Red);

            _outputManager.Display();

            return false;
        }

        var completingCampaign =
            Session is { IsCampaign: true, CurrentFloor.Level: >= 20 };

        var uncollectedTreasures = Session.CurrentFloor.Monsters.Count(monster =>
            monster is
            {
                CurrentHealth: <= 0,
                TreasureLooted: false,
                Treasure: not null
            });

        var action = completingCampaign
            ? "completing the campaign"
            : "advancing to the next floor";

        if (uncollectedTreasures > 0)
        {
            _outputManager.WriteLine(
                $"\nUncollected treasures: {uncollectedTreasures}",
                ConsoleColor.Yellow);

            _outputManager.WriteLine(
                "Outstanding boss gold and crafting ingredients will be collected automatically.",
                ConsoleColor.Cyan);

            _outputManager.WriteLine(
                "Any remaining physical treasure will be left behind.",
                ConsoleColor.Yellow);

            action = $"leaving the remaining treasure behind and {action}";
        }

        if (!_inputManager.ConfirmAction(action))
        {
            _outputManager.WriteLine(
                "You may continue exploring the current floor.",
                ConsoleColor.Cyan);

            _outputManager.Display();

            return false;
        }

        var generateRandomMap = false;

        if (!Session.IsCampaign)
        {
            var mapChoice = GetAdventureMapOption(advancing: true);

            if (mapChoice == 0)
            {
                _outputManager.WriteLine(
                    "Map selection cancelled. You remain on the current floor.",
                    ConsoleColor.Yellow);

                _outputManager.Display();

                return false;
            }

            generateRandomMap = mapChoice == 2;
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
            _logger.LogWarning(ex,
                "Floor advancement failed for player {PlayerName}. Player ID: {PlayerId}, Current floor: {FloorLevel}, Campaign mode: {IsCampaign}, Completing campaign: {CompletingCampaign}, Random map: {RandomMap}",
                Session.Player.Name, Session.Player.Id, Session.CurrentFloor.Level,
                Session.IsCampaign, completingCampaign, generateRandomMap);

            DisplayAdvancementFailure(ex);

            return false;
        }

        DisplayPlayerActionItems();

        if (Session.Status == AdventureStatus.Completed)
            return true;

        // Reset floor-specific state only after successful progression.
        _hasRested = false;
        _floorCompletionNotice = false;

        _outputManager.WriteLine(
            $"You have advanced to Floor {Session.CurrentFloor.Level}!",
            ConsoleColor.Green);

        _outputManager.WriteLine(
            "Press any key to continue...",
            ConsoleColor.DarkCyan);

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
        _logger.LogInformation(
            "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Campaign mode: {IsCampaign}, Session status: {SessionStatus}, Floor: {FloorLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}",
            Session.Player.Name, Session.Player.Id, Session.IsCampaign, Session.Status, Session.CurrentFloor.Level,
            Session.Player.Level, Session.Player.CurrentHealth);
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

    private bool TryQuit()
    {
        var prompt = Session.IsCampaign
            ? "ending the campaign and saving your character's progress"
            : "ending the adventure and discarding this session's progress";

        if (!_inputManager.ConfirmAction(prompt))
        {
            _outputManager.WriteLine(
                "Exit cancelled. You may continue exploring.",
                ConsoleColor.Yellow);

            return false;
        }

        Session.End(AdventureStatus.Quit);

        LogSessionEnd();

        _outputManager.WriteLine(
            "\nThanks for playing!\n",
            ConsoleColor.Yellow);

        _campaignService.SaveIfCampaign(Session);

        return true;
    }
}