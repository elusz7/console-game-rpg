using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Progression;

// A planning assumption, not a prediction of the generated opponent. The reference HP is
// deliberately below full health: otherwise resting before shopping hides per-charge weaknesses.
public sealed record HealthSupplyPlanningContext(decimal IncomingBurstDamage, int ReferenceHealth, string Source,
    bool ApplyCurrentHealingReduction = false)
{
    public void Validate(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentOutOfRangeException.ThrowIfNegative(IncomingBurstDamage);
        if (ReferenceHealth < 1 || ReferenceHealth > player.MaxHealth) throw new ArgumentOutOfRangeException(nameof(ReferenceHealth));
        if (string.IsNullOrWhiteSpace(Source)) throw new ArgumentException("A planning source is required.", nameof(Source));
    }
}

public sealed record HealthPreparationSnapshot(HealthSupplySnapshot Reserve, HealthSupplyPlanningContext? Context,
    int HighestRestorationAtReferenceHealth, decimal RequiredRestoration, bool CanSurviveAtFullHealth)
{
    public decimal BurstRestorationShortfall => Math.Max(0M, RequiredRestoration - HighestRestorationAtReferenceHealth);
    public bool HasActionableBurstShortage => Context != null && CanSurviveAtFullHealth && BurstRestorationShortfall > 0M;
    public bool HasUnsurvivableBurst => Context != null && !CanSurviveAtFullHealth;
    public bool HasEmergencyShortage => Reserve.HasEmergencyShortage || HasActionableBurstShortage;
    // An impossible burst is still a readiness deficiency, but not one that shopping for healing can fix.
    public bool HasAdequateReserve => Reserve.HasAdequateReserve && (Context == null || CoversReferenceBurst);
    public bool HasPurchasableDeficiency => !Reserve.HasAdequateReserve || HasActionableBurstShortage;
    public bool CoversReferenceBurst => Context != null && CanSurviveAtFullHealth && BurstRestorationShortfall == 0M;
}

// Selection and reserve policy only. Merchant transactions and accounting belong to the merchant helper.
public static class DiagnosticHealthSupplyHelper
{
    public const int EmergencyHealthCharges = 2;
    public const int TargetHealthCharges = 6;

    public const decimal TargetPeakPowerRatio = 0.25M;
    public const decimal TargetReservePowerRatio = 1.50M;

    private const decimal MinimumPowerUpgradeRatio = 1.25M;
    private const int MinimumPowerUpgrade = 2;

    public static HealthSupplySnapshot GetHealthSupplySnapshot(Player player)
    {
        using var profileHealthSnapshot = DiagnosticProfiler.Measure(ProfileArea.HealthSnapshot);
        ArgumentNullException.ThrowIfNull(player);

        var supplies = GetHealthSupplies(player);
        var maxHealth = player.MaxHealth;

        var targetPeakPower = Math.Max(1, (int)Math.Ceiling(maxHealth * TargetPeakPowerRatio));
        var targetReservePower = Math.Max(1L, (long)Math.Ceiling(maxHealth * TargetReservePowerRatio));

        return new HealthSupplySnapshot(
            maxHealth,
            supplies.Count,
            supplies.Sum(c => c.Durability),
            supplies.Sum(PotentialPower),
            supplies.Sum(c => UsefulPotentialPower(player, c)),
            supplies.Select(c => c.Power).DefaultIfEmpty(0).Max(),
            supplies.Select(c => c.Power).DefaultIfEmpty(0).Min(),
            supplies.Select(c => UsefulHealingPower(player, c)).DefaultIfEmpty(0).Max(),
            supplies.Select(c => EffectiveHealingPower(player, c)).DefaultIfEmpty(0).Max(),
            TargetHealthCharges,
            EmergencyHealthCharges,
            targetPeakPower,
            targetReservePower);
    }

    public static HealthPreparationSnapshot GetHealthPreparationSnapshot(Player player, HealthSupplyPlanningContext? context = null)
    {
        using var profileHealthPreparation = DiagnosticProfiler.Measure(ProfileArea.HealthPreparation);
        ArgumentNullException.ThrowIfNull(player);
        var reserve = GetHealthSupplySnapshot(player);
        if (context == null) return new HealthPreparationSnapshot(reserve, null, 0, 0M, true);
        context.Validate(player);
        var highest = GetHealthSupplies(player).Select(c => RestorationAtReferenceHealth(player, c, context)).DefaultIfEmpty(0).Max();
        var required = Math.Max(0M, Math.Floor(context.IncomingBurstDamage) + 1M - context.ReferenceHealth);
        return new HealthPreparationSnapshot(reserve, context, highest, required, context.IncomingBurstDamage < player.MaxHealth);
    }

    public static int RestorationAtReferenceHealth(Player player, Consumable consumable, HealthSupplyPlanningContext context)
    {
        ArgumentNullException.ThrowIfNull(consumable);
        ArgumentNullException.ThrowIfNull(context);
        context.Validate(player);
        if (!IsUsableHealthConsumable(consumable)) return 0;
        var reduction = context.ApplyCurrentHealingReduction ? player.ActiveEffectManager.GetHealingReduction() : 0M;
        return HealingCalculator.CalculateHealing(consumable.Power, reduction, context.ReferenceHealth, player.MaxHealth).Restored;
    }

