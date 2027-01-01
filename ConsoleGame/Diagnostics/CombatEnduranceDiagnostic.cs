using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGame.Diagnostics.Random;
using ConsoleGameEntities.Models.Items;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Combat.DiagnosticCombatSimulator;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEnchantmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLootHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMerchantHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticRecoveryHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticRuneProgressionHelper;
using static ConsoleGame.Diagnostics.Reporting.CombatEnduranceReporter;
using static ConsoleGame.Diagnostics.Validation.CombatEnduranceValidator;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class CombatEnduranceDiagnostic
{
    public static void CombatEnduranceDiagnosticLoop(IServiceProvider services, int iterations = 100,
        int maximumLevel = 20, bool traceCombat = false, AdventureMode adventureMode = AdventureMode.Campaign,
        CombatDecisionPolicy decisionPolicy = CombatDecisionPolicy.Legacy,
        EquipmentProgressionPolicy progressionPolicy = EquipmentProgressionPolicy.Benchmark,
        AdaptiveProgressionOptions? adaptiveOptions = null, string[]? archetypeNames = null,
        CombatPolicy[]? combatPolicies = null, bool reportProgressionDetails = false, Action<string>? progress = null, DiagnosticRandomOptions? randomOptions = null)
    {
        using var profileEndurance = DiagnosticProfiler.Measure(ProfileArea.Endurance, allocations: true);
        ArgumentNullException.ThrowIfNull(services);
        if (!Enum.IsDefined(decisionPolicy)) throw new ArgumentOutOfRangeException(nameof(decisionPolicy));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        if (!Enum.IsDefined(progressionPolicy)) throw new ArgumentOutOfRangeException(nameof(progressionPolicy));
        randomOptions ??= new();
        randomOptions.Validate();
        DiagnosticRandomContext? randomContext = null;
        if (randomOptions.Enabled)
        {
            randomContext = services.GetRequiredService<DiagnosticRandomContext>();
            if (services.GetRequiredService<IRandomProvider>() is not DiagnosticRandomProvider)
                throw new InvalidOperationException("Deterministic endurance requires the registered DiagnosticRandomProvider.");
        }
        adaptiveOptions ??= new();
        adaptiveOptions.Validate();
        var selectedPolicies = combatPolicies?.Distinct().ToArray() ?? [CombatPolicy.Basic, CombatPolicy.Skills];
        if (selectedPolicies.Length == 0 || selectedPolicies.Any(p => !Enum.IsDefined(p))) throw new ArgumentException("Invalid combat policies.", nameof(combatPolicies));

        if (!Enum.IsDefined(adventureMode))
            throw new ArgumentOutOfRangeException(nameof(adventureMode));

        if (maximumLevel < 1 || (maximumLevel > 20 && adventureMode == AdventureMode.Campaign))
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        using var templateScope = services.CreateScope();

        var provider = templateScope.ServiceProvider;
        var scalingOptions = provider.GetRequiredService<MonsterScalingOptions>();
        scalingOptions.Validate();

        var scalingWeight = scalingOptions.ArchetypeWeight;
        var usesNormalizedScaling = scalingWeight == 0M;
        var allowsPopulationVariation = !usesNormalizedScaling && adventureMode == AdventureMode.Adventure;

// SharedWorld aligns event seeds and comparable generation inputs.
// Production scaling remains active, including its effect on Adventure populations.
        var sharedValidation = randomOptions.IsSharedWorld ? new SharedWorldValidation() : null;

        var simulationConfiguration = CreateSimulationConfiguration(decisionPolicy, progressionPolicy, adaptiveOptions, maximumLevel);

        List<Archetype> archetypes;
        using (DiagnosticProfiler.Measure(ProfileArea.ReferenceDataRead, allocations: true))
            archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
                .Where(a => a.IsCore && (archetypeNames == null || archetypeNames.Contains(a.Name, StringComparer.OrdinalIgnoreCase)))
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        if (archetypes.Select(a => a.Id).Distinct().Count() != archetypes.Count ||
            archetypes.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != archetypes.Count)
            throw new InvalidOperationException("Duplicate core archetype definitions.");

        if (DiagnosticProfiler.IsEnabled)
            DiagnosticProfiler.SetConfiguration(
                $"Mode={adventureMode}; Progression={progressionPolicy}; " +
                $"Strategy={(progressionPolicy == EquipmentProgressionPolicy.Adaptive ? adaptiveOptions.PurchasingStrategy.ToString() : "N/A")}; " +
                $"Decision={decisionPolicy}; Policies={string.Join(",", selectedPolicies)}; " +
                $"Archetypes={string.Join(",", archetypes.Select(a => a.Name))}; " +
                $"Iterations={iterations}; MaxLevel={maximumLevel}; " +
                $"ScalingWeight={scalingWeight}; NormalizedScaling={usesNormalizedScaling}; " +
                $"PopulationVariation={allowsPopulationVariation}; " +
                $"TraceCombat={traceCombat}; ProgressionDetails={reportProgressionDetails}; " +
                $"Deterministic={randomOptions.Enabled}; RandomMode={randomOptions.Mode}; " +
                $"BaseSeed={(randomOptions.Enabled ? randomOptions.BaseSeed.ToString(System.Globalization.CultureInfo.InvariantCulture) : "N/A")}");
        PrintHeader(iterations, maximumLevel, adventureMode, progressionPolicy, adaptiveOptions);

        if (randomOptions.IsSharedWorld)
        {
            Console.WriteLine($"Shared-world execution: BaseSeed={randomOptions.BaseSeed}; SeedVersion={DiagnosticSeedGenerator.SharedVersion}; WorldFingerprintVersion={DiagnosticWorldFingerprintHelper.Version}; SimulationFingerprintVersion={DiagnosticReproducibilityHelper.SharedVersion}; zero-based iteration indices.");
            Console.WriteLine($"Effective archetype scaling weight: {scalingWeight:F2}");
            Console.WriteLine($"Normalized monster scaling: {(usesNormalizedScaling ? "Yes" : "No")}");
            Console.WriteLine($"Archetype-dependent population variation: {(allowsPopulationVariation ? "Allowed" : "Not expected")}");

            Console.WriteLine("World-event seeds are independent of archetype, combat policy, purchasing strategy, and scaling weight.");

            if (usesNormalizedScaling)
                Console.WriteLine("World comparison: complete normalized floor generation and comparable external opportunities.");
            else if (allowsPopulationVariation)
                Console.WriteLine("World comparison: common event seeds and comparable generation inputs; Adventure populations and downstream generated content may vary with archetype scaling.");
            else
                Console.WriteLine("World comparison: common Campaign generation identity with archetype-specific monster statistics.");

            Console.WriteLine("Shared observations validate comparable world content; archetype-specific observations validate reproducibility within equivalent configurations.");
            Console.WriteLine("Initial merchant stock uses the enclosing floor seed, and compatible starter gift groups use the common starter-pack seed.");
            Console.WriteLine("Combat outcomes, progression decisions, and conditional event coverage may differ between simulations.");
        }
        else if (randomOptions.Enabled)
            Console.WriteLine($"Deterministic execution: BaseSeed={randomOptions.BaseSeed}; SeedVersion={DiagnosticSeedGenerator.Version}; FingerprintVersion={DiagnosticReproducibilityHelper.Version}; zero-based iteration indices.");

        if (progressionPolicy == EquipmentProgressionPolicy.Adaptive)
        {
            Console.WriteLine($"Adaptive options: {adaptiveOptions}");
            Console.WriteLine("Preparation context: public campaign boss milestones and this run's observed round HP loss/basic attacks; no generated enemy stat previews in merchant decisions.");
            Console.WriteLine($"Health planning anchors (provisional): reference HP {DiagnosticBossPreparationHelper.ReferenceHealthRatio:P0} of max; boss burst floor {DiagnosticBossPreparationHelper.BossPlanningBurstRatio:P0} of max.");
        }
        Console.WriteLine($"Weaponless grace period: {DEFAULT_WEAPONLESS_GRACE_ROUNDS} complete additional rounds; weapon recovery resets the countdown; weaponless stalls are not deaths.");

        Console.WriteLine($"Combat decision policy: {decisionPolicy}");

        MonsterScalingProfileReporter.PrintHeader(scalingOptions.ArchetypeWeight);

        Console.WriteLine("Monster scaling profiles are calculated from the runtime player's archetype at each floor.");

        var scalingService = provider.GetRequiredService<IMonsterScalingProfileService>();

        for (var level = 1; level <= maximumLevel; level++)
        {
            var sharedProfile = scalingService.CreateSharedProfile(level);

            sharedProfile.Validate();

            var scalingProfiles = archetypes.ToDictionary(a => a.Id, a => scalingService.CreateProfileFromTemplate(a, level));
            foreach (var profile in scalingProfiles.Values)
                profile.Validate();

            MonsterScalingProfileReporter.PrintProfiles(level, archetypes, sharedProfile, scalingProfiles, scalingOptions.ArchetypeWeight);
        }

        var totalCampaigns = checked(archetypes.Count * selectedPolicies.Length * iterations);
        var reportInterval = Math.Max(1, totalCampaigns / 100);

        var reporter = new DiagnosticProgressReporter("CombatEndurance", totalCampaigns, progress, reportInterval);

        reporter.Report($"{adventureMode} | {progressionPolicy} | {decisionPolicy} | {archetypes.Count} archetypes | {selectedPolicies.Length} combat policies | {totalCampaigns:N0} campaigns");

        long completedCampaigns = 0, finishedCampaigns = 0, totalFloorsReached = 0, totalFloorsCleared = 0;
        long totalEncounters = 0, totalRounds = 0;

        foreach (var template in archetypes)
        {
            foreach (var policy in selectedPolicies)
            {
                using var archetypeProfile = DiagnosticProfiler.IsEnabled ? DiagnosticProfiler.BeginArchetype(template.Name, policy.ToString()) : default;
                var rows = Enumerable.Range(0, maximumLevel + 1).Select(_ => new CombatEnduranceStats { RepairThreshold = progressionPolicy == EquipmentProgressionPolicy.Adaptive ? adaptiveOptions.RepairThreshold : 10 }).ToArray();

                for (var iteration = 0; iteration < iterations; iteration++)
                {
                    using var campaignProfile = DiagnosticProfiler.Measure(ProfileArea.Campaign, allocations: true);
                    var scenario = randomOptions.IsSharedWorld ? new DiagnosticScenarioKey(randomOptions.BaseSeed, "endurance", adventureMode, iteration) : null;
                    using var world = scenario == null ? null : new DiagnosticWorldSeedContext(randomContext!, scenario, template.Id, policy);
                    using var worldFingerprints = scenario == null ? null : new DiagnosticWorldFingerprintHelper(scenario);
                    var simulationSeed = world?.SimulationSeed ?? (randomContext == null ? (int?)null : DiagnosticSeedGenerator.Generate(randomOptions.BaseSeed, adventureMode, template.Id, policy, iteration));
                    using var randomScope = world == null && simulationSeed.HasValue ? randomContext!.BeginSimulation(simulationSeed.Value) : null;
                    using var reproducibility = simulationSeed.HasValue
                        ? new DiagnosticReproducibilityHelper(randomOptions.BaseSeed, adventureMode, template.Id, policy, iteration, simulationSeed.Value, scenario, scalingWeight, simulationConfiguration)
                        : null;

                    using var scope = services.CreateScope();

                    // Preserve the original player construction when determinism is disabled.
                    var randomProvider = simulationSeed == null ? null : scope.ServiceProvider.GetRequiredService<IRandomProvider>();
                    var player = randomProvider == null ? new Player() : new Player(randomProvider);
                    player.Name = $"Diagnostic {template.Name}";
                    player.ArchetypeId = template.Id;
                    using (world?.BeginEvent(DiagnosticRandomDomain.PlayerInitialization, 1))
                    {
                        player.Archetype = randomProvider == null ? template.CreateRuntimeArchetype(1) : template.CreateRuntimeArchetype(1, randomProvider);
                        player.Initialize();
                    }
                    worldFingerprints?.Record(DiagnosticRandomDomain.PlayerInitialization, new { Gold = player.AvailableGold(), player.Inventory.Capacity }, 1);
                    if (reproducibility != null) RecordPlayerState(reproducibility, "player-initialization", player);

                    var state = new CombatEnduranceRunState(player, policy, adventureMode, progressionPolicy, adaptiveOptions, reportProgressionDetails)
                    {
                        World = world,
                        WorldFingerprints = worldFingerprints,
                        ScalingWeight = scalingWeight
                    };

                    int highestClearedFloor;

                    try
                    {
                        highestClearedFloor = RunCampaign(scope.ServiceProvider, state, rows, maximumLevel, traceCombat, decisionPolicy, iteration + 1, reproducibility);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException($"Combat endurance failed: mode={adventureMode}, progression={progressionPolicy}, decision={decisionPolicy}, archetype={template.Name}, policy={policy}, sample={iteration + 1}, floor={state.FloorLevel}, seed={simulationSeed?.ToString() ?? "N/A"}.", ex);
                    }

                    completedCampaigns = checked(completedCampaigns + 1);
                    DiagnosticProfiler.Add(ProfileCount.CompletedCampaigns);
                    if (highestClearedFloor == maximumLevel)
                    {
                        finishedCampaigns = checked(finishedCampaigns + 1);
                        DiagnosticProfiler.Add(ProfileCount.FullClears);
                    }

                    var outcome = highestClearedFloor == maximumLevel ? "Completed" : "Stopped";

                    if (reproducibility != null)
                    {
                        var result = reproducibility.Complete(highestClearedFloor, outcome, world?.DrawCount ?? randomScope!.DrawCount);
                        DiagnosticReproducibilityHelper.WriteResult(Console.Out, result);
                    }

                    if (worldFingerprints != null)
                    {
                        var events = worldFingerprints.GetResults();

                        using (DiagnosticProfiler.Measure(ProfileArea.Validation, allocations: true))
                            sharedValidation!.Observe(scenario!, template.Id, policy, events, state.FloorLevel, scalingWeight, simulationConfiguration);

                        using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration, allocations: true))
                            PrintSharedWorldEvents(template.Id, policy, progressionPolicy, adaptiveOptions.PurchasingStrategy, events);
                    }

                    reporter.Advance($"{template.Name} | {policy} | Campaign {iteration + 1}/{iterations} | {outcome} | Floors cleared: {highestClearedFloor}/{maximumLevel}");
                }

                using (DiagnosticProfiler.Measure(ProfileArea.Validation, allocations: true))
                {
                    ValidateStats(rows, iterations, progressionPolicy, adaptiveOptions);

                    // Floor rows already contain cumulative combat measurements from the simulator.
                    // Do not merge an additional encounter observer into these same counters.
                    for (var level = 1; level <= maximumLevel; level++)
                        ValidateFloorCombatAccounting(rows[level], level);
                }

                checked
                {
                    var floorsReached = rows.Sum(row => (long)row.Reached);
                    var floorsCleared = rows.Sum(row => (long)row.Cleared);
                    var encounters = rows.Sum(row => (long)row.Encounters);
                    var rounds = rows.Sum(row => (long)row.Rounds);
                    totalFloorsReached += floorsReached;
                    totalFloorsCleared += floorsCleared;
                    totalEncounters += encounters;
                    totalRounds += rounds;
                    DiagnosticProfiler.Add(ProfileCount.FloorsReached, floorsReached);
                    DiagnosticProfiler.Add(ProfileCount.FloorsCleared, floorsCleared);
                    DiagnosticProfiler.Add(ProfileCount.EncounterAttempts, encounters);
                    DiagnosticProfiler.Add(ProfileCount.CombatRounds, rounds);
                }

                using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration, allocations: true))
                    Print(template.Name, policy, rows, iterations, progressionPolicy, reportProgressionDetails);
            }
        }

        if (reporter.Completed != reporter.Total || completedCampaigns != totalCampaigns || completedCampaigns != reporter.Completed)
            throw new InvalidOperationException("Combat endurance campaign count mismatch.");

        Console.WriteLine($"\nTotal campaigns completed by diagnostic: {completedCampaigns:N0}");
        Console.WriteLine($"Campaigns clearing every configured floor: {finishedCampaigns:N0}");
        Console.WriteLine($"Campaigns stopped before the final floor clear: {completedCampaigns - finishedCampaigns:N0}");
        Console.WriteLine($"Full-clear rate: {100M * finishedCampaigns / completedCampaigns:F2}%");
        Console.WriteLine($"Floors reached: {totalFloorsReached:N0}; floors cleared: {totalFloorsCleared:N0}");
        Console.WriteLine($"Encounter attempts: {totalEncounters:N0}; combat rounds: {totalRounds:N0}");
        if (sharedValidation != null) PrintSharedWorldValidation(sharedValidation.Complete(totalCampaigns));
        Console.WriteLine("Statistical validation: PASSED");
        Console.WriteLine("================ END COMBAT ENDURANCE ================");

        reporter.Report($"All {reporter.Completed:N0} campaign simulations completed and passed validation.");
    }

    private static string CreateSimulationConfiguration(CombatDecisionPolicy decisionPolicy,
        EquipmentProgressionPolicy progressionPolicy, AdaptiveProgressionOptions adaptiveOptions, int maximumLevel)
    {
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            DecisionPolicy = decisionPolicy,
            ProgressionPolicy = progressionPolicy,
            MaximumLevel = maximumLevel,
            AdaptiveOptions = progressionPolicy == EquipmentProgressionPolicy.Adaptive ? adaptiveOptions : null
        });
    }

    private static int RunCampaign(IServiceProvider provider, CombatEnduranceRunState state,
        CombatEnduranceStats[] rows, int maximumLevel, bool traceCombat, CombatDecisionPolicy decisionPolicy, int iteration, DiagnosticReproducibilityHelper? reproducibility)
    {
        var factory = provider.GetRequiredService<IFloorFactory>();
        var coordinator = provider.GetRequiredService<CombatRoundCoordinator>();
        var skillHelper = provider.GetRequiredService<CombatSkillHelper>();
        var lootService = provider.GetRequiredService<ILootService>();
        var craftingService = provider.GetRequiredService<ICraftingService>();
        var randomProvider = provider.GetRequiredService<IRandomProvider>();
        var scalingService = provider.GetRequiredService<IMonsterScalingProfileService>();

        List<Ingredient> ingredients;
        List<Recipe> recipes;
        using (DiagnosticProfiler.Measure(ProfileArea.ReferenceDataRead, allocations: true))
            ingredients = provider.GetRequiredService<IIngredientDao>().GetAllIngredients();
        using (DiagnosticProfiler.Measure(ProfileArea.ReferenceDataRead, allocations: true))
            recipes = provider.GetRequiredService<IRecipeDao>().GetAllRecipes();

        var runeCatalog = new DiagnosticRuneRecipeCatalog(recipes, ingredients);
        var highestClearedFloor = 0;
        var preparationHistory = new PreparationHistory();

        for (var level = 1; level <= maximumLevel; level++)
        {
            state.BeginFloor(level);

            var row = rows[level];
            var reachedBefore = row.Reached;
            var clearedBefore = row.Cleared;
            var stoppedBefore = (long)row.Deaths + row.Stalls + row.Timeouts;

            var countersBefore = reproducibility == null ? null : CaptureFingerprintCounters(row);
            var cleared = RunFloor(state, row, maximumLevel, factory, coordinator, skillHelper,
                lootService, craftingService, recipes, ingredients, randomProvider, scalingService, traceCombat, decisionPolicy, iteration, preparationHistory, reproducibility, runeCatalog);

            if (row.Reached - reachedBefore != 1 || row.Cleared - clearedBefore != (cleared ? 1 : 0) ||
                (long)row.Deaths + row.Stalls + row.Timeouts - stoppedBefore != (cleared ? 0 : 1))
                throw new InvalidOperationException($"Floor {level}: campaign outcome accounting failed.");

            if (reproducibility != null)
            {
                using (DiagnosticProfiler.Measure(ProfileArea.FingerprintFloorObservation, allocations: true))
                {
                    var countersAfter = CaptureFingerprintCounters(row);
                    reproducibility.Record("floor-outcome", new { Floor = level, Cleared = cleared, Counters = countersAfter.ToDictionary(pair => pair.Key, pair => pair.Value - countersBefore![pair.Key]) });
                }
                RecordPlayerState(reproducibility, "floor-exit", state.Player);
            }

            if (!cleared)
                break;

            highestClearedFloor = level;
        }

        return highestClearedFloor;
    }

    private static bool RunFloor(CombatEnduranceRunState state, CombatEnduranceStats s, int maximumLevel,
        IFloorFactory factory, CombatRoundCoordinator coordinator, CombatSkillHelper skillHelper,
        ILootService lootService, ICraftingService craftingService, List<Recipe> recipes,
        List<Ingredient> ingredients, IRandomProvider randomProvider, IMonsterScalingProfileService scalingService,
        bool traceCombat, CombatDecisionPolicy decisionPolicy, int iteration, PreparationHistory preparationHistory, DiagnosticReproducibilityHelper? reproducibility, DiagnosticRuneRecipeCatalog runeCatalog)
    {
        using var profileFloor = DiagnosticProfiler.Measure(ProfileArea.Floor, allocations: true);
        var player = state.Player;
        var level = state.FloorLevel;

        if (player.Level != level)
            throw new InvalidOperationException($"Player level {player.Level} does not match diagnostic floor level {level}.");

        s.Reached++;
        s.StartingGold += player.AvailableGold();
        s.StartingIngredientQuantity += player.Inventory.Ingredients.Sum(i => (long)i.Quantity);
        s.StartingRuneQuantity += player.Inventory.Runes.Sum(r => (long)r.Quantity);

        var stopped = false;
        var inCombat = false;

        ThreatLevel? currentEncounterThreat = null;

        try
        {
            var scalingProfile = scalingService.CreateProfile(player);
            scalingProfile.Validate();

            Floor floor;
            using (DiagnosticProfiler.Measure(ProfileArea.FloorGeneration, allocations: true))
            using (state.World?.BeginFloorGeneration(level))
                floor = factory.CreateFloor(level, campaign: state.AdventureMode == AdventureMode.Campaign, randomMap: true, profile: scalingProfile);

            state.ObserveGeneratedFloor(floor);
            s.MonstersGenerated += floor.Rooms.Sum(r => r.Monsters.Count);
            if (reproducibility != null)
                using (DiagnosticProfiler.Measure(ProfileArea.FingerprintFloorObservation, allocations: true))
                    reproducibility.Record("floor-generation", new { Floor = level, Rooms = floor.Rooms.Select(r => r.Monsters.Select(m => new { m.Name, m.Level, m.ThreatLevel, m.MaxHealth, m.AttackPower, m.DefensePower, m.Resistance, m.DamageType, m.AttackElement, m.ElementalPower, m.Vulnerability, m.Resilience }).ToArray()).ToArray() });

            if (level == 1)
                InitializeStarterPack(state, floor, recipes, randomProvider, s, traceCombat);

            EncounterPreparationContext? preparationContext = null;
            var focused = state.ProgressionPolicy == EquipmentProgressionPolicy.Adaptive && state.Options.IsEquipmentFocused;
            EquipmentInvestmentContext? InvestmentContext(int expectedFloor) => focused
                ? preparationHistory.CreateInvestmentContext(player, state.AdventureMode, expectedFloor) : null;

            void RecordInvestment(EquipmentInvestmentDecisionSnapshot decision)
            {
                preparationHistory.RecordInvestment(decision);
                reproducibility?.Record("equipment-investment", decision);
            }

            void VisitMerchant(int expectedFloor, bool hasUpcomingCombat = true)
            {
                using var sharedMerchant = state.ActivateShared();
                if (state.ProgressionPolicy == EquipmentProgressionPolicy.Adaptive)
                {
                    preparationContext = hasUpcomingCombat ? preparationHistory.CreateContext(player, state.AdventureMode, expectedFloor) : null;
                    if (traceCombat && preparationContext != null)
                        Console.WriteLine($"PREPARATION: floor={preparationContext.ExpectedFloor}, boss={preparationContext.PreparingForBoss}, burst={preparationContext.Health?.IncomingBurstDamage.ToString("F2") ?? "n/a"}, basic wear={preparationContext.EstimatedBasicAttacksRequired?.ToString() ?? "threshold"}; source={preparationContext.Health?.Source ?? preparationContext.WearSource}");
                    DiagnosticAdaptiveMerchantHelper.Shop(player, floor, state.CombatPolicy, s, state.Options, state.EnchantedWeapons, traceCombat,
                        estimatedBasicAttacksRequired: preparationContext?.EstimatedBasicAttacksRequired, preparationContext: preparationContext,
                        investmentContext: InvestmentContext(expectedFloor), onInvestmentDecision: focused ? RecordInvestment : null);
                }
                else Shop(player, floor, state.CombatPolicy, s, traceCombat, state.ReportProgressionDetails);

                if (reproducibility != null) RecordPlayerState(reproducibility, "merchant-exit", player);
            }

            // Full-clear policy: easier rooms first, boss rooms last.
            var rooms = floor.Rooms.Where(r => r.Monsters.Any(m => m.CurrentHealth > 0))
                .OrderBy(r => r.Monsters.Where(m => m.CurrentHealth > 0).Max(m => m.ThreatLevel))
                .ThenBy(r => r.Monsters.Count(m => m.CurrentHealth > 0))
                .ToList();

            // Preserve the original visit schedule: Adaptive at entry; both policies after victories.
            if (state.ProgressionPolicy == EquipmentProgressionPolicy.Adaptive)
                VisitMerchant(level);

            for (var roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
            {
                var room = rooms[roomIndex];
                var monsters = room.Monsters.ToList();
                var living = monsters.Where(m => m.CurrentHealth > 0).ToList();

                if (living.Count == 0)
                    continue;

                var investmentContext = InvestmentContext(level);
                PrepareForEncounter(state, craftingService, recipes, ingredients, s, traceCombat, investmentContext, runeCatalog);
                // Capture only this encounter at entry. Do not publish these samples to the merchant
                // until the encounter is over; no future-room information enters the policy.
                var observedEnemies = focused ? living.Select(m => new EquipmentCombatSample(
                    Math.Max(1, m.MaxHealth), Math.Max(0M, m.DefensePower), Math.Max(0M, m.Resistance),
                    Math.Max(0M, m.AttackPower), m.DamageType, m.GetStat(StatType.Speed) > player.GetStat(StatType.Speed) ? 1M : 0M,
                    EnemyElementalDamage: Math.Max(0, m.ElementalPower ?? 0), EnemyElement: m.AttackElement,
                    EnemyResilience: m.Resilience, EnemyVulnerability: m.Vulnerability)).ToArray() : Array.Empty<EquipmentCombatSample>();

                player.CurrentRoom = room;

                var diagnosticKillsBefore = s.DiagnosticMonstersKilled;
                var encounterThreat = living.Max(m => m.ThreatLevel);
                var bossMonster = living.OfType<BossMonster>().SingleOrDefault();
                var boss = bossMonster != null;

                currentEncounterThreat = encounterThreat;

                s.RecordEncounterAttempt(encounterThreat, boss);

                if (Charges(player, ConsumableType.Health) == 0)
                    s.EncountersWithoutHealthSupplies++;

                if (reproducibility != null) RecordPlayerState(reproducibility, "encounter-prepared", player);
                inCombat = true;

                EncounterOutcome outcome;
                BossPreparationSnapshot? bossEntry = null;
                DiagnosticBossPreparationHelper.HealingCounterSnapshot startingCounters = default;
                var entryCaptured = false;
                EncounterOutcome? capturedOutcome = null;
                var basicAttacksBefore = s.Attacks;
                var roundHealthLostBefore = s.HealthLost;
                long maximumObservedRoundLoss = 0;
                var observedRounds = 0;
                WeaponlessCombatObservation? weaponlessObservation = null;
                EncounterOutcome? weaponlessOutcome = null;

                void ObserveRoundStart() => roundHealthLostBefore = s.HealthLost;

                void ObserveRoundComplete()
                {
                    var lost = checked(s.HealthLost - roundHealthLostBefore);
                    if (lost < 0) throw new InvalidOperationException("Negative round health loss in preparation history.");
                    maximumObservedRoundLoss = Math.Max(maximumObservedRoundLoss, lost);
                    observedRounds++;
                }

                void ObserveWeaponless(WeaponlessCombatObservation observation, EncounterOutcome result)
                {
                    if (weaponlessObservation != null) throw new InvalidOperationException("Duplicate weaponless encounter observation.");
                    if (observation.GracePeriodExhausted != result.IsWeaponlessStall())
                        throw new InvalidOperationException("Weaponless observation does not match encounter outcome.");
                    weaponlessObservation = observation;
                    weaponlessOutcome = result;
                    s.RecordWeaponlessObservation(observation, result);
                }

                void CaptureEncounterEntry()
                {
                    if (entryCaptured)
                        throw new InvalidOperationException("Duplicate endurance encounter entry observation.");

                    entryCaptured = true;

                    s.RecordRepairSupplyObservation(DiagnosticRepairSupplyHelper.GetRepairSupplySnapshot(player, s.RepairThreshold));

                    if (bossMonster == null) return;

                    bossEntry = DiagnosticBossPreparationHelper.Capture(player, bossMonster, skillHelper, state.CombatPolicy,
                        state.Options with { RepairThreshold = s.RepairThreshold }, preparationContext, living);
                    startingCounters = DiagnosticBossPreparationHelper.CaptureHealingCounters(s);
                }

                void CaptureEncounterExit(EncounterOutcome result)
                {
                    if (capturedOutcome.HasValue)
                        throw new InvalidOperationException("Duplicate endurance encounter exit observation.");

                    if (!entryCaptured)
                        throw new InvalidOperationException("Endurance encounter finished without its entry observation.");

                    capturedOutcome = result;

                    if (bossMonster == null) return;

                    if (bossEntry == null)
                        throw new InvalidOperationException("Boss encounter completed without a preparation snapshot.");

                    var preparation = DiagnosticBossPreparationHelper.Complete(bossEntry, player, bossMonster, result, startingCounters, s);
                    preparation.Validate();
                    s.BossPreparationResults.Add(preparation);
                }

                void RecordFailure(EncounterFailureSnapshot snapshot)
                {
                    s.RecordEncounterFailure(snapshot);
                    reproducibility?.RecordFailure(snapshot);
                }

                try
                {
                    using var combatEvent = state.World == null ? null : state.BeginEvent(DiagnosticRandomDomain.Combat, level, state.RoomIndex(room));
                    outcome = Encounter(player, monsters, coordinator, skillHelper, state.CombatPolicy, s, traceCombat,
                        onRoundStarted: ObserveRoundStart, onRoundCompleted: ObserveRoundComplete, decisionPolicy: decisionPolicy,
                        onEncounterStarted: CaptureEncounterEntry, onEncounterFinished: CaptureEncounterExit,
                        onEncounterFailure: reproducibility == null ? s.RecordEncounterFailure : RecordFailure, iteration: iteration,
                        maintenanceAware: state.ProgressionPolicy == EquipmentProgressionPolicy.Adaptive,
                        onWeaponlessObserved: ObserveWeaponless, readinessOptions: state.Options with { RepairThreshold = s.RepairThreshold },
                        investmentContext: investmentContext, recentInvestments: preparationHistory.RecentInvestments,
                        estimatedBasicAttacksRequired: focused ? preparationContext?.EstimatedBasicAttacksRequired : null);
                }
                finally
                {
                    // Count only opponents alive at entry, even if cleanup changes the encounter list.
                    s.MonstersDefeated = checked(s.MonstersDefeated + living.Count(m => m.CurrentHealth <= 0));
                }

                if (capturedOutcome != outcome)
                    throw new InvalidOperationException("Endurance encounter exit does not match its returned outcome.");
                if (weaponlessObservation == null || weaponlessOutcome != outcome)
                    throw new InvalidOperationException("Endurance weaponless observation does not match its returned outcome.");

                if (s.DiagnosticMonstersKilled - diagnosticKillsBefore != living.Count(m => m.CurrentHealth <= 0))
                    throw new InvalidOperationException("Endurance encounter defeat count does not reconcile.");

                inCombat = false;

                if (reproducibility != null)
                {
                    using (DiagnosticProfiler.Measure(ProfileArea.FingerprintEncounterObservation, allocations: true))
                        reproducibility.Record("encounter-outcome", new { Floor = level, RoomIndex = roomIndex, Outcome = outcome, Rounds = observedRounds, MaximumObservedRoundLoss = maximumObservedRoundLoss, BasicAttacks = s.Attacks - basicAttacksBefore, Monsters = living.Select(m => new { m.Name, m.CurrentHealth }).ToArray() });
                    RecordPlayerState(reproducibility, "encounter-exit", player);
                }

                switch (outcome)
                {
                    case EncounterOutcome.Victory:
                        s.RecordEncounterVictory(encounterThreat, boss);
                        break;

                    case EncounterOutcome.Death:
                        s.RecordDeath(encounterThreat);
                        RecordDeathState(player, s);
                        stopped = true;
                        break;

                    case EncounterOutcome.Timeout:
                        s.Timeouts++;
                        stopped = true;
                        break;

                    case EncounterOutcome.Stall:
                    case EncounterOutcome.WeaponlessStall:
                        // WeaponlessStalls is a subset recorded by RecordWeaponlessObservation.
                        // Never increment Deaths or manufacture monster death attribution here.
                        s.Stalls++;
                        stopped = true;
                        break;

                    default:
                        throw new ArgumentOutOfRangeException(nameof(outcome));
                }

                if (stopped)
                    break;

                currentEncounterThreat = null;

                if (observedRounds > 0)
                    preparationHistory.RecordVictory(level, boss, maximumObservedRoundLoss, checked(s.Attacks - basicAttacksBefore));

                if (focused) preparationHistory.RecordCombatSamples(level, boss, observedEnemies);
                CollectLoot(player, monsters, floor, lootService, state.AdventureMode, s, traceCombat, state);
                if (focused) DiagnosticLootUpgradeHelper.ApplyContextualLootUpgrades(player, s, state.CombatPolicy,
                    s.RepairThreshold, InvestmentContext(level)!);
                Rest(player, s, traceCombat);
                // Anticipate a known next-floor milestone at the last normal shopping opportunity.
                // Do not inspect future monsters or use their randomized statistics.
                var expectedFloor = roomIndex == rooms.Count - 1 && level < maximumLevel ? level + 1 : level;
                VisitMerchant(expectedFloor, hasUpcomingCombat: roomIndex < rooms.Count - 1 || level < maximumLevel);
            }

            if (!stopped)
            {
                if (state.ProgressionPolicy == EquipmentProgressionPolicy.Adaptive)
                    ManageAdaptiveRunes(player, craftingService, recipes, ingredients, s, state.Options, traceCombat, InvestmentContext(level), runeCatalog);
                else if (state.RuneProgression != null)
                    ManageRuneProgression(player, craftingService, recipes, ingredients, state.RuneProgression, s, traceCombat, runeCatalog);

                // Credit the next-level reward to the floor that earned it.
                if (level < maximumLevel)
                {
                    var gold = player.AvailableGold();

                    using (state.BeginEvent(DiagnosticRandomDomain.PlayerLevelUp, level + 1)) player.LevelUp();
                    state.WorldFingerprints?.Record(DiagnosticRandomDomain.PlayerLevelUp, new { Gold = player.AvailableGold() - gold }, level + 1);

                    s.Income += player.AvailableGold() - gold;
                }
            }
        }
        catch (PlayerDeathException)
        {
            if (inCombat && currentEncounterThreat == null)
                throw new InvalidOperationException("Player died during combat without an assigned encounter threat.");

            s.RecordDeath(inCombat ? currentEncounterThreat : null, curse: true);

            RecordDeathState(player, s);

            stopped = true;

            if (traceCombat)
                Console.WriteLine($"CURSE DEATH: {player.Archetype.Name}, floor {level}, HP {player.CurrentHealth}/{player.MaxHealth}, Gold {player.AvailableGold():F2}");
        }

        if (!stopped)
            s.Cleared++;

        s.EndGold += player.AvailableGold();
        s.EndingIngredientQuantity += player.Inventory.Ingredients.Sum(i => (long)i.Quantity);

        RecordRuneInventory(player, s);
        if (state.ReportProgressionDetails)
            RecordProgressionEquipment(state, s);

        return !stopped;
    }

    // Only detached gameplay values are hashed. No entity references, runtime IDs or timings.
    private static void RecordPlayerState(DiagnosticReproducibilityHelper reproducibility, string category, Player player)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.FingerprintPlayerObservation, allocations: true);
        reproducibility.Record(category, new
        {
            player.Level, player.MaxHealth, player.CurrentHealth, player.DodgeChance,
            Gold = player.AvailableGold(), player.Inventory.Capacity,
            Archetype = new { player.Archetype.HealthBase, player.Archetype.AttackBonus, player.Archetype.MagicBonus, player.Archetype.DefenseBonus, player.Archetype.ResistanceBonus, player.Archetype.Speed },
            Items = player.Inventory.Items.Select(item => new
            {
                item.Name, item.ItemType, item.RequiredLevel, item.Durability, item.Value, item.Weight,
                Weapon = item is Weapon weapon ? new { weapon.AttackPower, weapon.DamageType, Equipped = weapon.IsEquipped(), Cursed = weapon.IsCursed(), RuneId = weapon.EquippedRune?.RuneId, Tier = weapon.EquippedRune?.Tier } : null,
                Armor = item is Armor armor ? new { armor.DefensePower, armor.Resistance, armor.ArmorType, Equipped = armor.IsEquipped(), Cursed = armor.IsCursed(), RuneId = armor.EquippedRune?.RuneId, Tier = armor.EquippedRune?.Tier } : null,
                Consumable = item is Consumable consumable ? new { consumable.Power, consumable.ConsumableType } : null
            }).ToArray(),
            Runes = player.Inventory.Runes.Select(r => new { r.RuneId, r.Tier, r.Quantity }).ToArray(),
            Ingredients = player.Inventory.Ingredients.Select(i => new { i.IngredientId, i.Quantity }).ToArray()
        });
    }

    // Rows aggregate multiple simulations. Record only this simulation's floor deltas.
    private static Dictionary<string, decimal> CaptureFingerprintCounters(CombatEnduranceStats s)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.FingerprintCounterCapture, allocations: true);
        return new()
        {
            [nameof(s.Rounds)] = s.Rounds,
            [nameof(s.Attacks)] = s.Attacks,
            [nameof(s.Skills)] = s.Skills,
            [nameof(s.Ultimates)] = s.Ultimates,
            [nameof(s.MonstersGenerated)] = s.MonstersGenerated,
            [nameof(s.MonstersDefeated)] = s.MonstersDefeated,
            [nameof(s.Encounters)] = s.Encounters,
            [nameof(s.WonEncounters)] = s.WonEncounters,
            [nameof(s.Deaths)] = s.Deaths,
            [nameof(s.Stalls)] = s.Stalls,
            [nameof(s.Timeouts)] = s.Timeouts,
            [nameof(s.HealthUses)] = s.HealthUses,
            [nameof(s.RepairUses)] = s.RepairUses,
            [nameof(s.ResourceUses)] = s.ResourceUses,
            [nameof(s.RestCount)] = s.RestCount,
            [nameof(s.HealthLost)] = s.HealthLost,
            [nameof(s.HealthRestored)] = s.HealthRestored,
            [nameof(s.DamageDealt)] = s.DamageDealt,
            [nameof(s.DurabilityRestored)] = s.DurabilityRestored,
            [nameof(s.WeaponBreaks)] = s.WeaponBreaks,
            [nameof(s.ArmorBreaks)] = s.ArmorBreaks,
            [nameof(s.WeaponUpgrades)] = s.WeaponUpgrades,
            [nameof(s.ArmorUpgrades)] = s.ArmorUpgrades,
            [nameof(s.MerchantVisits)] = s.MerchantVisits,
            [nameof(s.WeaponPurchases)] = s.WeaponPurchases,
            [nameof(s.ArmorPurchases)] = s.ArmorPurchases,
            [nameof(s.HealthPurchases)] = s.HealthPurchases,
            [nameof(s.RepairPurchases)] = s.RepairPurchases,
            [nameof(s.ResourcePurchases)] = s.ResourcePurchases,
            [nameof(s.EnchantmentAttempts)] = s.EnchantmentAttempts,
            [nameof(s.EnchantmentSuccesses)] = s.EnchantmentSuccesses,
            [nameof(s.EnchantmentFailures)] = s.EnchantmentFailures,
            [nameof(s.EnchantmentAttackGained)] = s.EnchantmentAttackGained,
            [nameof(s.ArmorEnchantAttempts)] = s.ArmorEnchantAttempts,
            [nameof(s.ArmorEnchantSuccesses)] = s.ArmorEnchantSuccesses,
            [nameof(s.ArmorEnchantFailures)] = s.ArmorEnchantFailures,
            [nameof(s.ArmorDefenseGained)] = s.ArmorDefenseGained,
            [nameof(s.ArmorResistanceGained)] = s.ArmorResistanceGained,
            [nameof(s.RunesCrafted)] = s.RunesCrafted,
            [nameof(s.RunesFused)] = s.RunesFused,
            [nameof(s.WeaponRunesEquipped)] = s.WeaponRunesEquipped,
            [nameof(s.ArmorRunesEquipped)] = s.ArmorRunesEquipped,
            [nameof(s.RunesReplaced)] = s.RunesReplaced,
            [nameof(s.RunesSold)] = s.RunesSold,
            [nameof(s.Income)] = s.Income,
            [nameof(s.Supplies)] = s.Supplies,
            [nameof(s.Equipment)] = s.Equipment,
            [nameof(s.EndGold)] = s.EndGold,
            [nameof(s.SaleRevenue)] = s.SaleRevenue,
            [nameof(s.EnchantmentCost)] = s.EnchantmentCost,
            [nameof(s.ArmorEnchantCost)] = s.ArmorEnchantCost,
            [nameof(s.EquipmentInvestmentPurchases)] = s.EquipmentInvestmentPurchases,
            [nameof(s.EquipmentInvestmentEnchantments)] = s.EquipmentInvestmentEnchantments,
            [nameof(s.EquipmentInvestmentReplacements)] = s.EquipmentInvestmentReplacements,
            [nameof(s.EquipmentReplacementGrossSpend)] = s.EquipmentReplacementGrossSpend,
            [nameof(s.EquipmentReplacementSaleRevenue)] = s.EquipmentReplacementSaleRevenue,
        };
    }

    private sealed class PreparationHistory
    {
        private sealed record ObservedFloor(int Level, long PeakRoundHealthLoss, int PeakEncounterBasicAttacks);
        private ObservedFloor? _ordinary;
        private ObservedFloor? _boss;
        private readonly Queue<(int Floor, bool Boss, EquipmentCombatSample Sample)> _combatSamples = new();
        private readonly Queue<EquipmentInvestmentDecisionSnapshot> _investments = new();
        public IReadOnlyList<EquipmentInvestmentDecisionSnapshot> RecentInvestments => _investments.ToArray();

        public void RecordInvestment(EquipmentInvestmentDecisionSnapshot decision)
        {
            _investments.Enqueue(decision);
            if (_investments.Count > 12) _investments.Dequeue();
        }

        public void RecordCombatSamples(int floor, bool boss, IEnumerable<EquipmentCombatSample> samples)
        {
            foreach (var sample in samples)
            {
                sample.Validate();
                _combatSamples.Enqueue((floor, boss, sample));
                if (_combatSamples.Count > 24) _combatSamples.Dequeue();
            }
        }

        public EquipmentInvestmentContext CreateInvestmentContext(Player player, AdventureMode mode, int expectedFloor)
        {
            using var profile = DiagnosticProfiler.Measure(ProfileArea.InvestmentContextBuild, allocations: true);
            var boss = DiagnosticBossPreparationHelper.IsScheduledBossFloor(mode, expectedFloor);
            var baseline = EquipmentInvestmentContext.CreateDefault(player, expectedFloor, boss);
            var history = _combatSamples.Where(x => x.Floor >= expectedFloor - 2 && (!x.Boss || boss)).ToArray();
            if (history.Length == 0) return baseline;
            // Half public envelope (including the next floor), half recent observed enemies.
            // Historical initiative is recomputed only when new observations are made; it is a proxy.
            var baselineWeight = baseline.Samples.Sum(x => x.Weight);
            var historicalWeight = history.Sum(x => x.Sample.Weight);
            return new EquipmentInvestmentContext(baseline.Samples.Select(x => x with { Weight = 0.5M * x.Weight / baselineWeight })
                .Concat(history.Select(x => x.Sample with { Weight = 0.5M * x.Sample.Weight / historicalWeight })),
                $"Public profile + {history.Length} prior enemy observations (floors {string.Join(",", history.Select(x => x.Floor).Distinct())}); equal source weights; no future enemy preview");
        }

        public void RecordVictory(int level, bool boss, long peakRoundHealthLoss, int basicAttacks)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(peakRoundHealthLoss);
            ArgumentOutOfRangeException.ThrowIfNegative(basicAttacks);
            var previous = boss ? _boss : _ordinary;
            // Keep the latest observed floor in each category. Maxima from that floor are a
            // conservative planning proxy, not a forecast of a specific generated encounter.
            var observation = previous != null && previous.Level == level
                ? new ObservedFloor(level, Math.Max(previous.PeakRoundHealthLoss, peakRoundHealthLoss), Math.Max(previous.PeakEncounterBasicAttacks, basicAttacks))
                : new ObservedFloor(level, peakRoundHealthLoss, basicAttacks);
            if (boss) _boss = observation;
            else _ordinary = observation;
        }

        public EncounterPreparationContext CreateContext(Player player, AdventureMode mode, int expectedFloor)
        {
            var preparingForBoss = DiagnosticBossPreparationHelper.IsScheduledBossFloor(mode, expectedFloor);
            var observations = new[] { _ordinary, preparingForBoss ? _boss : null }.OfType<ObservedFloor>().ToArray();
            long? peakLoss = observations.Length == 0 ? null : observations.Max(x => x.PeakRoundHealthLoss);
            int? peakAttacks = observations.Length == 0 ? null : observations.Max(x => x.PeakEncounterBasicAttacks);
            var source = observations.Length == 0 ? "No completed combat observations" :
                $"Per-run observed maximum round HP loss and basic attacks per victory, latest {(preparingForBoss ? "ordinary/boss" : "ordinary")} sample floors {string.Join(",", observations.Select(x => x.Level).Distinct())}";
            return DiagnosticBossPreparationHelper.CreatePlanningContext(player, mode, expectedFloor, peakLoss, peakAttacks, source);
        }
    }

    private static void ValidateFloorCombatAccounting(CombatEnduranceStats s, int level)
    {
        try
        {
            s.ValidateCombatAccounting();
            s.OutgoingDoT.ValidateCompleteHealthAccounting();
            s.IncomingDoT.ValidateCompleteHealthAccounting();

            if (s.DiagnosticMonstersKilled != s.MonstersDefeated)
                throw new InvalidOperationException("Diagnostic monster defeats do not match floor defeats.");

            if (s.AttributedPlayerDeaths + s.UnattributedPlayerDeaths != (long)s.Deaths - s.OutOfCombatDeaths)
                throw new InvalidOperationException("Combat death attribution does not reconcile with floor deaths.");
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException($"Floor {level}: endurance combat accounting failed.", ex);
        }
    }

    private static void InitializeStarterPack(CombatEnduranceRunState state, Floor floor, List<Recipe> recipes,
        IRandomProvider randomProvider, CombatEnduranceStats s, bool traceCombat)
    {
        var player = state.Player;

        var starterRune = GiftRuneStarterPack(player, floor, recipes, randomProvider, s, traceCombat, state);
        using (state.BeginEvent(DiagnosticRandomDomain.StarterRuneSelection, state.FloorLevel, 1))
            state.RuneProgression = CreateRuneProgressionState(starterRune, randomProvider, traceCombat);
        state.WorldFingerprints?.Record(DiagnosticRandomDomain.StarterRuneSelection, new { state.RuneProgression.WeaponElement, state.RuneProgression.ArmorElement, state.RuneProgression.PreferWeapon }, state.FloorLevel, 1);

        List<Item> gifts;
        using (state.BeginEvent(DiagnosticRandomDomain.StarterPack, state.FloorLevel))
            gifts = floor.Merchant.GetMerchantGifts(player.Archetype.ArchetypeType, state.FloorLevel);
        if (state.World != null)
        {
            // Weapon eligibility is archetype-type specific. Compare complete gifts
            // within the same eligibility group, not martial versus magical gifts.
            state.WorldFingerprints!.Record(DiagnosticRandomDomain.StarterPack, new
            {
                SourceGiftSeed = DiagnosticSeedGenerator.GenerateEvent(state.World.Scenario, DiagnosticRandomDomain.StarterPack, state.FloorLevel),
                Gifts = gifts.Select(CombatEnduranceRunState.DescribeItem).ToArray()
            }, state.FloorLevel, (int)player.Archetype.ArchetypeType);
            for (var i = 0; i < gifts.Count; i++) state.RegisterItem(gifts[i], 4, state.FloorLevel, (int)player.Archetype.ArchetypeType, i);
        }
        foreach (var gift in gifts)
        {
            try
            {
                player.Inventory.AddItem(gift);
                EquipBest(player, s);
            }
            catch (InventoryException)
            {
                s.RejectedLoot++;
            }
        }
    }

    private static void PrepareForEncounter(CombatEnduranceRunState state, ICraftingService craftingService,
        List<Recipe> recipes, List<Ingredient> ingredients, CombatEnduranceStats s, bool traceCombat, EquipmentInvestmentContext? investmentContext, DiagnosticRuneRecipeCatalog runeCatalog)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.EncounterPreparation, allocations: true);
        var player = state.Player;

        Rest(player, s, traceCombat);

        if (state.ProgressionPolicy == EquipmentProgressionPolicy.Adaptive)
        {
            if (investmentContext != null) EquipBest(player, s, state.CombatPolicy, s.RepairThreshold, investmentContext, recordUpgrades: false);
            ManageAdaptiveRunes(player, craftingService, recipes, ingredients, s, state.Options, traceCombat, investmentContext, runeCatalog);
        }
        else
        {
            if (!state.EnchantmentAttempted)
            {
                using var sharedEnchant = state.ActivateShared();
                state.EnchantmentAttempted = TryEnchantWeapon(player, s, state.EnchantedWeapons, traceCombat);
            }
            if (state.RuneProgression != null)
                ManageRuneProgression(player, craftingService, recipes, ingredients, state.RuneProgression, s, traceCombat, runeCatalog);
        }

        RecordWeaponState(player, s, state.EnchantedWeapons);
        RecordRuneState(player, s);
    }
}
