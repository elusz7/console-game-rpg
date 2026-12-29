using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Services;

public class DungeonService(
    IIoManager ioManager,
    PlayerHelper playerHelper,
    IMonsterScalingProfileService monsterScalingProfileService,
    IDungeonFactory dungeonFactory,
    IDungeonConfigurationHelper configurationHelper,
    IRoomNavigationService roomNavigationService,
    IRoomNavigationHelper roomNavigationHelper,
    ILogger<DungeonService> logger) : IDungeonService
{
    private readonly IIoManager _ioManager = ioManager ?? throw new ArgumentNullException(nameof(ioManager));
    private readonly PlayerHelper _playerHelper = playerHelper ?? throw new ArgumentNullException(nameof(playerHelper));
    private readonly IMonsterScalingProfileService _monsterScalingProfileService = monsterScalingProfileService ?? throw new ArgumentNullException(nameof(monsterScalingProfileService));
    private readonly IDungeonFactory _dungeonFactory = dungeonFactory ?? throw new ArgumentNullException(nameof(dungeonFactory));
    private readonly IDungeonConfigurationHelper _configurationHelper = configurationHelper ?? throw new ArgumentNullException(nameof(configurationHelper));
    private readonly IRoomNavigationService _roomNavigationService = roomNavigationService ?? throw new ArgumentNullException(nameof(roomNavigationService));
    private readonly IRoomNavigationHelper _roomNavigationHelper = roomNavigationHelper ?? throw new ArgumentNullException(nameof(roomNavigationHelper));
    private readonly ILogger<DungeonService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private DungeonSession? _session;
    private DungeonSession Session => _session ?? throw new InvalidOperationException("No active game session.");
    
    private bool _dungeonCompletionNotice;

    public bool SetUpDungeon()
    {
        _session = null;
        _dungeonCompletionNotice = false;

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
            var profile = _monsterScalingProfileService.CreateProfile(player);

            var dungeon = _dungeonFactory.CreateDungeon(
                configuration.Level,
                configuration.Size,
                configuration.Balance,
                profile,
                configuration.Mythos,
                configuration.Family);

            var entrance = dungeon.GetEntrance();
            entrance.Visit();

            player.CurrentRoom = entrance;
            _session = new DungeonSession(player, dungeon);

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

        var theme = Session.Dungeon.Mythos?.ToString()
                    ?? Session.Dungeon.Family?.ToString()
                    ?? "Unthemed";

        _logger.LogInformation("Entering initialized dungeon session.");

        _ioManager.OutputManager.WriteLine(
            $"\nYou have successfully entered the level {Session.Dungeon.Level} {theme} dungeon!",
            ConsoleColor.Green);

        _ioManager.OutputManager.Display();

        while (Session.Status == AdventureStatus.Running)
        {
            if (Session.Player.CurrentHealth <= 0)
            {
                HandlePlayerDeath();
                return;
            }

            DisplayCurrentRoom();
            DisplayNavigationMenu();
        }
    }
    
    private void HandlePlayerDeath()
    {
        Session.End(AdventureStatus.PlayerDead);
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
    
    //Only save the player if the dungeon is completed
    public void SaveDungeonCompletion(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        // Only persist sessions that have ended.
        if (session.Status is not (AdventureStatus.Quit or AdventureStatus.PlayerDead or AdventureStatus.Completed))
        {
            _logger.LogDebug("Skipping terminal dungeon save: Session status {SessionStatus} is not terminal.", session.Status);
            return;
        }

        _logger.LogDebug("Saving terminal dungeon for player {PlayerName}. Session status: {SessionStatus}", session.Player.Name, session.Status);

        _playerHelper.SavePlayer(session.Player);

        _logger.LogInformation("Saved terminal dungeon for player {PlayerName}. Session status: {SessionStatus}", session.Player.Name, session.Status);
    }
    
    // Checks whether the current floor has been cleared and handles the console feedback.
    private void CheckDungeonCompletion()
    {
        if (!Session.IsDungeonCleared || _dungeonCompletionNotice)
            return;

        _ioManager.OutputManager.WriteLine(
            "You have cleared the floor of monsters. Congratulations!",
            ConsoleColor.Green);

        _ioManager.OutputManager.WriteLine("Return to the entrance when you are ready to exit the dungeon.", ConsoleColor.Cyan);

        _ioManager.OutputManager.Display();

        _dungeonCompletionNotice = true;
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
    
    private void DisplayNavigationMenu()
    {
        _ioManager.OutputManager.WriteLine(
            "\n=== Dungeon Navigation ===",
            ConsoleColor.Cyan);

        _ioManager.OutputManager.WriteLine(
            "1. Move to Another Room",
            ConsoleColor.Yellow);

        _ioManager.OutputManager.WriteLine(
            "0. Return to Main Menu",
            ConsoleColor.Yellow);

        var choice = _ioManager.InputManager.ReadMenuChoice(1, allowBack: true);

        if (choice == 0)
        {
            Session.End(AdventureStatus.Quit);
            LogSessionEnd();
            return;
        }

        var roomChanged = _roomNavigationHelper.TryMoveRoom(
            Session.Player,
            direction => _roomNavigationService.ChangeCurrentRoom(Session, direction));

        if (roomChanged)
        {
            _ioManager.OutputManager.Clear();
        }
    }
}