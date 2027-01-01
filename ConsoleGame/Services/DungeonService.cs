using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.DungeonHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Services;

public class DungeonService(
    IIoManager ioManager,
    IPlayerHelper playerHelper,
    IMonsterScalingProfileService monsterScalingProfileService,
    IDungeonFactory dungeonFactory,
    IDungeonConfigurationHelper configurationHelper,
    IRoomNavigationService roomNavigationService,
    IRoomNavigationHelper roomNavigationHelper,
    IMerchantHelper merchantHelper,
    ICraftingHelper craftingHelper,
    IEquipmentHelper equipmentHelper,
    ICombatHelper combatHelper,
    ILootHelper lootHelper,
    ILogger<DungeonService> logger) : IDungeonService
{
    private readonly IIoManager _ioManager = ioManager ?? throw new ArgumentNullException(nameof(ioManager));
    private readonly IPlayerHelper _playerHelper = playerHelper ?? throw new ArgumentNullException(nameof(playerHelper));

    private readonly IMonsterScalingProfileService _monsterScalingProfileService = monsterScalingProfileService ??
        throw new ArgumentNullException(nameof(monsterScalingProfileService));

    private readonly IDungeonFactory _dungeonFactory =
        dungeonFactory ?? throw new ArgumentNullException(nameof(dungeonFactory));

    private readonly IDungeonConfigurationHelper _configurationHelper =
        configurationHelper ?? throw new ArgumentNullException(nameof(configurationHelper));

    private readonly IRoomNavigationService _roomNavigationService =
        roomNavigationService ?? throw new ArgumentNullException(nameof(roomNavigationService));

    private readonly IRoomNavigationHelper _roomNavigationHelper =
        roomNavigationHelper ?? throw new ArgumentNullException(nameof(roomNavigationHelper));

    private readonly IMerchantHelper _merchantHelper =
        merchantHelper ?? throw new ArgumentNullException(nameof(merchantHelper));

    private readonly ICraftingHelper _craftingHelper =
        craftingHelper ?? throw new ArgumentNullException(nameof(craftingHelper));

    private readonly IEquipmentHelper _equipmentHelper =
        equipmentHelper ?? throw new ArgumentNullException(nameof(equipmentHelper));

    private readonly ICombatHelper _combatHelper = combatHelper ?? throw new ArgumentNullException(nameof(combatHelper));

    private readonly ILootHelper _lootHelper = lootHelper ?? throw new ArgumentNullException(nameof(lootHelper));

    private readonly ILogger<DungeonService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private DungeonSession? _session;
    private DungeonSession Session => _session ?? throw new InvalidOperationException("No active game session.");

    public bool SetUpDungeon()
    {
        _session = null;

        _logger.LogDebug("Dungeon setup requested.");

        var player = _playerHelper.InitializeDungeonPlayer();

        if (player == null)
        {
            _logger.LogDebug("Dungeon setup cancelled during player initialization.");
            return false;
        }

        // Defensively validate the player before requesting configuration.
        if (player.Level < DungeonRules.MinimumLevel)
        {
            _logger.LogWarning(
                "Player {PlayerName} is not eligible for dungeon entry. Player level: {PlayerLevel}, Minimum level: {MinimumDungeonLevel}",
                player.Name, player.Level, DungeonRules.MinimumLevel);

            _ioManager.OutputManager.WriteLine(
                $"You must be at least level {DungeonRules.MinimumLevel} to enter a dungeon.",
                ConsoleColor.Yellow);

            return false;
        }

        _logger.LogDebug(
            "Initialized player {PlayerName} for dungeon setup. Player ID: {PlayerId}, Player level: {PlayerLevel}",
            player.Name, player.Id, player.Level);

        var configuration = _configurationHelper.EstablishDungeonConfiguration(player);

        if (configuration == null)
        {
            _logger.LogDebug(
                "Dungeon configuration cancelled for player {PlayerName}.",
                player.Name);

            return false;
        }

        if (!_configurationHelper.ConfirmDungeonConfiguration(configuration))
        {
            _logger.LogDebug(
                "Dungeon configuration confirmation declined by player {PlayerName}.",
                player.Name);

            return false;
        }

        _logger.LogDebug(
            "Player {PlayerName} confirmed dungeon configuration. Level: {DungeonLevel}, Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}",
            player.Name,
            configuration.Level,
            configuration.Size,
            configuration.Balance,
            configuration.Mythos,
            configuration.Family);

        try
        {
            var profile = _monsterScalingProfileService.CreateProfile((Player)player);

            var dungeon = _dungeonFactory.CreateDungeon(
                configuration.Level,
                configuration.Size,
                configuration.Balance,
                profile,
                player.Archetype.ArchetypeType,
                configuration.Mythos,
                configuration.Family);

            var entrance = dungeon.GetEntrance();
            entrance.Visit();

            player.CurrentRoom = entrance;
            _session = new DungeonSession(player, dungeon);
            _session.Initialize();

            _logger.LogInformation(
                "Dungeon session created for player {PlayerName}. Player ID: {PlayerId}, Dungeon level: {DungeonLevel}, Rooms: {RoomCount}, Monsters: {MonsterCount}",
                player.Name, player.Id, dungeon.Level,
                dungeon.Rooms.Count, dungeon.Monsters.Count);

            return true;
        }
        catch (MonsterGenerationException exception)
        {
            _logger.LogWarning(
                exception,
                "Unable to generate monsters for dungeon requested by player {PlayerName}. Dungeon level: {DungeonLevel}, Mythos: {Mythos}, Creature family: {CreatureFamily}",
                player.Name, configuration.Level,
                configuration.Mythos, configuration.Family);

            _ioManager.OutputManager.WriteLine(
                "Unable to generate a dungeon using the selected configuration. Please try another theme.",
                ConsoleColor.Yellow);

            return false;
        }
    }

    public void EnterDungeon()
    {
        if (_session == null)
            throw new InvalidOperationException(
                "A dungeon session must be initialized before entering the dungeon.");

        if (Session.Status != ExplorationStatus.Running)
            return;

        var theme = Session.Dungeon.Mythos?.ToString()
                    ?? Session.Dungeon.Family?.ToString()
                    ?? "Unthemed";

        _logger.LogInformation("Entering initialized dungeon session.");

        _ioManager.OutputManager.WriteLine(
            $"\nYou have successfully entered the level {Session.Dungeon.Level} {theme} dungeon!",
            ConsoleColor.Green);

        _ioManager.OutputManager.Display();

        while (Session.Status == ExplorationStatus.Running)
        {
            if (Session.Player.CurrentHealth <= 0)
            {
                HandlePlayerDeath();
                return;
            }

            CheckDungeonCompletion();

            DisplayCurrentRoom();

            var options = MenuHelper.GetMenuOptions(Session);

            _ioManager.OutputManager.WriteLine(
                "\n=== Room Actions ===",
                ConsoleColor.Cyan);

            for (var index = 0; index < options.Count; index++)
            {
                _ioManager.OutputManager.WriteLine(
                    $"{index + 1}. {options[index].Label}",
                    ConsoleColor.Yellow);
            }

            _ioManager.OutputManager.WriteLine(
                "0. Return to Main Menu",
                ConsoleColor.Yellow);

            var selection = _ioManager.InputManager.ReadMenuChoice(
                options.Count, allowBack: true);

            var choice = selection == 0
                ? MenuOptions.Quit
                : options[selection - 1].Action;
            
            // Revalidate the selected action against the current dungeon state.
            if (choice != MenuOptions.Quit &&
                !MenuHelper.GetMenuOptions(Session).Any(option => option.Action == choice))
            {
                _ioManager.OutputManager.WriteLine(
                    "The selected action is no longer available.",
                    ConsoleColor.Yellow);

                _ioManager.OutputManager.Display();

                continue;
            }

            switch (choice)
            {
                case MenuOptions.Attack:
                    Attack();
                    break;
                
                case MenuOptions.Examine:
                    Examine();
                    break;

                case MenuOptions.Move:
                    MoveRoom();
                    break;
                
                case MenuOptions.ViewMap:
                    ViewMap();
                    break;
                
                case MenuOptions.Rest:
                    Rest();
                    break;

                case MenuOptions.Merchant:
                    Merchant();
                    break;

                case MenuOptions.Craft:
                    Crafting();
                    break;

                case MenuOptions.Equipment:
                    ManageEquipment();
                    break;

                case MenuOptions.Quit:
                    Session.End(ExplorationStatus.Quit);
                    LogSessionEnd();
                    return;

                case MenuOptions.CompleteDungeon:
                    CompleteDungeon();
                    break;

                default:
                    _ioManager.OutputManager.WriteLine("Not implemented yet!");
                    break;
            }
        }
    }

    private void HandlePlayerDeath()
    {
        Session.End(ExplorationStatus.PlayerDead);
        LogSessionEnd();

        _ioManager.OutputManager.WriteLine(
            "You have died! Your dungeon expedition is over.",
            ConsoleColor.Red);

        _ioManager.OutputManager.WriteLine(
            "Press any key to continue...",
            ConsoleColor.Gray);

        _ioManager.OutputManager.Display();
        _ioManager.InputManager.ReadKey();
        _ioManager.OutputManager.Clear();
    }

    private void LogSessionEnd()
    {
        _logger.LogInformation(
            "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Session status: {SessionStatus}, Dungeon: {DungeonLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}",
            Session.Player.Name, Session.Player.Id, Session.Status, Session.Dungeon.Level,
            Session.Player.Level, Session.Player.CurrentHealth);
    }

    // Checks whether the dungeon has been cleared and handles the console feedback.
    private void CheckDungeonCompletion()
    {
        if (!Session.IsDungeonCleared || Session.DungeonCompletionNotice)
            return;

        _logger.LogInformation(
            "Player {PlayerName} cleared dungeon {DungeonLevel} of all monsters. Player ID: {PlayerId}, Player level: {PlayerLevel}, Current health: {CurrentHealth}",
            Session.Player.Name, Session.Dungeon.Level, Session.Player.Id,
            Session.Player.Level, Session.Player.CurrentHealth);

        _ioManager.OutputManager.WriteLine(
            "You have cleared the dungeon of monsters. Congratulations!",
            ConsoleColor.Green);

        _ioManager.OutputManager.WriteLine(
            "Return to the entrance when you are ready to exit the dungeon.",
            ConsoleColor.Cyan);

        _ioManager.OutputManager.Display();

        Session.NotifyComplete();
    }

    private void DisplayCurrentRoom()
    {
        var room = Session.Player.CurrentRoom
                   ?? throw new InvalidOperationException("Current room is null.");

        _roomNavigationHelper.DisplayCurrentRoom(room);

        if (ReferenceEquals(room, Session.Dungeon.GetEntrance()))
        {
            _roomNavigationHelper.DisplayEntrance(
                Session.Dungeon.Merchant.GetMerchantName());
        }
    }

    private void MoveRoom()
    {
        var roomChanged = _roomNavigationHelper.TryMoveRoom(
            Session.Player,
            direction => _roomNavigationService.ChangeCurrentRoom(Session, direction));

        if (!roomChanged)
            return;

        Session.ResetRestStatus();
        _ioManager.OutputManager.Clear();
    }

    private void Rest()
    {
        Session.Rest();

        _ioManager.OutputManager.Clear();

        _ioManager.OutputManager.WriteLine(
            "\nYou lay down on the soft moss next to the gently bubbling fountain and fall asleep.", ConsoleColor.Gray);
        _ioManager.OutputManager.WriteLine("You wake up feeling refreshed and ready to take on the world!",
            ConsoleColor.Green);
        _ioManager.OutputManager.WriteLine(
            $"Rests remaining: {Session.MaxRestCount - Session.RestCount}/{Session.MaxRestCount}", ConsoleColor.Cyan);

        _ioManager.OutputManager.Display();
    }

    private void Merchant()
    {
        var isFirstMeeting = !Session.Dungeon.Merchant.HasMetMerchant;

        _ioManager.OutputManager.Clear();

        _merchantHelper.Meeting(Session.Dungeon, (Player)Session.Player);

        if (isFirstMeeting)
        {
            _ioManager.OutputManager.WriteLine("\nPress any key to continue...", ConsoleColor.Gray);
            _ioManager.OutputManager.Display();
            _ioManager.InputManager.ReadKey();
        }

        _ioManager.OutputManager.Clear();
    }

    private void Crafting()
    {
        _ioManager.OutputManager.Clear();

        _craftingHelper.CraftingTable((Player)Session.Player);

        _ioManager.OutputManager.Clear();
    }

    private void ManageEquipment()
    {
        _ioManager.OutputManager.Clear();

        try
        {
            _equipmentHelper.ManageEquipment((Player)Session.Player);
        }
        catch (PlayerDeathException)
        {
            // The gameplay loop handles death before displaying the next menu.
        }

        _ioManager.OutputManager.Clear();
    }

    public void CompleteDungeon()
    {
        if (Session.Status != ExplorationStatus.Running)
            throw new InvalidOperationException("Only a running dungeon session can be completed.");

        if (Session.Player.CurrentHealth <= 0)
            throw new InvalidOperationException("A deceased player cannot complete a dungeon.");

        if (!Session.IsDungeonCleared)
            throw new InvalidOperationException("The dungeon must be cleared before completing it.");

        if (!ReferenceEquals(Session.Player.CurrentRoom, Session.Dungeon.GetEntrance()))
            throw new InvalidOperationException("The player must return to the dungeon entrance before completing it.");

        _lootHelper.CollectRemainingRewards(Session);

        Session.End(ExplorationStatus.Completed);

        _playerHelper.SaveDungeonCompletion(Session);

        LogSessionEnd();

        _ioManager.OutputManager.WriteLine(
            "\nYou have successfully completed the dungeon!",
            ConsoleColor.Green);

        _ioManager.OutputManager.WriteLine(
            $"You have advanced to level {Session.Player.Level}!",
            ConsoleColor.Green);

        _ioManager.OutputManager.WriteLine(
            "Your character progress has been saved.",
            ConsoleColor.Cyan);

        _ioManager.OutputManager.Display();
    }

    private void Attack()
    {
        var player = (Player)Session.Player;
        var room = player.CurrentRoom
                   ?? throw new InvalidOperationException("Current room is null.");

        var monsters = room.Monsters
            .Where(monster => monster.CurrentHealth > 0)
            .ToList();

        _logger.LogDebug(
            "Player {PlayerName} initiated combat in room {RoomName} in dungeon {DungeonLevel}. Player ID: {PlayerId}, Current health: {CurrentHealth}, Living monsters: {MonsterCount}",
            player.Name, room.Name, Session.Dungeon.Level, player.Id,
            player.CurrentHealth, monsters.Count);

        if (monsters.Count == 0)
        {
            _logger.LogDebug(
                "Combat skipped for player {PlayerName}: No living monsters remain in room {RoomName} in dungeon {DungeonLevel}.",
                player.Name, room.Name, Session.Dungeon.Level);

            _ioManager.OutputManager.WriteLine(
                "\nThere are no living monsters in this room.",
                ConsoleColor.Yellow);

            return;
        }

        _ioManager.OutputManager.Clear();

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            foreach (var monster in monsters)
            {
                _logger.LogTrace(
                    "Monster {MonsterName} participating in combat against player {PlayerName} in room {RoomName}. Monster level: {MonsterLevel}, Current health: {CurrentHealth}",
                    monster.Name, player.Name, room.Name,
                    monster.Level, monster.CurrentHealth);
            }
        }

        var healthBefore = player.CurrentHealth;

        _combatHelper.CombatRunner(player, monsters);

        var defeatedMonsterCount = monsters.Count(monster => monster.CurrentHealth <= 0);
        var survivingMonsterCount = monsters.Count(monster => monster.CurrentHealth > 0);

        _logger.LogDebug(
            "Combat ended for player {PlayerName} in room {RoomName} in dungeon {DungeonLevel}. Health before: {HealthBefore}, Health after: {HealthAfter}, Defeated monsters: {DefeatedMonsterCount}, Surviving monsters: {SurvivingMonsterCount}",
            player.Name, room.Name, Session.Dungeon.Level,
            healthBefore, player.CurrentHealth, defeatedMonsterCount, survivingMonsterCount);

        // Remove only defeated monsters whose applicable
        // rewards have all been processed.
        _roomNavigationService.CleanUpDeadMonsters(Session);

        // The existing death handler displays the remaining
        // combat results and handles the terminal pause.
        if (player.CurrentHealth <= 0)
        {
            _logger.LogDebug(
                "Player {PlayerName} died during combat in room {RoomName} in dungeon {DungeonLevel}. Player ID: {PlayerId}, Defeated monsters: {DefeatedMonsterCount}, Surviving monsters: {SurvivingMonsterCount}",
                player.Name, room.Name, Session.Dungeon.Level, player.Id,
                defeatedMonsterCount, survivingMonsterCount);

            return;
        }

        var livingMonstersRemaining = room.Monsters.Count(monster => monster.CurrentHealth > 0);

        if (livingMonstersRemaining == 0)
        {
            _logger.LogInformation(
                "Player {PlayerName} defeated all monsters in room {RoomName} in dungeon {DungeonLevel}. Player ID: {PlayerId}, Current health: {CurrentHealth}",
                player.Name, room.Name, Session.Dungeon.Level,
                player.Id, player.CurrentHealth);

            _ioManager.OutputManager.WriteLine(
                "\nYou have defeated all the monsters in the room!",
                ConsoleColor.Green);

            _ioManager.OutputManager.WriteLine(
                "You are now free to continue exploring.",
                ConsoleColor.Cyan);

            CheckDungeonCompletion();
        }
        else
        {
            _logger.LogDebug(
                "Player {PlayerName} finished combat with {RemainingMonsterCount} living monsters remaining in room {RoomName} in dungeon {DungeonLevel}.",
                player.Name, livingMonstersRemaining, room.Name, Session.Dungeon.Level);
        }

        // Flush the final combat results before clearing the screen.
        _ioManager.OutputManager.WriteLine(
            "\nPress any key to continue...",
            ConsoleColor.DarkCyan);

        _ioManager.OutputManager.Display();
        _ioManager.InputManager.ReadKey();

        _ioManager.OutputManager.Clear();
        _ioManager.OutputManager.WriteLine();
    }

    private void Examine()
    {
        _lootHelper.Examine(Session);
    }

    private void ViewMap()
    {
        var room = Session.Player.CurrentRoom
                   ?? throw new InvalidOperationException("Current room is null.");

        _roomNavigationHelper.BrowseMap(room);
    }
}