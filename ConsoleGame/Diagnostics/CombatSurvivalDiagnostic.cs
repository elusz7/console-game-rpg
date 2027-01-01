using ConsoleGame.Diagnostics.Random;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSurvivalHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Reporting.CombatSurvivalReporter;
using static ConsoleGame.Diagnostics.Validation.CombatSurvivalValidator;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class CombatSurvivalDiagnostic
{
    private const int MaximumSupportedLevel = 30;
    private const decimal DiagnosticInventoryCapacity = 1000000M;

    #region Diagnostic Models

    private sealed record DiagnosticData(
        List<Archetype> Archetypes,
        Dictionary<int, List<Item>> Pools,
        Dictionary<(bool, ElementType, RarityLevel), Rune> Runes,
        IMonsterDao MonsterDao,
        IMonsterScalingProfileService ScalingService,
        MonsterScalingOptions ScalingOptions);

    private sealed record SequenceConfiguration(
        Archetype Archetype,
        GearProfile Gear,
        CombatPolicy Policy,
        ThreatLevel Threat,
        SurvivalRecoveryPolicy Recovery,
        int KillLimit);

    private sealed record SupplySnapshot(Consumable Item, int OpeningCharges)
    {
        public int RemainingCharges => Item.Durability;

        public int ConsumedCharges => OpeningCharges - RemainingCharges;

        public void Validate()
        {
            if (OpeningCharges <= 0 || RemainingCharges < 0 || RemainingCharges > OpeningCharges)
                throw new InvalidOperationException($"Invalid survival consumable charges: {Item.Name}.");
        }
    }

    private sealed class ResourceObservations(int openingResource)
    {
        private int _previousResource = openingResource;

        public int OpeningResource { get; } = openingResource;

        public int MinimumResource { get; private set; } = openingResource;

        public int ZeroResourceStarts { get; private set; }

        public long Spent { get; private set; }

        public long Gained { get; private set; }

        public void BeginEncounter(int resource)
        {
            if (resource != _previousResource)
                throw new InvalidOperationException("Resource changed outside sampled combat actions.");

            if (resource == 0)
                ZeroResourceStarts = checked(ZeroResourceStarts + 1);
        }

        public void Observe(int resource)
        {
            if (resource < 0)
                throw new InvalidOperationException("Negative observed survival resource.");

            MinimumResource = Math.Min(MinimumResource, resource);

            var difference = (long)resource - _previousResource;

            checked
            {
                if (difference < 0)
                    Spent -= difference;
                else
                    Gained += difference;
            }

            _previousResource = resource;
        }

        public long Validate(int maximumResource, int endingResource, int attempts, long consumableRecovery)
        {
            Observe(endingResource);

            if (OpeningResource != maximumResource ||
                MinimumResource < 0 ||
                MinimumResource > endingResource ||
                endingResource > maximumResource ||
                ZeroResourceStarts > attempts)
            {
                throw new InvalidOperationException("Invalid survival resource observations.");
            }

            var naturalRecovery = Gained - consumableRecovery;

            if (naturalRecovery < 0 ||
                OpeningResource - Spent + naturalRecovery + consumableRecovery != endingResource)
            {
                throw new InvalidOperationException("Survival resource accounting failed.");
            }

            return naturalRecovery;
        }
    }

    private sealed class EnemyObservations(int openingHP)
    {
        public int MinimumHP { get; private set; } = openingHP;

        public int MaximumActionLoss { get; private set; }

        public decimal RawDamage { get; private set; }

        public long ResolvedDamage { get; private set; }

        public long ActualDamage { get; private set; }

        public long Overkill { get; private set; }

        public long Healing { get; private set; }

        public void Add(DiagnosticEncounterObserver observer, Player player, CombatSurvivalStats row)
        {
            ArgumentNullException.ThrowIfNull(observer);

            observer.Validate();

            MinimumHP = Math.Min(MinimumHP,
                Math.Min(observer.MinimumObservedHP, Math.Max(0, player.CurrentHealth)));

            MaximumActionLoss = Math.Max(MaximumActionLoss, observer.MaximumActionLoss);

            checked
            {
                RawDamage += observer.EnemyRawDamage;
                ResolvedDamage += observer.EnemyResolvedDamage;
                ActualDamage += observer.EnemyActionHPLoss;
                Overkill += observer.EnemyOverkill;

                Healing += observer.EnemyHealing;
            }

            MergeCounts(row.EnemyActions, observer.Actions);
            MergeCounts(row.EnemyBehaviors, observer.Behaviors);

            MergeCounts(row.EnemySupportSkills, observer.SupportSkills);
            MergeCounts(row.EnemySupportTypes, observer.SupportTypes);
        }

        public void Validate(CombatEnduranceStats combat)
        {
            if (RawDamage < 0M || ResolvedDamage < 0 ||
                ActualDamage < 0 || Overkill < 0 || Healing < 0)
            {
                throw new InvalidOperationException("Negative survival enemy observations.");
            }

            if (ResolvedDamage != ActualDamage + Overkill)
                throw new InvalidOperationException("Survival enemy direct damage conservation failed.");

            if (ActualDamage + combat.IncomingDoT.ActualHealthRemoved != combat.ActualPlayerHPDamage)
                throw new InvalidOperationException("Survival actual enemy HP damage does not reconcile.");

            if (MaximumActionLoss > ActualDamage)
                throw new InvalidOperationException("Maximum enemy action loss exceeds total direct HP damage.");

            if (Healing != combat.StrategyStats.Values.Sum(s => s.HealingRestored))
                throw new InvalidOperationException(
                    "Survival enemy healing does not reconcile with strategy observations.");
        }
    }

    #endregion

    #region Diagnostic Orchestration

    public static void CombatSurvivalDiagnosticLoop(IServiceProvider services, int iterations = 25,
        int maximumLevel = 20, int selectionSeed = 42, CombatSurvivalConfiguration? configuration = null,
        bool traceCombat = false, Action<string>? progress = null,
        CombatDecisionPolicy decisionPolicy = CombatDecisionPolicy.Legacy,
        DiagnosticRandomOptions? randomOptions = null)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.DiagnosticExecution, allocations: true);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (!Enum.IsDefined(decisionPolicy))
            throw new ArgumentOutOfRangeException(nameof(decisionPolicy));

        if (maximumLevel is < 1 or > MaximumSupportedLevel)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        var config = configuration ?? CombatSurvivalConfiguration.Create(maximumLevel: maximumLevel);

        config.Validate(maximumLevel);

        randomOptions ??= new DiagnosticRandomOptions();

        using var scope = services.CreateScope();

        var data = LoadDiagnosticData(scope.ServiceProvider, maximumLevel);

        DiagnosticSharedBattleScenario.ValidateOptions(scope.ServiceProvider, randomOptions,
            data.ScalingOptions.ArchetypeWeight);

        DiagnosticProfiler.SetConfiguration(
            $"Survival | Decision={decisionPolicy} | Iterations={iterations} | MaximumLevel={maximumLevel}");

        var levels = config.Levels.Order().ToArray();

        var availability = BuildAvailability(data.MonsterDao, config, levels);

        var total = CalculateExpectedSequences(data, config, availability, iterations);

        if (total == 0)
            throw new InvalidOperationException("No eligible survival configurations.");

        PrintHeader(iterations, selectionSeed, config, total, decisionPolicy, data.ScalingOptions.ArchetypeWeight, randomOptions.IsSharedWorld);

        if (randomOptions.IsSharedWorld)
        {
            var scalingWeight = data.ScalingOptions.ArchetypeWeight;

            Console.WriteLine(
                $"Shared survival: BaseSeed={randomOptions.BaseSeed}; SeedVersion={DiagnosticSeedGenerator.SharedVersion}; FingerprintVersion={DiagnosticWorldFingerprintHelper.Version}; zero-based iterations.");
            Console.WriteLine($"Shared survival scaling weight: {scalingWeight:F2}");

            Console.WriteLine(scalingWeight == 0M
                ? "Shared survival contract: identical opponent identities and complete generated opponent statistics."
                : "Shared survival contract: identical opponent identities with archetype-specific scaled statistics.");

            Console.WriteLine("Opponent generation is paired by encounter attempt index.");
            Console.WriteLine(
                "Sequence lengths, combat simulation and outcomes remain independent across configurations.");
        }

        var reportInterval = Math.Max(1, total / 100);

        var reporter = new DiagnosticProgressReporter("CombatSurvival", total, progress, reportInterval);

        reporter.Report(
            $"{decisionPolicy} | {levels.Length} levels | {data.Archetypes.Count} archetypes | " +
            $"{config.GearProfiles.Count()} gear profiles | {total:N0} survival sequences");

        long completedSequences = 0;
        long completedEncounters = 0;
        long completedKills = 0;
        long completedRounds = 0;

        foreach (var level in levels)
        {
            RunLevel(services, data, config, level, availability[level], iterations,
                selectionSeed, traceCombat, decisionPolicy, reporter,
                ref completedSequences, ref completedEncounters, ref completedKills, ref completedRounds,
                randomOptions);
        }

        ValidateCount(total, completedSequences, "Survival completed sequence count");

        ValidateCount(reporter.Total, reporter.Completed, "Survival progress sequence count");

        ValidateCount(completedSequences, reporter.Completed, "Survival recorded sequence count");

        PrintCompletionSummary(completedSequences, completedEncounters, completedKills, completedRounds);

        Console.WriteLine("\n================ END COMBAT SURVIVAL — validation passed ================");

        reporter.Report($"All {reporter.Completed:N0} survival sequences completed and passed validation.");

        reporter.Report(
            $"{completedEncounters:N0} encounters | {completedKills:N0} kills | " +
            $"{completedRounds:N0} combat rounds");
    }

    #endregion

    #region Diagnostic Dependency Loading

    private static DiagnosticData LoadDiagnosticData(IServiceProvider provider, int maximumLevel)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.ReferenceDataRead, allocations: true);
        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(archetype => archetype.IsCore)
            .OrderBy(archetype => archetype.Id)
            .ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes.");

        if (archetypes.Select(archetype => archetype.Id).Distinct().Count() != archetypes.Count)
            throw new InvalidOperationException("Duplicate survival archetype IDs.");

        if (archetypes.Select(archetype => archetype.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() !=
            archetypes.Count)
            throw new InvalidOperationException("Duplicate survival archetype names.");

        var dao = provider.GetRequiredService<IItemDao>();

        // Retain all item types because these pools are used by both
        // equipment construction and survival supply selection.
        var pools = Enumerable.Range(1, maximumLevel).ToDictionary(
            level => level,
            level => dao.GetItemsAvailableAtLevel(level).ToList());

        var runes = LoadRunes(provider.GetRequiredService<IRecipeDao>());

        var monsterDao = provider.GetRequiredService<IMonsterDao>();

        var scalingService = provider.GetRequiredService<IMonsterScalingProfileService>();

        var scalingOptions = provider.GetRequiredService<MonsterScalingOptions>();

        return new DiagnosticData(archetypes, pools, runes, monsterDao, scalingService, scalingOptions);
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
                throw new InvalidOperationException($"Unsupported survival rune definition: {rune.Id}.");

            if (!Enum.IsDefined(rune.Element) || !Enum.IsDefined(rune.Rarity))
                throw new InvalidOperationException($"Invalid survival rune definition: {rune.Id}.");

            var key = (rune is WeaponRune, rune.Element, rune.Rarity);

            if (!runes.TryAdd(key, rune))
                throw new InvalidOperationException($"Duplicate survival rune definition: {key}.");
        }

        return runes;
    }

    #endregion

    #region Configuration and Workload

    private static Dictionary<int, Dictionary<ThreatLevel, int>> BuildAvailability(
        IMonsterDao monsterDao, CombatSurvivalConfiguration config, IEnumerable<int> levels)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalAvailabilityBuild, allocations: true);
        return levels.ToDictionary(
            level => level,
            level => config.ThreatLevels
                .Where(threat => config.IncludesThreat(level, threat))
                .ToDictionary(
                    threat => threat,
                    threat => monsterDao.GetMonstersByMaxLevelAndThreatLevel(level, threat).Count));
    }

    private static int CalculateExpectedSequences(DiagnosticData data, CombatSurvivalConfiguration config,
        IReadOnlyDictionary<int, Dictionary<ThreatLevel, int>> availability, int iterations)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalConfigurationBuild, allocations: true);
        var eligibleThreatConfigurations = availability.Values.Sum(threats =>
            threats.Count(pair => pair.Value > 0));

        return checked(eligibleThreatConfigurations *
                       data.Archetypes.Count *
                       config.GearProfiles.Count() *
                       config.CombatPolicies.Count() *
                       config.RecoveryPolicies.Count() *
                       iterations);
    }

    #endregion

    #region Level Execution

    private static void RunLevel(IServiceProvider services, DiagnosticData data, CombatSurvivalConfiguration config,
        int level, Dictionary<ThreatLevel, int> eligible, int iterations, int selectionSeed,
        bool traceCombat, CombatDecisionPolicy decisionPolicy, DiagnosticProgressReporter reporter,
        ref long completedSequences, ref long completedEncounters, ref long completedKills, ref long completedRounds,
        DiagnosticRandomOptions randomOptions)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.DiagnosticLevel, allocations: true);
        var sharedProfile = data.ScalingService.CreateSharedProfile(level);

        sharedProfile.Validate();

        var scalingProfiles = data.Archetypes.ToDictionary(
            archetype => archetype.Id,
            archetype => data.ScalingService.CreateProfileFromTemplate(archetype, level));

        foreach (var profile in scalingProfiles.Values)
            profile.Validate();

        PrintAvailability(level, eligible);

        MonsterScalingProfileReporter.PrintProfiles(level, data.Archetypes, sharedProfile,
            scalingProfiles, data.ScalingOptions.ArchetypeWeight);

        // Mean kill counts and comparison calculations remain decimal.
        var comparisons = new Dictionary<(string Archetype, GearProfile Gear, CombatPolicy Policy,
            ThreatLevel Threat, SurvivalRecoveryPolicy Recovery), decimal>();

        var expectedLevelSequences = checked((long)eligible.Count(pair => pair.Value > 0) *
                                             data.Archetypes.Count *
                                             config.GearProfiles.Count() *
                                             config.CombatPolicies.Count() *
                                             config.RecoveryPolicies.Count() *
                                             iterations);

        var previousSequences = completedSequences;
        var sharedValidation = randomOptions.IsSharedWorld ? new SurvivalWorldValidation() : null;

        foreach (var archetype in data.Archetypes)
        foreach (var profile in config.GearProfiles)
        foreach (var policy in config.CombatPolicies)
        foreach (var threat in eligible.Where(pair => pair.Value > 0).Select(pair => pair.Key))
        {
            var scalingProfile = scalingProfiles[archetype.Id];

            var killLimit = config.KillLimits[threat];

            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(killLimit);

            var rows = new Dictionary<SurvivalRecoveryPolicy, CombatSurvivalStats>();

            foreach (var recovery in config.RecoveryPolicies)
            {
                var configuration = new SequenceConfiguration(archetype, profile, policy, threat, recovery, killLimit);

                var row = RunConfiguration(services, data, configuration, scalingProfile, level,
                    iterations, selectionSeed, traceCombat, decisionPolicy, reporter, randomOptions, sharedValidation);

                using (DiagnosticProfiler.Measure(ProfileArea.SurvivalAccountingValidation, allocations: true))
                    ValidateAggregate(row, iterations, killLimit);

                rows.Add(recovery, row);

                using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration, allocations: true))
                    PrintRow(level, archetype.Name, profile, policy, threat, recovery, row, killLimit);

                comparisons.Add((archetype.Name, profile, policy, threat, recovery), row.Kills.Mean);

                checked
                {
                    completedSequences += iterations;
                    completedEncounters += (long)row.Attempts.Sum;
                    completedKills += (long)row.Kills.Sum;
                    completedRounds += (long)row.Rounds.Sum;
                }
            }

            PrintComparisons(rows);
        }

        ValidateCount(expectedLevelSequences, completedSequences - previousSequences,
            $"Level {level:D2} survival sequence count");

        PrintLevelComparisons(comparisons);
        sharedValidation?.WriteSummary(level);

        reporter.Report($"Level {level:D2} completed and passed validation | " +
                        $"{expectedLevelSequences:N0} survival sequences");
    }

    private static CombatSurvivalStats RunConfiguration(IServiceProvider services, DiagnosticData data,
        SequenceConfiguration configuration, MonsterScalingProfile scalingProfile,
        int level, int iterations, int selectionSeed, bool traceCombat,
        CombatDecisionPolicy decisionPolicy, DiagnosticProgressReporter reporter, DiagnosticRandomOptions randomOptions,
        SurvivalWorldValidation? sharedValidation)
    {
        using var archetypeScope =
            DiagnosticProfiler.BeginArchetype(configuration.Archetype.Name, configuration.Policy.ToString());
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.DiagnosticConfiguration, allocations: true);
        var row = new CombatSurvivalStats();

        for (var iteration = 0; iteration < iterations; iteration++)
        {
            var previousSequences = row.Kills.Count;

            try
            {
                RunSample(services, data, configuration, scalingProfile, level, iteration,
                    selectionSeed, traceCombat, decisionPolicy, row, randomOptions, sharedValidation);

                if (row.Kills.Count != checked(previousSequences + 1))
                    throw new InvalidOperationException("Survival sequence did not record exactly one outcome.");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Survival diagnostic failed: level={level}, sample={iteration + 1}, " +
                    $"decision={decisionPolicy}, {ConfigurationLabel(configuration)}.", ex);
            }

            reporter.Advance(
                $"L{level:D2} | {ConfigurationLabel(configuration)} | Iteration {iteration + 1}/{iterations}");
        }

        ValidateCount(iterations, row.Kills.Count, "Survival configuration sequence count");
        if (randomOptions.IsSharedWorld)
            ValidateCount(iterations, row.SharedSequenceCount, "Shared survival sequence count");

        return row;
    }

    #endregion

    #region Sample Preparation

    private static void RunSample(IServiceProvider services, DiagnosticData data,
        SequenceConfiguration configuration, MonsterScalingProfile scalingProfile,
        int level, int iteration, int selectionSeed, bool traceCombat,
        CombatDecisionPolicy decisionPolicy, CombatSurvivalStats row, DiagnosticRandomOptions randomOptions,
        SurvivalWorldValidation? sharedValidation)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.DiagnosticSample, allocations: true);
        IServiceScope sampleScope;
        using (DiagnosticProfiler.Measure(ProfileArea.DiagnosticScopeCreation, allocations: true))
            sampleScope = services.CreateScope();
        using var runScope = sampleScope;
        DiagnosticProfiler.Add(ProfileCount.SurvivalServiceScopesCreated);

        var provider = runScope.ServiceProvider;

        var scenario = randomOptions.IsSharedWorld
            ? new DiagnosticScenarioKey(randomOptions.BaseSeed, "survival", null, iteration, level,
                configuration.Threat.ToString())
            : null;
        using var world = scenario == null
            ? null
            : new DiagnosticWorldSeedContext(provider.GetRequiredService<DiagnosticRandomContext>(), scenario,
                configuration.Archetype.Id, configuration.Policy);
        using var fingerprints = scenario == null ? null : new DiagnosticWorldFingerprintHelper(scenario);
        using var growthFingerprints = world == null
            ? null
            : new DiagnosticWorldFingerprintHelper(world.CreateRelatedScenario(0, "player-growth"));
        using var preparationFingerprints = world == null
            ? null
            : new DiagnosticWorldFingerprintHelper(world.CreateRelatedScenario(level, "preparation"));
        var runtimeRandom = world == null ? null : provider.GetRequiredService<IRandomProvider>();
        var factory = provider.GetRequiredService<IMonsterFactory>();

        var coordinator = provider.GetRequiredService<CombatRoundCoordinator>();

        var skillHelper = provider.GetRequiredService<CombatSkillHelper>();

        var scalingWeight = data.ScalingOptions.ArchetypeWeight;

        var player = CreatePlayer(configuration.Archetype, level, world, runtimeRandom, growthFingerprints,
            scalingWeight);

        Loadout gear;
        using (DiagnosticProfiler.Measure(ProfileArea.DiagnosticLoadoutPreparation, allocations: true))
            gear = BuildLoadout(player, configuration.Gear, level, iteration,
                configuration.Archetype.Id, selectionSeed, data.Pools, data.Runes, world, runtimeRandom);
        DiagnosticProfiler.Add(ProfileCount.SurvivalLoadoutsPrepared);

        var supplySeed = GetSupplySeed(selectionSeed, level, iteration, configuration.Archetype.Id);

        var random = new System.Random(supplySeed);

        using (DiagnosticProfiler.Measure(ProfileArea.DiagnosticSupplyPreparation, allocations: true))
            AddSupplies(player, data.Pools[level], configuration.Recovery, random, world, runtimeRandom,
                preparationFingerprints);
        DiagnosticProfiler.Add(ProfileCount.SurvivalSupplyPreparationOperations);
        if (preparationFingerprints != null)
        {
            preparationFingerprints.Record(DiagnosticRandomDomain.ArmorSelection,
                gear.Items.OfType<Armor>().Select(DescribeEquipment).ToArray(), (int)configuration.Gear);
            preparationFingerprints.RecordArchetypeSpecific(DiagnosticRandomDomain.WeaponSelection,
                DescribeEquipment(gear.Weapon),
                configuration.Archetype.Id, scalingWeight, (int)configuration.Gear,
                (int)player.Archetype.ArchetypeType);
        }

        player.ActiveEffectManager.ClearAll();

        player.CurrentHealth = player.MaxHealth;

        player.RecoverAllResourcePower();

        player.ClearActionItems();

        ValidateOpeningState(player, gear);

        RunSequence(player, gear, factory, coordinator, skillHelper, configuration.Policy,
            configuration.Threat, configuration.Recovery, configuration.KillLimit,
            row, traceCombat, decisionPolicy, scalingProfile, world, fingerprints, scalingWeight);
        if (fingerprints != null)
        {
            DiagnosticWorldFingerprintResult[] events;
            using (DiagnosticProfiler.Measure(ProfileArea.SurvivalFingerprintAggregation, allocations: true))
                events = growthFingerprints!.GetResults().Concat(preparationFingerprints!.GetResults())
                    .Concat(fingerprints.GetResults()).ToArray();
            using (DiagnosticProfiler.Measure(ProfileArea.DiagnosticSharedWorldValidation, allocations: true))
                sharedValidation!.Observe(events, configuration, row, level, scalingWeight);
            using var reportingScope = DiagnosticProfiler.Measure(ProfileArea.ReportGeneration, allocations: true);
            Console.WriteLine(
                $"SHARED SURVIVAL | Level={level} | Iteration={iteration} | Archetype={configuration.Archetype.Id} | Gear={configuration.Gear} | Policy={configuration.Policy} | Threat={configuration.Threat} | Recovery={configuration.Recovery} | Decision={decisionPolicy} | ScalingWeight={scalingWeight:F2} | ScenarioSeed={world!.ScenarioSeed} | SimulationSeed={world.SimulationSeed} | ScopedDraws={world.DrawCount} | Kills={row.LastSharedKills} | Attempts={row.LastSharedAttempts} | Outcome={row.LastSharedOutcome}");
            foreach (var observation in events) DiagnosticWorldFingerprintHelper.WriteResult(Console.Out, observation);
        }
    }

    private static Player CreatePlayer(Archetype archetype, int level, DiagnosticWorldSeedContext? world,
        IRandomProvider? runtimeRandom, DiagnosticWorldFingerprintHelper? fingerprints, decimal scalingWeight)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.DiagnosticPlayerCreation, allocations: true);
        var player = runtimeRandom == null ? new Player() : new Player(runtimeRandom);
        using (world?.BeginEvent(fingerprints!.Scenario, DiagnosticRandomDomain.PlayerInitialization, 1))
        {
            player.Name = $"Survival {archetype.Name}";
            player.ArchetypeId = archetype.Id;
            player.Archetype = archetype.CreateRuntimeArchetype(1, runtimeRandom);
            player.Initialize();
        }

        fingerprints?.Record(DiagnosticRandomDomain.PlayerInitialization,
            new { player.Inventory.Gold, player.Inventory.Capacity }, 1);
        while (player.Level < level)
        {
            using var growthScope = DiagnosticProfiler.Measure(ProfileArea.DiagnosticPlayerGrowth, allocations: true);
            var beforeGold = player.Inventory.Gold;
            using (world?.BeginEvent(fingerprints!.Scenario, DiagnosticRandomDomain.PlayerLevelUp, player.Level + 1))
                player.LevelUp();
            fingerprints?.Record(DiagnosticRandomDomain.PlayerLevelUp,
                new { Gold = player.Inventory.Gold - beforeGold }, player.Level);
            DiagnosticProfiler.Add(ProfileCount.SurvivalPlayerGrowthOperations);
        }

        if (player.Level != level)
            throw new InvalidOperationException("Survival player level does not reconcile.");

        if (player.MaxHealth <= 0)
            throw new InvalidOperationException("Invalid survival player maximum health.");

        if (player.Archetype.MaxResource < 0 || player.Archetype.RecoveryRate < 0)
            throw new InvalidOperationException("Invalid survival player resource profile.");

        fingerprints?.RecordArchetypeSpecific(DiagnosticRandomDomain.PlayerLevelUp, new
        {
            player.MaxHealth,
            player.Archetype.MaxResource,
            player.Archetype.RecoveryRate,
            player.Archetype.AttackBonus,
            player.Archetype.MagicBonus,
            player.Archetype.DefenseBonus,
            player.Archetype.ResistanceBonus,
            player.Archetype.Speed,
            player.Inventory.Capacity
        }, archetype.Id, scalingWeight, level, archetype.Id);

        // Preserve the existing diagnostic capacity override.
        player.Inventory.Capacity = DiagnosticInventoryCapacity;

        return player;
    }

    private static void ValidateOpeningState(Player player, Loadout gear)
    {
        using var profileScope =
            DiagnosticProfiler.Measure(ProfileArea.SurvivalAccountingValidation, allocations: true);
        if (player.CurrentHealth != player.MaxHealth)
            throw new InvalidOperationException("Survival sequence did not begin at full health.");

        if (player.Archetype.CurrentResource != player.Archetype.MaxResource)
            throw new InvalidOperationException("Survival sequence did not begin with full resources.");

        if (player.ActiveEffectManager.ActiveEffects.Any())
            throw new InvalidOperationException("Survival sequence retained active combat effects.");

        if (gear.Items.Any(item => item.Durability < 0))
            throw new InvalidOperationException("Invalid opening survival equipment durability.");

        if (player.Inventory.Items.OfType<Consumable>().Any(item => item.Durability <= 0 || item.Power <= 0))
            throw new InvalidOperationException("Invalid opening survival consumable.");
    }

    #endregion

    #region Survival Sequence

    private static void RunSequence(Player player, Loadout gear, IMonsterFactory factory,
        CombatRoundCoordinator coordinator, CombatSkillHelper skillHelper, CombatPolicy policy,
        ThreatLevel threat, SurvivalRecoveryPolicy recovery, int cap, CombatSurvivalStats row,
        bool traceCombat, CombatDecisionPolicy decisionPolicy, MonsterScalingProfile scalingProfile,
        DiagnosticWorldSeedContext? world, DiagnosticWorldFingerprintHelper? fingerprints, decimal scalingWeight)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalSequence, allocations: true);
        ArgumentNullException.ThrowIfNull(scalingProfile);
        ArgumentNullException.ThrowIfNull(row);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);

        scalingProfile.Validate();

        if (traceCombat)
        {
            Console.WriteLine(
                $"MONSTER SCALING: {player.Archetype.Name}, Level {player.Level}, Threat {threat}, " +
                $"Reference damage {scalingProfile.BaseDamage:F2}, Reference HP {scalingProfile.MaxHealth}");
        }

        var combat = new CombatEnduranceStats();

        var openingHP = player.CurrentHealth;

        var openingDurability = GetDurability(gear);

        var resource = new ResourceObservations(player.Archetype.CurrentResource);

        var enemy = new EnemyObservations(openingHP);

        var supplies = CaptureSupplies(player);

        long freeHealing = 0;
        long freeDurability = 0;
        long wear = 0;

        var kills = 0;
        var attempts = 0;
        var mutualDefeats = 0;

        var outcome = SurvivalOutcome.KillLimit;

        while (kills < cap)
        {
            if (kills > 0)
            {
                using var recoveryScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalRecovery, allocations: true);
                var restored = RecoverBetweenEncounters(player, gear.Items, recovery);
                DiagnosticProfiler.Add(ProfileCount.SurvivalRecoveryOperations);

                if (restored.Health < 0 || restored.Durability < 0)
                    throw new InvalidOperationException("Negative free survival recovery.");

                checked
                {
                    freeHealing += restored.Health;
                    freeDurability += restored.Durability;
                }
            }

            Monster monster;
            using (world?.BeginEvent(DiagnosticRandomDomain.OpponentGeneration, attempts))
                monster = CreateOpponent(factory, player, threat, scalingProfile);
            DiagnosticProfiler.Add(ProfileCount.SurvivalOpponentsGenerated);
            if (fingerprints != null)
            {
                if (scalingWeight == 0M)
                {
                    fingerprints.Record(DiagnosticRandomDomain.OpponentGeneration, DescribeOpponent(monster), attempts);
                }
                else
                {
                    fingerprints.Record(DiagnosticRandomDomain.OpponentGeneration,
                        DiagnosticSharedBattleScenario.DescribeOpponentIdentity(monster), attempts);

                    fingerprints.RecordArchetypeSpecific(DiagnosticRandomDomain.OpponentGeneration,
                        DescribeOpponent(monster), player.ArchetypeId, scalingWeight, attempts);
                }
            }

            var monsters = new List<Monster> { monster };

            PrepareArena(player, monster, monsters);

            attempts = checked(attempts + 1);
            DiagnosticProfiler.Add(ProfileCount.SurvivalEncountersAttempted);

            resource.BeginEncounter(player.Archetype.CurrentResource);

            row.EnemyOpeningHP.Add(monster.MaxHealth);
            row.EnemyOpeningAttack.Add(monster.AttackPower);

            var beforeDurability = GetDurability(gear);

            var beforeRepair = combat.DurabilityRestored;

            var observer = new DiagnosticEncounterObserver(player, monsters);

            var roundsBeforeEncounter = combat.Rounds;
            EncounterOutcome encounter;
            using (world?.BeginEvent(DiagnosticRandomDomain.Combat, attempts - 1))
                encounter = ExecuteEncounter(player, monsters, coordinator, skillHelper,
                    policy, combat, observer, resource, traceCombat, decisionPolicy);

            DiagnosticProfiler.Add(ProfileCount.SurvivalCombatRoundsCompleted, combat.Rounds - roundsBeforeEncounter);
            using (DiagnosticProfiler.Measure(ProfileArea.SurvivalOutcomeAccounting, allocations: true))
                enemy.Add(observer, player, row);

            var encounterRepair = combat.DurabilityRestored - beforeRepair;

            var encounterWear = beforeDurability + encounterRepair - GetDurability(gear);

            if (encounterRepair < 0 || encounterWear < 0)
                throw new InvalidOperationException("Invalid survival encounter durability accounting.");

            wear = checked(wear + encounterWear);

            if (encounter == EncounterOutcome.Victory)
            {
                ValidateVictory(player, monster);

                kills = checked(kills + 1);
                DiagnosticProfiler.Add(ProfileCount.SurvivalOpponentsDefeated);

                RecordKillMilestone(row, player, combat, kills);

                continue;
            }

            outcome = encounter switch
            {
                EncounterOutcome.Death => SurvivalOutcome.Death,
                EncounterOutcome.Stall or EncounterOutcome.WeaponlessStall => SurvivalOutcome.Stall,
                EncounterOutcome.Timeout => SurvivalOutcome.Timeout,
                _ => throw new InvalidOperationException("Unknown encounter outcome.")
            };

            if (outcome == SurvivalOutcome.Death)
            {
                if (monster.CurrentHealth <= 0)
                    mutualDefeats = checked(mutualDefeats + 1);

                RecordDeath(row, monster, observer, supplies);
            }
            else if (monster.CurrentHealth <= 0)
            {
                throw new InvalidOperationException(
                    "Survival encounter stalled or timed out with a defeated opponent.");
            }

            break;
        }

        var endingHP = Math.Max(0, player.CurrentHealth);

        var endingDurability = GetDurability(gear);

        var endingResource = player.Archetype.CurrentResource;

        long naturalRecovery;
        using (DiagnosticProfiler.Measure(ProfileArea.SurvivalAccountingValidation, allocations: true))
        {
            ValidateSupplies(supplies);

            ValidateRun(kills, attempts, cap, outcome, combat, openingHP, endingHP,
                freeHealing, wear, freeDurability, openingDurability, endingDurability,
                Consumed(supplies, ConsumableType.Health),
                Consumed(supplies, ConsumableType.Durability),
                Consumed(supplies, ConsumableType.Resource),
                recovery);

            combat.ValidateCombatAccounting();

            combat.OutgoingDoT.ValidateCompleteHealthAccounting();
            combat.IncomingDoT.ValidateCompleteHealthAccounting();

            enemy.Validate(combat);

            ValidateSequenceDeaths(outcome, combat);

            ValidateCount(kills + mutualDefeats, combat.DiagnosticMonstersKilled, "Survival sequence monster defeats");

            naturalRecovery = resource.Validate(player.Archetype.MaxResource, endingResource,
                attempts, combat.ResourceRestored);
        }

        RecordSequence(row, player, gear, combat, enemy, resource, supplies,
            kills, attempts, outcome, openingHP, endingHP, freeHealing, freeDurability,
            wear, naturalRecovery);

        if (world != null) row.RecordSharedSequence(kills, attempts, outcome);
        player.CurrentRoom = null;
        DiagnosticProfiler.Add(ProfileCount.SurvivalSequences);
    }

    #endregion

    #region Opponent and Arena Preparation

    private static Monster CreateOpponent(IMonsterFactory factory, Player player,
        ThreatLevel threat, MonsterScalingProfile scalingProfile)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalOpponentGeneration, allocations: true);
        var monster = factory.GenerateMonsterByThreat(player.Level, threat, scalingProfile);

        if (monster.Level != player.Level ||
            monster.ThreatLevel != threat ||
            monster.CurrentHealth != monster.MaxHealth ||
            monster.CurrentHealth <= 0)
        {
            throw new InvalidOperationException("Invalid generated survival opponent.");
        }

        if (monster.AttackPower < 0M ||
            monster.DefensePower < 0M ||
            monster.Resistance < 0M ||
            monster.AggressionLevel < 0M)
        {
            throw new InvalidOperationException("Invalid generated survival opponent statistics.");
        }

        if (monster is BossMonster boss && boss.CurrentPhase != 1)
            throw new InvalidOperationException("Generated survival boss did not begin in phase one.");

        return monster;
    }

    private static void PrepareArena(Player player, Monster monster, List<Monster> monsters)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalArenaPreparation, allocations: true);
        var room = new Room
        {
            Name = "Survival arena",
            Monsters = monsters
        };

        monster.Room = room;

        player.CurrentRoom = room;
    }

    private static void ValidateVictory(Player player, Monster monster)
    {
        if (player.CurrentHealth <= 0 || monster.CurrentHealth > 0)
            throw new InvalidOperationException("Invalid survival victory.");

        if (monster is BossMonster boss && boss.CurrentPhase != MAXIMUM_PHASES)
            throw new InvalidOperationException("Survival victory recorded before the final boss phase was defeated.");
    }

    #endregion

    #region Encounter Observation

    private static EncounterOutcome ExecuteEncounter(Player player, List<Monster> monsters,
        CombatRoundCoordinator coordinator, CombatSkillHelper skillHelper, CombatPolicy policy,
        CombatEnduranceStats combat, DiagnosticEncounterObserver observer,
        ResourceObservations resource, bool traceCombat, CombatDecisionPolicy decisionPolicy)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalEncounter, allocations: true);
        var resourceBeforeEncounter = player.Archetype.CurrentResource;

        var firstResourceObservation = true;

        void ObserveEncounterResource(int currentResource)
        {
            if (firstResourceObservation && currentResource != resourceBeforeEncounter)
                throw new InvalidOperationException("Resource was reset at the encounter boundary.");

            firstResourceObservation = false;

            resource.Observe(currentResource);
        }

        coordinator.MonsterAttackResolved += observer.AttackResolved;

        coordinator.MonsterSupportResolved += observer.SupportResolved;

        EncounterOutcome encounter;

        try
        {
            encounter = DiagnosticCombatSimulator.Encounter(
                player, monsters, coordinator, skillHelper, policy, combat, traceCombat,
                onRoundStarted: observer.RoundStarted,
                onRoundCompleted: observer.RoundCompleted,
                beforeCleanup: observer.EncounterCompleted,
                onBeforeMonsterTurn: observer.BeforeMonsterTurn,
                restoreResource: false,
                onResourceObserved: ObserveEncounterResource,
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

        if (firstResourceObservation)
            throw new InvalidOperationException("Survival encounter did not record resource observations.");

        observer.Validate();

        // Include the final resource state without restoring resources.
        resource.Observe(player.Archetype.CurrentResource);

        return encounter;
    }

    #endregion

    #region Consumable Accounting

    private static List<SupplySnapshot> CaptureSupplies(Player player)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalSupplySnapshot, allocations: true);
        var supplies = player.Inventory.Items.OfType<Consumable>()
            .Select(item => new SupplySnapshot(item, item.Durability))
            .ToList();

        var references = new HashSet<Consumable>(ReferenceEqualityComparer.Instance);

        foreach (var supply in supplies)
        {
            supply.Validate();

            if (!references.Add(supply.Item))
                throw new InvalidOperationException("Duplicate runtime survival consumable reference.");
        }

        return supplies;
    }

    private static int Remaining(IEnumerable<SupplySnapshot> supplies, ConsumableType type)
    {
        return supplies.Where(supply => supply.Item.ConsumableType == type)
            .Sum(supply => supply.RemainingCharges);
    }

    private static int Consumed(IEnumerable<SupplySnapshot> supplies, ConsumableType type)
    {
        return supplies.Where(supply => supply.Item.ConsumableType == type)
            .Sum(supply => supply.ConsumedCharges);
    }

    private static void ValidateSupplies(IEnumerable<SupplySnapshot> supplies)
    {
        foreach (var supply in supplies)
            supply.Validate();
    }

    private static long GetDurability(Loadout gear)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalDurabilitySnapshot, allocations: true);
        if (gear.Items.Any(item => item.Durability < 0))
            throw new InvalidOperationException("Negative survival equipment durability.");

        return gear.Items.Sum(item => (long)item.Durability);
    }

    #endregion

    #region Kill Milestones

    private static void RecordKillMilestone(CombatSurvivalStats row, Player player,
        CombatEnduranceStats combat, int kills)
    {
        var healthPercentage = 100M * player.CurrentHealth / player.MaxHealth;

        if (healthPercentage is <= 0M or > 100M)
            throw new InvalidOperationException("Invalid survival milestone health.");

        Get(row.HPAfterKill, kills).Add(healthPercentage);

        Get(row.RoundsAfterKill, kills).Add(combat.Rounds);

        Get(row.ResourceAfterKill, kills).Add(player.Archetype.CurrentResource);
    }

    #endregion

    #region Death Attribution

    private static void RecordDeath(CombatSurvivalStats row, Monster monster,
        DiagnosticEncounterObserver observer, IReadOnlyList<SupplySnapshot> supplies)
    {
        if (Remaining(supplies, ConsumableType.Health) > 0)
            row.DeathsWithHealing++;

        var attribution = observer.DeathAttribution;

        Increment(row.DeathSources, GetDeathSource(observer));

        Increment(row.DeathCauses, attribution?.Cause ?? PlayerDeathCause.Unknown);

        if (attribution?.HasMonsterAttribution == true && attribution.Behavior is { } behavior)
            Increment(row.DeathsByBehavior, behavior);

        if (attribution?.Cause == PlayerDeathCause.ElementalDoT && attribution.Element is { } element)
            Increment(row.DoTDeathsByElement, element);

        if (monster is BossMonster boss)
            Increment(row.BossDeathPhases, boss.CurrentPhase);
    }

    private static string GetDeathSource(DiagnosticEncounterObserver observer)
    {
        var attribution = observer.DeathAttribution;

        if (attribution == null)
            return "Unattributed";

        return attribution.Cause switch
        {
            PlayerDeathCause.BasicAttack when attribution.PrecedingSupportSkillName != null =>
                $"Basic after support: {attribution.PrecedingSupportSkillName}",

            PlayerDeathCause.BasicAttack => "Basic attack",

            PlayerDeathCause.DamageSkill => $"Damage skill: {attribution.SkillName}",

            PlayerDeathCause.UltimateSkill => $"Ultimate: {attribution.SkillName}",

            PlayerDeathCause.BossSkill => $"Signature: {attribution.SkillName}",

            PlayerDeathCause.ElementalDoT => attribution.Element is { } element
                ? $"DoT: {element}"
                : "DoT",

            _ => "Unattributed"
        };
    }

    private static void ValidateSequenceDeaths(SurvivalOutcome outcome, CombatEnduranceStats combat)
    {
        var expectedDeaths = outcome == SurvivalOutcome.Death ? 1L : 0L;

        var observedDeaths = checked(combat.AttributedPlayerDeaths + combat.UnattributedPlayerDeaths);

        ValidateCount(expectedDeaths, observedDeaths, "Survival player death attribution count");

        if (combat.IncomingDoT.LethalTicks > expectedDeaths)
            throw new InvalidOperationException("Survival lethal incoming DoT exceeds player deaths.");

        ValidateCount(combat.OutgoingDoT.LethalTicks, combat.DotKills,
            "Survival outgoing lethal DoT count");

        if (combat.DirectHitKills + combat.DotKills > combat.DiagnosticMonstersKilled)
            throw new InvalidOperationException("Survival lethal attack classifications exceed monster defeats.");
    }

    #endregion

    #region Sequence Statistics Recording

    private static void RecordSequence(CombatSurvivalStats row, Player player, Loadout gear,
        CombatEnduranceStats combat, EnemyObservations enemy, ResourceObservations resource,
        IReadOnlyList<SupplySnapshot> supplies, int kills, int attempts, SurvivalOutcome outcome,
        int openingHP, int endingHP, long freeHealing, long freeDurability,
        long wear, long naturalRecovery)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.SurvivalOutcomeAccounting, allocations: true);
        row.RecordOutcome(kills, attempts, outcome);

        RecordResourceStatistics(row, player, resource, naturalRecovery);

        RecordHealthStatistics(row, combat, enemy, openingHP, endingHP, freeHealing);

        RecordInitiativeStatistics(row, combat);

        RecordCombatEffectiveness(row, combat);

        RecordPlayerActivity(row, combat);

        RecordRecoveryStatistics(row, combat);

        RecordEquipmentStatistics(row, gear, combat, freeDurability, wear);

        RecordRemainingSupplies(row, supplies);

        RecordEnemyStatistics(row, enemy);

        // These record the new detailed accounting measurements and
        // structured combat observations exactly once per sequence.
        row.RecordCombatAccounting(combat);

        row.RecordEnemyDamage(enemy.RawDamage, enemy.ResolvedDamage,
            enemy.ActualDamage, enemy.Overkill);
    }

    private static void RecordResourceStatistics(CombatSurvivalStats row, Player player,
        ResourceObservations resource, long naturalRecovery)
    {
        row.ResourceSpent.Add(resource.Spent);

        row.NaturalResourceRecovery.Add(naturalRecovery);

        row.OpeningResource.Add(resource.OpeningResource);

        row.MinimumObservedResource.Add(resource.MinimumResource);

        row.EndingResource.Add(player.Archetype.CurrentResource);

        row.ZeroResourceStarts.Add(resource.ZeroResourceStarts);
    }

    private static void RecordHealthStatistics(CombatSurvivalStats row, CombatEnduranceStats combat,
        EnemyObservations enemy, int openingHP, int endingHP, long freeHealing)
    {
        row.EarlyDeaths += combat.DeathBeforeFirstAction;

        row.Rounds.Add(combat.Rounds);

        row.OpeningHP.Add(openingHP);

        row.EndingHP.Add(endingHP);

        row.MinimumObservedHP.Add(enemy.MinimumHP);

        row.HealthLost.Add(combat.HealthLost);

        row.ConsumableHealing.Add(combat.HealthRestoredByConsumables);

        row.SkillHealing.Add(combat.HealthRestoredBySkills);

        row.FreeHealing.Add(freeHealing);
    }

    private static void RecordInitiativeStatistics(CombatSurvivalStats row, CombatEnduranceStats combat)
    {
        row.InitiativeRounds.Add(combat.InitiativeRounds);

        row.PlayerFirstRounds.Add(combat.PlayerFirstRounds);

        row.PlayerFirstEncounters.Add(combat.PlayerFirstEncounters);

        row.ObservedCombatEncounters.Add(combat.ObservedCombatEncounters);

        row.InitiativeTies.Add(combat.InitiativeTies);

        row.PlayerEffectiveSpeedTotal.Add(combat.PlayerEffectiveSpeedTotal);

        row.PlayerEffectiveSpeedSamples.Add(combat.PlayerEffectiveSpeedSamples);

        row.MonsterEffectiveSpeedTotal.Add(combat.MonsterEffectiveSpeedTotal);

        row.MonsterEffectiveSpeedSamples.Add(combat.MonsterEffectiveSpeedSamples);
    }

    private static void RecordCombatEffectiveness(CombatSurvivalStats row, CombatEnduranceStats combat)
    {
        row.ExecutedEnemyTurns.Add(combat.ExecutedEnemyTurns);

        row.ScheduledEnemyTurnsSkipped.Add(combat.ScheduledEnemyTurnsSkipped);

        row.EnemyActionsPreventedByDefeat.Add(combat.EnemyActionsPreventedByDefeat);

        row.EnemyTurnsPreventedByDefeat.Add(combat.EnemyTurnsPreventedByDefeat);

        row.MonstersDefeatedBeforeFirstAction.Add(combat.MonstersDefeatedBeforeFirstAction);

        row.EnemyAttackAttempts.Add(combat.EnemyAttackAttempts);

        row.EnemyAttacksLanded.Add(combat.EnemyAttacksLanded);

        row.DodgedEnemyAttacks.Add(combat.DodgedEnemyAttacks);

        row.DodgedPlayerAttacks.Add(combat.DodgedPlayerAttacks);

        row.OneHitKills.Add(combat.OneHitKills);

        row.OneRoundVictories.Add(combat.OneRoundVictories);

        row.DamageFreeVictories.Add(combat.DamageFreeVictories);

        row.DiagnosticMonstersKilled.Add(combat.DiagnosticMonstersKilled);

        row.BasicAttackResolvedDamage.Add(combat.BasicAttackResolvedDamage);

        row.DirectHitKills.Add(combat.DirectHitKills);

        row.ActualPlayerHPDamage.Add(combat.ActualPlayerHPDamage);

        row.DirectDamage.Add(combat.DamageDealt);

        row.DirectElemental.Add(combat.ElementalDamageDealt);

        // Retain the legacy scalar damage measurements used by the reporter.
        // Detailed DoT observations are merged by RecordCombatAccounting().
        row.OutgoingDot.Add(combat.OutgoingDoT.FinalDamage);

        row.IncomingDot.Add(combat.IncomingDoT.FinalDamage);

        row.DotKills.Add(combat.OutgoingDoT.LethalTicks);
    }

    private static void RecordPlayerActivity(CombatSurvivalStats row, CombatEnduranceStats combat)
    {
        row.Attacks.Add(combat.Attacks);

        row.Skills.Add(combat.Skills);

        row.Ultimates.Add(combat.Ultimates);

        row.Unaffordable.Add(combat.UnaffordableSkills);

        row.Skipped.Add(combat.InferiorSkillsSkipped);
    }

    private static void RecordRecoveryStatistics(CombatSurvivalStats row, CombatEnduranceStats combat)
    {
        row.HealthUses.Add(combat.HealthUses);

        row.RepairUses.Add(combat.RepairUses);

        row.ResourceUses.Add(combat.ResourceUses);

        row.RepairRestored.Add(combat.DurabilityRestored);

        row.ResourceRestored.Add(combat.ResourceRestored);

        row.HealthWaste.Add(combat.HealthPowerWasted);

        row.EffectPrevention.Add(combat.HealthPowerPreventedByEffects);

        row.Overhealing.Add(combat.HealthPowerLostToOverhealing);

        row.RepairWaste.Add(combat.RepairPowerWasted);

        row.ResourceWaste.Add(combat.ResourcePowerWasted);
    }

    private static void RecordEquipmentStatistics(CombatSurvivalStats row, Loadout gear,
        CombatEnduranceStats combat, long freeDurability, long wear)
    {
        row.WeaponBreaks.Add(combat.WeaponBreaks);

        row.ArmorBreaks.Add(combat.ArmorBreaks);

        row.FreeDurability.Add(freeDurability);

        row.Wear.Add(wear);

        row.NoWeapon.Add(combat.NoWeaponTurns);

        row.EndWeaponDurability.Add(gear.Weapon.Durability);

        row.EndArmorDurability.Add(gear.Items.OfType<Armor>().Sum(item => (long)item.Durability));
    }

    private static void RecordRemainingSupplies(CombatSurvivalStats row,
        IReadOnlyList<SupplySnapshot> supplies)
    {
        row.EndHealthCharges.Add(Remaining(supplies, ConsumableType.Health));

        row.EndRepairCharges.Add(Remaining(supplies, ConsumableType.Durability));

        row.EndResourceCharges.Add(Remaining(supplies, ConsumableType.Resource));
    }

    private static void RecordEnemyStatistics(CombatSurvivalStats row, EnemyObservations enemy)
    {
        row.EnemyHealing.Add(enemy.Healing);

        row.MaximumEnemyActionLoss.Add(enemy.MaximumActionLoss);
    }

    #endregion

    private static object DescribeEquipment(Item item) => DiagnosticSharedBattleScenario.DescribeEquipment(item);
    private static object DescribeOpponent(Monster monster) => DiagnosticSharedBattleScenario.DescribeOpponent(monster);


    private sealed class SurvivalWorldValidation
    {
        private readonly
            Dictionary<(DiagnosticScenarioKey Scenario, string Event), (int Seed, DiagnosticRandomDomain Domain)>
            _eventSeeds = new();

        private readonly Dictionary<(DiagnosticScenarioKey Scenario, string Event),
            DiagnosticWorldFingerprintResult> _shared = new();

        private readonly Dictionary<(DiagnosticScenarioKey Scenario, string Event, int ArchetypeId, decimal
            ScalingWeight),
            DiagnosticWorldFingerprintResult> _archetypeSpecific = new();

        private readonly Dictionary<(DiagnosticScenarioKey Scenario, string Event),
            HashSet<int>> _opponentArchetypes = new();

        private long _samples;
        private long _seedMatches;
        private long _sharedMatches;
        private long _archetypeSpecificMatches;
        private long _opponentMatches;
        private long _crossArchetypeOpponentMatches;
        private long _scaledOpponentMatches;

        public void Observe(IReadOnlyList<DiagnosticWorldFingerprintResult> events,
            SequenceConfiguration configuration, CombatSurvivalStats row, int level, decimal scalingWeight)
        {
            ArgumentNullException.ThrowIfNull(events);

            if (scalingWeight is < 0M or > 1M)
                throw new ArgumentOutOfRangeException(nameof(scalingWeight));

            var archetypeId = configuration.Archetype.Id;

            ValidateCoverage(events, configuration, row, level, scalingWeight);

            foreach (var observation in events)
            {
                ValidateMetadata(observation, archetypeId, scalingWeight);
                ValidateEventSeed(observation, configuration);

                switch (observation.Scope)
                {
                    case DiagnosticWorldFingerprintScope.SharedWorld:
                        ObserveShared(observation, configuration);
                        break;

                    case DiagnosticWorldFingerprintScope.ArchetypeSpecific:
                        ObserveArchetypeSpecific(observation, configuration, scalingWeight);
                        break;

                    default:
                        throw new InvalidOperationException(
                            $"Unsupported survival fingerprint scope: {observation.Scope}.");
                }
            }

            _samples++;
        }

        private static void ValidateCoverage(IReadOnlyList<DiagnosticWorldFingerprintResult> events,
            SequenceConfiguration configuration, CombatSurvivalStats row, int level, decimal scalingWeight)
        {
            if (events.Count == 0)
                throw new InvalidOperationException("Missing survival fingerprint observations.");

            var unique =
                new HashSet<(DiagnosticScenarioKey Scenario, string Event, DiagnosticWorldFingerprintScope Scope)>();

            foreach (var observation in events)
            {
                if (!unique.Add((observation.Scenario, observation.EventIdentity, observation.Scope)))
                    throw new InvalidOperationException(
                        $"Duplicate survival fingerprint observation: {observation.EventIdentity}, scope={observation.Scope}.");
            }

            var sharedOpponents = events.Where(e =>
                e.Domain == DiagnosticRandomDomain.OpponentGeneration &&
                e.Scope == DiagnosticWorldFingerprintScope.SharedWorld).ToArray();

            var scaledOpponents = events.Where(e =>
                e.Domain == DiagnosticRandomDomain.OpponentGeneration &&
                e.Scope == DiagnosticWorldFingerprintScope.ArchetypeSpecific).ToArray();

            ValidateCount(row.LastSharedAttempts, sharedOpponents.Length, "Shared survival opponent observations");

            ValidateCount(scalingWeight == 0M ? 0 : row.LastSharedAttempts,
                scaledOpponents.Length, "Scaled survival opponent observations");

            for (var attempt = 0; attempt < row.LastSharedAttempts; attempt++)
            {
                var identity =
                    DiagnosticWorldFingerprintHelper.GetEventIdentity(DiagnosticRandomDomain.OpponentGeneration,
                        attempt);

                if (sharedOpponents.Count(e => e.EventIdentity == identity) != 1)
                    throw new InvalidOperationException(
                        $"Missing or duplicate shared survival opponent observation: attempt={attempt}.");

                if (scalingWeight != 0M)
                {
                    if (scaledOpponents.Count(e => e.EventIdentity == identity) != 1)
                        throw new InvalidOperationException(
                            $"Missing or duplicate scaled survival opponent observation: attempt={attempt}.");

                    var shared = sharedOpponents.Single(e => e.EventIdentity == identity);
                    var scaled = scaledOpponents.Single(e => e.EventIdentity == identity);

                    if (shared.Scenario != scaled.Scenario || shared.EventSeed != scaled.EventSeed)
                        throw new InvalidOperationException(
                            $"Survival opponent fingerprint pair does not reconcile: attempt={attempt}.");
                }
            }

            ValidateDomainCount(events, DiagnosticRandomDomain.ArmorSelection,
                DiagnosticWorldFingerprintScope.SharedWorld, 1);

            ValidateDomainCount(events, DiagnosticRandomDomain.WeaponSelection,
                DiagnosticWorldFingerprintScope.ArchetypeSpecific, 1);

            ValidateDomainCount(events, DiagnosticRandomDomain.PlayerInitialization,
                DiagnosticWorldFingerprintScope.SharedWorld, 1);

            ValidateDomainCount(events, DiagnosticRandomDomain.PlayerLevelUp,
                DiagnosticWorldFingerprintScope.SharedWorld, level - 1);

            ValidateDomainCount(events, DiagnosticRandomDomain.PlayerLevelUp,
                DiagnosticWorldFingerprintScope.ArchetypeSpecific, 1);

            var supplyCount = configuration.Recovery switch
            {
                SurvivalRecoveryPolicy.LimitedSupplies => 1,
                SurvivalRecoveryPolicy.StockedSupplies => 3,
                _ => 0
            };

            var expectedSupplies = checked(supplyCount * Enum.GetValues<ConsumableType>().Length);

            ValidateDomainCount(events, DiagnosticRandomDomain.SupplySelection,
                DiagnosticWorldFingerprintScope.SharedWorld, expectedSupplies);

            var expectedTotal = checked(
                row.LastSharedAttempts +
                (scalingWeight == 0M ? 0 : row.LastSharedAttempts) +
                2 + // Armor and weapon.
                1 + // Player initialization.
                level + // Shared level-up gold and final archetype statistics.
                expectedSupplies);

            ValidateCount(expectedTotal, events.Count, "Total survival fingerprint observations");
        }

        private static void ValidateDomainCount(IReadOnlyList<DiagnosticWorldFingerprintResult> events,
            DiagnosticRandomDomain domain, DiagnosticWorldFingerprintScope scope, int expected)
        {
            var observed = events.Count(e => e.Domain == domain && e.Scope == scope);

            ValidateCount(expected, observed, $"Survival fingerprint coverage: {domain}, scope={scope}");
        }

        private static void ValidateMetadata(DiagnosticWorldFingerprintResult observation,
            int archetypeId, decimal scalingWeight)
        {
            if (observation.FingerprintVersion != DiagnosticWorldFingerprintHelper.Version)
                throw new InvalidOperationException("Unexpected survival fingerprint version.");

            if (observation.SeedVersion != DiagnosticSeedGenerator.SharedVersion)
                throw new InvalidOperationException("Unexpected survival seed version.");

            if (string.IsNullOrWhiteSpace(observation.EventIdentity) ||
                string.IsNullOrWhiteSpace(observation.Fingerprint))
            {
                throw new InvalidOperationException("Invalid survival fingerprint observation.");
            }

            switch (observation.Scope)
            {
                case DiagnosticWorldFingerprintScope.SharedWorld:
                    if (observation.ArchetypeId.HasValue || observation.ScalingWeight.HasValue)
                        throw new InvalidOperationException(
                            "Shared survival fingerprint contains archetype-specific metadata.");
                    break;

                case DiagnosticWorldFingerprintScope.ArchetypeSpecific:
                    if (observation.ArchetypeId != archetypeId || observation.ScalingWeight != scalingWeight)
                        throw new InvalidOperationException(
                            "Survival archetype-specific fingerprint metadata does not reconcile.");
                    break;

                default:
                    throw new InvalidOperationException(
                        $"Unsupported survival fingerprint scope: {observation.Scope}.");
            }
        }

        private void ValidateEventSeed(DiagnosticWorldFingerprintResult observation,
            SequenceConfiguration configuration)
        {
            var key = (observation.Scenario, observation.EventIdentity);

            if (_eventSeeds.TryGetValue(key, out var expected))
            {
                if (expected.Seed != observation.EventSeed || expected.Domain != observation.Domain)
                {
                    throw new InvalidOperationException(
                        $"Shared survival event seed mismatch: {observation.Scenario}, event={observation.EventIdentity}, " +
                        $"{ConfigurationLabel(configuration)}, expected={expected.Seed}, actual={observation.EventSeed}.");
                }

                _seedMatches++;
            }
            else
            {
                _eventSeeds.Add(key, (observation.EventSeed, observation.Domain));
            }
        }

        private void ObserveShared(DiagnosticWorldFingerprintResult observation, SequenceConfiguration configuration)
        {
            var key = (observation.Scenario, observation.EventIdentity);

            if (_shared.TryGetValue(key, out var expected))
            {
                if (expected.Fingerprint != observation.Fingerprint)
                {
                    throw new InvalidOperationException(
                        $"Shared survival identity mismatch: {observation.Scenario}, event={observation.EventIdentity}, " +
                        $"{ConfigurationLabel(configuration)}, expected={expected.Fingerprint}, actual={observation.Fingerprint}.");
                }

                _sharedMatches++;

                if (observation.Domain == DiagnosticRandomDomain.OpponentGeneration)
                    _opponentMatches++;
            }
            else
            {
                _shared.Add(key, observation);
            }

            if (observation.Domain != DiagnosticRandomDomain.OpponentGeneration)
                return;

            if (!_opponentArchetypes.TryGetValue(key, out var archetypes))
            {
                archetypes = new HashSet<int>();
                _opponentArchetypes.Add(key, archetypes);
            }

            if (archetypes.Add(configuration.Archetype.Id) && archetypes.Count > 1)
                _crossArchetypeOpponentMatches++;
        }

        private void ObserveArchetypeSpecific(DiagnosticWorldFingerprintResult observation,
            SequenceConfiguration configuration, decimal scalingWeight)
        {
            var key = (observation.Scenario, observation.EventIdentity, configuration.Archetype.Id, scalingWeight);

            if (_archetypeSpecific.TryGetValue(key, out var expected))
            {
                if (expected.Fingerprint != observation.Fingerprint)
                {
                    throw new InvalidOperationException(
                        $"Archetype-specific survival mismatch: {observation.Scenario}, event={observation.EventIdentity}, " +
                        $"{ConfigurationLabel(configuration)}, scalingWeight={scalingWeight:F2}, " +
                        $"expected={expected.Fingerprint}, actual={observation.Fingerprint}.");
                }

                _archetypeSpecificMatches++;

                if (observation.Domain == DiagnosticRandomDomain.OpponentGeneration)
                    _scaledOpponentMatches++;
            }
            else
            {
                _archetypeSpecific.Add(key, observation);
            }
        }

        public void WriteSummary(int level)
        {
            var status = _crossArchetypeOpponentMatches > 0
                ? "PASSED"
                : "NO PAIRED CROSS-ARCHETYPE OPPONENTS";

            Console.WriteLine(
                $"SHARED SURVIVAL VALIDATION | Level={level} | Samples={_samples} | " +
                $"UniqueEvents={_eventSeeds.Count} | SharedFingerprints={_shared.Count} | " +
                $"ArchetypeSpecificFingerprints={_archetypeSpecific.Count} | " +
                $"MatchedEventSeeds={_seedMatches} | MatchedSharedObservations={_sharedMatches} | " +
                $"MatchedArchetypeSpecificObservations={_archetypeSpecificMatches} | " +
                $"MatchedOpponentObservations={_opponentMatches} | " +
                $"CrossArchetypeOpponentMatches={_crossArchetypeOpponentMatches} | " +
                $"MatchedScaledOpponentObservations={_scaledOpponentMatches} | Status={status}");
        }
    }


    #region Workload Reporting

    private static void PrintCompletionSummary(long sequences, long encounters, long kills, long rounds)
    {
        using var profileScope = DiagnosticProfiler.Measure(ProfileArea.ReportGeneration, allocations: true);
        Console.WriteLine();
        Console.WriteLine("================ COMBAT SURVIVAL COMPLETION SUMMARY ================");

        Console.WriteLine($"Completed survival sequences: {sequences:N0}");

        Console.WriteLine($"Attempted encounters: {encounters:N0}");

        Console.WriteLine($"Defeated opponents: {kills:N0}");

        Console.WriteLine($"Completed combat rounds: {rounds:N0}");

        Console.WriteLine($"Mean encounters per sequence: {Ratio(encounters, sequences)}");

        Console.WriteLine($"Mean kills per sequence: {Ratio(kills, sequences)}");

        Console.WriteLine($"Mean combat rounds per sequence: {Ratio(rounds, sequences)}");

        Console.WriteLine($"Mean combat rounds per attempted encounter: {Ratio(rounds, encounters)}");

        Console.WriteLine();
        Console.WriteLine(
            "Sequence, outcome, damage, healing, resource, durability, supply and attribution accounting: PASSED.");

        Console.WriteLine("Pooled sequence totals describe diagnostic workload, not campaign survival probabilities.");
    }

    private static string ConfigurationLabel(SequenceConfiguration configuration)
        => $"{configuration.Archetype.Name} | {configuration.Gear} | {configuration.Policy} | " +
           $"{configuration.Threat} | {configuration.Recovery}";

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

    private static int GetSupplySeed(int selectionSeed, int level, int iteration, int archetypeId)
        => unchecked(selectionSeed * 397 ^ level * 1009 ^ iteration * 7919 ^ archetypeId * 104729);

    #endregion
}