using ConsoleGame.Diagnostics.Validation;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillProgressionHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMonsterScalingHelper;
using static ConsoleGame.Diagnostics.Reporting.SkillProgressionReporter;
using static ConsoleGame.Diagnostics.Validation.SkillProgressionValidator;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class SkillProgressionDiagnostic
{
    private const int MaximumSupportedLevel = 30;
    private const int TargetCohortSize = 6;

    private const int TemplateSelectionChannel = 100;
    private const int TargetScalingChannel = 200;
    private const int PlayerCreationChannel = 300;
    private const int SkillTrialChannel = 400;
    private const int StackingTrialChannel = 500;

    #region Diagnostic Models

    private sealed record DiagnosticData(
        List<Archetype> Archetypes,
        List<Monster> Templates,
        Dictionary<int, List<Item>> Pools,
        Dictionary<(bool, ElementType, RarityLevel), Rune> Runes,
        CombatSkillHelper Availability,
        GearProfile[] Profiles);

    private sealed record LevelConfiguration(
        int Level,
        MonsterScalingProfile ScalingProfile,
        Dictionary<ThreatLevel, Monster[]> EligibleTemplates,
        ThreatLevel[] Threats,
        HashSet<SkillProgressionKey> ExpectedSkills,
        HashSet<SkillStackingKey> ExpectedStacking);

    private sealed class LevelResults
    {
        public readonly Dictionary<SkillProgressionKey, SkillProgressionStats> Skills = new();

        public readonly Dictionary<SkillStackingKey, SkillStackingStats> Stacking = new();

        public long CompletedSkillTrials { get; private set; }

        public long CompletedStackingTrials { get; private set; }

        public long CompletedTimelineRounds { get; private set; }

        public long TotalTrials => checked(CompletedSkillTrials + CompletedStackingTrials);

        public void RecordSkillTrial(int rounds)
        {
            checked
            {
                CompletedSkillTrials++;
                CompletedTimelineRounds += rounds;
            }
        }

        public void RecordStackingTrial()
        {
            CompletedStackingTrials = checked(CompletedStackingTrials + 1);
        }
    }

    #endregion

    #region Diagnostic Orchestration

    public static void SkillProgressionDiagnosticLoop(IServiceProvider services, int iterations = 25, int maximumLevel = 30,
        int selectionSeed = 42, int rounds = 40, bool allGearProfiles = false, int minimumLevel = 1,
        Action<string>? progress = null, DiagnosticRandomOptions? randomOptions = null)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.DiagnosticExecution);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rounds);

        if (maximumLevel is < 1 or > MaximumSupportedLevel)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        if (minimumLevel < 1 || minimumLevel > maximumLevel)
            throw new ArgumentOutOfRangeException(nameof(minimumLevel));

        IServiceScope diagnosticScope;
        using (DiagnosticProfiler.Measure(ProfileArea.DiagnosticScopeCreation))
            diagnosticScope = services.CreateScope();
        using var scope = diagnosticScope;

        randomOptions ??= new DiagnosticRandomOptions();
        DiagnosticSharedBattleScenario.ValidateOptions(scope.ServiceProvider, randomOptions, 0M);
        var data = LoadDiagnosticData(scope.ServiceProvider, maximumLevel, allGearProfiles);

        if (DiagnosticProfiler.IsEnabled)
            DiagnosticProfiler.SetConfiguration($"Skill progression | Levels {minimumLevel}-{maximumLevel} | Iterations {iterations} | Rounds {rounds} | Selection seed {selectionSeed} | Shared world {randomOptions.IsSharedWorld} | Base seed {randomOptions.BaseSeed} | Gear profiles {string.Join(", ", data.Profiles)}");

        using (DiagnosticProfiler.Measure(ProfileArea.SkillAccountingValidation))
            ValidateDefinitions(data.Archetypes);

        using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration))
            PrintHeader(iterations, minimumLevel, maximumLevel, selectionSeed, rounds, data.Profiles, randomOptions);

        var levelCount = maximumLevel - minimumLevel + 1;

        var totalSamples = checked(levelCount * iterations * data.Archetypes.Count);

        var reportInterval = Math.Max(1, totalSamples / 100);

        var reporter = new DiagnosticProgressReporter("SkillProgression", totalSamples, progress, reportInterval);

        long totalSkillTrials = 0;
        long totalStackingTrials = 0;
        long totalTimelineRounds = 0;

        long expectedSkillTrials = 0;
        long expectedStackingTrials = 0;
        long expectedTimelineRounds = 0;

        reporter.Report(
            $"Levels {minimumLevel}-{maximumLevel} | {data.Archetypes.Count} archetypes | {data.Profiles.Length} gear profiles | " +
            $"{rounds} rounds per skill trial | {totalSamples:N0} archetype samples");

        for (var level = minimumLevel; level <= maximumLevel; level++)
        {
            using var levelTiming = DiagnosticProfiler.Measure(ProfileArea.DiagnosticLevel);
            var configuration = CreateLevelConfiguration(data, level);

            var levelExpectedSkillTrials = checked((long)configuration.ExpectedSkills.Count * iterations);

            var levelExpectedStackingTrials = checked((long)configuration.ExpectedStacking.Count * iterations);

            var levelExpectedTimelineRounds = checked(levelExpectedSkillTrials * rounds);

            checked
            {
                expectedSkillTrials += levelExpectedSkillTrials;
                expectedStackingTrials += levelExpectedStackingTrials;
                expectedTimelineRounds += levelExpectedTimelineRounds;
            }

            var results = RunLevel(data, configuration, iterations, rounds, selectionSeed, maximumLevel,
                totalSkillTrials, totalStackingTrials, reporter, scope.ServiceProvider, randomOptions);

            ValidateLevelResults(configuration, results, iterations, rounds);

            checked
            {
                totalSkillTrials += results.CompletedSkillTrials;
                totalStackingTrials += results.CompletedStackingTrials;
                totalTimelineRounds += results.CompletedTimelineRounds;
            }

            using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration))
                PrintLevel(level, results.Skills, results.Stacking);

            PrintLevelCompletion(configuration, results);

            reporter.Report(
                $"Level {level:D2} completed and passed validation | " +
                $"{configuration.ExpectedSkills.Count:N0} skill configurations | " +
                $"{configuration.ExpectedStacking.Count:N0} stacking configurations | " +
                $"{results.CompletedSkillTrials:N0} skill trials | " +
                $"{results.CompletedStackingTrials:N0} stacking trials");
        }

        ValidateDiagnosticCompletion(reporter, totalSkillTrials, totalStackingTrials, totalTimelineRounds,
            expectedSkillTrials, expectedStackingTrials, expectedTimelineRounds);

        PrintDiagnosticSummary(reporter.Completed, totalSkillTrials, totalStackingTrials, totalTimelineRounds,
            expectedSkillTrials, expectedStackingTrials, expectedTimelineRounds);

        using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration))
            PrintFooter();

        reporter.Report($"All {reporter.Completed:N0} archetype samples completed and passed validation.");

        reporter.Report(
            $"{totalSkillTrials:N0} skill trials | {totalStackingTrials:N0} stacking trials | " +
            $"{checked(totalSkillTrials + totalStackingTrials):N0} total trials | " +
            $"{totalTimelineRounds:N0} sustained timeline rounds");
    }

    #endregion

    #region Dependency and Definition Loading

    private static DiagnosticData LoadDiagnosticData(IServiceProvider provider, int maximumLevel, bool allGearProfiles)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.ReferenceDataRead);
        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(a => a.IsCore)
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.Id)
            .ToList();

        var templates = provider.GetRequiredService<IMonsterDao>().GetAllMonsters()
            .Where(m => m is not BossMonster && m.ThreatLevel != ThreatLevel.Boss)
            .ToList();

        var itemDao = provider.GetRequiredService<IItemDao>();

        var recipeDao = provider.GetRequiredService<IRecipeDao>();

        var availability = provider.GetRequiredService<CombatSkillHelper>();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        if (templates.Count == 0)
            throw new InvalidOperationException("No non-boss diagnostic target templates found.");

        var profiles = GetGearProfiles(allGearProfiles);

        var pools = LoadItemPools(itemDao, maximumLevel);

        var runes = LoadRunes(recipeDao);

        return new DiagnosticData(archetypes, templates, pools, runes, availability, profiles);
    }

    private static GearProfile[] GetGearProfiles(bool allGearProfiles)
    {
        GearProfile[] profiles = allGearProfiles
            ? Enum.GetValues<GearProfile>()
            :
            [
                GearProfile.Lagged,
                GearProfile.Scheduled,
                GearProfile.Enchanted,
                GearProfile.Runed,
                GearProfile.FullProgression
            ];

        if (profiles.Length == 0)
            throw new InvalidOperationException("No diagnostic gear profiles configured.");

        if (profiles.Distinct().Count() != profiles.Length)
            throw new InvalidOperationException("Duplicate diagnostic gear profiles.");

        if (profiles.Any(profile => !Enum.IsDefined(profile)))
            throw new InvalidOperationException("Invalid diagnostic gear profile.");

        return profiles;
    }

    private static Dictionary<int, List<Item>> LoadItemPools(IItemDao itemDao, int maximumLevel)
    {
        // Load all preceding levels even when minimumLevel is higher.
        // Lagged and scheduled loadouts may reference lower-level item pools.
        return Enumerable.Range(1, maximumLevel).ToDictionary(
            level => level,
            level => itemDao.GetItemsAvailableAtLevel(level).Where(item => item is Weapon or Armor).ToList());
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
                throw new InvalidOperationException($"Unsupported diagnostic rune type: {rune.GetType().Name}.");

            if (!Enum.IsDefined(rune.Element) || !Enum.IsDefined(rune.Rarity))
                throw new InvalidOperationException($"Invalid diagnostic rune definition: {rune.Id}.");

            var key = (rune is WeaponRune, rune.Element, rune.Rarity);

            if (!runes.TryAdd(key, rune))
            {
                throw new InvalidOperationException(
                    $"Duplicate diagnostic rune definition: Weapon={key.Item1}, Element={key.Item2}, Rarity={key.Item3}.");
            }
        }

        return runes;
    }

    #endregion

    #region Level Configuration

    private static LevelConfiguration CreateLevelConfiguration(DiagnosticData data, int level)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillLevelConfiguration);
        var scalingProfile = CreateReferenceProfile(data.Archetypes, level);

        scalingProfile.Validate();

        var eligible = data.Templates.Where(template => template.Level <= level)
            .GroupBy(template => template.ThreatLevel)
            .OrderBy(group => group.Key)
            .ToDictionary(group => group.Key, group => group.OrderBy(template => template.Id).ToArray());

        if (eligible.Count == 0)
            throw new InvalidOperationException($"Level {level}: no eligible ordinary/elite target templates.");

        var threats = eligible.Keys.OrderBy(threat => threat).ToArray();

        var expectedSkills = new HashSet<SkillProgressionKey>();

        var expectedStacking = new HashSet<SkillStackingKey>();

        foreach (var archetype in data.Archetypes)
        {
            var unlocked = archetype.Skills.Where(skill => skill.RequiredLevel <= level).ToArray();

            var stackingPairs = StackingPairs(archetype.Skills, level).ToArray();

            foreach (var profile in data.Profiles)
            {
                foreach (var skill in unlocked)
                {
                    foreach (var threat in ThreatsFor(skill, threats))
                    {
                        foreach (var scenario in Scenarios(skill))
                        {
                            ValidateScenarioConfiguration(skill, scenario.Enemies, scenario.MissingPercent);

                            var key = Key(archetype.Name, profile, skill, threat, scenario.Enemies, scenario.MissingPercent);

                            if (!expectedSkills.Add(key))
                                throw new InvalidOperationException($"Level {level}: duplicate skill scenario {key}.");
                        }
                    }
                }

                foreach (var (first, second) in stackingPairs)
                {
                    var key = StackKey(archetype.Name, profile, first, second, threats[0]);

                    if (!expectedStacking.Add(key))
                        throw new InvalidOperationException($"Level {level}: duplicate stacking scenario {key}.");
                }
            }
        }

        return new LevelConfiguration(level, scalingProfile, eligible, threats, expectedSkills, expectedStacking);
    }

    private static void ValidateScenarioConfiguration(Skill skill, int enemies, int missingPercent)
    {
        if (enemies < 1 || enemies > TargetCohortSize)
        {
            throw new InvalidOperationException(
                $"{skill.Name}: scenario target count {enemies} exceeds the available target cohort.");
        }

        if (missingPercent is < 0 or > 100)
            throw new InvalidOperationException($"{skill.Name}: invalid healing deficit.");

        if (skill.TargetType != TargetType.AllEnemies && enemies != 1)
            throw new InvalidOperationException($"{skill.Name}: non-group skill scenario must have one reference target.");

        if (skill is SupportSkill support && SelfHeal(support))
        {
            if (missingPercent <= 0)
                throw new InvalidOperationException($"{skill.Name}: healing scenario requires missing health.");
        }
        else if (missingPercent != 0)
        {
            throw new InvalidOperationException($"{skill.Name}: non-healing scenario contains a healing deficit.");
        }
    }

    #endregion

    #region Level Execution

    private static LevelResults RunLevel(DiagnosticData data, LevelConfiguration configuration,
        int iterations, int rounds, int selectionSeed, int maximumLevel, long previousSkillTrials,
        long previousStackingTrials, DiagnosticProgressReporter reporter, IServiceProvider provider, DiagnosticRandomOptions randomOptions)
    {
        var level = configuration.Level;

        var results = new LevelResults();
        var validation = randomOptions.IsSharedWorld ? new DiagnosticSharedBattleValidation() : null;

        using (DiagnosticProfiler.Measure(ProfileArea.ReportGeneration))
            PrintLevelAvailability(level, data.Archetypes,
                configuration.EligibleTemplates.ToDictionary(pair => pair.Key, pair => pair.Value.Length));

        PrintLevelWorkload(configuration, iterations, rounds);

        reporter.Report(
            $"L{level:D2} starting | {configuration.Threats.Length} eligible threats | " +
            $"Reference damage: {configuration.ScalingProfile.BaseDamage:F2} | " +
            $"Reference HP: {configuration.ScalingProfile.MaxHealth} | " +
            $"{configuration.ExpectedSkills.Count:N0} skill configurations | " +
            $"{configuration.ExpectedStacking.Count:N0} stacking configurations | " +
            $"{checked((long)configuration.ExpectedSkills.Count * iterations):N0} expected skill trials");

        for (var iteration = 0; iteration < iterations; iteration++)
        {
            // One common target stat bank per threat and sample.
            // Reuse it across every archetype, skill and gear profile.
            var scenario = randomOptions.IsSharedWorld ? new DiagnosticScenarioKey(randomOptions.BaseSeed, "skill", null, iteration, level) : null;
            var cohorts = CreateTargetCohorts(configuration, iteration, selectionSeed, scenario);

            for (var archetypeIndex = 0; archetypeIndex < data.Archetypes.Count; archetypeIndex++)
            {
                var template = data.Archetypes[archetypeIndex];

                using var group = DiagnosticProfiler.BeginArchetype(template.Name, "Skill");
                using var sampleTiming = DiagnosticProfiler.Measure(ProfileArea.DiagnosticSample);
                using var shared = scenario == null ? null : new DiagnosticSharedBattleScenario(provider, scenario, template.Id, CombatPolicy.Skills, "Skill", validation!, scalingWeightOverride: 0M);
                if (shared != null)
                    foreach (var (threat, targets) in cohorts)
                        shared.Events.Record(DiagnosticRandomDomain.OpponentGeneration, targets, (int)threat);
                RunArchetypeSample(data, configuration, template, archetypeIndex, iteration,
                    selectionSeed, rounds, cohorts, results, shared);
                if (shared != null)
                {
                    using var validationTiming = DiagnosticProfiler.Measure(ProfileArea.DiagnosticSharedWorldValidation);
                    shared.Complete(cohorts.Count, 0, 0);
                }
                DiagnosticProfiler.Add(ProfileCount.SkillArchetypeSamples);

                var completedSkillTrials = checked(previousSkillTrials + results.CompletedSkillTrials);

                var completedStackingTrials = checked(previousStackingTrials + results.CompletedStackingTrials);

                reporter.Advance(
                    $"L{level:D2}/{maximumLevel:D2} | {template.Name} | Iteration {iteration + 1}/{iterations} | " +
                    $"{completedSkillTrials:N0} skill trials | {completedStackingTrials:N0} stacking trials");
            }
        }

        if (validation != null)
        {
            using var validationTiming = DiagnosticProfiler.Measure(ProfileArea.DiagnosticSharedWorldValidation);
            validation.WriteSummary("SKILL", level);
        }
        return results;
    }

    #endregion

    #region Shared Target Sampling

    private static Dictionary<ThreatLevel, TargetSample[]> CreateTargetCohorts(
        LevelConfiguration configuration, int iteration, int selectionSeed, DiagnosticScenarioKey? scenario)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillTargetCohortGeneration);
        var cohorts = new Dictionary<ThreatLevel, TargetSample[]>();

        foreach (var threat in configuration.Threats)
        {
            var candidates = configuration.EligibleTemplates[threat];

            var random = new System.Random(
                scenario == null ? Seed(selectionSeed, configuration.Level, iteration, (int)threat, TemplateSelectionChannel)
                    : DiagnosticSeedGenerator.GenerateEvent(scenario, DiagnosticRandomDomain.OpponentGeneration, (int)threat));

            var samples = new TargetSample[TargetCohortSize];

            for (var n = 0; n < TargetCohortSize; n++)
            {
                var template = candidates[random.Next(candidates.Length)];

                var targetSeed = scenario == null ? Seed(selectionSeed, configuration.Level, iteration, (int)threat, n + TargetScalingChannel)
                    : DiagnosticSeedGenerator.GenerateEvent(scenario, DiagnosticRandomDomain.SkillTargetGeneration, (int)threat, 1, n);

                var sample = SampleTarget(template, configuration.Level, targetSeed, configuration.ScalingProfile);

                if (sample.Level != configuration.Level || sample.Threat != threat)
                {
                    throw new InvalidOperationException(
                        $"Level {configuration.Level}: target sample does not match its configured level or threat.");
                }

                samples[n] = sample;
            }

            cohorts.Add(threat, samples);
            DiagnosticProfiler.Add(ProfileCount.SkillTargetCohortsGenerated);
        }

        return cohorts;
    }

    #endregion

    #region Player and Runtime Skill Preparation

    private static void RunArchetypeSample(DiagnosticData data, LevelConfiguration configuration,
        Archetype template, int archetypeIndex, int iteration, int selectionSeed, int rounds,
        IReadOnlyDictionary<ThreatLevel, TargetSample[]> cohorts, LevelResults results, DiagnosticSharedBattleScenario? shared)
    {
        var level = configuration.Level;

        Player player;
        using (DiagnosticProfiler.Measure(ProfileArea.DiagnosticPlayerCreation))
            player = shared?.CreatePlayer(template, level, $"Diagnostic {template.Name}") ?? CreatePlayer(template, level, iteration, archetypeIndex, selectionSeed);
        if (shared != null)
        {
            if (player.Level != level || player.MaxHealth <= 0 || player.Archetype.MaxResource < 0 || player.Archetype.RecoveryRate < 0)
                throw new InvalidOperationException($"{template.Name}: invalid shared diagnostic player profile.");
            player.Inventory.Capacity = decimal.MaxValue;
            Reset(player, Array.Empty<Monster>());
        }
        using var preparation = shared?.CreatePreparation();

        Skill[] definitions;
        using (DiagnosticProfiler.Measure(ProfileArea.SkillDefinitionSelection))
            definitions = template.Skills.Where(skill => skill.RequiredLevel <= level)
                .OrderBy(skill => skill.RequiredLevel)
                .ThenBy(skill => skill.Name)
                .ToArray();

        foreach (var profile in data.Profiles)
        {
            try
            {
                PrepareLoadout(player, profile, level, iteration, archetypeIndex, selectionSeed, data, shared, preparation);

                var runtimeSkills = GetRuntimeSkills(player, template, definitions, profile);

                RunSkillScenarios(data, configuration, player, template, profile, definitions,
                    runtimeSkills, cohorts, iteration, selectionSeed, rounds, results, shared);

                RunStackingScenarios(configuration, player, template, profile, cohorts,
                    iteration, selectionSeed, results, shared);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Skill progression profile failed: level={level}, sample={iteration + 1}, " +
                    $"archetype={template.Name}, gear={profile}.", ex);
            }
        }
        if (shared != null) shared.Observe(preparation!);
    }

    private static Player CreatePlayer(Archetype template, int level, int iteration, int archetypeIndex, int selectionSeed)
    {
        var playerSeed = Seed(selectionSeed, level, iteration, archetypeIndex, PlayerCreationChannel);

        var player = new Player(new EnchantmentSuccessRandom(playerSeed))
        {
            Name = $"Diagnostic {template.Name}",
            ArchetypeId = template.Id,
            Archetype = template.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        using (DiagnosticProfiler.Measure(ProfileArea.DiagnosticPlayerGrowth))
        {
            while (player.Level < level)
                player.LevelUp();
        }

        if (player.Level != level)
            throw new InvalidOperationException($"{template.Name}: diagnostic player level does not reconcile.");

        player.Inventory.Capacity = decimal.MaxValue;

        if (player.MaxHealth <= 0)
            throw new InvalidOperationException($"{template.Name}: invalid diagnostic player maximum health.");

        if (player.Archetype.MaxResource < 0 || player.Archetype.RecoveryRate < 0)
            throw new InvalidOperationException($"{template.Name}: invalid diagnostic player resource profile.");

        Reset(player, Array.Empty<Monster>());

        return player;
    }

    private static void PrepareLoadout(Player player, GearProfile profile, int level, int iteration,
        int archetypeIndex, int selectionSeed, DiagnosticData data, DiagnosticSharedBattleScenario? shared, DiagnosticWorldFingerprintHelper? preparation)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.DiagnosticLoadoutPreparation);
        // Reuse the player's sampled base stats across gear profiles.
        // Clear transient combat state without reinitializing or leveling the player.
        Reset(player, Array.Empty<Monster>());

        var gear = BuildLoadout(player, profile, level, iteration, archetypeIndex, selectionSeed, data.Pools, data.Runes, shared?.World, shared?.RuntimeRandom);
        if (shared != null) shared.RecordLoadout(preparation!, player, profile, gear);

        // Reset health/resources after equipment construction in case the
        // effective capacity or combat state changed during loadout setup.
        Reset(player, Array.Empty<Monster>());

        if (player.Archetype.CurrentResource != player.Archetype.MaxResource)
            throw new InvalidOperationException("Diagnostic loadout did not initialize full resources.");

        if (player.CurrentHealth != player.MaxHealth)
            throw new InvalidOperationException("Diagnostic loadout did not initialize full health.");

        if (player.ActiveEffectManager.ActiveEffects.Count != 0)
            throw new InvalidOperationException("Diagnostic loadout retained active combat effects.");
    }

    private static Dictionary<string, Skill> GetRuntimeSkills(Player player, Archetype template,
        IReadOnlyCollection<Skill> definitions, GearProfile profile)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillRuntimeLookup);
        var runtimeSkills = new Dictionary<string, Skill>(StringComparer.OrdinalIgnoreCase);

        foreach (var skill in player.Archetype.Skills)
        {
            if (!runtimeSkills.TryAdd(skill.Name, skill))
                throw new InvalidOperationException($"{template.Name}: duplicate runtime skill {skill.Name}.");
        }

        foreach (var definition in definitions)
        {
            if (!runtimeSkills.TryGetValue(definition.Name, out var runtime))
                throw new InvalidOperationException($"Runtime skill missing: {template.Name}/{definition.Name}.");

            ValidateRuntimeSkill(player, definition, runtime, template.Name, profile);
        }

        // Locked skills may exist in the runtime collection. Only unlocked
        // skills must correspond to the expected diagnostic definitions.
        var expectedUnlocked = definitions.Select(skill => skill.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var actualUnlocked = runtimeSkills.Values.Where(skill => skill.RequiredLevel <= player.Level)
            .Select(skill => skill.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!expectedUnlocked.SetEquals(actualUnlocked))
        {
            var missing = expectedUnlocked.Except(actualUnlocked, StringComparer.OrdinalIgnoreCase);

            var unexpected = actualUnlocked.Except(expectedUnlocked, StringComparer.OrdinalIgnoreCase);

            throw new InvalidOperationException(
                $"{template.Name}: runtime unlocked skill coverage mismatch. " +
                $"Missing=[{string.Join(", ", missing)}]; Unexpected=[{string.Join(", ", unexpected)}].");
        }

        return runtimeSkills;
    }

    #endregion

    #region Individual Skill Trials

    private static void RunSkillScenarios(DiagnosticData data, LevelConfiguration configuration,
        Player player, Archetype template, GearProfile profile, IReadOnlyCollection<Skill> definitions,
        IReadOnlyDictionary<string, Skill> runtimeSkills, IReadOnlyDictionary<ThreatLevel, TargetSample[]> cohorts,
        int iteration, int selectionSeed, int rounds, LevelResults results, DiagnosticSharedBattleScenario? shared)
    {
        foreach (var definition in definitions)
        {
            var skill = runtimeSkills[definition.Name];

            foreach (var threat in ThreatsFor(skill, configuration.Threats))
            {
                foreach (var scenario in Scenarios(skill))
                {
                    var key = Key(template.Name, profile, skill, threat, scenario.Enemies, scenario.MissingPercent);

                    if (!configuration.ExpectedSkills.Contains(key))
                        throw new InvalidOperationException($"Unexpected runtime skill scenario: {key}.");

                    RunSkillScenario(data.Availability, configuration.Level, player, skill, key,
                        cohorts[threat], scenario.Enemies, scenario.MissingPercent,
                        iteration, selectionSeed, rounds, results, shared);
                }
            }
        }
    }

    private static void RunSkillScenario(CombatSkillHelper availability, int level, Player player,
        Skill skill, SkillProgressionKey key, TargetSample[] cohort, int enemies, int missingPercent,
        int iteration, int selectionSeed, int rounds, LevelResults results, DiagnosticSharedBattleScenario? shared)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillScenarioExecution);
        var seed = shared == null ? Seed(selectionSeed, level, iteration, (int)key.Threat, SkillTrialChannel)
            : DiagnosticSeedGenerator.GenerateEvent(shared.World.Scenario, DiagnosticRandomDomain.SkillTargetGeneration, (int)key.Threat, 2, 0);

        try
        {
            List<Monster> burstTargets;
            List<Monster> sustainedTargets;
            SkillProgressionStats stats;
            using (DiagnosticProfiler.Measure(ProfileArea.SkillScenarioPreparation))
            {
                burstTargets = CreateTargets(cohort, enemies, seed);
                var sustainedSeed = shared == null ? unchecked(seed + 1) : DiagnosticSeedGenerator.GenerateEvent(shared.World.Scenario, DiagnosticRandomDomain.SkillTargetGeneration, (int)key.Threat, 2, 1);
                sustainedTargets = CreateTargets(cohort, enemies, sustainedSeed);
                stats = Get(results.Skills, key);
            }

            var previousTrials = stats.Trials;

            var previousRounds = stats.Rounds;

            using (shared?.World.BeginEvent(DiagnosticRandomDomain.Combat, 0, (int)key.Threat, enemies, missingPercent))
                RunTrial(player, skill, burstTargets, sustainedTargets, availability, rounds, missingPercent, stats);

            if (stats.Trials != checked(previousTrials + 1))
                throw new InvalidOperationException("Skill trial did not record exactly one completed observation.");

            if (stats.Rounds - previousRounds != rounds)
                throw new InvalidOperationException("Skill trial did not record the configured timeline duration.");

            results.RecordSkillTrial(rounds);
            DiagnosticProfiler.Add(ProfileCount.SkillTrialsCompleted);
            DiagnosticProfiler.Add(ProfileCount.SkillTimelineRoundsCompleted, rounds);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Skill diagnostic failed: level={level}, sample={iteration + 1}, seed={seed}, {key}.", ex);
        }
    }

    #endregion

    #region Support Stacking Trials

    private static void RunStackingScenarios(LevelConfiguration configuration, Player player,
        Archetype template, GearProfile profile, IReadOnlyDictionary<ThreatLevel, TargetSample[]> cohorts,
        int iteration, int selectionSeed, LevelResults results, DiagnosticSharedBattleScenario? shared)
    {
        var threat = configuration.Threats[0];

        var seed = shared == null ? Seed(selectionSeed, configuration.Level, iteration, (int)threat, StackingTrialChannel)
            : DiagnosticSeedGenerator.GenerateEvent(shared.World.Scenario, DiagnosticRandomDomain.SkillTargetGeneration, (int)threat, 3);

        foreach (var (first, second) in StackingPairs(player.Archetype.Skills, configuration.Level))
        {
            var key = StackKey(template.Name, profile, first, second, threat);

            if (!configuration.ExpectedStacking.Contains(key))
                throw new InvalidOperationException($"Unexpected runtime support stacking scenario: {key}.");

            try
            {
                using var stackingTiming = DiagnosticProfiler.Measure(ProfileArea.SkillStackingExecution);
                var targets = CreateTargets(cohorts[threat], 1, seed);

                var stats = Get(results.Stacking, key);

                var previousTrials = stats.Trials;

                using (shared?.World.BeginEvent(DiagnosticRandomDomain.Combat, 1, (int)threat))
                    RunStacking(player, first, second, targets, stats);

                if (stats.Trials != checked(previousTrials + 1))
                    throw new InvalidOperationException("Stacking trial did not record exactly one completed observation.");

                results.RecordStackingTrial();
                DiagnosticProfiler.Add(ProfileCount.SkillStackingTrialsCompleted);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Support stacking diagnostic failed: level={configuration.Level}, " +
                    $"sample={iteration + 1}, seed={seed}, {key}.", ex);
            }
        }
    }

    #endregion

    #region Scenario Keys and Selection

    private static IEnumerable<ThreatLevel> ThreatsFor(Skill skill, ThreatLevel[] threats)
    {
        // Self-healing does not depend on enemy threat. Use a single reference
        // threat to avoid repeating equivalent healing scenarios.
        return skill is SupportSkill support && SelfHeal(support)
            ? threats.Take(1)
            : threats;
    }

    private static SkillProgressionKey Key(string archetype, GearProfile profile, Skill skill,
        ThreatLevel threat, int enemies, int missing)
    {
        var detail = skill switch
        {
            DamageSkill damage => damage.DamageType.ToString(),

            SupportSkill support => $"{support.StatAffected}/{support.SupportEffect}/D{support.Duration}",

            _ => throw new InvalidOperationException($"Unsupported diagnostic skill: {skill.Name}.")
        };

        var category = GetSkillAssignmentCategory(skill);

        if (category is not ("Damage" or "Ultimate" or "SelfHealing" or "SelfBuff" or "Debuff" or "GroupDebuff"))
        {
            throw new InvalidOperationException(
                $"Unsupported player skill progression category: {skill.Name}/{category}.");
        }

        return new SkillProgressionKey(archetype, profile, skill.Name, category, skill.RequiredLevel,
            skill.Power, skill.Cost, skill.Cooldown, skill.TargetType, detail, threat, enemies, missing);
    }

    private static SkillStackingKey StackKey(string archetype, GearProfile profile, SupportSkill first,
        SupportSkill second, ThreatLevel threat)
    {
        return new SkillStackingKey(archetype, profile, first.Name, second.Name,
            first.StatAffected, first.SupportEffect, threat);
    }

    private static IEnumerable<(SupportSkill First, SupportSkill Second)> StackingPairs(IEnumerable<Skill> skills, int level)
    {
        var support = skills.OfType<SupportSkill>()
            .Where(skill => skill.RequiredLevel <= level && !IsHealing(skill))
            .ToArray();

        // Preserve ordered pairs. A -> B and B -> A may produce different
        // applicability when the first modifier consumes available capacity.
        foreach (var first in support)
        {
            foreach (var second in support)
            {
                if (ReferenceEquals(first, second))
                    continue;

                if (first.StatAffected != second.StatAffected ||
                    first.SupportEffect != second.SupportEffect)
                {
                    continue;
                }

                if ((first.TargetType == TargetType.Self) != (second.TargetType == TargetType.Self))
                    continue;

                yield return (first, second);
            }
        }
    }

    #endregion

    #region Level Validation

    private static void ValidateLevelResults(LevelConfiguration configuration, LevelResults results,
        int iterations, int rounds)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillAccountingValidation);
        var level = configuration.Level;

        ValidateLevel(level, iterations, rounds, configuration.ExpectedSkills,
            configuration.ExpectedStacking, results.Skills, results.Stacking);

        var expectedSkillTrials = checked((long)configuration.ExpectedSkills.Count * iterations);

        var expectedStackingTrials = checked((long)configuration.ExpectedStacking.Count * iterations);

        var expectedTimelineRounds = checked(expectedSkillTrials * rounds);

        var recordedSkillTrials = results.Skills.Values.Sum(stats => (long)stats.Trials);

        var recordedStackingTrials = results.Stacking.Values.Sum(stats => (long)stats.Trials);

        var recordedTimelineRounds = results.Skills.Values.Sum(stats => stats.Rounds);

        ValidateCount(expectedSkillTrials, results.CompletedSkillTrials,
            $"Level {level}: completed skill trial count");

        ValidateCount(expectedStackingTrials, results.CompletedStackingTrials,
            $"Level {level}: completed stacking trial count");

        ValidateCount(expectedTimelineRounds, results.CompletedTimelineRounds,
            $"Level {level}: completed timeline round count");

        ValidateCount(results.CompletedSkillTrials, recordedSkillTrials,
            $"Level {level}: recorded skill trial count");

        ValidateCount(results.CompletedStackingTrials, recordedStackingTrials,
            $"Level {level}: recorded stacking trial count");

        ValidateCount(results.CompletedTimelineRounds, recordedTimelineRounds,
            $"Level {level}: recorded timeline round count");

        ValidateActivationAccounting(level, results);
    }

    private static void ValidateActivationAccounting(int level, LevelResults results)
    {
        var successfulRounds = results.Skills.Values.Sum(stats => stats.SuccessfulRounds);

        var rejectedRounds = results.Skills.Values.Sum(stats => stats.RejectedRounds);

        var suppressedRounds = results.Skills.Values.Sum(stats => stats.SuppressedRounds);

        var readyAffordableRounds = results.Skills.Values.Sum(stats => stats.ReadyAffordable);

        var sustainedActivations = results.Skills.Values.Sum(stats => stats.Sustained.Activations);

        var sustainedRejections = results.Skills.Values.Sum(stats => stats.Sustained.Rejected);

        var sustainedSuppressions = results.Skills.Values.Sum(stats => stats.Sustained.Suppressed);

        var attemptedRounds = checked(successfulRounds + rejectedRounds + suppressedRounds);

        ValidateCount(readyAffordableRounds, attemptedRounds,
            $"Level {level}: ready-affordable activation attempts");

        ValidateCount(successfulRounds, sustainedActivations,
            $"Level {level}: sustained successful activations");

        ValidateCount(rejectedRounds, sustainedRejections,
            $"Level {level}: sustained rejected activations");

        ValidateCount(suppressedRounds, sustainedSuppressions,
            $"Level {level}: sustained suppressed activations");

        // Burst attempts and unaffordable trials form an exhaustive
        // population across every individual skill scenario.
        var burstAttempts = results.Skills.Values.Sum(stats => stats.BurstAttempts);

        var burstUnaffordable = results.Skills.Values.Sum(stats => stats.BurstUnaffordable);

        ValidateCount(results.CompletedSkillTrials, checked(burstAttempts + burstUnaffordable),
            $"Level {level}: full-charge trial coverage");

        // Frozen probes are scheduled only for affordable self-healing trials.
        var expectedFrozenAttempts = results.Skills
            .Where(pair => pair.Key.Kind == "SelfHealing")
            .Sum(pair => pair.Value.AffordableTrials);

        var recordedFrozenAttempts = results.Skills.Values.Sum(stats => stats.FrozenBurstAttempts);

        ValidateCount(expectedFrozenAttempts, recordedFrozenAttempts,
            $"Level {level}: Frozen healing probe coverage");
    }

    private static void ValidateDiagnosticCompletion(DiagnosticProgressReporter reporter,
        long completedSkillTrials, long completedStackingTrials, long completedTimelineRounds,
        long expectedSkillTrials, long expectedStackingTrials, long expectedTimelineRounds)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillAccountingValidation);
        ValidateCount(reporter.Total, reporter.Completed, "Skill progression archetype sample count");

        ValidateCount(expectedSkillTrials, completedSkillTrials, "Skill progression total skill trial count");

        ValidateCount(expectedStackingTrials, completedStackingTrials, "Skill progression total stacking trial count");

        ValidateCount(expectedTimelineRounds, completedTimelineRounds, "Skill progression total timeline round count");
    }

    private static void ValidateCount(long expected, long observed, string measurement)
    {
        if (expected != observed)
        {
            throw new InvalidOperationException(
                $"{measurement} does not reconcile. Expected={expected:N0}, observed={observed:N0}.");
        }
    }

    #endregion

    #region Diagnostic Workload Reporting

    private static void PrintLevelWorkload(LevelConfiguration configuration, int iterations, int rounds)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.ReportGeneration);
        var expectedSkillTrials = checked((long)configuration.ExpectedSkills.Count * iterations);

        var expectedStackingTrials = checked((long)configuration.ExpectedStacking.Count * iterations);

        var expectedTimelineRounds = checked(expectedSkillTrials * rounds);

        Console.WriteLine();
        Console.WriteLine("LEVEL DIAGNOSTIC WORKLOAD");

        Console.WriteLine($"Reference damage: {configuration.ScalingProfile.BaseDamage:F2}");

        Console.WriteLine($"Reference health: {configuration.ScalingProfile.MaxHealth}");

        Console.WriteLine($"Eligible target threats: {string.Join(", ", configuration.Threats)}");

        Console.WriteLine($"Target stat samples per threat and iteration: {TargetCohortSize}");

        Console.WriteLine($"Skill configurations: {configuration.ExpectedSkills.Count:N0}");

        Console.WriteLine($"Stacking configurations: {configuration.ExpectedStacking.Count:N0}");

        Console.WriteLine($"Expected skill trials: {expectedSkillTrials:N0}");

        Console.WriteLine($"Expected stacking trials: {expectedStackingTrials:N0}");

        Console.WriteLine($"Expected sustained timeline rounds: {expectedTimelineRounds:N0}");

        Console.WriteLine("Timeline round totals exclude full-charge, Frozen, stacking and separate rejection controls.");
    }

    private static void PrintLevelCompletion(LevelConfiguration configuration, LevelResults results)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.ReportGeneration);
        var rows = results.Skills.Values;

        var successful = rows.Sum(stats => stats.SuccessfulRounds);

        var rejected = rows.Sum(stats => stats.RejectedRounds);

        var suppressed = rows.Sum(stats => stats.SuppressedRounds);

        var readyAffordable = rows.Sum(stats => stats.ReadyAffordable);

        var cooldownOnly = rows.Sum(stats => stats.CooldownOnly);

        var resourceOnly = rows.Sum(stats => stats.ResourceOnly);

        var bothBlocked = rows.Sum(stats => stats.BothBlocked);

        var burstAttempts = rows.Sum(stats => stats.BurstAttempts);

        var burstUnaffordable = rows.Sum(stats => stats.BurstUnaffordable);

        var frozenAttempts = rows.Sum(stats => stats.FrozenBurstAttempts);

        Console.WriteLine();
        Console.WriteLine($"LEVEL {configuration.Level:D2} COMPLETION SUMMARY");

        Console.WriteLine($"Completed skill trials: {results.CompletedSkillTrials:N0}");

        Console.WriteLine($"Completed stacking trials: {results.CompletedStackingTrials:N0}");

        Console.WriteLine($"Total completed trials: {results.TotalTrials:N0}");

        Console.WriteLine($"Completed sustained timeline rounds: {results.CompletedTimelineRounds:N0}");

        Console.WriteLine();
        Console.WriteLine("FULL-CHARGE AND FROZEN PROBE COVERAGE");

        Console.WriteLine($"Full-charge attempts: {burstAttempts:N0}");

        Console.WriteLine($"Full-charge unaffordable trials: {burstUnaffordable:N0}");

        Console.WriteLine($"Full-charge successful activations: {rows.Sum(stats => stats.Burst.Activations):N0}");

        Console.WriteLine($"Full-charge rejected attempts: {rows.Sum(stats => stats.Burst.Rejected):N0}");

        Console.WriteLine($"Full-charge suppressed attempts: {rows.Sum(stats => stats.Burst.Suppressed):N0}");

        Console.WriteLine($"Frozen healing attempts: {frozenAttempts:N0}");

        Console.WriteLine($"Frozen successful activations: {rows.Sum(stats => stats.FrozenBurst.Activations):N0}");

        Console.WriteLine($"Frozen rejected attempts: {rows.Sum(stats => stats.FrozenBurst.Rejected):N0}");

        Console.WriteLine();
        Console.WriteLine("POOLED SUSTAINED ROUND CLASSIFICATIONS");

        Console.WriteLine($"Cooldown-only rounds: {PctWithCount(cooldownOnly, results.CompletedTimelineRounds)}");

        Console.WriteLine($"Resource-only rounds: {PctWithCount(resourceOnly, results.CompletedTimelineRounds)}");

        Console.WriteLine($"Both-blocked rounds: {PctWithCount(bothBlocked, results.CompletedTimelineRounds)}");

        Console.WriteLine($"Ready-affordable rounds: {PctWithCount(readyAffordable, results.CompletedTimelineRounds)}");

        Console.WriteLine($"Successful activation rounds: {PctWithCount(successful, results.CompletedTimelineRounds)}");

        Console.WriteLine($"Rejected rounds: {PctWithCount(rejected, results.CompletedTimelineRounds)}");

        Console.WriteLine($"Suppressed rounds: {PctWithCount(suppressed, results.CompletedTimelineRounds)}");

        Console.WriteLine();
        Console.WriteLine("CONDITIONAL ACTIVATION OUTCOMES");

        Console.WriteLine($"Successful among ready-affordable rounds: {PctWithCount(successful, readyAffordable)}");

        Console.WriteLine($"Rejected among ready-affordable rounds: {PctWithCount(rejected, readyAffordable)}");

        Console.WriteLine($"Suppressed among ready-affordable rounds: {PctWithCount(suppressed, readyAffordable)}");

        Console.WriteLine();
        Console.WriteLine("SEPARATE REJECTION CONTROLS");

        Console.WriteLine($"Cooldown rejection probes: {rows.Sum(stats => stats.CooldownProbes):N0}");

        Console.WriteLine($"Resource rejection probes: {rows.Sum(stats => stats.ResourceProbes):N0}");

        Console.WriteLine($"Duplicate modifier probes: {rows.Sum(stats => stats.DuplicateProbes):N0}");

        Console.WriteLine($"Full-health rejection probes: {rows.Sum(stats => stats.FullHealthProbes):N0}");

        Console.WriteLine();
        Console.WriteLine("Pooled activation outcomes describe diagnostic sampling, not actual production skill selection.");

        Console.WriteLine("Scenario, trial, activation, round and probe accounting: PASSED.");
    }

    private static void PrintDiagnosticSummary(long samples, long skillTrials, long stackingTrials,
        long timelineRounds, long expectedSkillTrials, long expectedStackingTrials, long expectedTimelineRounds)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.ReportGeneration);
        Console.WriteLine();
        Console.WriteLine("================ SKILL PROGRESSION COMPLETION SUMMARY ================");

        Console.WriteLine($"Completed archetype samples: {samples:N0}");

        Console.WriteLine($"Skill trials: {skillTrials:N0}/{expectedSkillTrials:N0}");

        Console.WriteLine($"Stacking trials: {stackingTrials:N0}/{expectedStackingTrials:N0}");

        Console.WriteLine($"Total trials: {checked(skillTrials + stackingTrials):N0}");

        Console.WriteLine($"Sustained timeline rounds: {timelineRounds:N0}/{expectedTimelineRounds:N0}");

        Console.WriteLine();
        Console.WriteLine("All configured levels and scenarios completed.");

        Console.WriteLine("Definition, runtime skill, activation, resource, damage, healing, modifier and stacking validation: PASSED.");
    }

    #endregion

    #region Deterministic Seed Selection

    private static int Seed(int seed, int level, int iteration, int channel, int subchannel)
        => unchecked(seed * 397 ^ level * 1009 ^ iteration * 7919 ^ channel * 104729 ^ subchannel * 48611);

    #endregion
}