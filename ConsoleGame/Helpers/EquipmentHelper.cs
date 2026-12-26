using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Helpers;

public class EquipmentHelper(IInputManager inputManager, IOutputManager outputManager, ILogger<EquipmentHelper> logger)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly ILogger<EquipmentHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public void ManageEquipment(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        _logger.LogDebug("Player {PlayerName} opened equipment management. Equipped items: {EquippedItemCount}",
            player.Name, player.Equipment.Count);

        while (true)
        {
            DisplayEquipment(player);

            _outputManager.WriteLine("1. Equip an item");
            _outputManager.WriteLine("2. Unequip an item");
            _outputManager.WriteLine("3. Equip a rune");
            _outputManager.WriteLine("4. Exit");

            var choice = _inputManager.ReadInt("\tChoose an option: ", 4);

            _logger.LogTrace("Player {PlayerName} selected equipment management option {MenuOption}",
                player.Name, choice);

            switch (choice)
            {
                case 1:
                    EquipItem(player);
                    break;

                case 2:
                    UnequipItem(player);
                    break;

                case 3:
                    EquipRune(player);
                    break;

                case 4:
                    _outputManager.WriteLine();

                    _logger.LogDebug("Player {PlayerName} exited equipment management. Equipped items: {EquippedItemCount}",
                        player.Name, player.Equipment.Count);

                    return;
            }
        }
    }

    private void DisplayEquipment(Player player)
    {
        var equipment = player.Equipment.OfType<Item>().ToList(); //cast to item for easy output/display

        if (equipment.Count == 0)
        {
            _outputManager.WriteLine("\nNo items currently equipped.\n", ConsoleColor.Red);
        }
        else
        {
            _outputManager.WriteLine(
                $"\nCurrent Equipment [{player.Inventory.GetCarryingWeight()}/{player.Inventory.Capacity}]",
                ConsoleColor.Yellow);
            foreach (var item in equipment)
            {
                _outputManager.WriteLine(ColorfulToStringHelper.ItemStatsString(item),
                    ColorfulToStringHelper.GetItemColor(item));

                if (item is IEquippable equippable)
                {
                    if (equippable.EquippedRune is { } rune)
                    {
                        var runeDisplay = ColorfulToStringHelper.RuneToString(rune).TrimEnd();
                        _outputManager.WriteLine($"\tRune: {runeDisplay}",
                            ColorfulToStringHelper.GetRarityColor(rune.InventoryRune.Rune.Rarity));
                    }
                    else
                    {
                        _outputManager.WriteLine("\tRune: None");
                    }
                }
            }
        }

        DisplayAvailableRunes(player);
        _outputManager.WriteLine();
    }

    private void DisplayAvailableRunes(Player player)
    {
        _outputManager.WriteLine("\nAvailable Runes", ConsoleColor.Yellow);

        var availableRunes = player.Inventory.Runes
            .Where(rune => rune.GetNumberOfUnequippedCopies() > 0)
            .OrderBy(rune => ColorfulToStringHelper.RuneTypeString(rune.Rune))
            .ThenByDescending(rune => rune.Rune.Rarity)
            .ThenByDescending(rune => rune.Tier)
            .ThenBy(rune => rune.Rune.Element)
            .ToList();

        if (availableRunes.Count == 0)
        {
            _outputManager.WriteLine("No unequipped runes available.");
            return;
        }

        _outputManager.WriteLine(
            "Rune Name | Rarity | Tier | Type | Element | Effective Power | Available Quantity");
        foreach (var rune in availableRunes)
        {
            _outputManager.WriteLine(ColorfulToStringHelper.RuneTableRow(rune),
                ColorfulToStringHelper.GetRarityColor(rune.Rune.Rarity));
        }
    }

    private void UnequipItem(Player player)
    {
        if (player.Equipment.Count == 0)
        {
            _logger.LogDebug("Player {PlayerName} has no equipment available to unequip.",
                player.Name);

            return;
        }

        var equippedItems = player.Equipment.OfType<Item>().ToList();

        _logger.LogTrace("Evaluated items available for unequipping for player {PlayerName}. Available items: {AvailableItemCount}",
            player.Name, equippedItems.Count);

        _outputManager.WriteLine();

        var unequippedItem = _inputManager.SelectItem("Select an item to unequip", equippedItems);

        if (unequippedItem == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled item unequip selection.",
                player.Name);

            return;
        }

        player.Unequip(unequippedItem);

        _logger.LogDebug("Player {PlayerName} unequipped item {ItemName}. Item ID: {ItemId}, Remaining equipped items: {EquippedItemCount}",
            player.Name, unequippedItem.Name, unequippedItem.Id, player.Equipment.Count);

        OutputActionItems(player);
    }

    public bool EquipItem(Player player, bool weaponsOnly = false)
{
    ArgumentNullException.ThrowIfNull(player);

    var availableItems = player.Inventory.Items
        .Where(i => i is IEquippable e && !e.IsEquipped() && i.Durability > 0)
        .ToList();

    if (weaponsOnly)
    {
        availableItems = [.. availableItems.Where(i => i is Weapon)];
    }

    _logger.LogTrace("Evaluated items available for equipping for player {PlayerName}. Weapons only: {WeaponsOnly}, Available items: {AvailableItemCount}",
        player.Name, weaponsOnly, availableItems.Count);

    if (availableItems.Count == 0)
    {
        _logger.LogDebug("No items available for equipping for player {PlayerName}. Weapons only: {WeaponsOnly}",
            player.Name, weaponsOnly);

        _outputManager.WriteLine("\nNo items available for equipping.", ConsoleColor.Red);
        return false;
    }

    _outputManager.WriteLine();

    var selectedItem = _inputManager.SelectItem("Select an item to equip", availableItems);

    if (selectedItem == null)
    {
        _logger.LogTrace("Player {PlayerName} cancelled equipment selection.",
            player.Name);

        return false;
    }

    _logger.LogTrace("Player {PlayerName} selected item {ItemName} for equipping. Item ID: {ItemId}, Required level: {RequiredLevel}, Durability: {Durability}",
        player.Name, selectedItem.Name, selectedItem.Id, selectedItem.RequiredLevel, selectedItem.Durability);

    var replacedItem = GetReplacedEquipment(player, selectedItem);

    try
    {
        player.Equip(selectedItem);

        _logger.LogDebug("Player {PlayerName} equipped item {ItemName}. Item ID: {ItemId}, Durability: {Durability}, Equipped items: {EquippedItemCount}",
            player.Name, selectedItem.Name, selectedItem.Id, selectedItem.Durability, player.Equipment.Count);

        if (replacedItem != null)
        {
            _logger.LogDebug("Player {PlayerName} replaced equipped item {PreviousItemName} with {NewItemName}. Previous item ID: {PreviousItemId}, New item ID: {NewItemId}",
                player.Name, replacedItem.Name, selectedItem.Name, replacedItem.Id, selectedItem.Id);
        }

        OutputActionItems(player);
    }
    catch (EquipmentException ex)
    {
        _logger.LogDebug(ex, "Failed to equip item {ItemName} for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
            selectedItem.Name, player.Name, selectedItem.Id, ex.Message);

        _outputManager.WriteLine("\nAn error occurred while equipping the item!", ConsoleColor.Red);
        _outputManager.WriteLine(ex.Message, ConsoleColor.Red);

        return false;
    }

    return true;
}

    public void EquipRune(Player player)
{
    ArgumentNullException.ThrowIfNull(player);

    var equippableItems = player.Inventory.Items.Where(i => i is IEquippable).ToList();

    _logger.LogTrace("Evaluated equipment available for rune application for player {PlayerName}. Available items: {AvailableItemCount}",
        player.Name, equippableItems.Count);

    if (equippableItems.Count == 0)
    {
        _logger.LogDebug("No equipment available for rune application for player {PlayerName}.",
            player.Name);

        return;
    }

    var target = _inputManager.SelectItem("Select an item to give a rune", equippableItems);

    if (target == null)
    {
        _logger.LogTrace("Player {PlayerName} cancelled equipment selection for rune application.",
            player.Name);

        return;
    }

    var compatibleRunes = player.Inventory.Runes
        .Where(ir => ir.GetNumberOfUnequippedCopies() > 0)
        .Where(ir => target switch
        {
            Weapon => ir.Rune is WeaponRune,
            Armor => ir.Rune is ArmorRune,
            _ => false
        }).ToList();

    _logger.LogTrace("Evaluated compatible runes for player {PlayerName} and item {ItemName}. Compatible runes: {CompatibleRuneCount}",
        player.Name, target.Name, compatibleRunes.Count);

    if (compatibleRunes.Count == 0)
    {
        _logger.LogDebug("No compatible runes available for item {ItemName} for player {PlayerName}.",
            target.Name, player.Name);

        _outputManager.WriteLine("You don't own any compatible runes.");
        return;
    }

    var runeToEquip = _inputManager.Selector(
        compatibleRunes,
        ir => ColorfulToStringHelper.RuneToString(ir, ir.GetNumberOfUnequippedCopies()),
        $"Select a rune to equip to {target.Name}: ",
        ir => ColorfulToStringHelper.GetRarityColor(ir.Rune.Rarity));

    if (runeToEquip == null)
    {
        _logger.LogTrace("Player {PlayerName} cancelled rune selection for item {ItemName}.",
            player.Name, target.Name);

        return;
    }

    _logger.LogTrace("Player {PlayerName} selected rune {RuneName} for item {ItemName}. Rune ID: {RuneId}, Tier: {RuneTier}, Rarity: {RuneRarity}, Element: {RuneElement}",
        player.Name, runeToEquip.Rune.Name, target.Name, runeToEquip.RuneId,
        runeToEquip.Tier, runeToEquip.Rune.Rarity, runeToEquip.Rune.Element);

    var previousRune = (target as IEquippable)?.EquippedRune?.InventoryRune;

    if (target is IEquippable e && e.RuneEquipped())
    {
        var confirm = _inputManager.ReadString(
            $"Replacing {e.EquippedRune!.InventoryRune.Rune.Name} with {runeToEquip.Rune.Name} on {target.Name} will permanently destroy the old rune. Continue? (y/n) ",
            ["y", "n"]);

        var confirmed = confirm.Equals("y", StringComparison.OrdinalIgnoreCase);

        _logger.LogTrace("Player {PlayerName} responded to rune replacement confirmation for item {ItemName}. Previous rune: {PreviousRuneName}, New rune: {NewRuneName}, Confirmed: {IsConfirmed}",
            player.Name, target.Name, previousRune?.Rune.Name, runeToEquip.Rune.Name, confirmed);

        if (!confirmed)
            return;
    }

    var copiesBefore = runeToEquip.GetNumberOfUnequippedCopies();

    try
    {
        player.EquipRune((IEquippable)target, runeToEquip);

        _logger.LogDebug("Player {PlayerName} equipped rune {RuneName} on item {ItemName}. Rune ID: {RuneId}, Tier: {RuneTier}, Available copies before: {CopiesBefore}, Available copies after: {CopiesAfter}",
            player.Name, runeToEquip.Rune.Name, target.Name, runeToEquip.RuneId,
            runeToEquip.Tier, copiesBefore, runeToEquip.GetNumberOfUnequippedCopies());

        if (previousRune != null)
        {
            _logger.LogDebug("Player {PlayerName} replaced rune {PreviousRuneName} with {NewRuneName} on item {ItemName}. Previous rune ID: {PreviousRuneId}, Previous tier: {PreviousRuneTier}, New rune ID: {NewRuneId}, New tier: {NewRuneTier}",
                player.Name, previousRune.Rune.Name, runeToEquip.Rune.Name, target.Name,
                previousRune.RuneId, previousRune.Tier, runeToEquip.RuneId, runeToEquip.Tier);
        }

        _outputManager.WriteLine($"\nSuccessfully equipped {runeToEquip.Rune.Name} on {target.Name}!", ConsoleColor.Green);
    }
    catch (Exception ex) when (
        ex is EquippedRuneException
            or InventoryException
            or EquipmentException
            or RuneNotFoundException)
    {
        if (ex is RuneNotFoundException)
        {
            _logger.LogWarning(ex, "Rune equipment failed because of an invalid rune relationship for player {PlayerName}. Rune: {RuneName}, Item: {ItemName}",
                player.Name, runeToEquip.Rune.Name, target.Name);
        }
        else
        {
            _logger.LogDebug(ex, "Failed to equip rune {RuneName} on item {ItemName} for player {PlayerName}. Exception type: {ExceptionType}, Reason: {Reason}",
                runeToEquip.Rune.Name, target.Name, player.Name, ex.GetType().Name, ex.Message);
        }

        _outputManager.WriteLine("\nIt seems there was an issue equipping the rune.", ConsoleColor.Red);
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
    
    private static Item? GetReplacedEquipment(Player player, Item selectedItem)
    {
        return selectedItem switch
        {
            Weapon => player.Equipment.OfType<Weapon>().FirstOrDefault(),

            Armor armor => player.Equipment.OfType<Armor>()
                .FirstOrDefault(a => a.ArmorType == armor.ArmorType),

            _ => null
        };
    }
}