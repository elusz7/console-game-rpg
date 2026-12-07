using ConsoleGame.GameDao;
using ConsoleGame.Managers;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NReco.Logging.File;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Menus;
using ConsoleGame.Factories;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;

namespace ConsoleGame;

public static class Startup
{
    public static void ConfigureServices(IServiceCollection services)
    {
        // Build configuration
        var configuration = ConfigurationHelper.GetConfiguration();

        var fileLoggerOptions = new FileLoggerOptions();
        configuration.GetSection("Logging:File").Bind(fileLoggerOptions);

        var logDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Logs");

        Directory.CreateDirectory(logDirectory);

        var logFileName = Path.Combine(
            logDirectory,
            "log.txt");

        services.AddLogging(loggingBuilder =>
        {
            loggingBuilder.ClearProviders();

            loggingBuilder.AddConfiguration(
                configuration.GetSection("Logging"));

            loggingBuilder.AddConsole();

            loggingBuilder.AddProvider(
                new FileLoggerProvider(
                    logFileName,
                    fileLoggerOptions));
        });

        // Register DbContext with dependency injection
        var connectionString = configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("The required connection string 'DefaultConnection' is missing or empty.");
        }

        services.AddDbContext<GameContext>(options =>
        {
            ConfigurationHelper.ConfigureDbContextOptions(options, connectionString);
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
        services.AddTransient<StartMenu>();
        services.AddTransient<AdminMenu>();

        services.AddTransient<InventoryMenu>();
        services.AddTransient<InventoryManagement>();
        services.AddTransient<ItemManagement>();
        services.AddTransient<ItemDisplay>();

        services.AddTransient<PlayerMenu>();
        services.AddTransient<PlayerDisplay>();
        services.AddTransient<PlayerManagement>();

        services.AddTransient<RoomMenu>();
        services.AddTransient<RoomDisplay>();
        services.AddTransient<IMapManager, MapManager>();
        services.AddTransient<IMapHelper, MapHelper>();
        services.AddTransient<RoomManagement>();
        services.AddTransient<RoomConnectionManagement>();

        services.AddTransient<MonsterMenu>();
        services.AddTransient<MonsterDisplay>();
        services.AddTransient<MonsterManagement>();

        services.AddTransient<SkillMenu>();
        services.AddTransient<SkillDisplay>();
        services.AddTransient<SkillManagement>();

        services.AddTransient<ArchetypeMenu>();
        services.AddTransient<ArchetypeDisplay>();
        services.AddTransient<ArchetypeManagement>();
        
        services.AddTransient<CraftMenu>();
        services.AddTransient<RecipeMenu>();

        services.AddTransient<IFloorFactory, FloorFactory>();
        services.AddTransient<IMonsterFactory, MonsterFactory>();
        services.AddTransient<IItemFactory, ItemFactory>();
        services.AddTransient<IMapFactory, MapFactory>();
        services.AddSingleton<IRandomProvider, RandomProvider>();

        services.AddTransient<AdventureService>();
        // Handles player leveling, automatic loot, and floor transitions.
        services.AddTransient<FloorProgressionService>();
        // Handles monster treasure collection and monster cleanup.
        services.AddTransient<ILootService, LootService>();
        // Handles saving campaign progress when a campaign ends.
        services.AddTransient<CampaignService>();
        services.AddTransient<IRoomNavigationService, RoomNavigationService>();
        
        // Handles gameplay crafting mechanisms
        services.AddScoped<ICraftingService, CraftingService>();
        // Handles commits to the database
        services.AddScoped<ITransactionManager, TransactionManager>();

        services.AddTransient<CombatDisplayHelper>();
        services.AddTransient<CombatActionDisplayHelper>();
        services.AddTransient<CombatMenuDisplayHelper>();
        services.AddTransient<CombatTurnScheduler>();
        services.AddTransient<CombatRoundCoordinator>();
        services.AddTransient<CombatSkillHelper>();
        services.AddTransient<CombatItemHelper>();
        services.AddTransient<CombatConsumableHelper>();
        services.AddTransient<CombatHelper>();
        
        services.AddTransient<MerchantHelper>();
        services.AddTransient<EquipmentHelper>();
        services.AddTransient<PlayerHelper>();

        services.AddSingleton<IInputManager, InputManager>();
        services.AddSingleton<IOutputManager, OutputManager>();
        services.AddSingleton<IMonsterSkillSelector, MonsterSkillSelector>();
    }
}