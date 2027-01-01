using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rules;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Helpers.CrudHelpers;

public class InventoryManagement(
    IInputManager inputManager,
    IOutputManager outputManager,
    IPlayerDao playerDao,
    IInventoryDao inventoryDao)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IPlayerDao _playerDao = playerDao ?? throw new ArgumentNullException(nameof(playerDao));
    private readonly IInventoryDao _inventoryDao = inventoryDao ?? throw new ArgumentNullException(nameof(inventoryDao));

    public void Menu(Player? player = null)
    {
        _outputManager.Clear();

        player ??= SelectPlayer();
        if (player == null)
            return;

        if (player.Id <= 0)
        {
            _outputManager.WriteLine("Inventory management requires a persisted player.", ConsoleColor.Yellow);
            return;
        }

        int playerId = player.Id;
        player = RefreshPlayer(playerId);

        while (player != null)
        {
            DisplayInventorySummary(player);

            _outputManager.WriteLine("1. Add Item to Inventory"
                                     + "\n2. Remove Item from Inventory"
                                     + "\n0. Back");

            switch (_inputManager.ReadMenuChoice(2, allowBack: true))
            {
                case 1:
                    if (AddItemToInventory(player))
                        player = RefreshPlayer(playerId);
                    break;

                case 2:
                    if (RemoveItemFromInventory(player))
                        player = RefreshPlayer(playerId);
                    break;

                case 0:
                    _outputManager.Clear();
                    return;
            }
        }
    }

    private Player? SelectPlayer()
    {
        var players = _playerDao.GetAllPlayers();

        if (players.Count == 0)
        {
            _outputManager.WriteLine("No players available for inventory management.", ConsoleColor.Yellow);
            return null;
        }

        var selected = _inputManager.Selector(players,
            ColorfulToStringHelper.PlayerToString,
            "Select a player to manage their inventory",
            p => ColorfulToStringHelper.GetArchetypeColor(p.Archetype));

        if (selected == null)
        {
            _outputManager.WriteLine("Player selection cancelled. Returning to previous menu.", ConsoleColor.Yellow);
            return null;
        }

        var player = selected.Id > 0 ? players.FirstOrDefault(p => p.Id == selected.Id) : null;
        if (player == null)
            _outputManager.WriteLine("The selected player is no longer available.", ConsoleColor.Yellow);

        return player;
    }

    private Player? RefreshPlayer(int playerId)
    {
        try
        {
            // Inventory administration is read-only until a specific DAO command
            // is confirmed. Do not reuse a tracked or partially loaded player.
            var player = _playerDao.GetPlayerByIdNoTracking(playerId);

            if (player == null || player.Id != playerId)
            {
                _outputManager.WriteLine("Player is no longer available.", ConsoleColor.Yellow);
                return null;
            }

            if (player.Inventory == null || player.Inventory.Id <= 0)
            {
                _outputManager.WriteLine("The player has no persisted inventory.", ConsoleColor.Yellow);
                return null;
            }

            return player;
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Inventory could not be loaded: {ex.Message}", ConsoleColor.Red);
            return null;
        }
    }

    private void DisplayInventorySummary(Player player)
    {
        var inventory = player.Inventory;
        decimal weight = InventoryCapacityRules.GetCarryingWeight(inventory);

        _outputManager.WriteLine($"\n=== {player.Name}'s Inventory Management ===", ConsoleColor.Cyan);
        _outputManager.WriteLine($"Gold: {inventory.Gold:0.00}");
        _outputManager.WriteLine($"Equipment weight: {weight} / {inventory.Capacity}",
            weight > inventory.Capacity ? ConsoleColor.Yellow : ConsoleColor.White);
        _outputManager.WriteLine($"Items: {inventory.Items.Count}");

        if (inventory.Capacity < 0)
        {
            _outputManager.WriteLine("Invalid inventory capacity. Correct the capacity before adding items.", ConsoleColor.Yellow);
            return;
        }

        if (weight > inventory.Capacity)
            _outputManager.WriteLine("Warning: Equipment exceeds the carrying capacity.", ConsoleColor.Yellow);

        int limit = InventoryCapacityRules.GetConsumableLimit(inventory.Capacity);

        _outputManager.WriteLine("Consumables per type:");
        foreach (var type in Enum.GetValues<ConsumableType>())
        {
            int count = CountConsumables(inventory, type);
            _outputManager.WriteLine($"  {type}: {count}/{limit}",
                count >= limit ? ConsoleColor.Yellow : ConsoleColor.White);
        }
    }

    private bool AddItemToInventory(Player player)
    {
        _outputManager.WriteLine("\n=== Add Item to Inventory ===", ConsoleColor.Cyan);

        List<Item> availableItems;
        try
        {
            // The DAO applies ownership, protection and shared capacity rules
            // against persisted data. Do not filter again using a stale menu snapshot.
            availableItems = _inventoryDao.GetAvailableItems(player);
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Available items could not be loaded: {ex.Message}", ConsoleColor.Red);
            return true;
        }

        if (availableItems.Count == 0)
        {
            _outputManager.WriteLine("No items available to add to inventory.", ConsoleColor.Yellow);
            return false;
        }

        var selected = _inputManager.Selector(availableItems,
            ColorfulToStringHelper.ItemToString,
            "Select an item to add to inventory",
            ColorfulToStringHelper.GetItemColor);

        if (selected == null)
        {
            _outputManager.WriteLine("Item selection cancelled. No item was added.", ConsoleColor.Yellow);
            return false;
        }

        var item = ResolveSelection(availableItems, selected);
        if (item == null || item.IsCore)
        {
            _outputManager.WriteLine("The selected item is not available to add.", ConsoleColor.Yellow);
            return true;
        }

        DisplayAdditionPreview(player, item);

        if (!_inputManager.ConfirmAction($"adding [{item.Name}] (ID: {item.Id}) to [{player.Name}]"))
        {
            _outputManager.WriteLine($"Addition cancelled. [{item.Name}] was not added.", ConsoleColor.Yellow);
            return false;
        }

        try
        {
            _inventoryDao.AddItemToInventory(player.Id, item.Id);
            _outputManager.WriteLine($"Item [{item.Name}] added to {player.Name}'s inventory.", ConsoleColor.Green);
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Item addition failed: {ex.Message}", ConsoleColor.Red);
        }

        // Refresh after either success or an expected failure.
        return true;
    }

    private void DisplayAdditionPreview(Player player, Item item)
    {
        var inventory = player.Inventory;

        _outputManager.WriteLine($"Selected item: {item.Name} (ID: {item.Id})");
        _outputManager.WriteLine($"Player: {player.Name} (ID: {player.Id})");
        _outputManager.WriteLine($"Item weight: {item.Weight}");

        switch (item)
        {
            case Weapon or Armor:
                var weight = InventoryCapacityRules.GetCarryingWeight(inventory);
                _outputManager.WriteLine($"Projected equipment weight: {weight + item.Weight} / {inventory.Capacity}");
                break;

            case Consumable consumable:
                if (inventory.Capacity >= 0)
                {
                    int limit = InventoryCapacityRules.GetConsumableLimit(inventory.Capacity);
                    int count = CountConsumables(inventory, consumable.ConsumableType);
                    _outputManager.WriteLine($"Projected {consumable.ConsumableType} consumables: {count + 1}/{limit}");
                }

                _outputManager.WriteLine("Consumables do not count toward equipment weight.");
                break;

            case Valuable:
                _outputManager.WriteLine("Valuables do not count toward equipment weight.");
                break;
        }

        _outputManager.WriteLine("Administrative transfer: gold is unchanged.");
    }

    private bool RemoveItemFromInventory(Player player)
    {
        _outputManager.WriteLine("\n=== Remove Item from Inventory ===", ConsoleColor.Cyan);

        var items = player.Inventory.Items.ToList();

        if (items.Count == 0)
        {
            _outputManager.WriteLine("No items in inventory to remove.", ConsoleColor.Yellow);
            return false;
        }

        var selected = _inputManager.Selector(items,
            ColorfulToStringHelper.ItemToString,
            "Select an item to remove from inventory",
            ColorfulToStringHelper.GetItemColor);

        if (selected == null)
        {
            _outputManager.WriteLine("Item selection cancelled. No item was removed.", ConsoleColor.Yellow);
            return false;
        }

        var item = ResolveSelection(items, selected);
        if (item == null)
        {
            _outputManager.WriteLine("The selected item is not in this inventory.", ConsoleColor.Yellow);
            return true;
        }

        DisplayRemovalPreview(player, item);

        if (!_inputManager.ConfirmAction($"removing [{item.Name}] (ID: {item.Id}) from [{player.Name}]"))
        {
            _outputManager.WriteLine($"Removal cancelled. [{item.Name}] was not removed.", ConsoleColor.Yellow);
            return false;
        }

        try
        {
            _inventoryDao.RemoveItemFromInventory(player.Id, item.Id);
            _outputManager.WriteLine($"Item [{item.Name}] removed from {player.Name}'s inventory.", ConsoleColor.Green);
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Item removal failed: {ex.Message}", ConsoleColor.Red);
        }

        return true;
    }

    private void DisplayRemovalPreview(Player player, Item item)
    {
        _outputManager.WriteLine($"Selected item: {item.Name} (ID: {item.Id})");
        _outputManager.WriteLine($"Player: {player.Name} (ID: {player.Id})");
        _outputManager.WriteLine("The item will be released, not sold or deleted. Gold is unchanged.");

        if (item is IEquippable equipment)
        {
            if (equipment.IsEquipped())
                _outputManager.WriteLine("This equipment will be unequipped.", ConsoleColor.Yellow);

            if (equipment.EquippedRune != null)
                _outputManager.WriteLine("Warning: Removing this item will destroy its attached rune copy.", ConsoleColor.Yellow);
        }
    }

    private static Item? ResolveSelection(List<Item> candidates, Item selected) =>
        selected.Id > 0 ? candidates.FirstOrDefault(i => i.Id == selected.Id) : null;

    private static int CountConsumables(Inventory inventory, ConsumableType type) =>
        inventory.Items.OfType<Consumable>().Count(c => c.ConsumableType == type);

    private static bool IsExpectedFailure(Exception exception) =>
        exception is InventoryException or InvalidOperationException or RuneException;
}