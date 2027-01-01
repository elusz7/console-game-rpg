using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGame.Diagnostics.Reporting.EncounterDifficultyReporter;
using static ConsoleGame.Diagnostics.Validation.EncounterDifficultyValidator;

namespace ConsoleGame.Diagnostics;

public static class EncounterDifficultyDiagnostic
{
    private const int MaximumCampaignLevel = 20;
    private const int MaximumAdventureLevel = 30;

    private const decimal DiagnosticInventoryCapacity = 1000000M;
    private const decimal DepletedHealthFraction = 0.60M;
    private const int DepletedDurability = 20;

    private static readonly int[] SyntheticSizes = [2, 3, 4];

    private static readonly ThreatLevel?[] SyntheticThreats =
    [
        ThreatLevel.Low,
        ThreatLevel.Medium,
        ThreatLevel.High,
        null
    ];

    #region Diagnostic Models

    private sealed record DiagnosticData(
        List<Archetype> Archetypes,
        Dictionary<int, List<Item>> Pools,
        Dictionary<(bool, ElementType, RarityLevel), Rune> Runes,
        IMonsterScalingProfileService ScalingService,
        MonsterScalingOptions ScalingOptions);

    private sealed record BattleConfiguration(
        Archetype Archetype,
        GearProfile Gear,
        CombatPolicy Policy,
        EncounterSupplyProfile Supply,
        EncounterStartingCondition Condition)
    {
        public EncounterConfiguration ReportKey =>
            new(Archetype.Name, Gear, Policy, Supply, Condition);
    }

    private sealed class ConfigurationResults
    {
        public readonly Dictionary<EncounterGroup, EncounterDifficultyStats> Rows = new();

        public readonly Dictionary<EncounterGroup, int> Available = new();
        public readonly Dictionary<EncounterGroup, int> Selected = new();

        public readonly Dictionary<string, int> SyntheticUnavailable = new();

        public int EmptyFloors;
        public int ExcludedBossRooms;

        public int CompletedIterations;
        public int CompletedBattles;

        public long ActualBattles => Selected
            .Where(pair => pair.Key.Source == "Actual")
            .Sum(pair => (long)pair.Value);

        public long SyntheticBattles => Selected
            .Where(pair => pair.Key.Source != "Actual")
            .Sum(pair => (long)pair.Value);
    }

    private sealed record BattleOpening(
        int Health,
        int Resource,
        int WeaponDurability,
        long ArmorDurability,
        long EnemyHealth,
        int HealthCharges,
        int RepairCharges,
        int ResourceCharges,
        List<(Consumable Item, int Charges, decimal Price)> Supplies,
        List<(Item Item, int Durability)> Equipment,
        decimal GearPrice,
        decimal EnchantCost,
        Dictionary<string, decimal> Stats);

    #endregion

    #region Diagnostic Orchestration

    public static void EncounterDifficultyDiagnosticLoop(IServiceProvider services, int iterations = 25,
        int maximumLevel = 20, int selectionSeed = 42, AdventureMode adventureMode = AdventureMode.Campaign,
        int maxRoomsPerStratum = 2, bool includeSynthetic = false, bool allGearProfiles = false,
        bool traceCombat = false, CombatDecisionPolicy decisionPolicy = CombatDecisionPolicy.Legacy,
        Action<string>? progress = null, EncounterDifficultyConfiguration? configuration = null, DiagnosticRandomOptions? randomOptions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRoomsPerStratum);

        if (!Enum.IsDefined(decisionPolicy))
            throw new ArgumentOutOfRangeException(nameof(decisionPolicy));

        if (!Enum.IsDefined(adventureMode))
            throw new ArgumentOutOfRangeException(nameof(adventureMode));

        var supportedLevel = adventureMode == AdventureMode.Campaign
            ? MaximumCampaignLevel
            : MaximumAdventureLevel;

        if (maximumLevel < 1 || maximumLevel > supportedLevel)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        if (configuration != null && allGearProfiles)
            throw new ArgumentException("Select either an explicit configuration or allGearProfiles, not both.", nameof(allGearProfiles));

        var selection = configuration ?? EncounterDifficultyConfiguration.Comprehensive(allGearProfiles);

        selection.Validate();

        using var scope = services.CreateScope();

        var data = LoadDiagnosticData(scope.ServiceProvider, maximumLevel);
        randomOptions ??= new DiagnosticRandomOptions();
        DiagnosticSharedBattleScenario.ValidateOptions(scope.ServiceProvider, randomOptions, data.ScalingOptions.ArchetypeWeight);

        var configurations = BuildConfigurations(data.Archetypes, selection);

        var totalConfigurations = checked(maximumLevel * configurations.Count);
        var totalIterations = checked(totalConfigurations * iterations);

        PrintHeader(iterations, maximumLevel, selectionSeed, adventureMode, maxRoomsPerStratum, includeSynthetic,
            selection.GearProfiles.Count() == Enum.GetValues<GearProfile>().Length, randomOptions.IsSharedWorld);
        if (randomOptions.IsSharedWorld)
        {
            var scalingWeight = data.ScalingOptions.ArchetypeWeight;
            var allowPopulationVariation = scalingWeight != 0M && adventureMode == AdventureMode.Adventure;

            Console.WriteLine($"Shared encounter scenarios: BaseSeed={randomOptions.BaseSeed}; SeedVersion={DiagnosticSeedGenerator.SharedVersion}; FingerprintVersion={DiagnosticWorldFingerprintHelper.Version}; zero-based iterations.");
            Console.WriteLine($"Shared encounter scaling weight: {scalingWeight:F2}");
            Console.WriteLine($"Scaling-dependent population variation: {(allowPopulationVariation ? "Allowed" : "Not allowed")}");

            Console.WriteLine(scalingWeight == 0M
                ? "Shared encounter contract: identical generated floors, encounter selections and complete opponent statistics."
                : allowPopulationVariation
                    ? "Shared encounter contract: common generation and selection seeds with archetype-specific generated floors, encounter selections and opponent statistics."
                    : "Shared encounter contract: common floor identity and encounter selections with archetype-specific scaled opponent statistics.");

            Console.WriteLine("Combat simulation and outcomes remain independent across archetypes.");
        }
        PrintConfigurationSelection(selection, data.ScalingOptions, decisionPolicy, totalConfigurations, totalIterations, randomOptions.IsSharedWorld);

        var reporter = new DiagnosticProgressReporter("EncounterDifficulty", totalIterations, progress,
            reportInterval: Math.Max(1, totalIterations / 100));

        reporter.Report(
            $"{adventureMode} | {decisionPolicy} | {maximumLevel} levels | {data.Archetypes.Count} archetypes | " +
            $"{selection.GearProfiles.Count()} gear profiles | {totalConfigurations:N0} configurations | " +
            $"{totalIterations:N0} sampling iterations");

        long completedConfigurations = 0;
        long completedIterations = 0;
        long totalBattles = 0;
        long actualBattles = 0;
        long syntheticBattles = 0;
        long emptyFloors = 0;
        long excludedBossRooms = 0;
        long syntheticUnavailable = 0;

