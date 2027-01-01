using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Rules;

/// <summary>
/// Shared inventory eligibility and capacity checks. These methods never mutate
/// inventories, items, ownership, or balances. Callers must supply a fully loaded
/// inventory, including its items.
/// </summary>
public static class InventoryCapacityRules
{
    public static decimal GetCarryingWeight(Inventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        return inventory.Items.Where(i => i is Weapon or Armor).Sum(i => i.Weight);
    }

    public static int GetConsumableLimit(decimal capacity)
    {
        if (capacity < 0)
            throw new InventoryException("Inventory capacity cannot be negative.");

        // Preserve the existing per-type limit and avoid overflowing Int32.
        return (int)Math.Min(int.MaxValue, Math.Floor(Math.Max(3M, capacity * 0.10M)));
    }

    public static bool CanAddItem(Inventory inventory, Item item) =>
        GetAdditionError(inventory, item) == null;

    public static void ValidateAddition(Inventory inventory, Item item)
    {
        if (GetAdditionError(inventory, item) is { } error)
            throw error;
    }

    public static InventoryException? GetAdditionError(Inventory inventory, Item item)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(item);

        if (inventory.Capacity < 0)
            return new InventoryException("Inventory capacity cannot be negative.");

        if (item.Weight < 0)
            return new InventoryException("Item weight cannot be negative.");

        // New, unsaved items have ID zero. Distinct unsaved items remain eligible.
        if (inventory.Items.Any(i => ReferenceEquals(i, item) ||
            (item.Id > 0 && i.Id == item.Id)))
            return new DuplicateItemException($"You already have {item.Name} in your inventory.");

        // Foreign keys also represent ownership when navigations are not loaded.
        if (item.InventoryId.HasValue || item.Inventory != null ||
            item.MonsterId.HasValue || item.Monster != null)
            return new InventoryException($"You cannot add {item.Name} because it already belongs to another owner.");

        if (item is Consumable consumable)
        {
            if (!Enum.IsDefined(consumable.ConsumableType))
                return new InventoryException("Invalid consumable type.");

            int limit = GetConsumableLimit(inventory.Capacity);
            int count = inventory.Items.OfType<Consumable>().Count(c => c.ConsumableType == consumable.ConsumableType);

            return count >= limit
                ? new ConsumableCapacityException($"You cannot carry more than {limit} {consumable.ConsumableType} consumables.")
                : null;
        }

        if (item is Valuable)
            return null;

        // Preserve the existing base Item check, even though only equipment
        // contributes to GetCarryingWeight().
        return item.Weight > inventory.Capacity - GetCarryingWeight(inventory)
            ? new OverweightException($"You cannot add {item.Name} to your inventory. Will exceed carrying capacity.")
            : null;
    }

    /// <summary>
    /// Checks proposed administrative edits to an item already in the inventory.
    /// Existing capacity violations may be left unchanged or improved, but not
    /// introduced or made worse. The original item must be the loaded instance.
    /// </summary>
    public static InventoryException? GetItemEditError(Inventory inventory, Item item, decimal proposedWeight,
        ConsumableType? proposedConsumableType = null)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(item);

        if (!inventory.Items.Any(i => ReferenceEquals(i, item)))
            return new ItemNotFoundException("The item does not belong to this inventory.");

        if (inventory.Capacity < 0)
            return new InventoryException("Inventory capacity cannot be negative.");

        if (proposedWeight < 0)
            return new InventoryException("Item weight cannot be negative.");

        if (item is Consumable consumable)
        {
            var type = proposedConsumableType ?? consumable.ConsumableType;

            if (!Enum.IsDefined(type))
                return new InventoryException("Invalid consumable type.");

            if (type != consumable.ConsumableType)
            {
                int limit = GetConsumableLimit(inventory.Capacity);
                int count = inventory.Items.OfType<Consumable>().Count(c => c.ConsumableType == type);

                if (count >= limit)
                    return new ConsumableCapacityException($"You cannot carry more than {limit} {type} consumables.");
            }
        }
        else if (proposedConsumableType.HasValue)
        {
            return new InventoryException("Only consumables have a consumable type.");
        }

        // Only weapons and armor contribute to carrying weight. Reducing an
        // already overweight inventory is allowed, even if not yet under capacity.
        if ((item is Weapon or Armor) && proposedWeight > item.Weight)
        {
            // Calculate the weight of the other equipment without counting the
            // original item twice.
            decimal otherWeight = inventory.Items
                .Where(i => !ReferenceEquals(i, item) && (i is Weapon or Armor))
                .Sum(i => i.Weight);

            if (proposedWeight > inventory.Capacity - otherWeight)
                return new OverweightException("The proposed item weight would exceed the inventory's carrying capacity.");
        }

        return null;
    }

    public static void ValidateItemEdit(Inventory inventory, Item item, decimal proposedWeight,
        ConsumableType? proposedConsumableType = null)
    {
        if (GetItemEditError(inventory, item, proposedWeight, proposedConsumableType) is { } error)
            throw error;
    }

    /// <summary>
    /// Checks a proposed administrative capacity change. Capacity increases and
    /// unchanged values are allowed; reductions must not introduce or worsen an
    /// equipment or per-consumable-type capacity violation.
    /// </summary>
    public static InventoryException? GetCapacityChangeError(Inventory inventory, decimal proposedCapacity)
    {
        ArgumentNullException.ThrowIfNull(inventory);

        if (proposedCapacity < 0)
            return new InventoryException("Inventory capacity cannot be negative.");

        if (proposedCapacity >= inventory.Capacity)
            return null;

        if (GetCarryingWeight(inventory) > proposedCapacity)
            return new OverweightException("The proposed capacity is below the inventory's carrying weight.");

        int proposedLimit = GetConsumableLimit(proposedCapacity);
        int currentLimit = GetConsumableLimit(inventory.Capacity);

        if (proposedLimit < currentLimit)
        {
            foreach (var group in inventory.Items.OfType<Consumable>().GroupBy(c => c.ConsumableType))
            {
                if (group.Count() > proposedLimit)
                    return new ConsumableCapacityException($"The proposed capacity permits only {proposedLimit} {group.Key} consumables.");
            }
        }

        return null;
    }

    public static void ValidateCapacityChange(Inventory inventory, decimal proposedCapacity)
    {
        if (GetCapacityChangeError(inventory, proposedCapacity) is { } error)
            throw error;
    }
}