    public static bool NeedsEmergencyHealthSupply(Player player, HealthSupplyPlanningContext? context = null) =>
        GetHealthPreparationSnapshot(player, context).HasEmergencyShortage;

    public static bool ShouldBuyHealthConsumable(Player player, Consumable candidate, decimal? spendingLimit = null,
        HealthSupplyPlanningContext? context = null, bool emergencyOnly = false) =>
        CanPurchaseDirectly(player, candidate, spendingLimit, context, emergencyOnly) ||
        FindReplacementCandidate(player, candidate, spendingLimit, context, emergencyOnly) != null;

    public static bool CanPurchaseDirectly(Player player, Consumable candidate, decimal? spendingLimit = null,
        HealthSupplyPlanningContext? context = null, bool emergencyOnly = false, int? minimumChargesOnly = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(candidate);
        if (!IsUsableHealthConsumable(candidate) || candidate.GetBuyPrice() < 0) return false;
        if (candidate.GetBuyPrice() > GetBudget(player, spendingLimit)) return false;
        if (player.Inventory.Items.Contains(candidate)) return false;
        if (!HasConsumableCapacity(player, ConsumableType.Health)) return false;

        var preparation = GetHealthPreparationSnapshot(player, context);
        var snapshot = preparation.Reserve;
        var candidateRestoration = context == null ? 0 : RestorationAtReferenceHealth(player, candidate, context);
        var improvesBurst = preparation.HasActionableBurstShortage && candidateRestoration > preparation.HighestRestorationAtReferenceHealth;

        // Emergency transactions target the actual deficit, not the ordinary +2 / 25% upgrade gate.
        if (emergencyOnly) return snapshot.HasEmergencyShortage || improvesBurst;
        if (improvesBurst) return true;
        if (minimumChargesOnly.HasValue) return snapshot.Charges < minimumChargesOnly.Value;
        if (snapshot.HasAdequateReserve) return false;
        if (snapshot.ChargeShortfall > 0) return true;

        var strongest = GetHealthSupplies(player).OrderByDescending(c => UsefulHealingPower(player, c)).FirstOrDefault();
        var candidatePower = UsefulHealingPower(player, candidate);
        var candidatePotential = UsefulPotentialPower(player, candidate);
        var improvesPeak = strongest != null && IsMeaningfulUpgrade(player, strongest, candidate);
        var improvesReserve = snapshot.ReserveShortfall > 0 && candidatePower >= snapshot.TargetPeakPower;
        if (!improvesPeak && !improvesReserve) return false;

        var projectedPeak = Math.Max(snapshot.HighestUsefulPower, candidatePower);
        var projectedReserve = checked(snapshot.UsefulPotentialPower + candidatePotential);
        if (!ImprovesReserveShortfall(snapshot, checked(snapshot.Charges + candidate.Durability), projectedPeak, projectedReserve)) return false;
        return FindReplacementCandidate(player, candidate, spendingLimit, context) == null;
    }

