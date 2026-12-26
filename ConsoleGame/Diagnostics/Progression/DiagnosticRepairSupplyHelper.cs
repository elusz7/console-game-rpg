using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Progression;

// Selection and reserve policy only. Merchant transactions and accounting belong to the merchant helper.
public static class DiagnosticRepairSupplyHelper
{
    public const int MinimumRepairCharges = 3;
    public const int PreferredRepairCharges = 6;
    public const int DefaultRepairThreshold = 11;
    private const int MinimumPowerUpgrade = 2;
    private const decimal MinimumPowerUpgradeRatio = 1.25M;

    public enum PurchaseRestriction { None, ChargeCap, EmergencyHealth, PaidWhileHealthDeficient, MinimumReserveOnly }

    // Caps constrain transactions, not inventory acquired through loot. An over-cap exchange
    // may maintain or reduce the existing charge count, but may never add to it.
    public static PurchaseRestriction GetPurchaseRestriction(RepairSupplySnapshot repair, HealthPreparationSnapshot health,
        AdaptiveProgressionOptions options, Consumable candidate, Consumable? replacement, bool emergencyOnly, bool minimumOnly = false)
    {
        var projected = (long)repair.Charges + candidate.Durability - (replacement?.Durability ?? 0);
        var paid = candidate.GetBuyPrice() > (replacement?.GetSellPrice() ?? 0M);
        var healthDeficient = health.HasPurchasableDeficiency;
        var cap = emergencyOnly ? options.EmergencyRepairChargeCap : healthDeficient ? options.HealthDeficientRepairChargeCap :
            repair.CriticalEquipmentCount > 0 ? options.CriticalRepairChargeCap : options.NormalRepairChargeCap;
        // Emergency is a separate eligibility path; its caller must prove marginal coverage.
        if (!emergencyOnly && health.Reserve.HasEmergencyShortage && (replacement == null || paid || projected > repair.Charges)) return PurchaseRestriction.EmergencyHealth;
        if (!emergencyOnly && healthDeficient && replacement != null && paid) return PurchaseRestriction.PaidWhileHealthDeficient;
        if (projected > cap && (replacement == null || projected > repair.Charges)) return PurchaseRestriction.ChargeCap;
        if (!emergencyOnly && minimumOnly && (repair.Charges >= Math.Min(MinimumRepairCharges, cap) || projected <= repair.Charges))
            return PurchaseRestriction.MinimumReserveOnly;
        return PurchaseRestriction.None;
    }

    public static List<Consumable> GetRepairSupplies(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.Inventory.Items.OfType<Consumable>().Where(IsUsableRepairConsumable).ToList();
    }

    public static RepairSupplySnapshot GetRepairSupplySnapshot(Player player,
        int repairThreshold = DefaultRepairThreshold)
    {
        using var profileRepairSnapshot = DiagnosticProfiler.Measure(ProfileArea.RepairSnapshot);
        ArgumentNullException.ThrowIfNull(player);
        ValidateThreshold(repairThreshold);

        var equipment = player.Equipment.OfType<Item>().Where(i => i is Weapon or Armor)
            .Where(i => i.RequiredLevel <= player.Level).ToList();
        var repairable = equipment.Where(i => i.Durability > 0).ToList();
        var brokenInventory = player.Inventory.Items.Count(i => i.Durability <= 0 &&
            (i is Weapon w && DiagnosticEquipmentHelper.IsCompatibleWeaponType(player, w) || i is Armor a && a.RequiredLevel <= player.Level));
        var criticalCount = repairable.Count(i => i.Durability <= repairThreshold);
        var supplies = GetRepairSupplies(player);
        var targetCharges = repairable.Count == 0 ? 0 :
            criticalCount > 0 ? PreferredRepairCharges : MinimumRepairCharges;

        // Reserve for expected wear on every usable equipped item, plus the deficit below the critical threshold.
        // This is a planning heuristic, not a prediction of exact encounter wear.
        var targetReserve = repairable.Sum(i => (long)repairThreshold + Math.Max(0, repairThreshold - i.Durability));
        var missing = repairable.Sum(i => (long)Math.Max(0, Item.MAX_DURABILITY - i.Durability));

        return new RepairSupplySnapshot(supplies.Count, supplies.Sum(c => c.Durability), supplies.Sum(PotentialPower),
            supplies.Sum(UsefulPotentialPower), supplies.Select(c => c.Power).DefaultIfEmpty(0).Max(),
            supplies.Select(c => c.Power).DefaultIfEmpty(0).Min(),
            supplies.Select(UsefulRepairPower).DefaultIfEmpty(0).Max(),
            repairable.Count, criticalCount, brokenInventory, missing, targetReserve, targetCharges)
        {
            BrokenEquippedEquipmentCount = equipment.Count(i => i.Durability <= 0),
            HasUsableWeapon = DiagnosticEquipmentHelper.GetEquippedWeapon(player) != null,
            UsableCompatibleBackupCount = player.Inventory.Items.OfType<Weapon>().Count(w => !w.IsEquipped() && DiagnosticEquipmentHelper.Compatible(player, w)),
            EmergencyRepairShortfall = CalculateEmergencyRepairShortfall(repairable.Where(i => i.Durability <= repairThreshold), supplies, repairThreshold)
        };
    }

