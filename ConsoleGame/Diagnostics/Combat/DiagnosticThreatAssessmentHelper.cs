using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticThreatAssessmentHelper
{
    // Planning heuristic, not a guarantee or a prediction of the next AI action.
    public const decimal SafetyMultiplier = 1.25M;

    // A detached observation: no live monster or skill references are retained in a result.
    public sealed record ThreatTurnEstimate(
        string MonsterName,
        int RoundsAhead,
        decimal EffectiveSpeed,
        decimal StrongestDirectHit,
        decimal HitWeightedDamage,
        bool HasDirectAttackCandidate);

    // CurrentRound must be the actual frozen production schedule. ProjectedNextRound is optional;
    // if omitted, current effective speeds predict the next order (player wins speed ties).
    // For AssessAtPlayerAction, supply a fresh context AFTER the player's current start-of-turn DoT.
    public sealed record ThreatTimeline(
        IReadOnlyList<CombatTurn> CurrentRound,
        IReadOnlyList<CombatTurn>? ProjectedNextRound = null);

    public readonly record struct ThreatAssessment(decimal IncomingDamage, decimal DesiredHealth)
    {
        public bool HasInitiativeContext { get; init; }
        public bool BeforeCurrentPlayerAction { get; init; }
        public bool UsesSuppliedNextRoundProjection { get; init; }
        public decimal FullRoundDamage { get; init; }
        public decimal FullRoundHitWeightedDamage { get; init; }
        public decimal IncomingDirectDamage { get; init; }
        public decimal IncomingDoTDamage { get; init; }
        public decimal HitWeightedIncomingDamage { get; init; }
        public decimal PlausibleBurstDamage => IncomingDamage;
        public int PotentialEnemyAttackAttempts { get; init; }

        public decimal HitWeightedEnemyAttackAttempts { get; init; }

        // One non-dodged direct attack can wear one relevant armor item. This is exposure, not per-slot wear.
        public int PotentialArmorWear => PotentialEnemyAttackAttempts;

        public decimal HitWeightedArmorWear => HitWeightedEnemyAttackAttempts;

        // Static basic-only reference: includes dodge allowance, excludes skills, enemy healing and future boss phases.
        // Null means no finite estimate is available. Do not use this as a Skills-policy wear forecast.
        public int? BasicOnlyAttackBudget { get; init; }
        public int ConditionalDefeatedTargets { get; init; }
        public bool PossibleBossPhaseTransition { get; init; }
        public IReadOnlyList<ThreatTurnEstimate> IncomingTurns { get; init; } = Array.Empty<ThreatTurnEstimate>();

        public bool IsDangerous(Player player) => IncomingDamage >= player.CurrentHealth;

        public decimal RequiredRestoration(Player player) =>
            Math.Max(0M, Math.Floor(IncomingDamage) + 1M - player.CurrentHealth);

        public bool CanSurviveWithRestoration(Player player, decimal restoredHealth)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(restoredHealth);
            return player.CurrentHealth > 0 &&
                   Math.Min(player.MaxHealth, player.CurrentHealth + restoredHealth) > IncomingDamage;
        }
    }

    private readonly record struct MonsterThreat(decimal Damage, bool HasDirectAttackCandidate);

    #region Threat Assessment

    // Keep the historical full-round estimate available for callers without a frozen turn schedule.
    // In particular, merchant and encounter-entry observations must not imply an actionable-turn forecast.
    public static ThreatAssessment Assess(Player player, IReadOnlyList<Monster> targets, decimal defenseBoost = 0M,
        decimal resistanceBoost = 0M) =>
        AssessCore(player, targets, null, null, defenseBoost, resistanceBoost);

    public static ThreatAssessment AssessAtPlayerAction(Player player, IReadOnlyList<Monster> targets,
        ThreatTimeline timeline,
        decimal defenseBoost = 0M, decimal resistanceBoost = 0M) =>
        AssessCore(player, targets, timeline ?? throw new ArgumentNullException(nameof(timeline)), null, defenseBoost,
            resistanceBoost);

    // Optional observation at round start, BEFORE enemy actions or the player's current DoT.
    // Useful for distinguishing no-opportunity deaths from mistakes during a player action.
    public static ThreatAssessment AssessBeforePlayerAction(Player player, IReadOnlyList<Monster> targets,
        IReadOnlyList<CombatTurn> scheduledRound,
        decimal defenseBoost = 0M, decimal resistanceBoost = 0M) =>
        AssessCore(player, targets,
            new ThreatTimeline(scheduledRound ?? throw new ArgumentNullException(nameof(scheduledRound))), null,
            defenseBoost, resistanceBoost, beforeCurrentPlayerAction: true);

    // Counterfactual assumes the supplied immediate damage lands. It removes only final defeats;
    // a non-final boss phase remains in the threat window. No RNG, effects, HP, cooldowns or equipment are mutated.
    // Partial damage and phase changes are not replayed; remaining enemy estimates still use current stats.
    public static ThreatAssessment AssessAfterDamage(Player player, IReadOnlyList<Monster> targets,
        ThreatTimeline timeline,
        IReadOnlyDictionary<Monster, decimal> projectedDamage, decimal defenseBoost = 0M,
        decimal resistanceBoost = 0M) =>
        AssessCore(player, targets, timeline ?? throw new ArgumentNullException(nameof(timeline)),
            projectedDamage ?? throw new ArgumentNullException(nameof(projectedDamage)), defenseBoost, resistanceBoost);

    private static ThreatAssessment AssessCore(Player player, IReadOnlyList<Monster> targets, ThreatTimeline? timeline,
        IReadOnlyDictionary<Monster, decimal>? projectedDamage, decimal defenseBoost, decimal resistanceBoost,
        bool beforeCurrentPlayerAction = false)
    {
        using var profileThreatAssessment = DiagnosticProfiler.Measure(ProfileArea.ThreatAssessment);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentOutOfRangeException.ThrowIfNegative(defenseBoost);
        ArgumentOutOfRangeException.ThrowIfNegative(resistanceBoost);
        DiagnosticProfiler.Add(ProfileCount.ThreatAssessmentsComputed);

        var living = new List<Monster>(targets.Count);
        var livingSet = new HashSet<Monster>(ReferenceEqualityComparer.Instance);

        foreach (var monster in targets)
        {
            if (monster.CurrentHealth <= 0)
                continue;

            if (!livingSet.Add(monster))
                throw new ArgumentException("Threat targets must be distinct monsters.", nameof(targets));

            living.Add(monster);
        }

        HashSet<Monster>? defeated = null;
        var possibleBossPhaseTransition = false;

        if (projectedDamage != null)
        {
            foreach (var (monster, damage) in projectedDamage)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(damage);

                if (!livingSet.Contains(monster))
                    throw new ArgumentException("Projected damage must target a living encounter monster.",
                        nameof(projectedDamage));

                if (damage < monster.CurrentHealth)
                    continue;

                if (monster is BossMonster boss && boss.CurrentPhase < DiagnosticBossPhaseHelper.MAXIMUM_PHASES)
                {
                    possibleBossPhaseTransition = true;
                }
                else
                {
                    defeated ??= new HashSet<Monster>(ReferenceEqualityComparer.Instance);
                    defeated.Add(monster);
                }
            }
        }

        var remaining = living;
        var remainingSet = livingSet;

        if (defeated != null)
        {
            remaining = new List<Monster>(living.Count - defeated.Count);
            remainingSet = new HashSet<Monster>(ReferenceEqualityComparer.Instance);

            foreach (var monster in living)
            {
                if (defeated.Contains(monster))
                    continue;

                remaining.Add(monster);
                remainingSet.Add(monster);
            }
        }

        var hitChance = 1M - Math.Clamp(player.GetEffectiveDodgeChance(), 0M, Survival.MaximumDodgeChance);

        var currentThreats =
            new Dictionary<Monster, MonsterThreat>(remaining.Count, ReferenceEqualityComparer.Instance);

        decimal fullRoundDirect = 0M;

        foreach (var monster in remaining)
        {
            var threat = EstimateMonsterThreat(player, monster, defenseBoost, resistanceBoost);
            

            currentThreats.Add(monster, threat);
            fullRoundDirect += threat.Damage;
        }

