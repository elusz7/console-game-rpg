using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Behaviors;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Progression;

// Carried durability is coverage without spending a repair action. A repair charge is potential,
// not committed to the weapon, and must not be counted as guaranteed survival coverage.
public sealed record EquipmentReadinessSnapshot(
    int PrimaryDurability, int BackupDurability, int CompatibleBackupCount, int? EstimatedBasicAttacksRequired,
    int TargetBasicAttackCapacity, int PotentialSingleChargeWeaponRepair, int VacantArmorSlots,
    int CriticalArmorCount, int BrokenCompatibleInventoryCount)
{
    public bool HasUsableWeapon => PrimaryDurability > 0;
    public bool HasCompatibleBackup => CompatibleBackupCount > 0;
    public long CarriedBasicAttackCapacity => (long)PrimaryDurability + BackupDurability;
    public long UncoveredBasicAttacksWithoutRepair => Math.Max(0L, TargetBasicAttackCapacity - CarriedBasicAttackCapacity);
    public bool HasWeaponReadinessGap => !HasUsableWeapon || UncoveredBasicAttacksWithoutRepair > 0;
    public bool UsesForecast => EstimatedBasicAttacksRequired.HasValue;
}

public static class DiagnosticEquipmentHelper
{
    public const int CRITICAL_DURABILITY = 10;
    public const decimal MinimumSafeAlternativeScoreRatio = 0.85M;
    
    public static bool IsCompatibleWeaponType(Player p, Weapon w) =>
        w.RequiredLevel <= p.Level &&
        PlayerEquipmentManager.IsWeaponDamageTypeCompatible(
            p.Archetype.ArchetypeType, w.DamageType);

    public static bool Compatible(Player p, Weapon w) => w.Durability > 0 && IsCompatibleWeaponType(p, w);

    public static bool Compatible(Weapon weapon, DamageType type)
    {
        ArgumentNullException.ThrowIfNull(weapon);

        return weapon.DamageType == type || weapon.DamageType == DamageType.Hybrid;
    }
    
    public static int GetWeaponScore(Weapon weapon)
    {
        return weapon.AttackPower + (weapon.EquippedRune?.GetElementalPower() ?? 0);
    }
    
    public static decimal GetArmorScore(Armor armor)
    {
        var elementalPower = armor.EquippedRune?.GetElementalPower() ?? 0;

        return armor.DefensePower + armor.Resistance + elementalPower * 0.5M;
    }
    
    public static void EquipBest(Player p, CombatEnduranceStats s, bool recordUpgrades = true)
    {
        EquipBestCore(p, s, null, CRITICAL_DURABILITY, recordUpgrades);
    }

