using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticThreatAssessmentHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticDamagePreviewHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticCombatDecisionHelper
{
    public const int ImmediateBreakRiskDurability = 3;
    public const int PreventiveWeaponRepairThreshold = 25;
    public const int PreventiveArmorRepairThreshold = 30;

    private readonly record struct DamageCandidate(
        DamageSkill Skill,
        decimal Damage,
        decimal Remaining,
        bool FinishesEncounter);

    public static bool UseSupply(Player p, CombatPolicy policy, CombatEnduranceStats s, bool maintenanceAware = false)
    {
        if (policy == CombatPolicy.BasicOnly) return false;

        var supplies = p.Inventory.Items.OfType<Consumable>().Where(c => c is { Durability: > 0, Power: > 0 }).ToList();

        Consumable? Pick(ConsumableType type) => supplies.Where(c => c.ConsumableType == type)
            .OrderByDescending(c => c.Power).FirstOrDefault();

        var missingHealth = p.MaxHealth - p.CurrentHealth;

        var heal = supplies.Where(c => c.ConsumableType == ConsumableType.Health)
            .OrderByDescending(c => Math.Min(c.Power, missingHealth))
            .ThenBy(c => c.Power)
            .FirstOrDefault();

        if (heal != null && missingHealth > 0 &&
            (missingHealth >= heal.Power || p.CurrentHealth <= p.MaxHealth * 0.50M))
        {
            RestoreHealth(p, heal, s);
            return true;
        }

        if (TryRepair(p, supplies, s, maintenanceAware)) return true;

        var resource = Pick(ConsumableType.Resource);

        if (policy == CombatPolicy.Skills && resource != null &&
            p.Archetype.CurrentResource < p.Archetype.MaxResource * 0.25M)
        {
            RestoreResource(p, resource, s);
            return true;
        }

        return false;
    }

    public static bool UseSkill(Player p, List<Monster> targets, CombatSkillHelper helper, CombatEnduranceStats s,
        out bool followUp, Action<Skill>? onSkillActivated = null)
    {
        using var profileSkillDecision = DiagnosticProfiler.Measure(ProfileArea.SkillDecision);
        followUp = false;

        var available = helper.GetAvailableSkills(p).UsableSkills;

        RecordUnaffordableSkills(p, s);

        var target = targets[0];
        var basicDamage = Math.Min(target.CurrentHealth, EstimateBasicAttackDamage(p, target));

        var skills = available.Where(k => k is not SupportSkill { StatAffected: StatType.Health } support ||
                                          (support.TargetType == TargetType.Self &&
                                           p.CurrentHealth <= p.MaxHealth * 0.75M))
            .OrderByDescending(k => k is SupportSkill { StatAffected: StatType.Health })
            .ThenByDescending(k => k is UltimateSkill)
            .ThenByDescending(k => k is SupportSkill)
            .ThenByDescending(k => k is DamageSkill damage ? EstimateSkillDamage(p, damage, targets) : k.Power);

        foreach (var skill in skills)
        {
            if (skill is DamageSkill damage && EstimateSkillDamage(p, damage, targets) <= basicDamage)
            {
                s.InferiorSkillsSkipped++;
                continue;
            }

            if (TryActivateSkill(p, targets, skill, s, out followUp, onSkillActivated)) return true;
        }

        return false;
    }

    private static bool TryActivateSkill(Player p, List<Monster> targets, Skill skill, CombatEnduranceStats s,
        out bool followUp, Action<Skill>? onSkillActivated = null)
    {
        followUp = false;

        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(s);

        if (targets.Count == 0)
            return false;

        var healthBefore = p.CurrentHealth;
        var resourceBefore = p.Archetype.CurrentResource;
        var elapsedBefore = skill.ElapsedTime;

        SkillResolutionResult result;

        try
        {
            result = skill.TargetType switch
            {
                TargetType.Self => skill.Activate(p),
                TargetType.SingleEnemy => skill.Activate(p, singleEnemy: targets[0]),
                TargetType.AllEnemies => skill.Activate(p, multipleEnemies: targets.Cast<ITargetable>().ToList()),
                _ => throw new InvalidOperationException("Unsupported skill target.")
            };
        }
        catch (InvalidTargetException) when (skill is SupportSkill)
        {
            if (p.Archetype.CurrentResource != resourceBefore ||
                skill.ElapsedTime != elapsedBefore ||
                p.CurrentHealth != healthBefore)
            {
                throw new InvalidOperationException(
                    $"{skill.Name}: rejected support activation changed player combat state.");
            }

            return false;
        }

        ValidateSkillActivation(p, skill, result, resourceBefore);

        RecordSkillDamage(result, s);
        RecordSkillHealing(p, healthBefore, result, s);

        s.Skills = checked(s.Skills + 1);

        if (skill is UltimateSkill)
            s.Ultimates = checked(s.Ultimates + 1);

        followUp = skill.SkillCategory == SkillCategory.Support;
        onSkillActivated?.Invoke(skill);

        return true;
    }

    private static void RecordSkillHealing(Player player, int healthBefore, SkillResolutionResult result,
        CombatEnduranceStats stats)
    {
        var healingResults = result.SupportResults
            .Where(support => support.IsHealing && ReferenceEquals(support.Target, player))
            .ToArray();

        var actualRestored = (long)player.CurrentHealth - healthBefore;

        if (actualRestored < 0)
            throw new InvalidOperationException("Player lost health during skill healing resolution.");

        long recordedRestored = 0;

        foreach (var support in healingResults)
        {
            if (support.Healing is not { } healing)
                throw new InvalidOperationException("Healing support result is missing its healing calculation.");

            if (healing.Requested < 0M ||
                healing.PreventedByEffects < 0M ||
                healing.Overhealing < 0M ||
                healing.Restored < 0)
            {
                throw new InvalidOperationException("Negative skill healing observation.");
            }

            if (healing.PreventedByEffects + healing.Overhealing > healing.Requested)
                throw new InvalidOperationException("Skill healing waste exceeds requested power.");

            if (Math.Abs(healing.RoundingAdjustment) > 0.5M)
                throw new InvalidOperationException("Invalid skill healing rounding adjustment.");

            var expectedRestoration = healing.Requested -
                                      healing.PreventedByEffects -
                                      healing.Overhealing +
                                      healing.RoundingAdjustment;

            if (expectedRestoration != healing.Restored)
                throw new InvalidOperationException("Skill healing conservation failed.");

            if (support.AppliedPower != healing.Restored)
                throw new InvalidOperationException("Applied skill healing does not match the healing calculation.");

            recordedRestored = checked(recordedRestored + healing.Restored);
        }

        if (recordedRestored != actualRestored)
            throw new InvalidOperationException(
                "Actual player skill healing does not reconcile with support resolution results.");

        foreach (var support in healingResults)
        {
            var healing = support.Healing!.Value;

            stats.RecordSkillHealing(healing.Restored, healing.Requested, healing.PreventedByEffects,
                healing.Overhealing, healing.RoundingAdjustment);
        }
    }

    // True means the turn decision is handled, including an explicit basic-only request (followUp=true)
    // or a weaponless wait (followUp=false). False permits the simulator's fallback.
    // The simulator must pass the actual frozen schedule after start-of-turn DoT when available.
    public static bool TryUseThreatAwareAction(Player p, List<Monster> targets, CombatSkillHelper helper, CombatPolicy policy, CombatEnduranceStats s, out bool followUp, bool maintenanceAware = false, ThreatTimeline? timeline = null, Action<Skill>? onSkillActivated = null, ThreatAssessment? initialThreat = null)
    {
        followUp = false;

        if (policy == CombatPolicy.BasicOnly) return false;
        if (targets.Count == 0 || p.CurrentHealth <= 0) return false;

        using var profileThreatAwareDecision = DiagnosticProfiler.Measure(ProfileArea.ThreatAwareDecision);
        DiagnosticProfiler.Add(ProfileCount.ThreatDecisionsEvaluated);

        var available = policy == CombatPolicy.Skills
            ? helper.GetAvailableSkills(p).UsableSkills.ToList()
            : new List<Skill>();

        if (policy == CombatPolicy.Skills)
            RecordUnaffordableSkills(p, s);

        var supplies = p.Inventory.Items.OfType<Consumable>().Where(c => c is { Durability: > 0, Power: > 0 }).ToList();

        ThreatAssessment Forecast(decimal defense = 0M, decimal resistance = 0M) => timeline == null
            ? Assess(p, targets, defense, resistance)
            : AssessAtPlayerAction(p, targets, timeline, defense, resistance);

        var threat = initialThreat ?? Forecast();

        if (initialThreat.HasValue)
            DiagnosticProfiler.Add(ProfileCount.ThreatActionAssessmentsReused);
        var target = targets[0];
        var weapon = GetEquippedWeapon(p);
        var basicDamage = weapon == null ? 0M : Math.Min(target.CurrentHealth, EstimateBasicAttackDamage(p, target));
        var backup = GetBackupWeapon(p);
        var endangeredWeapon = weapon != null && weapon.Durability <= ImmediateBreakRiskDurability && backup == null;
        var emergency = threat.IsDangerous(p) || p.CurrentHealth < threat.DesiredHealth;

        // Counterfactual removals assume hits land.
// Do not treat them as guaranteed survival.
        static bool FinalPhase(Monster m) => m is not BossMonster boss || boss.CurrentPhase == MAXIMUM_PHASES;

        decimal RemainingThreat(Dictionary<Monster, decimal>? defeated)
        {
            if (defeated == null || defeated.Count == 0)
            {
                DiagnosticProfiler.Add(ProfileCount.ThreatConditionalForecastsAvoided);
                return threat.IncomingDamage;
            }

            using var profile = DiagnosticProfiler.Measure(ProfileArea.ThreatConditionalForecast);
            DiagnosticProfiler.Add(ProfileCount.ThreatConditionalForecastsComputed);

            if (timeline != null)
                return AssessAfterDamage(p, targets, timeline, defeated).IncomingDamage;

            // Without a frozen schedule, retain a full-round estimate.
            var remaining = new List<Monster>(targets.Count - defeated.Count);

            foreach (var monster in targets)
            {
                if (!defeated.ContainsKey(monster))
                    remaining.Add(monster);
            }

            return Assess(p, remaining).IncomingDamage;
        }

        var basicRemaining = threat.IncomingDamage;

        if (basicDamage > 0M)
        {
            if (basicDamage >= target.CurrentHealth && FinalPhase(target))
            {
                var defeated = new Dictionary<Monster, decimal>(ReferenceEqualityComparer.Instance)
                {
                    [target] = basicDamage
                };

                basicRemaining = RemainingThreat(defeated);
            }
            else
            {
                DiagnosticProfiler.Add(ProfileCount.ThreatConditionalForecastsAvoided);
            }
        }

        var damageSkills = new List<DamageCandidate>();

using (DiagnosticProfiler.Measure(ProfileArea.ThreatDamageCandidateEvaluation))
{
    foreach (var candidate in available)
    {
        if (candidate is not DamageSkill skill || skill is BossSkill)
            continue;

        if (skill.TargetType is not (TargetType.SingleEnemy or TargetType.AllEnemies))
            continue;

        DiagnosticProfiler.Add(ProfileCount.ThreatDamageCandidatesEvaluated);

        var attack = skill.CreateAttackDamage(p);

        if (attack.StandardDamage <= 0M)
            continue;

        var allEnemies = skill.TargetType == TargetType.AllEnemies;
        var selectedCount = allEnemies ? targets.Count : 1;

        decimal damage = 0M;
        Dictionary<Monster, decimal>? defeated = null;

        var finishesEncounter = targets.Count == 1 || allEnemies;

        for (var i = 0; i < selectedCount; i++)
        {
            var monster = targets[i];
            var preview = PreviewSkillDamage(attack, monster);
            var resolvedDamage = preview.FinalTotal;

            if (monster.CurrentHealth > 0)
                damage += EstimateEffectiveDamage(preview, monster.CurrentHealth);

            var finalDefeat = FinalPhase(monster) && resolvedDamage >= monster.CurrentHealth;

            if (!finalDefeat)
            {
                finishesEncounter = false;
                continue;
            }

            if (monster.CurrentHealth <= 0)
                continue;

            defeated ??= new Dictionary<Monster, decimal>(ReferenceEqualityComparer.Instance);
            defeated.Add(monster, resolvedDamage);
        }

        if (damage <= 0M)
            continue;

        var remaining = RemainingThreat(defeated);

        damageSkills.Add(new DamageCandidate(skill, damage, remaining, finishesEncounter));
    }

    // Preserve stable ordering for candidates with identical damage and cost.
    if (damageSkills.Count > 1)
    {
        damageSkills = damageSkills.OrderByDescending(k => k.Damage)
            .ThenBy(k => k.Skill.Cost)
            .ToList();
    }
}

// Retain the historical inferior-preview observation only for candidates excluded from
// ordinary damage selection; lower damage can still be useful for threat removal or wear avoidance.
        foreach (var candidate in damageSkills)
        {
            if (candidate.Damage <= basicDamage && !endangeredWeapon && candidate.Remaining >= basicRemaining)
                s.InferiorSkillsSkipped++;
        }

        bool BasicFinishes() => weapon != null && targets.Count == 1 && FinalPhase(target) &&
                                basicDamage >= target.CurrentHealth;

        var lethal = damageSkills.FirstOrDefault(k => k.FinishesEncounter);

        // A deliberate basic attack must not fall through to an unrelated consumable choice.
        if (!emergency)
        {
            if (lethal.Skill != null && (weapon == null || endangeredWeapon) &&
                TryActivateThreatAwareSkill(p, targets, lethal.Skill, s, out followUp, onSkillActivated)) return true;
            if (weapon != null && (BasicFinishes() || lethal.Skill != null) &&
                TryRepair(p, supplies, s, maintenanceAware, threat))
            {
                followUp = GetEquippedWeapon(p) != null;
                return true;
            }

            if (BasicFinishes())
            {
                followUp = true;
                return true;
            }

            if (lethal.Skill != null &&
                TryActivateThreatAwareSkill(p, targets, lethal.Skill, s, out followUp, onSkillActivated)) return true;
        }

        var heals = DiagnosticHealingDecisionHelper.GetOptions(p, supplies, available, threat);
        var defenses = new List<(SupportSkill Skill, decimal Prevention)>();

        using (DiagnosticProfiler.Measure(ProfileArea.ThreatDefenseCandidateEvaluation))
        {
            foreach (var candidate in available)
            {
                if (candidate is not SupportSkill skill)
                    continue;

                if (skill is not
                    {
                        TargetType: TargetType.Self,
                        SupportEffect: SupportEffectType.Boost,
                        StatAffected: StatType.Defense or StatType.Resistance
                    })
                    continue;

                if (p.ActiveEffectManager.HasEffectFromSkill(skill))
                    continue;

                DiagnosticProfiler.Add(ProfileCount.ThreatDefenseCandidatesEvaluated);

                var power = skill.CalculateApplicableSupportPower(p, p);

                if (power <= 0M)
                    continue;

                var defense = skill.StatAffected == StatType.Defense ? power : 0M;
                var resistance = skill.StatAffected == StatType.Resistance ? power : 0M;

                var prevention = threat.IncomingDamage - Forecast(defense, resistance).IncomingDamage;

                if (prevention > 0M)
                    defenses.Add((skill, prevention));
            }

            if (defenses.Count > 1)
            {
                defenses =
                [
                    .. defenses.OrderByDescending(k => k.Prevention)
                        .ThenBy(k => k.Skill.Cost)
                ];
            }
        }
        
        if (emergency)
        {
            // Prefer restoration or mitigation that survives the hit envelope before relying on a dodgeable kill.
            foreach (var heal in heals.Where(h => threat.CanSurviveWithRestoration(p, h.Healing.Restored)))
                if (TryHealing(p, targets, heal, s, out followUp, onSkillActivated))
                    return true;
            foreach (var defense in defenses.Where(d => threat.IncomingDamage - d.Prevention < p.CurrentHealth))
                if (TryActivateThreatAwareSkill(p, targets, defense.Skill, s, out followUp, onSkillActivated))
                    return true;

            // A partial group kill may prevent enough incoming damage even when it cannot finish combat.
            // Preserve the existing weapon if a damage skill is equally effective and does not wear it.
            foreach (var candidate in damageSkills
                         .Where(k => k.Remaining < p.CurrentHealth && k.Remaining < threat.IncomingDamage)
                         .OrderBy(k => k.Remaining).ThenByDescending(k => k.Damage))
                if (TryActivateThreatAwareSkill(p, targets, candidate.Skill, s, out followUp, onSkillActivated))
                    return true;
            if (basicDamage > 0M && basicRemaining < p.CurrentHealth && basicRemaining < threat.IncomingDamage)
            {
                // Repair + follow-up has the same conditional offensive prevention as the basic alone.
                if (maintenanceAware && endangeredWeapon)
                    TryMaintenanceRepair(p, supplies, s, false, threat, weaponOnly: true);
                followUp = true;
                return true;
            }

            // No action is forecast to survive the entire envelope. Prefer the largest immediate
            // HP margin from reliable healing/mitigation over an uncalibrated conditional kill.
            var bestHeal = heals.OrderByDescending(h => h.Healing.Restored).FirstOrDefault();
            var bestDefense = defenses.FirstOrDefault();
            if (bestDefense.Skill != null && bestDefense.Prevention > (bestHeal?.Healing.Restored ?? 0) &&
                TryActivateThreatAwareSkill(p, targets, bestDefense.Skill, s, out followUp, onSkillActivated))
                return true;
            foreach (var heal in heals.OrderByDescending(h => h.Healing.Restored))
                if (TryHealing(p, targets, heal, s, out followUp, onSkillActivated))
                    return true;
            foreach (var defense in defenses)
                if (TryActivateThreatAwareSkill(p, targets, defense.Skill, s, out followUp, onSkillActivated))
                    return true;

            // Repair is not categorically forbidden in emergencies: if no useful heal/defense or
            // stronger offensive action was selected, preserve imminent equipment coverage.
            // Repair does not itself increase HP or mitigation; this is a wear-risk heuristic.
            var bestOffense = damageSkills.OrderBy(k => k.Remaining).ThenByDescending(k => k.Damage).FirstOrDefault();
            if (bestOffense.Skill != null && (bestOffense.Remaining < basicRemaining ||
                                              bestOffense.Damage >= basicDamage && endangeredWeapon))
                if (TryActivateThreatAwareSkill(p, targets, bestOffense.Skill, s, out followUp, onSkillActivated))
                    return true;
            if (maintenanceAware && TryMaintenanceRepair(p, supplies, s, false, threat, imminentOnly: true))
            {
                followUp = GetEquippedWeapon(p) != null;
                return true;
            }
        }
        else
        {
            // Avoid consuming the final durability on a routine heal follow-up when a timely repair is possible.
            if (maintenanceAware && endangeredWeapon &&
                TryMaintenanceRepair(p, supplies, s, false, threat, weaponOnly: true))
            {
                followUp = true;
                return true;
            }

            // Weaponless damage skills are the only immediate offensive path; don't prefer routine healing to them.
            if (weapon == null)
                foreach (var candidate in damageSkills)
                    if (TryActivateThreatAwareSkill(p, targets, candidate.Skill, s, out followUp, onSkillActivated))
                        return true;
            foreach (var heal in heals)
                if (TryHealing(p, targets, heal, s, out followUp, onSkillActivated))
                    return true;
            if (TryRepair(p, supplies, s, maintenanceAware, threat))
            {
                followUp = GetEquippedWeapon(p) != null;
                return true;
            }
        }

        // A resource charge is worthwhile only if natural recovery will not fund a useful ready damage skill.
        if (!emergency && policy == CombatPolicy.Skills && !damageSkills.Any(k => k.Damage > basicDamage))
        {
            var current = p.Archetype.CurrentResource;
            var missing = p.Archetype.MaxResource - current;

            DamageSkill? waiting = null;

            var resourceAfterRecovery = (long)current + p.Archetype.RecoveryRate;

            foreach (var candidate in p.Archetype.Skills)
            {
                if (candidate is not DamageSkill skill || skill is BossSkill)
                    continue;

                if (!Eligible(p, skill) || !IsSkillReady(skill))
                    continue;

                if (skill.TargetType is not (TargetType.SingleEnemy or TargetType.AllEnemies))
                    continue;

                if (!IsAffordable(p, skill, maximumResource: true) || skill.Cost <= resourceAfterRecovery)
                    continue;

                var attack = skill.CreateAttackDamage(p);

                if (attack.StandardDamage <= 0M)
                    continue;

                var damage = 0M;
                var allEnemies = skill.TargetType == TargetType.AllEnemies;

                foreach (var monster in targets)
                {
                    if (monster.CurrentHealth <= 0)
                        continue;

                    damage += EstimateEffectiveDamage(PreviewSkillDamage(attack, monster), monster.CurrentHealth);

                    if (!allEnemies)
                        break;
                }

                if (damage <= basicDamage)
                    continue;

                if (waiting == null || skill.Cost < waiting.Cost)
                    waiting = skill;
            }

            if (waiting != null)
            {
                var resource = PickRestoration(supplies, ConsumableType.Resource, missing, waiting.Cost - current);

                if (resource != null)
                {
                    RestoreResource(p, resource, s);

                    followUp = GetEquippedWeapon(p) != null;
                    return true;
                }
            }
        }

        // Favor immediate damage; use defensive support when there is no better offensive option.
        foreach (var candidate in damageSkills.Where(k => k.Damage > basicDamage || endangeredWeapon || weapon == null))
            if (TryActivateThreatAwareSkill(p, targets, candidate.Skill, s, out followUp, onSkillActivated))
                return true;

        foreach (var defense in defenses)
            if (threat.IncomingDamage >= Math.Max(1M, p.MaxHealth * 0.25M) &&
                TryActivateThreatAwareSkill(p, targets, defense.Skill, s, out followUp, onSkillActivated))
                return true;

        if (emergency && weapon != null && basicDamage > 0M)
        {
            followUp = true;
            return true;
        }

        // Offensive self buffs have value only when a weapon can actually deliver the follow-up.
        if (basicDamage > 0M && weapon != null)
        {
            var buffs = new List<(SupportSkill Skill, decimal Power)>();

            foreach (var candidate in available)
            {
                if (candidate is not SupportSkill skill)
                    continue;

                if (skill.TargetType != TargetType.Self ||
                    skill.SupportEffect != SupportEffectType.Boost)
                    continue;

                if (p.ActiveEffectManager.HasEffectFromSkill(skill))
                    continue;

                var weight = GetOffensiveBuffWeight(
                    p.Archetype.ArchetypeType,
                    weapon.DamageType,
                    skill.StatAffected);

                if (weight <= 0M)
                    continue;

                var power = skill.CalculateApplicableSupportPower(p, p) * weight;

                if (power > 0M)
                    buffs.Add((skill, power));
            }

            foreach (var buff in buffs.OrderByDescending(k => k.Power).ThenBy(k => k.Skill.Cost))
            {
                if (TryActivateThreatAwareSkill(p, targets, buff.Skill, s, out followUp, onSkillActivated))
                    return true;
            }
        }

        // Retain relevant enemy debuffs as a fallback, rather than excluding an archetype's toolkit.
// This is a relevance heuristic; it does not forecast future turns or exact debuff damage.
        var debuffs = new List<(SupportSkill Skill, decimal Power)>();

        var damageUsesMartial = weapon != null && UsesDamageType(weapon.DamageType, DamageType.Martial);
        var damageUsesMagical = weapon != null && UsesDamageType(weapon.DamageType, DamageType.Magical);

        foreach (var candidate in damageSkills)
        {
            damageUsesMartial |= UsesDamageType(candidate.Skill.DamageType, DamageType.Martial);
            damageUsesMagical |= UsesDamageType(candidate.Skill.DamageType, DamageType.Magical);
        }

        foreach (var candidate in available)
        {
            if (candidate is not SupportSkill skill)
                continue;

            if (skill.SupportEffect != SupportEffectType.Reduce ||
                skill.TargetType is not (TargetType.SingleEnemy or TargetType.AllEnemies))
                continue;

            var selectedCount = skill.TargetType == TargetType.AllEnemies ? targets.Count : 1;

            decimal power = 0M;

            for (var i = 0; i < selectedCount; i++)
            {
                var monster = targets[i];

                if (monster.ActiveEffectManager.HasEffectFromSkill(skill))
                    continue;

                if (monster.GetStat(skill.StatAffected) <= 0M)
                    continue;

                if (!RelevantDebuff(skill, monster, damageUsesMartial, damageUsesMagical))
                    continue;

                power += skill.CalculateApplicableSupportPower(p, monster);
            }

            if (power > 0M)
                debuffs.Add((skill, power));
        }

        foreach (var debuff in debuffs.OrderByDescending(k => k.Power).ThenBy(k => k.Skill.Cost))
        {
            if (TryActivateThreatAwareSkill(p, targets, debuff.Skill, s, out followUp, onSkillActivated))
                return true;
        }

        if (!emergency && weapon != null)
            TryPreventativeConsumable(p, policy, s, maintenanceAware, effectAwareHealing: true, threat: threat);
        // No available damage skill or weapon: wait for recovery/cooldowns, not a known invalid basic.
        // The simulator owns the five-round termination and counts weaponless turns independently.
        followUp = GetEquippedWeapon(p) != null;
        return true;
    }

    private static bool TryActivateThreatAwareSkill(Player p, List<Monster> targets, Skill skill,
        CombatEnduranceStats s, out bool followUp, Action<Skill>? onSkillActivated = null)
    {
        if (!TryActivateSkill(p, targets, skill, s, out followUp, onSkillActivated)) return false;
        followUp = followUp && GetEquippedWeapon(p) != null;
        return true;
    }

    private static bool UsesDamageType(DamageType type, DamageType requested)
    {
        return type == requested || type == DamageType.Hybrid;
    }

    private static bool MonsterUsesDamageType(Monster monster, DamageType requested)
    {
        if (UsesDamageType(monster.DamageType, requested))
            return true;

        foreach (var candidate in monster.Skills)
        {
            if (candidate is DamageSkill skill && UsesDamageType(skill.DamageType, requested))
                return true;
        }

        return false;
    }

    private static bool RelevantDebuff(SupportSkill skill, Monster monster, bool damageUsesMartial, bool damageUsesMagical)
    {
        return skill.StatAffected switch
        {
            StatType.Attack => MonsterUsesDamageType(monster, DamageType.Martial),
            StatType.Magic => MonsterUsesDamageType(monster, DamageType.Magical),
            StatType.Defense => damageUsesMartial,
            StatType.Resistance => damageUsesMagical,
            _ => false
        };
    }

    private static bool TryHealing(Player p, List<Monster> targets,
        DiagnosticHealingDecisionHelper.HealingOption option, CombatEnduranceStats s, out bool followUp,
        Action<Skill>? onSkillActivated = null)
    {
        if (option.Skill != null)
            return TryActivateThreatAwareSkill(p, targets, option.Skill, s, out followUp, onSkillActivated);

        followUp = false;

        if (targets.Count == 0)
            return false;

        if (option.Consumable is not { Durability: > 0, Power: > 0 } potion ||
            DiagnosticHealingDecisionHelper.PreviewConsumable(p, potion).Restored <= 0) return false;

        RestoreHealth(p, potion, s);

        followUp = GetEquippedWeapon(p) != null;
        return true;
    }

    public static bool TryPreventativeConsumable(Player p, CombatPolicy policy, CombatEnduranceStats s,
        bool maintenanceAware = false, bool effectAwareHealing = false, ThreatAssessment? threat = null)
    {
        if (policy == CombatPolicy.BasicOnly) return false;

        if (maintenanceAware)
        {
            if (TryMaintenanceRepair(p, GetRepairSupplies(p), s, allowPreventive: false, threat: threat)) return true;

            if (TryPreventiveHealing(p, s, effectAwareHealing)) return true;

            return TryMaintenanceRepair(p, GetRepairSupplies(p), s, allowPreventive: true, threat: threat);
        }

        var weapon = GetEquippedWeapon(p);

        // Prioritize preventative weapon repair.
        if (weapon != null && weapon.Durability > 0)
        {
            var missingDurability = Item.MAX_DURABILITY - weapon.Durability;

            var repair = p.Inventory.Items.OfType<Consumable>()
                .Where(c => c is { ConsumableType: ConsumableType.Durability, Durability: > 0, Power: > 0 } &&
                            missingDurability >= c.Power * 2L)
                .OrderByDescending(c => c.Power)
                .ThenBy(c => c.Durability)
                .FirstOrDefault();

            if (repair != null)
            {
                RestoreDurability(weapon, repair, s);
                return true;
            }
        }

        return TryPreventiveHealing(p, s, effectAwareHealing);
    }

    // The main decision now handles deliberate basic attacks itself. Keep this fallback
    // for existing callers, and never insert discretionary supplies in an emergency.
    public static bool TryThreatAwareFallbackConsumable(Player p, List<Monster> targets, CombatPolicy policy,
        CombatEnduranceStats s, bool maintenanceAware = false, ThreatTimeline? timeline = null)
    {
        if (policy == CombatPolicy.BasicOnly || targets.Count == 0 || p.CurrentHealth <= 0) return false;

        var threat = timeline == null ? Assess(p, targets) : AssessAtPlayerAction(p, targets, timeline);
        if (threat.IsDangerous(p) || p.CurrentHealth < threat.DesiredHealth) return false;

        return TryPreventativeConsumable(p, policy, s, maintenanceAware, effectAwareHealing: true, threat: threat);
    }

    private static bool TryPreventiveHealing(Player p, CombatEnduranceStats s, bool effectAwareHealing = false)
    {
        if (effectAwareHealing)
        {
            var option = DiagnosticHealingDecisionHelper.GetBestPreventiveConsumableOption(p, p.Inventory.Items.OfType<Consumable>());
            if (option?.Consumable == null) return false;
            RestoreHealth(p, option.Consumable, s);
            return true;
        }

        var missingHealth = p.MaxHealth - p.CurrentHealth;

        if (missingHealth <= 0) return false;

        var potion = p.Inventory.Items.OfType<Consumable>()
            .Where(c => c.ConsumableType == ConsumableType.Health &&
                        c.Durability > 0 && c.Power > 0 &&
                        missingHealth >= c.Power * 2L)
            .OrderByDescending(c => c.Power)
            .ThenBy(c => c.Durability)
            .FirstOrDefault();

        if (potion == null) return false;

        RestoreHealth(p, potion, s);

        return true;
    }

    private static bool TryRepair(Player p, List<Consumable> supplies, CombatEnduranceStats s, bool maintenanceAware,
        ThreatAssessment? threat = null)
    {
        if (maintenanceAware) return TryMaintenanceRepair(p, supplies, s, allowPreventive: false, threat: threat);

        var damaged = p.Equipment.OfType<Item>()
            .Where(i => (i is Weapon or Armor) && i.Durability > 0 && i.Durability <= s.RepairThreshold)
            .OrderBy(i => i is Weapon ? 0 : 1)
            .ThenBy(i => i.Durability)
            .FirstOrDefault();

        if (damaged == null) return false;

        var repair = PickRestoration(supplies, ConsumableType.Durability, Item.MAX_DURABILITY - damaged.Durability);

        if (repair == null) return false;

        RestoreDurability(damaged, repair, s);

        return true;
    }

    private static bool TryMaintenanceRepair(Player p, IEnumerable<Consumable> supplies, CombatEnduranceStats s,
        bool allowPreventive, ThreatAssessment? threat = null, bool weaponOnly = false, bool imminentOnly = false)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ThreatMaintenanceEvaluation);

        var threshold = s.RepairThreshold;
        if (threshold <= 0 || threshold >= Item.MAX_DURABILITY)
            throw new ArgumentOutOfRangeException(nameof(s.RepairThreshold));

        var immediateThreshold = Math.Min(ImmediateBreakRiskDurability, threshold);
        var repairs = supplies
            .Where(c => c is { ConsumableType: ConsumableType.Durability, Durability: > 0, Power: > 0 }).ToList();
        if (repairs.Count == 0) return false;

        var backup = GetBackupWeapon(p);
        var armorExposure = threat?.PotentialArmorWear ?? 0;

        bool Critical(Item item) => item.Durability <= threshold ||
                                    threat.HasValue && item is Armor && item.Durability <= armorExposure;

        int RepairPriority(Item item)
        {
            if (!threat.HasValue)
                return item.Durability <= immediateThreshold ? 0 : item.Durability <= threshold ? 1 : 2;
            // PotentialArmorWear is a total exposure upper bound, not a per-slot forecast.
            if (item is Weapon && backup == null && item.Durability <= immediateThreshold) return 0;
            if (item is Armor && item.Durability <= armorExposure && threat.Value.IsDangerous(p)) return 1;
            if (item is Weapon && backup == null && Critical(item)) return 2;
            if (item.Durability <= immediateThreshold) return 3;
            return Critical(item) ? 4 : 5;
        }

        var equipment = p.Equipment.OfType<Item>()
            .Where(i => i.Durability > 0 && i.Durability < Item.MAX_DURABILITY && i.RequiredLevel <= p.Level)
            .Where(i => i is Armor && !weaponOnly || i is Weapon weapon && Compatible(p, weapon))
            .Where(i => allowPreventive || Critical(i))
            .Where(i => !imminentOnly || (i is Weapon && backup == null && i.Durability <= immediateThreshold) ||
                        (i is Armor && i.Durability <= armorExposure))
            .OrderBy(RepairPriority)
            .ThenBy(i => i.Durability <= immediateThreshold ? (i is Weapon ? 0 : 1) : (i is Armor ? 0 : 1))
            .ThenBy(i => i.Durability).ToList();

        foreach (var item in equipment)
        {
            var missing = Item.MAX_DURABILITY - item.Durability;
            var critical = item.Durability <= threshold;

            // Critical items may need a charge even when some restoration is wasted.
            // Preventive repairs require a meaningful deficit and no wasted power.
            var preventiveThreshold = item is Weapon
                ? PreventiveWeaponRepairThreshold
                : PreventiveArmorRepairThreshold;

            if (!Critical(item) && item.Durability > preventiveThreshold) continue;

            Consumable? repair = null;
            var bestRepairPower = 0;
            var requiresCriticalRepair = Critical(item);

            foreach (var supply in repairs)
            {
                var effectivePower = EffectiveRepairPower(item, supply);

                if (effectivePower <= 0)
                    continue;

                if (!requiresCriticalRepair && missing < 2L * supply.Power)
                    continue;

                if (repair != null)
                {
                    if (effectivePower != bestRepairPower)
                    {
                        if (effectivePower < bestRepairPower)
                            continue;
                    }
                    else if (supply.Power != repair.Power)
                    {
                        if (supply.Power > repair.Power)
                            continue;
                    }
                    else if (supply.Durability >= repair.Durability)
                    {
                        continue;
                    }
                }

                repair = supply;
                bestRepairPower = effectivePower;
            }

            if (repair == null) continue;

            var result = RestoreDurability(item, repair, s);
            if (item is Weapon)
            {
                if (critical) s.CriticalWeaponRepairUses += result.ChargesConsumed;
                else s.PreventiveWeaponRepairUses += result.ChargesConsumed;
            }
            else
            {
                if (critical) s.CriticalArmorRepairUses += result.ChargesConsumed;
                else s.PreventiveArmorRepairUses += result.ChargesConsumed;
            }

            return true;
        }

        return false;
    }

    private static Consumable? PickRestoration(IEnumerable<Consumable> supplies, ConsumableType type, int missing, int minimum = 1)
    {
        Consumable? best = null;
        var bestRestoration = 0;

        foreach (var supply in supplies)
        {
            if (supply.ConsumableType != type)
                continue;

            var restoration = Math.Min(supply.Power, missing);

            if (restoration < minimum)
                continue;

            if (best != null &&
                (restoration < bestRestoration ||
                 (restoration == bestRestoration && supply.Power >= best.Power)))
                continue;

            best = supply;
            bestRestoration = restoration;
        }

        return best;
    }

    private static void RecordUnaffordableSkills(Player player, CombatEnduranceStats stats)
    {
        var unaffordable = player.Archetype.Skills.Count(skill =>
            Eligible(player, skill) &&
            IsSkillReady(skill) &&
            !IsAffordable(player, skill));

        stats.UnaffordableSkills = checked(stats.UnaffordableSkills + unaffordable);
    }

    private static void ValidateSkillActivation(Player player, Skill skill, SkillResolutionResult result,
        int resourceBefore)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (!ReferenceEquals(result.Skill, skill))
            throw new InvalidOperationException("Resolved skill does not match the selected skill.");

        var resourceSpent = (long)resourceBefore - player.Archetype.CurrentResource;

        if (resourceSpent != skill.Cost)
        {
            throw new InvalidOperationException(
                $"{skill.Name}: resource expenditure mismatch. Expected={skill.Cost}, actual={resourceSpent}.");
        }

        if (skill.ElapsedTime != 0)
            throw new InvalidOperationException($"{skill.Name}: successful activation did not reset its cooldown.");

        if (skill is DamageSkill && result.SupportResults.Count > 0)
            throw new InvalidOperationException($"{skill.Name}: damage skill unexpectedly produced support results.");

        if (skill is SupportSkill && result.AttackResults.Count > 0)
            throw new InvalidOperationException($"{skill.Name}: support skill unexpectedly produced attack results.");

        if (skill is DamageSkill && result.AttackResults.Count == 0)
            throw new InvalidOperationException($"{skill.Name}: successful damage skill produced no attack results.");

        if (skill is SupportSkill && result.SupportResults.Count == 0)
            throw new InvalidOperationException($"{skill.Name}: successful support skill produced no support results.");
    }

    private static void RecordSkillDamage(SkillResolutionResult result, CombatEnduranceStats stats)
    {
        long resolvedDamage = 0;
        long elementalDamage = 0;
        long dodgedAttacks = 0;

        foreach (var hit in result.AttackResults)
        {
            if (hit.IncomingStandardDamage < 0M ||
                hit.IncomingElementalDamage < 0M ||
                hit.FinalStandardDamage < 0 ||
                hit.FinalElementalDamage < 0)
            {
                throw new InvalidOperationException("Negative skill damage observation.");
            }

            if (hit.IsDodged)
            {
                if (hit.FinalStandardDamage != 0 || hit.FinalElementalDamage != 0)
                    throw new InvalidOperationException("Dodged skill attack produced resolved damage.");

                dodgedAttacks++;
            }

            checked
            {
                resolvedDamage += (long)hit.FinalStandardDamage + hit.FinalElementalDamage;
                elementalDamage += hit.FinalElementalDamage;
            }
        }

        if (elementalDamage > resolvedDamage)
            throw new InvalidOperationException("Direct elemental skill damage exceeds total resolved damage.");

        checked
        {
            stats.DamageDealt += resolvedDamage;
            stats.ElementalDamageDealt += elementalDamage;
            stats.DodgedPlayerAttacks += dodgedAttacks;
        }
    }
    
    private static decimal GetOffensiveBuffWeight(ArchetypeType archetypeType, DamageType weaponDamageType, StatType stat)
    {
        return archetypeType switch
        {
            ArchetypeType.Martial =>
                stat == StatType.Attack ? 1M : 0M,

            ArchetypeType.Magical =>
                stat == StatType.Magic ? 1M : 0M,

            ArchetypeType.Hybrid => weaponDamageType switch
            {
                DamageType.Martial => stat == StatType.Attack ? 1M : 0M,
                DamageType.Magical => stat == StatType.Magic ? 1M : 0M,
                DamageType.Hybrid => stat is StatType.Attack or StatType.Magic ? 0.5M : 0M,
                _ => throw new ArgumentOutOfRangeException(nameof(weaponDamageType))
            },

            _ => throw new ArgumentOutOfRangeException(nameof(archetypeType))
        };
    }
}