// There is no next player turn after the final enemy is defeated.
// For an actionable-turn forecast, this is the next tick,
// not a second charge for the DoT already processed on the current turn.
        var dot = remaining.Count == 0 ? 0M : EstimateElementalDoTThreat(player);

        var turns = new List<ThreatTurnEstimate>(remaining.Count);

        decimal direct = 0M;
        decimal hitWeightedDirect = 0M;
        var attempts = 0;

        void AddTurn(Monster monster, decimal speed, int roundsAhead)
        {
            if (!currentThreats.TryGetValue(monster, out var threat))
                return;

            if (roundsAhead != 0)
                threat = EstimateMonsterThreat(player, monster, defenseBoost, resistanceBoost, roundsAhead);

            var hitWeightedDamage = threat.Damage * hitChance;

            direct += threat.Damage;
            hitWeightedDirect += hitWeightedDamage;

            if (threat.HasDirectAttackCandidate)
                attempts = checked(attempts + 1);

            turns.Add(new ThreatTurnEstimate(monster.Name, roundsAhead, speed, threat.Damage, hitWeightedDamage,
                threat.HasDirectAttackCandidate));
        }

        if (timeline == null)
        {
            foreach (var monster in remaining)
                AddTurn(monster, monster.GetStat(StatType.Speed), 0);
        }
        else
        {
            var currentPlayerIndex = ValidateSchedule(timeline.CurrentRound, livingSet, "current round");

            if (beforeCurrentPlayerAction)
            {
                for (var i = 0; i < currentPlayerIndex; i++)
                {
                    var turn = timeline.CurrentRound[i];
                    AddTurn(turn.Monster!, turn.EffectiveSpeed, 0);
                }
            }
            else if (remaining.Count > 0)
            {
                // Monsters scheduled before the player have already acted this round.
                // Never re-sort this frozen schedule.
                for (var i = currentPlayerIndex + 1; i < timeline.CurrentRound.Count; i++)
                {
                    var turn = timeline.CurrentRound[i];
                    AddTurn(turn.Monster!, turn.EffectiveSpeed, 0);
                }

                if (timeline.ProjectedNextRound != null)
                {
                    var nextPlayerIndex =
                        ValidateSchedule(timeline.ProjectedNextRound, remainingSet, "projected next round");

                    for (var i = 0; i < nextPlayerIndex; i++)
                    {
                        var turn = timeline.ProjectedNextRound[i];
                        AddTurn(turn.Monster!, turn.EffectiveSpeed, 1);
                    }
                }
                else
                {
                    // A speed change can move a monster from after this player action
                    // to before the next one. The same monster can legitimately
                    // contribute twice to this window.
                    var playerSpeed = player.GetStat(StatType.Speed);

                    var fasterMonsters = new List<(Monster Monster, decimal Speed, int Index)>();

                    for (var i = 0; i < remaining.Count; i++)
                    {
                        var monster = remaining[i];
                        var speed = monster.GetStat(StatType.Speed);

                        if (speed > playerSpeed)
                            fasterMonsters.Add((monster, speed, i));
                    }

                    if (fasterMonsters.Count > 1)
                    {
                        fasterMonsters.Sort(static (left, right) =>
                        {
                            var speedComparison = right.Speed.CompareTo(left.Speed);

                            return speedComparison != 0
                                ? speedComparison
                                : left.Index.CompareTo(right.Index);
                        });
                    }

                    foreach (var (monster, speed, _) in fasterMonsters)
                        AddTurn(monster, speed, 1);
                }
            }
        }

        var incoming = direct + dot;
        var desired = Math.Min(player.MaxHealth, Math.Max(1M, Math.Ceiling(incoming * SafetyMultiplier) + 1M));

        return new ThreatAssessment(incoming, desired)
        {
            HasInitiativeContext = timeline != null,
            BeforeCurrentPlayerAction = beforeCurrentPlayerAction,
            UsesSuppliedNextRoundProjection = timeline?.ProjectedNextRound != null && remaining.Count > 0 &&
                                              !beforeCurrentPlayerAction,
            FullRoundDamage = fullRoundDirect + dot,
            FullRoundHitWeightedDamage = fullRoundDirect * hitChance + dot,
            IncomingDirectDamage = direct,
            IncomingDoTDamage = dot,
            HitWeightedIncomingDamage = hitWeightedDirect + dot,
            PotentialEnemyAttackAttempts = attempts,
            HitWeightedEnemyAttackAttempts = attempts * hitChance,
            BasicOnlyAttackBudget = projectedDamage == null ? EstimateBasicOnlyAttackBudget(player, remaining) : null,
            ConditionalDefeatedTargets = defeated?.Count ?? 0,
            PossibleBossPhaseTransition = possibleBossPhaseTransition,
            IncomingTurns = turns.Count == 0 ? Array.Empty<ThreatTurnEstimate>() : turns.AsReadOnly()
        };
    }

    private static int ValidateSchedule(IReadOnlyList<CombatTurn> turns, HashSet<Monster> required, string description)
    {
        ArgumentNullException.ThrowIfNull(turns);
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ThreatScheduleValidation);
        var playerIndex = -1;
        var monsters = new HashSet<Monster>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < turns.Count; i++)
        {
            var turn = turns[i];
            if (turn.Type == CombatantType.Player && turn.Monster == null && playerIndex < 0) playerIndex = i;
            else if (turn.Type != CombatantType.Monster || turn.Monster == null || !monsters.Add(turn.Monster))
                throw new ArgumentException($"Invalid or duplicate turn in {description}.", nameof(turns));
        }

        if (playerIndex < 0 || !required.IsSubsetOf(monsters))
            throw new ArgumentException($"The {description} must include the player and every required living monster.",
                nameof(turns));
        return playerIndex;
    }

    // Estimates the number of basic attempts if no skills are used and present damage remains unchanged.
    // Dodged basics still cost durability. Current-phase HP alone is insufficient for a multi-phase boss.
    public static int? EstimateBasicOnlyAttackBudget(Player player, IReadOnlyList<Monster> targets)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(targets);
        
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ThreatAttackBudget);

        decimal attempts = 0M;
        AttackDamage? attack = null;
        var attackInitialized = false;

        foreach (var monster in targets)
        {
            if (monster.CurrentHealth <= 0)
                continue;

            if (monster is BossMonster boss && boss.CurrentPhase < DiagnosticBossPhaseHelper.MAXIMUM_PHASES)
                return null;

            if (!attackInitialized)
            {
                attack = DiagnosticDamagePreviewHelper.CreatePlayerBasicAttackDamage(player);
                attackInitialized = true;
            }

            var damage = DiagnosticDamagePreviewHelper.PreviewBasicAttack(attack, monster).FinalTotal;

            if (damage <= 0M)
                return null;

            var hitChance = 1M - Math.Clamp(monster.GetEffectiveDodgeChance(), 0M, Survival.MaximumDodgeChance);

            attempts += Math.Ceiling(monster.CurrentHealth / damage) / hitChance;

            if (attempts > int.MaxValue)
                return null;
        }

        return (int)Math.Ceiling(attempts);
    }

    #endregion

    #region Monster Threat Estimation

    private static MonsterThreat EstimateMonsterThreat(Player player, Monster monster, decimal defenseBoost, decimal resistanceBoost, int roundsAhead = 0)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ThreatMonsterEvaluation);
        var basic = monster.CreateBasicAttackDamage(BasicMultiplier(monster));
        var worst = Preview(player, basic, defenseBoost, resistanceBoost);
        var hasDirectAttack = basic.StandardDamage > 0M || basic.ElementalDamage > 0M;

        foreach (var candidate in monster.Skills)
        {
            if (candidate is not DamageSkill skill)
                continue;

            if (skill.TargetType != TargetType.SingleEnemy || !Eligible(monster, skill))
                continue;

            // Next-round readiness is an envelope assuming the skill
            // was not consumed in the intervening turn.
            if (!IsSkillReady(skill) && (roundsAhead <= 0 || (long)skill.ElapsedTime + roundsAhead < skill.Cooldown))
                continue;

            if (skill is BossSkill && monster is not BossMonster)
                continue;

            if (skill is UltimateSkill && monster is not (EliteMonster or BossMonster))
                continue;

            var attack = skill.CreateAttackDamage(monster);

            // Production damage skill activation rejects fully
            // suppressed standard damage.
            if (attack.StandardDamage <= 0M)
                continue;

            hasDirectAttack = true;
            worst = Math.Max(worst, Preview(player, attack, defenseBoost, resistanceBoost));
        }

        return new MonsterThreat(worst, hasDirectAttack);
    }

    #endregion

    #region Elemental Threat Estimation

    private static decimal EstimateElementalDoTThreat(Player player)
    {
        decimal incoming = 0M;

        foreach (var effect in player.ActiveEffectManager.ActiveEffects)
        {
            if (effect is not
                {
                    EffectType: ActiveEffectType.ElementalDamageOverTime,
                    RemainingDuration: > 0
                })
                continue;

            if (effect.EffectIdentityKey is not ElementalDamageOverTimeEffectKey key)
                continue;

            var resilience = player.GetDamageModifiers(key.Element).ArmorResilience;
            var damage = DamageCalculator.CalculatePlayerPrimordialDamage(effect.Power, resilience);

            incoming += DamageCalculator.RoundFinalDamage(damage);
        }

        return incoming;
    }

    #endregion

    #region Damage Preview

    private static decimal Preview(Player player, AttackDamage attack, decimal defenseBoost, decimal resistanceBoost)
    {
        if (attack is { StandardDamage: 0M, ElementalDamage: 0M })
            return 0M;

        if (defenseBoost == 0M && resistanceBoost == 0M)
            return DiagnosticDamagePreviewHelper.PreviewDamageToPlayer(attack, player).FinalTotal;

        DamageCalculator.ValidateInputs(attack);

        var modifiers = player.GetDamageModifiers(attack.Element);

        modifiers = modifiers with
        {
            Defense = modifiers.Defense + defenseBoost,
            Resistance = modifiers.Resistance + resistanceBoost
        };

        var adjusted =
            DamageCalculator.ApplyBlindedBonus(attack, player.ActiveEffectManager.GetIncomingDamageIncrease());

        var (standardDamage, elementalDamage) = DamageCalculator.CalculatePlayerDamage(adjusted, modifiers);

        var finalStandardDamage = DamageCalculator.RoundFinalDamage(standardDamage);
        var finalElementalDamage = DamageCalculator.RoundFinalDamage(elementalDamage);

        return (decimal)finalStandardDamage + finalElementalDamage;
    }

    #endregion

    #region Monster Strategy Multipliers

    private static decimal BasicMultiplier(Monster monster)
    {
        return monster.BehaviorType switch
        {
            MonsterBehaviorType.Assassin => 1.15M,
            MonsterBehaviorType.Offensive => 1.20M,
            MonsterBehaviorType.Cunning => 1.10M,

            MonsterBehaviorType.Cautious or
                MonsterBehaviorType.Defensive or
                MonsterBehaviorType.Guardian => 0.80M,

            MonsterBehaviorType.Disruptor => 0.90M,
            MonsterBehaviorType.Berserker => BerserkerMultiplier(monster),

            _ => 1M
        };
    }

    private static decimal BerserkerMultiplier(Monster monster)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monster.MaxHealth);

        var healthRatio = Math.Clamp((decimal)monster.CurrentHealth / monster.MaxHealth, 0M, 1M);

        return healthRatio switch
        {
            <= 0.20M => 1.50M,
            <= 0.40M => 1.35M,
            <= 0.70M => 1.20M,
            _ => 1M
        };
    }

    #endregion
}