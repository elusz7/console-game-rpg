using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public readonly record struct MonsterStrategyKey(MonsterBehaviorType Behavior, ThreatLevel Threat);

public sealed class MonsterStrategyStats
{
    private const decimal ValidationTolerance = 0.000001M;

    #region Encounter Exposure

    public long EncountersPresent { get; set; }
    public long MonstersEncountered { get; set; }
    public long MonstersDefeated { get; set; }
    public long MonstersSurvived { get; set; }

    public long MonstersDefeatedBeforeFirstAction { get; set; }

    #endregion

    #region Combat Activity

    public long TurnsStarted { get; set; }
    public long ActionsExecuted { get; set; }
    public long AttackAttempts { get; set; }
    public long AttacksLanded { get; set; }
    public long AttacksDodged { get; set; }

    public long BasicAttacks { get; set; }
    public long DamageSkillsUsed { get; set; }
    public long UltimateSkillsUsed { get; set; }
    public long BossSkillsUsed { get; set; }
    public long SupportSkillsUsed { get; set; }

    #endregion

    #region Damage Accounting

    public long StandardDamageDealt { get; set; }
    public long ElementalDamageDealt { get; set; }
    public long DoTDamageDealt { get; set; }
    public long ActualPlayerHPDamage { get; set; }

    #endregion

    #region Death Attribution

    public long FatalEncountersPresent { get; set; }
    public long PlayerDeathsCaused { get; set; }
    public long DirectPlayerKills { get; set; }
    public long DoTPlayerKills { get; set; }

    #endregion

    #region DoT Accounting

    public long DoTTicks { get; set; }
    public long DamagingDoTTicks { get; set; }

    public decimal RawDoTDamage { get; set; }
    public decimal DoTDamagePrevented { get; set; }
    public decimal DoTDamageAmplified { get; set; }
    public decimal DoTRoundingAdjustment { get; set; }

    public long ActualDoTHPDamage { get; set; }

    public long PosthumousDoTTicks { get; set; }
    public long PosthumousDoTDamage { get; set; }
    public long PosthumousDoTPlayerKills { get; set; }

    #endregion

    #region Support Activity

    public long HealingSkillsUsed { get; set; }
    public long BuffSkillsUsed { get; set; }
    public long DebuffSkillsUsed { get; set; }

    public long HealingTargets { get; set; }
    public long BuffTargets { get; set; }
    public long DebuffTargets { get; set; }

    public long SelfSupportTargets { get; set; }
    public long AllySupportTargets { get; set; }
    public long EnemySupportTargets { get; set; }

    #endregion

    #region Healing Accounting

    public decimal HealingRequested { get; set; }
    public decimal HealingPrevented { get; set; }
    public decimal HealingOverhealing { get; set; }
    public decimal HealingRoundingAdjustment { get; set; }

    public long HealingRestored { get; set; }
    public long SelfHealingRestored { get; set; }
    public long AllyHealingRestored { get; set; }

    #endregion

    #region Modifier Accounting

    public decimal BuffPowerRequested { get; set; }
    public decimal BuffPowerApplicable { get; set; }
    public decimal BuffPowerApplied { get; set; }

    public decimal DebuffPowerRequested { get; set; }
    public decimal DebuffPowerApplicable { get; set; }
    public decimal DebuffPowerApplied { get; set; }

    public long SupportModifierDurationTotal { get; set; }

    public Dictionary<StatType, long> BuffTargetsByStat { get; } = new();
    public Dictionary<StatType, long> DebuffTargetsByStat { get; } = new();

    public Dictionary<StatType, decimal> BuffPowerByStat { get; } = new();
    public Dictionary<StatType, decimal> DebuffPowerByStat { get; } = new();

    #endregion

    #region Calculated Totals

    public long DirectDamageDealt => StandardDamageDealt + ElementalDamageDealt;

    public long ResolvedDamageDealt => DirectDamageDealt + DoTDamageDealt;

    public long ActualDirectHPDamage => ActualPlayerHPDamage - ActualDoTHPDamage;

    public long DirectOverkill => DirectDamageDealt - ActualDirectHPDamage;

    public long DoTOverkill => DoTDamageDealt - ActualDoTHPDamage;

    public long TotalOverkill => ResolvedDamageDealt - ActualPlayerHPDamage;

    public long ZeroDamageDoTTicks => DoTTicks - DamagingDoTTicks;

    public decimal MitigatedDoTDamage => RawDoTDamage - DoTDamagePrevented + DoTDamageAmplified;

    public long DirectDamageSkillsUsed => DamageSkillsUsed + UltimateSkillsUsed + BossSkillsUsed;

    public long ClassifiedAttacks => BasicAttacks + DirectDamageSkillsUsed;

