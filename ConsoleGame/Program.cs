using System.Globalization;
using ConsoleGame.Diagnostics;
using ConsoleGame.Diagnostics.Caching;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Random;
using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Menus;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGame.Services;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ConsoleGame;

public static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 0 || (args.Length == 1 && args[0].Equals("game", StringComparison.OrdinalIgnoreCase)))
            return GameMain();

        if (args.Length > 0 && args[0].Equals("admin", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length != 1)
            {
                Console.Error.WriteLine("The admin command does not accept additional arguments.");
                return 2;
            }

            return GameMain(openAdministration: true);
        }

        if (args is ["--help" or "-h" or "help"])
        {
            PrintHelp();
            return 0;
        }

        DiagnosticOptions options;
        try
        {
            options = DiagnosticOptions.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine("Use --help for available commands and options.");
            return 2;
        }

        try
        {
            using var services = BuildServices(false, options.ScalingWeight, options.Deterministic,
                options.RandomMode == DiagnosticRandomMode.Isolated && options.Selected.Any(n => !IsEndurance(n)),
                enableDiagnosticCaching: true,
                enableMonsterTemplateCaching: options.Selected.All(n => n == "survival"));
            new DiagnosticRunner(services, options).Run();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static int GameMain(bool openAdministration = false)
    {
        string? logFileName = null;
        var phase = "Log path initialization";

        try
        {
            logFileName = Startup.CreateSessionLogPath();

            phase = "Service configuration";
            var services = new ServiceCollection();
            Startup.ConfigureServices(services, logFileName, enableConsoleLogging: false);

            phase = "Service provider construction";
            using var serviceProvider = services.BuildServiceProvider(
                new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

            phase = "Game scope creation";
            using var scope = serviceProvider.CreateScope();

            phase = "Game engine initialization";
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<GameEngine>>();
            var gameEngine = scope.ServiceProvider.GetRequiredService<GameEngine>();

            Action run = gameEngine.Run;

            if (openAdministration)
            {
                phase = "Administration menu initialization";
                var adminMenu = scope.ServiceProvider.GetRequiredService<AdminMenu>();

                run = () =>
                {
                    adminMenu.AdminMainMenu();
                    gameEngine.Run();
                };
            }

            phase = openAdministration ? "Administration and game execution" : "Game execution";

            var exitCode = GameExecution.Run(run, logger);

            phase = "Application shutdown";
            return exitCode;
        }
        catch (Exception ex)
        {
            // The application logger may not exist yet or may already be disposed.
            // Never print raw exceptions to the player's console.
            var logged = Startup.TryWriteLifecycleFailure(logFileName, phase, ex);

            Console.Error.WriteLine(logged
                ? "The application encountered an unexpected error. Please check the application logs."
                : "The application encountered an unexpected error. The application log could not be written.");

            return 1;
        }
    }

    private static ServiceProvider BuildServices(bool enableLogging = true, decimal? scalingWeight = null,
        bool deterministic = false, bool allowUnscopedFallback = false, bool enableDiagnosticCaching = false,
        bool enableMonsterTemplateCaching = false)
    {
        var services = new ServiceCollection();
        Startup.ConfigureServices(services);

        // Diagnostic-only override; the normal game still uses Startup's configuration.
        if (scalingWeight.HasValue)
        {
            services.RemoveAll<MonsterScalingOptions>();
            services.AddSingleton(new MonsterScalingOptions(ArchetypeWeight: scalingWeight.Value));
        }

        if (!enableLogging)
            services.AddLogging(logging => logging.ClearProviders());

        if (deterministic)
        {
            services.RemoveAll<IRandomProvider>();
            services.AddSingleton<DiagnosticRandomContext>();
            services.AddSingleton<IRandomProvider>(sp =>
                new DiagnosticRandomProvider(sp.GetRequiredService<DiagnosticRandomContext>(), allowUnscopedFallback));
        }

        if (enableDiagnosticCaching)
        {
            services.AddSingleton<DiagnosticReferenceDataCache>();

            services.RemoveAll<ISkillDao>();
            services.AddScoped<SkillDao>();
            services.AddScoped<ISkillDao, DiagnosticSkillDao>();

            if (enableMonsterTemplateCaching)
            {
                services.RemoveAll<IMonsterDao>();
                services.AddScoped<MonsterDao>();
                services.AddScoped<IMonsterDao, DiagnosticMonsterDao>();
            }
        }

        return services.BuildServiceProvider(new ServiceProviderOptions
            { ValidateScopes = true, ValidateOnBuild = true });
    }

    private enum DiagnosticMode
    {
        Smoke,
        Quick,
        Standard,
        Thorough
    }

    private static readonly string[] DiagnosticNames =
    [
        "seed", "floor", "combat-stat", "equipment", "monster", "consumable", "durability",
        "merchant", "loot", "ingredient", "skill", "elemental", "rune", "boss", "encounter", "survival",
        "focused", "benchmark", "adaptive"
    ];

    private static bool IsEndurance(string name) => name is "benchmark" or "adaptive" or "focused";

    private static bool SupportsSharedWorld(string name) =>
        IsEndurance(name) || name is "boss" or "encounter" or "survival" or "combat-stat" or "skill";

    private static readonly Dictionary<string, string[]> Presets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["normalization"] = ["boss", "adaptive"],
        ["balance"] = ["boss", "adaptive"],
        ["acceptance"] = ["boss", "encounter", "survival", "adaptive"],
        ["smoke"] = ["boss", "encounter", "survival", "adaptive"],
        ["combat-regression"] = ["encounter", "boss", "survival", "benchmark", "adaptive"],
        ["shared-regression"] = ["combat-stat", "skill", "boss", "encounter", "survival", "benchmark", "adaptive"],
        ["structural"] = ["seed", "floor"],
        ["stats"] = ["combat-stat", "equipment", "monster", "consumable", "durability"],
        ["economy"] = ["merchant", "loot", "ingredient"],
        ["mechanics"] = ["skill", "elemental", "rune"],
        ["integration"] = [.. DiagnosticNames.Where(n => n != "focused")],
        ["comprehensive"] = [.. DiagnosticNames],
        ["all"] = [.. DiagnosticNames.Where(n => n != "focused")]
    };

    private sealed class DiagnosticOptions
    {
        public HashSet<string> Selected { get; } = new(StringComparer.OrdinalIgnoreCase);
        public DiagnosticMode Mode { get; private set; } = DiagnosticMode.Quick;
        public bool UseBaseline { get; private set; } = true;
        public bool CombatSpecified { get; private set; }
        public SurvivalDiagnosticMode SurvivalMode { get; private set; } = SurvivalDiagnosticMode.Baseline;
        public int CampaignLevel { get; private set; } = 20;
        public int AdventureLevel { get; private set; } = 30;
        public int Seed { get; private set; } = 42;
        public int? IterationOverride { get; private set; }
        public decimal? ScalingWeight { get; private set; }
        public CombatDecisionPolicy? Decision { get; private set; }
        public bool BothDecisions { get; private set; }
        public CombatPolicy[] CombatPolicies { get; private set; } = [CombatPolicy.Skills];
        public bool IncludeSynthetic { get; private set; }
        public bool IncludeAdventure { get; private set; }
        public bool AdventureOnly { get; private set; }
        public bool TraceCombat { get; private set; }
        public bool Profile { get; private set; }
        public bool Deterministic { get; private set; }
        public DiagnosticRandomMode RandomMode { get; private set; } = DiagnosticRandomMode.Isolated;
        public string[]? ArchetypeNames { get; private set; }
        public bool ReportProgressionDetails { get; private set; } = true;
        public string OutputRoot { get; private set; } = Path.Combine(AppContext.BaseDirectory, "Diagnostics");
        public string? GroupBy { get; private set; }

        public AdaptivePurchasingStrategy PurchasingStrategy { get; private set; } =
            AdaptivePurchasingStrategy.ReserveFirst;

        public static DiagnosticOptions Parse(string[] args)
        {
            if (!args[0].Equals("diagnostics", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Unknown command '{args[0]}'. Expected game, admin or diagnostics.");

            var options = new DiagnosticOptions();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool smokePreset = false,
                balancePreset = false,
                acceptancePreset = false,
                integrationPreset = false,
                comparisonPreset = false;

            for (var i = 1; i < args.Length; i++)
            {
                var token = args[i].ToLowerInvariant();
                if (!token.StartsWith("--", StringComparison.Ordinal))
                {
                    foreach (var name in token.Split(',',
                                 StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (Presets.TryGetValue(name, out var preset))
                        {
                            options.Selected.UnionWith(preset);
                            smokePreset |= name == "smoke";
                            balancePreset |= name == "balance";
                            acceptancePreset |= name == "acceptance";
                            integrationPreset |= name == "integration";
                            comparisonPreset |= name is "combat-regression" or "comprehensive";
                        }
                        else if (DiagnosticNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                            options.Selected.Add(name);
                        else
                            throw new ArgumentException($"Unknown diagnostic or preset '{name}'.");
                    }

                    continue;
                }

                if (!seen.Add(token)) throw new ArgumentException($"Duplicate option '{token}'.");

                string ReadValue()
                {
                    if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                        throw new ArgumentException($"Missing value for {token}.");
                    return args[++i];
                }

                switch (token)
                {
                    case "--mode": options.Mode = ParseEnum<DiagnosticMode>(ReadValue(), token); break;
                    case "--survival-mode":
                        options.SurvivalMode = ParseEnum<SurvivalDiagnosticMode>(ReadValue(), token); break;
                    case "--campaign-level": options.CampaignLevel = ParseInt(ReadValue(), token, 1, 20); break;
                    case "--adventure-level": options.AdventureLevel = ParseInt(ReadValue(), token, 1, 30); break;
                    case "--seed": options.Seed = ParseInt(ReadValue(), token, int.MinValue, int.MaxValue); break;
                    case "--iterations":
                        options.IterationOverride = ParseInt(ReadValue(), token, 1, int.MaxValue); break;
                    case "--scaling-weight":
                        if (!decimal.TryParse(ReadValue(), NumberStyles.Float, CultureInfo.InvariantCulture,
                                out var weight) || weight < 0M || weight > 1M)
                            throw new ArgumentException("--scaling-weight must be between 0 and 1 inclusive.");
                        options.ScalingWeight = weight;
                        break;
                    case "--decision":
                        var decision = ReadValue();
                        options.BothDecisions = decision.Equals("both", StringComparison.OrdinalIgnoreCase);
                        options.Decision = options.BothDecisions
                            ? null
                            : ParseEnum<CombatDecisionPolicy>(decision, token);
                        break;
                    case "--configuration":
                        options.UseBaseline = ReadValue().ToLowerInvariant() switch
                        {
                            "baseline" => true,
                            "comprehensive" => false,
                            _ => throw new ArgumentException("--configuration must be baseline or comprehensive.")
                        };
                        break;
                    case "--combat":
                        options.CombatSpecified = true;
                        options.CombatPolicies = ReadValue().ToLowerInvariant() switch
                        {
                            "basiconly" => [CombatPolicy.BasicOnly],
                            "basic" => [CombatPolicy.Basic],
                            "skills" => [CombatPolicy.Skills],
                            "both" => [CombatPolicy.Basic, CombatPolicy.Skills],
                            "all" => [CombatPolicy.BasicOnly, CombatPolicy.Basic, CombatPolicy.Skills],
                            _ => throw new ArgumentException("--combat must be basiconly, basic, skills, both or all.")
                        };
                        break;
                    case "--archetypes":
                        options.ArchetypeNames = ReadValue()
                            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToArray();

                        if (options.ArchetypeNames.Length == 0)
                            throw new ArgumentException("--archetypes requires at least one archetype name.");

                        break;
                    case "--include-synthetic": options.IncludeSynthetic = true; break;
                    case "--include-adventure": options.IncludeAdventure = true; break;
                    case "--adventure-only": options.AdventureOnly = true; break;
                    case "--trace-combat": options.TraceCombat = true; break;
                    case "--profile": options.Profile = true; break;
                    case "--deterministic": options.Deterministic = true; break;
                    case "--random-mode":
                        options.RandomMode = ReadValue().ToLowerInvariant() switch
                        {
                            "isolated" => DiagnosticRandomMode.Isolated,
                            "sharedworld" or "shared-world" => DiagnosticRandomMode.SharedWorld,
                            _ => throw new ArgumentException("--random-mode must be isolated or sharedworld.")
                        };
                        break;
                    case "--summary-only": options.ReportProgressionDetails = false; break;
                    case "--output": options.OutputRoot = Path.GetFullPath(ReadValue()); break;
                    case "--groupby": options.GroupBy = ParseGroupName(ReadValue()); break;
                    case "--purchasing-strategy":
                        options.PurchasingStrategy = ReadValue().ToLowerInvariant() switch
                        {
                            "reservefirst" or "reserve-first" => AdaptivePurchasingStrategy.ReserveFirst,
                            "equipmentfocused" or "equipment-focused" => AdaptivePurchasingStrategy.EquipmentFocused,
                            _ => throw new ArgumentException(
                                "--purchasing-strategy must be reservefirst or equipmentfocused.")
                        };
                        break;
                    default: throw new ArgumentException($"Unknown option '{token}'.");
                }
            }

            if (options.Selected.Count == 0) throw new ArgumentException("Select at least one diagnostic or preset.");
            if (seen.Contains("--random-mode") && !options.Deterministic)
                throw new ArgumentException("--random-mode requires --deterministic.");
            if (options.RandomMode == DiagnosticRandomMode.SharedWorld)
            {
                var unsupported = DiagnosticNames.Where(n => options.Selected.Contains(n) && !SupportsSharedWorld(n))
                    .ToArray();
                if (unsupported.Length != 0)
                    throw new ArgumentException(
                        $"Shared-world mode does not support: {string.Join(", ", unsupported)}. Select shared-regression or supported individual diagnostics.");
            }
            else if (options.Deterministic && !options.Selected.Any(IsEndurance))
                throw new ArgumentException(
                    "Isolated deterministic mode requires benchmark, adaptive or focused. For other supported diagnostics use --random-mode sharedworld.");

            if (options.IncludeSynthetic && !options.Selected.Contains("encounter"))
                throw new ArgumentException("--include-synthetic requires the encounter diagnostic.");
            if (seen.Contains("--purchasing-strategy") && !options.Selected.Contains("adaptive"))
                throw new ArgumentException("--purchasing-strategy requires the adaptive diagnostic.");
            var baselinePreset = smokePreset || balancePreset || acceptancePreset || integrationPreset;
            if ((smokePreset ? 1 : 0) + (balancePreset ? 1 : 0) + (acceptancePreset ? 1 : 0) +
                (integrationPreset ? 1 : 0) > 1 ||
                (baselinePreset && comparisonPreset))
                throw new ArgumentException(
                    "Select only one workload preset; run baseline and comparison presets separately.");

            if (comparisonPreset)
            {
                if (!seen.Contains("--configuration")) options.UseBaseline = false;
                if (!seen.Contains("--decision")) options.BothDecisions = true;
                if (!seen.Contains("--combat")) options.CombatPolicies = [CombatPolicy.Basic, CombatPolicy.Skills];
                if (!seen.Contains("--survival-mode")) options.SurvivalMode = SurvivalDiagnosticMode.Comprehensive;
            }

            if (baselinePreset)
            {
                if (!options.UseBaseline || options.BothDecisions ||
                    (options.Decision.HasValue && options.Decision != CombatDecisionPolicy.ThreatAware) ||
                    !options.CombatPolicies.SequenceEqual(new[] { CombatPolicy.Skills }) ||
                    options.SurvivalMode != SurvivalDiagnosticMode.Baseline)
                    throw new ArgumentException(
                        "Baseline presets require baseline configuration, ThreatAware, Skills and Baseline survival. Select individual diagnostics for comparisons.");

                if (!seen.Contains("--mode"))
                    options.Mode = smokePreset || integrationPreset ? DiagnosticMode.Smoke :
                        acceptancePreset ? DiagnosticMode.Standard : DiagnosticMode.Quick;
                if ((smokePreset || integrationPreset) && options.Mode != DiagnosticMode.Smoke)
                    throw new ArgumentException(
                        "Smoke and integration presets require Smoke mode. Use all for larger runs.");
            }

            if (options.CombatPolicies.Contains(CombatPolicy.BasicOnly) &&
                (options.Selected.Contains("boss") || options.Selected.Contains("encounter")))
                throw new ArgumentException(
                    "Boss and encounter configurations support Basic and Skills only. Run BasicOnly separately with survival, benchmark, adaptive or focused.");

            if (options.IncludeAdventure && options.AdventureOnly)
                throw new ArgumentException("Choose either --include-adventure or --adventure-only, not both.");

            if (options is { Mode: DiagnosticMode.Smoke, IterationOverride: > 1 })
                throw new ArgumentException("Smoke mode requires one iteration. Use --mode quick for a larger run.");
            return options;
        }

        private static string ParseGroupName(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 100 || !char.IsAsciiLetterOrDigit(value[0]) ||
                value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
                throw new ArgumentException(
                    "--groupby must be 1-100 characters, start with a letter or digit, and contain only ASCII letters, digits, hyphens or underscores.");

            var upper = value.ToUpperInvariant();
            if (upper is "CON" or "PRN" or "AUX" or "NUL" ||
                (upper.Length == 4 &&
                 (upper.StartsWith("COM", StringComparison.Ordinal) ||
                  upper.StartsWith("LPT", StringComparison.Ordinal)) && char.IsAsciiDigit(upper[3])))
                throw new ArgumentException("--groupby cannot be a reserved device name.");

            return value;
        }

        private static T ParseEnum<T>(string value, string option) where T : struct, Enum
        {
            if (!Enum.GetNames<T>().Any(n => n.Equals(value, StringComparison.OrdinalIgnoreCase)) ||
                !Enum.TryParse<T>(value, true, out var parsed))
                throw new ArgumentException($"{option} must be one of: {string.Join(", ", Enum.GetNames<T>())}.");
            return parsed;
        }

        private static int ParseInt(string value, string option, int minimum, int maximum)
        {
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ||
                result < minimum || result > maximum)
                throw new ArgumentException($"{option} must be an integer between {minimum} and {maximum}.");
            return result;
        }
    }

    private sealed class DiagnosticRunner
    {
        private readonly IServiceProvider _services;
        private readonly DiagnosticOptions _options;
        private readonly string _outputDirectory;
        private readonly string _scalingLabel;
        private readonly decimal _weight;
        private int _completed;

        public DiagnosticRunner(IServiceProvider services, DiagnosticOptions options)
        {
            _services = services;
            _options = options;
            _weight = services.GetRequiredService<MonsterScalingOptions>().ArchetypeWeight;
            _scalingLabel = $"Scaling{(_weight * 100).ToString("0.###############", CultureInfo.InvariantCulture)}";
            var directoryName = options.GroupBy ?? ("DiagnosticRun_" +
                                                    DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff",
                                                        CultureInfo.InvariantCulture) + "_" + Environment.ProcessId);
            _outputDirectory = Path.Combine(options.OutputRoot, directoryName);
        }

        private int CampaignLevel => _options.CampaignLevel;
        private int AdventureLevel => _options.AdventureLevel;
        private int Seed => _options.Seed;
        private DiagnosticRandomOptions RandomOptions => new(_options.Deterministic, Seed, _options.RandomMode);

        private DiagnosticRandomOptions SharedOptions =>
            RandomOptions.IsSharedWorld ? RandomOptions : new DiagnosticRandomOptions(false, Seed);

        private string ConfigurationLabel => _options.UseBaseline ? "Baseline" : "Comprehensive";

        private CombatDecisionPolicy[] Decisions() => _options.BothDecisions
            ? [CombatDecisionPolicy.Legacy, CombatDecisionPolicy.ThreatAware]
            : [_options.Decision ?? CombatDecisionPolicy.ThreatAware];

        private string CombatLabel => string.Join("-", _options.CombatPolicies);

        private int Iterations(int quick = 50, int standard = 100, int thorough = 1000) => _options.IterationOverride ??
            (_options.Mode switch
            {
                DiagnosticMode.Smoke => 1,
                DiagnosticMode.Quick => quick,
                DiagnosticMode.Standard => standard,
                DiagnosticMode.Thorough => thorough,
                _ => throw new ArgumentOutOfRangeException(nameof(_options.Mode))
            });

        public void Run()
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            Console.WriteLine($"Diagnostic mode: {_options.Mode}");
            Console.WriteLine($"Boss/encounter configuration: {ConfigurationLabel}");
            Console.WriteLine($"Decision policies: {string.Join(", ", Decisions())}");
            Console.WriteLine(
                $"Combat policies: {string.Join(", ", _options.CombatPolicies)} (focused uses its own controls unless --combat is supplied)");
            Console.WriteLine($"Survival mode: {_options.SurvivalMode}");
            Console.WriteLine(
                $"Iteration override: {_options.IterationOverride?.ToString(CultureInfo.InvariantCulture) ?? "Diagnostic-specific defaults"}");
            Console.WriteLine(
                $"Selected diagnostics: {string.Join(", ", DiagnosticNames.Where(_options.Selected.Contains))}");
            Console.WriteLine($"Maximum campaign level: {CampaignLevel}; adventure level: {AdventureLevel}");
            Console.WriteLine($"Selection seed (where supported): {Seed}");
            Console.WriteLine($"Random mode: {(_options.Deterministic ? _options.RandomMode.ToString() : "Legacy")}");
            if (_options.Deterministic && !RandomOptions.IsSharedWorld && _options.Selected.Any(n => !IsEndurance(n)))
                Console.WriteLine(
                    "Isolated mode applies only to Endurance; other selected diagnostics run in legacy mode.");
            Console.WriteLine($"Archetype-specific monster scaling: {_weight:P2}");
            Console.WriteLine($"Shared monster scaling: {1M - _weight:P2}");
            Console.WriteLine($"Output directory: {_outputDirectory}");
            if (_options.Profile) Console.WriteLine("Diagnostic profiling: enabled (separate reports).");

            foreach (var name in DiagnosticNames.Where(_options.Selected.Contains))
            {
                switch (name)
                {
                    case "seed":
                        RunDiagnostic("SeedDataIntegrity", 1, AdventureLevel,
                            p => SeedDataIntegrityDiagnostic.SeedDataIntegrityDiagnosticLoop(_services, AdventureLevel,
                                failOnErrors: true, progress: p)); break;
                    case "floor": RunFloorGeneration(); break;
                    case "combat-stat":
                        RunDiagnostic("CombatStatProgression", Iterations(thorough: 500), CampaignLevel,
                            p => CombatStatProgressionDiagnostic.CombatStatProgressionDiagnosticLoop(_services,
                                Iterations(thorough: 500), CampaignLevel, Seed, progress: p,
                                randomOptions: SharedOptions)); break;
                    case "equipment":
                        RunDiagnostic("EquipmentProgression", Iterations(), CampaignLevel,
                            p => EquipmentProgressionDiagnostic.EquipmentProgressionDiagnosticLoop(_services,
                                Iterations(), CampaignLevel, Seed, enchantBudgetPerFloor: null, progress: p)); break;
                    case "monster":
                        RunDiagnostic("MonsterProgression", Iterations(), CampaignLevel,
                            p => MonsterProgressionDiagnostic.MonsterProgressionDiagnosticLoop(_services, Iterations(),
                                CampaignLevel, Seed, progress: p)); break;
                    case "consumable":
                        RunDiagnostic("ConsumableProgression", Iterations(), CampaignLevel,
                            p => ConsumableProgressionDiagnostic.ConsumableProgressionDiagnosticLoop(_services,
                                Iterations(), CampaignLevel, Seed, progress: p)); break;
                    case "durability":
                        RunDiagnostic("DurabilityProgression", Iterations(5, 25, 100), AdventureLevel,
                            p => DurabilityProgressionDiagnostic.DurabilityProgressionDiagnosticLoop(_services,
                                Iterations(5, 25, 100), AdventureLevel, Seed, progress: p)); break;
                    case "merchant":
                        RunDiagnostic("MerchantProgression", Iterations(25, 50, 500), CampaignLevel,
                            p => MerchantProgressionDiagnostic.MerchantProgressionDiagnosticLoop(_services,
                                Iterations(25, 50, 500), CampaignLevel, Seed, maximumRefreshes: 3, repeatPurchases: 5,
                                progress: p)); break;
                    case "loot":
                        RunDiagnostic("LootProgression", Iterations(), CampaignLevel,
                            p => LootProgressionDiagnostic.LootProgressionDiagnosticLoop(_services, Iterations(),
                                CampaignLevel, Seed, progress: p)); break;
                    case "ingredient":
                        RunDiagnostic("IngredientEconomy", Iterations(), CampaignLevel,
                            p => IngredientEconomyDiagnostic.IngredientEconomyDiagnosticLoop(_services, Iterations(),
                                CampaignLevel, Seed, progress: p,
                                adaptiveOptions: new AdaptiveProgressionOptions(MaxCraftsPerOperation: 5))); break;
                    case "skill":
                        RunDiagnostic("SkillProgression", Iterations(5, 25, 100), AdventureLevel,
                            p => SkillProgressionDiagnostic.SkillProgressionDiagnosticLoop(_services,
                                Iterations(5, 25, 100), AdventureLevel, Seed, progress: p,
                                randomOptions: SharedOptions)); break;
                    case "elemental":
                        RunDiagnostic("ElementalCombat", Iterations(25, 100, 1000), CampaignLevel,
                            p => ElementalCombatDiagnostic.ElementalCombatDiagnosticLoop(_services,
                                Iterations(25, 100, 1000), CampaignLevel, Seed, progress: p)); break;
                    case "rune":
                        RunDiagnostic("RuneProgression", Iterations(thorough: 500), CampaignLevel,
                            p => RuneProgressionDiagnostic.RuneProgressionDiagnosticLoop(_services,
                                Iterations(thorough: 500), CampaignLevel, progress: p)); break;
                    case "encounter": RunEncounter(); break;
                    case "boss": RunBoss(); break;
                    case "survival": RunSurvival(); break;
                    case "focused": RunFocused(); break;
                    case "benchmark": RunBenchmark(); break;
                    case "adaptive": RunAdaptive(); break;
                }
            }

            timer.Stop();
            Console.WriteLine($"\nAll {_completed} diagnostic reports completed successfully.");
            Console.WriteLine($"Total execution time: {timer.Elapsed}");
        }

        private void RunDiagnostic(string name, int iterations, int maximumLevel, Action<Action<string>> diagnostic)
        {
            Directory.CreateDirectory(_outputDirectory);
            // Keep legacy and isolated filenames unchanged for existing regression comparisons.
            var randomLabel = RandomOptions.IsSharedWorld
                ? $"_SharedWorld_Seed{Seed.ToString(CultureInfo.InvariantCulture)}"
                : string.Empty;
            var reportName = $"{name}{randomLabel}_{iterations}Iterations_Level{maximumLevel}";
            var path = Path.Combine(_outputDirectory, reportName + ".txt");

            // Grouped runs share a directory; preserve reports from earlier invocations.
            if (_options.GroupBy != null)
            {
                for (var suffix = 2;
                     File.Exists(path) || File.Exists(Path.ChangeExtension(path, null) + "_Profile.txt");
                     suffix++)
                    path = Path.Combine(_outputDirectory, $"{reportName}_{suffix}.txt");
            }

            var originalOutput = Console.Out;
            Console.WriteLine($"\nStarting {name}: {iterations:N0} iterations, maximum level {maximumLevel}");
            Console.WriteLine($"Output file: {path}");
            using var profile = _options.Profile
                ? DiagnosticProfiler.BeginReport(Path.GetFileNameWithoutExtension(path))
                : null;
            _services.GetService<DiagnosticReferenceDataCache>()?.Clear();
            var timer = new System.Diagnostics.Stopwatch();
            var succeeded = false;
            try
            {
                {
                    using var file = new FileStream(path,
                        _options.GroupBy == null ? FileMode.Create : FileMode.CreateNew, FileAccess.Write,
                        FileShare.Read);
                    using var writer = new StreamWriter(profile == null ? (Stream)file : new ProfiledReportStream(file),
                        bufferSize: 64 * 1024);
                    writer.AutoFlush = false;
                    timer.Start();
                    try
                    {
                        Console.SetOut(writer);
                        Console.WriteLine($"Diagnostic started: {DateTime.Now}");
                        Console.WriteLine(
                            $"Run mode: {_options.Mode}; baseline boss/encounter configuration: {_options.UseBaseline}; scaling weight: {_weight.ToString("G29", CultureInfo.InvariantCulture)}");
                        if (RandomOptions.IsSharedWorld)
                            Console.WriteLine(
                                $"Random mode: SharedWorld; base seed: {Seed}; seed version: {DiagnosticSeedGenerator.SharedVersion}");
                        Console.WriteLine();
                        diagnostic(message =>
                        {
                            writer.Flush();
                            originalOutput.WriteLine(message);
                        });
                        timer.Stop();
                        Console.WriteLine($"\nDiagnostic completed: {DateTime.Now}");
                        Console.WriteLine($"Execution time: {timer.Elapsed}");
                        writer.Flush();
                    }
                    catch (Exception ex)
                    {
                        timer.Stop();

                        try
                        {
                            Console.WriteLine($"\nDiagnostic failed:\n{ex}");
                            Console.WriteLine($"Execution time before failure: {timer.Elapsed}");
                            writer.Flush();
                        }
                        catch (Exception reportException)
                        {
                            Console.Error.WriteLine(
                                $"Unable to write diagnostic failure details: {reportException.Message}");
                        }

                        throw;
                    }
                    finally
                    {
                        Console.SetOut(originalOutput);
                    }
                }
                succeeded = true;
                _completed++;
            }
            finally
            {
                if (profile != null)
                {
                    var profilePath = Path.ChangeExtension(path, null) + "_Profile.txt";
                    try
                    {
                        profile.Finish();
                        using var profileWriter = new StreamWriter(new FileStream(profilePath, FileMode.CreateNew,
                            FileAccess.Write, FileShare.Read));
                        profile.WriteReport(profileWriter, succeeded);
                        originalOutput.WriteLine($"Profiling results saved to: {profilePath}");
                    }
                    catch (Exception ex)
                    {
                        // A sidecar failure must not hide a simulation/validation failure.
                        Console.Error.WriteLine($"Unable to write diagnostic profile: {ex.Message}");
                    }
                }
            }

            Console.WriteLine($"{name} completed successfully. Execution time: {timer.Elapsed}");
            Console.WriteLine($"Results saved to: {path}");
        }

        private void RunFloorGeneration()
        {
            var iterations = Iterations(25);
            RunDiagnostic("FloorGeneration_Campaign", iterations, CampaignLevel,
                p => FloorGenerationDiagnostic.FloorGenerationDiagnosticLoop(_services, iterations, CampaignLevel,
                    AdventureMode.Campaign, progress: p));
            RunDiagnostic("FloorGeneration_Adventure", iterations, AdventureLevel,
                p => FloorGenerationDiagnostic.FloorGenerationDiagnosticLoop(_services, iterations, AdventureLevel,
                    AdventureMode.Adventure, progress: p));
            RunDiagnostic("FloorGeneration_Configured", iterations, AdventureLevel,
                p => FloorGenerationDiagnostic.FloorGenerationDiagnosticLoop(_services, iterations, AdventureLevel,
                    AdventureMode.Adventure, randomMap: false, progress: p));
        }

        private void RunBoss()
        {
            var iterations = Iterations(25, 100, 250);
            var template = _options.UseBaseline
                ? BossProgressionConfiguration.Baseline()
                : BossProgressionConfiguration.Comprehensive();
            var configuration = new BossProgressionConfiguration
            {
                GearProfiles = template.GearProfiles,
                CombatPolicies = _options.CombatPolicies,
                SupplyProfiles = template.SupplyProfiles,
                StartingConditions = template.StartingConditions
            };
            foreach (var decision in Decisions())
                RunDiagnostic($"BossProgression_{ConfigurationLabel}_{CombatLabel}_{decision}_{_scalingLabel}",
                    iterations, CampaignLevel,
                    p => BossProgressionDiagnostic.BossProgressionDiagnosticLoop(_services, iterations, CampaignLevel,
                        Seed, traceCombat: _options.TraceCombat, decisionPolicy: decision, progress: p,
                        configuration: configuration, randomOptions: SharedOptions));
        }

        private void RunEncounter()
        {
            var iterations = Iterations(5, 25, 100);
            var template = _options.UseBaseline
                ? EncounterDifficultyConfiguration.Baseline()
                : EncounterDifficultyConfiguration.Comprehensive();
            var configuration = new EncounterDifficultyConfiguration
            {
                GearProfiles = template.GearProfiles,
                CombatPolicies = _options.CombatPolicies,
                SupplyProfiles = template.SupplyProfiles,
                StartingConditions = template.StartingConditions
            };
            foreach (var decision in Decisions())
                RunDiagnostic(
                    $"EncounterDifficulty_Campaign_{ConfigurationLabel}_{CombatLabel}_{decision}_{_scalingLabel}{(_options.IncludeSynthetic ? "_Synthetic" : string.Empty)}",
                    iterations, CampaignLevel,
                    p => EncounterDifficultyDiagnostic.EncounterDifficultyDiagnosticLoop(_services, iterations,
                        CampaignLevel, Seed, includeSynthetic: _options.IncludeSynthetic,
                        traceCombat: _options.TraceCombat, decisionPolicy: decision, progress: p,
                        configuration: configuration, randomOptions: SharedOptions));
        }

        private void RunSurvival()
        {
            var iterations = Iterations(5, 25, 100);
            var level = _options.SurvivalMode == SurvivalDiagnosticMode.Comprehensive ? AdventureLevel : CampaignLevel;
            var template = CombatSurvivalConfiguration.Create(_options.SurvivalMode, level,
                smoke: _options.Mode == DiagnosticMode.Smoke);
            var configuration = new CombatSurvivalConfiguration
            {
                Mode = template.Mode,
                Levels = template.Levels,
                GearProfiles = template.GearProfiles,
                CombatPolicies = _options.CombatPolicies,
                RecoveryPolicies = template.RecoveryPolicies,
                ThreatLevels = template.ThreatLevels,
                BossLevels = template.BossLevels,
                KillLimits = template.KillLimits
            };
            foreach (var decision in Decisions())
                RunDiagnostic($"CombatSurvival_{_options.SurvivalMode}_{CombatLabel}_{decision}_{_scalingLabel}",
                    iterations, level,
                    p => CombatSurvivalDiagnostic.CombatSurvivalDiagnosticLoop(_services, iterations, level, Seed,
                        configuration, traceCombat: _options.TraceCombat, progress: p, decisionPolicy: decision,
                        randomOptions: SharedOptions));
        }

        private void RunFocused()
        {
            var iterations = Iterations(5, 25, 100);
            var level = Math.Min(9, CampaignLevel);
            foreach (var decision in Decisions())
            foreach (var progression in Enum.GetValues<EquipmentProgressionPolicy>())
            foreach (var policy in _options.CombatSpecified
                         ? _options.CombatPolicies
                         : new[] { CombatPolicy.BasicOnly, CombatPolicy.Basic })
                RunDiagnostic($"CombatEndurance_Campaign_Mage_{policy}_{decision}_{progression}_{_scalingLabel}",
                    iterations, level,
                    p => CombatEnduranceDiagnostic.CombatEnduranceDiagnosticLoop(_services, iterations, level,
                        traceCombat: _options.TraceCombat, decisionPolicy: decision, progressionPolicy: progression,
                        archetypeNames: ["Mage"], combatPolicies: [policy],
                        reportProgressionDetails: _options.ReportProgressionDetails, randomOptions: RandomOptions,
                        progress: p));
        }

        private void RunBenchmark()
        {
            var iterations = Iterations(25);
            AdventureMode[] modes = _options.AdventureOnly
                ? [AdventureMode.Adventure]
                : _options.IncludeAdventure
                    ? [AdventureMode.Campaign, AdventureMode.Adventure]
                    : [AdventureMode.Campaign];
            foreach (var mode in modes)
            {
                var level = mode == AdventureMode.Campaign ? CampaignLevel : AdventureLevel;
                foreach (var decision in Decisions())
                    RunDiagnostic($"CombatEndurance_{mode}_{CombatLabel}_{decision}_Benchmark_{_scalingLabel}",
                        iterations, level,
                        p => CombatEnduranceDiagnostic.CombatEnduranceDiagnosticLoop(_services, iterations, level,
                            _options.TraceCombat, mode, decisionPolicy: decision,
                            progressionPolicy: EquipmentProgressionPolicy.Benchmark,
                            combatPolicies: _options.CombatPolicies,
                            reportProgressionDetails: _options.ReportProgressionDetails, randomOptions: RandomOptions,
                            progress: p));
            }
        }

        private void RunAdaptive()
        {
            var iterations = Iterations(25, 50, 100);
            AdventureMode[] modes = _options.AdventureOnly
                ? [AdventureMode.Adventure]
                : _options.IncludeAdventure
                    ? [AdventureMode.Campaign, AdventureMode.Adventure]
                    : [AdventureMode.Campaign];

            var archetypeLabel = _options.ArchetypeNames is { Length: > 0 }
                ? "_" + string.Join("-", _options.ArchetypeNames)
                : string.Empty;

            foreach (var mode in modes)
            {
                var level = mode == AdventureMode.Campaign ? CampaignLevel : AdventureLevel;

                foreach (var decision in Decisions())
                foreach (var policy in _options.CombatPolicies)
                    RunDiagnostic(
                        $"CombatEndurance_{mode}{archetypeLabel}_{policy}_{decision}_Adaptive_{_options.PurchasingStrategy}_{_scalingLabel}",
                        iterations, level,
                        p => CombatEnduranceDiagnostic.CombatEnduranceDiagnosticLoop(
                            _services, iterations, level, _options.TraceCombat, mode,
                            decisionPolicy: decision,
                            progressionPolicy: EquipmentProgressionPolicy.Adaptive,
                            adaptiveOptions: new AdaptiveProgressionOptions
                                { PurchasingStrategy = _options.PurchasingStrategy },
                            archetypeNames: _options.ArchetypeNames,
                            combatPolicies: [policy],
                            reportProgressionDetails: _options.ReportProgressionDetails, randomOptions: RandomOptions,
                            progress: p));
            }
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
                          ConsoleGame

                          Commands:
                            game                         Run the normal game (also the no-argument default).
                            admin                        Open the administrative tools before entering the game.
                            diagnostics <names> [options] Run selected diagnostics or presets.
                            --help                       Display help without building services.

                          Select multiple names with spaces or commas. Duplicate selections run once.
                          Gameplay defaults: ThreatAware, Skills, baseline boss/encounter and Baseline survival.
                          Controlled diagnostics retain their own mechanics-specific sampling.

                          Presets:
                            integration         All regular diagnostic families, one iteration; sampled survival levels.
                            all                 All regular diagnostic families; Quick unless overridden.
                            smoke               Baseline Boss, Encounter, Survival and Adaptive; one iteration.
                            balance             Baseline Boss + Adaptive; Quick by default.
                            acceptance          Baseline Boss, Encounter, Survival and Adaptive; Standard by default.
                            normalization       Boss + Adaptive using gameplay defaults; change scaling weight explicitly.
                            combat-regression   Broad combat comparison, both decisions and Basic/Skills by default.
                            comprehensive       All families including focused; broad comparison defaults.
                            shared-regression   Combat Stat, Skill, Boss, Encounter, Survival, Benchmark and Adaptive.
                            structural          Seed and Floor generation.
                            stats               Combat stats, Equipment, Monster, Consumable, Durability.
                            economy             Merchant, Loot and Ingredient economy.
                            mechanics           Skill, Elemental and Rune progression.

                          Options:
                            --mode smoke|quick|standard|thorough  Workload size; default Quick.
                            --iterations N                      Override iterations (except seed integrity).
                            --campaign-level N                  1-20; default 20.
                            --adventure-level N                 1-30; default 30.
                            --seed N                            Selection seed where supported; default 42.
                            --scaling-weight N                  Archetype weight 0-1; default from Startup.
                            --decision legacy|threataware|both   Default ThreatAware.
                            --combat basiconly|basic|skills|both|all  Default Skills; both = Basic + Skills.
                            --configuration baseline|comprehensive  Boss and encounter scenario matrix.
                            --survival-mode MODE                Primary, Preparation, Attrition, Controls, Comprehensive, Baseline.
                            --purchasing-strategy STRATEGY      Adaptive only: reservefirst (default) or equipmentfocused.
                            --archetypes NAMES                  Comma-separated names for Adaptive endurance; defaults to all.
                            --include-synthetic                 Include synthetic encounters (Encounter only).
                            --include-adventure                 Include Adventure in Benchmark and Adaptive endurance.
                            --adventure-only                    Run only Adventure in Benchmark and Adaptive endurance.
                            --trace-combat                      Enable detailed combat tracing where supported.
                            --profile                           Write separate time and allocation profiles for all selected diagnostics.
                            --deterministic                     Enable deterministic execution for supported diagnostics.
                            --random-mode isolated|sharedworld  Requires --deterministic; isolated is default.
                                                                Isolated: Benchmark, Adaptive, Focused (v1).
                                                                SharedWorld: those plus Boss, Encounter, Survival, Combat Stat, Skill (v2).
                            --summary-only                      Disable endurance progression-detail reporting.
                            --output PATH                       Parent directory for report folders.
                            --groupby NAME                      Shared report folder; preserves prior reports.

                          BasicOnly is supported for survival and endurance controls, not boss or encounter.
                          Focused defaults to Mage, levels 1-9, BasicOnly/Basic, both progression policies.
                          Use --combat to override focused controls. Focused is excluded from all and integration.
                          Comprehensive survival uses adventure level; other survival modes use campaign level.
                          Smoke mode samples survival levels and uses reduced kill limits.
                          SharedWorld rejects unsupported diagnostics but supports scaling weights from 0.0 to 1.0.
                          SharedWorld aligns underlying world-generation events across archetypes.
                          Monster stats may differ according to the configured archetype scaling weight.
                          Scaling weight 0.0 provides normalized comparisons; 0.5 represents production scaling.
                          Omitting --scaling-weight preserves the configuration from Startup.
                          Combat Stat and Skill use their own common reference profiles.   
                          Mixed isolated runs preserve legacy execution for non-Endurance diagnostics.
                          SharedWorld reports include the mode and base seed in the filename.
                          Baseline presets require ThreatAware, Skills, baseline configuration and Baseline survival.

                          Examples (after dotnet run --project ConsoleGame -c Release --):
                            diagnostics integration --include-adventure --scaling-weight 0.5
                            diagnostics all --iterations 1 --include-adventure --groupby Integration_1
                            diagnostics balance --iterations 100 --scaling-weight 0.5
                            diagnostics survival --survival-mode attrition --iterations 10
                            diagnostics survival --survival-mode comprehensive --iterations 1 --combat skills
                            diagnostics encounter --configuration comprehensive --decision both --combat both --iterations 1
                            diagnostics focused --decision legacy --iterations 1
                            diagnostics combat-regression --iterations 1
                            diagnostics shared-regression --mode smoke --campaign-level 10 --adventure-level 10 --deterministic --random-mode sharedworld --scaling-weight 0.0
                            diagnostics adaptive --iterations 5 --include-adventure --deterministic --random-mode sharedworld --scaling-weight 0.0 --purchasing-strategy equipmentfocused
                            diagnostics shared-regression --mode smoke --campaign-level 10 --adventure-level 10 --deterministic --random-mode sharedworld --scaling-weight 0.5
                            diagnostics adaptive --iterations 100 --include-adventure --deterministic --random-mode sharedworld --scaling-weight 0.5 --purchasing-strategy equipmentfocused
                          """);
        Console.WriteLine($"\nIndividual diagnostic names: {string.Join(", ", DiagnosticNames)}");
        Console.WriteLine(
            "The scaling override controls archetype-specific monster scaling independently of the diagnostic random mode. Controlled shared-reference diagnostics retain their own reference profiles.");
    }
}