namespace ConsoleGame.Diagnostics.Models;

public enum EquipmentProgressionPolicy
{
    Benchmark,
    Adaptive
}

public enum AdaptivePurchasingStrategy
{
    ReserveFirst,
    EquipmentFocused
}

public sealed record AdaptiveProgressionOptions(int MaxPaidAttemptsPerVisit = 10, int MaxAttemptsPerItem = 3, int RepairThreshold = 11, int MaxCraftsPerOperation = 10)
{
    // Merchant readiness targets are conservative planning floors, not a forecast of an actual fight.
    public int MinimumWeaponBackupThreshold { get; init; } = 15;
    public int BasicOnlyWeaponBackupThreshold { get; init; } = 25;
    public int WeaponWearSafetyBuffer { get; init; } = 1;
    public bool RetainUsableBackup { get; init; } = true;
    public int WeaponReserveLevelLag { get; init; } = 3;
    public int MaxSupplyPurchasePasses { get; init; } = 3;

    public int NormalRepairChargeCap { get; init; } = 4;
    public int CriticalRepairChargeCap { get; init; } = 6;
    public int EmergencyRepairChargeCap { get; init; } = 8;
    public int HealthDeficientRepairChargeCap { get; init; } = 3;
    public int MinimumHealthChargesBeforeEquipment { get; init; } = 3;

    // Experimental policy; ReserveFirst remains the control and default.
    public AdaptivePurchasingStrategy PurchasingStrategy { get; init; } = AdaptivePurchasingStrategy.ReserveFirst;
    public bool UseContextualBackupRetention { get; init; } = true;
    public bool ConsiderEquipmentResaleRevenue { get; init; } = true;
    public bool AllowInitialRepairReserveException { get; init; } = true;
    // Bounds permanent purchases/restock reconsideration. The separate emergency backup
    // acquisition remains at most one per visit, under the existing readiness policy.
    public int MaxEquipmentPurchasesPerVisit { get; init; } = 5;
    public int MaxEquipmentPurchasesPerSlot { get; init; } = 2;
    public decimal OffensiveInvestmentWeight { get; init; } = 1M;
    public decimal SurvivalInvestmentWeight { get; init; } = 2M;
    public decimal DurabilityInvestmentWeight { get; init; } = 0.30M;
    public decimal EnchantmentDownsideWeight { get; init; } = 0.25M;
    public decimal MinimumInvestmentBenefit { get; init; } = 0.015M;
    public decimal EquipmentEmergencyHealthLossRatio { get; init; } = 0.65M;
    // Keep a portion of gold remaining after minimum readiness for future permanent upgrades.
    // Emergency supply transactions bypass this floor; ordinary quality upgrades do not.
    public decimal PreferredSupplySavingsFraction { get; init; } = 0.50M;
    public int MaxEnchantmentProjectionOutcomes { get; init; } = 24;
    public bool IsEquipmentFocused => PurchasingStrategy == AdaptivePurchasingStrategy.EquipmentFocused;
    // Reforge is reserved as an investment type; no automatic reforge execution in this batch.

    public void Validate()
    {
        if (!Enum.IsDefined(PurchasingStrategy)) throw new ArgumentOutOfRangeException(nameof(PurchasingStrategy));
        if (MaxEquipmentPurchasesPerVisit is < 1 or > 20) throw new ArgumentOutOfRangeException(nameof(MaxEquipmentPurchasesPerVisit));
        if (MaxEquipmentPurchasesPerSlot < 1 || MaxEquipmentPurchasesPerSlot > MaxEquipmentPurchasesPerVisit) throw new ArgumentOutOfRangeException(nameof(MaxEquipmentPurchasesPerSlot));
        if (MaxEnchantmentProjectionOutcomes is < 4 or > 256) throw new ArgumentOutOfRangeException(nameof(MaxEnchantmentProjectionOutcomes));
        if (OffensiveInvestmentWeight < 0M || SurvivalInvestmentWeight < 0M || DurabilityInvestmentWeight < 0M || OffensiveInvestmentWeight + SurvivalInvestmentWeight <= 0M)
            throw new ArgumentException("Investment weights must be nonnegative with positive combat weight.");
        if (EnchantmentDownsideWeight is < 0M or > 1M) throw new ArgumentOutOfRangeException(nameof(EnchantmentDownsideWeight));
        if (MinimumInvestmentBenefit <= 0M) throw new ArgumentOutOfRangeException(nameof(MinimumInvestmentBenefit));
        if (PreferredSupplySavingsFraction is < 0M or > 1M) throw new ArgumentOutOfRangeException(nameof(PreferredSupplySavingsFraction));
        if (EquipmentEmergencyHealthLossRatio is <= 0M or > 1M) throw new ArgumentOutOfRangeException(nameof(EquipmentEmergencyHealthLossRatio));
        if (HealthDeficientRepairChargeCap < 1 || NormalRepairChargeCap < HealthDeficientRepairChargeCap ||
            CriticalRepairChargeCap < NormalRepairChargeCap || EmergencyRepairChargeCap < CriticalRepairChargeCap)
            throw new ArgumentException("Repair caps must be positive and ordered: health deficient <= normal <= critical <= emergency.");
        if (MinimumHealthChargesBeforeEquipment is < 2 or > 6) throw new ArgumentOutOfRangeException(nameof(MinimumHealthChargesBeforeEquipment));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPaidAttemptsPerVisit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxAttemptsPerItem);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxCraftsPerOperation);
        if (RepairThreshold is < 1 or > 49) throw new ArgumentOutOfRangeException(nameof(RepairThreshold));
        if (MinimumWeaponBackupThreshold is < 1 or > 49) throw new ArgumentOutOfRangeException(nameof(MinimumWeaponBackupThreshold));
        if (BasicOnlyWeaponBackupThreshold is < 1 or > 49) throw new ArgumentOutOfRangeException(nameof(BasicOnlyWeaponBackupThreshold));
        ArgumentOutOfRangeException.ThrowIfNegative(WeaponWearSafetyBuffer);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(WeaponReserveLevelLag);
        if (MaxSupplyPurchasePasses is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(MaxSupplyPurchasePasses));
    }
}
