using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class CombatEnduranceStats
{
    private const decimal ValidationTolerance = 0.000001M;

    // Campaign progression
    public int Reached, Cleared, Deaths, Timeouts, Stalls;

    // Combat progression
    public int Rounds, Attacks, Skills, Ultimates;
    public int MonstersGenerated, MonstersDefeated;
    public int Encounters, WonEncounters;
    public int InitiativeRounds, PlayerFirstRounds, InitiativeTies;
    public int ObservedCombatEncounters, PlayerFirstEncounters;
    public int PlayerEffectiveSpeedSamples, MonsterEffectiveSpeedSamples;
    public int ExecutedEnemyTurns, ScheduledEnemyTurnsSkipped, EnemyActionsPreventedByDefeat;
    public int EnemyTurnsPreventedByDefeat, MonstersDefeatedBeforeFirstAction;
    public int EnemyAttackAttempts, EnemyAttacksLanded, DodgedEnemyAttacks;
    public long DodgedPlayerAttacks;
    public int OneHitKills, OneRoundVictories, DamageFreeVictories;
    public int DiagnosticMonstersKilled, DirectHitKills;
    public int DotKills;
    public int BossAttempts, BossWins;
    public readonly List<BossPreparationResult> BossPreparationResults = new();
    public readonly List<EncounterFailureSnapshot> EncounterFailures = new();
    // Historical counter: unarmed basic attack attempts, not all weaponless turns.
    public int NoWeaponTurns, UnaffordableSkills, InferiorSkillsSkipped;
    public int NoWeaponBasicAttempts => NoWeaponTurns;
    public decimal PlayerEffectiveSpeedTotal { get; set; }
    public decimal MonsterEffectiveSpeedTotal { get; set; }
    public long AttributedPlayerDeaths;
    public long UnattributedPlayerDeaths;

    public long UnattributedDoTTicks;
    public long UnattributedDoTDamage;
    public long UnattributedDoTHPDamage;

    // Encounter threats
    public readonly Dictionary<ThreatLevel, int> EncounterAttempts = new();
    public readonly Dictionary<ThreatLevel, int> EncounterVictories = new();
    public readonly Dictionary<ThreatLevel, int> EncounterDeaths = new();

    // Death classifications
    public int DeathBeforeFirstAction, DeathWithoutHealing;
    public int CurseDeaths, OutOfCombatDeaths;

    public Dictionary<MonsterStrategyKey, MonsterStrategyStats> StrategyStats { get; } = new();

    public MonsterStrategyStats GetStrategyStats(MonsterStrategyKey key)
    {
        if (!StrategyStats.TryGetValue(key, out var stats))
        {
            stats = new MonsterStrategyStats();
            StrategyStats.Add(key, stats);
        }

        return stats;
    }

    // Recovery and consumables
    public int HealthUses, RepairUses, ResourceUses, RestCount;
    public int EncountersWithoutHealthSupplies;

    public long HealthRestored, DurabilityRestored, HealthLost;
    public long DamageDealt, HealthRestoredByResting;
    public long BasicAttackResolvedDamage, ActualPlayerHPDamage;

    public long HealthRestoredByConsumables;
    public long HealthRestoredBySkills;

// Consumable healing accounting
    public decimal HealthPowerRequested;
    public decimal HealthPowerPreventedByEffects;
    public decimal HealthPowerLostToOverhealing;
    public decimal HealthRoundingAdjustment;

// Skill healing accounting
    public decimal SkillHealingRequested;
    public decimal SkillHealingPreventedByEffects;
    public decimal SkillHealingLostToOverhealing;
    public decimal SkillHealingRoundingAdjustment;

    // Equipment progression
    public int WeaponBreaks, ArmorBreaks;
    public int WeaponUpgrades, ArmorUpgrades;
    public int WeaponObservations, EnchantedWeaponObservations;
    public long EquippedWeaponLevel, EquippedWeaponAttack;
    public long EquippedWeaponDurability, WeaponLevelDeficit;

    // Merchant activity
    public int MerchantVisits, RejectedLoot;
    public int WeaponPurchases, ArmorPurchases;
    public int HealthPurchases, RepairPurchases, ResourcePurchases;
    public int HealthSupplyUpgrades, HealthConsumablesSold, HealthReplacementFailures;
    public long HealthChargesSold, HealthPotentialPowerSold;
    public decimal HealthConsumableSaleRevenue;
    public int UnaffordablePurchases, RejectedPurchases;
    public decimal Income, Supplies, Equipment, EndGold;

    // Repair supply purchasing and replacement
    public int RepairSupplyUpgrades, RepairConsumablesSold, RepairReplacementFailures;
    public long RepairChargesSold, RepairPotentialPowerSold, RepairUsefulPotentialPowerSold;
    public decimal RepairConsumableSaleRevenue;

    // Repair supply purchase observations
    public int RepairSupplyPurchaseAttempts, RepairSupplyPurchaseFailures;
    public int RepairSupplyUnaffordable, RepairSupplyCapacityRejected;
    public int RepairSupplyNoUsefulOffers, RepairSupplyReserveSatisfied;
    // Offer evaluations can repeat across purchasing phases; reason counts can overlap.
    public long RepairPolicyBlockedOffers, RepairChargeCapBlockedOffers, RepairEmergencyHealthBlockedOffers;
    public long RepairPaidReplacementBlockedOffers, RepairQualityOffersDeferred, HealthQualityOffersDeferred;
    public long RepairPolicyBlockedExitVisits;

    // Consumable replacement economy
    public int HealthSupplyReplacements, RepairSupplyReplacements;
    public decimal HealthSupplyReplacementNetCost, RepairSupplyReplacementNetCost;
    public long HealthSupplyReplacementPowerGained, RepairSupplyReplacementPowerGained;

// Health supply adequacy at merchant exit
    public int HealthSupplyMerchantObservations;
    public int HealthSupplyReserveSatisfied, HealthSupplyEmergencyShortages;

    public long MerchantObservedHealthCharges, MerchantObservedHealthTargetCharges;
    public long MerchantObservedHealthChargeShortfall;

    public long MerchantObservedHealthPeakPower, MerchantObservedHealthTargetPeakPower;
    public long MerchantObservedHealthPeakShortfall;

    public long MerchantObservedHealthUsefulPotentialPower, MerchantObservedHealthTargetReservePower;
    public long MerchantObservedHealthReserveShortfall;

    // Repair supply adequacy
    public int RepairSupplyObservations, AdequateRepairReserveObservations;
    public int EncountersWithoutRepairSupplies, EncountersWithInsufficientRepairReserve;
    public int EncountersWithCriticalEquipment, EncountersWithBrokenEquipment;

    public long ObservedRepairCharges, ObservedRepairPotentialPower;
    public long ObservedRepairUsefulPotentialPower, ObservedRepairTargetReservePower;
    public long ObservedRepairTargetCharges, ObservedRepairReserveShortfall;
    public long ObservedRepairChargeShortfall;

    // Encounter-entry readiness; counts are observations, not unique campaigns.
    public int EncountersWithoutUsableWeapon, EncountersWithCompatibleBackup;
    public int EncountersWithoutWeaponOrBackup, EncountersWithAdequateRepairButNoWeapon;
    public int EncountersWithEmergencyRepairShortage, EncountersWithBrokenEquippedEquipment;
    public long ObservedEmergencyRepairShortfall, ObservedCompatibleBackupCount;
    public long ObservedBrokenInventoryEquipmentCount, ObservedBrokenEquippedEquipmentCount;

    // Merchant readiness hooks: call once at entry and once at exit of each Adaptive visit.
    // Kept separate from encounter observations and from current critical repair deficits.
    public EquipmentReadinessObservations MerchantEntryReadiness { get; } = new();
    public EquipmentReadinessObservations MerchantExitReadiness { get; } = new();

    public void RecordMerchantEntryReadiness(EquipmentReadinessSnapshot snapshot) => MerchantEntryReadiness.Record(snapshot);
    public void RecordMerchantExitReadiness(EquipmentReadinessSnapshot snapshot) => MerchantExitReadiness.Record(snapshot);

    // Emergency repair purchasing
    public int EmergencyRepairShortageVisits;
    public int EmergencyRepairPurchases, EmergencyRepairReplacements;
    public int UnresolvedEmergencyRepairVisits;
    public decimal EmergencyRepairNetSpend;

    public long EmergencyRepairShortfallAtEntry;
    public long EmergencyRepairShortfallAtExit;

    // State at death
    public decimal GoldAtDeath;
    public long HealthChargesAtDeath, RepairChargesAtDeath, ResourceChargesAtDeath;

    // Enchanting
    public int EnchantmentAttempts, EnchantmentSuccesses, EnchantmentFailures;
    public int EnchantmentUnaffordable, EnchantmentLowDurability;
    public long EnchantmentAttackGained, EnchantmentLevelsGained;
    public decimal EnchantmentCost, FailedEnchantmentCost;

    // Forecasts are recorded once per actually executed paid attempt, including paid failures.
    // Realized gains use production results, never the modeled projection outcomes.
    public long WeaponEnchantmentForecastSamples, ArmorEnchantmentForecastSamples;
    public decimal ExpectedWeaponEnchantmentAttackGain, ExpectedArmorEnchantmentDefenseGain, ExpectedArmorEnchantmentResistanceGain;
    public decimal ExpectedWeaponEnchantmentFailures, ExpectedArmorEnchantmentFailures;
    public long ForecastRealizedWeaponAttackGain, ForecastRealizedArmorDefenseGain, ForecastRealizedArmorResistanceGain;
    public long WeaponEnchantmentsBelowSuccessfulQuartile, ArmorEnchantmentsBelowSuccessfulQuartile;
    public long WeaponEnchantmentForecastFailures, ArmorEnchantmentForecastFailures;

    public void RecordEnchantmentForecast(EnchantmentForecast forecast, bool succeeded, int attackGain, int defenseGain, int resistanceGain)
    {
        ArgumentNullException.ThrowIfNull(forecast);
        var total = checked(attackGain + defenseGain + resistanceGain);
        if (attackGain < 0 || defenseGain < 0 || resistanceGain < 0 || (!succeeded && total != 0) ||
            (succeeded && !forecast.SuccessfulOutcomes.Any(x => x.AttackGain == attackGain && x.DefenseGain == defenseGain && x.ResistanceGain == resistanceGain)))
            throw new InvalidOperationException("Actual enchantment gain is outside the production forecast distribution.");
        if (forecast.IsWeapon)
        {
            WeaponEnchantmentForecastSamples++;
            ExpectedWeaponEnchantmentAttackGain += forecast.ExpectedAttackGain;
            ExpectedWeaponEnchantmentFailures += forecast.FailureProbability;
            ForecastRealizedWeaponAttackGain += attackGain;
            if (!succeeded) WeaponEnchantmentForecastFailures++;
            else if (total < forecast.SuccessfulLowerQuartile) WeaponEnchantmentsBelowSuccessfulQuartile++;
        }
        else
        {
            ArmorEnchantmentForecastSamples++;
            ExpectedArmorEnchantmentDefenseGain += forecast.ExpectedDefenseGain;
            ExpectedArmorEnchantmentResistanceGain += forecast.ExpectedResistanceGain;
            ExpectedArmorEnchantmentFailures += forecast.FailureProbability;
            ForecastRealizedArmorDefenseGain += defenseGain;
            ForecastRealizedArmorResistanceGain += resistanceGain;
            if (!succeeded) ArmorEnchantmentForecastFailures++;
            else if (total < forecast.SuccessfulLowerQuartile) ArmorEnchantmentsBelowSuccessfulQuartile++;
        }
    }

    // Experimental EquipmentFocused counters. Gross equipment spend and sale revenue remain
    // in the existing economy accounting; these fields are subsets, not additional charges.
    public long EquipmentFocusedVisits, EquipmentInvestmentPurchases, EquipmentInvestmentEnchantments;
    public long EquipmentInvestmentReplacements, EquipmentInvestmentReplacementSales, EquipmentInvestmentRestockOffers;
    public long EquipmentFocusedSpareWeaponSales, EquipmentInvestmentWearGapsResolved, EquipmentInvestmentLowDurabilityDeferrals;
    public long EquipmentInvestmentInitialRepairPurchases, EquipmentInvestmentEmergencyHealthDeferrals;
    public long EquipmentInvestmentNoAffordableWeaponVisits, EquipmentInvestmentNoCompatibleWeaponVisits;
    public long EquipmentInvestmentNoCurrentLevelWeaponVisits, EquipmentInvestmentNoFittingWeaponVisits;
    public long EquipmentInvestmentNoImprovingWeaponVisits, EquipmentInvestmentNoExecutableImprovingWeaponVisits;
    public decimal EquipmentReplacementGrossSpend, EquipmentReplacementSaleRevenue, EquipmentFocusedSpareWeaponRevenue;
    public decimal EquipmentInvestmentExpectedUtility, EquipmentInvestmentRiskAdjustedUtility, EquipmentInvestmentPreferredSupplyGoldFloor;
    public decimal EquipmentInvestmentExpectedAttackGain, EquipmentInvestmentExpectedDefenseGain, EquipmentInvestmentExpectedResistanceGain;
    public decimal EquipmentInvestmentExpectedEffectiveDefenseGain, EquipmentInvestmentExpectedEffectiveResistanceGain;
    public long EquipmentInvestmentPrimaryDurabilityDelta;

    public decimal WeaponEnchantmentAttackForecastDelta => ForecastRealizedWeaponAttackGain - ExpectedWeaponEnchantmentAttackGain;
    public decimal ArmorEnchantmentDefenseForecastDelta => ForecastRealizedArmorDefenseGain - ExpectedArmorEnchantmentDefenseGain;
    public decimal ArmorEnchantmentResistanceForecastDelta => ForecastRealizedArmorResistanceGain - ExpectedArmorEnchantmentResistanceGain;
    public decimal EquipmentReplacementNetSpend => EquipmentReplacementGrossSpend - EquipmentReplacementSaleRevenue;

    // Called by the endurance validator in the subsequent integration batch.
    public void ValidateEquipmentInvestmentAccounting()
    {
        if (WeaponEnchantmentForecastSamples != EnchantmentAttempts || ArmorEnchantmentForecastSamples != ArmorEnchantAttempts ||
            ForecastRealizedWeaponAttackGain != EnchantmentAttackGained || ForecastRealizedArmorDefenseGain != ArmorDefenseGained ||
            ForecastRealizedArmorResistanceGain != ArmorResistanceGained || WeaponEnchantmentForecastFailures != EnchantmentFailures ||
            ArmorEnchantmentForecastFailures != ArmorEnchantFailures)
            throw new InvalidOperationException("Enchantment forecast observations do not reconcile with paid attempts.");
        if (ExpectedWeaponEnchantmentAttackGain < 0M || ExpectedArmorEnchantmentDefenseGain < 0M || ExpectedArmorEnchantmentResistanceGain < 0M ||
            ExpectedWeaponEnchantmentFailures < 0M || ExpectedWeaponEnchantmentFailures > WeaponEnchantmentForecastSamples ||
            ExpectedArmorEnchantmentFailures < 0M || ExpectedArmorEnchantmentFailures > ArmorEnchantmentForecastSamples ||
            WeaponEnchantmentsBelowSuccessfulQuartile < 0 || WeaponEnchantmentsBelowSuccessfulQuartile > EnchantmentSuccesses ||
            ArmorEnchantmentsBelowSuccessfulQuartile < 0 || ArmorEnchantmentsBelowSuccessfulQuartile > ArmorEnchantSuccesses)
            throw new InvalidOperationException("Invalid enchantment forecast statistics.");
        long[] counts = [EquipmentFocusedVisits, EquipmentInvestmentPurchases, EquipmentInvestmentEnchantments, EquipmentInvestmentReplacements,
            EquipmentInvestmentReplacementSales, EquipmentInvestmentRestockOffers, EquipmentFocusedSpareWeaponSales, EquipmentInvestmentWearGapsResolved,
            EquipmentInvestmentLowDurabilityDeferrals, EquipmentInvestmentInitialRepairPurchases, EquipmentInvestmentEmergencyHealthDeferrals,
            EquipmentInvestmentNoAffordableWeaponVisits, EquipmentInvestmentNoCompatibleWeaponVisits, EquipmentInvestmentNoCurrentLevelWeaponVisits,
            EquipmentInvestmentNoFittingWeaponVisits, EquipmentInvestmentNoImprovingWeaponVisits, EquipmentInvestmentNoExecutableImprovingWeaponVisits];
        if (counts.Any(n => n < 0) || EquipmentFocusedVisits > MerchantVisits ||
            EquipmentInvestmentPurchases > (long)WeaponPurchases + ArmorPurchases || EquipmentInvestmentEnchantments > (long)EnchantmentAttempts + ArmorEnchantAttempts ||
            EquipmentInvestmentReplacements > EquipmentInvestmentPurchases || EquipmentInvestmentReplacementSales > EquipmentInvestmentReplacements ||
            EquipmentReplacementGrossSpend < 0M || EquipmentReplacementGrossSpend > Equipment || EquipmentReplacementSaleRevenue < 0M ||
            EquipmentFocusedSpareWeaponRevenue < 0M || EquipmentReplacementSaleRevenue + EquipmentFocusedSpareWeaponRevenue > SaleRevenue ||
            EquipmentInvestmentInitialRepairPurchases > RepairPurchases || EquipmentInvestmentWearGapsResolved > EquipmentInvestmentPurchases + EquipmentInvestmentEnchantments ||
            EquipmentInvestmentPreferredSupplyGoldFloor < 0M || EquipmentInvestmentExpectedUtility < 0M || EquipmentInvestmentRiskAdjustedUtility < 0M || EquipmentInvestmentRiskAdjustedUtility > EquipmentInvestmentExpectedUtility)
            throw new InvalidOperationException("Invalid equipment investment accounting.");
        if (counts.Skip(1).Any(n => n > 0) && EquipmentFocusedVisits == 0)
            throw new InvalidOperationException("EquipmentFocused statistics recorded outside the experimental strategy.");
    }

    // Adaptive progression (weapon enchantment counters above retain their original meaning).
    public int RepairThreshold = 10;
    public int ArmorEnchantAttempts, ArmorEnchantSuccesses, ArmorEnchantFailures;
    public long ArmorDefenseGained, ArmorResistanceGained;
    public decimal ArmorEnchantCost, ArmorFailedEnchantCost, SaleRevenue, StartingGold, UnspentGoldAtVisitEnd;
    public int NoSuperiorWeaponVisits, PurchasesOverEnchant, EnchantsOverPurchase, RetainedRunedSpareObservations;
    public int NonImprovingWeaponOffers, NonImprovingArmorOffers;
    public long WeaponPurchaseAttackGain, ArmorPurchaseDefenseGain, ArmorPurchaseResistanceGain;
    public readonly Dictionary<ArmorType, int> NoSuperiorArmorVisits = new();
    public readonly Dictionary<string, int> EndEquipmentSnapshots = new();
    public decimal EndCapacity, EndCarryingWeight;
    public int EndRunedSlots, EndEquippedSlots, WeaponRetentionFloorSamples, EquipmentRetentionFloorSamples;
    public long WeaponRetentionFloors, EquipmentRetentionFloors;

    // Adaptive equipment maintenance
    public int CriticalWeaponRepairUses, CriticalArmorRepairUses;
    public int PreventiveWeaponRepairUses, PreventiveArmorRepairUses;
    public int MaintenanceWeaponSwitches, MaintenanceArmorSwitches;
    public int MaintenanceWeaponSlotFills, MaintenanceArmorSlotFills;
    public int BackupWeaponPurchases, BackupWeaponRetentionVisits;
    public decimal BackupWeaponSpend;

    // Ingredient acquisition and progression
    public int IngredientsGifted, IngredientsLooted, IngredientsConsumed;
    public int MonstersLootedForIngredients;
    public int EssenceTransmutations;
    public long StartingIngredientQuantity, EndingIngredientQuantity;

    // Rune acquisition and progression
    public int StarterRunesGifted;
    public int StarterWeaponRunes, StarterArmorRunes;
    public int RunesCrafted, RunesFused;
    public int WeaponRunesEquipped, ArmorRunesEquipped;
    public int RunesReplaced, RunesSold;
    public int RunedWeaponsBroken, RunedArmorBroken;
    public int RuneCraftsAssistedByTransmutation;
    public int PlayersWithWeaponRune, PlayersWithArmorRune, PlayersWithBothRuneTypes;
    public long StartingRuneQuantity, EndingRuneQuantity;
    public long EndingUnequippedRuneQuantity;

    // Rune effectiveness
    public int WeaponRuneObservations, ArmorRuneObservations;
    public int EncountersWithWeaponRune, EncountersWithArmorRune;
    public long WeaponRunePower, ArmorRunePower;
    public long WeaponRuneTiers, ArmorRuneTiers;
    public long ElementalDamageDealt;

    // Rune distributions
    public readonly Dictionary<RarityLevel, int> CraftedRunesByRarity = new();
    public readonly Dictionary<RarityLevel, int> FusedRunesByRarity = new();
    public readonly Dictionary<ElementType, int> GiftedRunesByElement = new();

    // Consumable efficiency
    public decimal HealthPowerWasted;
    public long RepairPowerWasted;
    public long ResourcePowerWasted;
    public long ResourceRestored;

    // Damage-over-time progression
    public readonly DoTCombatStats OutgoingDoT = new();
    public readonly DoTCombatStats IncomingDoT = new();

    public decimal TotalDamageDealt =>
        (decimal)DamageDealt + OutgoingDoT.FinalDamage;

    public decimal TotalElementalDamageDealt =>
        (decimal)ElementalDamageDealt + OutgoingDoT.FinalDamage;

    public void RecordEncounterAttempt(ThreatLevel threat, bool boss = false)
    {
        Encounters++;
        IncrementCount(EncounterAttempts, threat);

        if (boss)
            BossAttempts++;
    }

    public void RecordEncounterVictory(ThreatLevel threat, bool boss = false)
    {
        WonEncounters++;
        IncrementCount(EncounterVictories, threat);

        if (boss)
            BossWins++;
    }

    public void RecordDeath(ThreatLevel? threat, bool curse = false)
    {
        Deaths++;

        if (curse)
            CurseDeaths++;

        if (threat.HasValue)
            IncrementCount(EncounterDeaths, threat.Value);
        else
            OutOfCombatDeaths++;
    }

    public void RecordGiftedRune(ElementType element, bool weaponRune)
    {
        StarterRunesGifted++;

        if (weaponRune)
            StarterWeaponRunes++;
        else
            StarterArmorRunes++;

        IncrementCount(GiftedRunesByElement, element);
    }

    private void RecordCraftedRune(RarityLevel rarity, bool assistedByTransmutation)
    {
        RunesCrafted++;

        if (assistedByTransmutation)
            RuneCraftsAssistedByTransmutation++;

        IncrementCount(CraftedRunesByRarity, rarity);
    }

    private void RecordFusedRune(RarityLevel resultingRarity, int count = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        RunesFused = checked(RunesFused + count);

        IncrementCount(FusedRunesByRarity, resultingRarity, count);
    }

    private static void IncrementCount<TKey>(Dictionary<TKey, int> counts, TKey key, int amount = 1)
        where TKey : notnull
    {
        counts[key] = checked(counts.GetValueOrDefault(key) + amount);
    }

    public void RecordRuneProgression(RuneProgressionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        result.Validate();

        EssenceTransmutations += result.EssenceTransmutations;
        IngredientsConsumed += result.IngredientsConsumed;

        if (result.CraftedRune is { } rune)
            RecordCraftedRune(rune.Rarity, result.AssistedByTransmutation);

        foreach (var (rarity, count) in result.FusedRunesByRarity)
            RecordFusedRune(rarity, count);
    }

    // Weaponless stalls are a subset of Stalls; outcome owners increment Stalls separately.
    public long WeaponlessObservationSamples, WeaponlessEncounterEntries, WeaponlessEncounters;
    public long WeaponlessGracePeriodsStarted, WeaponlessRounds, WeaponlessPlayerTurns;
    public long WeaponlessDamageSkillActivations, WeaponlessSupportActivations, WeaponlessRecoveries;
    public long WeaponlessVictories, WeaponlessStalls;
    public int LongestWeaponlessGracePeriod;
    public long HealthPreparationSamples, HealthBurstShortageVisits, HealthUnsurvivableBurstVisits, HealthBurstCoveredVisits;
    public decimal HealthBurstRestorationShortfall;

    public void RecordHealthPreparationObservation(HealthPreparationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Context == null) return;
        checked
        {
            HealthPreparationSamples++;
            if (snapshot.HasActionableBurstShortage) HealthBurstShortageVisits++;
            if (snapshot.HasUnsurvivableBurst) HealthUnsurvivableBurstVisits++;
            if (snapshot.CoversReferenceBurst) HealthBurstCoveredVisits++;
            if (snapshot.HasActionableBurstShortage) HealthBurstRestorationShortfall += snapshot.BurstRestorationShortfall;
        }
    }

    public void RecordWeaponlessObservation(WeaponlessCombatObservation observation, EncounterOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (!Enum.IsDefined(outcome) || observation.GraceRoundLimit <= 0 ||
            observation.FirstWeaponlessRound is < 0 || observation.GracePeriodsStarted < 0 ||
            observation.CompletedWeaponlessGraceRounds < 0 || observation.ConsecutiveWeaponlessGraceRounds < 0 ||
            observation.LongestWeaponlessGracePeriod < observation.ConsecutiveWeaponlessGraceRounds ||
            observation.LongestWeaponlessGracePeriod > observation.CompletedWeaponlessGraceRounds ||
            observation.LongestWeaponlessGracePeriod > observation.GraceRoundLimit ||
            observation.WeaponlessPlayerTurns < 0 || observation.UnarmedDamageSkillActivations < 0 || observation.UnarmedSupportActivations < 0 ||
            (long)observation.UnarmedDamageSkillActivations + observation.UnarmedSupportActivations > observation.WeaponlessPlayerTurns ||
            observation.WeaponRecoveries < 0 || observation.WeaponRecoveries > observation.GracePeriodsStarted ||
            observation.GracePeriodExhausted != outcome.IsWeaponlessStall() ||
            (observation.GracePeriodExhausted && observation.ConsecutiveWeaponlessGraceRounds != observation.GraceRoundLimit) ||
            (observation.EnteredWithoutUsableWeapon && observation.FirstWeaponlessRound != 0))
            throw new ArgumentException("Invalid weaponless encounter observation.", nameof(observation));
        checked
        {
            WeaponlessObservationSamples++;
            if (observation.EnteredWithoutUsableWeapon) WeaponlessEncounterEntries++;
            if (observation.FirstWeaponlessRound.HasValue)
            {
                WeaponlessEncounters++;
                if (outcome == EncounterOutcome.Victory) WeaponlessVictories++;
            }
            if (outcome.IsWeaponlessStall()) WeaponlessStalls++;
            WeaponlessGracePeriodsStarted += observation.GracePeriodsStarted;
            WeaponlessRounds += observation.CompletedWeaponlessGraceRounds;
            WeaponlessPlayerTurns += observation.WeaponlessPlayerTurns;
            WeaponlessDamageSkillActivations += observation.UnarmedDamageSkillActivations;
            WeaponlessSupportActivations += observation.UnarmedSupportActivations;
            WeaponlessRecoveries += observation.WeaponRecoveries;
            LongestWeaponlessGracePeriod = Math.Max(LongestWeaponlessGracePeriod, observation.LongestWeaponlessGracePeriod);
        }
    }

    public void RecordEncounterFailure(EncounterFailureSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (!snapshot.IsFailure)
            throw new ArgumentException("Only failed encounters can be recorded.", nameof(snapshot));

        EncounterFailures.Add(snapshot);
    }

    public void RecordRepairSupplyObservation(RepairSupplySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        checked
        {
            if (!snapshot.HasUsableWeapon) EncountersWithoutUsableWeapon++;
            if (snapshot.UsableCompatibleBackupCount > 0) EncountersWithCompatibleBackup++;
            if (!snapshot.HasUsableWeapon && snapshot.UsableCompatibleBackupCount == 0) EncountersWithoutWeaponOrBackup++;
            if (!snapshot.HasUsableWeapon && snapshot.HasAdequateReserve) EncountersWithAdequateRepairButNoWeapon++;
            if (snapshot.HasEmergencyRepairShortage) EncountersWithEmergencyRepairShortage++;
            if (snapshot.BrokenEquippedEquipmentCount > 0) EncountersWithBrokenEquippedEquipment++;
            ObservedEmergencyRepairShortfall += snapshot.EmergencyRepairShortfall;
            ObservedCompatibleBackupCount += snapshot.UsableCompatibleBackupCount;
            ObservedBrokenInventoryEquipmentCount += snapshot.BrokenEquipmentCount;
            ObservedBrokenEquippedEquipmentCount += snapshot.BrokenEquippedEquipmentCount;
        }

        RepairSupplyObservations++;

        if (snapshot.HasAdequateReserve)
            AdequateRepairReserveObservations++;

        if (snapshot.Charges == 0)
            EncountersWithoutRepairSupplies++;

        if (!snapshot.HasAdequateReserve)
            EncountersWithInsufficientRepairReserve++;

        if (snapshot.CriticalEquipmentCount > 0)
            EncountersWithCriticalEquipment++;

        if (snapshot.BrokenEquipmentCount > 0)
            EncountersWithBrokenEquipment++;

        ObservedRepairCharges += snapshot.Charges;
        ObservedRepairPotentialPower += snapshot.PotentialPower;
        ObservedRepairUsefulPotentialPower += snapshot.UsefulPotentialPower;
        ObservedRepairTargetReservePower += snapshot.TargetReservePower;
        ObservedRepairTargetCharges += snapshot.TargetCharges;
        ObservedRepairReserveShortfall += snapshot.ReserveShortfall;
        ObservedRepairChargeShortfall += snapshot.ChargeShortfall;
    }

    public void RecordHealthSupplyObservation(HealthSupplySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        HealthSupplyMerchantObservations++;

        if (snapshot.HasAdequateReserve)
            HealthSupplyReserveSatisfied++;

        if (snapshot.HasEmergencyShortage)
            HealthSupplyEmergencyShortages++;

        MerchantObservedHealthCharges += snapshot.Charges;
        MerchantObservedHealthTargetCharges += snapshot.TargetCharges;
        MerchantObservedHealthChargeShortfall += snapshot.ChargeShortfall;

        MerchantObservedHealthPeakPower += snapshot.HighestUsefulPower;
        MerchantObservedHealthTargetPeakPower += snapshot.TargetPeakPower;
        MerchantObservedHealthPeakShortfall += snapshot.PeakPowerShortfall;

        MerchantObservedHealthUsefulPotentialPower += snapshot.UsefulPotentialPower;
        MerchantObservedHealthTargetReservePower += snapshot.TargetReservePower;
        MerchantObservedHealthReserveShortfall += snapshot.ReserveShortfall;
    }

    #region Healing Statistics

    public decimal HealthPowerApplicable =>
        HealthPowerRequested - HealthPowerPreventedByEffects - HealthPowerLostToOverhealing;

    public decimal SkillHealingPowerApplicable =>
        SkillHealingRequested - SkillHealingPreventedByEffects - SkillHealingLostToOverhealing;

    public decimal SkillHealingPowerWasted =>
        SkillHealingPreventedByEffects + SkillHealingLostToOverhealing;

    public decimal TotalCombatHealingRequested =>
        HealthPowerRequested + SkillHealingRequested;

    public decimal TotalCombatHealingPrevented =>
        HealthPowerPreventedByEffects + SkillHealingPreventedByEffects;

    public decimal TotalCombatOverhealing =>
        HealthPowerLostToOverhealing + SkillHealingLostToOverhealing;

    public decimal TotalCombatHealingWaste =>
        HealthPowerWasted + SkillHealingPowerWasted;

    public decimal TotalCombatHealingRoundingAdjustment =>
        HealthRoundingAdjustment + SkillHealingRoundingAdjustment;

    public decimal ConsumableHealingEfficiency =>
        Ratio(HealthRestoredByConsumables, HealthPowerRequested);

    public decimal SkillHealingEfficiency =>
        Ratio(HealthRestoredBySkills, SkillHealingRequested);

    public decimal CombatHealingEfficiency =>
        Ratio(HealthRestored, TotalCombatHealingRequested);

    public decimal ConsumableHealingShare =>
        Ratio(HealthRestoredByConsumables, HealthRestored);

    public decimal SkillHealingShare =>
        Ratio(HealthRestoredBySkills, HealthRestored);

    #endregion

    public void RecordConsumableHealing(int chargesConsumed, int restored, decimal requested,
        decimal prevented, decimal overhealing, decimal roundingAdjustment)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chargesConsumed);

        ValidateHealingObservation(restored, requested, prevented, overhealing, roundingAdjustment);

        checked
        {
            HealthUses += chargesConsumed;

            HealthRestored += restored;
            HealthRestoredByConsumables += restored;

            HealthPowerRequested += requested;
            HealthPowerPreventedByEffects += prevented;
            HealthPowerLostToOverhealing += overhealing;
            HealthRoundingAdjustment += roundingAdjustment;

            HealthPowerWasted += prevented + overhealing;
        }
    }

    public void RecordSkillHealing(int restored, decimal requested, decimal prevented,
        decimal overhealing, decimal roundingAdjustment)
    {
        ValidateHealingObservation(restored, requested, prevented, overhealing, roundingAdjustment);

        checked
        {
            HealthRestored += restored;
            HealthRestoredBySkills += restored;

            SkillHealingRequested += requested;
            SkillHealingPreventedByEffects += prevented;
            SkillHealingLostToOverhealing += overhealing;
            SkillHealingRoundingAdjustment += roundingAdjustment;
        }
    }

    private static void ValidateHealingObservation(long restored, decimal requested, decimal prevented,
        decimal overhealing, decimal roundingAdjustment)
    {
        if (restored < 0 || requested < 0M || prevented < 0M || overhealing < 0M)
            throw new InvalidOperationException("Negative diagnostic healing observations.");

        if (prevented > requested + ValidationTolerance)
            throw new InvalidOperationException("Prevented healing exceeds requested healing.");

        if (prevented + overhealing > requested + ValidationTolerance)
            throw new InvalidOperationException("Wasted healing exceeds requested healing.");

        var expected = requested - prevented - overhealing + roundingAdjustment;

        if (Math.Abs(expected - restored) > ValidationTolerance)
            throw new InvalidOperationException("Diagnostic healing conservation failed.");
    }

    public void ValidateHealing()
    {
        if (HealthRestored < 0 ||
            HealthRestoredByConsumables < 0 ||
            HealthRestoredBySkills < 0 ||
            HealthRestoredByResting < 0 ||
            HealthUses < 0)
        {
            throw new InvalidOperationException("Negative diagnostic healing statistics.");
        }

        if (HealthRestored != HealthRestoredByConsumables + HealthRestoredBySkills)
            throw new InvalidOperationException("Combat healing does not reconcile.");

        ValidateHealingObservation(
            HealthRestoredByConsumables,
            HealthPowerRequested,
            HealthPowerPreventedByEffects,
            HealthPowerLostToOverhealing,
            HealthRoundingAdjustment);

        ValidateHealingObservation(
            HealthRestoredBySkills,
            SkillHealingRequested,
            SkillHealingPreventedByEffects,
            SkillHealingLostToOverhealing,
            SkillHealingRoundingAdjustment);

        if (Math.Abs(HealthPowerWasted - HealthPowerPreventedByEffects - HealthPowerLostToOverhealing) >
            ValidationTolerance)
            throw new InvalidOperationException("Health consumable waste does not reconcile.");

        if (HealthUses == 0 &&
            (HealthRestoredByConsumables != 0 ||
             HealthPowerRequested != 0M ||
             HealthPowerWasted != 0M ||
             HealthRoundingAdjustment != 0M))
        {
            throw new InvalidOperationException("Consumable healing recorded without consumable usage.");
        }
    }

    #region Combat Statistics

    public decimal EncounterVictoryRate =>
        Ratio(WonEncounters, Encounters);

    public decimal PlayerFirstRoundProbability =>
        Ratio(PlayerFirstRounds, InitiativeRounds);

    public decimal PlayerFirstEncounterProbability =>
        Ratio(PlayerFirstEncounters, ObservedCombatEncounters);

    public decimal InitiativeTieRate =>
        Ratio(InitiativeTies, MonsterEffectiveSpeedSamples);

    public decimal MeanPlayerEffectiveSpeed =>
        Ratio(PlayerEffectiveSpeedTotal, PlayerEffectiveSpeedSamples);

    public decimal MeanMonsterEffectiveSpeed =>
        Ratio(MonsterEffectiveSpeedTotal, MonsterEffectiveSpeedSamples);

    public decimal EnemyAttackHitRate =>
        Ratio(EnemyAttacksLanded, EnemyAttackAttempts);

    public decimal EnemyAttackDodgeRate =>
        Ratio(DodgedEnemyAttacks, EnemyAttackAttempts);

    public decimal OneHitKillRate =>
        Ratio(OneHitKills, DiagnosticMonstersKilled);

    public decimal OneRoundVictoryRate =>
        Ratio(OneRoundVictories, ObservedCombatEncounters);

    public decimal DamageFreeVictoryRate =>
        Ratio(DamageFreeVictories, WonEncounters);

    public decimal AttributedPlayerDeathRate =>
        Ratio(AttributedPlayerDeaths, AttributedPlayerDeaths + UnattributedPlayerDeaths);

    public decimal OutgoingDoTDamageShare =>
        Ratio(OutgoingDoT.FinalDamage, TotalDamageDealt);

    public decimal IncomingDoTHPShare =>
        Ratio(IncomingDoT.ActualHealthRemoved, ActualPlayerHPDamage);

    public long ActualDirectPlayerHPDamage =>
        ActualPlayerHPDamage - IncomingDoT.ActualHealthRemoved;

    public long DirectPlayerDeaths =>
        StrategyStats.Values.Sum(s => s.DirectPlayerKills);

    public long DoTPlayerDeaths =>
        StrategyStats.Values.Sum(s => s.DoTPlayerKills);

    public long PosthumousDoTPlayerDeaths =>
        StrategyStats.Values.Sum(s => s.PosthumousDoTPlayerKills);

    #endregion

    private static decimal Ratio(decimal numerator, decimal denominator)
        => denominator == 0M ? 0M : numerator / denominator;

    public void ValidateStrategyStatistics()
    {
        foreach (var (key, stats) in StrategyStats)
        {
            if (!Enum.IsDefined(key.Behavior) || !Enum.IsDefined(key.Threat))
                throw new InvalidOperationException("Invalid monster strategy classification.");

            stats.Validate();
        }

        if (StrategyStats.Values.Sum(s => s.AttackAttempts) != EnemyAttackAttempts ||
            StrategyStats.Values.Sum(s => s.AttacksLanded) != EnemyAttacksLanded ||
            StrategyStats.Values.Sum(s => s.AttacksDodged) != DodgedEnemyAttacks)
        {
            throw new InvalidOperationException("Monster strategy attack observations do not reconcile.");
        }

        if (StrategyStats.Values.Sum(s => s.DoTTicks) + UnattributedDoTTicks != IncomingDoT.Ticks)
            throw new InvalidOperationException("Monster strategy DoT ticks do not reconcile.");

        if (StrategyStats.Values.Sum(s => s.DoTDamageDealt) + UnattributedDoTDamage != IncomingDoT.FinalDamage)
            throw new InvalidOperationException("Monster strategy DoT damage does not reconcile.");

        if (StrategyStats.Values.Sum(s => s.ActualDoTHPDamage) + UnattributedDoTHPDamage !=
            IncomingDoT.ActualHealthRemoved)
            throw new InvalidOperationException("Monster strategy DoT health removal does not reconcile.");

        if (StrategyStats.Values.Sum(s => s.ActualPlayerHPDamage) + UnattributedDoTHPDamage != ActualPlayerHPDamage)
            throw new InvalidOperationException("Monster strategy player damage does not reconcile.");

        if (StrategyStats.Values.Sum(s => s.PlayerDeathsCaused) != AttributedPlayerDeaths)
            throw new InvalidOperationException("Monster strategy player deaths do not reconcile.");

        if (DirectPlayerDeaths + DoTPlayerDeaths != AttributedPlayerDeaths)
            throw new InvalidOperationException("Monster strategy death classifications do not reconcile.");

        if (PosthumousDoTPlayerDeaths > DoTPlayerDeaths)
            throw new InvalidOperationException("Invalid posthumous DoT death attribution.");
    }
    
    public void ValidateCombatAccounting()
{
    ValidateHealing();

    OutgoingDoT.ValidateCompleteHealthAccounting();
    IncomingDoT.ValidateCompleteHealthAccounting();

    if (InitiativeRounds < 0 ||
        PlayerFirstRounds < 0 || PlayerFirstRounds > InitiativeRounds ||
        InitiativeTies < 0 || InitiativeTies > MonsterEffectiveSpeedSamples ||
        ObservedCombatEncounters < 0 ||
        PlayerFirstEncounters < 0 || PlayerFirstEncounters > ObservedCombatEncounters)
    {
        throw new InvalidOperationException("Invalid diagnostic initiative observations.");
    }
    
    if (PlayerEffectiveSpeedSamples != InitiativeRounds ||
        MonsterEffectiveSpeedSamples < InitiativeRounds)
    {
        throw new InvalidOperationException("Diagnostic initiative speed samples do not reconcile.");
    }

    if (PlayerEffectiveSpeedTotal < 0M ||
        MonsterEffectiveSpeedTotal < 0M ||
        PlayerEffectiveSpeedSamples < 0 ||
        MonsterEffectiveSpeedSamples < 0)
    {
        throw new InvalidOperationException("Invalid effective speed observations.");
    }

    if (PlayerEffectiveSpeedSamples == 0 && PlayerEffectiveSpeedTotal != 0M ||
        MonsterEffectiveSpeedSamples == 0 && MonsterEffectiveSpeedTotal != 0M)
    {
        throw new InvalidOperationException("Effective speed recorded without samples.");
    }

    if (EnemyAttackAttempts < 0 ||
        EnemyAttacksLanded < 0 ||
        DodgedEnemyAttacks < 0 ||
        DodgedPlayerAttacks < 0 ||
        (long)EnemyAttacksLanded + DodgedEnemyAttacks != EnemyAttackAttempts)
    {
        throw new InvalidOperationException("Diagnostic attack observations do not reconcile.");
    }

    if (DamageDealt < 0 ||
        ElementalDamageDealt < 0 ||
        ElementalDamageDealt > DamageDealt ||
        BasicAttackResolvedDamage < 0 ||
        BasicAttackResolvedDamage > DamageDealt ||
        ActualPlayerHPDamage < 0 ||
        ActualDirectPlayerHPDamage < 0)
    {
        throw new InvalidOperationException("Invalid diagnostic damage accounting.");
    }

    if (AttributedPlayerDeaths < 0 ||
        UnattributedPlayerDeaths < 0 ||
        UnattributedDoTTicks < 0 ||
        UnattributedDoTDamage < 0 ||
        UnattributedDoTHPDamage < 0 ||
        UnattributedDoTHPDamage > UnattributedDoTDamage)
    {
        throw new InvalidOperationException("Invalid diagnostic death or DoT attribution.");
    }

    ValidateStrategyStatistics();
}
}

