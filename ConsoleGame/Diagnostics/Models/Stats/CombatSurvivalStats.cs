using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class CombatSurvivalStats
{
    private const decimal ValidationTolerance = 0.000001M;

    // Only the most recent sequence is retained; aggregate accounting is unchanged.
    public int SharedSequenceCount { get; private set; }
    public int LastSharedKills { get; private set; }
    public int LastSharedAttempts { get; private set; }
    public SurvivalOutcome LastSharedOutcome { get; private set; }

    internal void RecordSharedSequence(int kills, int attempts, SurvivalOutcome outcome)
    {
        SharedSequenceCount = checked(SharedSequenceCount + 1);
        LastSharedKills = kills;
        LastSharedAttempts = attempts;
        LastSharedOutcome = outcome;
    }

    #region Survival Measurements

    public readonly Metric Kills = new(), Attempts = new(), Rounds = new();

    public readonly Metric OpeningHP = new(), EndingHP = new(), MinimumObservedHP = new();

    public readonly Metric HealthLost = new();
    public readonly Metric ConsumableHealing = new(), SkillHealing = new(), FreeHealing = new();

    #endregion

    #region Player Damage and Activity

    public readonly Metric DirectDamage = new(), DirectElemental = new();
    public readonly Metric OutgoingDot = new(), IncomingDot = new(), DotKills = new();

    public readonly Metric Attacks = new(), Skills = new(), Ultimates = new();
    public readonly Metric Unaffordable = new(), Skipped = new();

    public readonly Metric BasicAttackResolvedDamage = new();
    public readonly Metric DirectHitKills = new(), ActualPlayerHPDamage = new();

    #endregion

    #region Consumables and Restoration

    public readonly Metric HealthUses = new(), RepairUses = new(), ResourceUses = new();
    public readonly Metric RepairRestored = new(), ResourceRestored = new();

    public readonly Metric HealthWaste = new(), EffectPrevention = new(), Overhealing = new();
    public readonly Metric RepairWaste = new(), ResourceWaste = new();

    // Consumable healing power accounting
    public readonly Metric HealthRequested = new();
    public readonly Metric HealthRoundingAdjustment = new();

    // Skill healing power accounting
    public readonly Metric SkillHealingRequested = new();
    public readonly Metric SkillHealingPrevented = new();
    public readonly Metric SkillOverhealing = new();
    public readonly Metric SkillHealingWaste = new();
    public readonly Metric SkillHealingRoundingAdjustment = new();

    #endregion

    #region Equipment Endurance

    public readonly Metric WeaponBreaks = new(), ArmorBreaks = new();
    public readonly Metric FreeDurability = new(), Wear = new(), NoWeapon = new();

    public readonly Metric EndWeaponDurability = new(), EndArmorDurability = new();

    public readonly Metric EndHealthCharges = new(), EndRepairCharges = new(), EndResourceCharges = new();

    #endregion

    #region Resource Endurance

    public readonly Metric OpeningResource = new(), MinimumObservedResource = new(), EndingResource = new();
    public readonly Metric ZeroResourceStarts = new();

    public readonly Metric ResourceSpent = new(), NaturalResourceRecovery = new();

    #endregion

    #region Initiative and Turn Order

    public readonly Metric InitiativeRounds = new(), PlayerFirstRounds = new();
    public readonly Metric PlayerFirstEncounters = new(), ObservedCombatEncounters = new();
    public readonly Metric InitiativeTies = new();

    public readonly Metric PlayerEffectiveSpeedTotal = new(), PlayerEffectiveSpeedSamples = new();
    public readonly Metric MonsterEffectiveSpeedTotal = new(), MonsterEffectiveSpeedSamples = new();

    public readonly Metric ExecutedEnemyTurns = new(), ScheduledEnemyTurnsSkipped = new();
    public readonly Metric EnemyActionsPreventedByDefeat = new(), EnemyTurnsPreventedByDefeat = new();

    public readonly Metric MonstersDefeatedBeforeFirstAction = new();

    #endregion

    #region Combat Effectiveness

    public readonly Metric EnemyAttackAttempts = new(), EnemyAttacksLanded = new();
    public readonly Metric DodgedEnemyAttacks = new(), DodgedPlayerAttacks = new();

    public readonly Metric OneHitKills = new(), OneRoundVictories = new();
    public readonly Metric DamageFreeVictories = new(), DiagnosticMonstersKilled = new();

    #endregion

    #region Enemy Characteristics and Damage

    // Encounter-level measurements
    public readonly Metric EnemyOpeningHP = new(), EnemyOpeningAttack = new();

    // Sequence-level measurements
    public readonly Metric EnemyHealing = new(), MaximumEnemyActionLoss = new();

    public readonly Metric EnemyRawIncoming = new(), EnemyResolvedIncoming = new();
    public readonly Metric EnemyActualIncoming = new(), EnemyIncomingOverkill = new();

    #endregion

    #region Enemy Support

    public readonly Metric EnemySupportActivations = new();

    public readonly Metric EnemyHealingActions = new(), EnemyBuffActions = new(), EnemyDebuffActions = new();

    public readonly Metric EnemyHealingTargets = new(), EnemyBuffTargets = new(), EnemyDebuffTargets = new();

    public readonly Metric EnemyHealingRequested = new(), EnemyHealingPrevented = new();
    public readonly Metric EnemyOverhealing = new(), EnemyHealingRoundingAdjustment = new();

    public readonly Metric EnemyBuffRequested = new(), EnemyBuffApplicable = new(), EnemyBuffApplied = new();

    public readonly Metric EnemyDebuffRequested = new(), EnemyDebuffApplicable = new(), EnemyDebuffApplied = new();

    public readonly Metric EnemyModifierDuration = new();

    #endregion

    #region Damage Over Time

    // OutgoingDot and IncomingDot retain per-sequence distributions.
    // These objects contain detailed aggregate damage accounting.

    public readonly DoTCombatStats OutgoingDoT = new();
    public readonly DoTCombatStats IncomingDoT = new();

    #endregion

    #region Death Attribution

    public int FirstMonsterDeaths, EarlyDeaths, DeathsWithHealing;

    public readonly Metric AttributedPlayerDeaths = new(), UnattributedPlayerDeaths = new();

    public readonly Metric DirectPlayerDeaths = new(), DoTPlayerDeaths = new();
    public readonly Metric PosthumousDoTPlayerDeaths = new();

    public readonly Metric UnattributedDoTTicks = new(), UnattributedDoTDamage = new();
    public readonly Metric UnattributedDoTHPDamage = new();

    #endregion

    #region Distributions and Milestones

    public readonly Dictionary<int, Metric> HPAfterKill = new();
    public readonly Dictionary<int, Metric> ResourceAfterKill = new();
    public readonly Dictionary<int, Metric> RoundsAfterKill = new();

    public readonly Dictionary<int, int> KillHistogram = new();

    public readonly Dictionary<SurvivalOutcome, int> Outcomes = new();

    public readonly Dictionary<string, int> EnemyActions = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> EnemyBehaviors = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> DeathSources = new(StringComparer.OrdinalIgnoreCase);

    public readonly Dictionary<int, int> BossDeathPhases = new();

    public readonly Dictionary<PlayerDeathCause, int> DeathCauses = new();
    public readonly Dictionary<MonsterBehaviorType, int> DeathsByBehavior = new();
    public readonly Dictionary<ElementType, int> DoTDeathsByElement = new();

    public readonly Dictionary<string, int> EnemySupportSkills = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, int> EnemySupportTypes = new(StringComparer.OrdinalIgnoreCase);

    public readonly Dictionary<string, int> EnemyBuffTargetsByStat = new();
    public readonly Dictionary<string, int> EnemyDebuffTargetsByStat = new();

    public readonly Dictionary<MonsterStrategyKey, MonsterStrategyStats> StrategyStats = new();

    #endregion

    #region Calculated Survival Statistics

    public int Count => Kills.Count;

    public bool HasSamples => Count > 0;

    public int Deaths => Outcomes.GetValueOrDefault(SurvivalOutcome.Death);

    public decimal MeanKills => Kills.Mean;

    public decimal MeanAttempts => Attempts.Mean;

    public decimal DeathRate => SafeRatio(Deaths, Count);

    public decimal FirstMonsterDeathRate => SafeRatio(FirstMonsterDeaths, Count);

    public decimal EarlyDeathRate => SafeRatio(EarlyDeaths, Deaths);

    public decimal DeathWithHealingRate => SafeRatio(DeathsWithHealing, Deaths);

    public decimal EncounterVictoryRate => SafeRatio(Kills.Sum, Attempts.Sum);

    public decimal AverageRoundsPerAttempt => SafeRatio(Rounds.Sum, Attempts.Sum);

    public decimal AverageRoundsPerKill => SafeRatio(Rounds.Sum, Kills.Sum);

    public decimal AverageHealthLostPerAttempt => SafeRatio(HealthLost.Sum, Attempts.Sum);

    public decimal AverageKillsBeforeDeathOrTermination => Kills.Mean;
    public decimal MutualDefeats => DiagnosticMonstersKilled.Sum - Kills.Sum;

    public decimal MutualDefeatRate => SafeRatio(MutualDefeats, Deaths);

    public int ReachedKills(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        return KillHistogram.Where(x => x.Key >= count).Sum(x => x.Value);
    }

    public decimal KillMilestoneRate(int count)
    {
        return SafeRatio(ReachedKills(count), Count);
    }

    public int Percentile(decimal fraction)
    {
        return DiagnosticStatisticsHelper.Percentile(
            new SortedDictionary<int, int>(KillHistogram), fraction);
    }

    public decimal KillCapCompletionRate(int cap)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);

        return KillMilestoneRate(cap);
    }

    #endregion

    #region Calculated Healing Statistics

    public decimal TotalCombatHealing => ConsumableHealing.Sum + SkillHealing.Sum;

    public decimal TotalHealing => TotalCombatHealing + FreeHealing.Sum;

    public decimal TotalCombatHealingRequested => HealthRequested.Sum + SkillHealingRequested.Sum;

    public decimal TotalCombatHealingPrevented => EffectPrevention.Sum + SkillHealingPrevented.Sum;

    public decimal TotalCombatOverhealing => Overhealing.Sum + SkillOverhealing.Sum;

    public decimal TotalCombatHealingWaste => HealthWaste.Sum + SkillHealingWaste.Sum;

    public decimal TotalCombatHealingRoundingAdjustment =>
        HealthRoundingAdjustment.Sum + SkillHealingRoundingAdjustment.Sum;

    public decimal ConsumableApplicableHealing =>
        HealthRequested.Sum - EffectPrevention.Sum - Overhealing.Sum;

    public decimal SkillApplicableHealing =>
        SkillHealingRequested.Sum - SkillHealingPrevented.Sum - SkillOverhealing.Sum;

    public decimal TotalApplicableHealing =>
        ConsumableApplicableHealing + SkillApplicableHealing;

    public decimal ConsumableHealingEfficiency =>
        SafeRatio(ConsumableHealing.Sum, HealthRequested.Sum);

    public decimal SkillHealingEfficiency =>
        SafeRatio(SkillHealing.Sum, SkillHealingRequested.Sum);

    public decimal CombatHealingEfficiency =>
        SafeRatio(TotalCombatHealing, TotalCombatHealingRequested);

    public decimal ConsumableHealingWasteRate =>
        SafeRatio(HealthWaste.Sum, HealthRequested.Sum);

    public decimal SkillHealingWasteRate =>
        SafeRatio(SkillHealingWaste.Sum, SkillHealingRequested.Sum);

    public decimal CombatHealingWasteRate =>
        SafeRatio(TotalCombatHealingWaste, TotalCombatHealingRequested);

    public decimal ConsumableHealingShare =>
        SafeRatio(ConsumableHealing.Sum, TotalHealing);

    public decimal SkillHealingShare =>
        SafeRatio(SkillHealing.Sum, TotalHealing);

    public decimal FreeHealingShare =>
        SafeRatio(FreeHealing.Sum, TotalHealing);

    public decimal CombatHealingCoverage =>
        SafeRatio(TotalCombatHealing, HealthLost.Sum);

    public decimal TotalHealingCoverage =>
        SafeRatio(TotalHealing, HealthLost.Sum);

    public decimal AverageHealingPerCharge =>
        SafeRatio(ConsumableHealing.Sum, HealthUses.Sum);

    public decimal AverageRequestedHealingPerCharge =>
        SafeRatio(HealthRequested.Sum, HealthUses.Sum);

    public decimal AverageHealingWastePerCharge =>
        SafeRatio(HealthWaste.Sum, HealthUses.Sum);

    #endregion

    #region Calculated Resource and Equipment Statistics

    public decimal TotalResourceRecovered =>
        NaturalResourceRecovery.Sum + ResourceRestored.Sum;

    public decimal ResourceRecoveryCoverage =>
        SafeRatio(TotalResourceRecovered, ResourceSpent.Sum);

    public decimal NaturalResourceRecoveryShare =>
        SafeRatio(NaturalResourceRecovery.Sum, TotalResourceRecovered);

    public decimal ConsumableResourceRecoveryShare =>
        SafeRatio(ResourceRestored.Sum, TotalResourceRecovered);

    public decimal ZeroResourceStartRate =>
        SafeRatio(ZeroResourceStarts.Sum, Attempts.Sum);

    public decimal AverageResourceSpentPerRound =>
        SafeRatio(ResourceSpent.Sum, Rounds.Sum);

    public decimal AverageResourceSpentPerAttempt =>
        SafeRatio(ResourceSpent.Sum, Attempts.Sum);

    public decimal RepairPowerRequested => RepairRestored.Sum + RepairWaste.Sum;

    public decimal ResourcePowerRequested => ResourceRestored.Sum + ResourceWaste.Sum;

    public decimal RepairEfficiency =>
        SafeRatio(RepairRestored.Sum, RepairPowerRequested);

    public decimal ResourceRestorationEfficiency =>
        SafeRatio(ResourceRestored.Sum, ResourcePowerRequested);

    public decimal TotalDurabilityRestored =>
        RepairRestored.Sum + FreeDurability.Sum;

    public decimal RepairCoverage =>
        SafeRatio(RepairRestored.Sum, Wear.Sum);

    public decimal TotalDurabilityRecoveryCoverage =>
        SafeRatio(TotalDurabilityRestored, Wear.Sum);

    public decimal AverageWearPerAttempt =>
        SafeRatio(Wear.Sum, Attempts.Sum);

    public decimal AverageWearPerRound =>
        SafeRatio(Wear.Sum, Rounds.Sum);

    public decimal AverageWeaponBreaksPerAttempt =>
        SafeRatio(WeaponBreaks.Sum, Attempts.Sum);

    public decimal AverageArmorBreaksPerAttempt =>
        SafeRatio(ArmorBreaks.Sum, Attempts.Sum);

    public decimal AverageWeaponlessActionsPerAttempt =>
        SafeRatio(NoWeapon.Sum, Attempts.Sum);

    #endregion

    #region Calculated Initiative and Combat Statistics

    public decimal PlayerFirstRoundProbability =>
        SafeRatio(PlayerFirstRounds.Sum, InitiativeRounds.Sum);

    public decimal PlayerFirstEncounterProbability =>
        SafeRatio(PlayerFirstEncounters.Sum, ObservedCombatEncounters.Sum);

    public decimal InitiativeTieRate =>
        SafeRatio(InitiativeTies.Sum, InitiativeRounds.Sum);

    public decimal MeanPlayerEffectiveSpeed =>
        SafeRatio(PlayerEffectiveSpeedTotal.Sum, PlayerEffectiveSpeedSamples.Sum);

    public decimal MeanMonsterEffectiveSpeed =>
        SafeRatio(MonsterEffectiveSpeedTotal.Sum, MonsterEffectiveSpeedSamples.Sum);

    public decimal EnemyAttackHitRate =>
        SafeRatio(EnemyAttacksLanded.Sum, EnemyAttackAttempts.Sum);

    public decimal EnemyAttackDodgeRate =>
        SafeRatio(DodgedEnemyAttacks.Sum, EnemyAttackAttempts.Sum);

    public decimal AverageEnemyTurnsPerEncounter =>
        SafeRatio(ExecutedEnemyTurns.Sum, ObservedCombatEncounters.Sum);

    public decimal OneHitKillRate =>
        SafeRatio(OneHitKills.Sum, DiagnosticMonstersKilled.Sum);

    public decimal OneRoundVictoryRate =>
        SafeRatio(OneRoundVictories.Sum, Attempts.Sum);

    public decimal DamageFreeVictoryRate =>
        SafeRatio(DamageFreeVictories.Sum, Kills.Sum);

    public decimal DefeatedBeforeFirstActionRate =>
        SafeRatio(MonstersDefeatedBeforeFirstAction.Sum, DiagnosticMonstersKilled.Sum);

    public decimal AverageBasicAttacksPerKill =>
        SafeRatio(Attacks.Sum, DiagnosticMonstersKilled.Sum);

    public decimal AverageBasicAttackDamage =>
        SafeRatio(BasicAttackResolvedDamage.Sum, Attacks.Sum);

    public decimal UltimateActivationShare =>
        SafeRatio(Ultimates.Sum, Skills.Sum);

    #endregion

    #region Calculated Damage Statistics

    public decimal TotalStandardDamage => DirectDamage.Sum - DirectElemental.Sum;

    public decimal TotalElementalDamage => DirectElemental.Sum + OutgoingDot.Sum;

    public decimal TotalResolvedDamage => DirectDamage.Sum + OutgoingDot.Sum;

    public decimal OutgoingElementalDamageShare =>
        SafeRatio(TotalElementalDamage, TotalResolvedDamage);

    public decimal OutgoingDoTDamageShare =>
        SafeRatio(OutgoingDot.Sum, TotalResolvedDamage);

    public decimal ActualDirectPlayerHPDamage =>
        ActualPlayerHPDamage.Sum - IncomingDoT.ActualHealthRemoved;

    public decimal IncomingDoTHPDamageShare =>
        SafeRatio(IncomingDoT.ActualHealthRemoved, ActualPlayerHPDamage.Sum);

    public decimal AverageResolvedDamagePerAttempt =>
        SafeRatio(TotalResolvedDamage, Attempts.Sum);

    public decimal AverageActualIncomingDamagePerAttempt =>
        SafeRatio(ActualPlayerHPDamage.Sum, Attempts.Sum);

    public decimal AverageEnemyResolvedDamagePerAttack =>
        SafeRatio(EnemyResolvedIncoming.Sum, EnemyAttackAttempts.Sum);

    public decimal AverageEnemyResolvedDamagePerLandedAttack =>
        SafeRatio(EnemyResolvedIncoming.Sum, EnemyAttacksLanded.Sum);

    public decimal EnemyDirectOverkillRate =>
        SafeRatio(EnemyIncomingOverkill.Sum, EnemyResolvedIncoming.Sum);

    #endregion

    #region Calculated Enemy Support Statistics

    public decimal EnemyHealingWaste =>
        EnemyHealingPrevented.Sum + EnemyOverhealing.Sum;

    public decimal EnemyApplicableHealing =>
        EnemyHealingRequested.Sum - EnemyHealingWaste;

    public decimal EnemyHealingEfficiency =>
        SafeRatio(EnemyHealing.Sum, EnemyHealingRequested.Sum);

    public decimal EnemyHealingWasteRate =>
        SafeRatio(EnemyHealingWaste, EnemyHealingRequested.Sum);

    public decimal AverageEnemyHealingPerActivation =>
        SafeRatio(EnemyHealing.Sum, EnemyHealingActions.Sum);

    public decimal AverageEnemyHealingPerTarget =>
        SafeRatio(EnemyHealing.Sum, EnemyHealingTargets.Sum);

    public decimal EnemyBuffApplicabilityRatio =>
        SafeRatio(EnemyBuffApplicable.Sum, EnemyBuffRequested.Sum);

    public decimal EnemyBuffApplicationEfficiency =>
        SafeRatio(EnemyBuffApplied.Sum, EnemyBuffApplicable.Sum);

    public decimal EnemyBuffApplicationRatio =>
        SafeRatio(EnemyBuffApplied.Sum, EnemyBuffRequested.Sum);

    public decimal EnemyDebuffApplicabilityRatio =>
        SafeRatio(EnemyDebuffApplicable.Sum, EnemyDebuffRequested.Sum);

    public decimal EnemyDebuffApplicationEfficiency =>
        SafeRatio(EnemyDebuffApplied.Sum, EnemyDebuffApplicable.Sum);

    public decimal EnemyDebuffApplicationRatio =>
        SafeRatio(EnemyDebuffApplied.Sum, EnemyDebuffRequested.Sum);

    public decimal AverageEnemyModifierDuration =>
        SafeRatio(EnemyModifierDuration.Sum, EnemyBuffTargets.Sum + EnemyDebuffTargets.Sum);

    #endregion

    #region Calculated Death Attribution Statistics

    public decimal AttributedDeathRate =>
        SafeRatio(AttributedPlayerDeaths.Sum, Deaths);

    public decimal DirectDeathShare =>
        SafeRatio(DirectPlayerDeaths.Sum, AttributedPlayerDeaths.Sum);

    public decimal DoTDeathShare =>
        SafeRatio(DoTPlayerDeaths.Sum, AttributedPlayerDeaths.Sum);

    public decimal PosthumousDoTDeathShare =>
        SafeRatio(PosthumousDoTPlayerDeaths.Sum, DoTPlayerDeaths.Sum);

    #endregion

    #region Recording Outcomes and Milestones

    public void RecordOutcome(int kills, int attempts, SurvivalOutcome outcome)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(kills);
        ArgumentOutOfRangeException.ThrowIfNegative(attempts);

        if (!Enum.IsDefined(outcome))
            throw new ArgumentOutOfRangeException(nameof(outcome));

        if (kills > attempts)
            throw new ArgumentException("Successful encounters cannot exceed attempted encounters.", nameof(kills));

        Kills.Add(kills);
        Attempts.Add(attempts);

        Increment(KillHistogram, kills);
        Increment(Outcomes, outcome);

        if (kills == 0 && outcome == SurvivalOutcome.Death)
            FirstMonsterDeaths = checked(FirstMonsterDeaths + 1);
    }

    public void RecordMilestone(int kills, decimal healthPercentage, int resource, int cumulativeRounds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(kills);
        ArgumentOutOfRangeException.ThrowIfNegative(resource);
        ArgumentOutOfRangeException.ThrowIfNegative(cumulativeRounds);

        if (healthPercentage is < 0M or > 100M)
            throw new ArgumentOutOfRangeException(nameof(healthPercentage));

        Get(HPAfterKill, kills).Add(healthPercentage);
        Get(ResourceAfterKill, kills).Add(resource);
        Get(RoundsAfterKill, kills).Add(cumulativeRounds);
    }

    #endregion

    #region Sequence Combat Aggregation

    public void RecordCombatAccounting(CombatEnduranceStats s)
    {
        ArgumentNullException.ThrowIfNull(s);

        s.ValidateHealing();

        RecordPlayerHealingAccounting(s);
        RecordDetailedDoT(s);
        RecordDeathAccounting(s);
        RecordStrategyAccounting(s);
        RecordEnemySupportAccounting(s);
    }

    private void RecordPlayerHealingAccounting(CombatEnduranceStats s)
    {
        HealthRequested.Add(s.HealthPowerRequested);
        HealthRoundingAdjustment.Add(s.HealthRoundingAdjustment);

        SkillHealingRequested.Add(s.SkillHealingRequested);
        SkillHealingPrevented.Add(s.SkillHealingPreventedByEffects);
        SkillOverhealing.Add(s.SkillHealingLostToOverhealing);
        SkillHealingWaste.Add(s.SkillHealingPowerWasted);
        SkillHealingRoundingAdjustment.Add(s.SkillHealingRoundingAdjustment);
    }

    private void RecordDetailedDoT(CombatEnduranceStats s)
    {
        OutgoingDoT.Merge(s.OutgoingDoT);
        IncomingDoT.Merge(s.IncomingDoT);
    }

    private void RecordDeathAccounting(CombatEnduranceStats s)
    {
        AttributedPlayerDeaths.Add(s.AttributedPlayerDeaths);
        UnattributedPlayerDeaths.Add(s.UnattributedPlayerDeaths);

        DirectPlayerDeaths.Add(s.DirectPlayerDeaths);
        DoTPlayerDeaths.Add(s.DoTPlayerDeaths);
        PosthumousDoTPlayerDeaths.Add(s.PosthumousDoTPlayerDeaths);

        UnattributedDoTTicks.Add(s.UnattributedDoTTicks);
        UnattributedDoTDamage.Add(s.UnattributedDoTDamage);
        UnattributedDoTHPDamage.Add(s.UnattributedDoTHPDamage);
    }

    private void RecordStrategyAccounting(CombatEnduranceStats s)
    {
        foreach (var (key, stats) in s.StrategyStats)
            Get(StrategyStats, key).Merge(stats);
    }

    private void RecordEnemySupportAccounting(CombatEnduranceStats s)
    {
        var strategies = s.StrategyStats.Values;

        EnemySupportActivations.Add(strategies.Sum(x => x.SupportSkillsUsed));

        EnemyHealingActions.Add(strategies.Sum(x => x.HealingSkillsUsed));
        EnemyBuffActions.Add(strategies.Sum(x => x.BuffSkillsUsed));
        EnemyDebuffActions.Add(strategies.Sum(x => x.DebuffSkillsUsed));

        EnemyHealingTargets.Add(strategies.Sum(x => x.HealingTargets));
        EnemyBuffTargets.Add(strategies.Sum(x => x.BuffTargets));
        EnemyDebuffTargets.Add(strategies.Sum(x => x.DebuffTargets));

        EnemyHealingRequested.Add(strategies.Sum(x => x.HealingRequested));
        EnemyHealingPrevented.Add(strategies.Sum(x => x.HealingPrevented));
        EnemyOverhealing.Add(strategies.Sum(x => x.HealingOverhealing));
        EnemyHealingRoundingAdjustment.Add(strategies.Sum(x => x.HealingRoundingAdjustment));

        EnemyBuffRequested.Add(strategies.Sum(x => x.BuffPowerRequested));
        EnemyBuffApplicable.Add(strategies.Sum(x => x.BuffPowerApplicable));
        EnemyBuffApplied.Add(strategies.Sum(x => x.BuffPowerApplied));

        EnemyDebuffRequested.Add(strategies.Sum(x => x.DebuffPowerRequested));
        EnemyDebuffApplicable.Add(strategies.Sum(x => x.DebuffPowerApplicable));
        EnemyDebuffApplied.Add(strategies.Sum(x => x.DebuffPowerApplied));

        EnemyModifierDuration.Add(strategies.Sum(x => x.SupportModifierDurationTotal));

        foreach (var stats in strategies)
        {
            foreach (var (stat, count) in stats.BuffTargetsByStat)
                Increment(EnemyBuffTargetsByStat, stat.ToString(), checked((int)count));

            foreach (var (stat, count) in stats.DebuffTargetsByStat)
                Increment(EnemyDebuffTargetsByStat, stat.ToString(), checked((int)count));
        }
    }

    public void RecordEnemyDamage(decimal raw, decimal resolved, decimal actual, decimal overkill)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(raw);
        ArgumentOutOfRangeException.ThrowIfNegative(resolved);
        ArgumentOutOfRangeException.ThrowIfNegative(actual);
        ArgumentOutOfRangeException.ThrowIfNegative(overkill);

        ValidateEqual(resolved, actual + overkill, "Enemy direct damage conservation failed.");

        EnemyRawIncoming.Add(raw);
        EnemyResolvedIncoming.Add(resolved);
        EnemyActualIncoming.Add(actual);
        EnemyIncomingOverkill.Add(overkill);
    }

    #endregion

    #region Metric Collections

    // Exactly one observation per independent survival sequence.
    private Metric[] RequiredMetrics =>
    [
        Kills, Attempts, Rounds,

        OpeningHP, EndingHP, MinimumObservedHP,
        HealthLost, ConsumableHealing, SkillHealing, FreeHealing,

        DirectDamage, DirectElemental, OutgoingDot, IncomingDot, DotKills,

        Attacks, Skills, Ultimates, Unaffordable, Skipped,
        BasicAttackResolvedDamage, DirectHitKills, ActualPlayerHPDamage,

        HealthUses, RepairUses, ResourceUses,
        RepairRestored, ResourceRestored,

        HealthWaste, EffectPrevention, Overhealing,
        RepairWaste, ResourceWaste,

        HealthRequested,

        SkillHealingRequested, SkillHealingPrevented,
        SkillOverhealing, SkillHealingWaste,

        WeaponBreaks, ArmorBreaks, FreeDurability, Wear, NoWeapon,

        EndWeaponDurability, EndArmorDurability,
        EndHealthCharges, EndRepairCharges, EndResourceCharges,

        OpeningResource, MinimumObservedResource, EndingResource,
        ZeroResourceStarts, ResourceSpent, NaturalResourceRecovery,

        InitiativeRounds, PlayerFirstRounds,
        PlayerFirstEncounters, ObservedCombatEncounters, InitiativeTies,

        PlayerEffectiveSpeedTotal, PlayerEffectiveSpeedSamples,
        MonsterEffectiveSpeedTotal, MonsterEffectiveSpeedSamples,

        ExecutedEnemyTurns, ScheduledEnemyTurnsSkipped,
        EnemyActionsPreventedByDefeat, EnemyTurnsPreventedByDefeat,
        MonstersDefeatedBeforeFirstAction,

        EnemyAttackAttempts, EnemyAttacksLanded,
        DodgedEnemyAttacks, DodgedPlayerAttacks,

        OneHitKills, OneRoundVictories, DamageFreeVictories,
        DiagnosticMonstersKilled,

        EnemyHealing, MaximumEnemyActionLoss,

        EnemyRawIncoming, EnemyResolvedIncoming,
        EnemyActualIncoming, EnemyIncomingOverkill,

        EnemySupportActivations,

        EnemyHealingActions, EnemyBuffActions, EnemyDebuffActions,
        EnemyHealingTargets, EnemyBuffTargets, EnemyDebuffTargets,

        EnemyHealingRequested, EnemyHealingPrevented, EnemyOverhealing,

        EnemyBuffRequested, EnemyBuffApplicable, EnemyBuffApplied,
        EnemyDebuffRequested, EnemyDebuffApplicable, EnemyDebuffApplied,

        EnemyModifierDuration,

        AttributedPlayerDeaths, UnattributedPlayerDeaths,
        DirectPlayerDeaths, DoTPlayerDeaths, PosthumousDoTPlayerDeaths,

        UnattributedDoTTicks, UnattributedDoTDamage, UnattributedDoTHPDamage
    ];

    // Exactly one observation per sequence; negative values are permitted.
    private Metric[] SignedMetrics =>
    [
        HealthRoundingAdjustment,
        SkillHealingRoundingAdjustment,
        EnemyHealingRoundingAdjustment
    ];

    // Exactly one observation per attempted encounter.
    private Metric[] EncounterMetrics =>
    [
        EnemyOpeningHP,
        EnemyOpeningAttack
    ];

    #endregion

    #region Merging

    public void Merge(CombatSurvivalStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge survival statistics into themselves.", nameof(other));

        MergeMetrics(RequiredMetrics, other.RequiredMetrics);
        MergeMetrics(SignedMetrics, other.SignedMetrics);
        MergeMetrics(EncounterMetrics, other.EncounterMetrics);

        checked
        {
            FirstMonsterDeaths += other.FirstMonsterDeaths;
            EarlyDeaths += other.EarlyDeaths;
            DeathsWithHealing += other.DeathsWithHealing;
        }

        MergeCounts(KillHistogram, other.KillHistogram);
        MergeCounts(Outcomes, other.Outcomes);

        MergeCounts(EnemyActions, other.EnemyActions);
        MergeCounts(EnemyBehaviors, other.EnemyBehaviors);

        MergeCounts(DeathSources, other.DeathSources);
        MergeCounts(BossDeathPhases, other.BossDeathPhases);

        MergeCounts(DeathCauses, other.DeathCauses);
        MergeCounts(DeathsByBehavior, other.DeathsByBehavior);
        MergeCounts(DoTDeathsByElement, other.DoTDeathsByElement);

        MergeCounts(EnemySupportSkills, other.EnemySupportSkills);
        MergeCounts(EnemySupportTypes, other.EnemySupportTypes);

        MergeCounts(EnemyBuffTargetsByStat, other.EnemyBuffTargetsByStat);
        MergeCounts(EnemyDebuffTargetsByStat, other.EnemyDebuffTargetsByStat);

        MergeMilestones(HPAfterKill, other.HPAfterKill);
        MergeMilestones(ResourceAfterKill, other.ResourceAfterKill);
        MergeMilestones(RoundsAfterKill, other.RoundsAfterKill);

        OutgoingDoT.Merge(other.OutgoingDoT);
        IncomingDoT.Merge(other.IncomingDoT);

        foreach (var (key, stats) in other.StrategyStats)
            Get(StrategyStats, key).Merge(stats);
    }

    private static void MergeMetrics(Metric[] destination, Metric[] source)
    {
        if (destination.Length != source.Length)
            throw new InvalidOperationException("Survival metric collections do not match.");

        for (var i = 0; i < destination.Length; i++)
            destination[i].Merge(source[i]);
    }

    private static void MergeMilestones(Dictionary<int, Metric> destination, Dictionary<int, Metric> source)
    {
        foreach (var (kills, metric) in source)
            Get(destination, kills).Merge(metric);
    }

    #endregion

    #region Validation

    public void Validate()
    {
        ValidateSamples();
        ValidateOutcomes();
        ValidateMilestones();

        ValidateHealth();
        ValidateHealing();
        ValidateResource();
        ValidateEquipment();

        ValidateInitiative();
        ValidateCombatEffectiveness();

        ValidateDamage();
        ValidateDoT();

        ValidateEnemySupport();
        ValidateDeathAttribution();

        ValidateDistributions();
        ValidateStrategies();
    }

    public void Validate(int expected, int cap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expected);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);

        if (Count != expected)
            throw new InvalidOperationException($"Survival sample count does not reconcile. Expected={expected}, Actual={Count}.");

        Validate();

        if (KillHistogram.Keys.Any(kills => kills > cap))
            throw new InvalidOperationException("Survival observations exceed the configured kill cap.");

        if (Count > 0 && Kills.Maximum > cap)
            throw new InvalidOperationException("Maximum observed kills exceed the configured kill cap.");
    }

    #region Sample Validation

    private void ValidateSamples()
    {
        if (RequiredMetrics.Any(m => m.Count != Count || (m.Count > 0 && m.Minimum < 0M)))
            throw new InvalidOperationException("Survival sequence metric samples do not reconcile.");

        if (SignedMetrics.Any(m => m.Count != Count))
            throw new InvalidOperationException("Survival signed metric samples do not reconcile.");

        if (EncounterMetrics.Any(m => m.Count != Attempts.Sum || (m.Count > 0 && m.Minimum < 0M)))
            throw new InvalidOperationException("Survival encounter metric samples do not reconcile.");
    }

    #endregion

    #region Outcome Validation

    private void ValidateOutcomes()
    {
        if (FirstMonsterDeaths < 0 || EarlyDeaths < 0 || DeathsWithHealing < 0)
            throw new InvalidOperationException("Negative survival death counters.");

        if (Outcomes.Any(x => !Enum.IsDefined(x.Key) || x.Value <= 0))
            throw new InvalidOperationException("Invalid survival outcome distribution.");

        if (Outcomes.Values.Sum(count => (long)count) != Count)
            throw new InvalidOperationException("Survival outcomes do not reconcile.");

        if (KillHistogram.Any(x => x.Key < 0 || x.Value <= 0))
            throw new InvalidOperationException("Invalid survival kill histogram.");

        if (KillHistogram.Values.Sum(count => (long)count) != Count)
            throw new InvalidOperationException("Survival kill histogram sample count does not reconcile.");

        var histogramKills = KillHistogram.Sum(x => (decimal)x.Key * x.Value);

        if (histogramKills != Kills.Sum)
            throw new InvalidOperationException("Survival kill histogram totals do not reconcile.");

        if (Count > 0 &&
            (Kills.Minimum != KillHistogram.Keys.Min() || Kills.Maximum != KillHistogram.Keys.Max()))
        {
            throw new InvalidOperationException("Survival kill histogram extrema do not reconcile.");
        }

        if (Kills.Sum > Attempts.Sum)
            throw new InvalidOperationException("Survival kills exceed attempted encounters.");

        if (FirstMonsterDeaths > Deaths ||
            EarlyDeaths > Deaths ||
            DeathsWithHealing > Deaths)
        {
            throw new InvalidOperationException("Survival death classifications exceed total deaths.");
        }

        if (FirstMonsterDeaths > KillHistogram.GetValueOrDefault(0))
            throw new InvalidOperationException("First-monster deaths exceed zero-kill sequences.");
    }

    #endregion

    #region Milestone Validation

    private void ValidateMilestones()
    {
        if (!HPAfterKill.Keys.ToHashSet().SetEquals(ResourceAfterKill.Keys) ||
            !HPAfterKill.Keys.ToHashSet().SetEquals(RoundsAfterKill.Keys))
        {
            throw new InvalidOperationException("Survival milestone distributions do not match.");
        }

        foreach (var (kills, health) in HPAfterKill)
        {
            if (kills <= 0)
                throw new InvalidOperationException("Invalid survival milestone.");

            var resource = ResourceAfterKill[kills];
            var rounds = RoundsAfterKill[kills];

            var expected = ReachedKills(kills);

            if (expected == 0)
                throw new InvalidOperationException($"Survival milestone {kills} has no eligible sequences.");

            if (health.Count != expected || resource.Count != expected || rounds.Count != expected)
                throw new InvalidOperationException($"Survival milestone {kills} sample counts do not reconcile.");

            if (health.Minimum < 0M || health.Maximum > 100M ||
                resource.Minimum < 0M || rounds.Minimum < 0M)
            {
                throw new InvalidOperationException($"Invalid survival milestone {kills} measurements.");
            }

            if (rounds.Minimum < kills)
                throw new InvalidOperationException($"Survival milestone {kills} has fewer cumulative rounds than successful encounters.");
        }
    }

    #endregion

    #region Health and Healing Validation

    private void ValidateHealth()
    {
        if (Count == 0)
            return;

        if (MinimumObservedHP.Sum > OpeningHP.Sum || MinimumObservedHP.Sum > EndingHP.Sum)
            throw new InvalidOperationException("Survival minimum health observations do not reconcile.");

        if (MinimumObservedHP.Maximum > OpeningHP.Maximum ||
            MinimumObservedHP.Maximum > EndingHP.Maximum)
        {
            throw new InvalidOperationException("Survival maximum sampled minimum HP does not reconcile.");
        }
    }

    private void ValidateHealing()
    {
        ValidateHealingConservation(
            HealthRequested.Sum,
            EffectPrevention.Sum,
            Overhealing.Sum,
            HealthRoundingAdjustment.Sum,
            ConsumableHealing.Sum,
            "Consumable");

        ValidateHealingConservation(
            SkillHealingRequested.Sum,
            SkillHealingPrevented.Sum,
            SkillOverhealing.Sum,
            SkillHealingRoundingAdjustment.Sum,
            SkillHealing.Sum,
            "Skill");

        ValidateHealingConservation(
            TotalCombatHealingRequested,
            TotalCombatHealingPrevented,
            TotalCombatOverhealing,
            TotalCombatHealingRoundingAdjustment,
            TotalCombatHealing,
            "Combined player");

        ValidateHealingConservation(
            EnemyHealingRequested.Sum,
            EnemyHealingPrevented.Sum,
            EnemyOverhealing.Sum,
            EnemyHealingRoundingAdjustment.Sum,
            EnemyHealing.Sum,
            "Enemy");

        ValidateEqual(HealthWaste.Sum, EffectPrevention.Sum + Overhealing.Sum,
            "Survival consumable healing waste does not reconcile.");

        ValidateEqual(SkillHealingWaste.Sum, SkillHealingPrevented.Sum + SkillOverhealing.Sum,
            "Survival skill healing waste does not reconcile.");

        if (HealthUses.Sum == 0M &&
            (HealthRequested.Sum != 0M ||
             ConsumableHealing.Sum != 0M ||
             HealthWaste.Sum != 0M ||
             HealthRoundingAdjustment.Sum != 0M))
        {
            throw new InvalidOperationException("Survival consumable healing recorded without consumed charges.");
        }

        if (Skills.Sum == 0M &&
            (SkillHealingRequested.Sum != 0M ||
             SkillHealing.Sum != 0M ||
             SkillHealingWaste.Sum != 0M ||
             SkillHealingRoundingAdjustment.Sum != 0M))
        {
            throw new InvalidOperationException("Survival skill healing recorded without skill activations.");
        }

        if (EnemyHealingTargets.Sum == 0M &&
            (EnemyHealingRequested.Sum != 0M ||
             EnemyHealing.Sum != 0M ||
             EnemyHealingWaste != 0M ||
             EnemyHealingRoundingAdjustment.Sum != 0M))
        {
            throw new InvalidOperationException("Survival enemy healing recorded without healing targets.");
        }
    }

    private static void ValidateHealingConservation(decimal requested, decimal prevented, decimal overhealing,
        decimal rounding, decimal restored, string source)
    {
        if (requested < 0M || prevented < 0M || overhealing < 0M || restored < 0M)
            throw new InvalidOperationException($"{source} healing contains negative observations.");

        if (prevented + overhealing > requested + ValidationTolerance)
            throw new InvalidOperationException($"{source} healing waste exceeds requested power.");

        ValidateEqual(requested - prevented - overhealing + rounding, restored,
            $"{source} healing conservation failed.");
    }

    #endregion

    #region Resource Validation

    private void ValidateResource()
    {
        if (ZeroResourceStarts.Sum > Attempts.Sum)
            throw new InvalidOperationException("Zero-resource encounter starts exceed attempted encounters.");

        if (Count > 0 &&
            (MinimumObservedResource.Sum > OpeningResource.Sum ||
             MinimumObservedResource.Sum > EndingResource.Sum))
        {
            throw new InvalidOperationException("Survival minimum resource observations do not reconcile.");
        }

        if (ResourceUses.Sum == 0M &&
            (ResourceRestored.Sum != 0M || ResourceWaste.Sum != 0M))
        {
            throw new InvalidOperationException("Resource restoration recorded without consumed charges.");
        }

        // Resource observations are sampled rather than continuous.
        // Exact resource conservation is verified only when the
        // sampling paths are confirmed to capture every resource change.
    }

    #endregion

    #region Equipment Validation

    private void ValidateEquipment()
    {
        if (RepairUses.Sum == 0M &&
            (RepairRestored.Sum != 0M || RepairWaste.Sum != 0M))
        {
            throw new InvalidOperationException("Durability restoration recorded without consumed repair charges.");
        }

        // Free restoration can restore gear that became broken.
        // Recovery totals are therefore not constrained by sampled wear.
    }

    #endregion

    #region Initiative Validation

    private void ValidateInitiative()
    {
        if (PlayerFirstRounds.Sum > InitiativeRounds.Sum ||
            InitiativeTies.Sum > InitiativeRounds.Sum ||
            InitiativeRounds.Sum > Rounds.Sum)
        {
            throw new InvalidOperationException("Survival initiative round observations do not reconcile.");
        }

        if (PlayerFirstEncounters.Sum > ObservedCombatEncounters.Sum ||
            ObservedCombatEncounters.Sum > Attempts.Sum)
        {
            throw new InvalidOperationException("Survival initiative encounter observations do not reconcile.");
        }

        if (PlayerEffectiveSpeedSamples.Sum != InitiativeRounds.Sum ||
            MonsterEffectiveSpeedSamples.Sum != InitiativeRounds.Sum)
        {
            throw new InvalidOperationException("Survival initiative speed sample counts do not reconcile.");
        }

        if ((PlayerEffectiveSpeedSamples.Sum == 0M && PlayerEffectiveSpeedTotal.Sum != 0M) ||
            (MonsterEffectiveSpeedSamples.Sum == 0M && MonsterEffectiveSpeedTotal.Sum != 0M))
        {
            throw new InvalidOperationException("Survival speed totals recorded without samples.");
        }

        if (EnemyTurnsPreventedByDefeat.Sum != ScheduledEnemyTurnsSkipped.Sum + EnemyActionsPreventedByDefeat.Sum)
            throw new InvalidOperationException("Survival prevented enemy turns do not reconcile.");
    }

    #endregion

    #region Combat Effectiveness Validation

    private void ValidateCombatEffectiveness()
    {
        if (EnemyAttackAttempts.Sum != EnemyAttacksLanded.Sum + DodgedEnemyAttacks.Sum)
            throw new InvalidOperationException("Survival enemy attack observations do not reconcile.");

        if (Ultimates.Sum > Skills.Sum)
            throw new InvalidOperationException("Survival ultimate activations exceed skill activations.");

        if (OneHitKills.Sum > DirectHitKills.Sum)
            throw new InvalidOperationException("Survival one-hit kills exceed direct-hit kills.");

        if (OneRoundVictories.Sum > Kills.Sum || DamageFreeVictories.Sum > Kills.Sum)
            throw new InvalidOperationException("Survival victory classifications exceed successful encounters.");

        if (DirectHitKills.Sum + DotKills.Sum > DiagnosticMonstersKilled.Sum ||
            MonstersDefeatedBeforeFirstAction.Sum > DiagnosticMonstersKilled.Sum)
        {
            throw new InvalidOperationException("Survival monster defeat observations do not reconcile.");
        }

        if (MutualDefeats < 0M || MutualDefeats > Deaths)
            throw new InvalidOperationException("Survival monster defeats do not reconcile with successful and mutually fatal encounters.");

        if (DiagnosticMonstersKilled.Sum > Attempts.Sum)
            throw new InvalidOperationException("Survival monster defeats exceed attempted encounters.");
        
        if (BasicAttackResolvedDamage.Sum > DirectDamage.Sum)
            throw new InvalidOperationException("Survival basic attack damage exceeds total direct damage.");
    }

    #endregion

    #region Damage Validation

    private void ValidateDamage()
    {
        if (DirectElemental.Sum > DirectDamage.Sum)
            throw new InvalidOperationException("Survival elemental direct damage exceeds total direct damage.");

        ValidateEqual(EnemyResolvedIncoming.Sum,
            EnemyActualIncoming.Sum + EnemyIncomingOverkill.Sum,
            "Survival enemy direct damage conservation failed.");

        ValidateEqual(ActualPlayerHPDamage.Sum,
            EnemyActualIncoming.Sum + IncomingDoT.ActualHealthRemoved,
            "Survival actual incoming HP damage does not reconcile.");

        if (ActualDirectPlayerHPDamage < 0M)
            throw new InvalidOperationException("Survival actual direct HP damage is negative.");

        if (Count > 0 && MaximumEnemyActionLoss.Maximum > EnemyActualIncoming.Maximum)
            throw new InvalidOperationException("Maximum enemy action HP damage exceeds sequence direct HP damage.");
    }

    private void ValidateDoT()
    {
        OutgoingDoT.ValidateCompleteHealthAccounting();
        IncomingDoT.ValidateCompleteHealthAccounting();

        if (OutgoingDot.Sum != OutgoingDoT.FinalDamage ||
            IncomingDot.Sum != IncomingDoT.FinalDamage)
        {
            throw new InvalidOperationException("Survival DoT damage totals do not reconcile.");
        }

        if (DotKills.Sum != OutgoingDoT.LethalTicks)
            throw new InvalidOperationException("Survival DoT kill observations do not reconcile.");

        if (UnattributedDoTTicks.Sum > IncomingDoT.Ticks ||
            UnattributedDoTDamage.Sum > IncomingDoT.FinalDamage ||
            UnattributedDoTHPDamage.Sum > IncomingDoT.ActualHealthRemoved ||
            UnattributedDoTHPDamage.Sum > UnattributedDoTDamage.Sum)
        {
            throw new InvalidOperationException("Survival unattributed DoT observations do not reconcile.");
        }
    }

    #endregion

    #region Enemy Support Validation

    private void ValidateEnemySupport()
    {
        if (EnemySupportActivations.Sum != EnemyHealingActions.Sum + EnemyBuffActions.Sum + EnemyDebuffActions.Sum)
            throw new InvalidOperationException("Survival enemy support activation categories do not reconcile.");

        if (EnemyHealingTargets.Sum < EnemyHealingActions.Sum ||
            EnemyBuffTargets.Sum < EnemyBuffActions.Sum ||
            EnemyDebuffTargets.Sum < EnemyDebuffActions.Sum)
        {
            throw new InvalidOperationException("Survival enemy support target counts do not reconcile.");
        }

        ValidateModifierPower(EnemyBuffRequested.Sum, EnemyBuffApplicable.Sum, EnemyBuffApplied.Sum, "buff");
        ValidateModifierPower(EnemyDebuffRequested.Sum, EnemyDebuffApplicable.Sum, EnemyDebuffApplied.Sum, "debuff");

        var modifierTargets = EnemyBuffTargets.Sum + EnemyDebuffTargets.Sum;

        if (EnemyModifierDuration.Sum < modifierTargets ||
            (modifierTargets == 0M && EnemyModifierDuration.Sum != 0M))
        {
            throw new InvalidOperationException("Survival enemy modifier duration observations do not reconcile.");
        }

        if (EnemySupportSkills.Values.Sum(count => (long)count) != EnemySupportActivations.Sum ||
            EnemySupportTypes.Values.Sum(count => (long)count) != EnemySupportActivations.Sum)
        {
            throw new InvalidOperationException("Survival enemy support distributions do not reconcile.");
        }

        if (EnemyBuffTargetsByStat.Values.Sum(count => (long)count) != EnemyBuffTargets.Sum ||
            EnemyDebuffTargetsByStat.Values.Sum(count => (long)count) != EnemyDebuffTargets.Sum)
        {
            throw new InvalidOperationException("Survival enemy modifier target distributions do not reconcile.");
        }
    }

    private static void ValidateModifierPower(decimal requested, decimal applicable, decimal applied, string category)
    {
        if (requested < 0M || applicable < 0M || applied < 0M ||
            applicable > requested + ValidationTolerance ||
            applied > applicable + ValidationTolerance)
        {
            throw new InvalidOperationException($"Survival enemy {category} power does not reconcile.");
        }
    }

    #endregion

    #region Death Attribution Validation

    private void ValidateDeathAttribution()
    {
        if (AttributedPlayerDeaths.Sum + UnattributedPlayerDeaths.Sum != Deaths)
            throw new InvalidOperationException("Survival player death attribution does not reconcile.");

        if (DirectPlayerDeaths.Sum + DoTPlayerDeaths.Sum != AttributedPlayerDeaths.Sum)
            throw new InvalidOperationException("Survival attributed death categories do not reconcile.");

        if (PosthumousDoTPlayerDeaths.Sum > DoTPlayerDeaths.Sum ||
            DoTPlayerDeaths.Sum > IncomingDoT.LethalTicks)
        {
            throw new InvalidOperationException("Survival lethal DoT attribution does not reconcile.");
        }

        if (DeathSources.Values.Sum(count => (long)count) != Deaths ||
            DeathCauses.Values.Sum(count => (long)count) != Deaths)
        {
            throw new InvalidOperationException("Survival death source distributions do not reconcile.");
        }

        if (DeathsByBehavior.Values.Sum(count => (long)count) != AttributedPlayerDeaths.Sum)
            throw new InvalidOperationException("Survival death behavior distribution does not reconcile.");

        if (DoTDeathsByElement.Values.Sum(count => (long)count) >
            DeathCauses.GetValueOrDefault(PlayerDeathCause.ElementalDoT))
        {
            throw new InvalidOperationException("Survival lethal element distribution does not reconcile.");
        }

        if (BossDeathPhases.Values.Sum(count => (long)count) > Deaths)
            throw new InvalidOperationException("Survival boss phase deaths exceed total deaths.");
    }

    #endregion

    #region Distribution Validation

    private void ValidateDistributions()
    {
        Dictionary<string, int>[] distributions =
        [
            EnemyActions,
            EnemyBehaviors,
            DeathSources,

            EnemySupportSkills,
            EnemySupportTypes,

            EnemyBuffTargetsByStat,
            EnemyDebuffTargetsByStat
        ];

        if (distributions.Any(d => d.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Value <= 0)))
            throw new InvalidOperationException("Invalid survival distribution observations.");

        if (EnemyBehaviors.Values.Sum(count => (long)count) != Attempts.Sum)
            throw new InvalidOperationException("Survival enemy behavior observations do not reconcile with encounter attempts.");

        if (DeathCauses.Any(x => !Enum.IsDefined(x.Key) || x.Value <= 0) ||
            DeathsByBehavior.Any(x => !Enum.IsDefined(x.Key) || x.Value <= 0) ||
            DoTDeathsByElement.Any(x => !Enum.IsDefined(x.Key) || x.Value <= 0))
        {
            throw new InvalidOperationException("Invalid survival death attribution distributions.");
        }

        if (BossDeathPhases.Any(x => x.Key <= 0 || x.Value <= 0))
            throw new InvalidOperationException("Invalid survival boss death phase distribution.");
    }

    #endregion

    #region Monster Strategy Validation

    private void ValidateStrategies()
    {
        foreach (var (key, stats) in StrategyStats)
        {
            if (!Enum.IsDefined(key.Behavior) || !Enum.IsDefined(key.Threat))
                throw new InvalidOperationException("Invalid survival monster strategy classification.");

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

        if (strategies.Sum(s => s.MonstersEncountered) != Attempts.Sum ||
            strategies.Sum(s => s.EncountersPresent) != Attempts.Sum)
        {
            throw new InvalidOperationException("Survival strategy exposure does not reconcile.");
        }

        if (strategies.Sum(s => s.MonstersDefeated) != DiagnosticMonstersKilled.Sum ||
            strategies.Sum(s => s.MonstersSurvived) != Attempts.Sum - DiagnosticMonstersKilled.Sum)
        {
            throw new InvalidOperationException("Survival strategy outcomes do not reconcile.");
        }

        if (strategies.Sum(s => s.FatalEncountersPresent) != Deaths)
            throw new InvalidOperationException("Survival strategy fatal encounters do not reconcile.");

        if (strategies.Sum(s => s.MonstersDefeatedBeforeFirstAction) != MonstersDefeatedBeforeFirstAction.Sum)
            throw new InvalidOperationException("Survival strategy early defeats do not reconcile.");
    }

    private void ValidateStrategyDamage()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.AttackAttempts) != EnemyAttackAttempts.Sum ||
            strategies.Sum(s => s.AttacksLanded) != EnemyAttacksLanded.Sum ||
            strategies.Sum(s => s.AttacksDodged) != DodgedEnemyAttacks.Sum)
        {
            throw new InvalidOperationException("Survival strategy attack observations do not reconcile.");
        }

        ValidateEqual(
            strategies.Sum(s => (decimal)s.StandardDamageDealt + s.ElementalDamageDealt),
            EnemyResolvedIncoming.Sum,
            "Survival strategy resolved direct damage does not reconcile.");

        ValidateEqual(
            strategies.Sum(s => (decimal)s.ActualPlayerHPDamage - s.ActualDoTHPDamage),
            EnemyActualIncoming.Sum,
            "Survival strategy actual direct HP damage does not reconcile.");

        if (strategies.Sum(s => s.ActualPlayerHPDamage) + UnattributedDoTHPDamage.Sum != ActualPlayerHPDamage.Sum)
            throw new InvalidOperationException("Survival strategy actual HP damage does not reconcile.");

        if (strategies.Sum(s => s.DoTTicks) + UnattributedDoTTicks.Sum != IncomingDoT.Ticks ||
            strategies.Sum(s => s.DoTDamageDealt) + UnattributedDoTDamage.Sum != IncomingDoT.FinalDamage ||
            strategies.Sum(s => s.ActualDoTHPDamage) + UnattributedDoTHPDamage.Sum != IncomingDoT.ActualHealthRemoved)
        {
            throw new InvalidOperationException("Survival strategy DoT accounting does not reconcile.");
        }
    }

    private void ValidateStrategyDeaths()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.PlayerDeathsCaused) != AttributedPlayerDeaths.Sum ||
            strategies.Sum(s => s.DirectPlayerKills) != DirectPlayerDeaths.Sum ||
            strategies.Sum(s => s.DoTPlayerKills) != DoTPlayerDeaths.Sum ||
            strategies.Sum(s => s.PosthumousDoTPlayerKills) != PosthumousDoTPlayerDeaths.Sum)
        {
            throw new InvalidOperationException("Survival strategy death attribution does not reconcile.");
        }

        foreach (var behavior in Enum.GetValues<MonsterBehaviorType>())
        {
            var observed = StrategyStats
                .Where(x => x.Key.Behavior == behavior)
                .Sum(x => x.Value.PlayerDeathsCaused);

            if (observed != DeathsByBehavior.GetValueOrDefault(behavior))
                throw new InvalidOperationException($"Survival death attribution does not reconcile for {behavior}.");
        }
    }

    private void ValidateStrategySupport()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.SupportSkillsUsed) != EnemySupportActivations.Sum ||
            strategies.Sum(s => s.HealingSkillsUsed) != EnemyHealingActions.Sum ||
            strategies.Sum(s => s.BuffSkillsUsed) != EnemyBuffActions.Sum ||
            strategies.Sum(s => s.DebuffSkillsUsed) != EnemyDebuffActions.Sum)
        {
            throw new InvalidOperationException("Survival strategy support activations do not reconcile.");
        }

        if (strategies.Sum(s => s.HealingTargets) != EnemyHealingTargets.Sum ||
            strategies.Sum(s => s.BuffTargets) != EnemyBuffTargets.Sum ||
            strategies.Sum(s => s.DebuffTargets) != EnemyDebuffTargets.Sum)
        {
            throw new InvalidOperationException("Survival strategy support targets do not reconcile.");
        }

        if (strategies.Sum(s => s.HealingRestored) != EnemyHealing.Sum)
            throw new InvalidOperationException("Survival strategy actual healing does not reconcile.");

        (decimal Expected, decimal Observed)[] observations =
        [
            (EnemyHealingRequested.Sum, strategies.Sum(s => s.HealingRequested)),
            (EnemyHealingPrevented.Sum, strategies.Sum(s => s.HealingPrevented)),
            (EnemyOverhealing.Sum, strategies.Sum(s => s.HealingOverhealing)),
            (EnemyHealingRoundingAdjustment.Sum, strategies.Sum(s => s.HealingRoundingAdjustment)),

            (EnemyBuffRequested.Sum, strategies.Sum(s => s.BuffPowerRequested)),
            (EnemyBuffApplicable.Sum, strategies.Sum(s => s.BuffPowerApplicable)),
            (EnemyBuffApplied.Sum, strategies.Sum(s => s.BuffPowerApplied)),

            (EnemyDebuffRequested.Sum, strategies.Sum(s => s.DebuffPowerRequested)),
            (EnemyDebuffApplicable.Sum, strategies.Sum(s => s.DebuffPowerApplicable)),
            (EnemyDebuffApplied.Sum, strategies.Sum(s => s.DebuffPowerApplied))
        ];

        if (observations.Any(x => Math.Abs(x.Expected - x.Observed) > ValidationTolerance))
            throw new InvalidOperationException("Survival strategy support power does not reconcile.");

        if (strategies.Sum(s => s.SupportModifierDurationTotal) != EnemyModifierDuration.Sum)
            throw new InvalidOperationException("Survival strategy modifier durations do not reconcile.");
    }

    #endregion

    private static void ValidateEqual(decimal expected, decimal observed, string message)
    {
        if (Math.Abs(expected - observed) > ValidationTolerance)
        {
            throw new InvalidOperationException(
                $"{message} Expected={expected}, Actual={observed}.");
        }
    }

    #endregion
}