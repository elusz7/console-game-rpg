using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Rules;

/// <summary>
/// Pure definition and administrative persistence rules for items.
/// These rules do not query the database, modify item state, calculate prices,
/// enforce inventory capacity, or authorize changes to an existing row.
/// </summary>
public static class ItemDefinitionRules
{
    public const decimal MaximumStoredDecimal = 9999999999999999.99M;

    #region Factory and Identity

    /// <summary>Creates an unowned custom draft. The caller supplies its definition values.</summary>
    public static Item Create(ItemType type)
    {
        Item item = type switch
        {
            ItemType.Weapon => new Weapon(),
            ItemType.Armor => new Armor(),
            ItemType.Valuable => new Valuable(),
            ItemType.Consumable => new Consumable(),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported item type.")
        };

        item.ItemType = GetDiscriminator(item);
        item.IsCore = false;
        return item;
    }

    // The base Item is mapped in GameContext, but is not an administrative creation option.
    // Derived type patterns also recognize subclasses such as EF proxies.
    public static ItemType GetItemType(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return item switch
        {
            Weapon => ItemType.Weapon,
            Armor => ItemType.Armor,
            Valuable => ItemType.Valuable,
            Consumable => ItemType.Consumable,
            _ => throw new InvalidOperationException("Unsupported administrative item type.")
        };
    }

    public static string GetDiscriminator(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return item switch
        {
            Weapon => nameof(Weapon),
            Armor => nameof(Armor),
            Valuable => nameof(Valuable),
            Consumable => nameof(Consumable),
            _ when item.GetType() == typeof(Item) => nameof(Item),
            _ => throw new InvalidOperationException("Unsupported concrete item type.")
        };
    }

