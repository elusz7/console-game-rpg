using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Models.ArchetypeProgressionSettings;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class ArchetypeProgressionValidator
{
    private const string ProgressionSection = "Archetype progression";
    private const string SimulationSection = "Archetype simulation";
    private const string AffordabilitySection = "Skill affordability";

    #region Combat Profile Validation

    public static bool ValidateCombatProfile(SeedDataAudit audit, string key, CombatProfile profile)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var validResource = profile.MaxResource >= 0M;
        var validRecovery = profile.RecoveryPerTurn >= 0M;
        var validDamage = profile.BasicAttackDamage >= 0M;

        audit.Require(validResource, ProgressionSection, key,
            $"Invalid maximum resource: {profile.MaxResource}.");

        audit.Require(validRecovery, ProgressionSection, key,
            $"Invalid natural resource recovery: {profile.RecoveryPerTurn}.");

        audit.Require(validDamage, ProgressionSection, key,
            $"Invalid basic attack damage: {profile.BasicAttackDamage}.");

        return validResource && validRecovery && validDamage;
    }

    #endregion

    #region Skill Definition Validation

    public static void ValidateSkillAffordability(SeedDataAudit audit, Archetype archetype,
        IReadOnlyCollection<Skill> skills, CombatProfile profile, int level)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(archetype);
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        foreach (var skill in skills.Where(s => s.RequiredLevel == level))
        {
            audit.Warn(skill.Cost <= profile.MaxResource, AffordabilitySection,
                $"{archetype.Name}/L{level}/#{skill.Id} {skill.Name}",
                $"Unlock cost {skill.Cost} exceeds maximum resource {profile.MaxResource:F2}.");
        }
    }

    public static bool ValidateSkill(SeedDataAudit audit, string key, Skill skill)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var skillKey = $"{key}/#{skill.Id} {skill.Name}";

        var validCost = skill.Cost >= 0;
        var validCooldown = skill.Cooldown >= 0;
        var validLevel = skill.RequiredLevel > 0;
        var validTarget = Enum.IsDefined(skill.TargetType);

        audit.Require(validCost, ProgressionSection, skillKey,
            $"Invalid skill cost: {skill.Cost}.");

        audit.Require(validCooldown, ProgressionSection, skillKey,
            $"Invalid skill cooldown: {skill.Cooldown}.");

        audit.Require(validLevel, ProgressionSection, skillKey,
            $"Invalid required level: {skill.RequiredLevel}.");

        audit.Require(validTarget, ProgressionSection, skillKey,
            $"Invalid skill target type: {skill.TargetType}.");

        return validCost && validCooldown && validLevel && validTarget;
    }

    public static bool ValidateDamageTarget(SeedDataAudit audit, string key, DamageSkill skill)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var valid = skill.TargetType is TargetType.SingleEnemy or TargetType.AllEnemies;

        audit.Require(valid, ProgressionSection, $"{key}/#{skill.Id} {skill.Name}",
            $"Invalid damage target type: {skill.TargetType}.");

        return valid;
    }

    public static bool ValidateDamage(SeedDataAudit audit, string key, DamageSkill skill, decimal damage)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var valid = damage >= 0M;

        audit.Require(valid, ProgressionSection, $"{key}/#{skill.Id} {skill.Name}",
            $"Invalid expected damage: {damage}.");

        return valid;
    }

    #endregion

    #region Damage Option Validation

    public static bool ValidateDamageOption(SeedDataAudit audit, string key, DamageOption option)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var skill = option.Skill;

        var skillKey = $"{key}/#{skill.Id} {skill.Name}";

        var validTarget = ValidateDamageTarget(audit, key, (DamageSkill)skill);

        if (!validTarget)
            return false;

        var singleTargetDamage = option.GetExpectedDamage(1);

        var valid = singleTargetDamage >= 0M;

        audit.Require(valid, ProgressionSection, skillKey,
            $"Invalid single-target expected damage: {singleTargetDamage}.");

        if (!valid)
            return false;

        foreach (var enemyCount in TargetCounts)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(enemyCount);

            var expectedDamage = skill.TargetType == TargetType.AllEnemies
                ? singleTargetDamage * enemyCount
                : singleTargetDamage;

            var observedDamage = option.GetExpectedDamage(enemyCount);

            var matches = ApproximatelyEqual(expectedDamage, observedDamage);

            audit.Require(matches, ProgressionSection, $"{skillKey}/{enemyCount}Enemies",
                $"Target-aware damage does not reconcile. Expected={expectedDamage}, observed={observedDamage}.");

            valid &= matches;
        }

        return valid;
    }

    #endregion

    #region Support Reserve Validation

    public static void ValidateSupportReserve(SeedDataAudit audit, string key, CombatProfile profile,
        IReadOnlyCollection<Skill> validSkills, decimal supportReserve)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(validSkills);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        audit.Require(supportReserve >= 0M && supportReserve <= profile.MaxResource + EPSILON,
            ProgressionSection, key, $"Invalid Balanced support reserve: {supportReserve}.");

        var expectedReserve = validSkills
            .Where(skill => skill is not DamageSkill && skill.Cost <= profile.MaxResource)
            .Select(skill => (decimal)skill.Cost)
            .DefaultIfEmpty(0M)
            .Max();

        audit.Require(ApproximatelyEqual(expectedReserve, supportReserve),
            ProgressionSection, key,
            $"Balanced support reserve does not reconcile. Expected={expectedReserve}, observed={supportReserve}.");
    }

    #endregion

    #region Simulation Result Validation

    // Retain the original overload for callers without skill option context.
    public static void ValidateSimulationResult(SeedDataAudit audit, string key, CombatProfile profile,
        ArchetypeSimulationResult result, int duration)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(duration);

        audit.Require(result.MeasuredTurns == duration, SimulationSection, key,
            $"Incorrect measured duration. Expected={duration}, observed={result.MeasuredTurns}.");

        ValidateInternalAccounting(audit, key, result);

        ValidateActionRestrictions(audit, key, result, duration);

        ValidateResourceMeasurements(audit, key, profile, result, duration);

        ValidateBasicAttackDamage(audit, key, profile, result);
    }

    // Extended validation using the modeled skills and configured target population.
    public static void ValidateSimulationResult(SeedDataAudit audit, string key, CombatProfile profile,
        ArchetypeSimulationResult result, int duration, IReadOnlyCollection<DamageOption> options, int enemyCount)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(enemyCount);

        ValidateSimulationResult(audit, key, profile, result, duration);

        ValidateSkillAccounting(audit, key, profile, result, options, enemyCount);
    }

    private static void ValidateInternalAccounting(SeedDataAudit audit, string key, ArchetypeSimulationResult result)
    {
        try
        {
            result.Validate();
        }
        catch (InvalidOperationException ex)
        {
            audit.Require(false, SimulationSection, key, ex.Message);
        }
        catch (ArgumentNullException ex)
        {
            audit.Require(false, SimulationSection, key,
                $"Missing simulation accounting collection: {ex.ParamName}.");
        }
        catch (OverflowException)
        {
            audit.Require(false, SimulationSection, key,
                "Simulation accounting exceeded the supported numeric range.");
        }
    }

    #endregion

    #region Action Restrictions

    private static void ValidateActionRestrictions(SeedDataAudit audit, string key,
        ArchetypeSimulationResult result, int duration)
    {
        audit.Require(result.SkillUses >= 0 && result.BasicAttacks >= 0 &&
                      (long)result.SkillUses + result.BasicAttacks == duration,
            SimulationSection, key, "Action counts do not match measured rounds.");

        audit.Require(result.UltimateUses >= 0 && result.UltimateUses <= result.SkillUses,
            SimulationSection, key, "Invalid ultimate activation count.");

        audit.Require(result.ResourceStarvedTurns >= 0 &&
                      result.ResourceStarvedTurns <= result.BasicAttacks,
            SimulationSection, key, "Resource-starved rounds exceed basic attack rounds.");

        audit.Require(result.ResourceLimitedTurns >= result.ResourceStarvedTurns &&
                      result.ResourceLimitedTurns <= duration,
            SimulationSection, key, "Invalid resource-limited round count.");

        audit.Require(result.StrategicBasicAttacks >= 0 &&
                      result.StrategicBasicAttacks <= result.BasicAttacks,
            SimulationSection, key, "Invalid strategic basic attack count.");

        audit.Require((long)result.StrategicBasicAttacks + result.ResourceStarvedTurns <= result.BasicAttacks,
            SimulationSection, key,
            "Strategic and resource-starved basic attacks exceed total basic attacks.");
    }

    #endregion

    #region Resource Validation

    private static void ValidateResourceMeasurements(SeedDataAudit audit, string key, CombatProfile profile,
        ArchetypeSimulationResult result, int duration)
    {
        bool InPool(decimal value)
            => value >= 0M && value <= profile.MaxResource + EPSILON;

        audit.Require(InPool(result.OpeningResource), SimulationSection, key,
            $"Opening resource exceeds valid capacity: {result.OpeningResource}.");

        audit.Require(InPool(result.MinimumResource), SimulationSection, key,
            $"Minimum resource exceeds valid capacity: {result.MinimumResource}.");

        audit.Require(InPool(result.AverageResource), SimulationSection, key,
            $"Average resource exceeds valid capacity: {result.AverageResource}.");

        audit.Require(InPool(result.EndingResource), SimulationSection, key,
            $"Ending resource exceeds valid capacity: {result.EndingResource}.");

        audit.Require(result.MinimumResource <= result.AverageResource + EPSILON &&
                      result.MinimumResource <= result.EndingResource + EPSILON,
            SimulationSection, key, "Minimum resource does not reconcile with average or ending resource.");

        audit.Require(result.ResourceSpent >= 0M &&
                      result.ResourceRecovered >= 0M &&
                      result.WastedResource >= 0M,
            SimulationSection, key, "Negative resource accounting measurements.");

        ValidateResourceConservation(audit, key, result);

        ValidateRecoveryConservation(audit, key, profile, result, duration);

        if (result.SkillUses == 0)
        {
            audit.Require(result.ResourceSpent == 0M, SimulationSection, key,
                "Resource expenditure recorded without skill activations.");
        }
    }

    private static void ValidateResourceConservation(SeedDataAudit audit, string key,
        ArchetypeSimulationResult result)
    {
        var expectedEnding = result.OpeningResource + result.ResourceRecovered - result.ResourceSpent;

        audit.Require(ApproximatelyEqual(expectedEnding, result.EndingResource),
            SimulationSection, key,
            $"Resource conservation failed. Opening={result.OpeningResource}, recovered={result.ResourceRecovered}, spent={result.ResourceSpent}, expected ending={expectedEnding}, observed ending={result.EndingResource}.");

        audit.Require(result.ResourceSpent <= result.OpeningResource + result.ResourceRecovered + EPSILON,
            SimulationSection, key,
            "Resource expenditure exceeds opening resource plus measured recovery.");
    }

    private static void ValidateRecoveryConservation(SeedDataAudit audit, string key, CombatProfile profile,
        ArchetypeSimulationResult result, int duration)
    {
        var potentialRecovery = profile.RecoveryPerTurn * duration;

        var recordedRecovery = result.ResourceRecovered + result.WastedResource;

        audit.Require(ApproximatelyEqual(potentialRecovery, recordedRecovery),
            SimulationSection, key,
            $"Natural recovery does not reconcile. Potential={potentialRecovery}, actual={result.ResourceRecovered}, wasted={result.WastedResource}.");

        audit.Require(result.ResourceRecovered <= potentialRecovery + EPSILON,
            SimulationSection, key, "Actual recovery exceeds potential natural recovery.");

        audit.Require(result.WastedResource <= potentialRecovery + EPSILON,
            SimulationSection, key, "Wasted recovery exceeds potential natural recovery.");

        if (profile.RecoveryPerTurn == 0M)
        {
            audit.Require(result.ResourceRecovered == 0M && result.WastedResource == 0M,
                SimulationSection, key,
                "Resource recovery recorded for a zero-recovery combat profile.");
        }

        if (profile.MaxResource == 0M)
        {
            audit.Require(result.OpeningResource == 0M &&
                          result.MinimumResource == 0M &&
                          result.AverageResource == 0M &&
                          result.EndingResource == 0M &&
                          result.ResourceRecovered == 0M &&
                          result.ResourceSpent == 0M,
                SimulationSection, key, "Invalid resource measurements for a zero-capacity combat profile.");

            audit.Require(ApproximatelyEqual(result.WastedResource, potentialRecovery),
                SimulationSection, key,
                "Zero-capacity resource profile did not waste all potential recovery.");
        }
    }

    #endregion

    #region Damage Validation

    private static void ValidateBasicAttackDamage(SeedDataAudit audit, string key, CombatProfile profile,
        ArchetypeSimulationResult result)
    {
        var expectedBasicDamage = profile.BasicAttackDamage * result.BasicAttacks;

        audit.Require(ApproximatelyEqual(expectedBasicDamage, result.BasicAttackDamageDealt),
            SimulationSection, key,
            $"Basic attack damage does not reconcile. Expected={expectedBasicDamage}, observed={result.BasicAttackDamageDealt}.");

        var expectedTotal = result.BasicAttackDamageDealt + result.SkillDamageDealt;

        audit.Require(ApproximatelyEqual(expectedTotal, result.TotalDamage),
            SimulationSection, key,
            $"Total damage does not reconcile. Expected={expectedTotal}, observed={result.TotalDamage}.");

        audit.Require(result.UltimateDamageDealt >= 0M &&
                      result.UltimateDamageDealt <= result.SkillDamageDealt + EPSILON,
            SimulationSection, key, "Invalid ultimate damage attribution.");
    }

    #endregion

    #region Individual Skill Accounting

    private static void ValidateSkillAccounting(SeedDataAudit audit, string key, CombatProfile profile,
        ArchetypeSimulationResult result, IReadOnlyCollection<DamageOption> options, int enemyCount)
    {
        if (result.SkillUsage == null || result.DamageBySkill == null)
        {
            audit.Require(false, SimulationSection, key,
                "Missing individual skill accounting collections.");

            return;
        }

        var optionsById = new Dictionary<int, DamageOption>();

        foreach (var option in options)
        {
            var added = optionsById.TryAdd(option.Skill.Id, option);

            audit.Require(added, SimulationSection, key,
                $"Duplicate modeled damage skill ID: {option.Skill.Id}.");
        }

        long expectedSkillUses = 0;
        long expectedUltimateUses = 0;

        decimal expectedResourceSpent = 0M;
        decimal expectedSkillDamage = 0M;
        decimal expectedUltimateDamage = 0M;

        foreach (var (skillId, count) in result.SkillUsage)
        {
            var skillKey = $"{key}/Skill#{skillId}";

            audit.Require(count >= 0, SimulationSection, skillKey,
                $"Negative skill activation count: {count}.");

            if (count < 0)
                continue;

            if (!optionsById.TryGetValue(skillId, out var option))
            {
                audit.Require(false, SimulationSection, skillKey,
                    "Simulation recorded usage of a skill outside its available damage options.");

                continue;
            }

            var skill = option.Skill;

            var cost = (decimal)skill.Cost;
            var damagePerActivation = option.GetExpectedDamage(enemyCount);

            audit.Require(count == 0 || cost <= profile.MaxResource + EPSILON,
                SimulationSection, skillKey,
                "Simulation activated a skill whose cost exceeds maximum resource.");

            var expectedDamage = damagePerActivation * count;
            var expectedCost = cost * count;

            var hasDamageObservation = result.DamageBySkill.TryGetValue(skillId, out var observedDamage);

            audit.Require(count == 0 || hasDamageObservation, SimulationSection, skillKey,
                "Activated skill is missing damage attribution.");

            audit.Require(ApproximatelyEqual(expectedDamage, observedDamage),
                SimulationSection, skillKey,
                $"Individual skill damage does not reconcile. Activations={count}, expected={expectedDamage}, observed={observedDamage}.");

            checked
            {
                expectedSkillUses += count;
                expectedResourceSpent += expectedCost;
                expectedSkillDamage += expectedDamage;

                if (skill is UltimateSkill)
                {
                    expectedUltimateUses += count;
                    expectedUltimateDamage += expectedDamage;
                }
            }

            ValidateSkillActivationBounds(audit, skillKey, result, (DamageSkill)skill, count);
        }

        ValidateDamageAttributionKeys(audit, key, result, optionsById);

        audit.Require(expectedSkillUses == result.SkillUses, SimulationSection, key,
            $"Skill activation totals do not reconcile. Expected={expectedSkillUses}, observed={result.SkillUses}.");

        audit.Require(expectedUltimateUses == result.UltimateUses, SimulationSection, key,
            $"Ultimate activation totals do not reconcile. Expected={expectedUltimateUses}, observed={result.UltimateUses}.");

        audit.Require(ApproximatelyEqual(expectedResourceSpent, result.ResourceSpent),
            SimulationSection, key,
            $"Skill resource expenditure does not reconcile. Expected={expectedResourceSpent}, observed={result.ResourceSpent}.");

        audit.Require(ApproximatelyEqual(expectedSkillDamage, result.SkillDamageDealt),
            SimulationSection, key,
            $"Skill damage does not reconcile. Expected={expectedSkillDamage}, observed={result.SkillDamageDealt}.");

        audit.Require(ApproximatelyEqual(expectedUltimateDamage, result.UltimateDamageDealt),
            SimulationSection, key,
            $"Ultimate damage does not reconcile. Expected={expectedUltimateDamage}, observed={result.UltimateDamageDealt}.");
    }

    private static void ValidateDamageAttributionKeys(SeedDataAudit audit, string key,
        ArchetypeSimulationResult result, IReadOnlyDictionary<int, DamageOption> options)
    {
        foreach (var (skillId, damage) in result.DamageBySkill)
        {
            var skillKey = $"{key}/Skill#{skillId}";

            audit.Require(options.ContainsKey(skillId), SimulationSection, skillKey,
                "Damage attribution contains a skill outside the available damage options.");

            audit.Require(damage >= 0M, SimulationSection, skillKey,
                "Negative individual skill damage attribution.");

            var activations = result.SkillUsage.GetValueOrDefault(skillId);

            audit.Require(activations > 0 || damage == 0M,
                SimulationSection, skillKey,
                "Individual skill damage recorded without an activation.");
        }

        var attributedDamage = result.DamageBySkill.Values.Sum();

        audit.Require(ApproximatelyEqual(attributedDamage, result.SkillDamageDealt),
            SimulationSection, key,
            $"Individual skill damage attribution does not reconcile. Expected={result.SkillDamageDealt}, observed={attributedDamage}.");
    }

    private static void ValidateSkillActivationBounds(SeedDataAudit audit, string key,
        ArchetypeSimulationResult result, DamageSkill skill, int activations)
    {
        audit.Require(activations <= result.MeasuredTurns,
            SimulationSection, key,
            "Individual skill activation count exceeds measured rounds.");

        if (activations <= 0 || result.MeasuredTurns <= 0)
            return;

        // Conservative upper bound assuming:
        // - the skill may already be ready at the measured horizon's opening;
        // - cooldown advances once at each round end;
        // - only one action may occur per round.
        //
        // This deliberately does not enforce initial ultimate charging,
        // because a sustained warmup may have already charged the ultimate.
        var minimumInterval = Math.Max(1L, skill.Cooldown);

        var maximumActivations = 1L + (result.MeasuredTurns - 1L) / minimumInterval;

        audit.Require(activations <= maximumActivations, SimulationSection, key,
            $"Skill activation count exceeds the cooldown upper bound. Cooldown={skill.Cooldown}, maximum={maximumActivations}, observed={activations}.");
    }

    #endregion

    #region Individual Skill Simulation Validation

    public static void ValidateSoloSimulation(SeedDataAudit audit, string key, CombatProfile profile,
        ArchetypeSimulationResult result, DamageOption option)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (result.SkillUsage == null || result.DamageBySkill == null)
        {
            audit.Require(false, SimulationSection, key,
                "Missing individual skill accounting in solo simulation.");

            return;
        }

        var skillId = option.Skill.Id;

        audit.Require(result.SkillUsage.All(pair => pair.Key == skillId || pair.Value == 0),
            SimulationSection, key,
            "Solo skill simulation activated a different skill.");

        audit.Require(result.DamageBySkill.All(pair => pair.Key == skillId || pair.Value == 0M),
            SimulationSection, key,
            "Solo skill simulation attributed damage to a different skill.");

        var uses = result.GetSkillUses(skillId);

        audit.Require(uses == result.SkillUses, SimulationSection, key,
            "Solo skill activation count does not reconcile.");

        audit.Require(ApproximatelyEqual(result.GetSkillDamage(skillId), result.SkillDamageDealt),
            SimulationSection, key, "Solo skill damage does not reconcile.");

        if (option.Skill.Cost > profile.MaxResource)
        {
            audit.Require(result.SkillUses == 0 &&
                          result.ResourceSpent == 0M &&
                          result.SkillDamageDealt == 0M,
                SimulationSection, key,
                "Unaffordable solo skill was activated.");

            audit.Require(result.BasicAttacks == result.MeasuredTurns,
                SimulationSection, key,
                "Unaffordable solo skill did not fall back to basic attacks.");

            var expectedDamage = profile.BasicAttackDamage * result.MeasuredTurns;

            audit.Require(ApproximatelyEqual(expectedDamage, result.TotalDamage),
                SimulationSection, key,
                "Unaffordable solo skill simulation does not reconcile with the basic attack benchmark.");
        }

        // Greedy should never select an action producing less immediate damage
        // than the available basic attack.
        var basicBenchmark = profile.BasicAttackDamage * result.MeasuredTurns;

        audit.Require(result.TotalDamage + EPSILON >= basicBenchmark,
            SimulationSection, key,
            "Greedy solo skill rotation produced less damage than basic attacks alone.");
    }

    #endregion

    #region Rotation Comparison Validation

    public static void ValidateRotationComparison(SeedDataAudit audit, string key,
        IReadOnlyDictionary<RotationStrategy, ArchetypeSimulationResult> results, int duration)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(results);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(duration);

        foreach (var strategy in Strategies)
        {
            audit.Require(results.ContainsKey(strategy), SimulationSection, key,
                $"Missing rotation result for {strategy}.");
        }

        foreach (var (strategy, result) in results)
        {
            audit.Require(result.MeasuredTurns == duration,
                SimulationSection, $"{key}/{strategy}",
                "Rotation comparison contains inconsistent measured durations.");
        }

        if (!results.TryGetValue(RotationStrategy.Greedy, out var greedy) ||
            !results.TryGetValue(RotationStrategy.BurstDamage, out var burst))
        {
            return;
        }

        // The reported BurstDamage result is the better of the beam plan
        // and the already validated Greedy benchmark.
        audit.Require(burst.TotalDamage + EPSILON >= greedy.TotalDamage,
            SimulationSection, key,
            "Reported BurstDamage result is below the Greedy benchmark after fallback.");
    }

    #endregion

    #region Decimal Comparison Helpers

    private static bool ApproximatelyEqual(decimal expected, decimal observed)
        => Math.Abs(expected - observed) <= EPSILON;

    #endregion
}