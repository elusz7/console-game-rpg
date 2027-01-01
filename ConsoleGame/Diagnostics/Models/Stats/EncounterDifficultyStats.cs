using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;
using DecimalMetric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class EncounterDifficultyStats
{
    private const decimal ValidationTolerance = 0.000001M;

    #region Outcome Counters

    public int Samples, Victories, Deaths, Stalls, Timeouts;
    public int EarlyDeaths, DeathsWithHealing;

    #endregion

    #region Measurements

    public readonly Dictionary<string, Metric> Measurements = new(StringComparer.Ordinal);
    public readonly Dictionary<string, DecimalMetric> Costs = new(StringComparer.Ordinal);

    #endregion

    #region Encounter Distributions

    public readonly Dictionary<string, int> OpeningBehaviors = new();
    public readonly Dictionary<string, int> OpeningBehaviorThreats = new();

    public readonly Dictionary<string, int> EnemyActions = new();
    public readonly Dictionary<string, int> EnemySkills = new();
    public readonly Dictionary<string, int> EnemyBehaviors = new();
    public readonly Dictionary<string, int> EnemyBehaviorThreats = new();

    public readonly SortedDictionary<int, int> RoundHistogram = new();
    public readonly SortedDictionary<long, int> HealthLossHistogram = new();

    #endregion

    #region Enemy Support Distributions

    public readonly Dictionary<string, int> EnemySupportTypes = new();
    public readonly Dictionary<string, int> EnemySupportSkills = new();
    public readonly Dictionary<string, int> EnemySupportBehaviors = new();

    public readonly Dictionary<string, int> EnemyBuffTargetsByStat = new();
    public readonly Dictionary<string, int> EnemyDebuffTargetsByStat = new();

    #endregion

    #region Death Attribution Distributions

    public readonly Dictionary<string, int> DeathSources = new(StringComparer.OrdinalIgnoreCase);

    public readonly Dictionary<PlayerDeathCause, int> DeathCauses = new();
    public readonly Dictionary<MonsterBehaviorType, int> DeathsByBehavior = new();
    public readonly Dictionary<ElementType, int> DoTDeathsByElement = new();

    #endregion

    #region Detailed Combat Statistics

    public readonly DoTCombatStats OutgoingDoT = new();
    public readonly DoTCombatStats IncomingDoT = new();

    public readonly Dictionary<MonsterStrategyKey, MonsterStrategyStats> StrategyStats = new();

    #endregion

    #region Calculated Outcome Statistics

    public bool HasSamples => Samples > 0;

    public decimal WinRate => SafeRatio(Victories, Samples);

    public decimal DeathRate => SafeRatio(Deaths, Samples);

    public decimal StallRate => SafeRatio(Stalls, Samples);

    public decimal TimeoutRate => SafeRatio(Timeouts, Samples);

    public decimal EarlyDeathRate => SafeRatio(EarlyDeaths, Deaths);

    public decimal DeathWithHealingRate => SafeRatio(DeathsWithHealing, Deaths);

    public decimal MeanRounds => SafeRatio(Total("Rounds"), Samples);

    public decimal MeanHealthLost => SafeRatio(Total("HealthLost"), Samples);

    public decimal MonsterDefeatRate =>
        SafeRatio(Total("Defeated"), Total("Enemies"));

    #endregion

    #region Calculated Initiative Statistics

    public decimal PlayerFirstRoundProbability =>
        SafeRatio(Total("PlayerFirstRounds"), Total("InitiativeRounds"));

    public decimal PlayerFirstEncounterProbability =>
        SafeRatio(Total("PlayerFirstEncounters"), Total("ObservedCombatEncounters"));

    public decimal MeanPlayerEffectiveSpeed =>
        SafeRatio(Total("PlayerEffectiveSpeedTotal"), Total("PlayerEffectiveSpeedSamples"));

    public decimal MeanMonsterEffectiveSpeed =>
        SafeRatio(Total("MonsterEffectiveSpeedTotal"), Total("MonsterEffectiveSpeedSamples"));

    public decimal InitiativeTiesPerRound =>
        SafeRatio(Total("InitiativeTies"), Total("InitiativeRounds"));

    public decimal AverageEnemyTurnsPerEncounter =>
        SafeRatio(Total("ExecutedEnemyTurns"), Total("ObservedCombatEncounters"));

    #endregion

    #region Calculated Combat Effectiveness

    public decimal EnemyAttackHitRate =>
        SafeRatio(Total("EnemyAttacksNotDodged"), Total("EnemyAttackAttempts"));

    public decimal EnemyAttackDodgeRate =>
        SafeRatio(Total("DodgedEnemyAttacks"), Total("EnemyAttackAttempts"));

    public decimal OneHitKillRate =>
        SafeRatio(Total("OneHitKills"), Total("DiagnosticMonstersKilled"));

    public decimal OneRoundVictoryRate =>
        SafeRatio(Total("OneRoundVictories"), Samples);

    public decimal OneRoundShareOfVictories =>
        SafeRatio(Total("OneRoundVictories"), Victories);

    public decimal DamageFreeVictoryRate =>
        SafeRatio(Total("DamageFreeVictories"), Victories);

    public decimal DefeatedBeforeFirstActionRate =>
        SafeRatio(Total("MonstersDefeatedBeforeFirstAction"), Total("DiagnosticMonstersKilled"));

    public decimal DirectHitKillShare =>
        SafeRatio(Total("DirectHitKills"), Total("DiagnosticMonstersKilled"));

    public decimal DoTKillShare =>
        SafeRatio(Total("DotKills"), Total("DiagnosticMonstersKilled"));

    public decimal AverageBasicAttacksPerKill =>
        SafeRatio(Total("BasicAttacks"), Total("DiagnosticMonstersKilled"));

    public decimal AverageBasicAttackDamage =>
        SafeRatio(Total("BasicAttackResolvedDamage"), Total("BasicAttacks"));

    public decimal UltimateActivationShare =>
        SafeRatio(Total("Ultimates"), Total("Skills"));

    #endregion

    #region Calculated Damage Statistics

    public decimal TotalStandardDamage => Total("DirectStandard");

    public decimal TotalDirectElementalDamage => Total("DirectElemental");

    public decimal TotalDirectDamage => TotalStandardDamage + TotalDirectElementalDamage;

    public decimal TotalResolvedDamage => TotalDirectDamage + OutgoingDoT.FinalDamage;

    public decimal TotalElementalDamage => TotalDirectElementalDamage + OutgoingDoT.FinalDamage;

    public decimal TotalActualIncomingDamage => Total("ActualPlayerHPDamage");

    public decimal ActualDirectPlayerHPDamage => Total("EnemyActionHPLoss");

    public decimal ActualDoTPlayerHPDamage => IncomingDoT.ActualHealthRemoved;

    public decimal OutgoingElementalDamageShare =>
        SafeRatio(TotalElementalDamage, TotalResolvedDamage);

    public decimal OutgoingDoTDamageShare =>
        SafeRatio(OutgoingDoT.FinalDamage, TotalResolvedDamage);

    public decimal IncomingDoTHPDamageShare =>
        SafeRatio(ActualDoTPlayerHPDamage, TotalActualIncomingDamage);

    public decimal AverageResolvedDamagePerEncounter =>
        SafeRatio(TotalResolvedDamage, Samples);

    public decimal AverageActualIncomingDamagePerEncounter =>
        SafeRatio(TotalActualIncomingDamage, Samples);

    public decimal AverageResolvedDamagePerKill =>
        SafeRatio(TotalResolvedDamage, Total("DiagnosticMonstersKilled"));

    public decimal AverageEnemyResolvedDamagePerAttack =>
        SafeRatio(Total("EnemyResolvedDamage"), Total("EnemyAttackAttempts"));

    public decimal AverageEnemyActualDamagePerAttack =>
        SafeRatio(ActualDirectPlayerHPDamage, Total("EnemyAttackAttempts"));

    public decimal AverageEnemyActualDamagePerLandedAttack =>
        SafeRatio(ActualDirectPlayerHPDamage, Total("EnemyAttacksNotDodged"));

    public decimal EnemyDirectOverkillRate =>
        SafeRatio(Total("EnemyOverkill"), Total("EnemyResolvedDamage"));

    #endregion

    #region Calculated Player Healing Statistics

    public decimal TotalCombatHealing =>
        Total("ConsumableHealing") + Total("SkillHealing");

    public decimal TotalCombatHealingRequested =>
        Total("HealingRequested") + Total("SkillHealingRequested");

    public decimal TotalCombatHealingPrevented =>
        Total("HealingEffectLoss") + Total("SkillHealingEffectLoss");

    public decimal TotalCombatOverhealing =>
        Total("Overhealing") + Total("SkillOverhealing");

    public decimal TotalCombatHealingWaste =>
        Total("HealthWaste") + Total("SkillHealingWaste");

    public decimal TotalCombatHealingRoundingAdjustment =>
        Total("HealingRoundingAdjustment") + Total("SkillHealingRoundingAdjustment");

    public decimal ConsumableApplicableHealing =>
        Total("HealingRequested") - Total("HealthWaste");

    public decimal SkillApplicableHealing =>
        Total("SkillHealingRequested") - Total("SkillHealingWaste");

    public decimal TotalApplicableHealing =>
        ConsumableApplicableHealing + SkillApplicableHealing;

    public decimal ConsumableHealingEfficiency =>
        SafeRatio(Total("ConsumableHealing"), Total("HealingRequested"));

    public decimal SkillHealingEfficiency =>
        SafeRatio(Total("SkillHealing"), Total("SkillHealingRequested"));

    public decimal CombatHealingEfficiency =>
        SafeRatio(TotalCombatHealing, TotalCombatHealingRequested);

    public decimal ConsumableHealingWasteRate =>
        SafeRatio(Total("HealthWaste"), Total("HealingRequested"));

    public decimal SkillHealingWasteRate =>
        SafeRatio(Total("SkillHealingWaste"), Total("SkillHealingRequested"));

    public decimal CombatHealingWasteRate =>
        SafeRatio(TotalCombatHealingWaste, TotalCombatHealingRequested);

    public decimal ConsumableHealingShare =>
        SafeRatio(Total("ConsumableHealing"), TotalCombatHealing);

    public decimal SkillHealingShare =>
        SafeRatio(Total("SkillHealing"), TotalCombatHealing);

    public decimal CombatHealingCoverage =>
        SafeRatio(TotalCombatHealing, TotalActualIncomingDamage);

    public decimal AverageHealingPerEncounter =>
        SafeRatio(TotalCombatHealing, Samples);

    public decimal AverageHealingPerCharge =>
        SafeRatio(Total("ConsumableHealing"), Total("HealthUses"));

    public decimal AverageRequestedHealingPerCharge =>
        SafeRatio(Total("HealingRequested"), Total("HealthUses"));

    public decimal AverageHealingWastePerCharge =>
        SafeRatio(Total("HealthWaste"), Total("HealthUses"));

    #endregion

    #region Calculated Repair and Resource Statistics

    public decimal RepairPowerRequested =>
        Total("RepairRestored") + Total("RepairWaste");

    public decimal ResourcePowerRequested =>
        Total("ResourceRestored") + Total("ResourceWaste");

    public decimal RepairEfficiency =>
        SafeRatio(Total("RepairRestored"), RepairPowerRequested);

    public decimal ResourceRestorationEfficiency =>
        SafeRatio(Total("ResourceRestored"), ResourcePowerRequested);

    public decimal AverageRepairPerCharge =>
        SafeRatio(Total("RepairRestored"), Total("RepairUses"));

    public decimal AverageResourceRestoredPerCharge =>
        SafeRatio(Total("ResourceRestored"), Total("ResourceUses"));

    public decimal AverageEquipmentWear =>
        SafeRatio(Total("EquipmentWear"), Samples);

    public decimal RepairCoverage =>
        SafeRatio(Total("RepairRestored"), Total("EquipmentWear"));

    #endregion

    #region Calculated Enemy Support Statistics

    public decimal EnemyHealingWaste =>
        Total("EnemyHealingPrevented") + Total("EnemyOverhealing");

    public decimal EnemyApplicableHealing =>
        Total("EnemyHealingRequested") - EnemyHealingWaste;

    public decimal EnemyHealingEfficiency =>
        SafeRatio(Total("EnemyHealing"), Total("EnemyHealingRequested"));

    public decimal EnemyHealingWasteRate =>
        SafeRatio(EnemyHealingWaste, Total("EnemyHealingRequested"));

    public decimal EnemySelfHealingShare =>
        SafeRatio(Total("EnemySelfHealing"), Total("EnemyHealing"));

    public decimal EnemyAllyHealingShare =>
        SafeRatio(Total("EnemyAllyHealing"), Total("EnemyHealing"));

    public decimal AverageEnemyHealingPerActivation =>
        SafeRatio(Total("EnemyHealing"), Total("EnemyHealingActions"));

    public decimal AverageEnemyHealingPerTarget =>
        SafeRatio(Total("EnemyHealing"), Total("EnemyHealingTargets"));

    public decimal AverageEnemySupportActivations =>
        SafeRatio(Total("EnemySupportActions"), Samples);

    public decimal EnemyBuffApplicabilityRatio =>
        SafeRatio(Total("EnemyBuffPowerApplicable"), Total("EnemyBuffPowerRequested"));

    public decimal EnemyBuffApplicationEfficiency =>
        SafeRatio(Total("EnemyBuffPowerApplied"), Total("EnemyBuffPowerApplicable"));

    public decimal EnemyBuffApplicationRatio =>
        SafeRatio(Total("EnemyBuffPowerApplied"), Total("EnemyBuffPowerRequested"));

    public decimal EnemyDebuffApplicabilityRatio =>
        SafeRatio(Total("EnemyDebuffPowerApplicable"), Total("EnemyDebuffPowerRequested"));

    public decimal EnemyDebuffApplicationEfficiency =>
        SafeRatio(Total("EnemyDebuffPowerApplied"), Total("EnemyDebuffPowerApplicable"));

    public decimal EnemyDebuffApplicationRatio =>
        SafeRatio(Total("EnemyDebuffPowerApplied"), Total("EnemyDebuffPowerRequested"));

    public decimal AverageEnemyModifierDuration =>
        SafeRatio(Total("EnemySupportModifierDuration"),
            Total("EnemyBuffTargets") + Total("EnemyDebuffTargets"));

    #endregion

    #region Calculated Death Attribution Statistics

    public decimal AttributedDeathRate =>
        SafeRatio(Total("AttributedPlayerDeaths"), Deaths);

    public decimal DirectDeathShare =>
        SafeRatio(Total("DirectPlayerDeaths"), Total("AttributedPlayerDeaths"));

    public decimal DoTDeathShare =>
        SafeRatio(Total("DoTPlayerDeaths"), Total("AttributedPlayerDeaths"));

    public decimal PosthumousDoTDeathShare =>
        SafeRatio(Total("PosthumousDoTPlayerDeaths"), Total("DoTPlayerDeaths"));

    #endregion

    #region Measurement Access

    public decimal Total(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (Measurements.TryGetValue(name, out var metric))
            return metric.Sum;

        if (Samples == 0)
            return 0M;

        throw new InvalidOperationException($"Missing encounter measurement: {name}.");
    }

    public decimal MeanMeasurement(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (Measurements.TryGetValue(name, out var metric))
            return metric.Mean;

        if (Samples == 0)
            return 0M;

        throw new InvalidOperationException($"Missing encounter measurement: {name}.");
    }

    private MonsterStrategyStats GetStrategyStats(MonsterStrategyKey key)
    {
        return Get(StrategyStats, key);
    }

    #endregion

    #region Encounter Aggregation

    public void Add(EncounterOutcome outcome, CombatEnduranceStats s, DiagnosticEncounterObserver observer,
        Player player, List<Monster> monsters, int openingHP, int openingWeapon, long openingArmor,
        long openingEnemyHP, int openingResource, int openingHealthCharges, int openingRepairCharges,
        int openingResourceCharges, IReadOnlyList<(Consumable Item, int Charges, decimal Price)> supplies,
        IReadOnlyList<(Item Item, int Durability)> gear, decimal gearPrice, decimal enchantCost,
        IReadOnlyDictionary<string, decimal> openingStats)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);
        ArgumentNullException.ThrowIfNull(supplies);
        ArgumentNullException.ThrowIfNull(gear);
        ArgumentNullException.ThrowIfNull(openingStats);

        if (!Enum.IsDefined(outcome))
            throw new ArgumentOutOfRangeException(nameof(outcome));

        ArgumentOutOfRangeException.ThrowIfNegative(openingHP);
        ArgumentOutOfRangeException.ThrowIfNegative(openingWeapon);
        ArgumentOutOfRangeException.ThrowIfNegative(openingArmor);
        ArgumentOutOfRangeException.ThrowIfNegative(openingEnemyHP);
        ArgumentOutOfRangeException.ThrowIfNegative(openingResource);

        ArgumentOutOfRangeException.ThrowIfNegative(openingHealthCharges);
        ArgumentOutOfRangeException.ThrowIfNegative(openingRepairCharges);
        ArgumentOutOfRangeException.ThrowIfNegative(openingResourceCharges);

        ArgumentOutOfRangeException.ThrowIfNegative(gearPrice);
        ArgumentOutOfRangeException.ThrowIfNegative(enchantCost);

        if (player.MaxHealth <= 0)
            throw new InvalidOperationException("Encounter player maximum health must be positive.");

        if (monsters.Count == 0)
            throw new InvalidOperationException("Cannot record an encounter without monsters.");

        if (supplies.Any(x => x.Charges <= 0 || x.Price < 0M ||
                              x.Item.Durability < 0 || x.Item.Durability > x.Charges))
        {
            throw new InvalidOperationException("Invalid encounter consumable observations.");
        }

        s.ValidateCombatAccounting();

        var measurements = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var costs = new Dictionary<string, decimal>(StringComparer.Ordinal);

        void M(string name, decimal value)
        {
            if (!measurements.TryAdd(name, value))
                throw new InvalidOperationException($"Duplicate encounter measurement: {name}.");
        }

        void G(string name, decimal value)
        {
            if (!costs.TryAdd(name, value))
                throw new InvalidOperationException($"Duplicate encounter cost measurement: {name}.");
        }

        foreach (var (name, value) in openingStats)
            M(name, value);

        RecordHealthAndResources();
        RecordEnemyPopulation();
        RecordInitiative();
        RecordCombatEffectiveness();
        RecordDeathCounters();
        RecordOutgoingDamage();
        RecordPlayerActivity();
        RecordPlayerRecovery();
        RecordEquipment();
        RecordEnemyActivity();
        RecordEconomicMeasurements();

        ValidateMeasurementSchema(measurements, costs);

        RecordOutcome(outcome, s, observer, healthCharges: EndingCharges(ConsumableType.Health));

        foreach (var (name, value) in measurements)
            Get(Measurements, name).Add(value);

        foreach (var (name, value) in costs)
            Get(Costs, name).Add(value);

        OutgoingDoT.Merge(s.OutgoingDoT);
        IncomingDoT.Merge(s.IncomingDoT);

        foreach (var (key, stats) in s.StrategyStats)
            GetStrategyStats(key).Merge(stats);

        RecordDistributions(observer);

        RoundHistogram[s.Rounds] = checked(RoundHistogram.GetValueOrDefault(s.Rounds) + 1);
        HealthLossHistogram[s.HealthLost] = checked(HealthLossHistogram.GetValueOrDefault(s.HealthLost) + 1);

        // Local measurement collectors

        int EndingCharges(ConsumableType type)
        {
            return supplies.Where(x => x.Item.ConsumableType == type).Sum(x => x.Item.Durability);
        }

        void RecordHealthAndResources()
        {
            var endingHP = Math.Max(0, player.CurrentHealth);

            M("OpeningHP", openingHP);
            M("MaxHP", player.MaxHealth);

            M("EndingHP", endingHP);
            M("EndingHP%", 100M * endingHP / player.MaxHealth);

            M("OverkillDamage", Math.Max(0L, -(long)player.CurrentHealth));

            M("MinObservedHP", observer.MinimumObservedHP);

            M("OpeningResource", openingResource);
            M("EndingResource", player.Archetype.CurrentResource);

            M("Rounds", s.Rounds);
            M("HealthLost", s.HealthLost);

            M("MaxActionHPLoss", observer.MaximumActionLoss);
            M("MaxNetRoundHPLoss", observer.MaximumRoundLoss);
        }

        void RecordEnemyPopulation()
        {
            M("OpeningEnemyHP", openingEnemyHP);

            M("EndingEnemyHP", monsters.Sum(m => (long)Math.Max(0, m.CurrentHealth)));

            M("EnemyEndingOverkill", monsters.Sum(m => Math.Max(0L, -(long)m.CurrentHealth)));

            M("Enemies", monsters.Count);
            M("Defeated", monsters.Count(m => m.CurrentHealth <= 0));
        }

        void RecordInitiative()
        {
            M("InitiativeRounds", s.InitiativeRounds);
            M("PlayerFirstRounds", s.PlayerFirstRounds);

            M("PlayerFirstRoundPercent", PercentageValue(s.PlayerFirstRounds, s.InitiativeRounds));

            M("InitiativeTies", s.InitiativeTies);

            M("ObservedCombatEncounters", s.ObservedCombatEncounters);
            M("PlayerFirstEncounters", s.PlayerFirstEncounters);

            M("PlayerFirstEncounterPercent", PercentageValue(s.PlayerFirstEncounters, s.ObservedCombatEncounters));

            M("PlayerEffectiveSpeedTotal", s.PlayerEffectiveSpeedTotal);
            M("PlayerEffectiveSpeedSamples", s.PlayerEffectiveSpeedSamples);

            M("MonsterEffectiveSpeedTotal", s.MonsterEffectiveSpeedTotal);
            M("MonsterEffectiveSpeedSamples", s.MonsterEffectiveSpeedSamples);

            M("MeanPlayerEffectiveSpeed", SafeRatio(s.PlayerEffectiveSpeedTotal, s.PlayerEffectiveSpeedSamples));

            M("MeanMonsterEffectiveSpeed", SafeRatio(s.MonsterEffectiveSpeedTotal, s.MonsterEffectiveSpeedSamples));

            M("ExecutedEnemyTurns", s.ExecutedEnemyTurns);

            M("ExecutedEnemyTurnsPerEncounter", SafeRatio(s.ExecutedEnemyTurns, s.ObservedCombatEncounters));

            M("ScheduledEnemyTurnsSkipped", s.ScheduledEnemyTurnsSkipped);

            M("EnemyActionsPreventedByDefeat", s.EnemyActionsPreventedByDefeat);

            M("EnemyTurnsPreventedByDefeat", s.EnemyTurnsPreventedByDefeat);

            M("MonstersDefeatedBeforeFirstAction", s.MonstersDefeatedBeforeFirstAction);
        }

        void RecordCombatEffectiveness()
        {
            M("EnemyAttackAttempts", s.EnemyAttackAttempts);
            M("EnemyAttacksNotDodged", s.EnemyAttacksLanded);

            M("DodgedEnemyAttacks", s.DodgedEnemyAttacks);
            M("DodgedPlayerAttacks", s.DodgedPlayerAttacks);

            M("OneHitKills", s.OneHitKills);

            M("OneHitKillPercent", PercentageValue(s.OneHitKills, s.DiagnosticMonstersKilled));

            M("OneRoundVictories", s.OneRoundVictories);

            M("OneRoundVictoryPercent", PercentageValue(s.OneRoundVictories, s.ObservedCombatEncounters));

            M("DamageFreeVictories", s.DamageFreeVictories);

            M("DamageFreeVictoryPercent", outcome == EncounterOutcome.Victory ? 100M * s.DamageFreeVictories : 0M);

            M("DiagnosticMonstersKilled", s.DiagnosticMonstersKilled);

            M("DirectHitKills", s.DirectHitKills);
            M("DotKills", s.DotKills);

            M("BasicAttackResolvedDamage", s.BasicAttackResolvedDamage);

            M("ActualPlayerHPDamage", s.ActualPlayerHPDamage);
        }

        void RecordDeathCounters()
        {
            M("AttributedPlayerDeaths", s.AttributedPlayerDeaths);
            M("UnattributedPlayerDeaths", s.UnattributedPlayerDeaths);

            M("DirectPlayerDeaths", s.DirectPlayerDeaths);
            M("DoTPlayerDeaths", s.DoTPlayerDeaths);
            M("PosthumousDoTPlayerDeaths", s.PosthumousDoTPlayerDeaths);

            M("UnattributedDoTTicks", s.UnattributedDoTTicks);
            M("UnattributedDoTDamage", s.UnattributedDoTDamage);
            M("UnattributedDoTHPDamage", s.UnattributedDoTHPDamage);
        }

        void RecordOutgoingDamage()
        {
            M("DirectStandard", (decimal)s.DamageDealt - s.ElementalDamageDealt);
            M("DirectElemental", s.ElementalDamageDealt);

            M("OutgoingDoT", s.OutgoingDoT.FinalDamage);
            M("IncomingDoT", s.IncomingDoT.FinalDamage);

            M("DoTKills", s.OutgoingDoT.LethalTicks);

            RecordDoT("OutgoingDoT", s.OutgoingDoT);
            RecordDoT("IncomingDoT", s.IncomingDoT);
        }

        void RecordDoT(string prefix, DoTCombatStats dot)
        {
            M($"{prefix}Ticks", dot.Ticks);
            M($"{prefix}DamagingTicks", dot.DamagingTicks);
            M($"{prefix}ZeroTicks", dot.ZeroDamageTicks);

            M($"{prefix}RawDamage", dot.RawDamage);
            M($"{prefix}MitigatedDamage", dot.MitigatedDamage);

            M($"{prefix}Prevented", dot.DamagePrevented);
            M($"{prefix}Amplified", dot.DamageAmplified);

            M($"{prefix}RoundingAdjustment", dot.RoundingAdjustment);

            M($"{prefix}HealthAccountedTicks", dot.HealthAccountedTicks);
            M($"{prefix}HealthAccountedDamage", dot.HealthAccountedDamage);

            M($"{prefix}HPRemoved", dot.ActualHealthRemoved);
            M($"{prefix}Overkill", dot.Overkill);

            M($"{prefix}LethalTicks", dot.LethalTicks);
            M($"{prefix}BossPhaseTransitions", dot.BossPhaseTransitions);
        }

        void RecordPlayerActivity()
        {
            M("BasicAttacks", s.Attacks);
            M("Skills", s.Skills);
            M("Ultimates", s.Ultimates);

            M("UnaffordableSkillObservations", s.UnaffordableSkills);
            M("InferiorSkillsSkipped", s.InferiorSkillsSkipped);

            M("HealthUses", s.HealthUses);
            M("RepairUses", s.RepairUses);
            M("ResourceUses", s.ResourceUses);

            M("OpeningHealthCharges", openingHealthCharges);
            M("OpeningRepairCharges", openingRepairCharges);
            M("OpeningResourceCharges", openingResourceCharges);

            M("EndingHealthCharges", EndingCharges(ConsumableType.Health));
            M("EndingRepairCharges", EndingCharges(ConsumableType.Durability));
            M("EndingResourceCharges", EndingCharges(ConsumableType.Resource));
        }

        void RecordPlayerRecovery()
        {
            M("ConsumableHealing", s.HealthRestoredByConsumables);
            M("SkillHealing", s.HealthRestoredBySkills);

            // Consumable healing
            M("HealingRequested", s.HealthPowerRequested);

            M("HealingEffectLoss", s.HealthPowerPreventedByEffects);

            M("Overhealing", s.HealthPowerLostToOverhealing);

            M("HealingRoundingAdjustment", s.HealthRoundingAdjustment);

            M("HealthWaste", s.HealthPowerWasted);

            // Skill healing
            M("SkillHealingRequested", s.SkillHealingRequested);

            M("SkillHealingEffectLoss", s.SkillHealingPreventedByEffects);

            M("SkillOverhealing", s.SkillHealingLostToOverhealing);

            M("SkillHealingRoundingAdjustment", s.SkillHealingRoundingAdjustment);

            M("SkillHealingWaste", s.SkillHealingPowerWasted);

            // Combined combat healing
            M("TotalCombatHealing", s.HealthRestored);

            M("TotalCombatHealingRequested", s.TotalCombatHealingRequested);

            M("TotalCombatHealingPrevented", s.TotalCombatHealingPrevented);

            M("TotalCombatOverhealing", s.TotalCombatOverhealing);

            M("TotalCombatHealingWaste", s.TotalCombatHealingWaste);

            M("TotalCombatHealingRoundingAdjustment", s.TotalCombatHealingRoundingAdjustment);

            // Other restoration
            M("RepairRestored", s.DurabilityRestored);
            M("RepairWaste", s.RepairPowerWasted);

            M("ResourceRestored", s.ResourceRestored);
            M("ResourceWaste", s.ResourcePowerWasted);
        }

        void RecordEquipment()
        {
            var endWeapon = gear.Where(x => x.Item is Weapon).Sum(x => (long)x.Item.Durability);

            var endArmor = gear.Where(x => x.Item is Armor).Sum(x => (long)x.Item.Durability);

            M("OpeningWeaponDur", openingWeapon);
            M("EndingWeaponDur", endWeapon);

            M("OpeningArmorDur", openingArmor);
            M("EndingArmorDur", endArmor);

            M("EquipmentWear", (decimal)openingWeapon + openingArmor + s.DurabilityRestored - endWeapon - endArmor);

            M("WeaponBreaks", s.WeaponBreaks);
            M("ArmorBreaks", s.ArmorBreaks);

            M("WeaponlessTurns", s.NoWeaponTurns);
        }

        void RecordEnemyActivity()
        {
            // Attack activity
            M("EnemyActions", observer.MonsterActions);
            M("EnemyDodgedActions", observer.DodgedActions);

            // Support activity
            M("EnemySupportActions", observer.SupportActions);

            M("EnemyHealingActions", observer.HealingActions);
            M("EnemyBuffActions", observer.BuffActions);
            M("EnemyDebuffActions", observer.DebuffActions);

            M("EnemySupportTargets", observer.SupportTargets);

            M("EnemyHealingTargets", observer.HealingTargets);
            M("EnemyBuffTargets", observer.BuffTargets);
            M("EnemyDebuffTargets", observer.DebuffTargets);

            // Direct damage
            M("EnemyRawDamage", observer.EnemyRawDamage);
            M("EnemyResolvedDamage", observer.EnemyResolvedDamage);

            M("EnemyActionHPLoss", observer.EnemyActionHPLoss);
            M("EnemyOverkill", observer.EnemyOverkill);

            // Healing
            M("EnemyHealing", observer.EnemyHealing);

            M("EnemySelfHealing", observer.EnemySelfHealing);
            M("EnemyAllyHealing", observer.EnemyAllyHealing);

            M("EnemyHealingRequested", observer.EnemyHealingRequested);
            M("EnemyHealingPrevented", observer.EnemyHealingPrevented);

            M("EnemyOverhealing", observer.EnemyOverhealing);

            M("EnemyHealingRoundingAdjustment", observer.EnemyHealingRoundingAdjustment);

            // Buffs
            M("EnemyBuffPowerRequested", observer.BuffPowerRequested);
            M("EnemyBuffPowerApplicable", observer.BuffPowerApplicable);
            M("EnemyBuffPowerApplied", observer.BuffPowerApplied);

            // Debuffs
            M("EnemyDebuffPowerRequested", observer.DebuffPowerRequested);
            M("EnemyDebuffPowerApplicable", observer.DebuffPowerApplicable);
            M("EnemyDebuffPowerApplied", observer.DebuffPowerApplied);

            M("EnemySupportModifierDuration", observer.SupportModifierDurationTotal);
        }

        void RecordEconomicMeasurements()
        {
            G("GearRetail", gearPrice);
            G("BenchmarkEnchantCost", enchantCost);

            G("SupplyRetail", supplies.Sum(x => x.Price));

            G("ConsumedChargeValue", supplies.Sum(x => x.Price * (x.Charges - x.Item.Durability) / x.Charges));
        }
    }

    #endregion

    #region Outcome Recording

    private void RecordOutcome(EncounterOutcome outcome, CombatEnduranceStats s,
        DiagnosticEncounterObserver observer, int healthCharges)
    {
        checked
        {
            Samples++;

            switch (outcome)
            {
                case EncounterOutcome.Victory:
                    Victories++;
                    break;

                case EncounterOutcome.Death:
                    Deaths++;

                    if (s.DeathBeforeFirstAction > 0)
                        EarlyDeaths++;

                    if (healthCharges > 0)
                        DeathsWithHealing++;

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
        }
    }

    private void RecordDeathSource(DiagnosticEncounterObserver observer)
    {
        var attribution = observer.DeathAttribution;

        Increment(DeathSources, GetDeathSource(observer));

        Increment(DeathCauses, attribution?.Cause ?? PlayerDeathCause.Unknown);

        if (attribution?.HasMonsterAttribution == true && attribution.Behavior is { } behavior)
            Increment(DeathsByBehavior, behavior);

        if (attribution?.Cause == PlayerDeathCause.ElementalDoT && attribution.Element is { } element)
            Increment(DoTDeathsByElement, element);
    }

    private static string GetDeathSource(DiagnosticEncounterObserver observer)
    {
        var attribution = observer.DeathAttribution;

        if (attribution == null)
            return "Unattributed combat death";

        return attribution.Cause switch
        {
            PlayerDeathCause.BasicAttack when attribution.PrecedingSupportSkillName != null =>
                $"Basic after support: {attribution.PrecedingSupportSkillName}",

            PlayerDeathCause.BasicAttack => "Basic attack",

            PlayerDeathCause.DamageSkill => $"Damage skill: {attribution.SkillName}",

            PlayerDeathCause.UltimateSkill => $"Ultimate: {attribution.SkillName}",

            PlayerDeathCause.BossSkill => $"Signature: {attribution.SkillName}",

            PlayerDeathCause.ElementalDoT => $"DoT: {attribution.Element}",

            _ => "Unattributed combat death"
        };
    }

    #endregion

    #region Distribution Recording

    private void RecordDistributions(DiagnosticEncounterObserver observer)
    {
        MergeCounts(OpeningBehaviors, observer.OpeningBehaviors);
        MergeCounts(OpeningBehaviorThreats, observer.OpeningBehaviorThreats);

        MergeCounts(EnemyActions, observer.Actions);
        MergeCounts(EnemySkills, observer.Skills);

        MergeCounts(EnemyBehaviors, observer.Behaviors);
        MergeCounts(EnemyBehaviorThreats, observer.BehaviorThreats);

        MergeCounts(EnemySupportTypes, observer.SupportTypes);
        MergeCounts(EnemySupportSkills, observer.SupportSkills);
        MergeCounts(EnemySupportBehaviors, observer.SupportBehaviors);

        MergeCounts(EnemyBuffTargetsByStat, observer.BuffTargetsByStat);
        MergeCounts(EnemyDebuffTargetsByStat, observer.DebuffTargetsByStat);
    }

    #endregion

    #region Measurement Schema

    private static readonly HashSet<string> SignedMeasurements = new(StringComparer.Ordinal)
    {
        "HealingRoundingAdjustment",
        "SkillHealingRoundingAdjustment",
        "TotalCombatHealingRoundingAdjustment",
        "EnemyHealingRoundingAdjustment",
        "OutgoingDoTRoundingAdjustment",
        "IncomingDoTRoundingAdjustment"
    };

    private static readonly string[] RequiredCosts =
    [
        "GearRetail",
        "BenchmarkEnchantCost",
        "SupplyRetail",
        "ConsumedChargeValue"
    ];

    private static readonly string[] RequiredMeasurements =
    [
        "OpeningHP", "MaxHP", "EndingHP", "EndingHP%",
        "OverkillDamage", "MinObservedHP",

        "OpeningResource", "EndingResource",

        "OpeningEnemyHP", "EndingEnemyHP", "EnemyEndingOverkill",
        "Enemies", "Defeated",

        "Rounds", "HealthLost",
        "MaxActionHPLoss", "MaxNetRoundHPLoss",

        "InitiativeRounds", "PlayerFirstRounds",
        "PlayerFirstRoundPercent", "InitiativeTies",

        "ObservedCombatEncounters", "PlayerFirstEncounters",
        "PlayerFirstEncounterPercent",

        "PlayerEffectiveSpeedTotal", "PlayerEffectiveSpeedSamples",
        "MonsterEffectiveSpeedTotal", "MonsterEffectiveSpeedSamples",

        "MeanPlayerEffectiveSpeed", "MeanMonsterEffectiveSpeed",

        "ExecutedEnemyTurns", "ExecutedEnemyTurnsPerEncounter",
        "ScheduledEnemyTurnsSkipped",
        "EnemyActionsPreventedByDefeat",
        "EnemyTurnsPreventedByDefeat",
        "MonstersDefeatedBeforeFirstAction",

        "EnemyAttackAttempts", "EnemyAttacksNotDodged",
        "DodgedEnemyAttacks", "DodgedPlayerAttacks",

        "OneHitKills", "OneHitKillPercent",
        "OneRoundVictories", "OneRoundVictoryPercent",
        "DamageFreeVictories", "DamageFreeVictoryPercent",

        "DiagnosticMonstersKilled", "DirectHitKills", "DotKills",
        "BasicAttackResolvedDamage", "ActualPlayerHPDamage",

        "AttributedPlayerDeaths", "UnattributedPlayerDeaths",
        "DirectPlayerDeaths", "DoTPlayerDeaths", "PosthumousDoTPlayerDeaths",

        "UnattributedDoTTicks", "UnattributedDoTDamage", "UnattributedDoTHPDamage",

        "DirectStandard", "DirectElemental",
        "OutgoingDoT", "IncomingDoT", "DoTKills",

        "BasicAttacks", "Skills", "Ultimates",
        "UnaffordableSkillObservations", "InferiorSkillsSkipped",

        "HealthUses", "RepairUses", "ResourceUses",

        "OpeningHealthCharges", "OpeningRepairCharges", "OpeningResourceCharges",
        "EndingHealthCharges", "EndingRepairCharges", "EndingResourceCharges",

        "ConsumableHealing", "SkillHealing",

        "HealingRequested", "HealingEffectLoss",
        "Overhealing", "HealingRoundingAdjustment", "HealthWaste",

        "SkillHealingRequested", "SkillHealingEffectLoss",
        "SkillOverhealing", "SkillHealingRoundingAdjustment", "SkillHealingWaste",

        "TotalCombatHealing", "TotalCombatHealingRequested",
        "TotalCombatHealingPrevented", "TotalCombatOverhealing",
        "TotalCombatHealingWaste", "TotalCombatHealingRoundingAdjustment",

        "RepairRestored", "RepairWaste",
        "ResourceRestored", "ResourceWaste",

        "OpeningWeaponDur", "EndingWeaponDur",
        "OpeningArmorDur", "EndingArmorDur",
        "EquipmentWear",

        "WeaponBreaks", "ArmorBreaks", "WeaponlessTurns",

        "EnemyActions", "EnemyDodgedActions",

        "EnemySupportActions",
        "EnemyHealingActions", "EnemyBuffActions", "EnemyDebuffActions",

        "EnemySupportTargets",
        "EnemyHealingTargets", "EnemyBuffTargets", "EnemyDebuffTargets",

        "EnemyRawDamage", "EnemyResolvedDamage",
        "EnemyActionHPLoss", "EnemyOverkill",

        "EnemyHealing", "EnemySelfHealing", "EnemyAllyHealing",
        "EnemyHealingRequested", "EnemyHealingPrevented",
        "EnemyOverhealing", "EnemyHealingRoundingAdjustment",

        "EnemyBuffPowerRequested", "EnemyBuffPowerApplicable", "EnemyBuffPowerApplied",

        "EnemyDebuffPowerRequested", "EnemyDebuffPowerApplicable", "EnemyDebuffPowerApplied",

        "EnemySupportModifierDuration"
    ];

    private static readonly string[] DoTMeasurementSuffixes =
    [
        "Ticks", "DamagingTicks", "ZeroTicks",

        "RawDamage", "MitigatedDamage",
        "Prevented", "Amplified", "RoundingAdjustment",

        "HealthAccountedTicks", "HealthAccountedDamage",

        "HPRemoved", "Overkill",
        "LethalTicks", "BossPhaseTransitions"
    ];

    private static readonly HashSet<string> RequiredMeasurementNames = BuildRequiredMeasurementNames();

    private static HashSet<string> BuildRequiredMeasurementNames()
    {
        var names = new HashSet<string>(RequiredMeasurements, StringComparer.Ordinal);

        foreach (var prefix in new[] { "OutgoingDoT", "IncomingDoT" })
        {
            foreach (var suffix in DoTMeasurementSuffixes)
                names.Add(prefix + suffix);
        }

        return names;
    }

    private void ValidateMeasurementSchema(IReadOnlyDictionary<string, decimal> measurements,
        IReadOnlyDictionary<string, decimal> costs)
    {
        foreach (var name in RequiredMeasurementNames)
        {
            if (!measurements.TryGetValue(name, out var value))
                throw new InvalidOperationException($"Missing encounter measurement: {name}.");

            if (!SignedMeasurements.Contains(name) && value < 0M)
                throw new InvalidOperationException($"Negative encounter measurement: {name}.");
        }

        foreach (var name in RequiredCosts)
        {
            if (!costs.TryGetValue(name, out var value))
                throw new InvalidOperationException($"Missing encounter cost: {name}.");

            if (value < 0M)
                throw new InvalidOperationException($"Negative encounter cost: {name}.");
        }

        if (Samples == 0)
            return;

        if (!Measurements.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(measurements.Keys))
            throw new InvalidOperationException("Encounter measurement schemas differ between observations.");

        if (!Costs.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(costs.Keys))
            throw new InvalidOperationException("Encounter cost schemas differ between observations.");
    }

    #endregion

    #region Merging

    public void Merge(EncounterDifficultyStats other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(this, other))
            throw new ArgumentException("Cannot merge encounter difficulty statistics into themselves.", nameof(other));

        if (other.Samples == 0)
        {
            other.Validate();
            return;
        }

        if (Samples > 0)
        {
            if (!Measurements.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(other.Measurements.Keys))
                throw new InvalidOperationException("Cannot merge different encounter measurement schemas.");

            if (!Costs.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(other.Costs.Keys))
                throw new InvalidOperationException("Cannot merge different encounter cost schemas.");
        }

        checked
        {
            Samples += other.Samples;

            Victories += other.Victories;
            Deaths += other.Deaths;
            Stalls += other.Stalls;
            Timeouts += other.Timeouts;

            EarlyDeaths += other.EarlyDeaths;
            DeathsWithHealing += other.DeathsWithHealing;
        }

        foreach (var (key, metric) in other.Measurements)
            Get(Measurements, key).Merge(metric);

        foreach (var (key, metric) in other.Costs)
            Get(Costs, key).Merge(metric);

        MergeCounts(OpeningBehaviors, other.OpeningBehaviors);
        MergeCounts(OpeningBehaviorThreats, other.OpeningBehaviorThreats);

        MergeCounts(EnemyActions, other.EnemyActions);
        MergeCounts(EnemySkills, other.EnemySkills);
        MergeCounts(EnemyBehaviors, other.EnemyBehaviors);
        MergeCounts(EnemyBehaviorThreats, other.EnemyBehaviorThreats);

        MergeCounts(EnemySupportTypes, other.EnemySupportTypes);
        MergeCounts(EnemySupportSkills, other.EnemySupportSkills);
        MergeCounts(EnemySupportBehaviors, other.EnemySupportBehaviors);

        MergeCounts(EnemyBuffTargetsByStat, other.EnemyBuffTargetsByStat);
        MergeCounts(EnemyDebuffTargetsByStat, other.EnemyDebuffTargetsByStat);

        MergeCounts(DeathSources, other.DeathSources);
        MergeCounts(DeathCauses, other.DeathCauses);
        MergeCounts(DeathsByBehavior, other.DeathsByBehavior);
        MergeCounts(DoTDeathsByElement, other.DoTDeathsByElement);

        MergeHistogram(RoundHistogram, other.RoundHistogram);
        MergeHistogram(HealthLossHistogram, other.HealthLossHistogram);

        OutgoingDoT.Merge(other.OutgoingDoT);
        IncomingDoT.Merge(other.IncomingDoT);

        foreach (var (key, stats) in other.StrategyStats)
            GetStrategyStats(key).Merge(stats);
    }

    private static void MergeHistogram<TKey>(SortedDictionary<TKey, int> destination,
        SortedDictionary<TKey, int> source) where TKey : notnull
    {
        foreach (var (key, count) in source)
            destination[key] = checked(destination.GetValueOrDefault(key) + count);
    }

    #endregion

    #region Percentiles

    public static T Percentile<T>(SortedDictionary<T, int> histogram, decimal fraction) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(histogram);

        if (fraction is <= 0M or > 1M)
            throw new ArgumentOutOfRangeException(nameof(fraction));

        if (histogram.Count == 0)
            throw new ArgumentException("Cannot calculate a percentile from an empty histogram.", nameof(histogram));

        if (histogram.Values.Any(count => count <= 0))
            throw new InvalidOperationException("Histogram contains invalid observation counts.");

        var total = histogram.Values.Sum(count => (long)count);

        var target = Math.Ceiling(total * fraction);

        long cumulative = 0;

        foreach (var (value, count) in histogram)
        {
            cumulative = checked(cumulative + count);

            if (cumulative >= target)
                return value;
        }

        throw new InvalidOperationException("Invalid histogram.");
    }

    #endregion

    #region Validation

    public void Validate()
    {
        ValidateOutcomes();
        ValidateSamples();

        ValidatePopulation();
        ValidateHealth();
        ValidateInitiative();
        ValidateCombatEffectiveness();

        ValidateEnemyActions();
        ValidateEnemyDamage();
        ValidateEnemySupport();

        ValidatePlayerHealing();
        ValidateConsumables();
        ValidateEquipment();
        ValidateEconomy();

        ValidateDoT("OutgoingDoT", OutgoingDoT);
        ValidateDoT("IncomingDoT", IncomingDoT);

        ValidateDeathAttribution();
        ValidateDistributions();
        ValidateStrategyStatistics();
    }

    #region Outcome and Sample Validation

    private void ValidateOutcomes()
    {
        if (Samples < 0 || Victories < 0 || Deaths < 0 ||
            Stalls < 0 || Timeouts < 0 || EarlyDeaths < 0 || DeathsWithHealing < 0)
        {
            throw new InvalidOperationException("Negative encounter outcome counters.");
        }

        if (Samples != (long)Victories + Deaths + Stalls + Timeouts)
            throw new InvalidOperationException("Encounter outcomes do not reconcile.");

        if (EarlyDeaths > Deaths || DeathsWithHealing > Deaths)
            throw new InvalidOperationException("Encounter death observations do not reconcile.");
    }

    private void ValidateSamples()
    {
        if (Measurements.Values.Any(metric => metric.Count != Samples) ||
            Costs.Values.Any(metric => metric.Count != Samples))
        {
            throw new InvalidOperationException("Encounter measurement samples do not reconcile.");
        }

        if (Samples > 0)
        {
            foreach (var name in RequiredMeasurementNames)
            {
                if (!Measurements.TryGetValue(name, out var metric))
                    throw new InvalidOperationException($"Missing encounter measurement: {name}.");

                if (!SignedMeasurements.Contains(name) && metric.Minimum < 0M)
                    throw new InvalidOperationException($"Negative encounter measurement: {name}.");
            }

            foreach (var name in RequiredCosts)
            {
                if (!Costs.ContainsKey(name))
                    throw new InvalidOperationException($"Missing encounter cost: {name}.");
            }

            if (Costs.Values.Any(metric => metric.Minimum < 0M))
                throw new InvalidOperationException("Negative encounter economic observations.");
        }

        ValidateHistogram(RoundHistogram, "Rounds", rounds => rounds >= 0, rounds => rounds);

        ValidateHistogram(HealthLossHistogram, "HealthLost", loss => loss >= 0, loss => loss);
    }

    private void ValidateHistogram<TKey>(SortedDictionary<TKey, int> histogram, string measurement,
        Func<TKey, bool> isValid, Func<TKey, decimal> selector) where TKey : notnull
    {
        if (histogram.Values.Sum(count => (long)count) != Samples)
            throw new InvalidOperationException($"{measurement} histogram samples do not reconcile.");

        if (histogram.Any(x => !isValid(x.Key) || x.Value <= 0))
            throw new InvalidOperationException($"Invalid {measurement} histogram observations.");

        if (histogram.Sum(x => selector(x.Key) * x.Value) != Total(measurement))
            throw new InvalidOperationException($"{measurement} histogram totals do not reconcile.");

        if (Samples > 0)
        {
            var metric = Measurements[measurement];

            if (metric.Minimum != selector(histogram.First().Key) ||
                metric.Maximum != selector(histogram.Last().Key))
            {
                throw new InvalidOperationException($"{measurement} histogram extrema do not reconcile.");
            }
        }
    }

    #endregion

    #region Population and Health Validation

    private void ValidatePopulation()
    {
        if (Total("Enemies") < Samples)
            throw new InvalidOperationException("Encounter enemy population is below sample count.");

        if (Total("Defeated") > Total("Enemies"))
            throw new InvalidOperationException("Encounter defeats exceed encountered enemies.");

        if (Total("DiagnosticMonstersKilled") > Total("Defeated"))
            throw new InvalidOperationException("Diagnostic monster kills exceed defeated monsters.");

        if (OpeningBehaviors.Values.Sum(count => (long)count) != Total("Enemies") ||
            OpeningBehaviorThreats.Values.Sum(count => (long)count) != Total("Enemies"))
        {
            throw new InvalidOperationException("Opening enemy behavior distributions do not reconcile.");
        }
    }

    private void ValidateHealth()
    {
        if (Total("OpeningHP") > Total("MaxHP") ||
            Total("EndingHP") > Total("MaxHP"))
        {
            throw new InvalidOperationException("Encounter player health exceeds maximum health.");
        }

        if (Total("MinObservedHP") > Total("OpeningHP") ||
            Total("MinObservedHP") > Total("EndingHP"))
        {
            throw new InvalidOperationException("Encounter minimum observed health does not reconcile.");
        }

        if (Samples > 0 && Measurements["EndingHP%"].Maximum > 100M)
            throw new InvalidOperationException("Encounter ending health percentage exceeds 100%.");

        ValidateEqual(
            Total("OpeningHP") + TotalCombatHealing - Total("HealthLost"),
            Total("EndingHP"),
            "Encounter player health conservation failed.");
    }

    #endregion

    #region Initiative Validation

    private void ValidateInitiative()
    {
        var rounds = Total("InitiativeRounds");
        var encounters = Total("ObservedCombatEncounters");

        if (Total("PlayerFirstRounds") > rounds ||
            rounds > Total("Rounds"))
        {
            throw new InvalidOperationException("Encounter initiative round observations do not reconcile.");
        }

        if (Total("PlayerFirstEncounters") > encounters || encounters > Samples)
            throw new InvalidOperationException("Encounter initiative observations do not reconcile.");

        if (Total("PlayerEffectiveSpeedSamples") != rounds)
            throw new InvalidOperationException("Encounter player effective speed samples do not reconcile.");

        if (Total("MonsterEffectiveSpeedSamples") < rounds)
            throw new InvalidOperationException("Encounter monster effective speed samples are incomplete.");

        if (Total("InitiativeTies") > Total("MonsterEffectiveSpeedSamples"))
            throw new InvalidOperationException("Encounter initiative ties exceed monster speed observations.");

        if ((Total("PlayerEffectiveSpeedSamples") == 0M && Total("PlayerEffectiveSpeedTotal") != 0M) ||
            (Total("MonsterEffectiveSpeedSamples") == 0M && Total("MonsterEffectiveSpeedTotal") != 0M))
        {
            throw new InvalidOperationException("Encounter effective speed totals recorded without samples.");
        }

        if (Total("EnemyTurnsPreventedByDefeat") !=
            Total("ScheduledEnemyTurnsSkipped") + Total("EnemyActionsPreventedByDefeat"))
        {
            throw new InvalidOperationException("Encounter prevented enemy turns do not reconcile.");
        }

        if (Samples > 0)
        {
            string[] percentages =
            [
                "PlayerFirstRoundPercent",
                "PlayerFirstEncounterPercent",
                "OneHitKillPercent",
                "OneRoundVictoryPercent",
                "DamageFreeVictoryPercent"
            ];

            if (percentages.Any(name => Measurements[name].Maximum > 100M))
                throw new InvalidOperationException("Encounter combat percentage exceeds 100%.");
        }
    }

    #endregion

    #region Combat Effectiveness Validation

    private void ValidateCombatEffectiveness()
    {
        if (Total("EnemyAttackAttempts") != Total("EnemyAttacksNotDodged") + Total("DodgedEnemyAttacks"))
            throw new InvalidOperationException("Encounter enemy attack results do not reconcile.");

        if (Total("Ultimates") > Total("Skills"))
            throw new InvalidOperationException("Encounter ultimate activations exceed skill activations.");

        if (Total("OneRoundVictories") > Victories ||
            Total("DamageFreeVictories") > Victories)
        {
            throw new InvalidOperationException("Encounter victory classifications exceed victories.");
        }

        if (Total("OneHitKills") > Total("DirectHitKills"))
            throw new InvalidOperationException("Encounter one-hit kills exceed direct-hit kills.");

        var kills = Total("DiagnosticMonstersKilled");

        if (Total("DirectHitKills") + Total("DotKills") > kills ||
            Total("MonstersDefeatedBeforeFirstAction") > kills)
        {
            throw new InvalidOperationException("Encounter monster kill observations do not reconcile.");
        }

        if (Total("BasicAttackResolvedDamage") > TotalDirectDamage)
            throw new InvalidOperationException("Encounter basic attack damage exceeds total direct damage.");
    }

    #endregion

    #region Enemy Action Validation

    private void ValidateEnemyActions()
    {
        var actions = Total("EnemyActions");

        if (EnemyActions.Values.Sum(count => (long)count) != actions ||
            EnemyBehaviors.Values.Sum(count => (long)count) != actions ||
            EnemyBehaviorThreats.Values.Sum(count => (long)count) != actions)
        {
            throw new InvalidOperationException("Enemy attack distributions do not reconcile.");
        }

        if (EnemySkills.Values.Sum(count => (long)count) != actions - EnemyActions.GetValueOrDefault("Basic"))
            throw new InvalidOperationException("Enemy attack skill observations do not reconcile.");

        if (Total("EnemyDodgedActions") > actions)
            throw new InvalidOperationException("Enemy dodge observations do not reconcile.");
    }

    #endregion

    #region Enemy Damage Validation

    private void ValidateEnemyDamage()
    {
        ValidateEqual(
            Total("EnemyResolvedDamage"),
            Total("EnemyActionHPLoss") + Total("EnemyOverkill"),
            "Enemy direct damage conservation failed.");

        if (Total("EnemyActions") != Total("EnemyAttackAttempts") ||
            Total("EnemyDodgedActions") != Total("DodgedEnemyAttacks"))
        {
            throw new InvalidOperationException("Enemy attack observations do not reconcile.");
        }

        ValidateEqual(
            Total("ActualPlayerHPDamage"),
            Total("EnemyActionHPLoss") + IncomingDoT.ActualHealthRemoved,
            "Actual player HP damage does not reconcile.");

        if (Samples > 0 &&
            Measurements["MaxActionHPLoss"].Maximum > Measurements["EnemyActionHPLoss"].Maximum)
        {
            throw new InvalidOperationException("Maximum action HP loss exceeds encounter direct HP damage.");
        }
    }

    #endregion

    #region Enemy Support Validation

    private void ValidateEnemySupport()
    {
        var supportActions = Total("EnemySupportActions");

        if (supportActions != Total("EnemyHealingActions") + Total("EnemyBuffActions") + Total("EnemyDebuffActions"))
            throw new InvalidOperationException("Enemy support action categories do not reconcile.");

        if (EnemySupportSkills.Values.Sum(count => (long)count) != supportActions ||
            EnemySupportBehaviors.Values.Sum(count => (long)count) != supportActions ||
            EnemySupportTypes.Values.Sum(count => (long)count) != supportActions)
        {
            throw new InvalidOperationException("Enemy support distributions do not reconcile.");
        }

        if (Total("EnemySupportTargets") !=
            Total("EnemyHealingTargets") + Total("EnemyBuffTargets") + Total("EnemyDebuffTargets"))
        {
            throw new InvalidOperationException("Enemy support targets do not reconcile.");
        }

        if (Total("EnemyHealingTargets") < Total("EnemyHealingActions") ||
            Total("EnemyBuffTargets") < Total("EnemyBuffActions") ||
            Total("EnemyDebuffTargets") < Total("EnemyDebuffActions"))
        {
            throw new InvalidOperationException("Enemy support targets are below activation counts.");
        }

        if (EnemyBuffTargetsByStat.Values.Sum(count => (long)count) != Total("EnemyBuffTargets") ||
            EnemyDebuffTargetsByStat.Values.Sum(count => (long)count) != Total("EnemyDebuffTargets"))
        {
            throw new InvalidOperationException("Enemy modifier target distributions do not reconcile.");
        }

        ValidateEqual(
            Total("EnemyHealing"),
            Total("EnemySelfHealing") + Total("EnemyAllyHealing"),
            "Enemy healing target observations do not reconcile.");

        ValidateHealingConservation(
            Total("EnemyHealingRequested"),
            Total("EnemyHealingPrevented"),
            Total("EnemyOverhealing"),
            Total("EnemyHealingRoundingAdjustment"),
            Total("EnemyHealing"),
            "Enemy");

        if (Total("EnemyHealingTargets") == 0M &&
            (Total("EnemyHealingRequested") != 0M ||
             Total("EnemyHealing") != 0M ||
             EnemyHealingWaste != 0M ||
             Total("EnemyHealingRoundingAdjustment") != 0M))
        {
            throw new InvalidOperationException("Enemy healing recorded without healing targets.");
        }

        ValidateModifierPower("EnemyBuffPower");
        ValidateModifierPower("EnemyDebuffPower");

        var modifierTargets = Total("EnemyBuffTargets") + Total("EnemyDebuffTargets");

        var modifierDuration = Total("EnemySupportModifierDuration");

        if (modifierDuration < modifierTargets ||
            (modifierTargets == 0M && modifierDuration != 0M))
        {
            throw new InvalidOperationException("Enemy modifier durations do not reconcile.");
        }
    }

    private void ValidateModifierPower(string prefix)
    {
        var requested = Total($"{prefix}Requested");
        var applicable = Total($"{prefix}Applicable");
        var applied = Total($"{prefix}Applied");

        if (requested < 0M || applicable < 0M || applied < 0M ||
            applicable > requested + ValidationTolerance ||
            applied > applicable + ValidationTolerance)
        {
            throw new InvalidOperationException($"{prefix} conservation failed.");
        }
    }

    #endregion

    #region Player Healing Validation

    private void ValidatePlayerHealing()
    {
        var requested = Total("HealingRequested");
        var prevented = Total("HealingEffectLoss");
        var overhealing = Total("Overhealing");
        var rounding = Total("HealingRoundingAdjustment");
        var restored = Total("ConsumableHealing");

        ValidateHealingConservation(requested, prevented, overhealing, rounding, restored, "Consumable");

        ValidateEqual(
            Total("HealthWaste"),
            prevented + overhealing,
            "Encounter consumable healing waste does not reconcile.");

        var skillRequested = Total("SkillHealingRequested");
        var skillPrevented = Total("SkillHealingEffectLoss");
        var skillOverhealing = Total("SkillOverhealing");
        var skillRounding = Total("SkillHealingRoundingAdjustment");
        var skillRestored = Total("SkillHealing");

        ValidateHealingConservation(skillRequested, skillPrevented, skillOverhealing, skillRounding, skillRestored, "Skill");

        ValidateEqual(
            Total("SkillHealingWaste"),
            skillPrevented + skillOverhealing,
            "Encounter skill healing waste does not reconcile.");

        ValidateHealingConservation(
            TotalCombatHealingRequested,
            TotalCombatHealingPrevented,
            TotalCombatOverhealing,
            TotalCombatHealingRoundingAdjustment,
            TotalCombatHealing,
            "Combined player");

        ValidateEqual(
            Total("TotalCombatHealing"),
            TotalCombatHealing,
            "Encounter combat healing sources do not reconcile.");

        ValidateEqual(
            Total("TotalCombatHealingRequested"),
            TotalCombatHealingRequested,
            "Encounter requested combat healing does not reconcile.");

        ValidateEqual(
            Total("TotalCombatHealingPrevented"),
            TotalCombatHealingPrevented,
            "Encounter prevented combat healing does not reconcile.");

        ValidateEqual(
            Total("TotalCombatOverhealing"),
            TotalCombatOverhealing,
            "Encounter combat overhealing does not reconcile.");

        ValidateEqual(
            Total("TotalCombatHealingWaste"),
            TotalCombatHealingWaste,
            "Encounter combat healing waste does not reconcile.");

        ValidateEqual(
            Total("TotalCombatHealingRoundingAdjustment"),
            TotalCombatHealingRoundingAdjustment,
            "Encounter combat healing rounding does not reconcile.");

        if (Total("HealthUses") == 0M &&
            (requested != 0M || restored != 0M ||
             prevented != 0M || overhealing != 0M || rounding != 0M))
        {
            throw new InvalidOperationException("Encounter consumable healing recorded without consumed charges.");
        }

        if (Total("Skills") == 0M &&
            (skillRequested != 0M || skillRestored != 0M ||
             skillPrevented != 0M || skillOverhealing != 0M || skillRounding != 0M))
        {
            throw new InvalidOperationException("Encounter skill healing recorded without skill activations.");
        }
    }

    private static void ValidateHealingConservation(decimal requested, decimal prevented,
        decimal overhealing, decimal rounding, decimal restored, string source)
    {
        if (requested < 0M || prevented < 0M || overhealing < 0M || restored < 0M)
            throw new InvalidOperationException($"{source} healing contains negative measurements.");

        if (prevented + overhealing > requested + ValidationTolerance)
            throw new InvalidOperationException($"{source} wasted healing exceeds requested healing.");

        ValidateEqual(
            requested - prevented - overhealing + rounding,
            restored,
            $"{source} healing conservation failed.");
    }

    #endregion

    #region Consumable and Equipment Validation

    private void ValidateConsumables()
    {
        ValidateChargeAccounting("Health");
        ValidateChargeAccounting("Repair");
        ValidateChargeAccounting("Resource");

        if (Total("RepairUses") == 0M &&
            (Total("RepairRestored") != 0M || Total("RepairWaste") != 0M))
        {
            throw new InvalidOperationException("Encounter repairs recorded without consumed charges.");
        }

        if (Total("ResourceUses") == 0M &&
            (Total("ResourceRestored") != 0M || Total("ResourceWaste") != 0M))
        {
            throw new InvalidOperationException("Encounter resource restoration recorded without consumed charges.");
        }
    }

    private void ValidateChargeAccounting(string type)
    {
        var opening = Total($"Opening{type}Charges");
        var ending = Total($"Ending{type}Charges");
        var used = Total($"{type}Uses");

        ValidateEqual(
            opening - ending,
            used,
            $"Encounter {type.ToLowerInvariant()} charges do not reconcile.");
    }

    private void ValidateEquipment()
    {
        var opening = Total("OpeningWeaponDur") + Total("OpeningArmorDur");

        var ending = Total("EndingWeaponDur") + Total("EndingArmorDur");

        ValidateEqual(
            opening + Total("RepairRestored") - ending,
            Total("EquipmentWear"),
            "Encounter equipment durability conservation failed.");
    }

    private void ValidateEconomy()
    {
        if (Samples == 0)
            return;

        if (Costs["ConsumedChargeValue"].Sum > Costs["SupplyRetail"].Sum + ValidationTolerance)
            throw new InvalidOperationException("Consumed encounter supply value exceeds opening retail value.");
    }

    #endregion

    #region Damage Over Time Validation

    private void ValidateDoT(string prefix, DoTCombatStats dot)
    {
        dot.Validate();
        dot.ValidateCompleteHealthAccounting();

        (string Measurement, decimal Expected)[] observations =
        [
            (prefix, dot.FinalDamage),

            ($"{prefix}Ticks", dot.Ticks),
            ($"{prefix}DamagingTicks", dot.DamagingTicks),
            ($"{prefix}ZeroTicks", dot.ZeroDamageTicks),

            ($"{prefix}RawDamage", dot.RawDamage),
            ($"{prefix}MitigatedDamage", dot.MitigatedDamage),

            ($"{prefix}Prevented", dot.DamagePrevented),
            ($"{prefix}Amplified", dot.DamageAmplified),

            ($"{prefix}RoundingAdjustment", dot.RoundingAdjustment),

            ($"{prefix}HealthAccountedTicks", dot.HealthAccountedTicks),
            ($"{prefix}HealthAccountedDamage", dot.HealthAccountedDamage),

            ($"{prefix}HPRemoved", dot.ActualHealthRemoved),
            ($"{prefix}Overkill", dot.Overkill),

            ($"{prefix}LethalTicks", dot.LethalTicks),
            ($"{prefix}BossPhaseTransitions", dot.BossPhaseTransitions)
        ];

        foreach (var (measurement, expected) in observations)
        {
            ValidateEqual(
                expected,
                Total(measurement),
                $"{measurement} does not reconcile with detailed DoT statistics.");
        }

        // Boss encounters are excluded from this diagnostic.
        if (dot.BossPhaseTransitions != 0)
            throw new InvalidOperationException($"{prefix} contains unexpected boss phase transitions.");
    }

    #endregion

    #region Death Attribution Validation

    private void ValidateDeathAttribution()
    {
        var attributed = Total("AttributedPlayerDeaths");
        var unattributed = Total("UnattributedPlayerDeaths");

        var directDeaths = Total("DirectPlayerDeaths");
        var dotDeaths = Total("DoTPlayerDeaths");
        var posthumousDeaths = Total("PosthumousDoTPlayerDeaths");

        if (attributed + unattributed != Deaths)
            throw new InvalidOperationException("Encounter death attribution does not reconcile.");

        if (directDeaths + dotDeaths != attributed)
            throw new InvalidOperationException("Encounter attributed death categories do not reconcile.");

        if (posthumousDeaths > dotDeaths)
            throw new InvalidOperationException("Posthumous DoT death attribution does not reconcile.");

        if (dotDeaths > IncomingDoT.LethalTicks ||
            IncomingDoT.LethalTicks > Deaths)
        {
            throw new InvalidOperationException("Lethal incoming DoT observations do not reconcile.");
        }

        if (Total("DotKills") != Total("DoTKills") ||
            Total("DoTKills") != OutgoingDoT.LethalTicks)
        {
            throw new InvalidOperationException("Outgoing DoT kill observations do not reconcile.");
        }

        if (DeathSources.Values.Sum(count => (long)count) != Deaths ||
            DeathCauses.Values.Sum(count => (long)count) != Deaths)
        {
            throw new InvalidOperationException("Encounter death source distributions do not reconcile.");
        }

        if (DeathsByBehavior.Values.Sum(count => (long)count) != attributed)
            throw new InvalidOperationException("Encounter lethal behavior distribution does not reconcile.");

        if (DoTDeathsByElement.Values.Sum(count => (long)count) >
            DeathCauses.GetValueOrDefault(PlayerDeathCause.ElementalDoT))
        {
            throw new InvalidOperationException("Encounter lethal element distribution does not reconcile.");
        }

        if (Total("UnattributedDoTTicks") > IncomingDoT.Ticks ||
            Total("UnattributedDoTDamage") > IncomingDoT.FinalDamage ||
            Total("UnattributedDoTHPDamage") > IncomingDoT.ActualHealthRemoved ||
            Total("UnattributedDoTHPDamage") > Total("UnattributedDoTDamage"))
        {
            throw new InvalidOperationException("Encounter unattributed DoT observations do not reconcile.");
        }
    }

    #endregion

    #region Distribution Validation

    private void ValidateDistributions()
    {
        Dictionary<string, int>[] distributions =
        [
            OpeningBehaviors,
            OpeningBehaviorThreats,

            EnemyActions,
            EnemySkills,
            EnemyBehaviors,
            EnemyBehaviorThreats,

            EnemySupportTypes,
            EnemySupportSkills,
            EnemySupportBehaviors,

            EnemyBuffTargetsByStat,
            EnemyDebuffTargetsByStat,

            DeathSources
        ];

        if (distributions.Any(d => d.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Value <= 0)))
            throw new InvalidOperationException("Invalid encounter distribution observations.");

        if (DeathCauses.Any(x => !Enum.IsDefined(x.Key) || x.Value <= 0) ||
            DeathsByBehavior.Any(x => !Enum.IsDefined(x.Key) || x.Value <= 0) ||
            DoTDeathsByElement.Any(x => !Enum.IsDefined(x.Key) || x.Value <= 0))
        {
            throw new InvalidOperationException("Invalid encounter death attribution distributions.");
        }
    }

    #endregion

    #region Monster Strategy Validation

    private void ValidateStrategyStatistics()
    {
        foreach (var (key, stats) in StrategyStats)
        {
            if (!Enum.IsDefined(key.Behavior) || !Enum.IsDefined(key.Threat))
                throw new InvalidOperationException("Invalid encounter monster strategy classification.");

            stats.Validate();
        }

        ValidateStrategyExposure();
        ValidateStrategyCombat();
        ValidateStrategyDamage();
        ValidateStrategySupport();
        ValidateStrategyDeaths();
    }

    private void ValidateStrategyExposure()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.MonstersEncountered) != Total("Enemies"))
            throw new InvalidOperationException("Encounter strategy monster exposure does not reconcile.");

        if (strategies.Sum(s => s.MonstersDefeated) != Total("Defeated"))
            throw new InvalidOperationException("Encounter strategy monster defeats do not reconcile.");

        if (strategies.Sum(s => s.MonstersSurvived) != Total("Enemies") - Total("Defeated"))
            throw new InvalidOperationException("Encounter strategy monster survival does not reconcile.");

        if (strategies.Sum(s => s.EncountersPresent) < Samples)
            throw new InvalidOperationException("Encounter strategy presence observations are incomplete.");

        if (strategies.Sum(s => s.FatalEncountersPresent) < Deaths)
            throw new InvalidOperationException("Encounter strategy fatal encounter observations are incomplete.");

        foreach (var stats in strategies)
        {
            if (stats.EncountersPresent > Samples || stats.FatalEncountersPresent > Deaths)
                throw new InvalidOperationException("Encounter strategy presence exceeds encounter population.");
        }
    }

    private void ValidateStrategyCombat()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.AttackAttempts) != Total("EnemyAttackAttempts") ||
            strategies.Sum(s => s.AttacksLanded) != Total("EnemyAttacksNotDodged") ||
            strategies.Sum(s => s.AttacksDodged) != Total("DodgedEnemyAttacks"))
        {
            throw new InvalidOperationException("Encounter strategy attack observations do not reconcile.");
        }

        if (strategies.Sum(s => s.TurnsStarted) != Total("ExecutedEnemyTurns"))
            throw new InvalidOperationException("Encounter strategy turn observations do not reconcile.");

        if (strategies.Sum(s => s.MonstersDefeatedBeforeFirstAction) != Total("MonstersDefeatedBeforeFirstAction"))
            throw new InvalidOperationException("Encounter strategy early defeats do not reconcile.");
    }

    private void ValidateStrategyDamage()
    {
        var strategies = StrategyStats.Values;

        ValidateEqual(
            strategies.Sum(s => (decimal)s.StandardDamageDealt + s.ElementalDamageDealt),
            Total("EnemyResolvedDamage"),
            "Encounter strategy direct resolved damage does not reconcile.");

        ValidateEqual(
            strategies.Sum(s => (decimal)s.ActualPlayerHPDamage - s.ActualDoTHPDamage),
            Total("EnemyActionHPLoss"),
            "Encounter strategy direct HP damage does not reconcile.");

        ValidateEqual(
            strategies.Sum(s => s.ActualPlayerHPDamage) + Total("UnattributedDoTHPDamage"),
            Total("ActualPlayerHPDamage"),
            "Encounter strategy actual HP damage does not reconcile.");

        ValidateEqual(
            strategies.Sum(s => s.DoTTicks) + Total("UnattributedDoTTicks"),
            IncomingDoT.Ticks,
            "Encounter strategy DoT ticks do not reconcile.");

        ValidateEqual(
            strategies.Sum(s => s.DoTDamageDealt) + Total("UnattributedDoTDamage"),
            IncomingDoT.FinalDamage,
            "Encounter strategy DoT damage does not reconcile.");

        ValidateEqual(
            strategies.Sum(s => s.ActualDoTHPDamage) + Total("UnattributedDoTHPDamage"),
            IncomingDoT.ActualHealthRemoved,
            "Encounter strategy DoT health removal does not reconcile.");
    }

    private void ValidateStrategySupport()
    {
        var strategies = StrategyStats.Values;

        (string Measurement, decimal Observed)[] observations =
        [
            ("EnemySupportActions", strategies.Sum(s => s.SupportSkillsUsed)),

            ("EnemyHealingActions", strategies.Sum(s => s.HealingSkillsUsed)),
            ("EnemyBuffActions", strategies.Sum(s => s.BuffSkillsUsed)),
            ("EnemyDebuffActions", strategies.Sum(s => s.DebuffSkillsUsed)),

            ("EnemyHealingTargets", strategies.Sum(s => s.HealingTargets)),
            ("EnemyBuffTargets", strategies.Sum(s => s.BuffTargets)),
            ("EnemyDebuffTargets", strategies.Sum(s => s.DebuffTargets)),

            ("EnemyHealing", strategies.Sum(s => s.HealingRestored)),

            ("EnemySelfHealing", strategies.Sum(s => s.SelfHealingRestored)),
            ("EnemyAllyHealing", strategies.Sum(s => s.AllyHealingRestored)),

            ("EnemyHealingRequested", strategies.Sum(s => s.HealingRequested)),
            ("EnemyHealingPrevented", strategies.Sum(s => s.HealingPrevented)),

            ("EnemyOverhealing", strategies.Sum(s => s.HealingOverhealing)),
            ("EnemyHealingRoundingAdjustment", strategies.Sum(s => s.HealingRoundingAdjustment)),

            ("EnemyBuffPowerRequested", strategies.Sum(s => s.BuffPowerRequested)),
            ("EnemyBuffPowerApplicable", strategies.Sum(s => s.BuffPowerApplicable)),
            ("EnemyBuffPowerApplied", strategies.Sum(s => s.BuffPowerApplied)),

            ("EnemyDebuffPowerRequested", strategies.Sum(s => s.DebuffPowerRequested)),
            ("EnemyDebuffPowerApplicable", strategies.Sum(s => s.DebuffPowerApplicable)),
            ("EnemyDebuffPowerApplied", strategies.Sum(s => s.DebuffPowerApplied)),

            ("EnemySupportModifierDuration", strategies.Sum(s => s.SupportModifierDurationTotal))
        ];

        foreach (var (measurement, observed) in observations)
        {
            ValidateEqual(
                Total(measurement),
                observed,
                $"Encounter strategy {measurement} does not reconcile.");
        }

        ValidateStrategyModifierDistributions();
    }

    private void ValidateStrategyModifierDistributions()
    {
        var buffs = new Dictionary<string, long>();
        var debuffs = new Dictionary<string, long>();

        foreach (var stats in StrategyStats.Values)
        {
            foreach (var (stat, count) in stats.BuffTargetsByStat)
                Increment(buffs, stat.ToString(), count);

            foreach (var (stat, count) in stats.DebuffTargetsByStat)
                Increment(debuffs, stat.ToString(), count);
        }

        ValidateTargetDistribution(EnemyBuffTargetsByStat, buffs, "buff");
        ValidateTargetDistribution(EnemyDebuffTargetsByStat, debuffs, "debuff");
    }

    private static void ValidateTargetDistribution(Dictionary<string, int> expected,
        Dictionary<string, long> observed, string category)
    {
        var keys = expected.Keys.Concat(observed.Keys).Distinct(StringComparer.Ordinal);

        foreach (var key in keys)
        {
            if (expected.GetValueOrDefault(key) != observed.GetValueOrDefault(key))
            {
                throw new InvalidOperationException(
                    $"Encounter strategy {category} targets do not reconcile for {key}.");
            }
        }
    }

    private void ValidateStrategyDeaths()
    {
        var strategies = StrategyStats.Values;

        if (strategies.Sum(s => s.PlayerDeathsCaused) != Total("AttributedPlayerDeaths") ||
            strategies.Sum(s => s.DirectPlayerKills) != Total("DirectPlayerDeaths") ||
            strategies.Sum(s => s.DoTPlayerKills) != Total("DoTPlayerDeaths") ||
            strategies.Sum(s => s.PosthumousDoTPlayerKills) != Total("PosthumousDoTPlayerDeaths"))
        {
            throw new InvalidOperationException("Encounter strategy death attribution does not reconcile.");
        }

        foreach (var behavior in Enum.GetValues<MonsterBehaviorType>())
        {
            var deaths = StrategyStats.Where(x => x.Key.Behavior == behavior).Sum(x => x.Value.PlayerDeathsCaused);

            if (deaths != DeathsByBehavior.GetValueOrDefault(behavior))
                throw new InvalidOperationException($"Encounter lethal attribution does not reconcile for {behavior}.");
        }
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