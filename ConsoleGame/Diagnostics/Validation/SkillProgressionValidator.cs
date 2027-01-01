using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillProgressionHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class SkillProgressionValidator
{
    private const decimal ValidationTolerance = 0.000001M;

    #region Definition Validation

    public static void ValidateDefinitions(IReadOnlyList<Archetype> archetypes)
    {
        ArgumentNullException.ThrowIfNull(archetypes);

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        if (archetypes.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != archetypes.Count)
            throw new InvalidOperationException("Core archetype names must be unique for this report.");

        foreach (var archetype in archetypes)
            ValidateArchetypeDefinition(archetype);
    }

    private static void ValidateArchetypeDefinition(Archetype archetype)
    {
        ArgumentNullException.ThrowIfNull(archetype);

        if (string.IsNullOrWhiteSpace(archetype.Name))
            throw new InvalidOperationException("Invalid core archetype name.");

        if (archetype.Skills == null)
            throw new InvalidOperationException($"Missing skill collection for {archetype.Name}.");

        if (archetype.Skills.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != archetype.Skills.Count)
            throw new InvalidOperationException($"Duplicate skill names for {archetype.Name}.");

        foreach (var skill in archetype.Skills)
            ValidateSkillDefinition(archetype, skill);
    }

    private static void ValidateSkillDefinition(Archetype archetype, Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        if (string.IsNullOrWhiteSpace(skill.Name) ||
            skill.RequiredLevel < 1 ||
            skill.Cost < 0 ||
            skill.Power < 0 ||
            skill.Cooldown < 0 ||
            skill.MinimumThreatLevel.HasValue ||
            !Enum.IsDefined(skill.TargetType) ||
            !Enum.IsDefined(skill.SkillCategory))
        {
            throw new InvalidOperationException(
                $"Invalid player skill definition: {archetype.Name}/{skill.Name}.");
        }

        // Scenario generation validates whether the diagnostic supports
        // the supplied skill configuration.
        var scenarios = Scenarios(skill).ToArray();

        if (scenarios.Length == 0)
            throw new InvalidOperationException($"No diagnostic scenarios for {archetype.Name}/{skill.Name}.");

        if (skill is DamageSkill damage)
            ValidateDamageDefinition(damage);

        if (skill is SupportSkill support)
            ValidateSupportDefinition(support);
    }

    private static void ValidateDamageDefinition(DamageSkill skill)
    {
        if (!Enum.IsDefined(skill.DamageType) ||
            skill.TargetType is not (TargetType.SingleEnemy or TargetType.AllEnemies))
        {
            throw new InvalidOperationException($"Invalid damage skill configuration: {skill.Name}.");
        }
    }

    private static void ValidateSupportDefinition(SupportSkill skill)
    {
        if (!Enum.IsDefined(skill.StatAffected) ||
            !Enum.IsDefined(skill.SupportEffect))
        {
            throw new InvalidOperationException($"Invalid support skill configuration: {skill.Name}.");
        }

        var validDirection = skill.TargetType == TargetType.Self
            ? skill.SupportEffect == SupportEffectType.Boost
            : skill.SupportEffect == SupportEffectType.Reduce;

        if (!validDirection)
            throw new InvalidOperationException($"Invalid support effect direction: {skill.Name}.");

        if (skill.StatAffected == StatType.Health)
        {
            if (skill.Duration != 0 || skill.TargetType != TargetType.Self)
                throw new InvalidOperationException($"Invalid self-healing configuration: {skill.Name}.");

            return;
        }

        if (skill.Duration <= 0 || skill.Duration >= skill.Cooldown)
            throw new InvalidOperationException($"Invalid support modifier duration: {skill.Name}.");
    }

    #endregion

    #region Level Validation

    public static void ValidateLevel(int level, int iterations, int rounds,
        HashSet<SkillProgressionKey> expected, HashSet<SkillStackingKey> expectedStacking,
        Dictionary<SkillProgressionKey, SkillProgressionStats> rows,
        Dictionary<SkillStackingKey, SkillStackingStats> stacking)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rounds);

        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(expectedStacking);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(stacking);

        if (!expected.SetEquals(rows.Keys) || !expectedStacking.SetEquals(stacking.Keys))
            throw new InvalidOperationException($"Level {level}: skill scenario coverage mismatch.");

        foreach (var (key, stats) in rows)
        {
            try
            {
                ValidateScenario(level, iterations, rounds, key, stats);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"Level {level}: {key}. {ex.Message}", ex);
            }
            catch (OverflowException ex)
            {
                throw new InvalidOperationException($"Level {level}: {key}. Numeric accounting overflow.", ex);
            }
        }

        foreach (var (key, stats) in stacking)
        {
            try
            {
                ValidateStackingScenario(iterations, key, stats);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"Level {level}: stacking {key}. {ex.Message}", ex);
            }
            catch (OverflowException ex)
            {
                throw new InvalidOperationException($"Level {level}: stacking {key}. Numeric accounting overflow.", ex);
            }
        }
    }

    private static void ValidateScenario(int level, int iterations, int rounds,
        SkillProgressionKey key, SkillProgressionStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);

        ValidateScenarioKey(level, key);

        stats.Validate(iterations, rounds);

        ValidateSkillCategory(key, stats);

        ValidateResourceCosts(key, stats);

        ValidateTargetObservations(key, stats);

        ValidateOpeningReadiness(key, stats, iterations, rounds);

        ValidateActivationTiming(key, stats, rounds);

        ValidateRejectionProbes(key, stats, iterations);

        ValidateFrozenProbes(key, stats, iterations);

        ValidateSupportUptime(key, stats, iterations, rounds);
    }

    private static void ValidateScenarioKey(int level, SkillProgressionKey key)
    {
        if (key.Cost < 0 ||
            key.Power < 0 ||
            key.Cooldown < 0 ||
            key.Enemies < 0 ||
            key.Unlock < 1 ||
            key.Unlock > level ||
            key.MissingPercent < 0 ||
            key.MissingPercent > 100)
        {
            throw new InvalidOperationException("Invalid skill scenario quantities.");
        }

        if (!Enum.IsDefined(key.Target) ||
            !Enum.IsDefined(key.Threat) ||
            !Enum.IsDefined(key.Gear))
        {
            throw new InvalidOperationException("Invalid skill scenario configuration.");
        }

        if (string.IsNullOrWhiteSpace(key.Archetype) ||
            string.IsNullOrWhiteSpace(key.Skill) ||
            string.IsNullOrWhiteSpace(key.Kind))
        {
            throw new InvalidOperationException("Invalid skill scenario identity.");
        }

        if (IsDamageScenario(key))
        {
            if (key.Target is not (TargetType.SingleEnemy or TargetType.AllEnemies))
                throw new InvalidOperationException("Damage scenario has an invalid target type.");

            if (key.Enemies <= 0)
                throw new InvalidOperationException("Damage scenario has no enemy targets.");

            if (key.Target == TargetType.SingleEnemy && key.Enemies != 1)
                throw new InvalidOperationException("Single-target damage scenario has an invalid enemy count.");
        }

        if (IsHealingScenario(key) && key.Target != TargetType.Self)
            throw new InvalidOperationException("Self-healing scenario does not target the player.");

        if (IsModifierScenario(key) && key.Target != TargetType.Self && key.Enemies <= 0)
            throw new InvalidOperationException("Enemy modifier scenario has no targets.");
    }

    #endregion

    #region Skill Category Validation

    private static bool IsDamageScenario(SkillProgressionKey key)
        => key.Kind is "Damage" or "Ultimate";

    private static bool IsHealingScenario(SkillProgressionKey key)
        => key.Kind == "SelfHealing";

    private static bool IsModifierScenario(SkillProgressionKey key)
        => !IsDamageScenario(key) && !IsHealingScenario(key);

    private static void ValidateSkillCategory(SkillProgressionKey key, SkillProgressionStats stats)
    {
        ValidateActivationCategory(key, stats.Burst, "FullCharge");

        ValidateActivationCategory(key, stats.Sustained, "Sustained");

        if (IsHealingScenario(key))
        {
            ValidateActivationCategory(key, stats.FrozenBurst, "FrozenFullCharge");
        }
        else if (stats.FrozenBurst.Attempts != 0)
        {
            throw new InvalidOperationException("Frozen healing observations recorded for a non-healing skill.");
        }
    }

    private static void ValidateActivationCategory(SkillProgressionKey key, SkillActivationStats stats, string phase)
    {
        var expectedDamage = IsDamageScenario(key) ? stats.Activations : 0L;
        var expectedHealing = IsHealingScenario(key) ? stats.Activations : 0L;
        var expectedModifier = IsModifierScenario(key) ? stats.Activations : 0L;

        if (stats.DamageActivations != expectedDamage ||
            stats.HealingActivations != expectedHealing ||
            stats.ModifierActivations != expectedModifier)
        {
            throw new InvalidOperationException(
                $"{phase}: skill activation category does not reconcile.");
        }
    }

    #endregion

    #region Resource Cost Validation

    private static void ValidateResourceCosts(SkillProgressionKey key, SkillProgressionStats stats)
    {
        var cost = (decimal)key.Cost;

        ValidateActivationCosts(stats.Burst, cost, "FullCharge");

        ValidateActivationCosts(stats.Sustained, cost, "Sustained");

        ValidateActivationCosts(stats.FrozenBurst, cost, "FrozenFullCharge");

        var expectedTimelineCost = cost * stats.SuccessfulRounds;

        ValidateEqual(expectedTimelineCost, stats.ResourceSpent.Sum,
            "Sustained timeline resource expenditure does not reconcile.");

        if (stats.Pool.Count > 0 && cost > stats.Pool.Maximum && stats.NeverAffordable != stats.Trials)
            throw new InvalidOperationException("Skill was classified as affordable despite insufficient maximum resource.");

        if (stats.Pool.Count > 0 && cost <= stats.Pool.Minimum && stats.NeverAffordable != 0)
            throw new InvalidOperationException("Skill was classified as permanently unaffordable despite sufficient capacity.");

        if (cost == 0M && stats.NeverAffordable != 0)
            throw new InvalidOperationException("Zero-cost skill classified as permanently unaffordable.");
    }

    private static void ValidateActivationCosts(SkillActivationStats stats, decimal cost, string phase)
    {
        var expectedCost = cost * stats.Activations;

        ValidateEqual(expectedCost, stats.ResourceSpent.Sum,
            $"{phase}: resource costs do not match the skill definition.");

        if (stats.Activations > 0 &&
            (Math.Abs(stats.ResourceSpent.Minimum - cost) > ValidationTolerance ||
             Math.Abs(stats.ResourceSpent.Maximum - cost) > ValidationTolerance))
        {
            throw new InvalidOperationException(
                $"{phase}: individual activation resource costs do not match the skill definition.");
        }

        var expectedDamageEfficiencySamples = cost > 0M ? stats.DamageActivations : 0L;

        var expectedHealingEfficiencySamples = cost > 0M ? stats.HealingActivations : 0L;

        if (stats.DamagePerResource.Count != expectedDamageEfficiencySamples ||
            stats.HealingPerResource.Count != expectedHealingEfficiencySamples)
        {
            throw new InvalidOperationException($"{phase}: resource efficiency observations do not reconcile.");
        }
    }

    #endregion

    #region Target Observation Validation

    private static void ValidateTargetObservations(SkillProgressionKey key, SkillProgressionStats stats)
    {
        ValidateActivationTargets(key, stats.Burst, "FullCharge");

        ValidateActivationTargets(key, stats.Sustained, "Sustained");

        ValidateActivationTargets(key, stats.FrozenBurst, "FrozenFullCharge");
    }

    private static void ValidateActivationTargets(SkillProgressionKey key, SkillActivationStats stats, string phase)
    {
        if (IsDamageScenario(key))
        {
            var expectedTargets = checked((long)key.Enemies * stats.DamageActivations);

            if (stats.Targets != expectedTargets)
            {
                throw new InvalidOperationException(
                    $"{phase}: damage skill target observations do not reconcile. Expected={expectedTargets}, observed={stats.Targets}.");
            }

            return;
        }

        if (!IsModifierScenario(key))
            return;

        var recipients = key.Target == TargetType.Self ? 1 : key.Enemies;

        var maximumAppliedTargets = checked((long)recipients * stats.ModifierActivations);

        // A group modifier may apply to only a subset of potential recipients.
        if (stats.AppliedTargets > maximumAppliedTargets)
        {
            throw new InvalidOperationException(
                $"{phase}: applied modifier targets exceed available recipients.");
        }
    }

    #endregion

    #region Opening Readiness and Timing

    private static void ValidateOpeningReadiness(SkillProgressionKey key, SkillProgressionStats stats,
        int iterations, int rounds)
    {
        var expectedReadyRound = key.Kind == "Ultimate"
            ? (long)key.Cooldown + 1
            : 1L;

        var expectedOpeningReady = expectedReadyRound == 1L ? iterations : 0;

        if (stats.OpeningReady != expectedOpeningReady)
        {
            throw new InvalidOperationException(
                $"Opening skill readiness does not reconcile. Expected={expectedOpeningReady}, observed={stats.OpeningReady}.");
        }

        // Current sustained timelines begin with full resources.
        var expectedOpeningUsable = expectedReadyRound == 1L
            ? iterations - stats.NeverAffordable
            : 0;

        if (stats.OpeningUsable != expectedOpeningUsable)
            throw new InvalidOperationException("Opening ready-affordable observations do not reconcile.");

        if (expectedReadyRound > rounds)
        {
            if (stats.NoReady != iterations ||
                stats.FirstReadyRound.Count != 0 ||
                stats.NoActivation != iterations ||
                stats.SuccessfulRounds != 0)
            {
                throw new InvalidOperationException("Unexpected skill readiness within the observation window.");
            }

            return;
        }

        if (stats.NoReady != 0 ||
            stats.FirstReadyRound.Count != iterations ||
            stats.FirstReadyRound.Minimum != expectedReadyRound ||
            stats.FirstReadyRound.Maximum != expectedReadyRound)
        {
            throw new InvalidOperationException(
                "Opening skill charge time does not match the production initialization contract.");
        }

        if (stats.FirstActivationRound.Count > 0 &&
            stats.FirstActivationRound.Minimum < expectedReadyRound)
        {
            throw new InvalidOperationException("Skill activated before its initial charge completed.");
        }
    }

    private static void ValidateActivationTiming(SkillProgressionKey key, SkillProgressionStats stats, int rounds)
    {
        var minimumInterval = Math.Max(1L, key.Cooldown);

        if (stats.ActivationInterval.Count > 0 &&
            stats.ActivationInterval.Minimum < minimumInterval)
        {
            throw new InvalidOperationException("Skill reactivated before its cooldown expired.");
        }

        var firstReadyRound = key.Kind == "Ultimate"
            ? (long)key.Cooldown + 1
            : 1L;

        var maximumActivations = firstReadyRound > rounds
            ? 0L
            : 1L + (rounds - firstReadyRound) / minimumInterval;

        if (stats.ActivationsPerTrial.Count > 0 &&
            stats.ActivationsPerTrial.Maximum > maximumActivations)
        {
            throw new InvalidOperationException(
                $"Activation count exceeds the cooldown upper bound of {maximumActivations}.");
        }

        var maximumTotalActivations = checked(maximumActivations * stats.AffordableTrials);

        if (stats.SuccessfulRounds > maximumTotalActivations)
            throw new InvalidOperationException("Total activations exceed the affordable cooldown-limited population.");
    }

    #endregion

    #region Rejection Probe Validation

    private static void ValidateRejectionProbes(SkillProgressionKey key, SkillProgressionStats stats, int iterations)
    {
        if (stats.CooldownProbes < 0 || stats.CooldownProbes > iterations ||
            stats.ResourceProbes < 0 || stats.ResourceProbes > iterations ||
            stats.DuplicateProbes < 0 || stats.DuplicateProbes > iterations ||
            stats.FullHealthProbes < 0 || stats.FullHealthProbes > iterations)
        {
            throw new InvalidOperationException("Invalid skill rejection probe counts.");
        }

        if (!IsHealingScenario(key) && stats.FullHealthProbes != 0)
            throw new InvalidOperationException("Full-health rejection probes recorded for a non-healing skill.");

        if (!IsModifierScenario(key) && stats.DuplicateProbes != 0)
            throw new InvalidOperationException("Duplicate modifier probes recorded for a non-modifier skill.");

        if (key.Cost == 0 && stats.ResourceProbes != 0)
            throw new InvalidOperationException("Resource rejection probes recorded for a zero-cost skill.");

        if (key.Cooldown == 0 && stats.CooldownProbes != 0)
            throw new InvalidOperationException("Cooldown rejection probes recorded for a zero-cooldown skill.");
    }

    #endregion

    #region Frozen Healing Validation

    private static void ValidateFrozenProbes(SkillProgressionKey key, SkillProgressionStats stats, int iterations)
    {
        var expectedFrozenAttempts = IsHealingScenario(key)
            ? iterations - stats.BurstUnaffordable
            : 0L;

        if (stats.FrozenBurstAttempts != expectedFrozenAttempts)
        {
            throw new InvalidOperationException(
                $"Frozen healing probe coverage mismatch. Expected={expectedFrozenAttempts}, observed={stats.FrozenBurstAttempts}.");
        }

        if (!IsHealingScenario(key))
            return;

        if (stats.FrozenBurst.HealingActivations != stats.FrozenBurst.Activations)
            throw new InvalidOperationException("Frozen healing activations do not reconcile.");

        // Frozen may reject a healing attempt that would otherwise succeed.
        // Do not require equal successful activation counts.

        // Do not compare successful-only normal/Frozen healing means as
        // a mechanical invariant. Their successful sample populations
        // may differ when Frozen causes complete prevention.
    }

    #endregion

    #region Support Uptime Validation

    private static void ValidateSupportUptime(SkillProgressionKey key, SkillProgressionStats stats,
        int iterations, int rounds)
    {
        if (!IsModifierScenario(key))
        {
            if (stats.PossibleTargetRounds != 0 ||
                stats.ActiveTargetRounds != 0 ||
                stats.UptimePct.Count != 0)
            {
                throw new InvalidOperationException("Support uptime recorded for a non-modifier skill.");
            }

            return;
        }

        var recipients = key.Target == TargetType.Self ? 1 : key.Enemies;

        var targetRoundsPerTrial = checked((long)rounds * recipients);

        var expectedTargetRounds = checked((long)iterations * targetRoundsPerTrial);

        if (stats.PossibleTargetRounds != expectedTargetRounds ||
            stats.UptimePct.Count != iterations ||
            stats.UptimePct.Minimum < 0M ||
            stats.UptimePct.Maximum > 100M)
        {
            throw new InvalidOperationException("Support uptime observations do not reconcile.");
        }

        // Within one scenario, every trial has the same possible target-round count.
        // Therefore the mean trial uptime must match the pooled uptime.
        var expectedUptimeSum = 100M * stats.ActiveTargetRounds / targetRoundsPerTrial;

        var tolerance = ValidationTolerance * Math.Max(1, iterations);

        if (Math.Abs(stats.UptimePct.Sum - expectedUptimeSum) > tolerance)
            throw new InvalidOperationException("Per-trial and pooled support uptime do not reconcile.");

        // Each applied recipient contributes at most its registered duration
        // to round-start effect presence during the measured timeline.
        if (stats.ActiveTargetRounds > stats.Sustained.ModifierDuration.Sum)
            throw new InvalidOperationException("Observed support uptime exceeds registered modifier duration.");
    }

    #endregion

    #region Stacking Validation

    private static void ValidateStackingScenario(int iterations, SkillStackingKey key, SkillStackingStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);

        if (!Enum.IsDefined(key.Stat) ||
            !Enum.IsDefined(key.Effect) ||
            !Enum.IsDefined(key.Gear) ||
            !Enum.IsDefined(key.Threat))
        {
            throw new InvalidOperationException("Invalid support stacking scenario configuration.");
        }

        if (key.Stat == StatType.Health)
            throw new InvalidOperationException("Healing skills cannot participate in stat modifier stacking.");

        if (string.IsNullOrWhiteSpace(key.Archetype) ||
            string.IsNullOrWhiteSpace(key.First) ||
            string.IsNullOrWhiteSpace(key.Second))
        {
            throw new InvalidOperationException("Invalid support stacking scenario identity.");
        }

        stats.Validate(iterations);
    }

    #endregion

    #region Runtime Skill Validation

    public static void ValidateRuntimeSkill(Player player, Skill definition, Skill runtime,
        string archetypeName, GearProfile profile)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(runtime);

        var differences = new List<string>();

        // EF definitions may be lazy-loading proxies of the actual runtime type.
        if (!runtime.GetType().IsAssignableFrom(definition.GetType()))
            differences.Add($"Runtime type: definition={definition.GetType().Name}, actual={runtime.GetType().Name}");

        Compare(nameof(Skill.Name), definition.Name, runtime.Name);
        Compare(nameof(Skill.Description), definition.Description, runtime.Description);
        Compare(nameof(Skill.IsCore), definition.IsCore, runtime.IsCore);
        Compare(nameof(Skill.RequiredLevel), definition.RequiredLevel, runtime.RequiredLevel);
        Compare(nameof(Skill.MinimumThreatLevel), definition.MinimumThreatLevel, runtime.MinimumThreatLevel);

        Compare(nameof(Skill.Cost), definition.Cost, runtime.Cost);
        Compare(nameof(Skill.Power), definition.Power, runtime.Power);
        Compare(nameof(Skill.Cooldown), definition.Cooldown, runtime.Cooldown);

        Compare(nameof(Skill.TargetType), definition.TargetType, runtime.TargetType);
        Compare(nameof(Skill.SkillType), definition.SkillType, runtime.SkillType);
        Compare(nameof(Skill.SkillCategory), definition.SkillCategory, runtime.SkillCategory);

        if (definition is DamageSkill expectedDamage && runtime is DamageSkill actualDamage)
        {
            Compare(nameof(DamageSkill.DamageType), expectedDamage.DamageType, actualDamage.DamageType);
        }

        if (definition is SupportSkill expectedSupport && runtime is SupportSkill actualSupport)
        {
            Compare(nameof(SupportSkill.Duration), expectedSupport.Duration, actualSupport.Duration);
            Compare(nameof(SupportSkill.StatAffected), expectedSupport.StatAffected, actualSupport.StatAffected);
            Compare(nameof(SupportSkill.SupportEffect), expectedSupport.SupportEffect, actualSupport.SupportEffect);
        }

        if (runtime.RequiredLevel > player.Level)
            differences.Add($"Required level {runtime.RequiredLevel} exceeds player level {player.Level}.");

        if (runtime.MinimumThreatLevel.HasValue)
            differences.Add($"Player skill has monster threat restriction: {runtime.MinimumThreatLevel}.");

        if (ReferenceEquals(definition, runtime))
            differences.Add("Runtime skill shares the persisted definition instance.");

        if (differences.Count == 0)
            return;

        throw new InvalidOperationException(
            $"Runtime skill does not match definition: {archetypeName}/{definition.Name}. " +
            $"Level={player.Level}, Profile={profile}.{Environment.NewLine}" +
            string.Join(Environment.NewLine, differences));

        void Compare<T>(string property, T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                differences.Add($"{property}: expected={expected}, actual={actual}");
        }
    }

    #endregion

    #region Helpers

    private static void ValidateEqual(decimal expected, decimal observed, string message)
    {
        if (Math.Abs(expected - observed) > ValidationTolerance)
        {
            throw new InvalidOperationException(
                $"{message} Expected={expected}, observed={observed}.");
        }
    }

    #endregion
}