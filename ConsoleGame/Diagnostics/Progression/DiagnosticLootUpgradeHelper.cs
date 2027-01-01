using ConsoleGame.Diagnostics.Models;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Progression;

public static class DiagnosticLootUpgradeHelper
{
    // The real endurance player owns the newly looted items at this point. Use the
    // same whole-loadout selection as merchant/combat, not synthetic template scores.
    public static void ApplyContextualLootUpgrades(Player player, CombatEnduranceStats stats,
        CombatPolicy policy, int repairThreshold, EquipmentInvestmentContext context)
    {
        using var profileLootUpgrade = DiagnosticProfiler.Measure(ProfileArea.LootUpgrade);
        ArgumentNullException.ThrowIfNull(context);
        // Loot has already mutated the inventory. Use a fresh scoring context, never the combat cache.
        var scores = new DiagnosticEquipmentScoreContext(player, context);
        EquipBest(player, stats, policy, repairThreshold, context, scores, recordUpgrades: true);
    }

    public static void EvaluateWeapon(IEnumerable<Weapon> templates, IEnumerable<Weapon> loot,
        DamageType type, int level, bool highest, System.Random random, LootUpgradeStats stats)
    {
        var compatible = templates.Where(w => Compatible(w, type));
        var template = PickItem(compatible, random, highest);
        var owned = template == null ? null : GenerateWeapon(template);

        var candidates = loot.Where(w => Compatible(w, type) && w.RequiredLevel <= level && w.Durability > 0).ToList();

        stats.Add(
            owned != null,
            candidates.Count > 0,
            owned != null && candidates.Any(w => w.RequiredLevel > owned.RequiredLevel),
            owned != null && candidates.Any(w => GetWeaponScore(w) > GetWeaponScore(owned)));
    }

    public static void EvaluateArmor(IEnumerable<Armor> templates, IEnumerable<Armor> loot,
        ArmorType slot, int level, bool highest, System.Random random, LootUpgradeStats stats)
    {
        var compatible = templates.Where(a => a.ArmorType == slot);
        var template = PickItem(compatible, random, highest);
        var owned = template == null ? null : GenerateArmor(template);

        var candidates = loot.Where(a => a.ArmorType == slot && a.RequiredLevel <= level && a.Durability > 0).ToList();

        stats.Add(
            owned != null,
            candidates.Count > 0,
            owned != null && candidates.Any(a => a.RequiredLevel > owned.RequiredLevel),
            owned != null && candidates.Any(a => GetArmorScore(a) > GetArmorScore(owned)));
    }
}