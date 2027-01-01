using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticItemHelper;

namespace ConsoleGame.Diagnostics.Sampling;

public static class DiagnosticDurabilityHelper
{
    public static Item CopyEquipment(Item item) => item switch
    {
        Weapon w => CopyWeapon(w), Armor a => CopyArmor(a), _ => throw new ArgumentException("Expected equipment.", nameof(item))
    };

    // Fixed profile calls production Use and UseOn via the shared restoration helper.
    // Scaled capacities deliberately model the same one-point wear and capped repair, without changing production.
    public static MaintenanceResult Simulate(Item source, Consumable repair, DurabilityProfile profile, DurabilityRepairPolicy policy, int demand, int? chargeLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(demand);
        if (chargeLimit is < 0 || repair.Power <= 0 || repair.Durability <= 0) throw new ArgumentException("Invalid repair supply.");
        var capacity = DurabilityProfiles.Capacity(source, profile);
        var threshold = DurabilityProfiles.Threshold(policy, capacity);
        var fixedCapacity = profile == DurabilityProfile.Fixed;
        var item = CopyEquipment(source);
        item.Durability = capacity;
        var chargePrice = repair.GetBuyPrice() / repair.Durability;
        int breaks = 0, charges = 0, first = 0, critical = 0;
        long raw = 0, restored = 0;
        decimal repairCost = 0, replacements = 0, salvage = 0;
        for (var step = 1; step <= demand; step++)
        {
            if (item.Durability <= 10) critical++;
            // One optional repair before each wear event, mirroring one supply action before an attack.
            if (policy != DurabilityRepairPolicy.None && item.Durability <= threshold && item.Durability < capacity && (!chargeLimit.HasValue || charges < chargeLimit.Value))
            {
                var before = item.Durability;
                if (fixedCapacity)
                    RestoreDurability(item, CopyConsumable(repair));
                else
                    item.Durability = (int)Math.Min(capacity, (long)before + repair.Power);
                raw += repair.Power; restored += item.Durability - before; charges++; repairCost += chargePrice;
            }
            var previous = item.Durability;
            if (fixedCapacity)
            {
                try { item.Use(); }
                catch (ItemDurabilityException) when (previous == 1 && item.Durability == 0) { }
            }
            else item.Durability--;
            if (item.Durability != previous - 1) throw new InvalidOperationException("Unexpected equipment wear.");
            if (item.Durability != 0) continue;
            breaks++; if (first == 0) first = step;
            // Identical replacement, immediate even at the final event; no availability or affordability constraint.
            salvage += item.GetSellPrice(); replacements += source.GetBuyPrice();
            item = CopyEquipment(source); item.Durability = capacity;
        }
        var result = new MaintenanceResult(capacity, demand, item.Durability, breaks, charges, raw, restored, raw - restored, repairCost, replacements, salvage, first, critical);
        result.Validate(chargeLimit);
        return result;
    }

    public static void EvaluateUpgrade(Item source, bool reforge, LifecycleStats stats)
    {
        var item = CopyEquipment(source);
        var inventory = new Inventory { Capacity = 1000000M, Gold = 1000000M };
        inventory.AddItem(item);
        var oldGold = inventory.Gold; var oldLevel = item.RequiredLevel; var oldDur = item.Durability; var oldValue = item.Value;
        var oldAttack = (item as Weapon)?.AttackPower ?? 0; var oldDefense = (item as Armor)?.DefensePower ?? 0; var oldResistance = (item as Armor)?.Resistance ?? 0;
        var price = reforge ? ((Armor)item).GetReforgePrice() : ((IEnchantable)item).GetEnchantmentPrice();
        var success = true;
        try
        {
            if (reforge) ((Armor)item).Reforge();
            else ((IEnchantable)item).Enchant();
        }
        catch (ItemEnchantmentException) when (!reforge && oldGold - inventory.Gold == price) { success = false; }
        catch (ItemReforgeException) when (reforge && (oldGold - inventory.Gold == price || oldGold == inventory.Gold)) { success = false; }
        var cost = oldGold - inventory.Gold;
        var levelDelta = item.RequiredLevel - oldLevel; var durabilityDelta = item.Durability - oldDur;
        var defense = ((item as Armor)?.DefensePower ?? 0) - oldDefense; var resistance = ((item as Armor)?.Resistance ?? 0) - oldResistance;
        var power = ((item as Weapon)?.AttackPower ?? 0) - oldAttack + defense + resistance;
        if (durabilityDelta != 0 || (success && cost != price) || (!success && (levelDelta != 0 || power != 0 || defense != 0 || resistance != 0 || item.Value != oldValue)))
            throw new InvalidOperationException("Equipment upgrade state does not reconcile.");
        if (success && (reforge ? levelDelta != 0 || power != 0 || defense == 0 || item.Value != oldValue : levelDelta != 1 || power <= 0))
            throw new InvalidOperationException("Unexpected successful upgrade.");
        stats.Add(success, cost, levelDelta, power, defense, resistance, durabilityDelta, item.Value - oldValue);
    }
}