    public long SupportTargets => HealingTargets + BuffTargets + DebuffTargets;

    public long ModifierTargets => BuffTargets + DebuffTargets;

    public decimal EffectiveHealingRequested => HealingRequested - HealingPrevented;

    public decimal ApplicableHealing => EffectiveHealingRequested - HealingOverhealing;

    public decimal HealingWasted => HealingPrevented + HealingOverhealing;

    public decimal BuffPowerPrevented => BuffPowerRequested - BuffPowerApplicable;

    public decimal BuffPowerUnrealized => BuffPowerApplicable - BuffPowerApplied;

    public decimal DebuffPowerPrevented => DebuffPowerRequested - DebuffPowerApplicable;

    public decimal DebuffPowerUnrealized => DebuffPowerApplicable - DebuffPowerApplied;

    #endregion

    #region Exposure Statistics

    public decimal AverageMonstersPerEncounter => Ratio(MonstersEncountered, EncountersPresent);

    public decimal DefeatRate => Ratio(MonstersDefeated, MonstersEncountered);

    public decimal SurvivalRate => Ratio(MonstersSurvived, MonstersEncountered);

    public decimal DefeatedBeforeFirstActionRate => Ratio(MonstersDefeatedBeforeFirstAction, MonstersEncountered);

    public decimal AverageTurnsPerMonster => Ratio(TurnsStarted, MonstersEncountered);

    public decimal AverageActionsPerMonster => Ratio(ActionsExecuted, MonstersEncountered);

    public decimal AverageAttacksPerMonster => Ratio(AttackAttempts, MonstersEncountered);

    public decimal ActionOpportunityRate => Ratio(ActionsExecuted, TurnsStarted);

    public decimal AttackResolutionRate => Ratio(AttackAttempts, ActionsExecuted);

    #endregion

    #region Attack Effectiveness

    public decimal AttackHitRate => Ratio(AttacksLanded, AttackAttempts);

    public decimal AttackDodgeRate => Ratio(AttacksDodged, AttackAttempts);

    public decimal BasicAttackRate => Ratio(BasicAttacks, AttackAttempts);

    public decimal DamageSkillAttackRate => Ratio(DirectDamageSkillsUsed, AttackAttempts);

    public decimal AverageDamagePerMonster => Ratio(ActualPlayerHPDamage, MonstersEncountered);

    public decimal AverageDamagePerEncounter => Ratio(ActualPlayerHPDamage, EncountersPresent);

    public decimal AverageResolvedDamagePerAttack => Ratio(DirectDamageDealt, AttackAttempts);

    public decimal AverageActualDamagePerAttack => Ratio(ActualDirectHPDamage, AttackAttempts);

    public decimal AverageActualDamagePerLandedAttack => Ratio(ActualDirectHPDamage, AttacksLanded);

    public decimal AverageDamagePerAction => Ratio(ActualPlayerHPDamage, ActionsExecuted);

    public decimal DamageRealizationRate => Ratio(ActualPlayerHPDamage, ResolvedDamageDealt);

    public decimal OverkillRate => Ratio(TotalOverkill, ResolvedDamageDealt);

    public decimal ElementalShareOfDirectDamage => Ratio(ElementalDamageDealt, DirectDamageDealt);

    #endregion

    #region Death Effectiveness

    public decimal PlayerKillsPerExposure => Ratio(PlayerDeathsCaused, MonstersEncountered);

    public decimal PlayerKillsPerEncounter => Ratio(PlayerDeathsCaused, EncountersPresent);

    public decimal FatalEncounterRate => Ratio(FatalEncountersPresent, EncountersPresent);

    public decimal KillShareOfFatalEncounters => Ratio(PlayerDeathsCaused, FatalEncountersPresent);

    public decimal DirectShareOfKills => Ratio(DirectPlayerKills, PlayerDeathsCaused);

    public decimal DoTShareOfKills => Ratio(DoTPlayerKills, PlayerDeathsCaused);

    #endregion

    #region DoT Effectiveness

    public decimal AverageDoTTicksPerMonster => Ratio(DoTTicks, MonstersEncountered);

    public decimal DamagingDoTTickRate => Ratio(DamagingDoTTicks, DoTTicks);

    public decimal ZeroDamageDoTTickRate => Ratio(ZeroDamageDoTTicks, DoTTicks);

    public decimal AverageDoTDamagePerTick => Ratio(DoTDamageDealt, DoTTicks);

    public decimal AverageActualDoTDamagePerTick => Ratio(ActualDoTHPDamage, DoTTicks);

    public decimal AverageDoTDamagePerDamagingTick => Ratio(DoTDamageDealt, DamagingDoTTicks);