// One instance per observation stage. Forecast-based and fallback planning targets are
// counted separately; potential repair power never contributes to carried capacity.
public sealed class EquipmentReadinessObservations
{
    public long Samples { get; private set; }
    public long ForecastSamples { get; private set; }
    public long MissingWeapon { get; private set; }
    public long WithBackup { get; private set; }
    public long MissingWeaponAndBackup { get; private set; }
    public long ReadinessGaps { get; private set; }
    public long WearShortfallObservations { get; private set; }
    public long PrimaryDurability { get; private set; }
    public long BackupDurability { get; private set; }
    public long CompatibleBackupCount { get; private set; }
    public long TargetBasicAttackCapacity { get; private set; }
    public long UncoveredBasicAttacks { get; private set; }
    public long PotentialSingleChargeRepair { get; private set; }
    public long VacantArmorSlots { get; private set; }
    public long CriticalArmorCount { get; private set; }
    public long BrokenInventoryCount { get; private set; }
    public long CarriedBasicAttackCapacity => checked(PrimaryDurability + BackupDurability);

    public void Record(EquipmentReadinessSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.PrimaryDurability < 0 || snapshot.BackupDurability < 0 || snapshot.CompatibleBackupCount < 0 ||
            snapshot.EstimatedBasicAttacksRequired is < 0 || snapshot.TargetBasicAttackCapacity <= 0 ||
            snapshot.PotentialSingleChargeWeaponRepair < 0 || snapshot.VacantArmorSlots < 0 ||
            snapshot.CriticalArmorCount < 0 || snapshot.BrokenCompatibleInventoryCount < 0 ||
            (snapshot.BackupDurability > 0) != snapshot.HasCompatibleBackup)
            throw new InvalidOperationException("Invalid equipment readiness observation.");

        checked
        {
            Samples++;
            if (snapshot.UsesForecast) ForecastSamples++;
            if (!snapshot.HasUsableWeapon) MissingWeapon++;
            if (snapshot.HasCompatibleBackup) WithBackup++;
            if (!snapshot.HasUsableWeapon && !snapshot.HasCompatibleBackup) MissingWeaponAndBackup++;
            if (snapshot.HasWeaponReadinessGap) ReadinessGaps++;
            if (snapshot.UncoveredBasicAttacksWithoutRepair > 0) WearShortfallObservations++;
            PrimaryDurability += snapshot.PrimaryDurability;
            BackupDurability += snapshot.BackupDurability;
            CompatibleBackupCount += snapshot.CompatibleBackupCount;
            TargetBasicAttackCapacity += snapshot.TargetBasicAttackCapacity;
            UncoveredBasicAttacks += snapshot.UncoveredBasicAttacksWithoutRepair;
            PotentialSingleChargeRepair += snapshot.PotentialSingleChargeWeaponRepair;
            VacantArmorSlots += snapshot.VacantArmorSlots;
            CriticalArmorCount += snapshot.CriticalArmorCount;
            BrokenInventoryCount += snapshot.BrokenCompatibleInventoryCount;
        }
    }
}
