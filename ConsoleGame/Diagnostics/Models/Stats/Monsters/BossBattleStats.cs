using ConsoleGame.Diagnostics.Combat;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;
using DecimalMetric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Monsters;

public sealed class BossBattleStats
{
    private const decimal ValidationTolerance = 0.000001M;

    // Battle outcomes
    public int Attempts, Wins, Deaths, Stalls, Timeouts, EarlyDeaths;

    // Initiative
    public long InitiativeRounds, PlayerFirstRounds, ObservedCombatEncounters;
    public long PlayerFirstEncounters, InitiativeTies;

    public decimal PlayerEffectiveSpeedTotal, MonsterEffectiveSpeedTotal;
    public long PlayerEffectiveSpeedSamples, MonsterEffectiveSpeedSamples;

    // Enemy turns
    public long ExecutedEnemyTurns, ScheduledEnemyTurnsSkipped, EnemyActionsPreventedByDefeat;
    public long EnemyTurnsPreventedByDefeat, MonstersDefeatedBeforeFirstAction;

    // Attack outcomes
    public long EnemyAttackAttempts, EnemyAttacksLanded, DodgedEnemyAttacks, DodgedPlayerAttacks;

    // Combat effectiveness
    public long OneHitKills, OneRoundVictories, DamageFreeVictories;
    public long DiagnosticMonstersKilled, DirectHitKills, DotKills;
    public long BasicAttackResolvedDamage, ActualPlayerHPDamage;

    // Death attribution
    public long AttributedPlayerDeaths, UnattributedPlayerDeaths;
    public long DirectPlayerDeaths, DoTPlayerDeaths, PosthumousDoTPlayerDeaths;

    public long UnattributedDoTTicks, UnattributedDoTDamage, UnattributedDoTHPDamage;

    // Phase statistics
    public readonly BossPhaseBattleStats[] Phases = Enumerable.Range(0, MAXIMUM_PHASES)
        .Select(_ => new BossPhaseBattleStats())
        .ToArray();

    // General battle measurements
    public readonly Metric Rounds = new(), WinRounds = new(), DeathRounds = new();
    public readonly Metric HPRemoved = new(), Healing = new();
    public readonly Metric Direct = new(), Elemental = new(), OutDoT = new(), InDoT = new();

    // Consumables and equipment
    public readonly Metric HealthUses = new(), RepairUses = new(), ResourceUses = new();
    public readonly Metric WeaponBreaks = new(), ArmorBreaks = new(), NoWeaponTurns = new();

    // Player actions
    public readonly Metric Attacks = new(), Skills = new(), Ultimates = new();
    public readonly Metric UnaffordableSkills = new(), InferiorSkillsSkipped = new();

    // Recovery
    public readonly Metric HealthRestoredByConsumables = new(), HealthRestoredBySkills = new();
    public readonly Metric DurabilityRestored = new(), ResourceRestored = new();

    // Recovery losses
    public readonly Metric HealthWaste = new(), RepairWaste = new(), ResourceWaste = new();
    public readonly Metric HealthPrevented = new(), Overhealing = new();

    // Player consumable healing accounting
    public readonly Metric HealthRequested = new();
    public readonly Metric HealthRoundingAdjustment = new();

    // Player skill healing accounting
    public readonly Metric SkillHealingRequested = new();
    public readonly Metric SkillHealingPrevented = new();
    public readonly Metric SkillOverhealing = new();
    public readonly Metric SkillHealingWaste = new();
    public readonly Metric SkillHealingRoundingAdjustment = new();

    // Boss incoming damage
    public readonly Metric BossRawIncoming = new(), BossResolvedIncoming = new();
    public readonly Metric BossActualIncoming = new(), BossIncomingOverkill = new();

    // Boss support activations
    public readonly Metric BossSupportActivations = new();
    public readonly Metric BossHealingActions = new(), BossBuffActions = new(), BossDebuffActions = new();

    public readonly Metric BossHealingTargets = new(), BossBuffTargets = new(), BossDebuffTargets = new();

    // Boss healing
    public readonly Metric BossHealing = new();
    public readonly Metric BossHealingRequested = new(), BossHealingPrevented = new();
    public readonly Metric BossOverhealing = new(), BossHealingRoundingAdjustment = new();

    // Boss modifier effectiveness
    public readonly Metric BossBuffRequested = new(), BossBuffApplicable = new(), BossBuffApplied = new();
    public readonly Metric BossDebuffRequested = new(), BossDebuffApplicable = new(), BossDebuffApplied = new();
    public readonly Metric BossModifierDuration = new();

    // Phase-crossing rounds
    public readonly Metric PhaseCrossingRounds = new();

    // Detailed DoT statistics
    public readonly DoTCombatStats OutgoingDoT = new();
    public readonly DoTCombatStats IncomingDoT = new();

    // Economic observations
    public readonly DecimalMetric SupplyRetailValue = new(), ConsumedSupplyRetailValue = new();
    public readonly DecimalMetric PotentialGoldReward = new(), GearRetailValue = new(), EnchantCost = new();

    // Boss characteristics
    public readonly Metric BossOpeningHP = new(), BossOpeningAttack = new(), BossTotalPhaseHPReached = new();

    public readonly BossSnapshotStats Final = new();

    // Distributions
    public readonly List<int> RoundSamples = [];

    public readonly Dictionary<string, int> DeathSources = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> BossNames = new(StringComparer.OrdinalIgnoreCase);

    public readonly Dictionary<MonsterBehaviorType, int> BossBehaviors = new();
    public readonly Dictionary<MonsterBehaviorType, int> DeathsByBehavior = new();
    public readonly Dictionary<PlayerDeathCause, int> DeathCauses = new();
    public readonly Dictionary<ElementType, int> DoTDeathsByElement = new();

    public readonly Dictionary<string, int> BossSupportSkills = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> BossSupportTypes = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> BossBuffTargetsByStat = new();
    public readonly Dictionary<string, int> BossDebuffTargetsByStat = new();

    #region Calculated Statistics

    public decimal WinRate => Attempts == 0 ? 0M : (decimal)Wins / Attempts;
    public decimal DeathRate => Attempts == 0 ? 0M : (decimal)Deaths / Attempts;
    public decimal StallRate => Attempts == 0 ? 0M : (decimal)Stalls / Attempts;
    public decimal TimeoutRate => Attempts == 0 ? 0M : (decimal)Timeouts / Attempts;

    public decimal EarlyDeathRate => Deaths == 0 ? 0M : (decimal)EarlyDeaths / Deaths;

    public decimal PlayerFirstRoundProbability => InitiativeRounds == 0
        ? 0M
        : (decimal)PlayerFirstRounds / InitiativeRounds;

    public decimal PlayerFirstEncounterProbability => ObservedCombatEncounters == 0
        ? 0M
        : (decimal)PlayerFirstEncounters / ObservedCombatEncounters;

    public decimal MeanPlayerEffectiveSpeed => PlayerEffectiveSpeedSamples == 0
        ? 0M
        : PlayerEffectiveSpeedTotal / PlayerEffectiveSpeedSamples;

    public decimal MeanMonsterEffectiveSpeed => MonsterEffectiveSpeedSamples == 0
        ? 0M
        : MonsterEffectiveSpeedTotal / MonsterEffectiveSpeedSamples;

    public decimal EnemyAttackHitRate => EnemyAttackAttempts == 0
        ? 0M
        : (decimal)EnemyAttacksLanded / EnemyAttackAttempts;

    public decimal EnemyAttackDodgeRate => EnemyAttackAttempts == 0
        ? 0M
        : (decimal)DodgedEnemyAttacks / EnemyAttackAttempts;

    public decimal DamageFreeVictoryRate => Wins == 0 ? 0M : (decimal)DamageFreeVictories / Wins;

    public decimal AttributedDeathRate => Deaths == 0 ? 0M : (decimal)AttributedPlayerDeaths / Deaths;

    public decimal BossHealingEfficiency => BossHealingRequested.Sum == 0M
        ? 0M
        : BossHealing.Sum / BossHealingRequested.Sum;

    public decimal BossBuffApplicationRatio => BossBuffRequested.Sum == 0M
        ? 0M
        : BossBuffApplied.Sum / BossBuffRequested.Sum;

    public decimal BossDebuffApplicationRatio => BossDebuffRequested.Sum == 0M
        ? 0M
        : BossDebuffApplied.Sum / BossDebuffRequested.Sum;

    public decimal IncomingDoTShare => ActualPlayerHPDamage == 0
        ? 0M
        : (decimal)IncomingDoT.ActualHealthRemoved / ActualPlayerHPDamage;

    public decimal PhaseCrossingRoundRate => Rounds.Sum == 0M
        ? 0M
        : PhaseCrossingRounds.Sum / Rounds.Sum;

    public decimal TotalPlayerHealingRequested =>
        HealthRequested.Sum + SkillHealingRequested.Sum;