    public static bool ShouldBuyRepairConsumable(Player player, Consumable candidate,
        int repairThreshold = DefaultRepairThreshold, decimal? spendingLimit = null)
    {
        return CanPurchaseDirectly(player, candidate, repairThreshold, spendingLimit) ||
               FindReplacementCandidate(player, candidate, spendingLimit, repairThreshold) != null;
    }

    public static bool CanPurchaseDirectly(Player player, Consumable candidate,
        int repairThreshold = DefaultRepairThreshold, decimal? spendingLimit = null, bool emergencyOnly = false, Func<Consumable?, bool>? transactionAllowed = null)
    {
        return CanPurchaseDirectlyCore(player, candidate, repairThreshold, spendingLimit, ignoreBudget: false,
            ignoreCapacity: false, emergencyOnly: emergencyOnly, transactionAllowed: transactionAllowed);
    }

    // Counterfactual eligibility is for reporting only; never execute a purchase based on it.
    internal static bool HasPurchaseOpportunity(Player player, Consumable candidate, int repairThreshold,
        decimal spendingLimit, bool ignoreBudget = false, bool ignoreCapacity = false, bool emergencyOnly = false, Func<Consumable?, bool>? transactionAllowed = null)
    {
        return CanPurchaseDirectlyCore(player, candidate, repairThreshold, spendingLimit, ignoreBudget,
                   ignoreCapacity, emergencyOnly, transactionAllowed) ||
               FindReplacementCandidateCore(player, candidate, spendingLimit, repairThreshold, ignoreBudget,
                   ignoreCapacity, emergencyOnly, transactionAllowed) != null;
    }

    private static bool CanPurchaseDirectlyCore(Player player, Consumable candidate, int repairThreshold,
        decimal? spendingLimit, bool ignoreBudget, bool ignoreCapacity, bool emergencyOnly = false, Func<Consumable?, bool>? transactionAllowed = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(candidate);
        ValidateThreshold(repairThreshold);

        if (!IsUsableRepairConsumable(candidate) || candidate.GetBuyPrice() < 0 ||
            (!ignoreBudget && candidate.GetBuyPrice() > GetBudget(player, spendingLimit))) return false;
        if (player.Inventory.Items.Contains(candidate) ||
            (!ignoreCapacity && !HasConsumableCapacity(player, ConsumableType.Durability))) return false;

        // Emergency coverage is its own objective: do not require a peak-power upgrade or
        // a normal reserve deficiency when this charge reduces an uncovered critical deficit.
        if (emergencyOnly) return ImprovesEmergencyRepairCoverage(player, candidate, repairThreshold) && (transactionAllowed?.Invoke(null) ?? true);

        var snapshot = GetRepairSupplySnapshot(player, repairThreshold);
        if (snapshot.RepairableEquipmentCount == 0 || snapshot.HasAdequateReserve) return false;
        if (snapshot.Charges < snapshot.TargetCharges) return transactionAllowed?.Invoke(null) ?? true;
        if (snapshot.ReserveShortfall == 0) return false;

        // Beyond the charge target, buy only if restoration capacity is still inadequate and the offer improves peak power.
        // Prefer an exchange when one can meet the same need without increasing inventory size.
        var strongest = GetRepairSupplies(player).OrderByDescending(UsefulRepairPower).FirstOrDefault();
        return strongest != null && IsMeaningfulUpgrade(strongest, candidate) &&
               FindReplacementCandidateCore(player, candidate, spendingLimit, repairThreshold, ignoreBudget,
                   ignoreCapacity, transactionAllowed: transactionAllowed) == null && (transactionAllowed?.Invoke(null) ?? true);
    }