    public static void EquipBest(Player p, CombatEnduranceStats s, CombatPolicy policy, int repairThreshold, bool recordUpgrades = true)
    {
        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));

        ValidateRepairThreshold(repairThreshold);
        EquipBestCore(p, s, policy, repairThreshold, recordUpgrades);
    }

    public static void EquipBest(Player p, CombatEnduranceStats s, CombatPolicy policy, int repairThreshold, EquipmentInvestmentContext context, bool recordUpgrades = true)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));
        ValidateRepairThreshold(repairThreshold);
        EquipBestCore(p, s, policy, repairThreshold, recordUpgrades, context);
    }

    internal static void EquipBest(Player p, CombatEnduranceStats s, CombatPolicy policy, int repairThreshold, EquipmentInvestmentContext context,
        DiagnosticEquipmentScoreContext scores, bool recordUpgrades = true)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(scores);
        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));
        ValidateRepairThreshold(repairThreshold);
        scores.Validate(p, context);
        EquipBestCore(p, s, policy, repairThreshold, recordUpgrades, context, scores);
    }

    private static void EquipBestCore(Player p, CombatEnduranceStats s, CombatPolicy? policy, int repairThreshold, bool recordUpgrades, EquipmentInvestmentContext? context = null,
        DiagnosticEquipmentScoreContext? scores = null)
    {
        using var profileEquipmentSelection = DiagnosticProfiler.Measure(ProfileArea.EquipmentSelection);
        if (context != null)
        {
            scores ??= new DiagnosticEquipmentScoreContext(p, context);
            scores.Refresh();
        }
        decimal WeaponScore(Weapon w) => scores == null ? GetWeaponScore(w) : scores.GetWeaponScore(w);
        decimal ArmorScore(Armor a) => scores == null ? GetArmorScore(a) : scores.GetArmorScore(a);
        var currentWeapon = p.Equipment.OfType<Weapon>().FirstOrDefault();

        var weapon = p.Inventory.Items.OfType<Weapon>().Where(w => Compatible(p, w))
            .OrderByDescending(WeaponScore)
            .ThenByDescending(w => w.Durability > CRITICAL_DURABILITY)
            .ThenByDescending(w => w.IsEquipped())
            .ThenByDescending(w => w.Durability)
            .FirstOrDefault();

        var strongestWeapon = weapon;
        if (policy.HasValue && weapon != null)
            weapon = SelectMaintenanceAlternative(p, weapon, p.Inventory.Items.OfType<Weapon>().Where(w => Compatible(p, w)), WeaponScore, policy.Value, repairThreshold);

        if (weapon != null && !weapon.IsEquipped())
        {
            var isUpgrade = currentWeapon != null && WeaponScore(weapon) > WeaponScore(currentWeapon);

            p.Equip(weapon);
            scores?.Refresh();

            if (policy.HasValue)
            {
                if (!ReferenceEquals(weapon, strongestWeapon)) s.MaintenanceWeaponSwitches++;
                if (currentWeapon == null || !Compatible(p, currentWeapon)) s.MaintenanceWeaponSlotFills++;
            }

            if (recordUpgrades && isUpgrade)
                s.WeaponUpgrades++;
        }

        var bestArmor = p.Inventory.Items.OfType<Armor>()
            .Where(a => a.Durability > 0 && a.RequiredLevel <= p.Level)
            .GroupBy(a => a.ArmorType)
            .Select(g => g.OrderByDescending(ArmorScore)
                .ThenByDescending(a => a.Durability > CRITICAL_DURABILITY)
                .ThenByDescending(a => a.IsEquipped())
                .ThenByDescending(a => a.Durability)
                .First())
            .ToList();

        foreach (var initialArmor in bestArmor)
        {
            // A prior slot change can change which piece contributes the highest stat.
            var armor = context == null ? initialArmor : p.Inventory.Items.OfType<Armor>()
                .Where(a => a.ArmorType == initialArmor.ArmorType && a.Durability > 0 && a.RequiredLevel <= p.Level)
                .OrderByDescending(ArmorScore).ThenByDescending(a => a.Durability > CRITICAL_DURABILITY)
                .ThenByDescending(a => a.IsEquipped()).ThenByDescending(a => a.Durability).First();
            var selectedArmor = policy.HasValue
                ? SelectMaintenanceAlternative(p, armor, p.Inventory.Items.OfType<Armor>().Where(a => a.ArmorType == armor.ArmorType && a.Durability > 0 && a.RequiredLevel <= p.Level), ArmorScore, policy.Value, repairThreshold)
                : armor;

            if (selectedArmor.IsEquipped()) continue;

            var currentArmor = p.Equipment.OfType<Armor>().FirstOrDefault(a => a.ArmorType == armor.ArmorType);
            var isUpgrade = currentArmor != null && ArmorScore(selectedArmor) > ArmorScore(currentArmor);

            p.Equip(selectedArmor);
            scores?.Refresh();

            if (policy.HasValue)
            {
                if (!ReferenceEquals(selectedArmor, armor)) s.MaintenanceArmorSwitches++;
                if (currentArmor == null || currentArmor.Durability <= 0 || currentArmor.RequiredLevel > p.Level) s.MaintenanceArmorSlotFills++;
            }

            if (recordUpgrades && isUpgrade)
                s.ArmorUpgrades++;
        }
    }

    public static Weapon? GetEquippedWeapon(Player player)
    {
        foreach (var item in player.Equipment)
        {
            if (item is Weapon weapon && Compatible(player, weapon))
                return weapon;
        }

        return null;
    }

    public static List<Armor> GetEquippedArmor(Player player)
    {
        var armor = new List<Armor>();

        foreach (var item in player.Equipment)
        {
            if (item is Armor { Durability: > 0 } piece && piece.RequiredLevel <= player.Level)
                armor.Add(piece);
        }

        return armor;
    }

    public static void RecordWeaponState(Player p, CombatEnduranceStats s, HashSet<Weapon> enchantedWeapons)
    {
        var weapon = GetEquippedWeapon(p);

        if (weapon == null) return;

        s.WeaponObservations++;
        s.EquippedWeaponLevel += weapon.RequiredLevel;
        s.EquippedWeaponAttack += weapon.AttackPower;
        s.EquippedWeaponDurability += weapon.Durability;
        s.WeaponLevelDeficit += Math.Max(0, p.Level - weapon.RequiredLevel);

        if (enchantedWeapons.Contains(weapon))
            s.EnchantedWeaponObservations++;
    }

    public static int GetBackupThreshold(CombatPolicy policy, AdaptiveProgressionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));
        return Math.Max(options.RepairThreshold, policy == CombatPolicy.BasicOnly ? options.BasicOnlyWeaponBackupThreshold : options.MinimumWeaponBackupThreshold);
    }

    public static EquipmentReadinessSnapshot GetEquipmentReadiness(Player p, CombatPolicy policy, AdaptiveProgressionOptions options, int? estimatedBasicAttacksRequired = null)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(options);
        if (estimatedBasicAttacksRequired is < 0) throw new ArgumentOutOfRangeException(nameof(estimatedBasicAttacksRequired));

        var threshold = GetBackupThreshold(policy, options);
        ValidateRepairThreshold(threshold);
        // Until the encounter forecast is connected, use the existing threshold plus a safety buffer.
        // An explicit forecast may exceed the durability of a single item.
        var target = Math.Max(threshold + 1, checked((estimatedBasicAttacksRequired ?? threshold) + options.WeaponWearSafetyBuffer));
        var primary = GetEquippedWeapon(p);
        var backup = GetBackupWeapon(p, threshold);
        var armor = GetEquippedArmor(p);
        var repair = primary == null || policy == CombatPolicy.BasicOnly ? 0 : DiagnosticRepairSupplyHelper.GetRepairSupplies(p)
            .Select(c => DiagnosticRepairSupplyHelper.EffectiveRepairPower(primary, c)).DefaultIfEmpty(0).Max();

        return new EquipmentReadinessSnapshot(primary?.Durability ?? 0, backup?.Durability ?? 0,
            p.Inventory.Items.OfType<Weapon>().Count(w => !w.IsEquipped() && Compatible(p, w)), estimatedBasicAttacksRequired, target, repair,
            Enum.GetValues<ArmorType>().Count(type => !armor.Any(a => a.ArmorType == type)), armor.Count(a => a.Durability <= options.RepairThreshold),
            p.Inventory.Items.Count(i => i.Durability <= 0 && (i is Weapon w && IsCompatibleWeaponType(p, w) || i is Armor a && a.RequiredLevel <= p.Level)));
    }

    public static bool NeedsBackupWeapon(Player p, CombatPolicy policy, AdaptiveProgressionOptions options) =>
        NeedsBackupWeapon(p, policy, options, null);

    public static bool NeedsBackupWeapon(Player p, CombatPolicy policy, AdaptiveProgressionOptions options, int? estimatedBasicAttacksRequired)
    {
        var readiness = GetEquipmentReadiness(p, policy, options, estimatedBasicAttacksRequired);
        return readiness.HasWeaponReadinessGap;
    }

    // A single usable charge must be able to move the item above the risk threshold.
    // This does not assume all inventory repair power can be used during one turn.
    public static bool CanRestoreAboveThreshold(Player p, Item item, int threshold, CombatPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(item);
        ValidateRepairThreshold(threshold);
        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));
        if (item is not (Weapon or Armor) || item.Durability <= 0 || item.RequiredLevel > p.Level) return false;
        if (item.Durability > threshold) return true;
        if (policy == CombatPolicy.BasicOnly) return false;

        return DiagnosticRepairSupplyHelper.GetRepairSupplies(p).Any(c => DiagnosticRepairSupplyHelper.EffectiveRepairPower(item, c) > threshold - item.Durability);
    }

    private static T SelectMaintenanceAlternative<T>(Player p, T strongest, IEnumerable<T> candidates, Func<T, decimal> score, CombatPolicy policy, int threshold) where T : Item
{
    if (strongest.Durability > threshold)
        return strongest;

    // Preserve existing armor behavior until incoming armor wear has an action-timeline forecast.
    if (strongest is Armor && CanRestoreAboveThreshold(p, strongest, threshold, policy))
        return strongest;

    T? best = null;
    decimal bestScore = 0M;

    // One more basic attempt can permanently break a weapon.
    // Do not rely on a possible repair or routine score cutoff when a longer-lived spare exists.
    if (strongest is Weapon && strongest.Durability <= 1)
    {
        foreach (var candidate in candidates)
        {
            if (ReferenceEquals(candidate, strongest) || candidate.Durability <= strongest.Durability)
                continue;

            var candidateScore = score(candidate);

            if (best != null)
            {
                var healthy = candidate.Durability > threshold;
                var bestHealthy = best.Durability > threshold;

                if (healthy != bestHealthy)
                {
                    if (!healthy)
                        continue;
                }
                else if (candidateScore != bestScore)
                {
                    if (candidateScore < bestScore)
                        continue;
                }
                else if (candidate.Durability <= best.Durability)
                {
                    continue;
                }
            }

            best = candidate;
            bestScore = candidateScore;
        }

        return best ?? strongest;
    }

    var minimumScore = score(strongest) * MinimumSafeAlternativeScoreRatio;
    var bestEquipped = false;

    foreach (var candidate in candidates)
    {
        if (ReferenceEquals(candidate, strongest) || candidate.Durability <= strongest.Durability || candidate.Durability <= threshold)
            continue;

        var candidateScore = score(candidate);

        if (candidateScore < minimumScore)
            continue;

        var candidateEquipped = IsCurrentlyEquipped(p, candidate);

        if (best != null)
        {
            if (candidateScore != bestScore)
            {
                if (candidateScore < bestScore)
                    continue;
            }
            else if (candidateEquipped != bestEquipped)
            {
                if (!candidateEquipped)
                    continue;
            }
            else if (candidate.Durability <= best.Durability)
            {
                continue;
            }
        }

        best = candidate;
        bestScore = candidateScore;
        bestEquipped = candidateEquipped;
    }

    // A comparable healthy alternative removes the need to rely on a future repair action.
    return best ?? strongest;
}
    
    private static bool IsCurrentlyEquipped(Player player, Item item)
    {
        foreach (var equipped in player.Equipment)
        {
            if (ReferenceEquals(equipped, item))
                return true;
        }

        return false;
    }
    
    private static void ValidateRepairThreshold(int threshold)
    {
        if (threshold <= 0 || threshold >= Item.MAX_DURABILITY) throw new ArgumentOutOfRangeException(nameof(threshold));
    }

    public static Weapon? GetBackupWeapon(Player p)
    {
        Weapon? best = null;
        var bestScore = 0;

        foreach (var item in p.Inventory.Items)
        {
            if (item is not Weapon weapon || weapon.IsEquipped() || !Compatible(p, weapon))
                continue;

            var score = GetWeaponScore(weapon);

            if (best != null &&
                (score < bestScore || (score == bestScore && weapon.Durability <= best.Durability)))
                continue;

            best = weapon;
            bestScore = score;
        }

        return best;
    }

    // A readiness spare is selected for continued usability first, then quality.