    public decimal DoTShareOfDamage => Ratio(DoTDamageDealt, ResolvedDamageDealt);

    public decimal DoTShareOfActualDamage => Ratio(ActualDoTHPDamage, ActualPlayerHPDamage);

    public decimal DoTDamageRealizationRate => Ratio(ActualDoTHPDamage, DoTDamageDealt);

    public decimal DoTPreventionRate => Ratio(DoTDamagePrevented, RawDoTDamage);

    public decimal DoTAmplificationRate => Ratio(DoTDamageAmplified, RawDoTDamage);

    public decimal DoTKillsPerTick => Ratio(DoTPlayerKills, DoTTicks);

    public decimal PosthumousDoTTickRate => Ratio(PosthumousDoTTicks, DoTTicks);

    public decimal PosthumousDoTDamageShare => Ratio(PosthumousDoTDamage, DoTDamageDealt);

    public decimal PosthumousDoTKillShare => Ratio(PosthumousDoTPlayerKills, DoTPlayerKills);

    #endregion

    #region Support Effectiveness

    public decimal SupportActivationRate => Ratio(SupportSkillsUsed, ActionsExecuted);

    public decimal AverageSupportActivationsPerMonster => Ratio(SupportSkillsUsed, MonstersEncountered);

    public decimal AverageSupportTargets => Ratio(SupportTargets, SupportSkillsUsed);

    public decimal HealingActivationShare => Ratio(HealingSkillsUsed, SupportSkillsUsed);

    public decimal BuffActivationShare => Ratio(BuffSkillsUsed, SupportSkillsUsed);

    public decimal DebuffActivationShare => Ratio(DebuffSkillsUsed, SupportSkillsUsed);

    public decimal SelfSupportTargetShare => Ratio(SelfSupportTargets, SupportTargets);

    public decimal AllySupportTargetShare => Ratio(AllySupportTargets, SupportTargets);

    public decimal EnemySupportTargetShare => Ratio(EnemySupportTargets, SupportTargets);

    #endregion

    #region Healing Effectiveness

    public decimal AverageHealingPerActivation => Ratio(HealingRestored, HealingSkillsUsed);

    public decimal AverageHealingPerTarget => Ratio(HealingRestored, HealingTargets);

    public decimal AverageHealingPerMonster => Ratio(HealingRestored, MonstersEncountered);

    public decimal AverageHealingPerEncounter => Ratio(HealingRestored, EncountersPresent);

    public decimal HealingEfficiency => Ratio(HealingRestored, HealingRequested);

    public decimal HealingPreventionRate => Ratio(HealingPrevented, HealingRequested);

    public decimal OverhealingRate => Ratio(HealingOverhealing, HealingRequested);

    public decimal HealingWasteRate => Ratio(HealingWasted, HealingRequested);

    public decimal SelfHealingShare => Ratio(SelfHealingRestored, HealingRestored);

    public decimal AllyHealingShare => Ratio(AllyHealingRestored, HealingRestored);

    #endregion

    #region Modifier Effectiveness

    public decimal BuffApplicationRatio => Ratio(BuffPowerApplied, BuffPowerRequested);

    public decimal DebuffApplicationRatio => Ratio(DebuffPowerApplied, DebuffPowerRequested);

    public decimal BuffApplicabilityRatio => Ratio(BuffPowerApplicable, BuffPowerRequested);

    public decimal DebuffApplicabilityRatio => Ratio(DebuffPowerApplicable, DebuffPowerRequested);

    public decimal BuffRealizationRatio => Ratio(BuffPowerApplied, BuffPowerApplicable);

    public decimal DebuffRealizationRatio => Ratio(DebuffPowerApplied, DebuffPowerApplicable);

    public decimal AverageBuffPowerPerTarget => Ratio(BuffPowerApplied, BuffTargets);

    public decimal AverageDebuffPowerPerTarget => Ratio(DebuffPowerApplied, DebuffTargets);

    public decimal AverageModifierDuration => Ratio(SupportModifierDurationTotal, ModifierTargets);

    public decimal AverageBuffPower(StatType stat)
        => Ratio(BuffPowerByStat.GetValueOrDefault(stat), BuffTargetsByStat.GetValueOrDefault(stat));

    public decimal AverageDebuffPower(StatType stat)
        => Ratio(DebuffPowerByStat.GetValueOrDefault(stat), DebuffTargetsByStat.GetValueOrDefault(stat));

    #endregion

    #region Support Observation