    /// <summary>
    /// An unset discriminator is allowed only on a new entity when explicitly requested.
    /// A populated but incorrect discriminator is never accepted.
    /// </summary>
    public static string? GetIdentityError(Item item, bool allowUnsetDiscriminator = false)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.Id < 0)
            return "Item ID cannot be negative.";

        string discriminator;
        try
        {
            discriminator = GetDiscriminator(item);
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }

        if (allowUnsetDiscriminator && item.Id == 0 && string.IsNullOrEmpty(item.ItemType))
            return null;

        return string.Equals(item.ItemType, discriminator, StringComparison.Ordinal)
            ? null
            : "The item discriminator does not match its concrete class.";
    }

    #endregion

    #region Numeric Limits

    public static decimal RoundStoredDecimal(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static bool IsValidStoredDecimal(decimal value) =>
        value >= 0M && value <= MaximumStoredDecimal && value == RoundStoredDecimal(value);

    /// <summary>
    /// Safe upper bounds for the existing CalculateStatsByLevel formulas.
    /// These are arithmetic limits, not campaign/adventure level caps or a
    /// guarantee that every other gameplay formula accepts the same level.
    /// </summary>
    public static int GetMaximumGeneratedLevel(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return item switch
        {
            Weapon => int.MaxValue / 9,
            Armor => (int.MaxValue - 1) / 8,
            Consumable => int.MaxValue / 5,
            Valuable => int.MaxValue,
            _ when item.GetType() == typeof(Item) => int.MaxValue,
            _ => throw new InvalidOperationException("Unsupported concrete item type.")
        };
    }

    /// <summary>Conservative bound used before Valuable.CalculateLevelByStats.</summary>
    public static decimal GetMaximumValuableValueForLevelInference() =>
        Math.Min(MaximumStoredDecimal, Valuable.CalculateMinimumValue(int.MaxValue));

    public static string? GetGenerationError(Item item, int level)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (level < 1 || level > GetMaximumGeneratedLevel(item))
            return "Required level is outside the safe range for stat generation.";

        return item switch
        {
            Weapon weapon when !Enum.IsDefined(weapon.DamageType) => "Invalid weapon damage type.",
            Armor armor when !Enum.IsDefined(armor.ArmorType) => "Invalid armor type.",
            Consumable consumable when !Enum.IsDefined(consumable.ConsumableType) => "Invalid consumable type.",
            _ => null
        };
    }

    #endregion

    #region Definition Validation

    /// <summary>
    /// Validates administrative scalar values. Zero durability, zero power,
    /// zero weight and zero value remain valid to preserve existing items
    /// and deliberate custom test definitions. Does not inspect ownership.
    /// </summary>
    public static string? GetDefinitionError(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (string.IsNullOrWhiteSpace(item.Name))
            return "Item name cannot be empty.";

        if (string.IsNullOrWhiteSpace(item.Description))
            return "Item description cannot be empty.";

        if (item.RequiredLevel < 1)
            return "Required level must be at least 1.";

        if (item.Durability < 0 || item.Durability > Item.MAX_DURABILITY)
            return $"Durability must be between 0 and {Item.MAX_DURABILITY}.";

        if (!IsValidStoredDecimal(item.Weight))
            return "Weight must be nonnegative and fit the database column with at most two decimal places.";

        if (!IsValidStoredDecimal(item.Value))
            return "Value must be nonnegative and fit the database column with at most two decimal places.";

        return item switch
        {
            Weapon weapon when weapon.AttackPower < 0 => "Weapon attack power cannot be negative.",
            Weapon weapon when !Enum.IsDefined(weapon.DamageType) => "Invalid weapon damage type.",

            Armor armor when armor.DefensePower < 0 || armor.Resistance < 0 => "Armor defense and resistance cannot be negative.",
            // Reforge uses checked(total + 1), so the sum must leave room for one.
            Armor armor when (long)armor.DefensePower + armor.Resistance >= int.MaxValue => "Combined armor statistics exceed the safe range.",
            Armor armor when !Enum.IsDefined(armor.ArmorType) => "Invalid armor type.",

            Consumable consumable when consumable.Power < 0 => "Consumable power cannot be negative.",
            Consumable consumable when !Enum.IsDefined(consumable.ConsumableType) => "Invalid consumable type.",
            _ => null
        };
    }

    #endregion

    #region Ownership Validation

    public static bool HasOwner(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.InventoryId.HasValue || item.Inventory != null ||
               item.MonsterId.HasValue || item.Monster != null;
    }

    /// <summary>
    /// Validates local ownership identity only. An unloaded navigation is valid
    /// with a positive foreign key. A new owner graph is allowed only when
    /// explicitly requested for a new item and the owner navigation is present.
    /// The DAO must verify the actual persisted owner and its invariants.
    /// </summary>
    public static string? GetOwnershipError(Item item, bool allowNewOwner = false)
    {
        ArgumentNullException.ThrowIfNull(item);

        bool hasInventory = item.InventoryId.HasValue || item.Inventory != null;
        bool hasMonster = item.MonsterId.HasValue || item.Monster != null;

        if (hasInventory && hasMonster)
            return "An item cannot belong to both an inventory and a monster.";

        bool allowUnsaved = allowNewOwner && item.Id == 0;

        if (hasInventory)
        {
            if (item.InventoryId is < 0 || item.Inventory?.Id is < 0)
                return "Invalid inventory owner ID.";

            if (item.Inventory is { } inventory)
            {
                if (item.InventoryId.HasValue && item.InventoryId.Value != inventory.Id)
                    return "The inventory reference does not match the item owner ID.";

                if (inventory.Id == 0 && !allowUnsaved)
                    return "The inventory owner must be persisted.";
            }
            else if (item.InventoryId is null or <= 0)
                return "A persisted inventory owner ID is required.";
        }

        if (hasMonster)
        {
            if (item.MonsterId is < 0 || item.Monster?.Id is < 0)
                return "Invalid monster owner ID.";

            if (item.Monster is { } monster)
            {
                if (item.MonsterId.HasValue && item.MonsterId.Value != monster.Id)
                    return "The monster reference does not match the item owner ID.";

                if (monster.Id == 0 && !allowUnsaved)
                    return "The monster owner must be persisted.";
            }
            else if (item.MonsterId is null or <= 0)
                return "A persisted monster owner ID is required.";
        }

        return null;
    }

    #endregion

    #region Validation Entry Points

    /// <summary>
    /// Entry point for administrative persistence, not the complete runtime
    /// checkpoint validator. Does not prohibit seeded core items, existing
    /// owners, equipment flags or broken equipment. Those require contextual
    /// authorization and state-transition checks in the DAO.
    /// </summary>
    public static string? GetPersistenceError(Item item, bool allowUnsetDiscriminator = false, bool allowNewOwner = false) =>
        GetIdentityError(item, allowUnsetDiscriminator) ??
        GetDefinitionError(item) ??
        GetOwnershipError(item, allowNewOwner);

    public static void ValidateForPersistence(Item item, bool allowUnsetDiscriminator = false, bool allowNewOwner = false) =>
        ThrowIfError(GetPersistenceError(item, allowUnsetDiscriminator, allowNewOwner));

    /// <summary>
    /// Administrative creation requires a new custom, unowned, unequipped,
    /// uncursed and unattached item. The optional usability check allows the
    /// standard creation flow to reject zero durability without prohibiting
    /// explicitly customized broken test items or valid persisted gameplay state.
    /// </summary>
    public static string? GetCreationError(Item item, bool requireUsable = false)
    {
        ArgumentNullException.ThrowIfNull(item);

        var error = GetPersistenceError(item);
        if (error != null)
            return error;

        if (item.GetType() == typeof(Item))
            return "Administrative creation requires a supported concrete item category.";

        if (item.Id != 0)
            return "Item creation requires a new item.";

        if (item.IsCore)
            return "Administrative creation cannot create core items.";

        if (HasOwner(item))
            return "A newly created custom item must be unowned.";

        if (item is IEquippable equipment && (equipment.IsEquipped() || equipment.EquippedRune != null))
            return "A newly created custom item cannot be equipped or have an attached rune.";

        if (item is ICursable cursable && cursable.IsCursed())
            return "A newly created custom item cannot be cursed.";

        if (requireUsable && item is not Valuable && item.Durability == 0)
            return "A usable newly created item requires positive durability.";

        return null;
    }

    public static void ValidateForCreation(Item item, bool requireUsable = false) =>
        ThrowIfError(GetCreationError(item, requireUsable));

    private static void ThrowIfError(string? error)
    {
        if (error != null)
            throw new InvalidOperationException(error);
    }

    #endregion
}