using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Progression;

public static class DiagnosticConsumableHelper
{
    public static int Missing(int capacity, int percentage, int minimumRemaining)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);

        if (percentage is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(percentage));

        ArgumentOutOfRangeException.ThrowIfNegative(minimumRemaining);

        return Math.Clamp(
            (int)Math.Ceiling(capacity * (percentage / 100M)),
            0, Math.Max(0, capacity - minimumRemaining));
    }

    public static long PotentialPower(Consumable consumable)
    {
        ArgumentNullException.ThrowIfNull(consumable);

        return (long)consumable.Power * consumable.Durability;
    }

    public static decimal PricePerCharge(Consumable consumable)
    {
        ArgumentNullException.ThrowIfNull(consumable);

        if (consumable.Durability <= 0)
            throw new InvalidOperationException("Consumable has no remaining charges.");

        return consumable.GetBuyPrice() / consumable.Durability;
    }

    public static ConsumableUseResult RestoreHealth(Player player, Consumable consumable)
    {
        ArgumentNullException.ThrowIfNull(player);
        ValidateConsumable(consumable, ConsumableType.Health);

        var capacity = player.MaxHealth;
        var before = player.CurrentHealth;
        var charges = consumable.Durability;
        var power = consumable.Power;

        var healing = HealingCalculator.CalculateHealing(power, player.ActiveEffectManager.GetHealingReduction(), before, capacity);

        consumable.UseOn(player);

        var result = new ConsumableUseResult(capacity, before, player.CurrentHealth, power,
            charges - consumable.Durability, healing.PreventedByEffects)
        {
            Overhealing = healing.Overhealing,
            RoundingAdjustment = healing.RoundingAdjustment
        };

        result.Validate();

        if (result.Restored != healing.Restored)
            throw new InvalidOperationException("Actual consumable healing does not match the healing calculation.");

        return result;
    }

    public static ConsumableUseResult RestoreResource(Player player, Consumable consumable)
    {
        ArgumentNullException.ThrowIfNull(player);
        ValidateConsumable(consumable, ConsumableType.Resource);

        var capacity = player.Archetype.MaxResource;
        var before = player.Archetype.CurrentResource;
        var charges = consumable.Durability;
        var power = consumable.Power;

        consumable.UseOn(player);

        return CreateResult(capacity, before, player.Archetype.CurrentResource, power, charges - consumable.Durability);
    }

    public static ConsumableUseResult RestoreDurability(Item item, Consumable consumable)
    {
        ArgumentNullException.ThrowIfNull(item);
        ValidateConsumable(consumable, ConsumableType.Durability);

        if (item is not (Weapon or Armor))
            throw new ArgumentException("Expected a weapon or armor.", nameof(item));

        var before = item.Durability;
        var charges = consumable.Durability;
        var power = consumable.Power;

        consumable.UseOn(item);

        return CreateResult(Item.MAX_DURABILITY, before, item.Durability, power, charges - consumable.Durability);
    }

    private static ConsumableUseResult CreateResult(int capacity, int before, int after, int power, int chargesConsumed)
    {
        var result = new ConsumableUseResult(capacity, before, after, power, chargesConsumed);

        result.Validate();

        return result;
    }

    public static void ValidateConsumable(Consumable consumable, ConsumableType expectedType)
    {
        ArgumentNullException.ThrowIfNull(consumable);

        if (consumable.ConsumableType != expectedType)
            throw new ArgumentException($"Expected a {expectedType} consumable.", nameof(consumable));

        if (consumable.Durability <= 0)
            throw new InvalidOperationException("Consumable has no remaining charges.");

        if (consumable.Power < 0)
            throw new InvalidOperationException("Consumable has negative power.");
    }
    
    public static ConsumableUseResult RestoreHealth(Player player, Consumable consumable, CombatEnduranceStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);

        var result = RestoreHealth(player, consumable);

        stats.RecordConsumableHealing(
            result.ChargesConsumed,
            result.Restored,
            result.RequestedPower,
            result.PowerPreventedByEffects,
            result.ExcessPower,
            result.RoundingAdjustment);

        return result;
    }
    
    public static ConsumableUseResult RestoreResource(Player player, Consumable consumable, CombatEnduranceStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);

        var result = RestoreResource(player, consumable);
        var wasted = GetIntegralWaste(result);

        checked
        {
            stats.ResourceUses += result.ChargesConsumed;
            stats.ResourceRestored += result.Restored;
            stats.ResourcePowerWasted += wasted;
        }

        return result;
    }

    public static ConsumableUseResult RestoreDurability(Item item, Consumable consumable, CombatEnduranceStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);

        var result = RestoreDurability(item, consumable);
        var wasted = GetIntegralWaste(result);

        checked
        {
            stats.RepairUses += result.ChargesConsumed;
            stats.DurabilityRestored += result.Restored;
            stats.RepairPowerWasted += wasted;
        }

        return result;
    }
    
    public static List<Consumable> GetHealthSupplies(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        return
        [
            .. player.Inventory.Items.OfType<Consumable>()
                .Where(c => c.ConsumableType == ConsumableType.Health && c.Power > 0 && c.Durability > 0)
        ];
    }
    
    public static int EffectiveHealingPower(Player player, Consumable consumable)
    {
        ArgumentNullException.ThrowIfNull(player);
        ValidateConsumable(consumable, ConsumableType.Health);

        var healing = HealingCalculator.CalculateHealing(consumable.Power, player.ActiveEffectManager.GetHealingReduction(), 0, player.MaxHealth);

        return healing.Restored;
    }
    
    public static HealthSupplySnapshot GetHealthSupplySnapshot(Player player)
    {
        return DiagnosticHealthSupplyHelper.GetHealthSupplySnapshot(player);
    }
    
    public static List<Consumable> GetRepairSupplies(Player player)
    {
        return DiagnosticRepairSupplyHelper.GetRepairSupplies(player);
    }

    public static int EffectiveRepairPower(Item item, Consumable consumable)
    {
        return DiagnosticRepairSupplyHelper.EffectiveRepairPower(item, consumable);
    }

    public static RepairSupplySnapshot GetRepairSupplySnapshot(Player player, int repairThreshold = DiagnosticRepairSupplyHelper.DefaultRepairThreshold)
    {
        return DiagnosticRepairSupplyHelper.GetRepairSupplySnapshot(player, repairThreshold);
    }

    public static int GetConsumableCapacity(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        return (int)Math.Floor(Math.Max(3M, player.Inventory.Capacity * 0.10M));
    }
    
    public static int GetConsumableItemCount(Player player, ConsumableType type)
    {
        ArgumentNullException.ThrowIfNull(player);

        return player.Inventory.Items.OfType<Consumable>().Count(c => c.ConsumableType == type);
    }

    public static bool HasConsumableCapacity(Player player, ConsumableType type)
    {
        return GetConsumableItemCount(player, type) < GetConsumableCapacity(player);
    }
    
    private static long GetIntegralWaste(ConsumableUseResult result)
    {
        if (result.WastedPower < 0M || result.WastedPower != decimal.Truncate(result.WastedPower))
            throw new InvalidOperationException("Expected a nonnegative integral restoration waste quantity.");

        return checked((long)result.WastedPower);
    }
}