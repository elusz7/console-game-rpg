using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Helpers;

public class EquipmentHelper(IInputManager inputManager, IOutputManager outputManager, ILogger<EquipmentHelper> logger) : IEquipmentHelper
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly ILogger<EquipmentHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public void ManageEquipment(IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);

        _logger.LogDebug("Player {PlayerName} opened equipment management. Equipped items: {EquippedItemCount}",
            player.Name, player.Equipment.Count);

        while (true)
        {
            _outputManager.WriteLine("\n=== Equipment Management ===", ConsoleColor.Cyan);

            DisplayEquipment(player);

            _outputManager.WriteLine("1. Equip Item", ConsoleColor.Yellow);
            _outputManager.WriteLine("2. Unequip Item", ConsoleColor.Yellow);
            _outputManager.WriteLine("3. Equip Rune", ConsoleColor.Yellow);
            _outputManager.WriteLine("0. Back", ConsoleColor.Yellow);

            var choice = _inputManager.ReadMenuChoice(3, allowBack: true);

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

                case 0:
                    _logger.LogDebug("Player {PlayerName} exited equipment management. Equipped items: {EquippedItemCount}",
                        player.Name, player.Equipment.Count);

                    return;
            }
        }
    }

    private void DisplayEquipment(IPlayer player)
    {
        var equipment = OrderEquipment(player.Equipment.OfType<Item>());

        _outputManager.WriteLine(
            $"\nCarrying Weight: {player.Inventory.GetCarryingWeight():0.00}/{player.Inventory.Capacity:0.00}",
            ConsoleColor.Cyan);

        _outputManager.WriteLine("\nCurrent Equipment", ConsoleColor.Yellow);

        if (equipment.Count == 0)
        {
            _outputManager.WriteLine("No items currently equipped.", ConsoleColor.Yellow);
        }
        else
        {
            foreach (var item in equipment)
            {
                _outputManager.WriteLine(
                    ColorfulToStringHelper.ItemStatsString(item),
                    ColorfulToStringHelper.GetItemColor(item));

                if (item is IEquippable { EquippedRune: { } rune })
                {
                    _outputManager.WriteLine(
                        $"\tEffective Rune Power: {rune.GetElementalPower()}",
                        ColorfulToStringHelper.GetRarityColor(rune.InventoryRune.Rune.Rarity));
                }
            }
        }

        DisplayAvailableRunes(player);

        _outputManager.WriteLine();
    }

    private void DisplayAvailableRunes(IPlayer player)
    {
        _outputManager.WriteLine("\nAvailable Runes", ConsoleColor.Yellow);

        var availableRunes = GetAvailableRunes(player);

        if (availableRunes.Count == 0)
        {
            _outputManager.WriteLine("No unequipped runes available.", ConsoleColor.Yellow);
            return;
        }

        _outputManager.WriteLine(ColorfulToStringHelper.RuneTableHeader());

        foreach (var rune in availableRunes)
        {
            _outputManager.WriteLine(
                ColorfulToStringHelper.RuneTableRow(rune),
                ColorfulToStringHelper.GetRarityColor(rune.Rune.Rarity));
        }
    }

    private static List<InventoryRune> GetAvailableRunes(IPlayer player)
    {
        return player.Inventory.Runes
            .Where(rune => rune.GetNumberOfUnequippedCopies() > 0)
            .OrderBy(rune => ColorfulToStringHelper.RuneTypeString(rune.Rune), StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(rune => rune.Rune.Rarity)
            .ThenByDescending(rune => rune.Tier)
            .ThenBy(rune => rune.Rune.Element)
            .ToList();
    }

    private void UnequipItem(IPlayer player)
    {
        var equippedItems = OrderEquipment(player.Equipment.OfType<Item>());

        if (equippedItems.Count == 0)
        {
            _logger.LogDebug("Player {PlayerName} has no equipment available to unequip.",
                player.Name);

            _outputManager.WriteLine("\nNo items available to unequip.", ConsoleColor.Yellow);
            return;
        }

        _logger.LogTrace("Evaluated items available for unequipping for player {PlayerName}. Available items: {AvailableItemCount}",
            player.Name, equippedItems.Count);

        var selectedItem = _inputManager.SelectItem("Select an item to unequip", equippedItems);

        if (selectedItem == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled item unequip selection.",
                player.Name);

            _outputManager.WriteLine("\nItem unequip cancelled.", ConsoleColor.Yellow);
            return;
        }

        player.Unequip(selectedItem);

        _logger.LogDebug("Player {PlayerName} unequipped item {ItemName}. Item ID: {ItemId}, Remaining equipped items: {EquippedItemCount}",
            player.Name, selectedItem.Name, selectedItem.Id, player.Equipment.Count);

        OutputActionItems(player);
    }

    public bool EquipItem(IPlayer player, bool weaponsOnly = false)
    {
        ArgumentNullException.ThrowIfNull(player);

        var availableItems = OrderEquipment(player.Inventory.Items
            .Where(i => i is IEquippable e && !e.IsEquipped() && i.Durability > 0)
            .Where(i => !weaponsOnly || i is Weapon));

        _logger.LogTrace("Evaluated items available for equipping for player {PlayerName}. Weapons only: {WeaponsOnly}, Available items: {AvailableItemCount}",
            player.Name, weaponsOnly, availableItems.Count);

        if (availableItems.Count == 0)
        {
            _logger.LogDebug("No items available for equipping for player {PlayerName}. Weapons only: {WeaponsOnly}",
                player.Name, weaponsOnly);

            _outputManager.WriteLine(
                weaponsOnly
                    ? "\nNo weapons available to equip."
                    : "\nNo items available to equip.",
                ConsoleColor.Yellow);

            return false;
        }

        var selectedItem = _inputManager.SelectItem("Select an item to equip", availableItems);

        if (selectedItem == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled equipment selection.",
                player.Name);

            _outputManager.WriteLine("\nEquipment selection cancelled.", ConsoleColor.Yellow);
            return false;
        }

        _logger.LogTrace("Player {PlayerName} selected item {ItemName} for equipping. Item ID: {ItemId}, Required level: {RequiredLevel}, Durability: {Durability}",
            player.Name, selectedItem.Name, selectedItem.Id, selectedItem.RequiredLevel, selectedItem.Durability);

        var replacedItem = GetReplacedEquipment(player, selectedItem);

        try
        {
            player.Equip(selectedItem);
        }
        catch (EquipmentException ex)
        {
            _logger.LogDebug(ex, "Failed to equip item {ItemName} for player {PlayerName}. Item ID: {ItemId}, Reason: {Reason}",
                selectedItem.Name, player.Name, selectedItem.Id, ex.Message);

            _outputManager.WriteLine($"\nUnable to equip item: {ex.Message}", ConsoleColor.Red);
            return false;
        }

        _logger.LogDebug("Player {PlayerName} equipped item {ItemName}. Item ID: {ItemId}, Durability: {Durability}, Equipped items: {EquippedItemCount}",
            player.Name, selectedItem.Name, selectedItem.Id, selectedItem.Durability, player.Equipment.Count);

        if (replacedItem != null)
        {
            _logger.LogDebug("Player {PlayerName} replaced equipped item {PreviousItemName} with {NewItemName}. Previous item ID: {PreviousItemId}, New item ID: {NewItemId}",
                player.Name, replacedItem.Name, selectedItem.Name, replacedItem.Id, selectedItem.Id);
        }

        OutputActionItems(player, replacedItem, selectedItem);

        return true;
    }

    public void EquipRune(IPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);

        var equippableItems = player.Inventory.Items
            .Where(item => item is Weapon or Armor)
            .ToList();

        var availableRunes = GetAvailableRunes(player);

        var compatibleItems = OrderEquipment(equippableItems
            .Where(item => availableRunes.Any(rune => IsRuneCompatible(item, rune))));

        _logger.LogTrace("Evaluated equipment available for rune application for player {PlayerName}. Available items: {AvailableItemCount}",
            player.Name, compatibleItems.Count);

        if (equippableItems.Count == 0)
        {
            _logger.LogDebug("No equipment available for rune application for player {PlayerName}.",
                player.Name);

            _outputManager.WriteLine("\nNo equipment available for rune application.", ConsoleColor.Yellow);
            return;
        }

        if (availableRunes.Count == 0)
        {
            _logger.LogDebug("No unequipped runes available for player {PlayerName}.", player.Name);

            _outputManager.WriteLine("\nNo unequipped runes available.", ConsoleColor.Yellow);
            return;
        }

        if (compatibleItems.Count == 0)
        {
            _logger.LogDebug("No equipment compatible with available runes for player {PlayerName}.", player.Name);

            _outputManager.WriteLine("\nNone of your equipment is compatible with your available runes.", ConsoleColor.Yellow);
            return;
        }

        var target = _inputManager.SelectItem("Select an item to equip a rune on", compatibleItems);

        if (target == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled equipment selection for rune application.",
                player.Name);

            _outputManager.WriteLine("\nRune equipment cancelled.", ConsoleColor.Yellow);
            return;
        }

        var compatibleRunes = GetAvailableRunes(player)
            .Where(rune => IsRuneCompatible(target, rune))
            .ToList();

        _logger.LogTrace("Evaluated compatible runes for player {PlayerName} and item {ItemName}. Compatible runes: {CompatibleRuneCount}",
            player.Name, target.Name, compatibleRunes.Count);

        if (compatibleRunes.Count == 0)
        {
            _logger.LogDebug("No compatible runes available for item {ItemName} for player {PlayerName}.",
                target.Name, player.Name);

            _outputManager.WriteLine($"\nNo compatible runes are available for {target.Name}.", ConsoleColor.Yellow);
            return;
        }

        var runeToEquip = _inputManager.Selector(
            compatibleRunes,
            ir => ColorfulToStringHelper.RuneToString(ir, ir.GetNumberOfUnequippedCopies()),
            $"Select a rune for {target.Name}",
            ir => ColorfulToStringHelper.GetRarityColor(ir.Rune.Rarity));

        if (runeToEquip == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled rune selection for item {ItemName}.",
                player.Name, target.Name);

            _outputManager.WriteLine("\nRune selection cancelled.", ConsoleColor.Yellow);
            return;
        }

        _logger.LogTrace("Player {PlayerName} selected rune {RuneName} for item {ItemName}. Rune ID: {RuneId}, Tier: {RuneTier}, Rarity: {RuneRarity}, Element: {RuneElement}",
            player.Name, runeToEquip.Rune.Name, target.Name, runeToEquip.RuneId,
            runeToEquip.Tier, runeToEquip.Rune.Rarity, runeToEquip.Rune.Element);

        var previousRune = (target as IEquippable)?.EquippedRune?.InventoryRune;

        if (previousRune != null)
        {
            _outputManager.WriteLine(
                "\nReplacing an equipped rune will permanently destroy the existing rune.",
                ConsoleColor.Yellow);

            var confirmed = _inputManager.ConfirmAction(
                $"replacing {previousRune.Rune.Name} with {runeToEquip.Rune.Name} on {target.Name}");

            _logger.LogTrace("Player {PlayerName} responded to rune replacement confirmation for item {ItemName}. Previous rune: {PreviousRuneName}, New rune: {NewRuneName}, Confirmed: {IsConfirmed}",
                player.Name, target.Name, previousRune.Rune.Name, runeToEquip.Rune.Name, confirmed);

            if (!confirmed)
            {
                _outputManager.WriteLine("\nRune replacement cancelled.", ConsoleColor.Yellow);
                return;
            }
        }

        var copiesBefore = runeToEquip.GetNumberOfUnequippedCopies();

        try
        {
            player.EquipRune((IEquippable)target, runeToEquip);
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

            _outputManager.WriteLine($"\nUnable to equip rune: {ex.Message}", ConsoleColor.Red);
            return;
        }

        _logger.LogDebug("Player {PlayerName} equipped rune {RuneName} on item {ItemName}. Rune ID: {RuneId}, Tier: {RuneTier}, Available copies before: {CopiesBefore}, Available copies after: {CopiesAfter}",
            player.Name, runeToEquip.Rune.Name, target.Name, runeToEquip.RuneId,
            runeToEquip.Tier, copiesBefore, runeToEquip.GetNumberOfUnequippedCopies());

        if (previousRune != null)
        {
            _logger.LogDebug("Player {PlayerName} replaced rune {PreviousRuneName} with {NewRuneName} on item {ItemName}. Previous rune ID: {PreviousRuneId}, Previous tier: {PreviousRuneTier}, New rune ID: {NewRuneId}, New tier: {NewRuneTier}",
                player.Name, previousRune.Rune.Name, runeToEquip.Rune.Name, target.Name,
                previousRune.RuneId, previousRune.Tier, runeToEquip.RuneId, runeToEquip.Tier);
        }

        _outputManager.WriteLine(
            $"\nSuccessfully equipped {runeToEquip.Rune.Name} on {target.Name}!",
            ConsoleColor.Green);
    }

    private void OutputActionItems(IPlayer player, Item? previousItem = null, Item? newItem = null)
    {
        _outputManager.WriteLine();

        foreach (var action in player.ActionItems.OrderBy(action => action.Key))
        {
            _outputManager.WriteLine(action.Value, ConsoleColor.Cyan);
        }

        if (previousItem != null && newItem != null &&
            string.Equals(previousItem.Name, newItem.Name, StringComparison.OrdinalIgnoreCase))
        {
            _outputManager.WriteLine(
                $"Previous: {ColorfulToStringHelper.ItemStatsString(previousItem)}",
                ConsoleColor.Gray);

            _outputManager.WriteLine(
                $"Current:  {ColorfulToStringHelper.ItemStatsString(newItem)}",
                ConsoleColor.Green);
        }

        _outputManager.Display();

        player.ClearActionItems();
    }

    private static Item? GetReplacedEquipment(IPlayer player, Item selectedItem)
    {
        return selectedItem switch
        {
            Weapon => player.Equipment.OfType<Weapon>().FirstOrDefault(),

            Armor armor => player.Equipment.OfType<Armor>()
                .FirstOrDefault(a => a.ArmorType == armor.ArmorType),

            _ => null
        };
    }

    private static bool IsRuneCompatible(Item item, InventoryRune rune)
    {
        return item switch
        {
            Weapon => rune.Rune is WeaponRune,
            Armor => rune.Rune is ArmorRune,
            _ => false
        };
    }

    private static List<Item> OrderEquipment(IEnumerable<Item> items)
    {
        return
        [
            .. items
                .OrderBy(item => item switch
                {
                    Weapon => 0,
                    Armor => 1,
                    _ => 2
                })
                .ThenBy(item => item is Armor armor ? (int)armor.ArmorType : 0)
                .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Id)
        ];
    }
}