    public decimal TotalPlayerHealingPrevented =>
        HealthPrevented.Sum + SkillHealingPrevented.Sum;

    public decimal TotalPlayerOverhealing =>
        Overhealing.Sum + SkillOverhealing.Sum;

    public decimal TotalPlayerHealingWaste =>
        HealthWaste.Sum + SkillHealingWaste.Sum;

    public decimal TotalPlayerHealingRoundingAdjustment =>
        HealthRoundingAdjustment.Sum + SkillHealingRoundingAdjustment.Sum;

    public decimal PlayerConsumableHealingEfficiency =>
        HealthRequested.Sum == 0M ? 0M : HealthRestoredByConsumables.Sum / HealthRequested.Sum;

    public decimal PlayerSkillHealingEfficiency =>
        SkillHealingRequested.Sum == 0M ? 0M : HealthRestoredBySkills.Sum / SkillHealingRequested.Sum;

    public decimal PlayerHealingEfficiency =>
        TotalPlayerHealingRequested == 0M ? 0M : Healing.Sum / TotalPlayerHealingRequested;

    public decimal PlayerConsumableHealingShare =>
        Healing.Sum == 0M ? 0M : HealthRestoredByConsumables.Sum / Healing.Sum;

    public decimal PlayerSkillHealingShare =>
        Healing.Sum == 0M ? 0M : HealthRestoredBySkills.Sum / Healing.Sum;

    public decimal AveragePlayerHealingPerCharge =>
        HealthUses.Sum == 0M ? 0M : HealthRestoredByConsumables.Sum / HealthUses.Sum;

    public decimal AverageRequestedHealingPerCharge =>
        HealthUses.Sum == 0M ? 0M : HealthRequested.Sum / HealthUses.Sum;

    public decimal AverageHealingWastePerCharge =>
        HealthUses.Sum == 0M ? 0M : HealthWaste.Sum / HealthUses.Sum;

    public decimal BossAverageDamagePerAttack =>
        EnemyAttackAttempts == 0 ? 0M : BossResolvedIncoming.Sum / EnemyAttackAttempts;

    public decimal BossAverageDamagePerLandedAttack =>
        EnemyAttacksLanded == 0 ? 0M : BossResolvedIncoming.Sum / EnemyAttacksLanded;

    public decimal BossAverageHPRemovedPerAttack =>
        EnemyAttackAttempts == 0 ? 0M : BossActualIncoming.Sum / EnemyAttackAttempts;

    public decimal BossIncomingOverkillRate =>
        BossResolvedIncoming.Sum == 0M ? 0M : BossIncomingOverkill.Sum / BossResolvedIncoming.Sum;

    public decimal BossAverageHealingPerActivation =>
        BossHealingActions.Sum == 0M ? 0M : BossHealing.Sum / BossHealingActions.Sum;

    public decimal BossAverageHealingPerTarget =>
        BossHealingTargets.Sum == 0M ? 0M : BossHealing.Sum / BossHealingTargets.Sum;

    public decimal BossHealingWaste =>
        BossHealingPrevented.Sum + BossOverhealing.Sum;

    public decimal BossHealingWasteRate =>
        BossHealingRequested.Sum == 0M ? 0M : BossHealingWaste / BossHealingRequested.Sum;

    public decimal BossBuffApplicabilityRatio =>
        BossBuffRequested.Sum == 0M ? 0M : BossBuffApplicable.Sum / BossBuffRequested.Sum;

    public decimal BossDebuffApplicabilityRatio =>
        BossDebuffRequested.Sum == 0M ? 0M : BossDebuffApplicable.Sum / BossDebuffRequested.Sum;

    public decimal BossBuffApplicationEfficiency =>
        BossBuffApplicable.Sum == 0M ? 0M : BossBuffApplied.Sum / BossBuffApplicable.Sum;

    public decimal BossDebuffApplicationEfficiency =>
        BossDebuffApplicable.Sum == 0M ? 0M : BossDebuffApplied.Sum / BossDebuffApplicable.Sum;

    public decimal AverageBossModifierDuration =>
        BossBuffTargets.Sum + BossDebuffTargets.Sum == 0M
            ? 0M
            : BossModifierDuration.Sum / (BossBuffTargets.Sum + BossDebuffTargets.Sum);

    public decimal PlayerHealingWasteRate =>
        TotalPlayerHealingRequested == 0M ? 0M : TotalPlayerHealingWaste / TotalPlayerHealingRequested;

    public decimal SupplyConsumptionRate =>
        SupplyRetailValue.Sum == 0M ? 0M : ConsumedSupplyRetailValue.Sum / SupplyRetailValue.Sum;

    #endregion

    #region Battle Aggregation