    public static Consumable? FindReplacementCandidate(Player player, Consumable candidate,
        decimal? spendingLimit = null, int repairThreshold = DefaultRepairThreshold, bool emergencyOnly = false, Func<Consumable?, bool>? transactionAllowed = null)
    {
        return FindReplacementCandidateCore(player, candidate, spendingLimit, repairThreshold, ignoreBudget: false,
            ignoreCapacity: false, emergencyOnly: emergencyOnly, transactionAllowed: transactionAllowed);
    }

    private static Consumable? FindReplacementCandidateCore(Player player, Consumable candidate, decimal? spendingLimit,
        int repairThreshold, bool ignoreBudget, bool ignoreCapacity, bool emergencyOnly = false, Func<Consumable?, bool>? transactionAllowed = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(candidate);
        ValidateThreshold(repairThreshold);

        if (!IsUsableRepairConsumable(candidate) || candidate.GetBuyPrice() < 0 ||
            player.Inventory.Items.Contains(candidate)) return null;

        var snapshot = GetRepairSupplySnapshot(player, repairThreshold);
        if (snapshot.RepairableEquipmentCount == 0) return null;

        // Removing one consumable must create room for one replacement.
        if (!ignoreCapacity &&
            GetConsumableItemCount(player, ConsumableType.Durability) > GetConsumableCapacity(player)) return null;

        var budget = GetBudget(player, spendingLimit);
        var candidatePotential = UsefulPotentialPower(candidate);

        return GetRepairSupplies(player)
            .Where(c => emergencyOnly || IsMeaningfulUpgrade(c, candidate))
            .Where(c => c.GetSellPrice() >= 0 && (ignoreBudget || candidate.GetBuyPrice() <= budget + c.GetSellPrice()))
            .Where(c => candidatePotential >= UsefulPotentialPower(c))
            .Where(c => (long)snapshot.Charges - c.Durability + candidate.Durability >=
                        Math.Min(snapshot.Charges, snapshot.TargetCharges))
            .Where(c => emergencyOnly ? ImprovesEmergencyRepairCoverage(player, candidate, repairThreshold, c) : IsEconomicallyJustifiedReplacement(c))
            .Where(c => transactionAllowed?.Invoke(c) ?? true)
            .OrderBy(c => emergencyOnly ? GetProjectedEmergencyRepairShortfall(player, candidate, repairThreshold, c) : 0L)
            .ThenBy(UsefulRepairPower)
            .ThenBy(UsefulPotentialPower)
            .ThenBy(c => c.Durability)
            .FirstOrDefault();

        bool IsEconomicallyJustifiedReplacement(Consumable existing)
        {
            // Free or profitable improvements remain permissible.
            if (candidate.GetBuyPrice() <= existing.GetSellPrice()) return true;

            // Paid replacements are unnecessary when the reserve is adequate.
            if (snapshot.HasAdequateReserve) return false;

            var projectedCharges = (long)snapshot.Charges - existing.Durability + candidate.Durability;
            var projectedReserve = snapshot.UsefulPotentialPower - UsefulPotentialPower(existing) + candidatePotential;

            return ImprovesReserveShortfall(snapshot, projectedCharges, projectedReserve);
        }
    }

    private static bool ImprovesReserveShortfall(RepairSupplySnapshot snapshot, long projectedCharges,
        long projectedReservePower)
    {
        var chargeShortfall = Math.Max(0L, snapshot.TargetCharges - projectedCharges);
        var reserveShortfall = Math.Max(0L, snapshot.TargetReservePower - projectedReservePower);

        // Neither existing deficiency may worsen.
        if (chargeShortfall > snapshot.ChargeShortfall || reserveShortfall > snapshot.ReserveShortfall)
            return false;

        // At least one existing deficiency must improve.
        return chargeShortfall < snapshot.ChargeShortfall || reserveShortfall < snapshot.ReserveShortfall;
    }

    public static long GetEmergencyRepairShortfall(Player player, int repairThreshold = DefaultRepairThreshold)
    {
        ArgumentNullException.ThrowIfNull(player);
        ValidateThreshold(repairThreshold);

        var criticalEquipment = player.Equipment.OfType<Item>()
            .Where(i => i is Weapon or Armor)
            .Where(i => i.RequiredLevel <= player.Level)
            .Where(i => i.Durability > 0 && i.Durability <= repairThreshold)
            .ToList();

        return CalculateEmergencyRepairShortfall(criticalEquipment, GetRepairSupplies(player), repairThreshold);
    }