// The score-first overload remains available for callers that need a combat-quality comparison instead.
    public static Weapon? GetBackupWeapon(Player p, int repairThreshold)
    {
        ValidateRepairThreshold(repairThreshold);

        Weapon? best = null;
        var bestScore = 0;

        foreach (var item in p.Inventory.Items)
        {
            if (item is not Weapon weapon || weapon.IsEquipped() || !Compatible(p, weapon))
                continue;

            var score = GetWeaponScore(weapon);

            if (best != null)
            {
                var healthy = weapon.Durability > repairThreshold;
                var bestHealthy = best.Durability > repairThreshold;

                if (healthy != bestHealthy)
                {
                    if (!healthy)
                        continue;
                }
                else if (weapon.Durability != best.Durability)
                {
                    if (weapon.Durability < best.Durability)
                        continue;
                }
                else if (score != bestScore)
                {
                    if (score < bestScore)
                        continue;
                }
                else if (weapon.Id >= best.Id)
                {
                    continue;
                }
            }

            best = weapon;
            bestScore = score;
        }

        return best;
    }

    // A spare is valuable when it covers a real carried-wear gap or is a stronger item
    // temporarily displaced by maintenance. No speculative repair charges count as coverage.
    public static bool ShouldRetainSpare(Player p, Item spare, EquipmentInvestmentContext context, CombatPolicy policy,
        AdaptiveProgressionOptions options, int targetDurability) =>
        ShouldRetainSpare(p, spare, context, policy, options, targetDurability, null);

    internal static bool ShouldRetainSpare(Player p, Item spare, EquipmentInvestmentContext context, CombatPolicy policy,
        AdaptiveProgressionOptions options, int targetDurability, DiagnosticEquipmentScoreContext? scores)
    {
        scores?.Validate(p, context);
        DiagnosticEquipmentScoreContext Scores() => scores ??= new DiagnosticEquipmentScoreContext(p, context);
        using var profileSpareRetention = DiagnosticProfiler.Measure(ProfileArea.SpareRetention);
        if (!DiagnosticEquipmentInvestmentHelper.IsUsable(p, spare) || spare is not ConsoleGameEntities.Interfaces.ItemAttributes.IEquippable e || e.IsEquipped()) return false;
        var current = p.Equipment.OfType<Item>().FirstOrDefault(i => (i is Weapon or Armor) &&
            DiagnosticEquipmentInvestmentHelper.GetSlot(i) == DiagnosticEquipmentInvestmentHelper.GetSlot(spare));
        if (current == null) return true;
        if (spare is Weapon w && current is Weapon primary)
        {
            if (!options.UseContextualBackupRetention && options.RetainUsableBackup) return ReferenceEquals(w, GetBackupWeapon(p, GetBackupThreshold(policy, options)));
            var best = GetBackupWeapon(p, GetBackupThreshold(policy, options));
            if (ReferenceEquals(w, best) && primary.Durability < targetDurability) return true;
            return w.Durability > 1 && Scores().GetWeaponScore(w) >
                Scores().GetWeaponScore(primary);
        }
        if (spare is Armor a && current is Armor equipped)
        {
            var score = Scores().GetArmorScore(a);
            var equippedScore = Scores().GetArmorScore(equipped);
            return score > equippedScore || (equipped.Durability <= options.RepairThreshold && a.Durability > equipped.Durability &&
                score >= equippedScore * MinimumSafeAlternativeScoreRatio);
        }
        return false;
    }

    public static bool ShouldRetainDisplacedEquipment(Player p, Item previous, Item replacement, EquipmentInvestmentContext context,
        CombatPolicy policy, AdaptiveProgressionOptions options, int targetDurability) =>
        ShouldRetainDisplacedEquipment(p, previous, replacement, context, policy, options, targetDurability, null);

    internal static bool ShouldRetainDisplacedEquipment(Player p, Item previous, Item replacement, EquipmentInvestmentContext context,
        CombatPolicy policy, AdaptiveProgressionOptions options, int targetDurability, DiagnosticEquipmentScoreContext? scores)
    {
        scores?.Validate(p, context);
        DiagnosticEquipmentScoreContext Scores() => scores ??= new DiagnosticEquipmentScoreContext(p, context);
        using var profileSpareRetention = DiagnosticProfiler.Measure(ProfileArea.SpareRetention);
        if (!DiagnosticEquipmentInvestmentHelper.IsUsable(p, previous)) return false;
        if (previous is Weapon oldWeapon && replacement is Weapon newWeapon)
        {
            if (!options.UseContextualBackupRetention && options.RetainUsableBackup) return true;
            var otherBackup = p.Inventory.Items.OfType<Weapon>().Where(w => !ReferenceEquals(w, oldWeapon) &&
                !ReferenceEquals(w, newWeapon) && Compatible(p, w)).Select(w => w.Durability).DefaultIfEmpty(0).Max();
            // Preserve the displaced weapon whenever its actual carried durability still matters.
            if ((long)newWeapon.Durability + otherBackup < targetDurability && oldWeapon.Durability > otherBackup) return true;
            return oldWeapon.Durability > options.RepairThreshold && Scores().GetWeaponScore(oldWeapon) >
                Scores().GetWeaponScore(newWeapon);
        }
        if (previous is Armor oldArmor && replacement is Armor newArmor)
        {
            var oldScore = Scores().GetArmorScore(oldArmor);
            var newScore = Scores().GetArmorScore(newArmor);
            return oldArmor.Durability > options.RepairThreshold && oldScore > newScore ||
                newArmor.Durability <= options.RepairThreshold && oldArmor.Durability > newArmor.Durability && oldScore >= newScore * MinimumSafeAlternativeScoreRatio;
        }
        return true;
    }

    public static decimal GetWeaponGoldReserve(Player p)
    {
        var weapon = GetEquippedWeapon(p);

        if (weapon == null || weapon.RequiredLevel >= p.Level)
            return 0M;

        return Math.Max(0M, weapon.GetEnchantmentPrice());
    }

    // Preserve the historical overload for other consumers; Adaptive uses the contextual overload.
    public static decimal GetWeaponGoldReserve(Player p, AdaptiveProgressionOptions options)
    {
        var weapon = GetEquippedWeapon(p);
        ArgumentNullException.ThrowIfNull(options);
        // EquipmentFocused compares investments together; a level-only reserve would bias that comparison.
        if (options.IsEquipmentFocused) return 0M;
        if (weapon == null || p.Level - weapon.RequiredLevel < options.WeaponReserveLevelLag) return 0M;
        // Reserve only for a materially lagging weapon, after readiness and supply purchases.
        return Math.Max(0M, weapon.GetEnchantmentPrice());
    }

}