    public void AddSupport(Monster caster, SkillResolutionResult result)
    {
        ArgumentNullException.ThrowIfNull(caster);
        ArgumentNullException.ThrowIfNull(result);

        if (result.Skill is not SupportSkill skill || !result.HasSupportResults)
            throw new ArgumentException("Expected a successful support skill result.", nameof(result));

        if (skill.SupportEffect is not (SupportEffectType.Boost or SupportEffectType.Reduce))
            throw new ArgumentException("Invalid support effect type.", nameof(result));

        SupportSkillsUsed++;

        if (skill.StatAffected == StatType.Health)
            HealingSkillsUsed++;
        else if (skill.SupportEffect == SupportEffectType.Boost)
            BuffSkillsUsed++;
        else
            DebuffSkillsUsed++;

        foreach (var support in result.SupportResults)
        {
            var selfTarget = ReferenceEquals(caster, support.Target);

            RecordSupportTarget(support, selfTarget);

            if (support.IsHealing)
                RecordHealing(support, selfTarget);
            else
                RecordModifier(support);
        }
    }

    private void RecordSupportTarget(SupportEffectResolutionResult support, bool selfTarget)
    {
        if (selfTarget)
            SelfSupportTargets++;
        else if (support.Target is Monster)
            AllySupportTargets++;
        else
            EnemySupportTargets++;
    }

    private void RecordHealing(SupportEffectResolutionResult support, bool selfTarget)
    {
        var healing = support.Healing ?? throw new InvalidOperationException("Healing result is missing.");

        if (support.Target is not Monster)
            throw new InvalidOperationException("Monster healing was applied to an unexpected target.");

        if (support.AppliedPower <= 0M || support.AppliedPower != Math.Truncate(support.AppliedPower))
            throw new InvalidOperationException("Invalid actual healing restoration.");

        var restored = checked((long)support.AppliedPower);

        HealingTargets++;

        HealingRequested += healing.Requested;
        HealingPrevented += healing.PreventedByEffects;
        HealingOverhealing += healing.Overhealing;
        HealingRoundingAdjustment += healing.RoundingAdjustment;

        HealingRestored += restored;

        if (selfTarget)
            SelfHealingRestored += restored;
        else
            AllyHealingRestored += restored;
    }