    public static Consumable? FindReplacementCandidate(Player player, Consumable candidate, decimal? spendingLimit = null,
        HealthSupplyPlanningContext? context = null, bool emergencyOnly = false, int? minimumChargesOnly = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(candidate);
        if (!IsUsableHealthConsumable(candidate) || candidate.GetBuyPrice() < 0) return null;
        if (player.Inventory.Items.Contains(candidate)) return null;
        if (GetConsumableItemCount(player, ConsumableType.Health) > GetConsumableCapacity(player)) return null;

        var supplies = GetHealthSupplies(player);
        var preparation = GetHealthPreparationSnapshot(player, context);
        var snapshot = preparation.Reserve;
        var candidatePower = UsefulHealingPower(player, candidate);
        var candidatePotential = UsefulPotentialPower(player, candidate);
        var candidateRestoration = context == null ? 0 : RestorationAtReferenceHealth(player, candidate, context);
        var budget = GetBudget(player, spendingLimit);

        return supplies.Where(c => c.GetSellPrice() >= 0 && candidate.GetBuyPrice() <= budget + c.GetSellPrice())
            .Where(c => PreservesChargeAvailability(snapshot.Charges, c.Durability, candidate.Durability))
            .Select(c => EvaluateReplacement(c))
            .Where(x => x.Eligible)
            .Where(x => emergencyOnly || !minimumChargesOnly.HasValue ||
                snapshot.Charges < minimumChargesOnly.Value && candidate.Durability > x.Item.Durability)
            .OrderByDescending(x => (emergencyOnly || preparation.HasActionableBurstShortage) && x.ImprovesEmergencyCharges)
            .ThenByDescending(x => preparation.HasActionableBurstShortage ? x.BurstImprovement : 0M)
            .ThenBy(x => UsefulHealingPower(player, x.Item)).ThenBy(x => UsefulPotentialPower(player, x.Item))
            .ThenBy(x => x.Item.Durability).Select(x => x.Item).FirstOrDefault();

        (Consumable Item, bool Eligible, bool ImprovesEmergencyCharges, decimal BurstImprovement) EvaluateReplacement(Consumable existing)
        {
            var projectedCharges = checked(snapshot.Charges - existing.Durability + candidate.Durability);
            var projectedReserve = checked(snapshot.UsefulPotentialPower - UsefulPotentialPower(player, existing) + candidatePotential);
            var remaining = supplies.Where(c => !ReferenceEquals(c, existing)).ToList();
            var projectedPeak = Math.Max(remaining.Select(c => UsefulHealingPower(player, c)).DefaultIfEmpty(0).Max(), candidatePower);
            var projectedEffective = context == null ? 0 : Math.Max(remaining.Select(c => RestorationAtReferenceHealth(player, c, context)).DefaultIfEmpty(0).Max(), candidateRestoration);
            var projectedBurstShortfall = Math.Max(0M, preparation.RequiredRestoration - projectedEffective);
            var burstImprovement = preparation.BurstRestorationShortfall - projectedBurstShortfall;
            var improvesEmergencyCharges = snapshot.HasEmergencyShortage && projectedCharges > snapshot.Charges;
            var improvesBurst = preparation.HasActionableBurstShortage && burstImprovement > 0M;
            var preservesDeficiencies = PreservesReserveShortfalls(snapshot, projectedCharges, projectedPeak, projectedReserve) && burstImprovement >= 0M;
            if (!preservesDeficiencies) return (existing, false, false, 0M);

            // A justified emergency exchange may reduce surplus reserve power; the signed net
            // useful-power delta must be retained by transaction accounting, not clamped to zero.
            if (emergencyOnly || improvesBurst)
                return (existing, improvesEmergencyCharges || improvesBurst, improvesEmergencyCharges, burstImprovement);

            // Emergency replacements may trade surplus total healing for useful single-charge
            // restoration, but cannot worsen any reserve deficit. Ordinary replacements still
            // preserve the sold item's useful potential and require a meaningful upgrade.
            var eligible = candidatePotential >= UsefulPotentialPower(player, existing) && IsMeaningfulUpgrade(player, existing, candidate) &&
                (candidate.GetBuyPrice() <= existing.GetSellPrice() ||
                 !snapshot.HasAdequateReserve && ImprovesReserveShortfall(snapshot, projectedCharges, projectedPeak, projectedReserve));
            return (existing, eligible, improvesEmergencyCharges, burstImprovement);
        }
    }

    public static bool IsMeaningfulUpgrade(Player player, Consumable existing, Consumable candidate)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(candidate);

        if (!IsUsableHealthConsumable(existing) || !IsUsableHealthConsumable(candidate)) return false;

        var existingPower = UsefulHealingPower(player, existing);
        var candidatePower = UsefulHealingPower(player, candidate);

        if (existingPower <= 0 || candidatePower <= existingPower) return false;

        return candidatePower - existingPower >= MinimumPowerUpgrade &&
               candidatePower >= existingPower * MinimumPowerUpgradeRatio;
    }

    private static bool PreservesReserveShortfalls(HealthSupplySnapshot snapshot, int projectedCharges, int projectedPeakPower, long projectedReservePower) =>
        Math.Max(0, snapshot.TargetCharges - projectedCharges) <= snapshot.ChargeShortfall &&
        Math.Max(0, snapshot.TargetPeakPower - projectedPeakPower) <= snapshot.PeakPowerShortfall &&
        Math.Max(0L, snapshot.TargetReservePower - projectedReservePower) <= snapshot.ReserveShortfall;

    private static bool ImprovesReserveShortfall(HealthSupplySnapshot snapshot, int projectedCharges, int projectedPeakPower, long projectedReservePower) =>
        PreservesReserveShortfalls(snapshot, projectedCharges, projectedPeakPower, projectedReservePower) &&
        (Math.Max(0, snapshot.TargetCharges - projectedCharges) < snapshot.ChargeShortfall ||
         Math.Max(0, snapshot.TargetPeakPower - projectedPeakPower) < snapshot.PeakPowerShortfall ||
         Math.Max(0L, snapshot.TargetReservePower - projectedReservePower) < snapshot.ReserveShortfall);

    private static bool PreservesChargeAvailability(int currentCharges, int removedCharges, int addedCharges)
    {
        return currentCharges - removedCharges + addedCharges >= Math.Min(currentCharges, TargetHealthCharges);
    }

    public static int UsefulHealingPower(Player player, Consumable consumable) => Math.Min(consumable.Power, player.MaxHealth);

    internal static long UsefulPotentialPower(Player player, Consumable consumable) => (long)UsefulHealingPower(player, consumable) * consumable.Durability;

    public static bool IsUsableHealthConsumable(Consumable consumable) => consumable is { ConsumableType: ConsumableType.Health, Power: > 0, Durability: > 0 };

    private static decimal GetBudget(Player player, decimal? spendingLimit) => Math.Max(0M, Math.Min(player.AvailableGold(), spendingLimit ?? player.AvailableGold()));
}