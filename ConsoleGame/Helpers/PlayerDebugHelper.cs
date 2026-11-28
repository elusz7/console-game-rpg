
using System.Diagnostics;
using System.Globalization;
using System.Text;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;

namespace ConsoleGame.Helpers;

public static class PlayerDebugHelper
{
    [Conditional("DEBUG")]
    public static void DumpPlayer(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        var sb = new StringBuilder();
        var inventory = player.Inventory;

        sb.AppendLine();
        sb.AppendLine("========== PLAYER DEBUG ==========");
        sb.AppendLine($"Player: {player.Name} (ID: {player.Id})");
        sb.AppendLine($"Level: {player.Level}");
        sb.AppendLine($"Health: {player.CurrentHealth}/{player.MaxHealth}");
        sb.AppendLine($"Archetype: {player.Archetype.Name}");
        sb.AppendLine($"Resource: {player.Archetype.CurrentResource}/{player.Archetype.MaxResource}");
        sb.AppendLine($"Current Room: {player.CurrentRoom?.Name ?? "None"}");
        sb.AppendLine();

        sb.AppendLine("========== INVENTORY ==========");
        sb.AppendLine($"Inventory ID: {inventory.Id}");
        sb.AppendLine($"Gold: {inventory.Gold}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Capacity: {inventory.Capacity}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Carrying Weight: {inventory.GetCarryingWeight()}");
        sb.AppendLine();

        sb.AppendLine("---------- ITEMS ----------");
        foreach (var item in inventory.Items)
        {
            var equipped = item is Weapon w && w.IsEquipped()
                           || item is Armor a && a.IsEquipped();

            sb.AppendLine(CultureInfo.InvariantCulture, $"[{item.Id}] {item.Name} | " +
                                                        $"Type: {item.ItemType} | " +
                                                        $"Value: {item.Value} | " +
                                                        $"Weight: {item.Weight} | " +
                                                        $"Equipped: {equipped}");

            if (item is Weapon { EquippedRune: not null } weapon)
            {
                sb.AppendLine(
                    $"    Weapon Rune: {weapon.EquippedRune.InventoryRune.Rune.Name} " +
                    $"(Tier {weapon.EquippedRune.Tier})");
            }

            if (item is Armor { EquippedRune: not null } armor)
            {
                sb.AppendLine(
                    $"    Armor Rune: {armor.EquippedRune.InventoryRune.Rune.Name} " +
                    $"(Tier {armor.EquippedRune.Tier})");
            }
        }

        sb.AppendLine();
        sb.AppendLine("---------- RUNES ----------");

        foreach (var rune in inventory.Runes)
        {
            sb.AppendLine(
                $"[{rune.RuneId}] {rune.Rune.Name} | " +
                $"Tier: {rune.Tier} | " +
                $"Rarity: {rune.Rune.Rarity} | " +
                $"Element: {rune.Rune.Element} | " +
                $"Quantity: {rune.Quantity} | " +
                $"Equipped: {rune.EquippedRunes.Count} | " +
                $"Available: {rune.GetNumberOfUnequippedCopies()}");
        }

        sb.AppendLine();
        sb.AppendLine("---------- INGREDIENTS ----------");

        foreach (var ingredient in inventory.Ingredients)
        {
            sb.AppendLine(
                $"[{ingredient.IngredientId}] {ingredient.Ingredient.Name} | " +
                $"Type: {ingredient.Ingredient.ComponentType} | " +
                $"Rarity: {ingredient.Ingredient.EssenceRarity?.ToString() ?? "N/A"} | " +
                $"Quantity: {ingredient.Quantity}");
        }

        sb.AppendLine();
        sb.AppendLine("---------- EQUIPPED ITEMS ----------");

        foreach (var equipment in player.Equipment)
        {
            if (equipment is Item item)
                sb.AppendLine($"[{item.Id}] {item.Name}");
        }

        sb.AppendLine("==================================");

        Debug.WriteLine(sb.ToString());
    }
}
