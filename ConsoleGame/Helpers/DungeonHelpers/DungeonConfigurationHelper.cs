using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
namespace ConsoleGame.Helpers.DungeonHelpers;

public class DungeonConfigurationHelper(IInputManager inputManager, IOutputManager outputManager, IDungeonFactory dungeonFactory, ILogger<DungeonConfigurationHelper> logger) : IDungeonConfigurationHelper
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IDungeonFactory _dungeonFactory = dungeonFactory ?? throw new ArgumentNullException(nameof(dungeonFactory));
    private readonly ILogger<DungeonConfigurationHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    
    public DungeonConfiguration? EstablishDungeonConfiguration(IPlayer player)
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

    public bool ConfirmDungeonConfiguration(DungeonConfiguration configuration)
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
}