    public void Add(string bossName, EncounterOutcome outcome, CombatEnduranceStats s,
        DiagnosticBossBattleObserver observer, decimal supplyValue, decimal consumedSupplyValue,
        decimal gearValue, decimal enchantCost, decimal reward)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bossName);
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(observer);

        if (!Enum.IsDefined(outcome))
            throw new ArgumentOutOfRangeException(nameof(outcome));

        ArgumentOutOfRangeException.ThrowIfNegative(supplyValue);
        ArgumentOutOfRangeException.ThrowIfNegative(consumedSupplyValue);
        ArgumentOutOfRangeException.ThrowIfNegative(gearValue);
        ArgumentOutOfRangeException.ThrowIfNegative(enchantCost);
        ArgumentOutOfRangeException.ThrowIfNegative(reward);

        if (consumedSupplyValue > supplyValue + ValidationTolerance)
            throw new InvalidOperationException("Consumed supply value exceeds opening supply value.");

        s.ValidateCombatAccounting();

        s.OutgoingDoT.ValidateCompleteHealthAccounting();
        s.IncomingDoT.ValidateCompleteHealthAccounting();

        var entered = observer.Phases.OfType<BossPhaseObservation>().ToArray();

        if (entered.Length == 0)
            throw new InvalidOperationException("Boss battle has no entered phases.");

        foreach (var phase in entered)
            phase.Validate();

        if (entered[^1].TerminalOutcome != outcome)
            throw new InvalidOperationException("Boss battle outcome does not match the final phase outcome.");

        var final = observer.Final;

        RecordOutcome(outcome, s, observer);
        RecordInitiative(s);
        RecordCombatEffectiveness(s);
        RecordDeathAttribution(s);

        foreach (var (key, stats) in s.StrategyStats)
            GetStrategyStats(key).Merge(stats);

        RecordCombatMeasurements(s);
        RecordRecovery(s);
        RecordBossActivity(entered);
        RecordEconomy(supplyValue, consumedSupplyValue, gearValue, enchantCost, reward);

        OutgoingDoT.Merge(s.OutgoingDoT);
        IncomingDoT.Merge(s.IncomingDoT);

        Final.Add(final);

        BossOpeningHP.Add(entered[0].Entry.BossMaxHP);
        BossOpeningAttack.Add(entered[0].Entry.BossAttack);
        BossTotalPhaseHPReached.Add(entered.Sum(p => (long)p.Entry.BossMaxHP));

        Increment(BossNames, bossName);
        Increment(BossBehaviors, observer.BossBehavior);

        for (var i = 0; i < Phases.Length; i++)
        {
            if (observer.Phases[i] is { } phase)
                Phases[i].Add(phase);
        }
    }

    private void RecordOutcome(EncounterOutcome outcome, CombatEnduranceStats s, DiagnosticBossBattleObserver observer)
    {
        Attempts++;

        switch (outcome)
        {
            case EncounterOutcome.Victory:
                Wins++;
                WinRounds.Add(s.Rounds);
                break;

            case EncounterOutcome.Death:
                Deaths++;
                DeathRounds.Add(s.Rounds);
                RecordDeathSource(observer);
                break;

            case EncounterOutcome.WeaponlessStall:
            case EncounterOutcome.Stall:
                Stalls++;
                break;

            case EncounterOutcome.Timeout:
                Timeouts++;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(outcome));
        }

        EarlyDeaths += s.DeathBeforeFirstAction;
    }

    private void RecordInitiative(CombatEnduranceStats s)
    {
        InitiativeRounds += s.InitiativeRounds;
        PlayerFirstRounds += s.PlayerFirstRounds;

        ObservedCombatEncounters += s.ObservedCombatEncounters;
        PlayerFirstEncounters += s.PlayerFirstEncounters;

        InitiativeTies += s.InitiativeTies;

        PlayerEffectiveSpeedTotal += s.PlayerEffectiveSpeedTotal;
        PlayerEffectiveSpeedSamples += s.PlayerEffectiveSpeedSamples;

        MonsterEffectiveSpeedTotal += s.MonsterEffectiveSpeedTotal;
        MonsterEffectiveSpeedSamples += s.MonsterEffectiveSpeedSamples;
    }

    private void RecordCombatEffectiveness(CombatEnduranceStats s)
    {
        ExecutedEnemyTurns += s.ExecutedEnemyTurns;
        ScheduledEnemyTurnsSkipped += s.ScheduledEnemyTurnsSkipped;

        EnemyActionsPreventedByDefeat += s.EnemyActionsPreventedByDefeat;
        EnemyTurnsPreventedByDefeat += s.EnemyTurnsPreventedByDefeat;

        MonstersDefeatedBeforeFirstAction += s.MonstersDefeatedBeforeFirstAction;

        EnemyAttackAttempts += s.EnemyAttackAttempts;
        EnemyAttacksLanded += s.EnemyAttacksLanded;

        DodgedEnemyAttacks += s.DodgedEnemyAttacks;
        DodgedPlayerAttacks += s.DodgedPlayerAttacks;

        OneHitKills += s.OneHitKills;
        OneRoundVictories += s.OneRoundVictories;
        DamageFreeVictories += s.DamageFreeVictories;

        DiagnosticMonstersKilled += s.DiagnosticMonstersKilled;
        DirectHitKills += s.DirectHitKills;
        DotKills += s.DotKills;

        BasicAttackResolvedDamage += s.BasicAttackResolvedDamage;
        ActualPlayerHPDamage += s.ActualPlayerHPDamage;
    }

    private void RecordDeathAttribution(CombatEnduranceStats s)
    {
        AttributedPlayerDeaths += s.AttributedPlayerDeaths;
        UnattributedPlayerDeaths += s.UnattributedPlayerDeaths;

        DirectPlayerDeaths += s.StrategyStats.Values.Sum(x => x.DirectPlayerKills);
        DoTPlayerDeaths += s.StrategyStats.Values.Sum(x => x.DoTPlayerKills);
        PosthumousDoTPlayerDeaths += s.StrategyStats.Values.Sum(x => x.PosthumousDoTPlayerKills);

        UnattributedDoTTicks += s.UnattributedDoTTicks;
        UnattributedDoTDamage += s.UnattributedDoTDamage;
        UnattributedDoTHPDamage += s.UnattributedDoTHPDamage;
    }

    private void RecordDeathSource(DiagnosticBossBattleObserver observer)
    {
        var attribution = observer.DeathAttribution;

        Increment(DeathSources, GetDeathSource(observer));
        Increment(DeathCauses, attribution?.Cause ?? PlayerDeathCause.Unknown);

        if (attribution?.HasMonsterAttribution == true && attribution.Behavior is { } behavior)
            Increment(DeathsByBehavior, behavior);

        if (attribution?.Cause == PlayerDeathCause.ElementalDoT && attribution.Element is { } element)
            Increment(DoTDeathsByElement, element);
    }

    private static string GetDeathSource(DiagnosticBossBattleObserver observer)
    {
        var attribution = observer.DeathAttribution;

        if (attribution == null)
            return observer.LethalBossAction ?? "Unattributed combat death";

        return attribution.Cause switch
        {
            PlayerDeathCause.BasicAttack when attribution.PrecedingSupportSkillName != null =>
                $"Basic after support: {attribution.PrecedingSupportSkillName}",

            PlayerDeathCause.BasicAttack => "Basic attack",
            PlayerDeathCause.DamageSkill => $"Damage skill: {attribution.SkillName}",
            PlayerDeathCause.UltimateSkill => $"Ultimate: {attribution.SkillName}",
            PlayerDeathCause.BossSkill => $"Signature: {attribution.SkillName}",
            PlayerDeathCause.ElementalDoT => $"DoT: {attribution.Element}",

            _ => observer.LethalBossAction ?? "Unattributed combat death"
        };
    }

    private void RecordCombatMeasurements(CombatEnduranceStats s)
    {
        Rounds.Add(s.Rounds);
        RoundSamples.Add(s.Rounds);

        HPRemoved.Add(s.HealthLost);
        Healing.Add(s.HealthRestored);

        Direct.Add(s.DamageDealt);
        Elemental.Add(s.ElementalDamageDealt);

        OutDoT.Add(s.OutgoingDoT.FinalDamage);
        InDoT.Add(s.IncomingDoT.FinalDamage);

        HealthUses.Add(s.HealthUses);
        RepairUses.Add(s.RepairUses);
        ResourceUses.Add(s.ResourceUses);

        WeaponBreaks.Add(s.WeaponBreaks);
        ArmorBreaks.Add(s.ArmorBreaks);
        NoWeaponTurns.Add(s.NoWeaponTurns);

        Attacks.Add(s.Attacks);
        Skills.Add(s.Skills);
        Ultimates.Add(s.Ultimates);

        UnaffordableSkills.Add(s.UnaffordableSkills);
        InferiorSkillsSkipped.Add(s.InferiorSkillsSkipped);
    }

    private void RecordRecovery(CombatEnduranceStats s)
    {
        HealthRestoredByConsumables.Add(s.HealthRestoredByConsumables);
        HealthRestoredBySkills.Add(s.HealthRestoredBySkills);

        DurabilityRestored.Add(s.DurabilityRestored);
        ResourceRestored.Add(s.ResourceRestored);

        HealthWaste.Add(s.HealthPowerWasted);
        RepairWaste.Add(s.RepairPowerWasted);
        ResourceWaste.Add(s.ResourcePowerWasted);

        HealthPrevented.Add(s.HealthPowerPreventedByEffects);
        Overhealing.Add(s.HealthPowerLostToOverhealing);

        HealthRequested.Add(s.HealthPowerRequested);
        HealthRoundingAdjustment.Add(s.HealthRoundingAdjustment);

        SkillHealingRequested.Add(s.SkillHealingRequested);
        SkillHealingPrevented.Add(s.SkillHealingPreventedByEffects);
        SkillOverhealing.Add(s.SkillHealingLostToOverhealing);
        SkillHealingWaste.Add(s.SkillHealingPowerWasted);
        SkillHealingRoundingAdjustment.Add(s.SkillHealingRoundingAdjustment);
    }

    private void RecordBossActivity(IReadOnlyList<BossPhaseObservation> phases)
    {
        BossRawIncoming.Add(phases.Sum(p => p.IncomingRaw));
        BossResolvedIncoming.Add(phases.Sum(p => p.IncomingResolved));
        BossActualIncoming.Add(phases.Sum(p => p.IncomingHPRemoved));
        BossIncomingOverkill.Add(phases.Sum(p => p.IncomingOverkill));

        BossSupportActivations.Add(phases.Sum(p => (long)p.SupportActivations));

        BossHealingActions.Add(phases.Sum(p => (long)p.HealingActions));
        BossBuffActions.Add(phases.Sum(p => (long)p.BuffActions));
        BossDebuffActions.Add(phases.Sum(p => (long)p.DebuffActions));

        BossHealingTargets.Add(phases.Sum(p => (long)p.HealingTargets));
        BossBuffTargets.Add(phases.Sum(p => (long)p.BuffTargets));
        BossDebuffTargets.Add(phases.Sum(p => (long)p.DebuffTargets));

        BossHealing.Add(phases.Sum(p => p.BossHealing));
        BossHealingRequested.Add(phases.Sum(p => p.BossHealingRequested));
        BossHealingPrevented.Add(phases.Sum(p => p.BossHealingPrevented));
        BossOverhealing.Add(phases.Sum(p => p.BossOverhealing));
        BossHealingRoundingAdjustment.Add(phases.Sum(p => p.BossHealingRoundingAdjustment));

        BossBuffRequested.Add(phases.Sum(p => p.BuffPowerRequested));
        BossBuffApplicable.Add(phases.Sum(p => p.BuffPowerApplicable));
        BossBuffApplied.Add(phases.Sum(p => p.BuffPowerApplied));

        BossDebuffRequested.Add(phases.Sum(p => p.DebuffPowerRequested));
        BossDebuffApplicable.Add(phases.Sum(p => p.DebuffPowerApplicable));
        BossDebuffApplied.Add(phases.Sum(p => p.DebuffPowerApplied));

        BossModifierDuration.Add(phases.Sum(p => p.SupportModifierDurationTotal));
        PhaseCrossingRounds.Add(phases.Sum(p => (long)p.PhaseCrossingRounds));

        foreach (var phase in phases)
        {
            MergeCounts(BossSupportSkills, phase.SupportSkills);
            MergeCounts(BossSupportTypes, phase.SupportTypes);

            MergeCounts(BossBuffTargetsByStat, phase.BuffTargetsByStat);
            MergeCounts(BossDebuffTargetsByStat, phase.DebuffTargetsByStat);
        }
    }

    private void RecordEconomy(decimal supplyValue, decimal consumedSupplyValue, decimal gearValue, decimal enchantCost,
        decimal reward)
    {
        SupplyRetailValue.Add(supplyValue);
        ConsumedSupplyRetailValue.Add(consumedSupplyValue);

        GearRetailValue.Add(gearValue);
        EnchantCost.Add(enchantCost);

        PotentialGoldReward.Add(reward);
    }

    #endregion

    #region Metric Collections

    private Metric[] SignedMetrics =>
    [
        HealthRoundingAdjustment,
        SkillHealingRoundingAdjustment,
        BossHealingRoundingAdjustment
    ];

    private Metric[] RequiredMetrics =>
    [
        Rounds, HPRemoved, Healing, Direct, Elemental, OutDoT, InDoT,

        HealthUses, RepairUses, ResourceUses,
        WeaponBreaks, ArmorBreaks, NoWeaponTurns,

        Attacks, Skills, Ultimates,
        UnaffordableSkills, InferiorSkillsSkipped,

        HealthRestoredByConsumables, HealthRestoredBySkills,
        DurabilityRestored, ResourceRestored,

        HealthRequested,

        SkillHealingRequested,
        SkillHealingPrevented,
        SkillOverhealing,
        SkillHealingWaste,

        HealthWaste, RepairWaste, ResourceWaste,
        HealthPrevented, Overhealing,

        BossRawIncoming, BossResolvedIncoming,
        BossActualIncoming, BossIncomingOverkill,

        BossSupportActivations,
        BossHealingActions, BossBuffActions, BossDebuffActions,
        BossHealingTargets, BossBuffTargets, BossDebuffTargets,

        BossHealing, BossHealingRequested, BossHealingPrevented, BossOverhealing,

        BossBuffRequested, BossBuffApplicable, BossBuffApplied,
        BossDebuffRequested, BossDebuffApplicable, BossDebuffApplied,

        BossModifierDuration, PhaseCrossingRounds,

        BossOpeningHP, BossOpeningAttack, BossTotalPhaseHPReached
    ];

    private DecimalMetric[] EconomicMetrics =>
    [
        SupplyRetailValue, ConsumedSupplyRetailValue,
        PotentialGoldReward, GearRetailValue, EnchantCost
    ];

    #endregion

    #region Merging

    public void Merge(BossBattleStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge boss battle statistics into themselves.", nameof(other));

        other.Validate();

        checked
        {
            Attempts += other.Attempts;
            Wins += other.Wins;
            Deaths += other.Deaths;
            Stalls += other.Stalls;
            Timeouts += other.Timeouts;
            EarlyDeaths += other.EarlyDeaths;

            InitiativeRounds += other.InitiativeRounds;
            PlayerFirstRounds += other.PlayerFirstRounds;
            ObservedCombatEncounters += other.ObservedCombatEncounters;
            PlayerFirstEncounters += other.PlayerFirstEncounters;
            InitiativeTies += other.InitiativeTies;

            PlayerEffectiveSpeedTotal += other.PlayerEffectiveSpeedTotal;
            PlayerEffectiveSpeedSamples += other.PlayerEffectiveSpeedSamples;
            MonsterEffectiveSpeedTotal += other.MonsterEffectiveSpeedTotal;
            MonsterEffectiveSpeedSamples += other.MonsterEffectiveSpeedSamples;

            ExecutedEnemyTurns += other.ExecutedEnemyTurns;
            ScheduledEnemyTurnsSkipped += other.ScheduledEnemyTurnsSkipped;
            EnemyActionsPreventedByDefeat += other.EnemyActionsPreventedByDefeat;
            EnemyTurnsPreventedByDefeat += other.EnemyTurnsPreventedByDefeat;
            MonstersDefeatedBeforeFirstAction += other.MonstersDefeatedBeforeFirstAction;

            EnemyAttackAttempts += other.EnemyAttackAttempts;
            EnemyAttacksLanded += other.EnemyAttacksLanded;
            DodgedEnemyAttacks += other.DodgedEnemyAttacks;
            DodgedPlayerAttacks += other.DodgedPlayerAttacks;

            OneHitKills += other.OneHitKills;
            OneRoundVictories += other.OneRoundVictories;
            DamageFreeVictories += other.DamageFreeVictories;

            DiagnosticMonstersKilled += other.DiagnosticMonstersKilled;
            DirectHitKills += other.DirectHitKills;
            DotKills += other.DotKills;

            BasicAttackResolvedDamage += other.BasicAttackResolvedDamage;
            ActualPlayerHPDamage += other.ActualPlayerHPDamage;

            AttributedPlayerDeaths += other.AttributedPlayerDeaths;
            UnattributedPlayerDeaths += other.UnattributedPlayerDeaths;

            DirectPlayerDeaths += other.DirectPlayerDeaths;
            DoTPlayerDeaths += other.DoTPlayerDeaths;
            PosthumousDoTPlayerDeaths += other.PosthumousDoTPlayerDeaths;

            UnattributedDoTTicks += other.UnattributedDoTTicks;
            UnattributedDoTDamage += other.UnattributedDoTDamage;
            UnattributedDoTHPDamage += other.UnattributedDoTHPDamage;
        }

        var metrics = RequiredMetrics;
        var otherMetrics = other.RequiredMetrics;

        for (var i = 0; i < metrics.Length; i++)
            metrics[i].Merge(otherMetrics[i]);

        var economicMetrics = EconomicMetrics;
        var otherEconomicMetrics = other.EconomicMetrics;

        for (var i = 0; i < economicMetrics.Length; i++)
            economicMetrics[i].Merge(otherEconomicMetrics[i]);

        // Conditional measurements
        WinRounds.Merge(other.WinRounds);
        DeathRounds.Merge(other.DeathRounds);

        // Signed measurements
        var signedMetrics = SignedMetrics;
        var otherSignedMetrics = other.SignedMetrics;

        for (var i = 0; i < signedMetrics.Length; i++)
            signedMetrics[i].Merge(otherSignedMetrics[i]);

        Final.Merge(other.Final);

        OutgoingDoT.Merge(other.OutgoingDoT);
        IncomingDoT.Merge(other.IncomingDoT);

        foreach (var (key, stats) in other.StrategyStats)
            GetStrategyStats(key).Merge(stats);

        RoundSamples.AddRange(other.RoundSamples);

        MergeCounts(DeathSources, other.DeathSources);
        MergeCounts(BossNames, other.BossNames);

        MergeDistribution(BossBehaviors, other.BossBehaviors);
        MergeDistribution(DeathsByBehavior, other.DeathsByBehavior);
        MergeDistribution(DeathCauses, other.DeathCauses);
        MergeDistribution(DoTDeathsByElement, other.DoTDeathsByElement);

        MergeCounts(BossSupportSkills, other.BossSupportSkills);
        MergeCounts(BossSupportTypes, other.BossSupportTypes);
        MergeCounts(BossBuffTargetsByStat, other.BossBuffTargetsByStat);
        MergeCounts(BossDebuffTargetsByStat, other.BossDebuffTargetsByStat);

        for (var i = 0; i < Phases.Length; i++)
            Phases[i].Merge(other.Phases[i]);
    }

    private static void MergeDistribution<TKey>(Dictionary<TKey, int> target, Dictionary<TKey, int> source)
        where TKey : notnull
    {
        foreach (var (key, count) in source)
            target[key] = checked(target.GetValueOrDefault(key) + count);
    }

    #endregion

    #region Validation

    public void Validate()
    {
        ValidateOutcomes();
        ValidateSamples();
        ValidateInitiative();
        ValidateCombatEffectiveness();
        ValidateDamage();
        ValidateSupport();
        ValidateHealing();
        ValidateModifiers();
        ValidateDeathAttribution();
        ValidateEconomy();
        ValidateDistributions();
        ValidatePhases();
        ValidateStrategies();

        OutgoingDoT.Validate();
        IncomingDoT.Validate();
    }

    private void ValidateOutcomes()
    {
        if (Attempts < 0 || Wins < 0 || Deaths < 0 ||
            Stalls < 0 || Timeouts < 0 || EarlyDeaths < 0)
        {
            throw new InvalidOperationException("Negative boss battle outcome counters.");
        }

        if (Attempts != (long)Wins + Deaths + Stalls + Timeouts)
            throw new InvalidOperationException("Boss battle outcomes do not reconcile.");

        if (EarlyDeaths > Deaths)
            throw new InvalidOperationException("Early boss battle deaths exceed total deaths.");

        if (WinRounds.Count != Wins || DeathRounds.Count != Deaths)
            throw new InvalidOperationException("Boss battle outcome round samples do not reconcile.");
    }

    private void ValidateSamples()
    {
        if (RequiredMetrics.Any(m => m.Count != Attempts || (m.Count > 0 && m.Minimum < 0M)))
            throw new InvalidOperationException("Boss battle metric samples do not reconcile.");

        if (SignedMetrics.Any(metric => metric.Count != Attempts))
            throw new InvalidOperationException("Boss battle signed metric samples do not reconcile.");

        if ((WinRounds.Count > 0 && WinRounds.Minimum < 0M) ||
            (DeathRounds.Count > 0 && DeathRounds.Minimum < 0M))
        {
            throw new InvalidOperationException("Negative boss battle round samples.");
        }

        if (RoundSamples.Count != Attempts ||
            RoundSamples.Any(rounds => rounds < 0) ||
            RoundSamples.Sum(rounds => (long)rounds) != Rounds.Sum)
        {
            throw new InvalidOperationException("Boss battle round observations do not reconcile.");
        }

        Final.Validate(Attempts);
    }

    private void ValidateInitiative()
    {
        if (InitiativeRounds < 0 || PlayerFirstRounds < 0 ||
            ObservedCombatEncounters < 0 || PlayerFirstEncounters < 0 ||
            InitiativeTies < 0 || PlayerEffectiveSpeedSamples < 0 ||
            MonsterEffectiveSpeedSamples < 0 ||
            PlayerEffectiveSpeedTotal < 0M || MonsterEffectiveSpeedTotal < 0M)
        {
            throw new InvalidOperationException("Negative boss battle initiative observations.");
        }

        if (PlayerFirstRounds > InitiativeRounds ||
            InitiativeTies > InitiativeRounds ||
            InitiativeRounds > Rounds.Sum ||
            PlayerFirstEncounters > ObservedCombatEncounters ||
            ObservedCombatEncounters > Attempts)
        {
            throw new InvalidOperationException("Boss battle initiative counters do not reconcile.");
        }

        if (PlayerEffectiveSpeedSamples != InitiativeRounds ||
            MonsterEffectiveSpeedSamples != InitiativeRounds)
        {
            throw new InvalidOperationException("Boss battle initiative speed samples do not reconcile.");
        }

        if ((PlayerEffectiveSpeedSamples == 0 && PlayerEffectiveSpeedTotal != 0M) ||
            (MonsterEffectiveSpeedSamples == 0 && MonsterEffectiveSpeedTotal != 0M))
        {
            throw new InvalidOperationException("Boss battle speed totals recorded without samples.");
        }
    }

    private void ValidateCombatEffectiveness()
    {
        long[] counters =
        [
            ExecutedEnemyTurns, ScheduledEnemyTurnsSkipped,
            EnemyActionsPreventedByDefeat, EnemyTurnsPreventedByDefeat,
            MonstersDefeatedBeforeFirstAction,

            EnemyAttackAttempts, EnemyAttacksLanded,
            DodgedEnemyAttacks, DodgedPlayerAttacks,

            OneHitKills, OneRoundVictories, DamageFreeVictories,
            DiagnosticMonstersKilled, DirectHitKills, DotKills,
            BasicAttackResolvedDamage, ActualPlayerHPDamage
        ];

        if (counters.Any(value => value < 0))
            throw new InvalidOperationException("Negative boss battle combat observations.");

        if (EnemyAttackAttempts != EnemyAttacksLanded + DodgedEnemyAttacks)
            throw new InvalidOperationException("Boss battle attack observations do not reconcile.");

        if (EnemyTurnsPreventedByDefeat != ScheduledEnemyTurnsSkipped + EnemyActionsPreventedByDefeat)
            throw new InvalidOperationException("Boss battle prevented turns do not reconcile.");

        if (OneRoundVictories > Wins || DamageFreeVictories > Wins)
            throw new InvalidOperationException("Boss battle victory observations do not reconcile.");

        if (OneHitKills > DirectHitKills ||
            DirectHitKills + DotKills > DiagnosticMonstersKilled ||
            MonstersDefeatedBeforeFirstAction > DiagnosticMonstersKilled)
        {
            throw new InvalidOperationException("Boss battle defeat observations do not reconcile.");
        }

        if (DiagnosticMonstersKilled != Wins)
            throw new InvalidOperationException("Boss defeats do not reconcile with battle victories.");

        if (Ultimates.Sum > Skills.Sum)
            throw new InvalidOperationException("Boss battle ultimate observations do not reconcile.");
    }

    private void ValidateDamage()
    {
        if (Elemental.Sum > Direct.Sum)
            throw new InvalidOperationException("Boss battle elemental damage exceeds direct damage.");

        if (BossResolvedIncoming.Sum != BossActualIncoming.Sum + BossIncomingOverkill.Sum)
            throw new InvalidOperationException("Boss battle incoming damage conservation failed.");

        if (OutDoT.Sum != OutgoingDoT.FinalDamage ||
            InDoT.Sum != IncomingDoT.FinalDamage)
        {
            throw new InvalidOperationException("Boss battle DoT damage totals do not reconcile.");
        }

        if (ActualPlayerHPDamage != BossActualIncoming.Sum + IncomingDoT.ActualHealthRemoved)
            throw new InvalidOperationException("Boss battle actual HP damage does not reconcile.");

        if (DotKills != OutgoingDoT.LethalTicks)
            throw new InvalidOperationException("Boss battle DoT kills do not reconcile.");

        OutgoingDoT.ValidateCompleteHealthAccounting();
        IncomingDoT.ValidateCompleteHealthAccounting();

        if (PhaseCrossingRounds.Sum > Rounds.Sum)
            throw new InvalidOperationException("Boss phase-crossing rounds exceed battle rounds.");
    }

    private void ValidateSupport()
    {
        if (BossSupportActivations.Sum != BossHealingActions.Sum + BossBuffActions.Sum + BossDebuffActions.Sum)
            throw new InvalidOperationException("Boss battle support categories do not reconcile.");

        if (BossSupportSkills.Values.Sum(count => (long)count) != BossSupportActivations.Sum ||
            BossSupportTypes.Values.Sum(count => (long)count) != BossSupportActivations.Sum)
        {
            throw new InvalidOperationException("Boss battle support distributions do not reconcile.");
        }

        if (BossHealingTargets.Sum < BossHealingActions.Sum ||
            BossBuffTargets.Sum < BossBuffActions.Sum ||
            BossDebuffTargets.Sum < BossDebuffActions.Sum)
        {
            throw new InvalidOperationException("Boss battle support targets do not reconcile.");
        }
    }

    private void ValidateHealing()
    {
        ValidateBossHealing();
        ValidatePlayerHealing();
    }

    private void ValidateBossHealing()
    {
        ValidateHealingConservation(
            BossHealingRequested.Sum,
            BossHealingPrevented.Sum,
            BossOverhealing.Sum,
            BossHealingRoundingAdjustment.Sum,
            BossHealing.Sum,
            "Boss");

        if (BossHealing.Sum < BossHealingTargets.Sum)
            throw new InvalidOperationException("Boss battle healing is below successful healing target count.");

        if (BossHealingTargets.Sum == 0M &&
            (BossHealing.Sum != 0M ||
             BossHealingRequested.Sum != 0M ||
             BossHealingPrevented.Sum != 0M ||
             BossOverhealing.Sum != 0M ||
             BossHealingRoundingAdjustment.Sum != 0M))
        {
            throw new InvalidOperationException("Boss battle healing recorded without healing targets.");
        }
    }

    private void ValidatePlayerHealing()
    {
        ValidateHealingConservation(
            HealthRequested.Sum,
            HealthPrevented.Sum,
            Overhealing.Sum,
            HealthRoundingAdjustment.Sum,
            HealthRestoredByConsumables.Sum,
            "Player consumable");

        ValidateHealingConservation(
            SkillHealingRequested.Sum,
            SkillHealingPrevented.Sum,
            SkillOverhealing.Sum,
            SkillHealingRoundingAdjustment.Sum,
            HealthRestoredBySkills.Sum,
            "Player skill");

        if (Math.Abs(HealthWaste.Sum - HealthPrevented.Sum - Overhealing.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Boss battle player consumable healing waste does not reconcile.");

        if (Math.Abs(SkillHealingWaste.Sum - SkillHealingPrevented.Sum - SkillOverhealing.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Boss battle player skill healing waste does not reconcile.");

        if (Healing.Sum != HealthRestoredByConsumables.Sum + HealthRestoredBySkills.Sum)
            throw new InvalidOperationException("Boss battle player healing sources do not reconcile.");

        ValidateHealingConservation(
            TotalPlayerHealingRequested,
            TotalPlayerHealingPrevented,
            TotalPlayerOverhealing,
            TotalPlayerHealingRoundingAdjustment,
            Healing.Sum,
            "Combined player");

        if (HealthUses.Sum == 0M &&
            (HealthRestoredByConsumables.Sum != 0M ||
             HealthRequested.Sum != 0M ||
             HealthWaste.Sum != 0M ||
             HealthRoundingAdjustment.Sum != 0M))
        {
            throw new InvalidOperationException("Boss battle consumable healing recorded without consumed charges.");
        }
    }

    private static void ValidateHealingConservation(decimal requested, decimal prevented, decimal overhealing,
        decimal rounding, decimal restored, string category)
    {
        if (requested < 0M || prevented < 0M || overhealing < 0M || restored < 0M)
            throw new InvalidOperationException($"{category} healing contains negative observations.");

        if (prevented + overhealing > requested + ValidationTolerance)
            throw new InvalidOperationException($"{category} healing waste exceeds requested healing.");

        if (Math.Abs(requested - prevented - overhealing + rounding - restored) > ValidationTolerance)
            throw new InvalidOperationException($"{category} healing conservation failed.");
    }

    private void ValidateModifiers()
    {
        ValidateModifierPower(BossBuffRequested, BossBuffApplicable, BossBuffApplied, "buff");
        ValidateModifierPower(BossDebuffRequested, BossDebuffApplicable, BossDebuffApplied, "debuff");

        if (BossBuffTargetsByStat.Values.Sum(count => (long)count) != BossBuffTargets.Sum ||
            BossDebuffTargetsByStat.Values.Sum(count => (long)count) != BossDebuffTargets.Sum)
        {
            throw new InvalidOperationException("Boss battle modifier distributions do not reconcile.");
        }

        var modifierTargets = BossBuffTargets.Sum + BossDebuffTargets.Sum;

        if (BossModifierDuration.Sum < modifierTargets ||
            (modifierTargets == 0M && BossModifierDuration.Sum != 0M))
        {
            throw new InvalidOperationException("Boss battle modifier durations do not reconcile.");
        }
    }

    private static void ValidateModifierPower(Metric requested, Metric applicable, Metric applied, string category)
    {
        if (applicable.Sum > requested.Sum + ValidationTolerance ||
            applied.Sum > applicable.Sum + ValidationTolerance)
        {
            throw new InvalidOperationException($"Boss battle {category} power does not reconcile.");
        }
    }

    private void ValidateDeathAttribution()
    {
        long[] counters =
        [
            AttributedPlayerDeaths, UnattributedPlayerDeaths,
            DirectPlayerDeaths, DoTPlayerDeaths, PosthumousDoTPlayerDeaths,

            UnattributedDoTTicks, UnattributedDoTDamage, UnattributedDoTHPDamage
        ];

        if (counters.Any(value => value < 0))
            throw new InvalidOperationException("Negative boss battle death attribution observations.");

        if (AttributedPlayerDeaths + UnattributedPlayerDeaths != Deaths)
            throw new InvalidOperationException("Boss battle death attribution does not reconcile.");

        if (DirectPlayerDeaths + DoTPlayerDeaths != AttributedPlayerDeaths)
            throw new InvalidOperationException("Boss battle monster death attribution does not reconcile.");

        if (PosthumousDoTPlayerDeaths > DoTPlayerDeaths ||
            DoTPlayerDeaths > IncomingDoT.LethalTicks)
        {
            throw new InvalidOperationException("Boss battle lethal DoT observations do not reconcile.");
        }

        if (DeathSources.Values.Sum(count => (long)count) != Deaths ||
            DeathCauses.Values.Sum(count => (long)count) != Deaths)
        {
            throw new InvalidOperationException("Boss battle death distributions do not reconcile.");
        }

        if (DeathsByBehavior.Values.Sum(count => (long)count) != AttributedPlayerDeaths)
            throw new InvalidOperationException("Boss battle lethal behavior distribution does not reconcile.");

        if (DoTDeathsByElement.Values.Sum(count => (long)count) >
            DeathCauses.GetValueOrDefault(PlayerDeathCause.ElementalDoT))
            throw new InvalidOperationException("Boss battle lethal element distribution does not reconcile.");

        if (UnattributedDoTTicks > IncomingDoT.Ticks ||
            UnattributedDoTDamage > IncomingDoT.FinalDamage ||
            UnattributedDoTHPDamage > IncomingDoT.ActualHealthRemoved ||
            UnattributedDoTHPDamage > UnattributedDoTDamage)
        {
            throw new InvalidOperationException("Boss battle unattributed DoT observations do not reconcile.");
        }
    }

    private void ValidateEconomy()
    {
        if (EconomicMetrics.Any(m => m.Count != Attempts || (m.Count > 0 && m.Minimum < 0M)))
            throw new InvalidOperationException("Boss battle economic samples do not reconcile.");

        if (ConsumedSupplyRetailValue.Sum > SupplyRetailValue.Sum + ValidationTolerance)
            throw new InvalidOperationException("Boss battle consumed supply value exceeds opening supply value.");
    }

    private void ValidateDistributions()
    {
        if (BossNames.Values.Sum(count => (long)count) != Attempts ||
            BossBehaviors.Values.Sum(count => (long)count) != Attempts)
        {
            throw new InvalidOperationException("Boss battle opening distributions do not reconcile.");
        }

        Dictionary<string, int>[] distributions =
        [
            BossNames, DeathSources,
            BossSupportSkills, BossSupportTypes,
            BossBuffTargetsByStat, BossDebuffTargetsByStat
        ];

        if (distributions.Any(d => d.Values.Any(count => count <= 0)))
            throw new InvalidOperationException("Invalid boss battle distribution observations.");

        if (BossBehaviors.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0) ||
            DeathsByBehavior.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0) ||
            DeathCauses.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0) ||
            DoTDeathsByElement.Any(pair => !Enum.IsDefined(pair.Key) || pair.Value <= 0))
        {
            throw new InvalidOperationException("Invalid boss battle enum distribution observations.");
        }
    }

    private void ValidatePhases()
    {
        if (Phases.Length != MAXIMUM_PHASES)
            throw new InvalidOperationException("Invalid boss battle phase count.");

        foreach (var phase in Phases)
            phase.Validate();

        ValidatePhaseOutcomes();
        ValidatePhaseInitiative();
        ValidatePhaseDamage();
        ValidatePhaseSupport();
        ValidatePhasePlayerActivity();
    }

    private void ValidatePhaseOutcomes()
    {
        if (Phases[0].Entered != Attempts)
            throw new InvalidOperationException("Boss phase one entries do not reconcile with attempts.");

        for (var i = 1; i < Phases.Length; i++)
        {
            if (Phases[i].Entered != Phases[i - 1].Completed)
                throw new InvalidOperationException($"Boss phase {i + 1} entries do not reconcile.");
        }

        if (Phases[^1].Completed != Wins)
            throw new InvalidOperationException("Final boss phase completions do not reconcile with wins.");

        if (Phases.Sum(p => (long)p.Deaths) != Deaths ||
            Phases.Sum(p => (long)p.Stalls) != Stalls ||
            Phases.Sum(p => (long)p.Timeouts) != Timeouts)
        {
            throw new InvalidOperationException("Boss terminal phase outcomes do not reconcile.");
        }

        if (Phases.Sum(p => p.Entry.BossMaxHP.Sum) != BossTotalPhaseHPReached.Sum)
            throw new InvalidOperationException("Boss phase maximum health totals do not reconcile.");

        if (Phases[0].Entry.BossMaxHP.Sum != BossOpeningHP.Sum)
            throw new InvalidOperationException("Boss opening health totals do not reconcile.");

        if (Math.Abs(Phases[0].Entry.BossAttack.Sum - BossOpeningAttack.Sum) > ValidationTolerance)
            throw new InvalidOperationException("Boss opening attack totals do not reconcile.");
    }

    private void ValidatePhaseInitiative()
    {
        if (Phases.Sum(p => p.Rounds.Sum) != Rounds.Sum ||
            Phases.Sum(p => p.PhaseCrossingRounds.Sum) != PhaseCrossingRounds.Sum)
        {
            throw new InvalidOperationException("Boss phase round totals do not reconcile.");
        }

        if (Phases.Sum(p => p.InitiativeRounds) != InitiativeRounds ||
            Phases.Sum(p => p.PlayerFirstRounds) != PlayerFirstRounds ||
            Phases.Sum(p => p.InitiativeTies) != InitiativeTies)
        {
            throw new InvalidOperationException("Boss phase initiative totals do not reconcile.");
        }

        if (Phases.Sum(p => p.PlayerSpeedSamples) != PlayerEffectiveSpeedSamples ||
            Phases.Sum(p => p.BossSpeedSamples) != MonsterEffectiveSpeedSamples ||
            Math.Abs(Phases.Sum(p => p.PlayerSpeedTotal) - PlayerEffectiveSpeedTotal) > ValidationTolerance ||
            Math.Abs(Phases.Sum(p => p.BossSpeedTotal) - MonsterEffectiveSpeedTotal) > ValidationTolerance)
        {
            throw new InvalidOperationException("Boss phase speed observations do not reconcile.");
        }
    }

    private void ValidatePhaseDamage()
    {
        if (Phases.Sum(p => p.Actions.Sum) != EnemyAttackAttempts ||
            Phases.Sum(p => p.Dodged) != DodgedEnemyAttacks)
        {
            throw new InvalidOperationException("Boss phase attack observations do not reconcile.");
        }

        if (Math.Abs(Phases.Sum(p => p.RawIncoming.Sum) - BossRawIncoming.Sum) > ValidationTolerance ||
            Phases.Sum(p => p.ResolvedIncoming.Sum) != BossResolvedIncoming.Sum ||
            Phases.Sum(p => p.ActualIncoming.Sum) != BossActualIncoming.Sum ||
            Phases.Sum(p => p.IncomingOverkill.Sum) != BossIncomingOverkill.Sum)
        {
            throw new InvalidOperationException("Boss phase incoming damage does not reconcile.");
        }

        if (Phases.Sum(p => p.RoundHP.Sum) != HPRemoved.Sum ||
            Phases.Sum(p => p.Direct.Sum) != Direct.Sum ||
            Phases.Sum(p => p.DirectElemental.Sum) != Elemental.Sum ||
            Phases.Sum(p => p.OutDoT.Sum) != OutDoT.Sum ||
            Phases.Sum(p => p.InDoT.Sum) != InDoT.Sum)
        {
            throw new InvalidOperationException("Boss phase round-based damage does not reconcile.");
        }

        ValidatePhaseDoT(OutgoingDoT, Phases.Select(p => p.ActualOutgoingDoT));
        ValidatePhaseDoT(IncomingDoT, Phases.Select(p => p.ActualIncomingDoT));
    }

    private static void ValidatePhaseDoT(DoTCombatStats total, IEnumerable<DoTCombatStats> phases)
    {
        var combined = new DoTCombatStats();

        foreach (var phase in phases)
            combined.Merge(phase);

        if (combined.Ticks != total.Ticks ||
            combined.DamagingTicks != total.DamagingTicks ||
            combined.ZeroDamageTicks != total.ZeroDamageTicks ||
            combined.LethalTicks != total.LethalTicks ||
            combined.BossPhaseTransitions != total.BossPhaseTransitions ||
            combined.FinalDamage != total.FinalDamage ||
            combined.HealthAccountedTicks != total.HealthAccountedTicks ||
            combined.HealthAccountedDamage != total.HealthAccountedDamage ||
            combined.ActualHealthRemoved != total.ActualHealthRemoved ||
            combined.Overkill != total.Overkill)
        {
            throw new InvalidOperationException("Boss phase event-based DoT observations do not reconcile.");
        }

        if (Math.Abs(combined.RawDamage - total.RawDamage) > ValidationTolerance ||
            Math.Abs(combined.MitigatedDamage - total.MitigatedDamage) > ValidationTolerance ||
            Math.Abs(combined.DamagePrevented - total.DamagePrevented) > ValidationTolerance ||
            Math.Abs(combined.DamageAmplified - total.DamageAmplified) > ValidationTolerance ||
            Math.Abs(combined.RoundingAdjustment - total.RoundingAdjustment) > ValidationTolerance)
        {
            throw new InvalidOperationException("Boss phase DoT damage accounting does not reconcile.");
        }

        ValidateDoTDistribution(total.TicksByElement, combined.TicksByElement, "ticks");
        ValidateDoTDistribution(total.DamageByElement, combined.DamageByElement, "damage");
        ValidateDoTDistribution(total.KillsByElement, combined.KillsByElement, "kills");
    }

    private static void ValidateDoTDistribution<T>(Dictionary<ElementType, T> expected,
        Dictionary<ElementType, T> observed, string measurement)
    {
        if (expected.Count != observed.Count ||
            expected.Any(pair => !observed.TryGetValue(pair.Key, out var value) ||
                                 !EqualityComparer<T>.Default.Equals(pair.Value, value)))
        {
            throw new InvalidOperationException($"Boss phase elemental DoT {measurement} do not reconcile.");
        }
    }

    private void ValidatePhaseSupport()
    {
        if (Phases.Sum(p => p.SupportActivations.Sum) != BossSupportActivations.Sum ||
            Phases.Sum(p => p.HealingActions) != BossHealingActions.Sum ||
            Phases.Sum(p => p.BuffActions) != BossBuffActions.Sum ||
            Phases.Sum(p => p.DebuffActions) != BossDebuffActions.Sum)
        {
            throw new InvalidOperationException("Boss phase support activations do not reconcile.");
        }

        if (Phases.Sum(p => p.HealingTargets.Sum) != BossHealingTargets.Sum ||
            Phases.Sum(p => p.BuffTargets.Sum) != BossBuffTargets.Sum ||
            Phases.Sum(p => p.DebuffTargets.Sum) != BossDebuffTargets.Sum)
        {
            throw new InvalidOperationException("Boss phase support targets do not reconcile.");
        }

        if (Phases.Sum(p => p.BossHealing.Sum) != BossHealing.Sum ||
            Math.Abs(Phases.Sum(p => p.BossHealingRequested.Sum) - BossHealingRequested.Sum) > ValidationTolerance ||
            Math.Abs(Phases.Sum(p => p.BossHealingPrevented.Sum) - BossHealingPrevented.Sum) > ValidationTolerance ||
            Math.Abs(Phases.Sum(p => p.BossOverhealing.Sum) - BossOverhealing.Sum) > ValidationTolerance ||
            Math.Abs(Phases.Sum(p => p.BossHealingRoundingAdjustment.Sum) - BossHealingRoundingAdjustment.Sum) >
            ValidationTolerance)
        {
            throw new InvalidOperationException("Boss phase healing observations do not reconcile.");
        }

        if (Math.Abs(Phases.Sum(p => p.BuffRequested.Sum) - BossBuffRequested.Sum) > ValidationTolerance ||
            Math.Abs(Phases.Sum(p => p.BuffApplicable.Sum) - BossBuffApplicable.Sum) > ValidationTolerance ||
            Math.Abs(Phases.Sum(p => p.BuffApplied.Sum) - BossBuffApplied.Sum) > ValidationTolerance ||
            Math.Abs(Phases.Sum(p => p.DebuffRequested.Sum) - BossDebuffRequested.Sum) > ValidationTolerance ||
            Math.Abs(Phases.Sum(p => p.DebuffApplicable.Sum) - BossDebuffApplicable.Sum) > ValidationTolerance ||
            Math.Abs(Phases.Sum(p => p.DebuffApplied.Sum) - BossDebuffApplied.Sum) > ValidationTolerance ||
            Phases.Sum(p => p.ModifierDuration.Sum) != BossModifierDuration.Sum)
        {
            throw new InvalidOperationException("Boss phase modifier observations do not reconcile.");
        }
    }

    private void ValidatePhasePlayerActivity()
    {
        if (Phases.Sum(p => p.HealthUses.Sum) != HealthUses.Sum ||
            Phases.Sum(p => p.RepairUses.Sum) != RepairUses.Sum ||
            Phases.Sum(p => p.ResourceUses.Sum) != ResourceUses.Sum ||
            Phases.Sum(p => p.Healing.Sum) != Healing.Sum)
        {
            throw new InvalidOperationException("Boss phase recovery observations do not reconcile.");
        }

        if (Phases.Sum(p => p.PlayerAttacks.Sum) != Attacks.Sum ||
            Phases.Sum(p => p.PlayerSkills.Sum) != Skills.Sum ||
            Phases.Sum(p => p.PlayerUltimates.Sum) != Ultimates.Sum)
        {
            throw new InvalidOperationException("Boss phase player actions do not reconcile.");
        }
    }

    #endregion

    public readonly Dictionary<MonsterStrategyKey, MonsterStrategyStats> StrategyStats = new();

    private MonsterStrategyStats GetStrategyStats(MonsterStrategyKey key)
    {
        if (!StrategyStats.TryGetValue(key, out var stats))
        {
            stats = new MonsterStrategyStats();
            StrategyStats.Add(key, stats);
        }

        return stats;
    }

    private void ValidateStrategies()
    {
        foreach (var (key, stats) in StrategyStats)
        {
            if (!Enum.IsDefined(key.Behavior) || key.Threat != ThreatLevel.Boss)
                throw new InvalidOperationException("Invalid isolated boss strategy classification.");

            stats.Validate();
        }

        ValidateStrategyExposure();
        ValidateStrategyDamage();
        ValidateStrategyDeaths();
        ValidateStrategySupport();
    }

    private void ValidateStrategyExposure()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.EncountersPresent) != Attempts ||
            strategies.Sum(s => s.MonstersEncountered) != Attempts)
        {
            throw new InvalidOperationException("Boss strategy exposure does not reconcile.");
        }

        if (strategies.Sum(s => s.MonstersDefeated) != Wins ||
            strategies.Sum(s => s.MonstersSurvived) != (long)Attempts - Wins)
        {
            throw new InvalidOperationException("Boss strategy survival observations do not reconcile.");
        }

        foreach (var (behavior, count) in BossBehaviors)
        {
            var key = new MonsterStrategyKey(behavior, ThreatLevel.Boss);

            if (!StrategyStats.TryGetValue(key, out var stats) || stats.MonstersEncountered != count)
                throw new InvalidOperationException($"Boss strategy exposure does not reconcile for {behavior}.");
        }

        if (StrategyStats.Keys.Any(key => !BossBehaviors.ContainsKey(key.Behavior)))
            throw new InvalidOperationException("Boss strategy observations contain an unrecorded behavior.");
    }

    private void ValidateStrategyDeaths()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.PlayerDeathsCaused) != AttributedPlayerDeaths ||
            strategies.Sum(s => s.DirectPlayerKills) != DirectPlayerDeaths ||
            strategies.Sum(s => s.DoTPlayerKills) != DoTPlayerDeaths ||
            strategies.Sum(s => s.PosthumousDoTPlayerKills) != PosthumousDoTPlayerDeaths)
        {
            throw new InvalidOperationException("Boss strategy death attribution does not reconcile.");
        }

        foreach (var (behavior, count) in DeathsByBehavior)
        {
            var key = new MonsterStrategyKey(behavior, ThreatLevel.Boss);

            if (!StrategyStats.TryGetValue(key, out var stats) || stats.PlayerDeathsCaused != count)
                throw new InvalidOperationException(
                    $"Boss strategy death attribution does not reconcile for {behavior}.");
        }

        foreach (var (key, stats) in StrategyStats)
        {
            if (stats.PlayerDeathsCaused != DeathsByBehavior.GetValueOrDefault(key.Behavior))
                throw new InvalidOperationException(
                    $"Boss strategy lethal behavior observations do not reconcile for {key.Behavior}.");
        }
    }

    private void ValidateStrategySupport()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.SupportSkillsUsed) != BossSupportActivations.Sum ||
            strategies.Sum(s => s.HealingSkillsUsed) != BossHealingActions.Sum ||
            strategies.Sum(s => s.BuffSkillsUsed) != BossBuffActions.Sum ||
            strategies.Sum(s => s.DebuffSkillsUsed) != BossDebuffActions.Sum)
        {
            throw new InvalidOperationException("Boss strategy support observations do not reconcile.");
        }

        if (strategies.Sum(s => s.HealingTargets) != BossHealingTargets.Sum ||
            strategies.Sum(s => s.BuffTargets) != BossBuffTargets.Sum ||
            strategies.Sum(s => s.DebuffTargets) != BossDebuffTargets.Sum)
        {
            throw new InvalidOperationException("Boss strategy support targets do not reconcile.");
        }

        if (strategies.Sum(s => s.HealingRestored) != BossHealing.Sum)
            throw new InvalidOperationException("Boss strategy healing observations do not reconcile.");

        (decimal Expected, decimal Observed)[] powerObservations =
        [
            (BossHealingRequested.Sum, strategies.Sum(s => s.HealingRequested)),
            (BossHealingPrevented.Sum, strategies.Sum(s => s.HealingPrevented)),
            (BossOverhealing.Sum, strategies.Sum(s => s.HealingOverhealing)),
            (BossHealingRoundingAdjustment.Sum, strategies.Sum(s => s.HealingRoundingAdjustment)),

            (BossBuffRequested.Sum, strategies.Sum(s => s.BuffPowerRequested)),
            (BossBuffApplicable.Sum, strategies.Sum(s => s.BuffPowerApplicable)),
            (BossBuffApplied.Sum, strategies.Sum(s => s.BuffPowerApplied)),

            (BossDebuffRequested.Sum, strategies.Sum(s => s.DebuffPowerRequested)),
            (BossDebuffApplicable.Sum, strategies.Sum(s => s.DebuffPowerApplicable)),
            (BossDebuffApplied.Sum, strategies.Sum(s => s.DebuffPowerApplied))
        ];

        if (powerObservations.Any(x => Math.Abs(x.Expected - x.Observed) > ValidationTolerance))
            throw new InvalidOperationException("Boss strategy support power observations do not reconcile.");

        if (strategies.Sum(s => s.SupportModifierDurationTotal) != BossModifierDuration.Sum)
            throw new InvalidOperationException("Boss strategy modifier durations do not reconcile.");
    }

    private void ValidateStrategyDamage()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.AttackAttempts) != EnemyAttackAttempts ||
            strategies.Sum(s => s.AttacksLanded) != EnemyAttacksLanded ||
            strategies.Sum(s => s.AttacksDodged) != DodgedEnemyAttacks)
        {
            throw new InvalidOperationException("Boss strategy attack observations do not reconcile.");
        }

        if (strategies.Sum(s => s.StandardDamageDealt + s.ElementalDamageDealt) != BossResolvedIncoming.Sum)
            throw new InvalidOperationException("Boss strategy resolved damage does not reconcile.");

        if (strategies.Sum(s => s.ActualPlayerHPDamage - s.ActualDoTHPDamage) != BossActualIncoming.Sum)
            throw new InvalidOperationException("Boss strategy direct HP damage does not reconcile.");

        if (strategies.Sum(s => s.ActualPlayerHPDamage) + UnattributedDoTHPDamage != ActualPlayerHPDamage)
            throw new InvalidOperationException("Boss strategy actual HP damage does not reconcile.");

        if (strategies.Sum(s => s.DoTDamageDealt) + UnattributedDoTDamage != IncomingDoT.FinalDamage ||
            strategies.Sum(s => s.DoTTicks) + UnattributedDoTTicks != IncomingDoT.Ticks ||
            strategies.Sum(s => s.ActualDoTHPDamage) + UnattributedDoTHPDamage != IncomingDoT.ActualHealthRemoved)
        {
            throw new InvalidOperationException("Boss strategy DoT observations do not reconcile.");
        }
    }

    public decimal TotalDirectDamage => Direct.Sum;

    public decimal TotalDirectElementalDamage => Elemental.Sum;

    public decimal TotalStandardDamage => TotalDirectDamage - TotalDirectElementalDamage;

    public decimal TotalOutgoingElementalDamage =>
        TotalDirectElementalDamage + OutgoingDoT.FinalDamage;

    public decimal TotalOutgoingResolvedDamage =>
        TotalDirectDamage + OutgoingDoT.FinalDamage;

    public decimal OutgoingElementalDamageShare =>
        TotalOutgoingResolvedDamage == 0M
            ? 0M
            : TotalOutgoingElementalDamage / TotalOutgoingResolvedDamage;

    public decimal OutgoingDoTDamageShare =>
        TotalOutgoingResolvedDamage == 0M
            ? 0M
            : OutgoingDoT.FinalDamage / TotalOutgoingResolvedDamage;

    public decimal TotalIncomingResolvedDamage =>
        BossResolvedIncoming.Sum + IncomingDoT.FinalDamage;

    public decimal TotalIncomingOverkill =>
        BossIncomingOverkill.Sum + IncomingDoT.Overkill;

    public decimal IncomingDamageEfficiency =>
        TotalIncomingResolvedDamage == 0M
            ? 0M
            : ActualPlayerHPDamage / TotalIncomingResolvedDamage;

    public decimal TotalPlayerApplicableHealing =>
        TotalPlayerHealingRequested - TotalPlayerHealingWaste;

    public decimal TotalBossApplicableHealing =>
        BossHealingRequested.Sum - BossHealingWaste;

    public decimal AveragePlayerDamagePerRound =>
        Rounds.Sum == 0M
            ? 0M
            : TotalOutgoingResolvedDamage / Rounds.Sum;

    public decimal AverageIncomingHPDamagePerRound =>
        Rounds.Sum == 0M
            ? 0M
            : ActualPlayerHPDamage / Rounds.Sum;

    public decimal AveragePlayerHealingPerRound =>
        Rounds.Sum == 0M
            ? 0M
            : Healing.Sum / Rounds.Sum;

    public decimal TotalConsumedCharges =>
        HealthUses.Sum + RepairUses.Sum + ResourceUses.Sum;

    public decimal AverageConsumedChargesPerBattle =>
        Attempts == 0
            ? 0M
            : TotalConsumedCharges / Attempts;

    public decimal AverageConsumedSupplyValuePerBattle =>
        Attempts == 0
            ? 0M
            : ConsumedSupplyRetailValue.Sum / Attempts;

    public decimal AverageSupplyValuePerConsumedCharge =>
        TotalConsumedCharges == 0M
            ? 0M
            : ConsumedSupplyRetailValue.Sum / TotalConsumedCharges;

    public decimal AveragePotentialRewardPerBattle =>
        Attempts == 0
            ? 0M
            : PotentialGoldReward.Sum / Attempts;

    public decimal ConsumedSupplyToPotentialRewardRatio =>
        PotentialGoldReward.Sum == 0M
            ? 0M
            : ConsumedSupplyRetailValue.Sum / PotentialGoldReward.Sum;
}