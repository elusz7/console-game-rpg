using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Helpers.CrudHelpers;

public class InventoryManagement(
    IInputManager inputManager, 
    IOutputManager outputManager, 
    IPlayerDao playerDao,
    IInventoryDao inventoryDao)
{
    private readonly IInputManager _inputManager = inputManager;
    private readonly IOutputManager _outputManager = outputManager;
    private readonly IPlayerDao _playerDao = playerDao;
    private readonly IInventoryDao _inventoryDao = inventoryDao;
    private Player? _player;

    public void Menu(Player? player = null)
    {
        _outputManager.Clear();

        if (player == null)
        {
            if (!SelectPlayer())
            {
                _outputManager.WriteLine("No player available or selected. Returning to previous menu.",
                    ConsoleColor.Red);
                return;
            }
        }
        else
        {
            _player = player;
        }

        if (_player == null)
        {
            _outputManager.WriteLine("No player available or selected. Returning to previous menu.", ConsoleColor.Red);
            return;
        }

        if (!RefreshPlayer(_player.Id))
            return;

        _outputManager.Clear();
        while (_player != null)
        {
            _outputManager.WriteLine($"=== {_player.Name}'s Inventory Management ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Add Item to Inventory"
                                     + "\n2. Remove Item from Inventory"
                                     + "\n3. Return to Previous Menu");
            var input = _inputManager.ReadMenuKey(3);

            switch (input)
            {
                case 1:
                    AddItemToInventory();
                    break;
                case 2:
                    RemoveItemFromInventory();
                    break;
                case 3:
                    _player = null;
                    _outputManager.Clear();
                    return;
            }
        }
    }

    private bool RefreshPlayer(int playerId)
    {
        _player = _playerDao.GetPlayerById(playerId);
        if (_player != null)
            return true;

        _outputManager.WriteLine("Player is no longer available.", ConsoleColor.Red);
        return false;
    }

    private bool SelectPlayer()
    {
        var players = _playerDao.GetAllPlayers();

        if (players.Count == 0)
        {
            return false;
        }

        var player =
            _inputManager.Selector(
                players,
                p => ColorfulToStringHelper.PlayerToString(p),
                "Select a player to manage their inventory",
                q => ColorfulToStringHelper.GetArchetypeColor(q.Archetype));

        if (player == null)
        {
            return false;
        }

        _player = player;
        return true;
    }

    private void AddItemToInventory()
    {
        do
        {
            var availableItems = _inventoryDao.GetAvailableItems(_player!);

            _outputManager.WriteLine(
                $"\nCapacity: {_player!.Inventory.GetCarryingWeight()} / {_player.Inventory.Capacity}");

            if (availableItems.Count == 0)
            {
                _outputManager.WriteLine("\nNo items available to add to inventory.\n");
                break;
            }

            var itemToAdd =
                _inputManager.Selector(
                    availableItems,
                    i => ColorfulToStringHelper.ItemToString(i),
                    "Select an item to add to inventory",
                    j => ColorfulToStringHelper.GetItemColor(j)
                );

            if (itemToAdd == null)
            {
                _outputManager.WriteLine($"\nNo item selected to add to inventory.\n", ConsoleColor.Red);
                continue;
            }

            _outputManager.WriteLine($"You have selected [{itemToAdd.Name}]", ConsoleColor.Green);

            if (!_inputManager.ConfirmAction("addition"))
            {
                _outputManager.WriteLine($"\nAction cancelled. {itemToAdd.Name} not added to inventory.\n", ConsoleColor.Red);
                continue;
            }

            var playerId = _player!.Id;
            try
            {
                _inventoryDao.AddItemToInventory(playerId, itemToAdd.Id);
                _outputManager.WriteLine($"\nItem {itemToAdd.Name} added to inventory.\n", ConsoleColor.Green);
            }
            catch (Exception ex) when (ex is InventoryException or InvalidOperationException or RuneException)
            {
                _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
            }

            if (!RefreshPlayer(playerId))
                return;
        } while (_inputManager.LoopAgain("add"));

        _outputManager.WriteLine();
    }

    private void RemoveItemFromInventory()
    {
        do
        {
            var inventory = _player!.Inventory.Items.ToList();
            if (inventory.Count == 0)
            {
                _outputManager.WriteLine("\nNo items in inventory to remove.\n");
                break;
            }

            var itemToRemove =
                _inputManager.Selector(
                    inventory,
                    i => ColorfulToStringHelper.ItemToString(i),
                    "Select an item to remove from inventory",
                    j => ColorfulToStringHelper.GetItemColor(j)
                );

            if (itemToRemove == null || !_inputManager.ConfirmAction("removal"))
            {
                _outputManager.WriteLine("\nItem Removal Cancelled.\n");
                break;
            }

            var playerId = _player!.Id;
            try
            {
                _inventoryDao.RemoveItemFromInventory(playerId, itemToRemove.Id);
                _outputManager.WriteLine($"\nItem Successfully Removed From {_player.Name}'s Inventory\n", ConsoleColor.Green);
            }
            catch (Exception ex) when (ex is InventoryException or InvalidOperationException or RuneException)
            {
                _outputManager.WriteLine(ex.Message, ConsoleColor.Red);
            }

            if (!RefreshPlayer(playerId))
                return;
        } while (_inputManager.LoopAgain("remove"));

        _outputManager.WriteLine();
    }
}