        for (var level = 1; level <= maximumLevel; level++)
        {
            var sharedProfile = data.ScalingService.CreateSharedProfile(level);

            sharedProfile.Validate();

            var scalingProfiles = CreateScalingProfiles(data, level);

            MonsterScalingProfileReporter.PrintProfiles(level, data.Archetypes, sharedProfile,
                scalingProfiles, data.ScalingOptions.ArchetypeWeight);

            long levelBattles = 0;
            long levelActualBattles = 0;
            long levelSyntheticBattles = 0;

            var previousIterations = completedIterations;
            var sharedValidation = randomOptions.IsSharedWorld ? new DiagnosticSharedBattleValidation() : null;

            foreach (var config in configurations)
            {
                var scalingProfile = scalingProfiles[config.Archetype.Id];

                var results = RunConfiguration(services, data, config, scalingProfile, level, maximumLevel,
                    iterations, selectionSeed, adventureMode, maxRoomsPerStratum, includeSynthetic,
                    traceCombat, decisionPolicy, totalBattles, reporter, randomOptions, sharedValidation);

                ValidateConfigurationResults(results, iterations, includeSynthetic);

                PrintConfiguration(level, config.ReportKey, iterations, results.EmptyFloors,
                    results.ExcludedBossRooms, results.Available, results.Selected,
                    results.SyntheticUnavailable, results.Rows);

                checked
                {
                    completedConfigurations++;
                    completedIterations += results.CompletedIterations;

                    totalBattles += results.CompletedBattles;
                    actualBattles += results.ActualBattles;
                    syntheticBattles += results.SyntheticBattles;

                    levelBattles += results.CompletedBattles;
                    levelActualBattles += results.ActualBattles;
                    levelSyntheticBattles += results.SyntheticBattles;

                    emptyFloors += results.EmptyFloors;
                    excludedBossRooms += results.ExcludedBossRooms;

                    syntheticUnavailable += results.SyntheticUnavailable.Values.Sum(count => (long)count);
                }
            }

            sharedValidation?.WriteSummary("ENCOUNTER", level);
            ValidateCount(checked((long)configurations.Count * iterations),
                completedIterations - previousIterations, $"Level {level:D2} sampling iterations");

            ValidateCount(levelBattles, checked(levelActualBattles + levelSyntheticBattles),
                $"Level {level:D2} battle source accounting");

            reporter.Report(
                $"Level {level:D2} completed and passed validation | {configurations.Count:N0} configurations | " +
                $"{levelBattles:N0} battles | Actual={levelActualBattles:N0}; Synthetic={levelSyntheticBattles:N0}");
        }

        ValidateCount(totalConfigurations, completedConfigurations, "Encounter difficulty configuration count");

        ValidateCount(totalIterations, completedIterations, "Encounter difficulty sampling iteration count");

        ValidateCount(reporter.Total, reporter.Completed, "Encounter difficulty progress count");

        ValidateCount(completedIterations, reporter.Completed, "Encounter difficulty completed iteration count");

        ValidateCount(totalBattles, checked(actualBattles + syntheticBattles), "Encounter difficulty battle count");

        PrintCompletionSummary(completedConfigurations, completedIterations, totalBattles,
            actualBattles, syntheticBattles, emptyFloors, excludedBossRooms, syntheticUnavailable);

        PrintFooter();