    private static long CalculateEmergencyRepairShortfall(IEnumerable<Item> equipment, IEnumerable<Consumable> supplies,
        int repairThreshold)
    {
        using var profileRepairCoverage = DiagnosticProfiler.Measure(ProfileArea.RepairCoverage);
        var deficits = equipment
            .Select(i => Math.Max(0, repairThreshold + 1 - i.Durability))
            .Where(deficit => deficit > 0)
            .ToList();

        if (deficits.Count == 0) return 0;

        var powers = supplies
            .Where(IsUsableRepairConsumable)
            .OrderByDescending(UsefulRepairPower)
            .SelectMany(c => Enumerable.Repeat(UsefulRepairPower(c), c.Durability));

        // Greedy current-deficit estimate only; no assumption about which turn a repair can be used.
        // Each charge is allocated once. This does not establish encounter-length readiness.
        foreach (var power in powers)
        {
            if (deficits.All(d => d == 0)) break;

            var largestDeficit = deficits.Max();
            var index = deficits.IndexOf(largestDeficit);

            deficits[index] = Math.Max(0, deficits[index] - power);
        }

        return deficits.Sum(d => (long)d);
    }
    
    public static bool NeedsEmergencyRepairSupply(Player player, int repairThreshold = DefaultRepairThreshold)
    {
        return GetEmergencyRepairShortfall(player, repairThreshold) > 0;
    }
    
    public static bool ImprovesEmergencyRepairCoverage(Player player, Consumable candidate, int repairThreshold = DefaultRepairThreshold, Consumable? replacement = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(candidate);
        ValidateThreshold(repairThreshold);
        if (!IsUsableRepairConsumable(candidate) || player.Inventory.Items.Contains(candidate)) return false;
        if (replacement != null && !GetRepairSupplies(player).Contains(replacement)) return false;
        var current = GetEmergencyRepairShortfall(player, repairThreshold);
        return current > 0 && GetProjectedEmergencyRepairShortfall(player, candidate, repairThreshold, replacement) < current;
    }

    public static long GetProjectedEmergencyRepairShortfall(Player player, Consumable candidate, int repairThreshold = DefaultRepairThreshold, Consumable? replacement = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(candidate);
        ValidateThreshold(repairThreshold);
        if (!IsUsableRepairConsumable(candidate) || player.Inventory.Items.Contains(candidate)) throw new ArgumentException("Expected an unowned usable repair offer.", nameof(candidate));

        var equipment = player.Equipment.OfType<Item>().Where(i => i is Weapon or Armor)
            .Where(i => i.RequiredLevel <= player.Level && i.Durability > 0 && i.Durability <= repairThreshold).ToList();
        var supplies = GetRepairSupplies(player);
        if (replacement != null && !supplies.Remove(replacement)) throw new ArgumentException("Replacement must be an owned usable repair consumable.", nameof(replacement));
        supplies.Add(candidate);
        return CalculateEmergencyRepairShortfall(equipment, supplies, repairThreshold);
    }

    public static bool IsMeaningfulUpgrade(Consumable existing, Consumable candidate)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(candidate);
        if (!IsUsableRepairConsumable(existing) || !IsUsableRepairConsumable(candidate)) return false;

        var existingPower = UsefulRepairPower(existing);
        var candidatePower = UsefulRepairPower(candidate);
        return candidatePower - existingPower >= MinimumPowerUpgrade &&
               candidatePower >= existingPower * MinimumPowerUpgradeRatio;
    }

    public static int UsefulRepairPower(Consumable consumable)
    {
        ArgumentNullException.ThrowIfNull(consumable);
        // Broken gear cannot be repaired; at least one durability must remain.
        return IsUsableRepairConsumable(consumable) ? Math.Min(consumable.Power, Item.MAX_DURABILITY - 1) : 0;
    }

    public static int EffectiveRepairPower(Item item, Consumable consumable)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(consumable);
        if (item is not (Weapon or Armor) || item.Durability <= 0) return 0;
        return Math.Min(UsefulRepairPower(consumable), Math.Max(0, Item.MAX_DURABILITY - item.Durability));
    }

    public static long UsefulPotentialPower(Consumable consumable) =>
        (long)UsefulRepairPower(consumable) * Math.Max(0, consumable.Durability);

    public static bool IsUsableRepairConsumable(Consumable consumable) => consumable is
        { ConsumableType: ConsumableType.Durability, Power: > 0, Durability: > 0 };

    private static decimal GetBudget(Player player, decimal? spendingLimit) => Math.Max(0M,
        Math.Min(player.AvailableGold(), spendingLimit ?? player.AvailableGold()));

    private static void ValidateThreshold(int repairThreshold)
    {
        if (repairThreshold <= 0 || repairThreshold >= Item.MAX_DURABILITY)
            throw new ArgumentOutOfRangeException(nameof(repairThreshold));
    }
}