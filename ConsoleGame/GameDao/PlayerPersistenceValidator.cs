using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.GameDao;

/// <summary>
/// Validates a complete runtime checkpoint without attaching or mutating it.
/// Missing navigation references on otherwise valid scalar-key records are allowed;
/// contradictory references and duplicate identities are not.
/// </summary>
internal static class PlayerPersistenceValidator
{
    public static void ValidateBalances(Inventory inventory)
    {
        if (inventory.Gold < 0 || inventory.Capacity < 0)
            throw new InventoryException("Inventory gold and capacity cannot be negative.");
    }

    public static void Validate(Player player)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(player.Level);

        var inventory = player.Inventory ?? throw new InventoryException("A player must have an inventory.");
        ValidateBalances(inventory);

        if (inventory.Items == null || inventory.Runes == null || inventory.Ingredients == null)
            throw new InventoryException("The checkpoint must include all inventory collections.");

        if (inventory.Id < 0 || (player.Id == 0 && inventory.Id != 0) ||
            (inventory.PlayerId != 0 && inventory.PlayerId != player.Id) ||
            (inventory.Player != null && !ReferenceEquals(inventory.Player, player)))
            throw new InventoryException("Inventory ownership does not match the player.");

        var items = new HashSet<Item>(ReferenceEqualityComparer.Instance);
        var itemIds = new HashSet<int>();
        var equippedArmorSlots = new HashSet<ArmorType>();
        var equippedWeapon = false;

        foreach (var item in inventory.Items)
        {
            if (item == null || !items.Add(item) || item.Id < 0 ||
                (item.Id > 0 && !itemIds.Add(item.Id)) || (player.Id == 0 && item.Id != 0))
                throw new InventoryException("The inventory contains an invalid or duplicate item identity.");

            if (item.MonsterId.HasValue || item.Monster != null ||
                !MatchesInventory(item.InventoryId.GetValueOrDefault(), item.Inventory, inventory))
                throw new InventoryException("An item belongs to a different owner.");

            if (item.Weight < 0)
                throw new InventoryException("Item weight cannot be negative.");

            // Equipment flags are persisted; the runtime Equipment list is rebuilt on load.
            if (item is Weapon weapon && weapon.IsEquipped())
            {
                if (equippedWeapon)
                    throw new InventoryException("Only one weapon may be equipped.");
                equippedWeapon = true;
            }
            if (item is Armor armor && armor.IsEquipped() && !equippedArmorSlots.Add(armor.ArmorType))
                throw new InventoryException("Only one piece of armor may be equipped in each slot.");
        }

        var ingredientIds = new HashSet<int>();

        foreach (var stack in inventory.Ingredients)
        {
            if (stack == null || stack.IngredientId <= 0 || stack.Quantity < 0 ||
                !ingredientIds.Add(stack.IngredientId) ||
                !MatchesInventory(stack.InventoryId, stack.Inventory, inventory) ||
                (stack.Ingredient != null && stack.Ingredient.Id != stack.IngredientId))
                throw new InventoryException("The inventory contains an invalid or duplicate ingredient stack.");
        }

        var runeKeys = new HashSet<(int RuneId, int Tier)>();
        var attachments = new HashSet<EquippedRune>(ReferenceEqualityComparer.Instance);
        var attachmentIds = new HashSet<int>();

        foreach (var stack in inventory.Runes)
        {
            if (stack == null || stack.RuneId <= 0 || stack.Tier is < 1 or > 3 || stack.Quantity < 0 ||
                !runeKeys.Add((stack.RuneId, stack.Tier)) ||
                !MatchesInventory(stack.InventoryId, stack.Inventory, inventory) ||
                (stack.Rune != null && stack.Rune.Id != stack.RuneId))
                throw new InventoryException("The inventory contains an invalid or duplicate rune stack.");

            if (stack.EquippedRunes == null)
                throw new InventoryException("The checkpoint must include equipped rune collections.");

            if (stack.Quantity < stack.EquippedRunes.Count)
                throw new InventoryException("Rune quantity cannot be below its equipped copy count.");

            foreach (var attachment in stack.EquippedRunes)
            {
                if (attachment == null || !attachments.Add(attachment) || attachment.Id < 0 ||
                    (attachment.Id > 0 && !attachmentIds.Add(attachment.Id)) ||
                    (player.Id == 0 && attachment.Id != 0) ||
                    !ReferenceEquals(attachment.InventoryRune, stack) ||
                    (attachment.InventoryId != 0 && attachment.InventoryId != inventory.Id) ||
                    attachment.RuneId != stack.RuneId || attachment.Tier != stack.Tier)
                    throw new InventoryException("An equipped rune has an invalid stack identity.");

                // The owner navigation is needed for unsaved equipment; positive scalar IDs
                // must agree when present. A new runtime attachment can have a null owner FK.
                Item owner;
                if (attachment.Weapon != null && attachment.Armor == null && !attachment.ArmorId.HasValue &&
                    stack.Rune is WeaponRune && (!attachment.WeaponId.HasValue || attachment.WeaponId == attachment.Weapon.Id))
                    owner = attachment.Weapon;
                else if (attachment.Armor != null && attachment.Weapon == null && !attachment.WeaponId.HasValue &&
                         stack.Rune is ArmorRune && (!attachment.ArmorId.HasValue || attachment.ArmorId == attachment.Armor.Id))
                    owner = attachment.Armor;
                else
                    throw new InventoryException("An equipped rune must have exactly one compatible equipment owner.");

                if (!items.Contains(owner) || owner is not IEquippable equipment ||
                    !ReferenceEquals(equipment.EquippedRune, attachment))
                    throw new InventoryException("An equipped rune is not attached to equipment in this inventory.");
            }
        }

        foreach (var equipment in inventory.Items.OfType<IEquippable>())
        {
            if (equipment.EquippedRune is { } attachment &&
                (!attachments.Contains(attachment) ||
                 (equipment is Weapon && !ReferenceEquals(attachment.Weapon, equipment)) ||
                 (equipment is Armor && !ReferenceEquals(attachment.Armor, equipment))))
                throw new InventoryException("Equipment refers to a rune that is absent from its inventory stack.");
        }
    }

    private static bool MatchesInventory(int inventoryId, Inventory? navigation, Inventory owner) =>
        (inventoryId == 0 || inventoryId == owner.Id) &&
        (navigation == null || ReferenceEquals(navigation, owner));
}
