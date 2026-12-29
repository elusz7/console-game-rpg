using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers;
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
    ILogger<DungeonService> logger) : IDungeonService
{
    private readonly IInputManager
        _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));

    private readonly IOutputManager _outputManager =
        outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    private readonly PlayerHelper _playerHelper = playerHelper ?? throw new ArgumentNullException(nameof(playerHelper));

    private readonly IMonsterScalingProfileService _monsterScalingProfileService = monsterScalingProfileService ??
        throw new ArgumentNullException(nameof(monsterScalingProfileService));

    private readonly IDungeonFactory _dungeonFactory =
        dungeonFactory ?? throw new ArgumentNullException(nameof(dungeonFactory));

    private readonly ILogger<DungeonService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private DungeonSession? _session;

    private sealed record DungeonConfiguration(
        int Level,
        MythosType? Mythos,
        CreatureFamily? Family,
        DungeonSize Size,
        DungeonBalance Balance);

    private sealed record DungeonTheme(
        MythosType? Mythos,
        CreatureFamily? Family)
    {
        public string DisplayName => Mythos.HasValue
            ? $"Mythos: {Mythos.Value}"
            : $"Creature Family: {Family}";
    }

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

        var configuration = EstablishDungeonConfiguration(player);

        if (configuration == null)
        {
            _logger.LogDebug(
                "Dungeon configuration cancelled for player {PlayerName}.",
                player.Name);

            return false;
        }

        if (!ConfirmDungeonConfiguration(configuration))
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

    private DungeonConfiguration? EstablishDungeonConfiguration(IPlayer player)
    {
        _outputManager.WriteLine("\n=== Dungeon Configuration ===", ConsoleColor.Cyan);

        _outputManager.WriteLine("1. Use Standard Dungeon Configuration", ConsoleColor.Yellow);
        _outputManager.WriteLine("2. Configure Custom Dungeon", ConsoleColor.Yellow);
        _outputManager.WriteLine("0. Return to Main Menu", ConsoleColor.Yellow);

        var choice = _inputManager.ReadMenuChoice(2, allowBack: true);

        _logger.LogTrace(
            "Dungeon configuration menu selection: {MenuChoice}",
            choice);

        return choice switch
        {
            1 => CreateStandardConfiguration(player.Level),
            2 => CreateCustomConfiguration(player.Level),
            _ => null
        };
    }

    private DungeonConfiguration? CreateStandardConfiguration(int level)
    {
        _logger.LogDebug(
            "Creating standard dungeon configuration at level {DungeonLevel}.",
            level);

        var themes = GetEligibleThemes(level);

        if (themes.Count == 0)
        {
            DisplayNoEligibleThemes(level);
            return null;
        }

        // Prefer the default Olympian theme.
        // Fall back to another eligible theme if Olympian is unavailable.
        var theme = themes.FirstOrDefault(t => t.Mythos == MythosType.Olympian)
                    ?? themes[0];

        _logger.LogTrace(
            "Selected standard dungeon theme. Mythos: {Mythos}, Creature family: {CreatureFamily}",
            theme.Mythos, theme.Family);

        return new DungeonConfiguration(
            level,
            theme.Mythos,
            theme.Family,
            DungeonSize.Small,
            DungeonBalance.Balanced);
    }

    private DungeonConfiguration? CreateCustomConfiguration(int level)
    {
        _logger.LogDebug(
            "Creating custom dungeon configuration at level {DungeonLevel}.",
            level);

        var themes = GetEligibleThemes(level);

        if (themes.Count == 0)
        {
            DisplayNoEligibleThemes(level);
            return null;
        }

        var theme = _inputManager.Selector(
            themes,
            t => t.DisplayName,
            "Select the dungeon theme");

        if (theme == null)
        {
            _logger.LogDebug("Custom dungeon theme selection cancelled.");
            return null;
        }

        _logger.LogTrace(
            "Selected custom dungeon theme. Mythos: {Mythos}, Creature family: {CreatureFamily}",
            theme.Mythos, theme.Family);

        var size = _inputManager.GetEnumChoice<DungeonSize>(
            "What size dungeon would you like to challenge?");

        var balance = _inputManager.GetEnumChoice<DungeonBalance>(
            "How would you like your dungeon balanced?");

        _logger.LogDebug(
            "Created custom dungeon configuration. Level: {DungeonLevel}, Size: {DungeonSize}, Balance: {DungeonBalance}, Mythos: {Mythos}, Creature family: {CreatureFamily}",
            level, size, balance, theme.Mythos, theme.Family);

        return new DungeonConfiguration(
            level,
            theme.Mythos,
            theme.Family,
            size,
            balance);
    }

    private List<DungeonTheme> GetEligibleThemes(int level)
    {
        var eligibleMythos = _dungeonFactory.GetEligibleDungeonMythos(level);
        var eligibleFamilies = _dungeonFactory.GetEligibleDungeonFamilies(level);

        _logger.LogTrace(
            "Retrieved eligible dungeon themes for level {DungeonLevel}. Mythos count: {MythosCount}, Creature family count: {FamilyCount}",
            level, eligibleMythos.Count, eligibleFamilies.Count);

        return
        [
            .. eligibleMythos
                .Distinct()
                .OrderBy(m => m)
                .Select(m => new DungeonTheme(m, null)),

            .. eligibleFamilies
                .Distinct()
                .OrderBy(f => f)
                .Select(f => new DungeonTheme(null, f))
        ];
    }

    private void DisplayNoEligibleThemes(int level)
    {
        _logger.LogWarning(
            "No eligible dungeon themes are available for level {DungeonLevel}.",
            level);

        _outputManager.WriteLine(
            $"No dungeon themes are currently available at level {level}.",
            ConsoleColor.Yellow);
    }

    private bool ConfirmDungeonConfiguration(DungeonConfiguration configuration)
    {
        _outputManager.WriteLine("\n=== Final Configuration ===", ConsoleColor.Cyan);

        _outputManager.WriteLine($"Level: {configuration.Level}");
        _outputManager.WriteLine($"Size: {configuration.Size}");
        _outputManager.WriteLine($"Balance: {configuration.Balance}");
        _outputManager.WriteLine($"Combat rooms: {(int)configuration.Size}");

        if (configuration.Mythos.HasValue)
            _outputManager.WriteLine($"Mythos: {configuration.Mythos.Value}");

        if (configuration.Family.HasValue)
            _outputManager.WriteLine($"Creature Family: {configuration.Family.Value}");

        _outputManager.WriteLine("\n1. Proceed into the dungeon", ConsoleColor.Yellow);
        _outputManager.WriteLine("0. Return to Main Menu", ConsoleColor.Yellow);

        var confirmed = _inputManager.ReadMenuChoice(1, allowBack: true) == 1;

        _logger.LogTrace(
            "Dungeon configuration confirmation result: {Confirmed}",
            confirmed);

        return confirmed;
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