using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticDamagePreviewHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticSkillProgressionHelper
{
    public const decimal FROZEN_BENCHMARK_POWER = 4M;

    private const int FrozenBenchmarkDuration = 3;
    private const int TargetSeedStride = 104729;
    private const decimal ValidationTolerance = 0.000001M;

    #region Target Sampling

    // A stat-only target, deliberately without AI, treasure or elemental identities.
    public readonly record struct TargetSample(
        string Name,
        int Level,
        ThreatLevel Threat,
        DamageType Type,
        int HP,
        decimal Attack,
        decimal Defense,
        decimal Resistance,
        decimal Speed,
        decimal Dodge)
    {
        public Monster Create(int seed) => new(new EnchantmentSuccessRandom(seed))
        {
            Name = Name,
            Level = Level,
            ThreatLevel = Threat,
            DamageType = Type,
            MaxHealth = HP,
            CurrentHealth = HP,
            AttackPower = Attack,
            DefensePower = Defense,
            Resistance = Resistance,
            AggressionLevel = Speed,
            DodgeChance = Dodge
        };

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Name) || Level <= 0 || HP <= 0)
                throw new InvalidOperationException("Invalid diagnostic target identity or health.");

            if (!Enum.IsDefined(Threat) || !Enum.IsDefined(Type))
                throw new InvalidOperationException("Invalid diagnostic target configuration.");

            if (Attack < 0M || Defense < 0M || Resistance < 0M || Speed < 0M)
                throw new InvalidOperationException("Negative diagnostic target combat statistics.");

            if (Dodge is < 0M or > 0.33M)
                throw new InvalidOperationException("Invalid diagnostic target dodge chance.");
        }
    }

    public static TargetSample SampleTarget(Monster template, int level, int seed, MonsterScalingProfile profile)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        profile.Validate();

        var target = new Monster(new EnchantmentSuccessRandom(seed))
        {
            Name = template.Name,
            Level = template.Level,
            ThreatLevel = template.ThreatLevel,
            DamageType = template.DamageType
        };

        target.SetLevel(level, profile);

        var sample = new TargetSample(target.Name, level, target.ThreatLevel, target.DamageType, target.MaxHealth,
            target.AttackPower, target.DefensePower, target.Resistance, target.AggressionLevel, target.DodgeChance);

        sample.Validate();

        return sample;
    }

    public static List<Monster> CreateTargets(IReadOnlyList<TargetSample> samples, int count, int seed)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillTargetCreation);

        ArgumentNullException.ThrowIfNull(samples);

        if (count < 1 || count > samples.Count)
            throw new ArgumentOutOfRangeException(nameof(count));

        var targets = new List<Monster>(count);

        for (var i = 0; i < count; i++)
        {
            var sample = samples[i];

            sample.Validate();

            targets.Add(sample.Create(unchecked(seed + TargetSeedStride * i)));
        }

        DiagnosticProfiler.Add(ProfileCount.SkillTargetsMaterialized, targets.Count);

        return targets;
    }

    #endregion

    #region Scenario Configuration

    public static IEnumerable<(int Enemies, int MissingPercent)> Scenarios(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        if (skill.TargetType is not (TargetType.Self or TargetType.SingleEnemy or TargetType.AllEnemies))
            throw new InvalidOperationException($"Unsupported player skill target: {skill.Name}/{skill.TargetType}.");

        if (skill is BossSkill || skill is not (DamageSkill or SupportSkill))
            throw new InvalidOperationException($"Unsupported player skill type: {skill.Name}.");

        if (skill is DamageSkill && skill.TargetType == TargetType.Self)
            throw new InvalidOperationException($"Unsupported self-targeted damage skill: {skill.Name}.");

        if (skill is SupportSkill support && IsHealing(support))
        {
            if (!SelfHeal(support))
                throw new InvalidOperationException($"Invalid player healing target: {skill.Name}.");

            foreach (var missing in new[] { 25, 50, 75 })
                yield return (1, missing);
        }
        else if (skill.TargetType == TargetType.AllEnemies)
        {
            foreach (var count in new[] { 1, 2, 4, 6 })
                yield return (count, 0);
        }
        else
        {
            yield return (1, 0);
        }
    }

    private static List<ITargetable> Recipients(Player player, Skill skill, List<Monster> targets) =>
        skill.TargetType switch
        {
            TargetType.Self => [player],
            TargetType.SingleEnemy => [targets[0]],
            TargetType.AllEnemies => targets.Cast<ITargetable>().ToList(),
            _ => throw new InvalidOperationException($"Unsupported player target: {skill.TargetType}.")
        };

    private static SkillResolutionResult Activate(Player player, Skill skill, List<Monster> targets) =>
        skill.TargetType switch
        {
            TargetType.Self => skill.Activate(player),
            TargetType.SingleEnemy => skill.Activate(player, singleEnemy: targets[0]),
            TargetType.AllEnemies => skill.Activate(player, multipleEnemies: targets.Cast<ITargetable>().ToList()),
            _ => throw new InvalidOperationException($"Unsupported player target: {skill.TargetType}.")
        };

    #endregion

    #region Combat State Initialization

    public static void Reset(Player player, IEnumerable<Monster> targets)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillStateReset);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(targets);

        player.ActiveEffectManager.ClearAll();
        player.CurrentHealth = player.MaxHealth;

        player.RecoverAllResourcePower();

        foreach (var skill in player.Archetype.Skills)
            skill.InitializeSkill(player.Level);

        player.ClearActionItems();

        foreach (var target in targets)
        {
            target.CurrentHealth = target.MaxHealth;
            target.ActiveEffectManager.ClearAll();
            target.ClearActionItems();
        }

        DiagnosticProfiler.Add(ProfileCount.SkillPlayerResets);
    }

    private static void SetDeficit(Player player, int percentage)
    {
        ArgumentNullException.ThrowIfNull(player);

        if (percentage is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(percentage));

        if (player.MaxHealth <= 0)
            throw new InvalidOperationException("Invalid diagnostic player maximum health.");

        if (percentage == 0)
            return;

        // Health is integral, so the requested fractional deficit must
        // be converted into an actual integer HP deficit.
        var requestedDeficit = Math.Ceiling(player.MaxHealth * (percentage / 100M));

        var missing = Math.Min(player.MaxHealth - 1, checked((int)requestedDeficit));

        player.CurrentHealth = player.MaxHealth - Math.Max(0, missing);
    }

    private static void ValidateProbeArguments(Player player, Skill skill, List<Monster> targets)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(targets);

        if (targets.Count == 0)
            throw new ArgumentException("Skill probes require at least one reference target.", nameof(targets));

        if (!ContainsRuntimeSkill(player, skill))
            throw new InvalidOperationException($"{skill.Name}: probe is not using the player's runtime skill instance.");

        if (!Eligible(player, skill))
            throw new InvalidOperationException($"{skill.Name}: runtime skill is not eligible.");

        if (skill.Cost < 0 || skill.Cooldown < 0 || skill.Power < 0)
            throw new InvalidOperationException($"{skill.Name}: invalid skill definition.");
    }

    #endregion

    #region Expected Damage Measurements

    private static decimal ExpectedBasic(Player player, Monster target)
    {
        var preview = PreviewBasicAttack(player, target);

        var effectiveDamage = EstimateEffectiveDamage(preview, target.CurrentHealth);

        return effectiveDamage * (1M - MonsterDodge(target));
    }

    private static decimal ExpectedIncoming(Player player, List<Monster> targets)
    {
        var dodgeChance = player.GetEffectiveDodgeChance();

        decimal total = 0M;

        foreach (var target in targets)
            total += EstimateExpectedDamage(PreviewBasicAttack(target, player), dodgeChance);

        return total;
    }

    #endregion

    #region Rejection Probes

    private readonly record struct RejectionEffectSnapshot(
        long EffectId,
        decimal Power,
        int RemainingDuration);

    private static void ExpectRejection<T>(Player player, Skill skill, List<Monster> targets) where T : Exception
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillRejectionProbe);

        var resource = player.Archetype.CurrentResource;
        var elapsed = skill.ElapsedTime;

        var participantCount = checked(targets.Count + 1);

        var health = new decimal[participantCount];
        var effectCounts = new int[participantCount];
        var effects = new List<RejectionEffectSnapshot>();

        for (var i = 0; i < participantCount; i++)
        {
            ITargetable participant = i == 0 ? player : targets[i - 1];

            health[i] = participant.GetStat(StatType.Health);

            var activeEffects = participant.ActiveEffectManager.ActiveEffects;

            effectCounts[i] = activeEffects.Count;

            for (var j = 0; j < activeEffects.Count; j++)
            {
                var effect = activeEffects[j];

                effects.Add(new RejectionEffectSnapshot(
                    effect.EffectId,
                    effect.Power,
                    effect.RemainingDuration));
            }
        }

        var rejected = false;

        try
        {
            Activate(player, skill, targets);
        }
        catch (T)
        {
            rejected = true;
        }

        if (!rejected)
            throw new InvalidOperationException($"{skill.Name}: expected {typeof(T).Name}, but activation succeeded.");

        if (resource != player.Archetype.CurrentResource || elapsed != skill.ElapsedTime)
            throw new InvalidOperationException($"{skill.Name}: rejected activation changed combat state.");

        var effectIndex = 0;

        for (var i = 0; i < participantCount; i++)
        {
            ITargetable participant = i == 0 ? player : targets[i - 1];

            if (participant.GetStat(StatType.Health) != health[i])
                throw new InvalidOperationException($"{skill.Name}: rejected activation changed combat state.");

            var activeEffects = participant.ActiveEffectManager.ActiveEffects;

            if (activeEffects.Count != effectCounts[i])
                throw new InvalidOperationException($"{skill.Name}: rejected activation changed combat state.");

            for (var j = 0; j < activeEffects.Count; j++)
            {
                var effect = activeEffects[j];

                var observed = new RejectionEffectSnapshot(
                    effect.EffectId,
                    effect.Power,
                    effect.RemainingDuration);

                if (observed != effects[effectIndex++])
                    throw new InvalidOperationException($"{skill.Name}: rejected activation changed combat state.");
            }
        }

        if (effectIndex != effects.Count)
            throw new InvalidOperationException($"{skill.Name}: rejected activation changed combat state.");

        DiagnosticProfiler.Add(ProfileCount.SkillRejectionProbesCompleted);
    }

    private static void ProbeDuplicate(Player player, SupportSkill skill, List<Monster> targets)
    {
        var resource = player.Archetype.CurrentResource;
        var elapsed = skill.ElapsedTime;

        player.RecoverAllResourcePower();
        skill.ElapsedTime = skill.Cooldown;

        try
        {
            ExpectRejection<InvalidTargetException>(player, skill, targets);
        }
        finally
        {
            player.RecoverAllResourcePower();
            player.UseResource(player.Archetype.MaxResource - resource);

            skill.ElapsedTime = elapsed;
        }

        if (player.Archetype.CurrentResource != resource || skill.ElapsedTime != elapsed)
            throw new InvalidOperationException($"{skill.Name}: duplicate probe did not restore original state.");
    }

    #endregion

    #region Activation Measurement

    public static SkillProbeOutcome MeasureActivation(Player player, Skill skill, List<Monster> targets,
        SkillActivationStats stats)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillActivation);
        ArgumentNullException.ThrowIfNull(stats);

        ValidateProbeArguments(player, skill, targets);

        if (!IsSkillReady(skill) || !IsAffordable(player, skill))
            throw new InvalidOperationException("Activation probe requires readiness and resources.");

        DiagnosticProfiler.Add(ProfileCount.SkillActivationsAttempted);

        var resourceBefore = player.Archetype.CurrentResource;

        var recipients = Recipients(player, skill, targets);

        var outcome = skill switch
        {
            DamageSkill damage => MeasureDamageActivation(player, damage, targets, recipients, stats),

            SupportSkill support when IsHealing(support)
                => MeasureHealingActivation(player, support, targets, recipients, stats),

            SupportSkill support
                => MeasureModifierActivation(player, support, targets, recipients, stats),

            _ => throw new InvalidOperationException($"Unsupported skill: {skill.Name}.")
        };

        var resourceSpent = (decimal)resourceBefore - player.Archetype.CurrentResource;

        if (outcome != SkillProbeOutcome.Activated)
        {
            if (resourceSpent != 0M)
                throw new InvalidOperationException($"{skill.Name}: unsuccessful activation consumed resources.");

            return outcome;
        }

        ValidateEqual(skill.Cost, resourceSpent, skill, "Recorded resource expenditure differs from skill cost.");

        stats.Activations = checked(stats.Activations + 1);
        stats.ResourceSpent.Add(resourceSpent);
        DiagnosticProfiler.Add(ProfileCount.SkillActivationsCompleted);

        return SkillProbeOutcome.Activated;
    }

    private static void ValidateCommitted(Player player, Skill skill, SkillResolutionResult result,
        decimal beforeResource)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (!ReferenceEquals(result.Skill, skill) ||
            beforeResource - player.Archetype.CurrentResource != skill.Cost ||
            skill.ElapsedTime != 0)
        {
            throw new InvalidOperationException(
                $"{skill.Name}: skill activation did not charge resource or reset cooldown correctly.");
        }
    }

    #endregion

    #region Damage Activation Measurement

    private static SkillProbeOutcome MeasureDamageActivation(Player player, DamageSkill skill, List<Monster> targets,
        List<ITargetable> recipients, SkillActivationStats stats)
    {
        var attack = skill.CreateAttackDamage(player);

        if (attack.StandardDamage <= 0M)
        {
            ExpectRejection<AttackException>(player, skill, targets);

            stats.Suppressed = checked(stats.Suppressed + 1);

            return SkillProbeOutcome.Suppressed;
        }

        var selected = recipients.Cast<Monster>().ToArray();

        var hp = selected.Select(t => t.CurrentHealth).ToArray();

        var previews = selected.Select(t => PreviewSkillDamage(player, skill, t)).ToArray();

        var expected = selected.Select((target, i) =>
            EstimateEffectiveDamage(previews[i], hp[i]) * (1M - MonsterDodge(target))).Sum();

        var expectedBasic = ExpectedBasic(player, selected[0]);

        var resourceBefore = player.Archetype.CurrentResource;

        var result = Activate(player, skill, targets);

        ValidateCommitted(player, skill, result, resourceBefore);

        if (result.AttackResults.Count != selected.Length)
            throw new InvalidOperationException($"{skill.Name}: damage skill target count mismatch.");

        if (result.SupportResults.Count != 0)
            throw new InvalidOperationException($"{skill.Name}: damage skill unexpectedly produced support results.");

        decimal raw = 0M;

        long resolved = 0;
        long removed = 0;
        long overkill = 0;
        long dodges = 0;
        long kills = 0;

        for (var i = 0; i < selected.Length; i++)
        {
            var hit = result.AttackResults[i];

            var incoming = hit.IncomingStandardDamage + hit.IncomingElementalDamage;

            var final = (long)hit.FinalStandardDamage + hit.FinalElementalDamage;

            var actual = (long)hp[i] - Math.Max(0, selected[i].CurrentHealth);

            if (incoming < 0M || final < 0 || actual < 0)
                throw new InvalidOperationException($"{skill.Name}: negative damage observation.");

            ValidateEqual(previews[i].RawTotal, incoming, skill, "Actual raw damage disagrees with preview.");

            ValidateEqual(hit.IsDodged ? 0M : previews[i].FinalTotal, final, skill,
                "Resolved damage disagrees with preview.");

            if (actual != Math.Min(hp[i], final) ||
                hit.TargetDied != (selected[i].CurrentHealth <= 0))
            {
                throw new InvalidOperationException(
                    $"{skill.Name}: actual damage disagrees with target health accounting.");
            }

            if (hit.IsDodged && (final != 0 || actual != 0 || hit.TargetDied))
                throw new InvalidOperationException($"{skill.Name}: dodged attack produced damage or death.");

            checked
            {
                raw += incoming;
                resolved += final;
                removed += actual;
                overkill += final - actual;

                if (hit.IsDodged)
                    dodges++;

                if (hit.TargetDied)
                    kills++;
            }
        }

        if (resolved != removed + overkill)
            throw new InvalidOperationException($"{skill.Name}: damage accounting does not reconcile.");

        checked
        {
            stats.Targets += selected.Length;
            stats.Dodges += dodges;
            stats.Kills += kills;
        }

        stats.RawDamage.Add(raw);
        stats.ResolvedDamage.Add(resolved);
        stats.HpRemoved.Add(removed);
        stats.Overkill.Add(overkill);

        stats.ExpectedSkill.Add(expected);
        stats.ExpectedBasic.Add(expectedBasic);
        stats.ExpectedAdvantage.Add(expected - expectedBasic);

        if (skill.Cost > 0)
            stats.DamagePerResource.Add((decimal)removed / skill.Cost);

        return SkillProbeOutcome.Activated;
    }

    #endregion

    #region Healing Activation Measurement

    private static SkillProbeOutcome MeasureHealingActivation(Player player, SupportSkill skill, List<Monster> targets,
        List<ITargetable> recipients, SkillActivationStats stats)
    {
        if (!SelfHeal(skill) || recipients.Count != 1 || !ReferenceEquals(recipients[0], player))
            throw new InvalidOperationException($"{skill.Name}: invalid self-healing recipient.");

        var requested = skill.CalculateSupportPower(player, player);

        var hpBefore = player.CurrentHealth;

        var healingReduction = player.ActiveEffectManager.GetHealingReduction();

        var preview = HealingCalculator.CalculateHealing(requested, healingReduction, hpBefore, player.MaxHealth);

        if (preview.Restored <= 0)
        {
            ExpectRejection<InvalidTargetException>(player, skill, targets);

            stats.Rejected = checked(stats.Rejected + 1);

            return SkillProbeOutcome.NoApplicableTarget;
        }

        var resourceBefore = player.Archetype.CurrentResource;

        var result = Activate(player, skill, targets);

        ValidateCommitted(player, skill, result, resourceBefore);

        if (result.AttackResults.Count != 0 || result.SupportResults.Count != 1)
            throw new InvalidOperationException($"{skill.Name}: healing skill resolution count mismatch.");

        var observation = result.SupportResults.Single();

        if (!ReferenceEquals(observation.Target, player) ||
            observation.StatAffected != StatType.Health ||
            observation.SupportEffect != SupportEffectType.Boost)
        {
            throw new InvalidOperationException($"{skill.Name}: invalid healing resolution recipient or effect.");
        }

        var healing = observation.Healing
                      ?? throw new InvalidOperationException($"{skill.Name}: missing structured healing result.");

        var restored = player.CurrentHealth - hpBefore;

        ValidateHealingResult(healing);

        ValidateEqual(preview.Requested, healing.Requested, skill, "Requested healing mismatch.");
        ValidateEqual(preview.PreventedByEffects, healing.PreventedByEffects, skill, "Healing prevention mismatch.");
        ValidateEqual(preview.Overhealing, healing.Overhealing, skill, "Overhealing mismatch.");
        ValidateEqual(preview.RoundingAdjustment, healing.RoundingAdjustment, skill, "Healing rounding mismatch.");
        ValidateEqual(requested, observation.RequestedPower, skill, "Support healing request mismatch.");

        // Record the actual production resolution, not the diagnostic preview.
        stats.HealingPower.Add(healing.Requested);
        stats.HealingRestored.Add(healing.Restored);
        stats.HealingPrevented.Add(healing.PreventedByEffects);
        stats.Overhealing.Add(healing.Overhealing);
        stats.HealingRoundingAdjustment.Add(healing.RoundingAdjustment);

        if (skill.Cost > 0)
            stats.HealingPerResource.Add((decimal)healing.Restored / skill.Cost);

        return SkillProbeOutcome.Activated;
    }

    private static void ValidateHealingResult(HealingCalculator.HealingResult healing)
    {
        if (healing.Requested < 0M ||
            healing.PreventedByEffects < 0M ||
            healing.Overhealing < 0M ||
            healing.Restored < 0)
        {
            throw new InvalidOperationException("Negative skill healing resolution.");
        }

        if (healing.PreventedByEffects + healing.Overhealing > healing.Requested + ValidationTolerance)
            throw new InvalidOperationException("Skill healing waste exceeds requested healing.");

        if (Math.Abs(healing.RoundingAdjustment) > 0.5M + ValidationTolerance)
            throw new InvalidOperationException("Skill healing rounding exceeds possible adjustment.");

        var expectedRestored = healing.Requested - healing.PreventedByEffects -
            healing.Overhealing + healing.RoundingAdjustment;

        ValidateEqual(expectedRestored, healing.Restored, "Skill healing resolution does not conserve power.");
    }

    #endregion

    #region Support Modifier Activation Measurement

    private static SkillProbeOutcome MeasureModifierActivation(Player player, SupportSkill skill, List<Monster> targets,
        List<ITargetable> recipients, SkillActivationStats stats)
    {
        var before = recipients.Select(target => target.GetStat(skill.StatAffected)).ToArray();

        var requested = recipients.Select(target => skill.CalculateSupportPower(player, target)).ToArray();

        var applicable = recipients.Select(target =>
            target.ActiveEffectManager.HasEffectFromSkill(skill)
                ? 0M
                : skill.CalculateApplicableSupportPower(player, target)).ToArray();

        if (requested.Any(power => power < 0M) || applicable.Any(power => power < 0M))
            throw new InvalidOperationException($"{skill.Name}: negative modifier preview.");

        for (var i = 0; i < recipients.Count; i++)
        {
            if (applicable[i] > requested[i] + ValidationTolerance)
                throw new InvalidOperationException($"{skill.Name}: applicable modifier exceeds requested power.");
        }

        if (applicable.All(power => power <= 0M))
        {
            ExpectRejection<InvalidTargetException>(player, skill, targets);

            stats.Rejected = checked(stats.Rejected + 1);

            return SkillProbeOutcome.NoApplicableTarget;
        }

        var expectedBasicBefore = ExpectedBasic(player, targets[0]);

        var expectedIncomingBefore = ExpectedIncoming(player, targets);

        var resourceBefore = player.Archetype.CurrentResource;

        var result = Activate(player, skill, targets);

        ValidateCommitted(player, skill, result, resourceBefore);

        if (result.AttackResults.Count != 0)
            throw new InvalidOperationException($"{skill.Name}: support skill unexpectedly produced attack results.");

        ValidateSupportRecipients(skill, recipients, result);

        decimal totalApplied = 0M;

        var registeredDurations = new List<int>();

        for (var i = 0; i < recipients.Count; i++)
        {
            var target = recipients[i];

            var after = target.GetStat(skill.StatAffected);

            var delta = skill.SupportEffect == SupportEffectType.Reduce
                ? before[i] - after
                : after - before[i];

            ValidateEqual(applicable[i], delta, skill, "Effective support modifier mismatch.");

            var observations = result.SupportResults.Where(row => ReferenceEquals(row.Target, target)).ToArray();

            if (observations.Length > 1)
                throw new InvalidOperationException($"{skill.Name}: duplicate support resolution recipient.");

            if (delta > 0M && observations.Length != 1)
                throw new InvalidOperationException($"{skill.Name}: applied modifier is missing a structured result.");

            if (observations.Length == 1)
            {
                var observation = observations[0];

                if (observation.StatAffected != skill.StatAffected ||
                    observation.SupportEffect != skill.SupportEffect ||
                    observation.Healing != null)
                {
                    throw new InvalidOperationException($"{skill.Name}: invalid structured modifier result.");
                }

                ValidateEqual(requested[i], observation.RequestedPower, skill, "Requested modifier result mismatch.");
                ValidateEqual(applicable[i], observation.ApplicablePower, skill,
                    "Applicable modifier result mismatch.");
                ValidateEqual(before[i], observation.StatBefore, skill, "Modifier opening stat mismatch.");
                ValidateEqual(after, observation.StatAfter, skill, "Modifier ending stat mismatch.");
                ValidateEqual(delta, observation.AppliedPower, skill, "Applied modifier result mismatch.");
            }

            if (delta > 0M)
            {
                var effect = target.ActiveEffectManager.GetBySourceSkill(skill).Single();

                if (effect.RemainingDuration != skill.Duration)
                    throw new InvalidOperationException($"{skill.Name}: registered support duration mismatch.");

                ValidateEqual(requested[i], effect.Power, skill, "Registered support power mismatch.");

                if (observations[0].Duration != effect.RemainingDuration)
                    throw new InvalidOperationException($"{skill.Name}: structured modifier duration mismatch.");

                registeredDurations.Add(effect.RemainingDuration);
            }

            totalApplied += delta;
        }

        var totalRequested = requested.Sum();
        var totalApplicable = applicable.Sum();

        if (totalApplied > totalApplicable + ValidationTolerance ||
            totalApplicable > totalRequested + ValidationTolerance)
        {
            throw new InvalidOperationException($"{skill.Name}: support modifier accounting does not reconcile.");
        }

        ValidateEqual(totalApplied, result.SupportResults.Sum(row => row.AppliedPower), skill,
            "Structured support results do not reconcile with actual stat changes.");

        if (registeredDurations.Count == 0)
            throw new InvalidOperationException($"{skill.Name}: successful modifier activation applied no recipients.");

        stats.RequestedModifier.Add(totalRequested);
        stats.ApplicableModifier.Add(totalApplicable);
        stats.AppliedModifier.Add(totalApplied);

        foreach (var duration in registeredDurations)
            stats.ModifierDuration.Add(duration);

        stats.AppliedTargets = checked(stats.AppliedTargets + registeredDurations.Count);

        stats.OutgoingBasicChange.Add(ExpectedBasic(player, targets[0]) - expectedBasicBefore);

        stats.IncomingBasicChange.Add(ExpectedIncoming(player, targets) - expectedIncomingBefore);

        return SkillProbeOutcome.Activated;
    }

    private static void ValidateSupportRecipients(SupportSkill skill, List<ITargetable> recipients,
        SkillResolutionResult result)
    {
        foreach (var observation in result.SupportResults)
        {
            if (!recipients.Any(target => ReferenceEquals(target, observation.Target)))
            {
                throw new InvalidOperationException(
                    $"{skill.Name}: support resolution contains an unexpected recipient.");
            }

            if (observation.RequestedPower < 0M ||
                observation.ApplicablePower < 0M ||
                observation.AppliedPower < 0M ||
                observation.ApplicablePower > observation.RequestedPower + ValidationTolerance ||
                observation.AppliedPower > observation.ApplicablePower + ValidationTolerance)
            {
                throw new InvalidOperationException($"{skill.Name}: invalid support power accounting.");
            }
        }
    }

    #endregion

    #region Trial Orchestration

    public static void RunTrial(Player player, Skill skill, List<Monster> burstTargets, List<Monster> targets,
        CombatSkillHelper availability, int rounds, int missingPercent, SkillProgressionStats stats)
    {
        ArgumentNullException.ThrowIfNull(availability);
        ArgumentNullException.ThrowIfNull(stats);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rounds);

        ValidateProbeArguments(player, skill, burstTargets);
        ValidateProbeArguments(player, skill, targets);

        if (missingPercent is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(missingPercent));

        if (burstTargets.Count != targets.Count)
            throw new InvalidOperationException("Burst and sustained target populations differ.");

        Reset(player, burstTargets);

        var pool = (decimal)player.Archetype.MaxResource;

        var recovery = (decimal)player.Archetype.RecoveryRate;

        if (pool < 0M || recovery < 0M)
            throw new InvalidOperationException("Invalid skill trial resource profile.");

        stats.Trials = checked(stats.Trials + 1);

        stats.Pool.Add(pool);
        stats.Recovery.Add(recovery);

        if (pool > 0M)
            stats.CostPct.Add(100M * skill.Cost / pool);

        try
        {
            RunBurstProbes(player, skill, burstTargets, missingPercent, pool, stats);

            RunSustainedTimeline(player, skill, targets, availability, rounds, missingPercent, pool, recovery, stats);

            RunFullHealthProbe(player, skill, targets, pool, stats);
        }
        finally
        {
            Reset(player, burstTargets);
            Reset(player, targets);
        }
    }

    #endregion

    #region Full-Charge and Frozen Burst Probes

    private static void RunBurstProbes(Player player, Skill skill, List<Monster> targets,
        int missingPercent, decimal pool, SkillProgressionStats stats)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillBurstProbe);
        if (skill.Cost > pool)
        {
            checked
            {
                stats.NeverAffordable++;
                stats.BurstUnaffordable++;
            }

            return;
        }

        // Full-charge control, including ordinarily uncharged ultimates.
        skill.ElapsedTime = skill.Cooldown;

        SetDeficit(player, missingPercent);

        MeasureActivation(player, skill, targets, stats.Burst);

        if (skill is not SupportSkill healing || !SelfHeal(healing))
            return;

        using var frozenTiming = DiagnosticProfiler.Measure(ProfileArea.SkillFrozenProbe);
        Reset(player, targets);

        skill.ElapsedTime = skill.Cooldown;

        SetDeficit(player, missingPercent);

        var registration = player.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen),
            FROZEN_BENCHMARK_POWER,
            FrozenBenchmarkDuration));

        if (registration.Registration != RegistrationStatus.Registered)
            throw new InvalidOperationException("Frozen healing benchmark registration failed.");

        ValidateEqual(FROZEN_BENCHMARK_POWER, registration.Effect.Power,
            "Frozen healing benchmark power mismatch.");

        if (registration.Effect.RemainingDuration != FrozenBenchmarkDuration)
            throw new InvalidOperationException("Frozen healing benchmark duration mismatch.");

        MeasureActivation(player, skill, targets, stats.FrozenBurst);
    }

    #endregion

    #region Sustained Skill Timeline

    private static void RunSustainedTimeline(Player player, Skill skill, List<Monster> targets,
        CombatSkillHelper availability, int rounds, int missingPercent, decimal pool,
        decimal recovery, SkillProgressionStats stats)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.SkillTimelineExecution);
        Reset(player, targets);

        ValidateEqual(pool, player.Archetype.CurrentResource, "Sustained timeline did not start with full resources.");

        var modifier = skill is SupportSkill support && !IsHealing(support);

        var recipients = Recipients(player, skill, targets);

        var participants = new ITargetable[checked(targets.Count + 1)];

        participants[0] = player;

        for (var i = 0; i < targets.Count; i++)
            participants[i + 1] = targets[i];
        var snapshots = new HashSet<long>[participants.Length];

        for (var i = 0; i < snapshots.Length; i++)
            snapshots[i] = new HashSet<long>();

        var priorDurations = new List<(long EffectId, int RemainingDuration)>();

        decimal spent = 0M;
        decimal recovered = 0M;
        decimal wasted = 0M;

        long casts = 0;
        long active = 0;

        var previousCast = 0;

        var firstReady = false;
        var cooldownProbed = false;
        var resourceProbed = false;
        var duplicateProbed = false;

        var damageBefore = stats.Sustained.HpRemoved.Sum;
        var healingBefore = stats.Sustained.HealingRestored.Sum;

        for (var round = 1; round <= rounds; round++)
        {
            // Recreate the controlled demand without removing persistent
            // support modifiers or resetting the selected skill's cooldown.
            foreach (var target in targets)
                target.CurrentHealth = target.MaxHealth;

            SetDeficit(player, missingPercent);

            for (var i = 0; i < participants.Length; i++)
                participants[i].ActiveEffectManager.CaptureRoundBasedEffects(snapshots[i]);

            if (modifier)
            {
                foreach (var recipient in recipients)
                {
                    if (recipient.ActiveEffectManager.HasEffectFromSkill(skill))
                        active = checked(active + 1);
                }
            }

            var ready = IsSkillReady(skill);

            var affordable = IsAffordable(player, skill);

            var usable = availability.IsSkillUsable(player, skill);

            if (usable != (ready && affordable))
            {
                throw new InvalidOperationException(
                    $"{skill.Name}: availability helper disagrees with readiness/resource state.");
            }

            if (round == 1)
                RecordOpeningReadiness(skill, ready, usable, stats);

            if (ready && !firstReady)
            {
                stats.FirstReadyRound.Add(round);
                firstReady = true;
            }

            stats.Rounds = checked(stats.Rounds + 1);

            var beforeResource = (decimal)player.Archetype.CurrentResource;

            if (!ready || !affordable)
            {
                RecordBlockedRound(stats, ready, affordable);

                if (!ready && !cooldownProbed)
                {
                    ExpectRejection<SkillCooldownException>(player, skill, targets);

                    stats.CooldownProbes = checked(stats.CooldownProbes + 1);

                    cooldownProbed = true;
                }

                if (ready && !affordable && !resourceProbed &&
                    (skill is not DamageSkill damage || damage.CreateAttackDamage(player).StandardDamage > 0M))
                {
                    ExpectRejection<SkillResourceException>(player, skill, targets);

                    stats.ResourceProbes = checked(stats.ResourceProbes + 1);

                    resourceProbed = true;
                }
            }
            else
            {
                stats.ReadyAffordable = checked(stats.ReadyAffordable + 1);

                var outcome = MeasureActivation(player, skill, targets, stats.Sustained);

                switch (outcome)
                {
                    case SkillProbeOutcome.Activated:
                    {
                        stats.SuccessfulRounds = checked(stats.SuccessfulRounds + 1);
                        casts = checked(casts + 1);

                        if (previousCast == 0)
                            stats.FirstActivationRound.Add(round);
                        else
                            stats.ActivationInterval.Add(round - previousCast);

                        previousCast = round;

                        if (modifier && !duplicateProbed && AllRecipientsHaveEffect(recipients, skill))
                        {
                            ProbeDuplicate(player, (SupportSkill)skill, targets);

                            stats.DuplicateProbes = checked(stats.DuplicateProbes + 1);

                            duplicateProbed = true;
                        }

                        break;
                    }

                    case SkillProbeOutcome.NoApplicableTarget:
                        stats.RejectedRounds = checked(stats.RejectedRounds + 1);
                        break;

                    case SkillProbeOutcome.Suppressed:
                        stats.SuppressedRounds = checked(stats.SuppressedRounds + 1);
                        break;

                    default:
                        throw new InvalidOperationException("Unknown skill activation outcome.");
                }
            }

            var roundSpent = beforeResource - player.Archetype.CurrentResource;

            if (roundSpent < 0M || roundSpent > beforeResource)
                throw new InvalidOperationException($"{skill.Name}: invalid round resource expenditure.");

            spent += roundSpent;

            // Preserve the production round-completion ordering.
            for (var i = 0; i < participants.Length; i++)
            {
                var manager = participants[i].ActiveEffectManager;

                manager.CaptureEffectDurations(priorDurations);

                manager.TickRoundBased(snapshots[i]);

                foreach (var (id, duration) in priorDurations)
                {
                    var expected = duration - (snapshots[i].Contains(id) ? 1 : 0);

                    var effect = manager.GetById(id);

                    if (expected == 0 ? effect != null : effect?.RemainingDuration != expected)
                    {
                        throw new InvalidOperationException(
                            $"{skill.Name}: support effect duration advancement mismatch.");
                    }
                }
            }

            if (modifier && skill is SupportSkill modifierSkill)
                ValidateExpiredModifiers(modifierSkill, recipients);

            AdvanceCooldowns(player, skill);

            var preRecovery = (decimal)player.Archetype.CurrentResource;

            if (preRecovery < 0M || preRecovery > pool)
                throw new InvalidOperationException($"{skill.Name}: invalid resource pool before recovery.");

            player.Archetype.RecoverResource();

            var gain = player.Archetype.CurrentResource - preRecovery;

            var expectedGain = Math.Min(recovery, pool - preRecovery);

            ValidateEqual(expectedGain, gain, skill, "Resource recovery mismatch.");

            recovered += gain;
            wasted += recovery - gain;

            player.ClearActionItems();

            foreach (var target in targets)
                target.ClearActionItems();
        }

        if (!firstReady)
            stats.NoReady = checked(stats.NoReady + 1);

        if (casts == 0)
            stats.NoActivation = checked(stats.NoActivation + 1);

        var endingResource = (decimal)player.Archetype.CurrentResource;

        ValidateEqual(pool + recovered - spent, endingResource, "Sustained trial resource conservation failed.");

        ValidateEqual(recovery * rounds, recovered + wasted, "Sustained trial recovery conservation failed.");

        var damageDone = stats.Sustained.HpRemoved.Sum - damageBefore;
        var healing = stats.Sustained.HealingRestored.Sum - healingBefore;

        if (damageDone < 0M || healing < 0M)
            throw new InvalidOperationException("Negative sustained trial effectiveness.");

        stats.ActivationsPerTrial.Add(casts);
        stats.EndResource.Add(endingResource);

        stats.ResourceSpent.Add(spent);
        stats.ResourceRecovered.Add(recovered);
        stats.RecoveryWasted.Add(wasted);

        stats.DamagePerRound.Add(damageDone / rounds);
        stats.HealingPerRound.Add(healing / rounds);

        if (modifier)
        {
            var possible = checked((long)rounds * recipients.Count);

            if (active < 0 || active > possible)
                throw new InvalidOperationException("Invalid sustained modifier uptime.");

            checked
            {
                stats.ActiveTargetRounds += active;
                stats.PossibleTargetRounds += possible;
            }

            stats.UptimePct.Add(100M * active / possible);
        }
    }

    private static void RecordOpeningReadiness(Skill skill, bool ready, bool usable, SkillProgressionStats stats)
    {
        var expectedReady = skill is not UltimateSkill || skill.Cooldown == 0;

        if (ready != expectedReady)
            throw new InvalidOperationException($"{skill.Name}: unexpected opening readiness.");

        checked
        {
            if (ready)
                stats.OpeningReady++;

            if (usable)
                stats.OpeningUsable++;
        }
    }

    private static void RecordBlockedRound(SkillProgressionStats stats, bool ready, bool affordable)
    {
        checked
        {
            if (!ready && !affordable)
                stats.BothBlocked++;
            else if (!ready)
                stats.CooldownOnly++;
            else if (!affordable)
                stats.ResourceOnly++;
            else
                throw new InvalidOperationException("Ready and affordable round incorrectly classified as blocked.");
        }
    }

    private static void ValidateExpiredModifiers(SupportSkill skill, List<ITargetable> recipients)
    {
        foreach (var target in recipients)
        {
            if (target.ActiveEffectManager.HasEffectFromSkill(skill))
                continue;

            var baseline = Math.Max(0M, target.GetBaseStat(skill.StatAffected));

            ValidateEqual(baseline, target.GetStat(skill.StatAffected), skill,
                "Expired support modifier did not restore the baseline stat.");
        }
    }

    private static void AdvanceCooldowns(Player player, Skill selectedSkill)
    {
        var elapsedBefore = selectedSkill.ElapsedTime;

        foreach (var skill in player.Archetype.Skills)
            skill.UpdateElapsedTime();

        var expected = elapsedBefore == int.MaxValue ? int.MaxValue : elapsedBefore + 1;

        if (selectedSkill.ElapsedTime != expected)
            throw new InvalidOperationException($"{selectedSkill.Name}: cooldown failed to advance exactly once.");
    }

    #endregion

    #region Full-Health Rejection Probe

    private static void RunFullHealthProbe(Player player, Skill skill, List<Monster> targets,
        decimal pool, SkillProgressionStats stats)
    {
        if (skill is not SupportSkill healing || !SelfHeal(healing) || skill.Cost > pool)
            return;

        // Separate rejection control. Excluded from sustained accounting.
        Reset(player, targets);

        skill.ElapsedTime = skill.Cooldown;

        ExpectRejection<InvalidTargetException>(player, skill, targets);

        stats.FullHealthProbes = checked(stats.FullHealthProbes + 1);
    }

    #endregion

    #region Support Stacking

    public static void RunStacking(Player player, SupportSkill first, SupportSkill second,
        List<Monster> targets, SkillStackingStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);

        ValidateProbeArguments(player, first, targets);
        ValidateProbeArguments(player, second, targets);

        if (ReferenceEquals(first, second) ||
            IsHealing(first) || IsHealing(second) ||
            first.StatAffected != second.StatAffected ||
            first.SupportEffect != second.SupportEffect)
        {
            throw new InvalidOperationException("Invalid same-stat support stacking pair.");
        }

        Reset(player, targets);

        stats.Trials = checked(stats.Trials + 1);

        try
        {
            if (first.Cost > player.Archetype.MaxResource ||
                second.Cost > player.Archetype.MaxResource)
            {
                stats.Unaffordable = checked(stats.Unaffordable + 1);

                return;
            }

            var recipient = Recipients(player, first, targets).Single();

            var secondRecipient = Recipients(player, second, targets).Single();

            if (!ReferenceEquals(recipient, secondRecipient))
                throw new InvalidOperationException("Support stacking skills do not share a recipient.");

            var baseline = recipient.GetStat(first.StatAffected);

            first.ElapsedTime = first.Cooldown;

            var firstStats = new SkillActivationStats();

            var firstOutcome = MeasureActivation(player, first, targets, firstStats);

            firstStats.Validate();

            if (firstOutcome != SkillProbeOutcome.Activated)
            {
                stats.FirstRejected = checked(stats.FirstRejected + 1);

                return;
            }

            // Refill resources independently, so stacking measures modifier
            // capacity rather than feasibility of a consecutive rotation.
            player.RecoverAllResourcePower();

            second.ElapsedTime = second.Cooldown;

            var requested = second.CalculateSupportPower(player, recipient);

            var applicable = second.CalculateApplicableSupportPower(player, recipient);

            var before = recipient.GetStat(second.StatAffected);

            var secondStats = new SkillActivationStats();

            var outcome = MeasureActivation(player, second, targets, secondStats);

            secondStats.Validate();

            var after = recipient.GetStat(second.StatAffected);

            var applied = second.SupportEffect == SupportEffectType.Reduce
                ? before - after
                : after - before;

            if (requested < 0M ||
                applicable < 0M ||
                applied < 0M ||
                applied > applicable + ValidationTolerance ||
                applicable > requested + ValidationTolerance)
            {
                throw new InvalidOperationException("Support stacking modifier accounting failed.");
            }

            if (outcome == SkillProbeOutcome.Activated)
            {
                ValidateEqual(requested, secondStats.RequestedModifier.Sum,
                    "Stacking requested modifier mismatch.");

                ValidateEqual(applicable, secondStats.ApplicableModifier.Sum,
                    "Stacking applicable modifier mismatch.");

                ValidateEqual(applied, secondStats.AppliedModifier.Sum,
                    "Stacking applied modifier mismatch.");

                stats.BothApplied = checked(stats.BothApplied + 1);
            }
            else
            {
                ValidateEqual(0M, applied, "Rejected stacking activation changed the recipient stat.");

                stats.SecondRejected = checked(stats.SecondRejected + 1);
            }

            var combined = second.SupportEffect == SupportEffectType.Reduce
                ? baseline - after
                : after - baseline;

            var firstApplied = first.SupportEffect == SupportEffectType.Reduce
                ? baseline - before
                : before - baseline;

            ValidateEqual(firstApplied + applied, combined, "Combined stacking modifier does not reconcile.");

            stats.RequestedSecond.Add(requested);
            stats.ApplicableSecond.Add(applicable);
            stats.AppliedSecond.Add(applied);

            stats.CombinedModifier.Add(combined);
        }
        finally
        {
            Reset(player, targets);
        }
    }

    #endregion

    #region Decimal Validation

    private static void ValidateEqual(decimal expected, decimal observed, string message)
    {
        if (Math.Abs(expected - observed) > ValidationTolerance)
        {
            throw new InvalidOperationException(
                $"{message} Expected={expected}, observed={observed}.");
        }
    }

    private static void ValidateEqual(decimal expected, decimal observed, Skill skill, string message)
    {
        if (Math.Abs(expected - observed) > ValidationTolerance)
        {
            throw new InvalidOperationException(
                $"{skill.Name}: {message} Expected={expected}, observed={observed}.");
        }
    }

    #endregion

    private static bool AllRecipientsHaveEffect(List<ITargetable> recipients, Skill skill)
    {
        foreach (var recipient in recipients)
        {
            if (!recipient.ActiveEffectManager.HasEffectFromSkill(skill))
                return false;
        }

        return true;
    }

    private static bool ContainsRuntimeSkill(Player player, Skill selectedSkill)
    {
        foreach (var skill in player.Archetype.Skills)
        {
            if (ReferenceEquals(skill, selectedSkill))
                return true;
        }

        return false;
    }
}