using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Combat.DiagnosticCombatSimulator;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Reporting.BossProgressionReporter;
using static ConsoleGame.Diagnostics.Validation.BossProgressionValidator;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class BossProgressionDiagnostic
{
    private const int MaximumSupportedLevel = 20;

    private const decimal DepletedHealthFraction = 0.60M;
    private const int DepletedDurability = 20;

    private const decimal MinimumInventoryCapacity = 1000M;
    private const int RoomsPerLevel = 5;

    private const decimal ValidationTolerance = 0.000001M;

    #region Diagnostic Models

    private sealed record DiagnosticData(
        IMonsterFactory Factory,
        IMonsterScalingProfileService ScalingService,
        MonsterScalingOptions ScalingOptions,
        List<Archetype> Archetypes,
        Dictionary<int, List<Item>> Pools,
        Dictionary<int, List<Consumable>> Supplies,
        Dictionary<(bool, ElementType, RarityLevel), Rune> Runes);

    private sealed record BattleConfiguration(
        Archetype Archetype,
        GearProfile Gear,
        CombatPolicy Policy,
        BossSupplyProfile Supply,
        BossStartingCondition Condition);

    private sealed record SupplySnapshot(
        Consumable Item,
        int OpeningCharges,
        decimal RetailValue)
    {
        public int EndingCharges => Item.Durability;

        public int ConsumedCharges => OpeningCharges - EndingCharges;

        public decimal ConsumedRetailValue =>
            RetailValue * ConsumedCharges / OpeningCharges;
    }

    #endregion

    #region Diagnostic Orchestration

    public static void BossProgressionDiagnosticLoop(IServiceProvider services, int iterations = 100, int maximumLevel = 20,
        int selectionSeed = 42, bool traceCombat = false, CombatDecisionPolicy decisionPolicy = CombatDecisionPolicy.Legacy,
        Action<string>? progress = null, BossProgressionConfiguration? configuration = null, DiagnosticRandomOptions? randomOptions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (!Enum.IsDefined(decisionPolicy))
            throw new ArgumentOutOfRangeException(nameof(decisionPolicy));

        if (maximumLevel is < 1 or > MaximumSupportedLevel)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        var config = configuration ?? BossProgressionConfiguration.Comprehensive();

        config.Validate();

        using var scope = services.CreateScope();

        var data = LoadDiagnosticData(scope.ServiceProvider, maximumLevel);
        randomOptions ??= new DiagnosticRandomOptions();
        DiagnosticSharedBattleScenario.ValidateOptions(scope.ServiceProvider, randomOptions, data.ScalingOptions.ArchetypeWeight);

        var configurations = BuildConfigurations(data.Archetypes, config);

        PrintHeader(iterations, maximumLevel, selectionSeed, decisionPolicy, data.ScalingOptions.ArchetypeWeight, randomOptions.IsSharedWorld);
        if (randomOptions.IsSharedWorld)
        {
            Console.WriteLine($"Shared boss scenarios: BaseSeed={randomOptions.BaseSeed}; SeedVersion={DiagnosticSeedGenerator.SharedVersion}; FingerprintVersion={DiagnosticWorldFingerprintHelper.Version}; zero-based iterations.");
            Console.WriteLine($"Shared boss scaling weight: {data.ScalingOptions.ArchetypeWeight:F2}");
            Console.WriteLine(data.ScalingOptions.ArchetypeWeight == 0M
                ? "Shared boss contract: identical generated populations and complete opponent statistics across archetypes."
                : "Shared boss contract: common generated population identity with archetype-specific scaled opponent statistics.");
            Console.WriteLine("Combat simulation and outcomes remain independent across archetypes.");
        }
        
        PrintConfigurationSelection(config, configurations.Count, iterations);

        var bossLevels = 0;

        long completedBattles = 0;
        long expectedBattles = 0;

        long completedConfigurations = 0;
        long expectedConfigurations = 0;

        for (var level = 1; level <= maximumLevel; level++)
        {
            var referenceProfile = data.ScalingService.CreateSharedProfile(level);

            referenceProfile.Validate();

            List<Monster>? population;
            var discoveryScenario = randomOptions.IsSharedWorld ? new DiagnosticScenarioKey(randomOptions.BaseSeed, "boss-discovery", AdventureMode.Campaign, 0, level) : null;
            using (var discovery = discoveryScenario == null ? null : new DiagnosticWorldSeedContext(scope.ServiceProvider.GetRequiredService<DiagnosticRandomContext>(), discoveryScenario, data.Archetypes[0].Id, CombatPolicy.Skills))
            using (discovery?.BeginEvent(DiagnosticRandomDomain.OpponentGeneration, 0))
                population = DiscoverBossFloor(data.Factory, level, referenceProfile);

            if (population == null)
                continue;

            bossLevels = checked(bossLevels + 1);

            checked
            {
                expectedConfigurations += configurations.Count;
                expectedBattles += (long)configurations.Count * iterations;
            }

            Console.WriteLine($"\nCAMPAIGN BOSS FLOOR {level:D2}; generated population={population.Count}; isolated boss battle");

            var scalingProfiles = CreateScalingProfiles(data, level);

            MonsterScalingProfileReporter.PrintProfiles(level, data.Archetypes, referenceProfile,
                scalingProfiles, data.ScalingOptions.ArchetypeWeight);

            var floorBattles = RunBossFloor(services, data, configurations, scalingProfiles, level,
                iterations, selectionSeed, traceCombat, decisionPolicy, completedBattles, progress, randomOptions);

            ValidateCount(checked((long)configurations.Count * iterations), floorBattles,
                $"Boss floor {level:D2} battle count");

            checked
            {
                completedBattles += floorBattles;
                completedConfigurations += configurations.Count;
            }
        }

        ValidateCount(expectedConfigurations, completedConfigurations, "Boss progression configuration count");

        ValidateCount(expectedBattles, completedBattles, "Boss progression battle count");

        ValidateCount(checked((long)bossLevels * configurations.Count * iterations), completedBattles,
            "Boss progression configured workload");

        PrintCompletionSummary(bossLevels, expectedConfigurations, completedConfigurations,
            expectedBattles, completedBattles);

        PrintFooter(bossLevels, completedBattles);

        progress?.Invoke($"[BossProgression] Completed {bossLevels} boss floors | " +
                         $"{completedConfigurations:N0} configurations | {completedBattles:N0} total battles");
    }

    #endregion

    #region Dependency Loading

    private static DiagnosticData LoadDiagnosticData(IServiceProvider provider, int maximumLevel)
    {
        var factory = provider.GetRequiredService<IMonsterFactory>();

        var itemDao = provider.GetRequiredService<IItemDao>();

        var scalingService = provider.GetRequiredService<IMonsterScalingProfileService>();

        var scalingOptions = provider.GetRequiredService<MonsterScalingOptions>();

        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(archetype => archetype.IsCore)
            .OrderBy(archetype => archetype.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(archetype => archetype.Id)
            .ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        if (archetypes.Select(archetype => archetype.Id).Distinct().Count() != archetypes.Count)
            throw new InvalidOperationException("Duplicate core archetype IDs.");

        if (archetypes.Any(archetype => string.IsNullOrWhiteSpace(archetype.Name)))
            throw new InvalidOperationException("Invalid core archetype name.");

        var pools = new Dictionary<int, List<Item>>();

        var supplies = new Dictionary<int, List<Consumable>>();

        // Load each level's eligible item definitions only once.
        // Both equipment and consumable pools originate from the same population.
        for (var level = 1; level <= maximumLevel; level++)
        {
            var items = itemDao.GetItemsAvailableAtLevel(level).ToList();

            pools.Add(level, items.Where(item => item is Weapon or Armor).ToList());

            supplies.Add(level, items.OfType<Consumable>().ToList());
        }

        var runes = LoadRunes(provider.GetRequiredService<IRecipeDao>());

        return new DiagnosticData(factory, scalingService, scalingOptions, archetypes, pools, supplies, runes);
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
                throw new InvalidOperationException($"Unsupported boss diagnostic rune: {rune.Id}.");

            if (!Enum.IsDefined(rune.Element) || !Enum.IsDefined(rune.Rarity))
                throw new InvalidOperationException($"Invalid boss diagnostic rune definition: {rune.Id}.");

            var key = (rune is WeaponRune, rune.Element, rune.Rarity);

            if (!runes.TryAdd(key, rune))
            {
                throw new InvalidOperationException(
                    $"Duplicate boss diagnostic rune definition: Weapon={key.Item1}, Element={key.Item2}, Rarity={key.Item3}.");
            }
        }

        return runes;
    }

    #endregion

    #region Configuration Construction

    private static List<BattleConfiguration> BuildConfigurations(IReadOnlyList<Archetype> archetypes,
        BossProgressionConfiguration config)
    {
        var configurations = new List<BattleConfiguration>();

        var unique = new HashSet<(int ArchetypeId, GearProfile Gear, CombatPolicy Policy,
            BossSupplyProfile Supply, BossStartingCondition Condition)>();

        foreach (var archetype in archetypes)
        {
            foreach (var gear in config.GearProfiles)
            {
                foreach (var policy in config.CombatPolicies)
                {
                    foreach (var supply in config.SupplyProfiles)
                    {
                        foreach (var condition in config.StartingConditions)
                        {
                            var key = (archetype.Id, gear, policy, supply, condition);

                            if (!unique.Add(key))
                                throw new InvalidOperationException($"Duplicate boss battle configuration: {key}.");

                            configurations.Add(new BattleConfiguration(archetype, gear, policy, supply, condition));
                        }
                    }
                }
            }
        }

        var expected = checked(archetypes.Count * config.GearProfiles.Length * config.CombatPolicies.Length *
            config.SupplyProfiles.Length * config.StartingConditions.Length);

        ValidateCount(expected, configurations.Count, "Boss configuration population");

        if (configurations.Count == 0)
            throw new InvalidOperationException("No boss battle configurations selected.");

        return configurations;
    }

    #endregion

    #region Boss Floor Discovery and Scaling

    private static List<Monster>? DiscoverBossFloor(IMonsterFactory factory, int level,
        MonsterScalingProfile referenceProfile)
    {
        var population = factory.GenerateMonsters(level, campaign: true, roomCount: checked(level * RoomsPerLevel),
            profile: referenceProfile).ToList();

        var bosses = population.OfType<BossMonster>().ToArray();

        if (bosses.Length == 0)
            return null;

        if (bosses.Length != 1)
            throw new InvalidOperationException($"Expected a single campaign boss at level {level}.");

        ValidateBossIdentity(bosses[0], level);

        return population;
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

    private static void ValidateBossIdentity(BossMonster boss, int level)
    {
        if (boss.Level != level)
            throw new InvalidOperationException($"Generated boss level does not match floor {level}.");

        if (boss.ThreatLevel != ThreatLevel.Boss)
            throw new InvalidOperationException("Generated boss has an invalid threat classification.");

        if (boss.CurrentPhase != 1)
            throw new InvalidOperationException("Generated boss did not begin in phase one.");

        if (boss.MaxHealth <= 0 || boss.CurrentHealth != boss.MaxHealth)
            throw new InvalidOperationException("Generated boss did not begin at full health.");

        if (boss.AttackPower < 0M || boss.DefensePower < 0M ||
            boss.Resistance < 0M || boss.AggressionLevel < 0M)
        {
            throw new InvalidOperationException("Generated boss has invalid combat statistics.");
        }
    }

    #endregion

    #region Boss Floor Execution

    private static long RunBossFloor(IServiceProvider services, DiagnosticData data,
        IReadOnlyList<BattleConfiguration> configurations, IReadOnlyDictionary<int, MonsterScalingProfile> scalingProfiles,
        int level, int iterations, int selectionSeed, bool traceCombat, CombatDecisionPolicy decisionPolicy,
        long previouslyCompletedBattles, Action<string>? progress, DiagnosticRandomOptions randomOptions)
    {
        var reporter = new DiagnosticProgressReporter($"BossProgression L{level:D2}",
            configurations.Count, progress, reportInterval: 5);

        var expectedBattles = checked((long)configurations.Count * iterations);

        var validatedArchetypes = new HashSet<int>();
        var sharedValidation = randomOptions.IsSharedWorld ? new DiagnosticSharedBattleValidation() : null;

        long completedBattles = 0;

        reporter.Report($"{decisionPolicy} | {configurations.Count:N0} configurations | {expectedBattles:N0} battles");

        foreach (var configuration in configurations)
        {
            var scalingProfile = scalingProfiles[configuration.Archetype.Id];

            var stats = RunConfiguration(services, data, configuration, scalingProfile,
                validatedArchetypes, level, iterations, selectionSeed, traceCombat, decisionPolicy, randomOptions, sharedValidation);

            Validate(stats, iterations);

            Print(level, configuration.Archetype.Name, configuration.Gear, configuration.Policy,
                configuration.Supply, configuration.Condition, stats);

            completedBattles = checked(completedBattles + stats.Attempts);

            var totalBattles = checked(previouslyCompletedBattles + completedBattles);

            reporter.Advance($"{ConfigurationLabel(configuration)} | {totalBattles:N0} total battles");
        }

        ValidateCount(reporter.Total, reporter.Completed, $"Boss floor {level:D2} configuration count");

        ValidateCount(expectedBattles, completedBattles, $"Boss floor {level:D2} completed battles");

        ValidateCount(data.Archetypes.Count, validatedArchetypes.Count,
            $"Boss floor {level:D2} runtime scaling profile coverage");

        reporter.Report($"Boss floor {level:D2} completed and passed validation | " +
                        $"{completedBattles:N0}/{expectedBattles:N0} battles");

        sharedValidation?.WriteSummary("BOSS", level);
        return completedBattles;
    }

    private static BossBattleStats RunConfiguration(IServiceProvider services, DiagnosticData data,
        BattleConfiguration configuration, MonsterScalingProfile scalingProfile,
        HashSet<int> validatedArchetypes, int level, int iterations, int selectionSeed,
        bool traceCombat, CombatDecisionPolicy decisionPolicy, DiagnosticRandomOptions randomOptions, DiagnosticSharedBattleValidation? sharedValidation)
    {
        var stats = new BossBattleStats();

        for (var iteration = 0; iteration < iterations; iteration++)
        {
            try
            {
                var previousAttempts = stats.Attempts;

                RunBattle(services, data, configuration, scalingProfile, validatedArchetypes,
                    level, iteration, selectionSeed, traceCombat, decisionPolicy, stats, randomOptions, sharedValidation);

                if (stats.Attempts != checked(previousAttempts + 1))
                    throw new InvalidOperationException("Boss battle did not record exactly one observation.");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Boss diagnostic failed: level={level}, sample={iteration + 1}, " +
                    $"decision={decisionPolicy}, {ConfigurationLabel(configuration)}.", ex);
            }
        }

        ValidateCount(iterations, stats.Attempts, "Boss configuration battle observations");

        return stats;
    }

    #endregion

    #region Individual Battle Execution

    private static void RunBattle(IServiceProvider services, DiagnosticData data,
        BattleConfiguration configuration, MonsterScalingProfile scalingProfile,
        HashSet<int> validatedArchetypes, int level, int iteration, int selectionSeed,
        bool traceCombat, CombatDecisionPolicy decisionPolicy, BossBattleStats stats, DiagnosticRandomOptions randomOptions, DiagnosticSharedBattleValidation? sharedValidation)
    {
        // Each battle receives its own production service scope and runtime entities.
        using var battleScope = services.CreateScope();

        var provider = battleScope.ServiceProvider;
        var scenario = randomOptions.IsSharedWorld ? new DiagnosticScenarioKey(randomOptions.BaseSeed, "boss", AdventureMode.Campaign, iteration, level) : null;
        using var shared = scenario == null ? null : new DiagnosticSharedBattleScenario(provider, scenario, configuration.Archetype.Id, configuration.Policy, ConfigurationLabel(configuration), sharedValidation!);
        using var preparation = shared?.CreatePreparation();

        var factory = provider.GetRequiredService<IMonsterFactory>();

        var coordinator = provider.GetRequiredService<CombatRoundCoordinator>();

        var skillHelper = provider.GetRequiredService<CombatSkillHelper>();

        List<Monster> population;
        using (shared?.World.BeginEvent(DiagnosticRandomDomain.OpponentGeneration, 0))
            population = factory.GenerateMonsters(level, campaign: true, roomCount: checked(level * RoomsPerLevel), profile: scalingProfile);

        var bosses = population.OfType<BossMonster>().ToArray();

        if (bosses.Length != 1)
            throw new InvalidOperationException("Isolated boss battle requires exactly one generated boss.");

        var boss = bosses[0];

        ValidateBossIdentity(boss, level);

        // Preserve the production population-based reward calculation.
        // Only the boss participates in the subsequent isolated encounter.
        var reward = boss.CalculateGoldReward(population.Count == 1);

        ArgumentOutOfRangeException.ThrowIfNegative(reward);
        if (shared != null)
        {
            var completeObservation = new
            {
                Boss = DiagnosticSharedBattleScenario.DescribeOpponent(boss),
                Population = population.Select(DiagnosticSharedBattleScenario.DescribeOpponent).ToArray(),
                Reward = reward
            };

            if (shared.UsesNormalizedScaling)
            {
                shared.Events.Record(DiagnosticRandomDomain.OpponentGeneration, completeObservation, 0);
            }
            else
            {
                var sharedObservation = new
                {
                    Boss = DiagnosticSharedBattleScenario.DescribeOpponentIdentity(boss),
                    Population = population.Select(DiagnosticSharedBattleScenario.DescribeOpponentIdentity).ToArray(),
                    Reward = reward
                };

                shared.RecordGeneration(DiagnosticRandomDomain.OpponentGeneration, sharedObservation, completeObservation, false, 0);
            }
        }
        
        var player = CreatePlayer(configuration.Archetype, level, shared);

        ValidateRuntimeScalingProfile(data.ScalingService, player, configuration.Archetype,
            scalingProfile, validatedArchetypes, level);

        var gear = BuildLoadout(player, configuration.Gear, level, iteration,
            configuration.Archetype.Id, selectionSeed, data.Pools, data.Runes, shared?.World, shared?.RuntimeRandom);
        if (shared != null) shared.RecordLoadout(preparation!, player, configuration.Gear, gear);

        var gearValue = gear.Items.Sum(item => item.GetBuyPrice());

        ArgumentOutOfRangeException.ThrowIfNegative(gearValue);
        ArgumentOutOfRangeException.ThrowIfNegative(gear.EnchantCost);

        var supplySeed = GetSupplySeed(selectionSeed, level, iteration, configuration.Archetype.Id);

        var random = new System.Random(supplySeed);

        var supplyValue = AddSupplies(player, data.Supplies[level], configuration.Supply, random, shared, preparation);
        if (shared != null) shared.Observe(preparation!);

        var initialSupplies = CaptureSupplies(player);

        ValidateOpeningSupplies(initialSupplies, configuration.Supply, supplyValue);

        PrepareStartingCondition(player, gear, configuration.Condition);

        var run = new CombatEnduranceStats();

        var observer = new DiagnosticBossBattleObserver(player, boss, gear.Items, run);

        EncounterOutcome outcome;
        using (shared?.World.BeginEvent(DiagnosticRandomDomain.Combat, 0))
            outcome = ExecuteObservedBattle(player, boss, coordinator, skillHelper, configuration.Policy, run, observer, traceCombat, decisionPolicy);

        // Finalize terminal phase outcomes and the pre-cleanup final snapshot.
        observer.Complete(outcome);

        ValidateCompletedBattle(outcome, run, observer);

        var consumedSupplyValue = ValidateConsumedSupplies(initialSupplies, run, supplyValue);

        stats.Add(boss.Name, outcome, run, observer, supplyValue, consumedSupplyValue,
            gearValue, gear.EnchantCost, reward);
        if (shared != null)
        {
            Console.WriteLine($"SHARED BOSS | Level={level} | Iteration={iteration} | {ConfigurationLabel(configuration)} | Decision={decisionPolicy} | ScalingWeight={shared.ScalingWeight:F2} | ScenarioSeed={shared.World.ScenarioSeed} | SimulationSeed={shared.World.SimulationSeed} | ScopedDraws={shared.World.DrawCount} | Outcome={outcome}");
            shared.Complete(expectedOpponents: 1, expectedFloors: 0, expectedSupplementalFloors: 0);
        }
    }

    #endregion

    #region Player Preparation

    private static Player CreatePlayer(Archetype archetype, int level, DiagnosticSharedBattleScenario? shared)
    {
        var player = shared?.CreatePlayer(archetype, level, $"Boss diagnostic {archetype.Name}") ?? new Player
        {
            Name = $"Boss diagnostic {archetype.Name}",
            ArchetypeId = archetype.Id,
            Archetype = archetype.CreateRuntimeArchetype(1)
        };

        if (shared == null)
        {
            player.Initialize();
            while (player.Level < level) player.LevelUp();
        }

        if (player.Level != level)
            throw new InvalidOperationException("Boss diagnostic player level does not reconcile.");

        if (player.MaxHealth <= 0)
            throw new InvalidOperationException("Boss diagnostic player has invalid maximum health.");

        if (player.Archetype.MaxResource < 0 || player.Archetype.RecoveryRate < 0)
            throw new InvalidOperationException("Boss diagnostic player has invalid resource statistics.");

        // Eliminate inventory-capacity confounding from the isolated benchmark.
        player.Inventory.Capacity = Math.Max(MinimumInventoryCapacity, player.Inventory.Capacity);

        return player;
    }

    private static void ValidateRuntimeScalingProfile(IMonsterScalingProfileService scalingService,
        Player player, Archetype archetype, MonsterScalingProfile expectedProfile,
        HashSet<int> validatedArchetypes, int level)
    {
        // Preserve one runtime/reference comparison per archetype and floor.
        if (validatedArchetypes.Contains(archetype.Id))
            return;

        var runtimeProfile = scalingService.CreateProfile(player);

        runtimeProfile.Validate();

        if (runtimeProfile != expectedProfile)
        {
            throw new InvalidOperationException(
                $"Monster scaling profile mismatch for {archetype.Name} at level {level}. " +
                $"Expected={expectedProfile}; Actual={runtimeProfile}.");
        }

        validatedArchetypes.Add(archetype.Id);
    }

    private static void PrepareStartingCondition(Player player, Loadout gear, BossStartingCondition condition)
    {
        player.ActiveEffectManager.ClearAll();

        ApplyCondition(player, gear, condition);

        player.RecoverAllResourcePower();

        player.ClearActionItems();

        ValidateStartingCondition(player, gear, condition);
    }

    private static void ApplyCondition(Player player, Loadout gear, BossStartingCondition condition)
    {
        player.CurrentHealth = player.MaxHealth;

        if (condition == BossStartingCondition.Fresh)
            return;

        if (condition != BossStartingCondition.Depleted)
            throw new ArgumentOutOfRangeException(nameof(condition));

        var requestedHealth = player.MaxHealth * DepletedHealthFraction;

        // Preserve the existing ceiling rule for integral starting HP.
        player.CurrentHealth = Math.Max(1, checked((int)Math.Ceiling(requestedHealth)));

        foreach (var item in gear.Items)
            item.Durability = Math.Min(item.Durability, DepletedDurability);
    }

    private static void ValidateStartingCondition(Player player, Loadout gear, BossStartingCondition condition)
    {
        var expectedHealth = condition switch
        {
            BossStartingCondition.Fresh => player.MaxHealth,

            BossStartingCondition.Depleted =>
                Math.Max(1, checked((int)Math.Ceiling(player.MaxHealth * DepletedHealthFraction))),

            _ => throw new ArgumentOutOfRangeException(nameof(condition))
        };

        if (player.CurrentHealth != expectedHealth)
            throw new InvalidOperationException("Boss diagnostic starting health does not match its condition.");

        if (player.Archetype.CurrentResource != player.Archetype.MaxResource)
            throw new InvalidOperationException("Boss diagnostic did not begin with full resources.");

        if (gear.Items.Any(item => item.Durability < 0 || item.Durability > Item.MAX_DURABILITY))
            throw new InvalidOperationException("Boss diagnostic has invalid opening equipment durability.");

        if (condition == BossStartingCondition.Depleted &&
            gear.Items.Any(item => item.Durability > DepletedDurability))
        {
            throw new InvalidOperationException("Depleted boss diagnostic equipment exceeds its durability limit.");
        }

        if (player.ActiveEffectManager.ActiveEffects.Count != 0)
            throw new InvalidOperationException("Boss diagnostic retained pre-existing combat effects.");
    }

    #endregion

    #region Combat Observer Integration

    private static EncounterOutcome ExecuteObservedBattle(Player player, BossMonster boss,
        CombatRoundCoordinator coordinator, CombatSkillHelper skillHelper, CombatPolicy policy,
        CombatEnduranceStats run, DiagnosticBossBattleObserver observer,
        bool traceCombat, CombatDecisionPolicy decisionPolicy)
    {
        boss.PhaseChanged += observer.OnPhaseChanged;

        coordinator.RoundScheduled += observer.OnRoundScheduled;
        coordinator.MonsterAttackResolved += observer.OnMonsterAttack;
        coordinator.MonsterSupportResolved += observer.OnMonsterSupport;

        try
        {
            return Encounter(player, [boss], coordinator, skillHelper, policy, run, traceCombat,
                onRoundStarted: observer.OnRoundStarted,
                onRoundCompleted: observer.OnRoundCompleted,
                beforeCleanup: observer.BeforeCleanup,
                decisionPolicy: decisionPolicy,
                onPlayerDoTResolved: observer.OnPlayerDoT,
                onMonsterDoTResolved: observer.OnBossDoT,
                onPlayerDeathAttribution: observer.OnPlayerDeathAttribution);
        }
        finally
        {
            boss.PhaseChanged -= observer.OnPhaseChanged;

            coordinator.RoundScheduled -= observer.OnRoundScheduled;
            coordinator.MonsterAttackResolved -= observer.OnMonsterAttack;
            coordinator.MonsterSupportResolved -= observer.OnMonsterSupport;
        }
    }

    #endregion

    #region Supply Preparation

    private static int SuppliesPerType(BossSupplyProfile supply) => supply switch
    {
        BossSupplyProfile.None => 0,
        BossSupplyProfile.Limited => 1,
        BossSupplyProfile.Stocked => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(supply))
    };

    private static decimal AddSupplies(Player player, List<Consumable> pool,
        BossSupplyProfile supply, System.Random random, DiagnosticSharedBattleScenario? shared, DiagnosticWorldFingerprintHelper? preparation)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(random);

        var count = SuppliesPerType(supply);

        if (count == 0)
            return 0M;

        decimal retail = 0M;

        foreach (var type in Enum.GetValues<ConsumableType>())
        {
            for (var i = 0; i < count; i++)
            {
                var item = shared != null ? shared.GenerateSupply(pool, type, i, preparation!) :
                    GenerateConsumable(PickItem(pool.Where(item => item.ConsumableType == type), random, highest: true)
                        ?? throw new InvalidOperationException($"Missing eligible {type} consumable for level {player.Level}."));

                if (item.ConsumableType != type || item.Power <= 0 || item.Durability <= 0)
                    throw new InvalidOperationException("Invalid boss benchmark consumable.");

                var price = item.GetBuyPrice();

                ArgumentOutOfRangeException.ThrowIfNegative(price);

                player.Inventory.AddItem(item);

                if (!player.Inventory.Items.Any(existing => ReferenceEquals(existing, item)))
                    throw new InvalidOperationException($"Failed to add boss benchmark {type} consumable.");

                retail += price;
            }
        }

        return retail;
    }

    private static List<SupplySnapshot> CaptureSupplies(Player player)
    {
        return player.Inventory.Items.OfType<Consumable>()
            .Select(item => new SupplySnapshot(item, item.Durability, item.GetBuyPrice()))
            .ToList();
    }

    private static void ValidateOpeningSupplies(IReadOnlyList<SupplySnapshot> supplies,
        BossSupplyProfile supplyProfile, decimal expectedRetailValue)
    {
        var expectedPerType = SuppliesPerType(supplyProfile);

        var types = Enum.GetValues<ConsumableType>();

        ValidateCount(checked(types.Length * expectedPerType), supplies.Count,
            "Boss opening supply item count");

        foreach (var type in types)
        {
            var observed = supplies.Count(supply => supply.Item.ConsumableType == type);

            ValidateCount(expectedPerType, observed, $"Boss opening {type} supply count");
        }

        if (supplies.Any(supply => supply.OpeningCharges <= 0 ||
                                   supply.RetailValue < 0M ||
                                   supply.Item.Power <= 0))
        {
            throw new InvalidOperationException("Invalid boss opening supply observation.");
        }

        var unique = new HashSet<Consumable>(ReferenceEqualityComparer.Instance);

        foreach (var supply in supplies)
        {
            if (!unique.Add(supply.Item))
                throw new InvalidOperationException("Duplicate runtime consumable reference in opening supplies.");
        }

        var observedRetailValue = supplies.Sum(supply => supply.RetailValue);

        ValidateEqual(expectedRetailValue, observedRetailValue, "Boss opening supply retail value");
    }

    #endregion

    #region Supply Consumption Accounting

    private static decimal ValidateConsumedSupplies(IReadOnlyList<SupplySnapshot> supplies,
        CombatEnduranceStats run, decimal openingRetailValue)
    {
        long openingCharges = 0;
        long endingCharges = 0;
        long consumedCharges = 0;

        decimal consumedRetailValue = 0M;

        foreach (var supply in supplies)
        {
            if (supply.OpeningCharges <= 0 ||
                supply.EndingCharges < 0 ||
                supply.EndingCharges > supply.OpeningCharges)
            {
                throw new InvalidOperationException(
                    $"Invalid boss consumable charge observation: {supply.Item.Name}.");
            }

            checked
            {
                openingCharges += supply.OpeningCharges;
                endingCharges += supply.EndingCharges;
                consumedCharges += supply.ConsumedCharges;
            }

            consumedRetailValue += supply.ConsumedRetailValue;
        }

        var recordedUses = checked((long)run.HealthUses + run.RepairUses + run.ResourceUses);

        ValidateCount(openingCharges - endingCharges, consumedCharges,
            "Boss consumable charge conservation");

        ValidateCount(recordedUses, consumedCharges,
            "Boss recorded consumable charge usage");

        if (consumedRetailValue < 0M ||
            consumedRetailValue > openingRetailValue + ValidationTolerance)
        {
            throw new InvalidOperationException("Boss consumed supply value exceeds available retail value.");
        }

        if (consumedCharges == 0 && consumedRetailValue != 0M)
            throw new InvalidOperationException("Boss supply value consumed without charge usage.");

        if (supplies.Count == 0 && recordedUses != 0)
            throw new InvalidOperationException("Boss battle consumed supplies without opening supplies.");

        return consumedRetailValue;
    }

    #endregion

    #region Individual Battle Validation

    private static void ValidateCompletedBattle(EncounterOutcome outcome,
        CombatEnduranceStats run, DiagnosticBossBattleObserver observer)
    {
        if (!Enum.IsDefined(outcome))
            throw new InvalidOperationException("Invalid boss encounter outcome.");

        // Validate before merging the run into the configuration population.
        run.ValidateCombatAccounting();

        run.OutgoingDoT.ValidateCompleteHealthAccounting();
        run.IncomingDoT.ValidateCompleteHealthAccounting();

        var entered = observer.Phases.OfType<BossPhaseObservation>().ToArray();

        if (entered.Length == 0)
            throw new InvalidOperationException("Boss battle completed without any entered phases.");

        if (observer.Phases[0] == null)
            throw new InvalidOperationException("Boss battle did not record its opening phase.");

        foreach (var phase in entered)
            phase.Validate();

        if (entered[^1].TerminalOutcome != outcome)
            throw new InvalidOperationException("Boss terminal phase outcome does not match encounter outcome.");

        ValidatePhaseContinuity(observer);

        ValidateBattleDamage(run, entered);

        ValidateBattleActivity(run, entered);

        ValidateBattleDeaths(outcome, run, observer);
    }

    private static void ValidatePhaseContinuity(DiagnosticBossBattleObserver observer)
    {
        var encounteredMissingPhase = false;

        for (var i = 0; i < observer.Phases.Count; i++)
        {
            var phase = observer.Phases[i];

            if (phase == null)
            {
                encounteredMissingPhase = true;
                continue;
            }

            if (encounteredMissingPhase)
                throw new InvalidOperationException("Boss battle phase observations are not contiguous.");

            if (i > 0 && observer.Phases[i - 1]?.Completed != true)
                throw new InvalidOperationException("Boss entered a phase without completing its preceding phase.");

            if (phase.Exit == null)
                throw new InvalidOperationException("Boss phase observation is missing its exit snapshot.");
        }
    }

    private static void ValidateBattleDamage(CombatEnduranceStats run, IReadOnlyList<BossPhaseObservation> phases)
    {
        var incomingResolved = phases.Sum(phase => phase.IncomingResolved);

        var incomingActual = phases.Sum(phase => phase.IncomingHPRemoved);

        var incomingOverkill = phases.Sum(phase => phase.IncomingOverkill);

        ValidateEqual(incomingResolved, (decimal)incomingActual + incomingOverkill,
            "Boss incoming direct damage conservation");

        ValidateEqual(run.ActualPlayerHPDamage,
            (decimal)incomingActual + run.IncomingDoT.ActualHealthRemoved,
            "Boss total actual player HP damage");

        ValidateEqual(run.DamageDealt, phases.Sum(phase => phase.DirectDamage),
            "Boss phase direct damage");

        ValidateEqual(run.ElementalDamageDealt, phases.Sum(phase => phase.DirectElemental),
            "Boss phase direct elemental damage");

        ValidateEqual(run.OutgoingDoT.FinalDamage, phases.Sum(phase => phase.OutgoingDoT),
            "Boss phase round-based outgoing DoT");

        ValidateEqual(run.IncomingDoT.FinalDamage, phases.Sum(phase => phase.IncomingDoT),
            "Boss phase round-based incoming DoT");

        ValidateEqual(run.HealthLost, phases.Sum(phase => phase.RoundHPRemoved),
            "Boss phase round-based HP loss");

        ValidateBattleDoT(run.OutgoingDoT, phases.Select(phase => phase.ActualOutgoingDoT),
            "outgoing");

        ValidateBattleDoT(run.IncomingDoT, phases.Select(phase => phase.ActualIncomingDoT),
            "incoming");
    }

    private static void ValidateBattleDoT(DoTCombatStats total,
        IEnumerable<DoTCombatStats> phaseObservations, string direction)
    {
        var combined = new DoTCombatStats();

        foreach (var observation in phaseObservations)
        {
            observation.ValidateCompleteHealthAccounting();

            combined.Merge(observation);
        }

        combined.ValidateCompleteHealthAccounting();

        ValidateCount(total.Ticks, combined.Ticks, $"Boss {direction} DoT ticks");

        ValidateCount(total.DamagingTicks, combined.DamagingTicks, $"Boss {direction} damaging DoT ticks");

        ValidateCount(total.ZeroDamageTicks, combined.ZeroDamageTicks, $"Boss {direction} zero-damage DoT ticks");

        ValidateCount(total.LethalTicks, combined.LethalTicks, $"Boss {direction} lethal DoT ticks");

        ValidateCount(total.BossPhaseTransitions, combined.BossPhaseTransitions,
            $"Boss {direction} DoT phase transitions");

        ValidateCount(total.FinalDamage, combined.FinalDamage, $"Boss {direction} final DoT damage");

        ValidateCount(total.ActualHealthRemoved, combined.ActualHealthRemoved,
            $"Boss {direction} actual DoT HP removal");

        ValidateCount(total.Overkill, combined.Overkill, $"Boss {direction} DoT overkill");

        ValidateEqual(total.RawDamage, combined.RawDamage, $"Boss {direction} raw DoT damage");

        ValidateEqual(total.MitigatedDamage, combined.MitigatedDamage, $"Boss {direction} mitigated DoT damage");

        ValidateEqual(total.DamagePrevented, combined.DamagePrevented, $"Boss {direction} DoT prevention");

        ValidateEqual(total.DamageAmplified, combined.DamageAmplified, $"Boss {direction} DoT amplification");

        ValidateEqual(total.RoundingAdjustment, combined.RoundingAdjustment,
            $"Boss {direction} DoT rounding adjustment");
    }

    private static void ValidateBattleActivity(CombatEnduranceStats run, IReadOnlyList<BossPhaseObservation> phases)
    {
        ValidateCount(run.Rounds, phases.Sum(phase => (long)phase.RoundsStarted),
            "Boss phase round activity");

        ValidateCount(run.InitiativeRounds, phases.Sum(phase => phase.InitiativeRounds),
            "Boss phase initiative rounds");

        ValidateCount(run.PlayerFirstRounds, phases.Sum(phase => phase.PlayerFirstRounds),
            "Boss phase player-first rounds");

        ValidateCount(run.InitiativeTies, phases.Sum(phase => phase.InitiativeTies),
            "Boss phase initiative ties");

        ValidateCount(run.PlayerEffectiveSpeedSamples, phases.Sum(phase => phase.PlayerSpeedSamples),
            "Boss phase player speed observations");

        ValidateCount(run.MonsterEffectiveSpeedSamples, phases.Sum(phase => phase.BossSpeedSamples),
            "Boss phase enemy speed observations");

        ValidateEqual(run.PlayerEffectiveSpeedTotal, phases.Sum(phase => phase.PlayerSpeedTotal),
            "Boss phase player speed totals");

        ValidateEqual(run.MonsterEffectiveSpeedTotal, phases.Sum(phase => phase.BossSpeedTotal),
            "Boss phase enemy speed totals");

        ValidateCount(run.EnemyAttackAttempts, phases.Sum(phase => (long)phase.BossActions),
            "Boss phase attack observations");

        ValidateCount(run.DodgedEnemyAttacks, phases.Sum(phase => (long)phase.Dodged),
            "Boss phase dodged attack observations");

        ValidateCount(run.HealthUses, phases.Sum(phase => (long)phase.HealthUses),
            "Boss phase health consumable uses");

        ValidateCount(run.RepairUses, phases.Sum(phase => (long)phase.RepairUses),
            "Boss phase repair consumable uses");

        ValidateCount(run.ResourceUses, phases.Sum(phase => (long)phase.ResourceUses),
            "Boss phase resource consumable uses");

        ValidateEqual(run.HealthRestored, phases.Sum(phase => phase.CombatHealing),
            "Boss phase player healing");

        ValidateCount(run.Attacks, phases.Sum(phase => (long)phase.PlayerAttacks),
            "Boss phase player attacks");

        ValidateCount(run.Skills, phases.Sum(phase => (long)phase.PlayerSkills),
            "Boss phase player skill activations");

        ValidateCount(run.Ultimates, phases.Sum(phase => (long)phase.PlayerUltimates),
            "Boss phase player ultimate activations");
    }

    private static void ValidateBattleDeaths(EncounterOutcome outcome, CombatEnduranceStats run,
        DiagnosticBossBattleObserver observer)
    {
        var expectedDeaths = outcome == EncounterOutcome.Death ? 1L : 0L;

        var recordedDeaths = checked(run.AttributedPlayerDeaths + run.UnattributedPlayerDeaths);

        ValidateCount(expectedDeaths, recordedDeaths, "Boss player death attribution count");

        if (outcome != EncounterOutcome.Death && observer.DeathAttribution != null)
            throw new InvalidOperationException("Boss death attribution recorded for a surviving player.");

        if (run.AttributedPlayerDeaths > 0 && observer.DeathAttribution?.HasMonsterAttribution != true)
            throw new InvalidOperationException("Boss observer did not receive attributed player death information.");

        if (run.IncomingDoT.LethalTicks > expectedDeaths)
            throw new InvalidOperationException("Boss lethal incoming DoT exceeds player deaths.");

        var expectedKills = outcome == EncounterOutcome.Victory ? 1L : 0L;

        ValidateCount(expectedKills, run.DiagnosticMonstersKilled, "Isolated boss defeat count");

        ValidateCount(run.OutgoingDoT.LethalTicks, run.DotKills, "Boss lethal outgoing DoT count");

        if (run.DirectHitKills + run.DotKills > expectedKills)
            throw new InvalidOperationException("Boss lethal attack classifications exceed boss defeats.");
    }

    #endregion

    #region Workload Reporting

    private static void PrintConfigurationSelection(BossProgressionConfiguration config,
        int configurationsPerFloor, int iterations)
    {
        Console.WriteLine($"Selected gear profiles: {string.Join(", ", config.GearProfiles)}");

        Console.WriteLine($"Selected combat policies: {string.Join(", ", config.CombatPolicies)}");

        Console.WriteLine($"Selected supply profiles: {string.Join(", ", config.SupplyProfiles)}");

        Console.WriteLine($"Selected starting conditions: {string.Join(", ", config.StartingConditions)}");

        Console.WriteLine($"Configurations per discovered boss floor: {configurationsPerFloor:N0}");

        Console.WriteLine($"Battles per discovered boss floor: {checked((long)configurationsPerFloor * iterations):N0}");

        Console.WriteLine($"Depleted starting health: {DepletedHealthFraction:P0}");

        Console.WriteLine($"Depleted equipment durability cap: {DepletedDurability}");

        Console.WriteLine("Boss phase transitions are not separate encounters or additional monster defeats.");
        Console.WriteLine("Boss DoT events are attributed to their actual affected phase, independently of round-start accounting.");
        Console.WriteLine("Support activations are recorded independently of follow-up attack resolution.");
        Console.WriteLine("Consumed supply value is proportional to the number of charges consumed.");
    }

    private static void PrintCompletionSummary(int bossLevels, long expectedConfigurations,
        long completedConfigurations, long expectedBattles, long completedBattles)
    {
        Console.WriteLine();
        Console.WriteLine("================ BOSS PROGRESSION COMPLETION SUMMARY ================");

        Console.WriteLine($"Discovered campaign boss floors: {bossLevels:N0}");

        Console.WriteLine($"Completed configurations: {completedConfigurations:N0}/{expectedConfigurations:N0}");

        Console.WriteLine($"Expected battles: {expectedBattles:N0}; completed: {completedBattles:N0}");

        if (bossLevels == 0)
        {
            Console.WriteLine("No campaign boss floors were found in the selected level range.");
            return;
        }

        Console.WriteLine("Configuration, battle, phase, initiative, damage, healing, DoT, death attribution and supply accounting: PASSED.");
    }

    private static string ConfigurationLabel(BattleConfiguration configuration)
        => $"{configuration.Archetype.Name} | {configuration.Gear} | {configuration.Policy} | " +
           $"{configuration.Supply} | {configuration.Condition}";

    #endregion

    #region Shared Validation and Seeds

    private static void ValidateCount(long expected, long observed, string measurement)
    {
        if (expected != observed)
        {
            throw new InvalidOperationException(
                $"{measurement} does not reconcile. Expected={expected:N0}, observed={observed:N0}.");
        }
    }

    private static void ValidateEqual(decimal expected, decimal observed, string measurement)
    {
        if (Math.Abs(expected - observed) > ValidationTolerance)
        {
            throw new InvalidOperationException(
                $"{measurement} does not reconcile. Expected={expected}, observed={observed}.");
        }
    }

    private static int GetSupplySeed(int selectionSeed, int level, int iteration, int archetypeId)
        => unchecked(selectionSeed * 397 ^ iteration * 7919 ^ archetypeId * 104729 ^ level * 1009);

    #endregion
}