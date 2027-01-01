using ConsoleGame.GameDao;
using ConsoleGame.Managers;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NReco.Logging.File;
using ConsoleGame.Menus;
using ConsoleGame.Factories;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.DungeonHelpers;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Interfaces;

namespace ConsoleGame;

public static class Startup
{
    public static string CreateSessionLogPath()
    {
        return Path.Combine(AppContext.BaseDirectory, "Logs", $"log_{DateTime.Now:yyyyMMdd-HHmmss-fff}.txt");
    }

    // Keep the existing entry point for diagnostic callers.
    public static void ConfigureServices(IServiceCollection services) => ConfigureServices(services, null, enableConsoleLogging: true);

    public static void ConfigureServices(IServiceCollection services, string? sessionLogFileName, bool enableConsoleLogging)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Build configuration.
        var configuration = DatabaseConfiguration.GetConfiguration();

        var fileLoggerOptions = new FileLoggerOptions();
        configuration.GetSection("Logging:File").Bind(fileLoggerOptions);

        var logFileName = sessionLogFileName ?? CreateSessionLogPath();
        var logDirectory = Path.GetDirectoryName(logFileName) ?? throw new InvalidOperationException("The log directory could not be determined.");
        Directory.CreateDirectory(logDirectory);

        services.AddLogging(loggingBuilder =>
        {
            loggingBuilder.ClearProviders();
            loggingBuilder.AddConfiguration(configuration.GetSection("Logging"));

            // Normal gameplay uses player-facing console messages, not raw logger output.
            if (enableConsoleLogging)
                loggingBuilder.AddConsole();

            // Let dependency injection own and dispose the file logger provider.
            loggingBuilder.Services.AddSingleton<ILoggerProvider>(_ => new FileLoggerProvider(logFileName, fileLoggerOptions));
        });