    private void RecordModifier(SupportEffectResolutionResult support)
    {
        if (support.Duration <= 0)
            throw new InvalidOperationException("Invalid support modifier duration.");

        SupportModifierDurationTotal += support.Duration;

        switch (support.SupportEffect)
        {
            case SupportEffectType.Boost:
                BuffTargets++;

                BuffPowerRequested += support.RequestedPower;
                BuffPowerApplicable += support.ApplicablePower;
                BuffPowerApplied += support.AppliedPower;

                Increment(BuffTargetsByStat, support.StatAffected, 1L);
                Increment(BuffPowerByStat, support.StatAffected, support.AppliedPower);
                break;

            case SupportEffectType.Reduce:
                DebuffTargets++;

                DebuffPowerRequested += support.RequestedPower;
                DebuffPowerApplicable += support.ApplicablePower;
                DebuffPowerApplied += support.AppliedPower;

                Increment(DebuffTargetsByStat, support.StatAffected, 1L);
                Increment(DebuffPowerByStat, support.StatAffected, support.AppliedPower);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(support.SupportEffect));
        }
    }

    #endregion

    #region Merging

    public void Merge(MonsterStrategyStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge monster strategy statistics into themselves.", nameof(other));

        checked
        {
            MergeExposure(other);
            MergeCombatActivity(other);
            MergeDamage(other);
            MergeDeathAttribution(other);
            MergeDoT(other);
            MergeSupport(other);
            MergeHealing(other);
            MergeModifiers(other);
        }

        MergeCounts(BuffTargetsByStat, other.BuffTargetsByStat);
        MergeCounts(DebuffTargetsByStat, other.DebuffTargetsByStat);

        MergeAmounts(BuffPowerByStat, other.BuffPowerByStat);
        MergeAmounts(DebuffPowerByStat, other.DebuffPowerByStat);
    }

    private void MergeExposure(MonsterStrategyStats other)
    {
        checked
        {
            EncountersPresent += other.EncountersPresent;
            MonstersEncountered += other.MonstersEncountered;
            MonstersDefeated += other.MonstersDefeated;
            MonstersSurvived += other.MonstersSurvived;

            MonstersDefeatedBeforeFirstAction += other.MonstersDefeatedBeforeFirstAction;
        }
    }

    private void MergeCombatActivity(MonsterStrategyStats other)
    {
        checked
        {
            TurnsStarted += other.TurnsStarted;
            ActionsExecuted += other.ActionsExecuted;
            AttackAttempts += other.AttackAttempts;
            AttacksLanded += other.AttacksLanded;
            AttacksDodged += other.AttacksDodged;

            BasicAttacks += other.BasicAttacks;
            DamageSkillsUsed += other.DamageSkillsUsed;
            UltimateSkillsUsed += other.UltimateSkillsUsed;
            BossSkillsUsed += other.BossSkillsUsed;
            SupportSkillsUsed += other.SupportSkillsUsed;
        }
    }

    private void MergeDamage(MonsterStrategyStats other)
    {
        checked
        {
            StandardDamageDealt += other.StandardDamageDealt;
            ElementalDamageDealt += other.ElementalDamageDealt;
            DoTDamageDealt += other.DoTDamageDealt;

            ActualPlayerHPDamage += other.ActualPlayerHPDamage;
        }
    }

    private void MergeDeathAttribution(MonsterStrategyStats other)
    {
        checked
        {
            FatalEncountersPresent += other.FatalEncountersPresent;
            PlayerDeathsCaused += other.PlayerDeathsCaused;
            DirectPlayerKills += other.DirectPlayerKills;
            DoTPlayerKills += other.DoTPlayerKills;
        }
    }

    private void MergeDoT(MonsterStrategyStats other)
    {
        checked
        {
            DoTTicks += other.DoTTicks;
            DamagingDoTTicks += other.DamagingDoTTicks;

            RawDoTDamage += other.RawDoTDamage;
            DoTDamagePrevented += other.DoTDamagePrevented;
            DoTDamageAmplified += other.DoTDamageAmplified;
            DoTRoundingAdjustment += other.DoTRoundingAdjustment;

            ActualDoTHPDamage += other.ActualDoTHPDamage;

            PosthumousDoTTicks += other.PosthumousDoTTicks;
            PosthumousDoTDamage += other.PosthumousDoTDamage;
            PosthumousDoTPlayerKills += other.PosthumousDoTPlayerKills;
        }
    }

    private void MergeSupport(MonsterStrategyStats other)
    {
        checked
        {
            HealingSkillsUsed += other.HealingSkillsUsed;
            BuffSkillsUsed += other.BuffSkillsUsed;
            DebuffSkillsUsed += other.DebuffSkillsUsed;

            HealingTargets += other.HealingTargets;
            BuffTargets += other.BuffTargets;
            DebuffTargets += other.DebuffTargets;

            SelfSupportTargets += other.SelfSupportTargets;
            AllySupportTargets += other.AllySupportTargets;
            EnemySupportTargets += other.EnemySupportTargets;
        }
    }

    private void MergeHealing(MonsterStrategyStats other)
    {
        checked
        {
            HealingRequested += other.HealingRequested;
            HealingPrevented += other.HealingPrevented;
            HealingOverhealing += other.HealingOverhealing;
            HealingRoundingAdjustment += other.HealingRoundingAdjustment;

            HealingRestored += other.HealingRestored;
            SelfHealingRestored += other.SelfHealingRestored;
            AllyHealingRestored += other.AllyHealingRestored;
        }
    }

    private void MergeModifiers(MonsterStrategyStats other)
    {
        checked
        {
            BuffPowerRequested += other.BuffPowerRequested;
            BuffPowerApplicable += other.BuffPowerApplicable;
            BuffPowerApplied += other.BuffPowerApplied;

            DebuffPowerRequested += other.DebuffPowerRequested;
            DebuffPowerApplicable += other.DebuffPowerApplicable;
            DebuffPowerApplied += other.DebuffPowerApplied;

            SupportModifierDurationTotal += other.SupportModifierDurationTotal;
        }
    }

    #endregion

    #region Validation

    public void Validate()
    {
        ValidateNonnegativeCounters();
        ValidateExposure();
        ValidateCombatActivity();
        ValidateDamage();
        ValidateDeathAttribution();
        ValidateDoT();
        ValidateSupport();
        ValidateHealing();
        ValidateModifiers();
        ValidateModifierDistributions();
    }

    private void ValidateNonnegativeCounters()
    {
        long[] counters =
        [
            EncountersPresent, MonstersEncountered, MonstersDefeated, MonstersSurvived,
            MonstersDefeatedBeforeFirstAction,

            TurnsStarted, ActionsExecuted, AttackAttempts, AttacksLanded, AttacksDodged,

            BasicAttacks, DamageSkillsUsed, UltimateSkillsUsed,
            BossSkillsUsed, SupportSkillsUsed,

            StandardDamageDealt, ElementalDamageDealt, DoTDamageDealt,
            ActualPlayerHPDamage,

            FatalEncountersPresent, PlayerDeathsCaused, DirectPlayerKills, DoTPlayerKills,

            DoTTicks, DamagingDoTTicks, ActualDoTHPDamage,

            PosthumousDoTTicks, PosthumousDoTDamage, PosthumousDoTPlayerKills,

            HealingSkillsUsed, BuffSkillsUsed, DebuffSkillsUsed,

            HealingTargets, BuffTargets, DebuffTargets,
            SelfSupportTargets, AllySupportTargets, EnemySupportTargets,

            HealingRestored, SelfHealingRestored, AllyHealingRestored,

            SupportModifierDurationTotal
        ];

        if (counters.Any(value => value < 0))
            throw new InvalidOperationException("Negative monster strategy counters.");

        decimal[] measurements =
        [
            RawDoTDamage, DoTDamagePrevented, DoTDamageAmplified,

            HealingRequested, HealingPrevented, HealingOverhealing,

            BuffPowerRequested, BuffPowerApplicable, BuffPowerApplied,
            DebuffPowerRequested, DebuffPowerApplicable, DebuffPowerApplied
        ];

        if (measurements.Any(value => value < 0M))
            throw new InvalidOperationException("Negative monster strategy measurements.");

        // DoTRoundingAdjustment and HealingRoundingAdjustment
        // are signed values and may legitimately be negative.
    }

    private void ValidateExposure()
    {
        if (EncountersPresent > MonstersEncountered)
            throw new InvalidOperationException("Monster strategy encounters exceed monster exposure.");

        if (MonstersEncountered != MonstersDefeated + MonstersSurvived)
            throw new InvalidOperationException("Monster strategy survival outcomes do not reconcile.");

        if (MonstersDefeatedBeforeFirstAction > MonstersDefeated)
            throw new InvalidOperationException("Monsters defeated before acting exceed total defeats.");

        if (MonstersEncountered == 0 &&
            (EncountersPresent != 0 || TurnsStarted != 0 || ActionsExecuted != 0))
        {
            throw new InvalidOperationException("Monster strategy activity recorded without exposure.");
        }
    }

    private void ValidateCombatActivity()
    {
        if (ActionsExecuted > TurnsStarted)
            throw new InvalidOperationException("Monster strategy action attempts exceed started turns.");

        if (AttackAttempts > ActionsExecuted)
            throw new InvalidOperationException("Monster strategy resolved attacks exceed action attempts.");

        if (AttackAttempts != AttacksLanded + AttacksDodged)
            throw new InvalidOperationException("Monster strategy attack outcomes do not reconcile.");

        if (ClassifiedAttacks > AttackAttempts)
            throw new InvalidOperationException("Monster strategy classified attacks exceed resolved attacks.");

        if (SupportSkillsUsed > ActionsExecuted)
            throw new InvalidOperationException("Monster strategy support activations exceed action attempts.");

        // Support activations are independent of resolved attacks.
        // A support skill may succeed even if its follow-up attack fails.
        // Do not add SupportSkillsUsed to ClassifiedAttacks.
    }

    private void ValidateDamage()
    {
        if (ActualDoTHPDamage > ActualPlayerHPDamage)
            throw new InvalidOperationException("Monster strategy DoT HP damage exceeds total HP damage.");

        if (ActualDirectHPDamage > DirectDamageDealt)
            throw new InvalidOperationException("Monster strategy actual direct damage exceeds resolved direct damage.");

        if (ActualDoTHPDamage > DoTDamageDealt)
            throw new InvalidOperationException("Monster strategy actual DoT damage exceeds resolved DoT damage.");

        if (ActualPlayerHPDamage > ResolvedDamageDealt)
            throw new InvalidOperationException("Monster strategy actual HP damage exceeds resolved damage.");

        if (DirectOverkill < 0 || DoTOverkill < 0 || TotalOverkill < 0)
            throw new InvalidOperationException("Negative monster strategy overkill.");

        if (TotalOverkill != DirectOverkill + DoTOverkill)
            throw new InvalidOperationException("Monster strategy overkill totals do not reconcile.");

        if (AttackAttempts == 0 &&
            (StandardDamageDealt != 0 || ElementalDamageDealt != 0 || ActualDirectHPDamage != 0))
        {
            throw new InvalidOperationException("Monster strategy direct damage recorded without resolved attacks.");
        }

        if (AttacksLanded == 0 && DirectDamageDealt != 0)
            throw new InvalidOperationException("Monster strategy direct damage recorded without landed attacks.");
    }

    private void ValidateDeathAttribution()
    {
        if (FatalEncountersPresent > EncountersPresent)
            throw new InvalidOperationException("Monster strategy fatal encounters exceed total encounters.");

        if (PlayerDeathsCaused != DirectPlayerKills + DoTPlayerKills)
            throw new InvalidOperationException("Monster strategy player deaths do not reconcile.");

        if (DirectPlayerKills > AttacksLanded)
            throw new InvalidOperationException("Monster strategy direct kills exceed landed attacks.");

        if (DoTPlayerKills > DamagingDoTTicks)
            throw new InvalidOperationException("Monster strategy DoT kills exceed damaging ticks.");

        if (PosthumousDoTPlayerKills > DoTPlayerKills)
            throw new InvalidOperationException("Monster strategy posthumous kills exceed DoT kills.");

        if (PlayerDeathsCaused > ActualPlayerHPDamage)
            throw new InvalidOperationException("Monster strategy kills exceed actual HP damage.");

        // Assumes DoT effects cannot persist between diagnostic encounters.
        if (PlayerDeathsCaused > FatalEncountersPresent)
            throw new InvalidOperationException("Monster strategy kills exceed fatal encounter exposure.");
    }

    private void ValidateDoT()
    {
        if (DamagingDoTTicks > DoTTicks)
            throw new InvalidOperationException("Monster strategy damaging DoT ticks exceed total ticks.");

        if (PosthumousDoTTicks > DoTTicks)
            throw new InvalidOperationException("Monster strategy posthumous ticks exceed total ticks.");

        if (PosthumousDoTDamage > DoTDamageDealt)
            throw new InvalidOperationException("Monster strategy posthumous damage exceeds total DoT damage.");

        if (PosthumousDoTPlayerKills > PosthumousDoTTicks)
            throw new InvalidOperationException("Monster strategy posthumous kills exceed posthumous ticks.");

        if (DoTDamagePrevented > RawDoTDamage + ValidationTolerance)
            throw new InvalidOperationException("Monster strategy prevented DoT damage exceeds raw damage.");

        if (MitigatedDoTDamage < -ValidationTolerance)
            throw new InvalidOperationException("Negative monster strategy mitigated DoT damage.");

        if (Math.Abs(MitigatedDoTDamage + DoTRoundingAdjustment - DoTDamageDealt) > ValidationTolerance)
            throw new InvalidOperationException("Monster strategy DoT damage conservation failed.");

        if (DoTDamageDealt < DamagingDoTTicks)
            throw new InvalidOperationException("Monster strategy resolved DoT damage is below damaging tick count.");

        if (DamagingDoTTicks == 0 && DoTDamageDealt != 0)
            throw new InvalidOperationException("Monster strategy DoT damage recorded without damaging ticks.");

        if (DoTTicks == 0 &&
            (RawDoTDamage != 0M || DoTDamagePrevented != 0M ||
             DoTDamageAmplified != 0M || DoTRoundingAdjustment != 0M ||
             DoTDamageDealt != 0 || ActualDoTHPDamage != 0 ||
             DoTPlayerKills != 0))
        {
            throw new InvalidOperationException("Monster strategy DoT observations recorded without ticks.");
        }

        if (PosthumousDoTTicks == 0 &&
            (PosthumousDoTDamage != 0 || PosthumousDoTPlayerKills != 0))
        {
            throw new InvalidOperationException("Monster strategy posthumous damage recorded without posthumous ticks.");
        }
    }

    private void ValidateSupport()
    {
        if (SupportSkillsUsed != HealingSkillsUsed + BuffSkillsUsed + DebuffSkillsUsed)
            throw new InvalidOperationException("Monster strategy support categories do not reconcile.");

        if (SupportTargets != SelfSupportTargets + AllySupportTargets + EnemySupportTargets)
            throw new InvalidOperationException("Monster strategy support target distribution does not reconcile.");

        if (HealingTargets < HealingSkillsUsed ||
            BuffTargets < BuffSkillsUsed ||
            DebuffTargets < DebuffSkillsUsed)
        {
            throw new InvalidOperationException("Monster strategy support target counts do not reconcile.");
        }

        if ((HealingSkillsUsed == 0 && HealingTargets != 0) ||
            (BuffSkillsUsed == 0 && BuffTargets != 0) ||
            (DebuffSkillsUsed == 0 && DebuffTargets != 0))
        {
            throw new InvalidOperationException("Monster strategy support targets recorded without activations.");
        }

        if (HealingTargets > SelfSupportTargets + AllySupportTargets)
            throw new InvalidOperationException("Monster strategy healing exceeds friendly support targets.");
    }

    private void ValidateHealing()
    {
        if (HealingRestored != SelfHealingRestored + AllyHealingRestored)
            throw new InvalidOperationException("Monster strategy healing distribution does not reconcile.");

        if (HealingPrevented > HealingRequested + ValidationTolerance)
            throw new InvalidOperationException("Monster strategy prevented healing exceeds requested healing.");

        if (HealingOverhealing > EffectiveHealingRequested + ValidationTolerance)
            throw new InvalidOperationException("Monster strategy overhealing exceeds effective healing.");

        if (ApplicableHealing < -ValidationTolerance)
            throw new InvalidOperationException("Negative monster strategy applicable healing.");

        if (Math.Abs(ApplicableHealing + HealingRoundingAdjustment - HealingRestored) > ValidationTolerance)
            throw new InvalidOperationException("Monster strategy healing conservation failed.");

        if (HealingRestored < HealingTargets)
            throw new InvalidOperationException("Monster strategy restored health is below successful healing target count.");

        if (HealingTargets == 0 &&
            (HealingRestored != 0 || HealingRequested != 0M ||
             HealingPrevented != 0M || HealingOverhealing != 0M ||
             HealingRoundingAdjustment != 0M))
        {
            throw new InvalidOperationException("Monster strategy healing recorded without healing targets.");
        }
    }

    private void ValidateModifiers()
    {
        ValidateModifierPower(BuffPowerRequested, BuffPowerApplicable, BuffPowerApplied, "buff");

        ValidateModifierPower(DebuffPowerRequested, DebuffPowerApplicable, DebuffPowerApplied, "debuff");

        if (SupportModifierDurationTotal < ModifierTargets)
            throw new InvalidOperationException("Monster strategy modifier duration is below modifier target count.");

        if (ModifierTargets == 0 && SupportModifierDurationTotal != 0)
            throw new InvalidOperationException("Monster strategy modifier duration recorded without modifier targets.");

        if (BuffTargets == 0 &&
            (BuffPowerRequested != 0M || BuffPowerApplicable != 0M || BuffPowerApplied != 0M))
        {
            throw new InvalidOperationException("Monster strategy buff power recorded without buff targets.");
        }

        if (DebuffTargets == 0 &&
            (DebuffPowerRequested != 0M || DebuffPowerApplicable != 0M || DebuffPowerApplied != 0M))
        {
            throw new InvalidOperationException("Monster strategy debuff power recorded without debuff targets.");
        }
    }

    private static void ValidateModifierPower(decimal requested, decimal applicable, decimal applied, string category)
    {
        if (requested < 0M || applicable < 0M || applied < 0M ||
            applicable > requested + ValidationTolerance ||
            applied > applicable + ValidationTolerance)
        {
            throw new InvalidOperationException($"Monster strategy {category} power does not reconcile.");
        }
    }

    private void ValidateModifierDistributions()
    {
        ValidateModifierDistribution(BuffTargetsByStat, BuffPowerByStat, BuffTargets, BuffPowerApplied, "buff");

        ValidateModifierDistribution(DebuffTargetsByStat, DebuffPowerByStat, DebuffTargets, DebuffPowerApplied, "debuff");
    }

    private static void ValidateModifierDistribution(Dictionary<StatType, long> targets,
        Dictionary<StatType, decimal> power, long expectedTargets, decimal expectedPower, string category)
    {
        if (targets.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0))
            throw new InvalidOperationException($"Invalid monster strategy {category} target distribution.");

        if (power.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value < 0M))
            throw new InvalidOperationException($"Invalid monster strategy {category} power distribution.");

        if (targets.ContainsKey(StatType.Health) || power.ContainsKey(StatType.Health))
            throw new InvalidOperationException($"Health restoration recorded as a {category} modifier.");

        if (targets.Values.Sum() != expectedTargets)
            throw new InvalidOperationException($"Monster strategy {category} target distribution does not reconcile.");

        if (Math.Abs(power.Values.Sum() - expectedPower) > ValidationTolerance)
            throw new InvalidOperationException($"Monster strategy {category} power distribution does not reconcile.");

        if (!targets.Keys.ToHashSet().SetEquals(power.Keys))
            throw new InvalidOperationException($"Monster strategy {category} target and power keys do not reconcile.");
    }

    #endregion

    #region Helpers

    private static decimal Ratio(decimal numerator, decimal denominator)
        => denominator == 0M ? 0M : numerator / denominator;

    private static void Increment<TKey>(Dictionary<TKey, long> dictionary, TKey key, long amount)
        where TKey : notnull
    {
        dictionary[key] = checked(dictionary.GetValueOrDefault(key) + amount);
    }

    private static void Increment<TKey>(Dictionary<TKey, decimal> dictionary, TKey key, decimal amount)
        where TKey : notnull
    {
        dictionary[key] = dictionary.GetValueOrDefault(key) + amount;
    }

    private static void MergeCounts<TKey>(Dictionary<TKey, long> target, Dictionary<TKey, long> source)
        where TKey : notnull
    {
        foreach (var (key, count) in source)
            Increment(target, key, count);
    }

    private static void MergeAmounts<TKey>(Dictionary<TKey, decimal> target, Dictionary<TKey, decimal> source)
        where TKey : notnull
    {
        foreach (var (key, amount) in source)
            Increment(target, key, amount);
    }

    #endregion
}