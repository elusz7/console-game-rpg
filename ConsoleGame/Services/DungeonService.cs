using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Services;

public class DungeonService(
    IInputManager inputManager,
    IOutputManager outputManager,
    PlayerHelper playerHelper,
    IMonsterScalingProfileService monsterScalingProfileService,
    IDungeonFactory dungeonFactory,
    IDungeonConfigurationHelper configurationHelper,
    ILogger<DungeonService> logger) : IDungeonService
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly PlayerHelper _playerHelper = playerHelper ?? throw new ArgumentNullException(nameof(playerHelper));
    private readonly IMonsterScalingProfileService _monsterScalingProfileService = monsterScalingProfileService ?? throw new ArgumentNullException(nameof(monsterScalingProfileService));
    private readonly IDungeonFactory _dungeonFactory = dungeonFactory ?? throw new ArgumentNullException(nameof(dungeonFactory));
    private readonly IDungeonConfigurationHelper _configurationHelper = configurationHelper ?? throw new ArgumentNullException(nameof(configurationHelper));
    private readonly ILogger<DungeonService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private DungeonSession? _session;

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

            _outputManager.WriteLine(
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

            _outputManager.WriteLine(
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

        _logger.LogInformation("Entering initialized dungeon session.");

        _outputManager.WriteLine(
            "\nYou have successfully entered the dungeon!",
            ConsoleColor.Green);

        _outputManager.Display();
    }
}