        // Register DbContext with dependency injection
        var connectionString = configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("The required connection string 'DefaultConnection' is missing or empty.");
        }

        services.AddDbContext<GameContext>(options =>
        {
            DatabaseConfiguration.ConfigureDbContextOptions(options, connectionString);
        });

        services.AddScoped<IRoomDao, RoomDao>();
        services.AddScoped<IPlayerDao, PlayerDao>();
        services.AddScoped<IItemDao, ItemDao>();
        services.AddScoped<IInventoryDao, InventoryDao>();
        services.AddScoped<IArchetypeDao, ArchetypeDao>();
        services.AddScoped<IMonsterDao, MonsterDao>();
        services.AddScoped<ISkillDao, SkillDao>();
        services.AddScoped<IRuneDao, RuneDao>();
        services.AddScoped<IIngredientDao, IngredientDao>();
        services.AddScoped<IRecipeDao, RecipeDao>();
        services.AddScoped<IMonsterDropDao, MonsterDropDao>();

        services.AddTransient<GameEngine>();
        services.AddTransient<AdminMenu>();

        services.AddTransient<InventoryMenu>();
        services.AddTransient<InventoryManagement>();
        services.AddTransient<ItemManagement>();

        services.AddTransient<PlayerMenu>();
        services.AddTransient<PlayerManagement>();

        services.AddTransient<RoomMenu>();
        services.AddTransient<IMapManager, MapManager>();
        services.AddTransient<IMapHelper, MapHelper>();
        services.AddTransient<RoomManagement>();
        services.AddTransient<RoomConnectionManagement>();

        services.AddTransient<MonsterMenu>();
        services.AddTransient<MonsterManagement>();

        services.AddTransient<SkillMenu>();
        services.AddTransient<SkillManagement>();

        services.AddTransient<ArchetypeMenu>();
        services.AddTransient<ArchetypeManagement>();

        services.AddTransient<ICraftingHelper, CraftingHelper>();
        services.AddTransient<RecipeMenu>();

        services.AddTransient<IFloorFactory, FloorFactory>();
        services.AddTransient<IDungeonFactory, DungeonFactory>();
        services.AddTransient<IMonsterFactory, MonsterFactory>();
        services.AddTransient<IMonsterSkillAssignmentService, MonsterSkillAssignmentService>();
        services.AddTransient<IItemFactory, ItemFactory>();
        services.AddTransient<IMapFactory, MapFactory>();
        services.AddSingleton<IRandomProvider, RandomProvider>();
        
        services.AddTransient<IAdventureService, AdventureService>();
        services.AddTransient<IDungeonService, DungeonService>();
        // Handles player leveling, automatic loot, and floor transitions.
        services.AddTransient<FloorProgressionService>();
        // Handles monster treasure collection and monster cleanup.
        services.AddTransient<ILootService, LootService>();
        // Handles saving campaign progress when a campaign ends.
        services.AddTransient<CampaignService>();
        services.AddTransient<IRoomNavigationService, RoomNavigationService>();

        // Handles gameplay crafting mechanisms
        services.AddScoped<ICraftingService, CraftingService>();

        services.AddSingleton(new MonsterScalingOptions(ArchetypeWeight: 0.50M));

        services.AddScoped<IMonsterScalingProfileService, MonsterScalingProfileService>();

        services.AddTransient<CombatDisplayHelper>();
        services.AddTransient<CombatActionDisplayHelper>();
        services.AddTransient<CombatMenuDisplayHelper>();
        services.AddTransient<CombatTurnScheduler>();
        services.AddTransient<CombatRoundCoordinator>();
        services.AddTransient<CombatSkillHelper>();
        services.AddTransient<CombatItemHelper>();
        services.AddTransient<CombatConsumableHelper>();
        services.AddTransient<ICombatHelper, CombatHelper>();

        services.AddTransient<IMerchantHelper, MerchantHelper>();
        services.AddTransient<IEquipmentHelper, EquipmentHelper>();
        services.AddTransient<ILootHelper, LootHelper>();
        services.AddTransient<IPlayerHelper, PlayerHelper>();
        services.AddTransient<IDungeonConfigurationHelper, DungeonConfigurationHelper>();
        services.AddTransient<IRoomNavigationHelper, RoomNavigationHelper>();

        services.AddSingleton<IIoManager, IoManager>();
        services.AddSingleton<IInputManager, InputManager>();
        services.AddSingleton<IOutputManager, OutputManager>();
        services.AddSingleton<IConsoleTerminal, ConsoleTerminal>();
        services.AddSingleton<IMonsterSkillSelector, MonsterSkillSelector>();
    }

    /// <summary>
    /// Records an application lifecycle failure when regular logging cannot be relied on.
    /// Never writes raw exception messages, exception data, or inner-exception messages.
    /// </summary>
    public static bool TryWriteLifecycleFailure(string? sessionLogFileName, string phase, Exception exception)
    {
        try
        {
            var logFileName = sessionLogFileName ?? CreateSessionLogPath();

            var logDirectory = Path.GetDirectoryName(logFileName)
                               ?? throw new InvalidOperationException("The log directory could not be determined.");

            Directory.CreateDirectory(logDirectory);

            // Only record safe diagnostic metadata. Raw exception messages can
            // contain configuration values, connection details, or credentials.
            var entry = $"{DateTimeOffset.Now:O} [Critical] ConsoleGame.Program: {phase} failed. Exception type: {exception.GetType().FullName}, HResult: 0x{exception.HResult:X8}{Environment.NewLine}";

            if (!string.IsNullOrWhiteSpace(exception.StackTrace))
                entry += exception.StackTrace + Environment.NewLine;

            try
            {
                // Append to this game session's existing log, if available.
                File.AppendAllText(logFileName, entry);
                return true;
            }
            catch (IOException)
            {
                // A partially initialized or failed logger may still hold the file.
                // Use a companion file without disturbing the original session log.
                var fallbackLogFileName = Path.ChangeExtension(logFileName, ".failure.txt");
                File.AppendAllText(fallbackLogFileName, entry);
                return true;
            }
        }
        catch (Exception)
        {
            // Last-resort logging must never hide the original application failure.
            // The caller will tell the player the log could not be written.
            return false;
        }
    }
}