        reporter.Report(
            $"All {reporter.Completed:N0} sampling iterations and {totalBattles:N0} battles completed and passed validation.");
    }

    #endregion

    #region Dependency Loading

    private static DiagnosticData LoadDiagnosticData(IServiceProvider provider, int maximumLevel)
    {
        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(archetype => archetype.IsCore)
            .OrderBy(archetype => archetype.Id)
            .ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes.");

        if (archetypes.Select(archetype => archetype.Id).Distinct().Count() != archetypes.Count)
            throw new InvalidOperationException("Duplicate encounter difficulty archetype IDs.");

        if (archetypes.Any(archetype => string.IsNullOrWhiteSpace(archetype.Name)))
            throw new InvalidOperationException("Invalid encounter difficulty archetype name.");

        if (archetypes.Select(archetype => archetype.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != archetypes.Count)
            throw new InvalidOperationException("Duplicate encounter difficulty archetype names.");

        var dao = provider.GetRequiredService<IItemDao>();

        // Both equipment construction and supply preparation use these pools.
        var pools = Enumerable.Range(1, maximumLevel).ToDictionary(
            level => level,
            level => dao.GetItemsAvailableAtLevel(level).ToList());

        var runes = LoadRunes(provider.GetRequiredService<IRecipeDao>());

        var scalingService = provider.GetRequiredService<IMonsterScalingProfileService>();

        var scalingOptions = provider.GetRequiredService<MonsterScalingOptions>();

        return new DiagnosticData(archetypes, pools, runes, scalingService, scalingOptions);
    }

    private static Dictionary<(bool, ElementType, RarityLevel), Rune> LoadRunes(IRecipeDao recipeDao)
    {
        var definitions = recipeDao.GetAllRecipes()
            .Select(recipe => recipe.Rune)
            .DistinctBy(rune => rune.Id)
            .ToArray();

        var runes = new Dictionary<(bool, ElementType, RarityLevel), Rune>();

        foreach (var rune in definitions)
        {
            if (rune is not (WeaponRune or ArmorRune))
                throw new InvalidOperationException($"Unsupported encounter diagnostic rune: {rune.Id}.");

            if (!Enum.IsDefined(rune.Element) || !Enum.IsDefined(rune.Rarity))
                throw new InvalidOperationException($"Invalid encounter diagnostic rune: {rune.Id}.");

            var key = (rune is WeaponRune, rune.Element, rune.Rarity);

            if (!runes.TryAdd(key, rune))
                throw new InvalidOperationException($"Duplicate encounter diagnostic rune definition: {key}.");
        }

        return runes;
    }

    #endregion

    #region Configuration Construction

    private static List<BattleConfiguration> BuildConfigurations(IReadOnlyList<Archetype> archetypes,
        EncounterDifficultyConfiguration selection)
    {
        var configurations = new List<BattleConfiguration>();

        var unique = new HashSet<EncounterConfiguration>();

        foreach (var archetype in archetypes)
        foreach (var gear in selection.GearProfiles)
        foreach (var policy in selection.CombatPolicies)
        foreach (var supply in selection.SupplyProfiles)
        foreach (var condition in selection.StartingConditions)
        {
            var configuration = new BattleConfiguration(archetype, gear, policy, supply, condition);

            if (!unique.Add(configuration.ReportKey))
                throw new InvalidOperationException($"Duplicate encounter difficulty configuration: {configuration.ReportKey}.");

            configurations.Add(configuration);
        }

        var expected = checked(archetypes.Count *
            selection.GearProfiles.Count() *
            selection.CombatPolicies.Count() *
            selection.SupplyProfiles.Count() *
            selection.StartingConditions.Count());

        ValidateCount(expected, configurations.Count, "Encounter difficulty configuration population");

        if (configurations.Count == 0)
            throw new InvalidOperationException("No encounter difficulty configurations selected.");

        return configurations;
    }

    private static Dictionary<int, MonsterScalingProfile> CreateScalingProfiles(DiagnosticData data, int level)
    {
        var profiles = new Dictionary<int, MonsterScalingProfile>();

        foreach (var archetype in data.Archetypes)
        {
            var profile = data.ScalingService.CreateProfileFromTemplate(archetype, level);

            profile.Validate();

            profiles.Add(archetype.Id, profile);
        }

        return profiles;
    }

    #endregion

    #region Configuration Execution

    private static ConfigurationResults RunConfiguration(IServiceProvider services, DiagnosticData data,
        BattleConfiguration configuration, MonsterScalingProfile scalingProfile, int level, int maximumLevel,
        int iterations, int selectionSeed, AdventureMode adventureMode, int maxRoomsPerStratum,
        bool includeSynthetic, bool traceCombat, CombatDecisionPolicy decisionPolicy,
        long previousBattles, DiagnosticProgressReporter reporter, DiagnosticRandomOptions randomOptions, DiagnosticSharedBattleValidation? sharedValidation)
    {
        var results = new ConfigurationResults();

        for (var iteration = 0; iteration < iterations; iteration++)
        {
            try
            {
                RunSamplingIteration(services, data, configuration, scalingProfile, level, iteration,
                    selectionSeed, adventureMode, maxRoomsPerStratum, includeSynthetic,
                    traceCombat, decisionPolicy, results, randomOptions, sharedValidation);

                results.CompletedIterations = checked(results.CompletedIterations + 1);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Encounter difficulty sampling failed: level={level}, sample={iteration + 1}, " +
                    $"decision={decisionPolicy}, {ConfigurationLabel(configuration)}.", ex);
            }

            reporter.Advance(
                $"L{level:D2}/{maximumLevel:D2} | {ConfigurationLabel(configuration)} | " +
                $"Iteration {iteration + 1}/{iterations} | " +
                $"{checked(previousBattles + results.CompletedBattles):N0} battles");
        }

        return results;
    }

    private static void RunSamplingIteration(IServiceProvider services, DiagnosticData data,
        BattleConfiguration configuration, MonsterScalingProfile scalingProfile, int level,
        int iteration, int selectionSeed, AdventureMode adventureMode, int maxRoomsPerStratum,
        bool includeSynthetic, bool traceCombat, CombatDecisionPolicy decisionPolicy,
        ConfigurationResults results, DiagnosticRandomOptions randomOptions, DiagnosticSharedBattleValidation? sharedValidation)
    {
        var seed = GetSelectionSeed(selectionSeed, level, iteration, configuration.Archetype.Id);

        // Preserve one selection RNG per sampling iteration.
        // Production monster generation and combat randomness remain independent.
        var random = new System.Random(seed);

        using var floorScope = services.CreateScope();

        var provider = floorScope.ServiceProvider;
        var scenario = randomOptions.IsSharedWorld ? new DiagnosticScenarioKey(randomOptions.BaseSeed, "encounter", adventureMode, iteration, level) : null;
        using var shared = scenario == null ? null : new DiagnosticSharedBattleScenario(provider, scenario, configuration.Archetype.Id, configuration.Policy, ConfigurationLabel(configuration), sharedValidation!);

        var factory = provider.GetRequiredService<IFloorFactory>();
        var coordinator = provider.GetRequiredService<CombatRoundCoordinator>();
        var skillHelper = provider.GetRequiredService<CombatSkillHelper>();

        var campaign = adventureMode == AdventureMode.Campaign;

        ConsoleGame.Models.Floor floor;
        using (shared?.World.BeginEvent(DiagnosticRandomDomain.FloorGeneration, 0))
            floor = factory.CreateFloor(level, campaign, randomMap: true, profile: scalingProfile);
        shared?.RecordFloor(floor, DiagnosticRandomDomain.FloorGeneration, 0);

        // Prevent any generated runtime monster from participating more than once
        // within this sampling iteration, including synthetic encounters.
        var used = new HashSet<Monster>(ReferenceEqualityComparer.Instance);
        var previousBattles = results.CompletedBattles;

        RunActualEncounters(floor.Rooms.ToList(), data, configuration, coordinator, skillHelper,
            level, iteration, selectionSeed, maxRoomsPerStratum, random, used,
            results, traceCombat, decisionPolicy, shared);

        if (includeSynthetic)
        {
            RunSyntheticEncounters(factory, data, configuration, coordinator, skillHelper,
                scalingProfile, level, iteration, selectionSeed, campaign, random,
                used, results, traceCombat, decisionPolicy, shared);
        }
        if (shared != null)
            shared.Complete(checked((int)(results.CompletedBattles - previousBattles)), expectedFloors: 1,
                expectedSupplementalFloors: includeSynthetic ? SyntheticSizes.Length * SyntheticThreats.Length : 0);
    }

    #endregion

    #region Actual Encounter Sampling

    private static void RunActualEncounters(List<Room> floorRooms, DiagnosticData data,
        BattleConfiguration configuration, CombatRoundCoordinator coordinator,
        CombatSkillHelper skillHelper, int level, int iteration, int selectionSeed,
        int maxRoomsPerStratum, System.Random random, HashSet<Monster> used,
        ConfigurationResults results, bool traceCombat, CombatDecisionPolicy decisionPolicy, DiagnosticSharedBattleScenario? shared)
    {
        var occupied = floorRooms.Where(room => room.Monsters.Any(monster => monster.CurrentHealth > 0))
            .ToList();

        results.ExcludedBossRooms = checked(results.ExcludedBossRooms +
            occupied.Count(room => room.Monsters.Any(monster => monster is BossMonster)));

        var rooms = occupied.Where(room => room.Monsters.All(monster => monster is not BossMonster))
            .ToList();

        if (rooms.Count == 0)
        {
            results.EmptyFloors = checked(results.EmptyFloors + 1);
            return;
        }

        foreach (var group in rooms.GroupBy(room =>
                     (Threat: room.Monsters.Max(monster => monster.ThreatLevel), Size: room.Monsters.Count)))
        {
            var candidates = group.ToList();

            foreach (var room in candidates)
            {
                var key = Describe("Actual", room.Monsters);

                Increment(results.Available, key);
            }

            var selectionCount = maxRoomsPerStratum == 0
                ? candidates.Count
                : Math.Min(maxRoomsPerStratum, candidates.Count);

            // Preserve the original randomized ordering and selection sequence.
            var selection = shared?.Selection(DiagnosticRandomDomain.EncounterSelection, 0, (int)group.Key.Threat, group.Key.Size) ?? random;
            var sampled = candidates.Select(room => (Room: room, Key: selection.Next()))
                .OrderBy(entry => entry.Key)
                .Select(entry => entry.Room)
                .Take(selectionCount)
                .ToArray();

            ValidateCount(selectionCount, sampled.Length, "Actual encounter stratum selection");
            if (shared != null)
            {
                var observation = sampled.Select(room => floorRooms.IndexOf(room)).ToArray();

                if (shared.AllowsPopulationVariation)
                {
                    shared.Events.RecordArchetypeSpecific(DiagnosticRandomDomain.EncounterSelection, observation,
                        configuration.Archetype.Id, shared.ScalingWeight, 0, (int)group.Key.Threat, group.Key.Size);
                }
                else
                {
                    shared.Events.Record(DiagnosticRandomDomain.EncounterSelection, observation, 0, (int)group.Key.Threat, group.Key.Size);
                }
            }

            foreach (var room in sampled)
            {
                RunBattle(room, "Actual", data, configuration, coordinator, skillHelper,
                    level, iteration, selectionSeed, random, used,
                    results, traceCombat, decisionPolicy, shared, [0, floorRooms.IndexOf(room)]);
            }
        }
    }

    #endregion

    #region Synthetic Encounter Sampling

    private static void RunSyntheticEncounters(IFloorFactory factory, DiagnosticData data,
        BattleConfiguration configuration, CombatRoundCoordinator coordinator,
        CombatSkillHelper skillHelper, MonsterScalingProfile scalingProfile, int level,
        int iteration, int selectionSeed, bool campaign, System.Random random,
        HashSet<Monster> used, ConfigurationResults results, bool traceCombat,
        CombatDecisionPolicy decisionPolicy, DiagnosticSharedBattleScenario? shared)
    {
        foreach (var size in SyntheticSizes)
        {
            foreach (var threat in SyntheticThreats)
            {
                var label = $"Stress/{threat?.ToString() ?? "Mixed"}/{size}";

                // Every stress scenario receives independently generated runtime enemies.
                var threatIndex = Array.IndexOf(SyntheticThreats, threat);
                ConsoleGame.Models.Floor fresh;
                using (shared?.World.BeginEvent(DiagnosticRandomDomain.SupplementalFloorGeneration, size, threatIndex))
                    fresh = factory.CreateFloor(level, campaign, randomMap: true, profile: scalingProfile);
                shared?.RecordFloor(fresh, DiagnosticRandomDomain.SupplementalFloorGeneration, size, threatIndex);
                var selection = shared?.Selection(DiagnosticRandomDomain.EncounterSelection, 1, size, threatIndex) ?? random;

                var ordinary = fresh.Monsters
                    .Where(monster => monster.ThreatLevel is ThreatLevel.Low or ThreatLevel.Medium or ThreatLevel.High)
                    .OrderBy(_ => selection.Next())
                    .ToList();

                var targets = threat.HasValue
                    ? ordinary.Where(monster => monster.ThreatLevel == threat.Value).Take(size).ToList()
                    : Mixed(ordinary, size);

                if (shared != null)
                {
                    var observation = new
                    {
                        Available = targets.Count == size,
                        Targets = targets.Select(monster => fresh.Monsters.IndexOf(monster)).ToArray()
                    };

                    if (shared.AllowsPopulationVariation)
                    {
                        shared.Events.RecordArchetypeSpecific(DiagnosticRandomDomain.EncounterSelection, observation,
                            configuration.Archetype.Id, shared.ScalingWeight, 1, size, threatIndex);
                    }
                    else
                    {
                        shared.Events.Record(DiagnosticRandomDomain.EncounterSelection, observation, 1, size, threatIndex);
                    }
                }

                if (targets.Count != size)
                {
                    Increment(results.SyntheticUnavailable, label);
                    continue;
                }

                ValidateSyntheticPopulation(targets, size, threat);

                var room = new Room
                {
                    Name = label,
                    Monsters = targets
                };

                foreach (var monster in targets)
                    monster.Room = room;

                var key = Describe(label, targets);

                Increment(results.Available, key);

                RunBattle(room, label, data, configuration, coordinator, skillHelper,
                    level, iteration, selectionSeed, random, used,
                    results, traceCombat, decisionPolicy, shared, [1, size, threatIndex]);
            }
        }
    }

    private static void ValidateSyntheticPopulation(IReadOnlyCollection<Monster> targets, int size, ThreatLevel? threat)
    {
        if (targets.Count != size)
            throw new InvalidOperationException("Synthetic encounter size does not reconcile.");

        if (targets.Any(monster => monster is BossMonster ||
                                  monster.ThreatLevel is not (ThreatLevel.Low or ThreatLevel.Medium or ThreatLevel.High)))
        {
            throw new InvalidOperationException("Synthetic encounter contains an unsupported monster.");
        }

        if (threat.HasValue)
        {
            if (targets.Any(monster => monster.ThreatLevel != threat.Value))
                throw new InvalidOperationException("Synthetic encounter threat does not reconcile.");
        }
        else if (targets.Select(monster => monster.ThreatLevel).Distinct().Count() < 2)
        {
            throw new InvalidOperationException("Mixed synthetic encounter must contain multiple threats.");
        }
    }

    private static List<Monster> Mixed(List<Monster> pool, int size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 2);

        if (pool.Count < size || pool.Select(monster => monster.ThreatLevel).Distinct().Count() < 2)
            return [];

        var first = pool[0];

        var second = pool.First(monster => monster.ThreatLevel != first.ThreatLevel);

        return
        [
            first,
            second,
            .. pool.Where(monster => !ReferenceEquals(monster, first) && !ReferenceEquals(monster, second))
                .Take(size - 2)
        ];
    }

    #endregion

    #region Individual Battle Execution

    private static void RunBattle(Room room, string source, DiagnosticData data,
        BattleConfiguration configuration, CombatRoundCoordinator coordinator,
        CombatSkillHelper skillHelper, int level, int iteration, int selectionSeed,
        System.Random random, HashSet<Monster> used, ConfigurationResults results,
        bool traceCombat, CombatDecisionPolicy decisionPolicy, DiagnosticSharedBattleScenario? shared, int[] eventKey)
    {
        var monsters = room.Monsters.ToList();

        ValidatePopulation(monsters, used, level);

        var key = Describe(source, monsters);

        try
        {
            using var preparation = shared?.CreatePreparation();
            shared?.RecordOpponents(monsters, shared.AllowsPopulationVariation, eventKey);
            var player = CreatePlayer(configuration.Archetype, level, shared);

            var gear = BuildLoadout(player, configuration.Gear, level, iteration,
                configuration.Archetype.Id, selectionSeed, data.Pools, data.Runes, shared?.World, shared?.RuntimeRandom);
            shared?.RecordLoadout(preparation!, player, configuration.Gear, gear);

            player.CurrentRoom = room;

            AddSupplies(player, data.Pools[level], configuration.Supply, random, shared, preparation);
            shared?.Observe(preparation!);

            PrepareStartingCondition(player, gear, configuration.Condition);

            var opening = CaptureOpening(player, monsters, gear);

            ValidateOpening(player, monsters, opening, configuration);

            var stats = new CombatEnduranceStats();

            var observer = new DiagnosticEncounterObserver(player, monsters);

            EncounterOutcome outcome;
            using (shared?.World.BeginEvent(DiagnosticRandomDomain.Combat, eventKey))
                outcome = ExecuteObservedBattle(player, monsters, coordinator, skillHelper, configuration.Policy, stats, observer, traceCombat, decisionPolicy);

            ValidateCompletedBattle(outcome, player, monsters, stats, observer, opening);

            Get(results.Rows, key).Add(
                outcome, stats, observer, player, monsters,
                opening.Health, opening.WeaponDurability, opening.ArmorDurability,
                opening.EnemyHealth, opening.Resource,
                opening.HealthCharges, opening.RepairCharges, opening.ResourceCharges,
                opening.Supplies, opening.Equipment, opening.GearPrice,
                opening.EnchantCost, opening.Stats);

            // Only record selection as completed once battle validation
            // and statistics aggregation both succeed.
            Increment(results.Selected, key);

            results.CompletedBattles = checked(results.CompletedBattles + 1);
            if (shared != null)
            {
                Console.WriteLine($"SHARED ENCOUNTER | Level={level} | Iteration={iteration} | {ConfigurationLabel(configuration)} | Decision={decisionPolicy} | ScalingWeight={shared.ScalingWeight:F2} | PopulationVariation={shared.AllowsPopulationVariation} | Event={DiagnosticWorldFingerprintHelper.GetEventIdentity(DiagnosticRandomDomain.OpponentGeneration, eventKey)} | ScenarioSeed={shared.World.ScenarioSeed} | SimulationSeed={shared.World.SimulationSeed} | ScopedDraws={shared.World.DrawCount} | Outcome={outcome}");
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Encounter battle failed: level={level}, sample={iteration + 1}, " +
                $"source={source}, group={key}, {ConfigurationLabel(configuration)}.", ex);
        }
    }

    private static void ValidatePopulation(IReadOnlyCollection<Monster> monsters, HashSet<Monster> used, int level)
    {
        if (monsters.Count == 0)
            throw new InvalidOperationException("Encounter population is empty.");

        foreach (var monster in monsters)
        {
            if (!used.Add(monster))
                throw new InvalidOperationException("Encounter population reused a runtime monster.");

            if (monster is BossMonster || monster.ThreatLevel == ThreatLevel.Boss)
                throw new InvalidOperationException("Boss monster included in encounter difficulty benchmark.");

            if (monster.Level != level || monster.CurrentHealth <= 0 || monster.CurrentHealth != monster.MaxHealth)
                throw new InvalidOperationException("Invalid generated encounter opponent.");

            if (!Enum.IsDefined(monster.ThreatLevel))
                throw new InvalidOperationException("Invalid generated encounter threat.");

            if (monster.AttackPower < 0M ||
                monster.DefensePower < 0M ||
                monster.Resistance < 0M ||
                monster.AggressionLevel < 0M)
            {
                throw new InvalidOperationException("Invalid generated encounter combat statistics.");
            }
        }
    }

    #endregion

    #region Player Preparation

    private static Player CreatePlayer(Archetype archetype, int level, DiagnosticSharedBattleScenario? shared)
    {
        var player = shared?.CreatePlayer(archetype, level, $"Diagnostic {archetype.Name}") ?? new Player
        {
            Name = $"Diagnostic {archetype.Name}",
            ArchetypeId = archetype.Id,
            Archetype = archetype.CreateRuntimeArchetype(1)
        };

        if (shared == null)
        {
            player.Initialize();
            while (player.Level < level) player.LevelUp();
        }

        if (player.Level != level)
            throw new InvalidOperationException("Encounter diagnostic player level does not reconcile.");

        if (player.MaxHealth <= 0)
            throw new InvalidOperationException("Invalid encounter diagnostic player maximum health.");

        if (player.Archetype.MaxResource < 0 || player.Archetype.RecoveryRate < 0)
            throw new InvalidOperationException("Invalid encounter diagnostic resource profile.");

        player.Inventory.Capacity = DiagnosticInventoryCapacity;

        return player;
    }

    private static void PrepareStartingCondition(Player player, Loadout gear, EncounterStartingCondition condition)
    {
        player.ActiveEffectManager.ClearAll();

        player.CurrentHealth = condition switch
        {
            EncounterStartingCondition.Fresh => player.MaxHealth,

            // Preserve the original truncation rule for depleted encounter HP.
            EncounterStartingCondition.Depleted =>
                Math.Max(1, checked((int)Math.Floor(player.MaxHealth * DepletedHealthFraction))),

            _ => throw new ArgumentOutOfRangeException(nameof(condition))
        };

        if (condition == EncounterStartingCondition.Depleted)
        {
            foreach (var item in gear.Items)
                item.Durability = Math.Min(item.Durability, DepletedDurability);
        }

        player.RecoverAllResourcePower();

        player.ClearActionItems();
    }

    #endregion

    #region Supply Preparation

    private static int SuppliesPerType(EncounterSupplyProfile supply) => supply switch
    {
        EncounterSupplyProfile.None => 0,
        EncounterSupplyProfile.Limited => 1,
        EncounterSupplyProfile.Stocked => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(supply))
    };

    private static void AddSupplies(Player player, List<Item> pool,
        EncounterSupplyProfile supply, System.Random random, DiagnosticSharedBattleScenario? shared, DiagnosticWorldFingerprintHelper? preparation)
    {
        var count = SuppliesPerType(supply);

        if (count == 0)
            return;

        foreach (var type in Enum.GetValues<ConsumableType>())
        {
            for (var i = 0; i < count; i++)
            {
                var item = shared != null ? shared.GenerateSupply(pool.OfType<Consumable>(), type, i, preparation!) :
                    GenerateConsumable(PickItem(pool.OfType<Consumable>().Where(item => item.ConsumableType == type), random, highest: true)
                        ?? throw new InvalidOperationException($"No eligible {type} consumable at level {player.Level}."));

                if (item.ConsumableType != type || item.Power <= 0 || item.Durability <= 0)
                    throw new InvalidOperationException("Invalid encounter benchmark consumable.");

                if (item.GetBuyPrice() < 0M)
                    throw new InvalidOperationException("Negative encounter consumable retail value.");

                player.Inventory.AddItem(item);

                if (!player.Inventory.Items.Any(existing => ReferenceEquals(existing, item)))
                    throw new InvalidOperationException($"Failed to add encounter benchmark {type} consumable.");
            }
        }
    }

    #endregion

    #region Opening State Accounting

    private static BattleOpening CaptureOpening(Player player, List<Monster> monsters, Loadout gear)
    {
        var supplies = player.Inventory.Items.OfType<Consumable>()
            .Select(item => (Item: item, Charges: item.Durability, Price: item.GetBuyPrice()))
            .ToList();

        var equipment = gear.Items.Select(item => (Item: item, Durability: item.Durability))
            .ToList();

        int Charges(ConsumableType type) => supplies
            .Where(supply => supply.Item.ConsumableType == type)
            .Sum(supply => supply.Charges);

        var openingStats = new Dictionary<string, decimal>
        {
            ["OpeningAttack"] = player.GetStat(StatType.Attack),
            ["OpeningMagic"] = player.GetStat(StatType.Magic),
            ["OpeningDefense"] = player.GetStat(StatType.Defense),
            ["OpeningResistance"] = player.GetStat(StatType.Resistance),
            ["OpeningSpeed"] = player.GetStat(StatType.Speed),
            ["OpeningDodge%"] = 100M * player.GetEffectiveDodgeChance(),

            ["OpeningWeaponLevel"] = gear.Weapon.RequiredLevel,
            ["OpeningArmorSlots"] = gear.Items.OfType<Armor>().Count(),

            ["OpeningEnemyAttackSum"] = monsters.Sum(monster => monster.AttackPower),

            ["OpeningEnemyElementalSum"] = monsters.Sum(monster => (decimal)(monster.ElementalPower ?? 0)),

            ["OpeningEnemySupportSkills"] = monsters.Sum(monster =>
                (long)monster.Skills.OfType<SupportSkill>().Count())
        };

        return new BattleOpening(
            player.CurrentHealth,
            player.Archetype.CurrentResource,
            equipment.Where(item => item.Item is Weapon).Sum(item => item.Durability),
            equipment.Where(item => item.Item is Armor).Sum(item => (long)item.Durability),
            monsters.Sum(monster => (long)monster.CurrentHealth),
            Charges(ConsumableType.Health),
            Charges(ConsumableType.Durability),
            Charges(ConsumableType.Resource),
            supplies,
            equipment,
            gear.Items.Sum(item => item.GetBuyPrice()),
            gear.EnchantCost,
            openingStats);
    }

    private static void ValidateOpening(Player player, IReadOnlyCollection<Monster> monsters,
        BattleOpening opening, BattleConfiguration configuration)
    {
        var expectedHealth = configuration.Condition switch
        {
            EncounterStartingCondition.Fresh => player.MaxHealth,

            EncounterStartingCondition.Depleted =>
                Math.Max(1, checked((int)Math.Floor(player.MaxHealth * DepletedHealthFraction))),

            _ => throw new ArgumentOutOfRangeException(nameof(configuration.Condition))
        };

        ValidateCount(expectedHealth, opening.Health, "Encounter opening health");

        ValidateCount(player.Archetype.MaxResource, opening.Resource, "Encounter opening resource");

        ValidateCount(monsters.Sum(monster => (long)monster.MaxHealth), opening.EnemyHealth,
            "Encounter opening enemy health");

        if (player.ActiveEffectManager.ActiveEffects.Any())
            throw new InvalidOperationException("Encounter diagnostic retained active combat effects.");

        if (opening.Equipment.Any(item => item.Durability < 0))
            throw new InvalidOperationException("Invalid encounter opening equipment durability.");

        if (configuration.Condition == EncounterStartingCondition.Depleted &&
            opening.Equipment.Any(item => item.Durability > DepletedDurability))
        {
            throw new InvalidOperationException("Depleted encounter equipment exceeds durability limit.");
        }

        if (opening.GearPrice < 0M || opening.EnchantCost < 0M)
            throw new InvalidOperationException("Invalid encounter opening equipment valuation.");

        if (opening.Stats.Values.Any(value => value < 0M))
            throw new InvalidOperationException("Negative encounter opening combat statistic.");

        if (opening.Stats["OpeningDodge%"] > 33M)
            throw new InvalidOperationException("Encounter opening dodge exceeds production cap.");

        ValidateOpeningSupplies(opening.Supplies, configuration.Supply);

        var uniqueEquipment = new HashSet<Item>(ReferenceEqualityComparer.Instance);

        foreach (var item in opening.Equipment)
        {
            if (!uniqueEquipment.Add(item.Item))
                throw new InvalidOperationException("Duplicate runtime encounter equipment reference.");
        }
    }

    private static void ValidateOpeningSupplies(
        IReadOnlyCollection<(Consumable Item, int Charges, decimal Price)> supplies,
        EncounterSupplyProfile supply)
    {
        var expectedPerType = SuppliesPerType(supply);

        var types = Enum.GetValues<ConsumableType>();

        ValidateCount(checked(types.Length * expectedPerType), supplies.Count,
            "Encounter opening supply item count");

        foreach (var type in types)
        {
            ValidateCount(expectedPerType, supplies.Count(item => item.Item.ConsumableType == type),
                $"Encounter opening {type} supply count");
        }

        var references = new HashSet<Consumable>(ReferenceEqualityComparer.Instance);

        foreach (var item in supplies)
        {
            if (item.Charges <= 0 || item.Price < 0M || item.Item.Power <= 0)
                throw new InvalidOperationException("Invalid encounter opening consumable observation.");

            if (!references.Add(item.Item))
                throw new InvalidOperationException("Duplicate runtime encounter consumable reference.");
        }
    }

    #endregion

    #region Combat Observation

    private static EncounterOutcome ExecuteObservedBattle(Player player, List<Monster> monsters,
        CombatRoundCoordinator coordinator, CombatSkillHelper skillHelper, CombatPolicy policy,
        CombatEnduranceStats stats, DiagnosticEncounterObserver observer, bool traceCombat,
        CombatDecisionPolicy decisionPolicy)
    {
        coordinator.MonsterAttackResolved += observer.AttackResolved;
        coordinator.MonsterSupportResolved += observer.SupportResolved;

        EncounterOutcome outcome;

        try
        {
            outcome = DiagnosticCombatSimulator.Encounter(player, monsters, coordinator, skillHelper,
                policy, stats, traceCombat,
                onRoundStarted: observer.RoundStarted,
                onRoundCompleted: observer.RoundCompleted,
                onBeforeMonsterTurn: observer.BeforeMonsterTurn,
                beforeCleanup: observer.EncounterCompleted,
                decisionPolicy: decisionPolicy,
                onEncounterStarted: observer.EncounterStarted,
                onPlayerDoTResolved: _ => observer.ObservePlayerHealth(),
                onPlayerDeathAttribution: observer.OnPlayerDeathAttribution);
        }
        finally
        {
            coordinator.MonsterAttackResolved -= observer.AttackResolved;
            coordinator.MonsterSupportResolved -= observer.SupportResolved;
        }

        observer.Validate();

        return outcome;
    }

    #endregion

    #region Individual Battle Validation

    private static void ValidateCompletedBattle(EncounterOutcome outcome, Player player,
        List<Monster> monsters, CombatEnduranceStats stats, DiagnosticEncounterObserver observer,
        BattleOpening opening)
    {
        if (!Enum.IsDefined(outcome))
            throw new InvalidOperationException("Invalid encounter difficulty battle outcome.");

        ValidateBattle(outcome, player, monsters, stats, observer, opening.Health,
            opening.Equipment, opening.Supplies);

        stats.ValidateCombatAccounting();

        stats.OutgoingDoT.ValidateCompleteHealthAccounting();
        stats.IncomingDoT.ValidateCompleteHealthAccounting();

        ValidateDamageAccounting(stats, observer);

        ValidateDeathAttribution(outcome, stats, observer);

        ValidateSupportAccounting(stats, observer);

        ValidateSupplyConsumption(opening.Supplies, stats);

        var endingHealth = Math.Max(0, player.CurrentHealth);

        ValidateCount(opening.Health + stats.HealthRestored - stats.HealthLost,
            endingHealth, "Encounter player health conservation");

        if (player.Archetype.CurrentResource < 0 ||
            player.Archetype.CurrentResource > player.Archetype.MaxResource)
        {
            throw new InvalidOperationException("Invalid encounter ending resource.");
        }

        if (observer.MinimumObservedHP < 0 ||
            observer.MinimumObservedHP > opening.Health ||
            observer.MinimumObservedHP > endingHealth)
        {
            throw new InvalidOperationException("Invalid encounter minimum observed health.");
        }
    }

    private static void ValidateDamageAccounting(CombatEnduranceStats stats, DiagnosticEncounterObserver observer)
    {
        ValidateCount(observer.EnemyResolvedDamage,
            checked(observer.EnemyActionHPLoss + observer.EnemyOverkill),
            "Encounter enemy direct damage conservation");

        ValidateCount(stats.ActualPlayerHPDamage,
            checked(observer.EnemyActionHPLoss + stats.IncomingDoT.ActualHealthRemoved),
            "Encounter actual player HP damage");

        ValidateCount(stats.OutgoingDoT.LethalTicks, stats.DotKills,
            "Encounter lethal outgoing DoT count");

        if (stats.DirectHitKills + stats.DotKills > stats.DiagnosticMonstersKilled)
            throw new InvalidOperationException("Encounter lethal attack classifications exceed monster defeats.");

        if (observer.MaximumActionLoss > observer.EnemyActionHPLoss)
            throw new InvalidOperationException("Encounter maximum action loss exceeds actual direct damage.");

        if (observer.MaximumRoundLoss > stats.HealthLost)
            throw new InvalidOperationException("Encounter maximum round loss exceeds total health loss.");

        if (observer.EnemyRawDamage < 0M)
            throw new InvalidOperationException("Negative encounter enemy raw damage.");
    }

    private static void ValidateDeathAttribution(EncounterOutcome outcome,
        CombatEnduranceStats stats, DiagnosticEncounterObserver observer)
    {
        var expectedDeaths = outcome == EncounterOutcome.Death ? 1L : 0L;

        ValidateCount(expectedDeaths,
            checked(stats.AttributedPlayerDeaths + stats.UnattributedPlayerDeaths),
            "Encounter player death attribution count");

        if (outcome != EncounterOutcome.Death && observer.DeathAttribution != null)
            throw new InvalidOperationException("Encounter death attribution recorded for a surviving player.");

        if (stats.AttributedPlayerDeaths > 0 && observer.DeathAttribution?.HasMonsterAttribution != true)
            throw new InvalidOperationException("Encounter observer did not receive attributed player death information.");

        if (stats.IncomingDoT.LethalTicks > expectedDeaths)
            throw new InvalidOperationException("Encounter lethal incoming DoT exceeds player deaths.");
    }

    private static void ValidateSupportAccounting(CombatEnduranceStats stats, DiagnosticEncounterObserver observer)
    {
        var strategies = stats.StrategyStats.Values;

        ValidateCount(strategies.Sum(strategy => strategy.SupportSkillsUsed),
            observer.SupportActions, "Encounter enemy support activations");

        ValidateCount(strategies.Sum(strategy => strategy.HealingSkillsUsed),
            observer.HealingActions, "Encounter enemy healing activations");

        ValidateCount(strategies.Sum(strategy => strategy.BuffSkillsUsed),
            observer.BuffActions, "Encounter enemy buff activations");

        ValidateCount(strategies.Sum(strategy => strategy.DebuffSkillsUsed),
            observer.DebuffActions, "Encounter enemy debuff activations");

        ValidateCount(strategies.Sum(strategy => strategy.HealingTargets),
            observer.HealingTargets, "Encounter enemy healing targets");

        ValidateCount(strategies.Sum(strategy => strategy.BuffTargets),
            observer.BuffTargets, "Encounter enemy buff targets");

        ValidateCount(strategies.Sum(strategy => strategy.DebuffTargets),
            observer.DebuffTargets, "Encounter enemy debuff targets");

        ValidateCount(strategies.Sum(strategy => strategy.HealingRestored),
            observer.EnemyHealing, "Encounter enemy healing restoration");

        ValidateCount(strategies.Sum(strategy => strategy.SupportModifierDurationTotal),
            observer.SupportModifierDurationTotal, "Encounter enemy modifier durations");

        ValidateDecimal(strategies.Sum(strategy => strategy.HealingRequested),
            observer.EnemyHealingRequested, "Encounter enemy requested healing");

        ValidateDecimal(strategies.Sum(strategy => strategy.HealingPrevented),
            observer.EnemyHealingPrevented, "Encounter enemy prevented healing");

        ValidateDecimal(strategies.Sum(strategy => strategy.HealingOverhealing),
            observer.EnemyOverhealing, "Encounter enemy overhealing");

        ValidateDecimal(strategies.Sum(strategy => strategy.HealingRoundingAdjustment),
            observer.EnemyHealingRoundingAdjustment, "Encounter enemy healing rounding");

        ValidateDecimal(strategies.Sum(strategy => strategy.BuffPowerRequested),
            observer.BuffPowerRequested, "Encounter requested buff power");

        ValidateDecimal(strategies.Sum(strategy => strategy.BuffPowerApplicable),
            observer.BuffPowerApplicable, "Encounter applicable buff power");

        ValidateDecimal(strategies.Sum(strategy => strategy.BuffPowerApplied),
            observer.BuffPowerApplied, "Encounter applied buff power");

        ValidateDecimal(strategies.Sum(strategy => strategy.DebuffPowerRequested),
            observer.DebuffPowerRequested, "Encounter requested debuff power");

        ValidateDecimal(strategies.Sum(strategy => strategy.DebuffPowerApplicable),
            observer.DebuffPowerApplicable, "Encounter applicable debuff power");

        ValidateDecimal(strategies.Sum(strategy => strategy.DebuffPowerApplied),
            observer.DebuffPowerApplied, "Encounter applied debuff power");
    }

    private static void ValidateSupplyConsumption(
        IReadOnlyCollection<(Consumable Item, int Charges, decimal Price)> supplies,
        CombatEnduranceStats stats)
    {
        foreach (var supply in supplies)
        {
            if (supply.Item.Durability < 0 || supply.Item.Durability > supply.Charges)
                throw new InvalidOperationException("Invalid encounter consumable charge observation.");
        }

        long Consumed(ConsumableType type) => supplies
            .Where(supply => supply.Item.ConsumableType == type)
            .Sum(supply => (long)supply.Charges - supply.Item.Durability);

        ValidateCount(stats.HealthUses, Consumed(ConsumableType.Health),
            "Encounter health supply consumption");

        ValidateCount(stats.RepairUses, Consumed(ConsumableType.Durability),
            "Encounter repair supply consumption");

        ValidateCount(stats.ResourceUses, Consumed(ConsumableType.Resource),
            "Encounter resource supply consumption");
    }

    #endregion

    #region Configuration Validation

    private static void ValidateConfigurationResults(ConfigurationResults results, int iterations, bool includeSynthetic)
    {
        ValidateCount(iterations, results.CompletedIterations,
            "Encounter configuration sampling iterations");

        ValidateRows(results.Rows, results.Available, results.Selected, results.CompletedBattles);

        var selectedBattles = results.Selected.Values.Sum(count => (long)count);

        ValidateCount(results.CompletedBattles, selectedBattles,
            "Encounter configuration selected battle count");

        ValidateCount(results.CompletedBattles, checked(results.ActualBattles + results.SyntheticBattles),
            "Encounter configuration battle source accounting");

        if (results.EmptyFloors < 0 || results.EmptyFloors > iterations || results.ExcludedBossRooms < 0)
            throw new InvalidOperationException("Invalid encounter floor sampling observations.");

        if (results.Available.Values.Any(count => count <= 0) ||
            results.Selected.Values.Any(count => count <= 0) ||
            results.SyntheticUnavailable.Values.Any(count => count <= 0))
        {
            throw new InvalidOperationException("Invalid encounter sampling distribution.");
        }

        foreach (var (key, count) in results.Selected)
        {
            if (!results.Available.TryGetValue(key, out var available) || count > available)
                throw new InvalidOperationException($"Selected encounters exceed available population: {key}.");
        }

        foreach (var row in results.Rows.Values)
            row.Validate();

        var unavailable = results.SyntheticUnavailable.Values.Sum(count => (long)count);

        if (!includeSynthetic)
        {
            ValidateCount(0, results.SyntheticBattles, "Disabled synthetic battle population");
            ValidateCount(0, unavailable, "Disabled synthetic unavailable population");
            return;
        }

        var expectedSyntheticScenarios = checked((long)iterations * SyntheticSizes.Length * SyntheticThreats.Length);

        ValidateCount(expectedSyntheticScenarios,
            checked(results.SyntheticBattles + unavailable), "Synthetic scenario coverage");

        // Validate each synthetic label independently so that duplicate
        // scenarios cannot compensate for missing scenarios.
        foreach (var size in SyntheticSizes)
        {
            foreach (var threat in SyntheticThreats)
            {
                var label = $"Stress/{threat?.ToString() ?? "Mixed"}/{size}";

                var selected = results.Selected
                    .Where(pair => pair.Key.Source == label)
                    .Sum(pair => (long)pair.Value);

                var available = results.Available
                    .Where(pair => pair.Key.Source == label)
                    .Sum(pair => (long)pair.Value);

                var missing = results.SyntheticUnavailable.GetValueOrDefault(label);

                ValidateCount(available, selected, $"Synthetic available/selected coverage: {label}");

                ValidateCount(iterations, checked(selected + missing), $"Synthetic iteration coverage: {label}");
            }
        }
    }

    #endregion

    #region Encounter Grouping

    private static EncounterGroup Describe(string source, List<Monster> monsters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        if (monsters.Count == 0)
            throw new InvalidOperationException("Cannot classify an empty encounter.");

        var composition = string.Join("+",
            monsters.GroupBy(monster => monster.ThreatLevel)
                .OrderBy(group => group.Key)
                .Select(group => $"{group.Key}:{group.Count()}"));

        return new EncounterGroup(source, monsters.Max(monster => monster.ThreatLevel),
            monsters.Count, composition);
    }

    private static string ConfigurationLabel(BattleConfiguration configuration)
        => $"{configuration.Archetype.Name} | {configuration.Gear} | {configuration.Policy} | " +
           $"{configuration.Supply} | {configuration.Condition}";

    #endregion

    #region Workload Reporting

    private static void PrintConfigurationSelection(EncounterDifficultyConfiguration selection,
        MonsterScalingOptions scalingOptions, CombatDecisionPolicy decisionPolicy,
        int totalConfigurations, int totalIterations, bool sharedWorld)
    {
        Console.WriteLine($"Combat decision policy: {decisionPolicy}");

        Console.WriteLine($"Selected gear profiles: {string.Join(", ", selection.GearProfiles)}");
        Console.WriteLine($"Selected combat policies: {string.Join(", ", selection.CombatPolicies)}");
        Console.WriteLine($"Selected supply profiles: {string.Join(", ", selection.SupplyProfiles)}");
        Console.WriteLine($"Selected starting conditions: {string.Join(", ", selection.StartingConditions)}");

        MonsterScalingProfileReporter.PrintHeader(scalingOptions.ArchetypeWeight);

        Console.WriteLine(scalingOptions.ArchetypeWeight == 0M
            ? "Actual and synthetic encounters use the common normalized monster scaling profile."
            : "Actual and synthetic encounters use the configured archetype-specific monster scaling profile.");

        if (sharedWorld)
        {
            Console.WriteLine("Encounter generation and selection use shared scenario event seeds.");

            if (scalingOptions.ArchetypeWeight == 0M)
            {
                Console.WriteLine("Complete generated populations and encounter selections are paired across archetypes.");
            }
            else
            {
                Console.WriteLine("Campaign population identity and encounter selections are compared across archetypes.");
                Console.WriteLine("Adventure populations and encounter selections may vary because of production monster scaling.");
                Console.WriteLine("Complete scaled generation observations are validated within equivalent archetype configurations.");
            }

            Console.WriteLine("Synthetic encounter availability follows the generated production population.");
        }
        else
        {
            Console.WriteLine("Encounter populations are independently generated across configurations.");
        }

        Console.WriteLine($"Depleted starting health: {DepletedHealthFraction:P0}, rounded down.");
        Console.WriteLine($"Depleted equipment durability cap: {DepletedDurability}");

        Console.WriteLine($"Expected configurations: {totalConfigurations:N0}");
        Console.WriteLine($"Expected sampling iterations: {totalIterations:N0}");

        Console.WriteLine("Actual battle counts depend on generated room populations and sampling limits.");
        Console.WriteLine("Unavailable synthetic scenarios are recorded separately from completed battles.");
        Console.WriteLine("Enemy support activations are observed independently of follow-up attacks.");
        Console.WriteLine("Direct and DoT damage retain separate actual HP removal and overkill accounting.");
    }

    private static void PrintCompletionSummary(long configurations, long iterations, long battles,
        long actualBattles, long syntheticBattles, long emptyFloors, long excludedBossRooms,
        long syntheticUnavailable)
    {
        Console.WriteLine();
        Console.WriteLine("================ ENCOUNTER DIFFICULTY COMPLETION SUMMARY ================");

        Console.WriteLine($"Completed configurations: {configurations:N0}");
        Console.WriteLine($"Completed sampling iterations: {iterations:N0}");

        Console.WriteLine($"Completed battles: {battles:N0}");
        Console.WriteLine($"Actual encounters: {actualBattles:N0}");
        Console.WriteLine($"Synthetic encounters: {syntheticBattles:N0}");

        Console.WriteLine($"Sampling floors without eligible non-boss rooms: {emptyFloors:N0}");
        Console.WriteLine($"Excluded boss rooms: {excludedBossRooms:N0}");

        Console.WriteLine($"Unavailable synthetic scenarios: {syntheticUnavailable:N0}");

        Console.WriteLine($"Mean battles per sampling iteration: {Ratio(battles, iterations)}");

        Console.WriteLine($"Actual encounter share: {PctWithCount(actualBattles, battles)}");
        Console.WriteLine($"Synthetic encounter share: {PctWithCount(syntheticBattles, battles)}");

        Console.WriteLine();
        Console.WriteLine("Sampling, battle, damage, healing, resource, support, supply and death attribution accounting: PASSED.");
        Console.WriteLine("Pooled workload totals do not represent production encounter occurrence probabilities.");
    }

    #endregion

    #region Shared Validation and Seed Selection

    private static void ValidateCount(long expected, long observed, string measurement)
    {
        if (expected != observed)
        {
            throw new InvalidOperationException(
                $"{measurement} does not reconcile. Expected={expected:N0}, observed={observed:N0}.");
        }
    }

    private static void ValidateDecimal(decimal expected, decimal observed, string measurement)
    {
        const decimal tolerance = 0.000001M;

        if (Math.Abs(expected - observed) > tolerance)
        {
            throw new InvalidOperationException(
                $"{measurement} does not reconcile. Expected={expected}, observed={observed}.");
        }
    }

    private static int GetSelectionSeed(int selectionSeed, int level, int iteration, int archetypeId)
        => unchecked(selectionSeed * 397 ^ level * 1009 ^ iteration * 7919 ^ archetypeId * 104729);

    #endregion
}