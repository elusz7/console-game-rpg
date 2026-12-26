using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Models.Entities;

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

        int playerId = player.Id;

        player = RefreshPlayer(playerId);

        while (player != null)
        {
            _outputManager.WriteLine($"\n=== {player.Name}'s Inventory Management ===", ConsoleColor.Cyan);
            _outputManager.WriteLine($"Gold: {player.Inventory.Gold:0.00}");
            _outputManager.WriteLine($"Capacity: {player.Inventory.GetCarryingWeight()} / {player.Inventory.Capacity}");
            _outputManager.WriteLine($"Items: {player.Inventory.Items.Count}");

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

        var player = _inputManager.Selector(players,
            ColorfulToStringHelper.PlayerToString,
            "Select a player to manage their inventory",
            p => ColorfulToStringHelper.GetArchetypeColor(p.Archetype));

        if (player == null)
            _outputManager.WriteLine("Player selection cancelled. Returning to previous menu.", ConsoleColor.Yellow);

        return player;
    }

    private Player? RefreshPlayer(int playerId)
    {
        var player = _playerDao.GetPlayerById(playerId);

        if (player == null)
            _outputManager.WriteLine("Player is no longer available.", ConsoleColor.Yellow);

        return player;
    }

    private bool AddItemToInventory(Player player)
    {
        _outputManager.WriteLine("\n=== Add Item to Inventory ===", ConsoleColor.Cyan);

        var availableItems = _inventoryDao.GetAvailableItems(player);

        if (availableItems.Count == 0)
        {
            _outputManager.WriteLine("No items available to add to inventory.", ConsoleColor.Yellow);
            return false;
        }

        var item = _inputManager.Selector(availableItems,
            ColorfulToStringHelper.ItemToString,
            "Select an item to add to inventory",
            ColorfulToStringHelper.GetItemColor);

        if (item == null)
        {
            _outputManager.WriteLine("Item selection cancelled. No item was added.", ConsoleColor.Yellow);
            return false;
        }

        _outputManager.WriteLine($"Selected item: {item.Name} (ID: {item.Id})");
        _outputManager.WriteLine($"Player: {player.Name} (ID: {player.Id})");
        _outputManager.WriteLine($"Item weight: {item.Weight}");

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
        catch (Exception ex) when (ex is InventoryException or InvalidOperationException or RuneException)
        {
            _outputManager.WriteLine($"Item addition failed: {ex.Message}", ConsoleColor.Red);
        }

        // Refresh after any attempted persistence operation.
        return true;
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

        var item = _inputManager.Selector(items,
            ColorfulToStringHelper.ItemToString,
            "Select an item to remove from inventory",
            ColorfulToStringHelper.GetItemColor);

        if (item == null)
        {
            _outputManager.WriteLine("Item selection cancelled. No item was removed.", ConsoleColor.Yellow);
            return false;
        }

        _outputManager.WriteLine($"Selected item: {item.Name} (ID: {item.Id})");
        _outputManager.WriteLine($"Player: {player.Name} (ID: {player.Id})");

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
        catch (Exception ex) when (ex is InventoryException or InvalidOperationException or RuneException)
        {
            _outputManager.WriteLine($"Item removal failed: {ex.Message}", ConsoleColor.Red);
        }

        // Refresh after any attempted persistence operation.
        return true;
    }
}