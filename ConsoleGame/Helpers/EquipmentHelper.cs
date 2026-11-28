using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Helpers;

public class EquipmentHelper(IInputManager inputManager, IOutputManager outputManager)
{
    private readonly IInputManager _inputManager = inputManager;
    private readonly IOutputManager _outputManager = outputManager;

    public void ManageEquipment(Player player)
    {
        while (true)
        {
            DisplayEquipment(player);

            _outputManager.WriteLine("1. Equip an item");
            _outputManager.WriteLine("2. Unequip an item");
            _outputManager.WriteLine("3. Use a consumable");
            _outputManager.WriteLine("4. Equip a rune");
            _outputManager.WriteLine("5. Exit");

            var choice = _inputManager.ReadInt("\tChoose an option: ", 5);

            switch (choice)
            {
                case 1:
                    EquipItem(player);
                    break;
                case 2:
                    UnequipItem(player);
                    break;
                case 3:
                    UseConsumable(player);
                    break;
                case 4:
                    EquipRune(player);
                    break;
                case 5:
                    _outputManager.WriteLine();
                    return; // Exit the equipment management
            }
        }
    }

    private void DisplayEquipment(Player player)
    {
        var equipment = player.Equipment.OfType<Item>().ToList(); //cast to item for easy output/display

        if (equipment.Count == 0)
        {
            _outputManager.WriteLine("\nNo items currently equipped.\n", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine(
            $"\nCurrent Equipment [{player.Inventory.GetCarryingWeight()}/{player.Inventory.Capacity}]",
            ConsoleColor.Yellow);
        foreach (var item in equipment)
        {
            _outputManager.WriteLine(ColorfulToStringHelper.ItemStatsString(item),
                ColorfulToStringHelper.GetItemColor(item));
        }

        _outputManager.WriteLine();
    }

    private void UnequipItem(Player player)
    {
        if (player.Equipment.Count == 0)
        {
            //_outputManager.WriteLine("\nNo items currently equipped.", ConsoleColor.Red);
            return;
        }

        var equippedItems = player.Equipment
            .OfType<Item>() //cast equipment to items
            .ToList();

        _outputManager.WriteLine();
        var unequippedItem = _inputManager.SelectItem("Select an item to unequip", equippedItems);

        if (unequippedItem != null)
        {
            player.Unequip(unequippedItem);
            OutputActionItems(player);
        }
    }

    public bool EquipItem(Player player, bool weaponsOnly = false)
    {
        var availableItems = player.Inventory.Items
            .Where(i => i is IEquippable e && !e.IsEquipped() && i.Durability > 0).ToList();

        if (weaponsOnly)
        {
            availableItems = [.. availableItems.Where(i => i is Weapon)];
        }

        if (availableItems.Count == 0)
        {
            _outputManager.WriteLine("\nNo items available for equipping.", ConsoleColor.Red);
            return false;
        }

        _outputManager.WriteLine();
        var selectedItem = _inputManager.SelectItem("Select an item to equip", availableItems);

        if (selectedItem == null)
        {
            return false;
        }

        try
        {
            player.Equip(selectedItem);
            OutputActionItems(player);
        }
        catch (EquipmentException ex)
        {
            _outputManager.WriteLine("\nAn error occurred while equipping the item!", ConsoleColor.Red);
            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);

            return false;
        }

        return true;
    }

    public bool UseConsumable(Player player)
    {
        var consumables = player.Inventory.Items.Where(i => i is Consumable).ToList();

        if (consumables.Count == 0)
        {
            _outputManager.WriteLine("No consumables available for use.", ConsoleColor.Red);
            return false;
        }

        _outputManager.WriteLine();
        var item = _inputManager.SelectItem("Select a consumable to use", consumables);

        if (item == null)
        {
            return false;
        }

        if (item is Consumable consumable)
        {
            
            try
            {
                switch (consumable.ConsumableType)
                {
                    case ConsumableType.Durability:
                    {
                        var items = player.Inventory.Items.Where(i => i is IEquippable).ToList();

                        if (items.Count == 0)
                        {
                            _outputManager.WriteLine($"\nNo items available to use {consumable.Name} on.", ConsoleColor.Red);

                            return false;
                        }

                        _outputManager.WriteLine();

                        var target = _inputManager.SelectItem("Select an item to increase durability", items);

                        if (target == null)
                            return false;

                        consumable.UseOn(target);
                        break;
                    }

                    default:
                        consumable.UseOn(player);
                        break;
                }
            }
            catch (Exception ex) when (
                ex is ItemDurabilityException
                    or InvalidTargetException)
            {
                _outputManager.WriteLine(
                    $"\nUnable to use {consumable.Name}.",
                    ConsoleColor.Red);

                _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
                return false;
            }
        }

        OutputActionItems(player);
        return true;
    }

    public void EquipRune(Player player)
    {
        var equippableItems = player.Inventory.Items.Where(i => i is IEquippable).ToList();

        if (equippableItems.Count == 0)
            return;
        
        var target = _inputManager.SelectItem("Select an item to give a rune", equippableItems);

        if (target == null)
            return;
        
        var compatibleRunes = player.Inventory.Runes
            .Where(ir => ir.GetNumberOfUnequippedCopies() > 0)
            .Where(ir => target switch
                {
                    Weapon => ir.Rune is WeaponRune,
                    Armor => ir.Rune is ArmorRune,
                    _ => false
                }).ToList();

        if (compatibleRunes.Count == 0)
        {
            _outputManager.WriteLine("You don't own any compatable runes.");
            return;
        }

        var runeToEquip = _inputManager.Selector(
            compatibleRunes,
            ir => ColorfulToStringHelper.RuneToString(ir, ir.GetNumberOfUnequippedCopies()),
        $"Select a rune to equip to {target.Name}: ",
            ir => ColorfulToStringHelper.GetRarityColor(ir.Rune.Rarity));

        if (runeToEquip == null)
            return;
        
        if (target is IEquippable e && e.RuneEquipped())
        {
            var confirm = _inputManager.ReadString(
                $"Replacing {e.EquippedRune!.InventoryRune.Rune.Name} with {runeToEquip.Rune.Name} on {target.Name} will permanently destroy the old rune. Continue? (y/n) ",
                ["y", "n"]);

            if (!confirm.Equals("y", StringComparison.OrdinalIgnoreCase))
                return;
        }

        try
        {
            player.EquipRune((IEquippable)target, runeToEquip);

            _outputManager.WriteLine($"\nSuccessfully equipped {runeToEquip.Rune.Name} on {target.Name}!", ConsoleColor.Green);
        }
        catch (Exception ex) when (
            ex is EquippedRuneException
                or InventoryException
                or EquipmentException
                or RuneNotFoundException)
        {
            _outputManager.WriteLine(
                "\nIt seems there was an issue equipping the rune.",
                ConsoleColor.Red);

            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
        }
    }

    private void OutputActionItems(Player player)
    {
        // SortedList auto-orders by key and avoids Dictionary's duplicate key issue
        var actions = new SortedList<long, string>();

        // Add player actions
        foreach (var kvp in player.ActionItems)
        {
            long key = kvp.Key;
            while (actions.ContainsKey(key)) key++; // Avoid duplicate keys
            actions.Add(key, kvp.Value);
        }

        // Output ordered actions
        _outputManager.WriteLine();
        foreach (var action in actions)
        {
            _outputManager.WriteLine(action.Value, ConsoleColor.Cyan);
        }
        
        _outputManager.Display();

        player.ClearActionItems();
    }
}