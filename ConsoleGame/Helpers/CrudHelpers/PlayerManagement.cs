using System.Globalization;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Entities;

namespace ConsoleGame.Helpers.CrudHelpers;

public class PlayerManagement(
    IInputManager inputManager,
    IOutputManager outputManager,
    IPlayerDao playerDao,
    IArchetypeDao archetypeDao,
    InventoryManagement inventoryManagement)
{
    private readonly IInputManager
        _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));

    private readonly IOutputManager _outputManager =
        outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    private readonly IPlayerDao _playerDao = playerDao ?? throw new ArgumentNullException(nameof(playerDao));

    private readonly IArchetypeDao
        _archetypeDao = archetypeDao ?? throw new ArgumentNullException(nameof(archetypeDao));

    private readonly InventoryManagement _inventoryManagement =
        inventoryManagement ?? throw new ArgumentNullException(nameof(inventoryManagement));

    public void CreatePlayer()
    {
        _outputManager.WriteLine("\n=== Create Player ===", ConsoleColor.Cyan);

        var archetypes = _archetypeDao.GetAllArchetypes();

        if (archetypes.Count == 0)
        {
            _outputManager.WriteLine("Cannot create player: No archetypes available.", ConsoleColor.Yellow);
            return;
        }

        var name = _inputManager.ReadOptionalString("Enter player name");

        if (name == null)
        {
            DisplayCreationCancelled();
            return;
        }

        var archetype = _inputManager.Selector(archetypes,
            ColorfulToStringHelper.ArchetypeToString,
            "Select archetype for new player",
            ColorfulToStringHelper.GetArchetypeColor);

        if (archetype == null)
        {
            DisplayCreationCancelled();
            return;
        }

        var health = ReadOptionalPositiveInt("Enter player's health");

        if (health == null)
        {
            DisplayCreationCancelled();
            return;
        }

        var gold = ReadOptionalNonNegativeDecimal("Enter player's gold");

        if (gold == null)
        {
            DisplayCreationCancelled();
            return;
        }

        var capacity = ReadOptionalNonNegativeDecimal("Enter player's weight carrying capacity");

        if (capacity == null)
        {
            DisplayCreationCancelled();
            return;
        }

        gold = GoldCalculator.Round(gold.Value);

        _outputManager.WriteLine("\n=== New Player Summary ===", ConsoleColor.Cyan);
        _outputManager.WriteLine($"Name: {name}");
        _outputManager.WriteLine($"Archetype: {archetype.Name}");
        _outputManager.WriteLine("Level: 1");
        _outputManager.WriteLine($"Health: {health.Value}");
        _outputManager.WriteLine($"Gold: {gold.Value:0.00}");
        _outputManager.WriteLine($"Inventory capacity: {capacity.Value}");

        if (!_inputManager.ConfirmAction($"creation of player [{name}]"))
        {
            DisplayCreationCancelled();
            return;
        }

        var newPlayer = new Player
        {
            Name = name,
            ArchetypeId = archetype.Id,
            MaxHealth = health.Value,
            Level = 1,
            Inventory = new Inventory
            {
                Gold = gold.Value,
                Capacity = capacity.Value
            }
        };

        try
        {
            _playerDao.AddPlayer(newPlayer);
        }
        catch (Exception ex) when (ex is InvalidOperationException or InventoryException)
        {
            _outputManager.WriteLine($"Player creation failed: {ex.Message}", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine($"Player [{name}] created successfully.", ConsoleColor.Green);

        if (_inputManager.ConfirmAction($"assigning starting items to [{name}]"))
            _inventoryManagement.Menu(newPlayer);
        else
            _outputManager.WriteLine("Starting items can be assigned later through inventory management.");
    }
    
    public void EditPlayer()
    {
        _outputManager.WriteLine("\n=== Edit Player ===", ConsoleColor.Cyan);

        var player = SelectPlayer("edit");

        if (player == null)
            return;

        // Stage editable values without modifying the tracked player.
        string name = player.Name;
        int health = player.MaxHealth;
        int level = player.Level;
        var archetype = player.Archetype;
        int archetypeId = player.ArchetypeId;
        decimal gold = player.Inventory.Gold;
        decimal capacity = player.Inventory.Capacity;

        while (true)
        {
            bool hasChanges =
                name != player.Name ||
                health != player.MaxHealth ||
                level != player.Level ||
                archetypeId != player.ArchetypeId ||
                gold != player.Inventory.Gold ||
                capacity != player.Inventory.Capacity;

            _outputManager.WriteLine($"\n=== Editing Player [{player.Name}] ===", ConsoleColor.Cyan);
            _outputManager.WriteLine(hasChanges ? "Status: Unsaved changes" : "Status: No changes",
                hasChanges ? ConsoleColor.Yellow : ConsoleColor.White);

            _outputManager.WriteLine(
                $"1. Name: {name}" +
                $"\n2. Health: {health}" +
                $"\n3. Level: {level}" +
                $"\n4. Archetype: {archetype.Name}" +
                $"\n5. Gold: {gold:0.00}" +
                $"\n6. Inventory capacity: {capacity}" +
                "\n7. Save Changes" +
                "\n0. Cancel");

            switch (_inputManager.ReadMenuChoice(7, allowBack: true))
            {
                case 1:
                {
                    var value = _inputManager.ReadOptionalString("Enter new player name");

                    if (value != null)
                        name = value;
                    else
                        DisplayFieldEditCancelled();

                    break;
                }

                case 2:
                {
                    var value = ReadOptionalPositiveInt("Enter new health");

                    if (value.HasValue)
                        health = value.Value;
                    else
                        DisplayFieldEditCancelled();

                    break;
                }

                case 3:
                {
                    var value = ReadOptionalPositiveInt("Enter new level");

                    if (value.HasValue)
                        level = value.Value;
                    else
                        DisplayFieldEditCancelled();

                    break;
                }

                case 4:
                {
                    var archetypes = _archetypeDao.GetAllArchetypes();

                    if (archetypes.Count == 0)
                    {
                        _outputManager.WriteLine("No archetypes available.", ConsoleColor.Yellow);
                        break;
                    }

                    var selected = _inputManager.Selector(archetypes,
                        ColorfulToStringHelper.ArchetypeToString,
                        "Select a new archetype",
                        ColorfulToStringHelper.GetArchetypeColor);

                    if (selected == null)
                    {
                        DisplayFieldEditCancelled();
                        break;
                    }

                    archetype = selected;
                    archetypeId = selected.Id;

                    break;
                }

                case 5:
                {
                    var value = ReadOptionalNonNegativeDecimal("Enter new gold");

                    if (value.HasValue)
                        gold = GoldCalculator.Round(value.Value);
                    else
                        DisplayFieldEditCancelled();

                    break;
                }

                case 6:
                {
                    var value = ReadOptionalNonNegativeDecimal("Enter new inventory capacity");

                    if (value.HasValue)
                        capacity = value.Value;
                    else
                        DisplayFieldEditCancelled();

                    break;
                }

                case 7:
                {
                    if (!hasChanges)
                    {
                        _outputManager.WriteLine("No changes to save.");
                        return;
                    }

                    if (!_inputManager.ConfirmAction($"saving changes to player [{player.Name}] (ID: {player.Id})"))
                    {
                        _outputManager.WriteLine("Save cancelled. Changes remain unsaved.", ConsoleColor.Yellow);
                        break;
                    }

                    SavePlayerChanges(player, name, health, level, archetype, archetypeId, gold, capacity);
                    return;
                }

                case 0:
                {
                    if (hasChanges && !_inputManager.ConfirmAction($"discarding unsaved changes to [{player.Name}]"))
                        break;

                    _outputManager.WriteLine("Player editing cancelled. No changes were saved.", ConsoleColor.Yellow);
                    return;
                }
            }
        }
    }

    public void DeletePlayer()
    {
        _outputManager.WriteLine("\n=== Delete Player ===", ConsoleColor.Cyan);

        var player = SelectPlayer("delete");

        if (player == null)
            return;

        _outputManager.WriteLine($"Selected player: {player.Name} (ID: {player.Id})");
        _outputManager.WriteLine("WARNING: This permanently deletes the player and their inventory record.",
            ConsoleColor.Yellow);

        if (!_inputManager.ConfirmAction($"deletion of player [{player.Name}] (ID: {player.Id})"))
        {
            _outputManager.WriteLine($"Deletion cancelled. Player [{player.Name}] was not deleted.",
                ConsoleColor.Yellow);
            return;
        }

        try
        {
            _playerDao.DeletePlayer(player);

            _outputManager.WriteLine($"Player [{player.Name}] deleted successfully.", ConsoleColor.Green);
        }
        catch (InvalidOperationException ex)
        {
            _outputManager.WriteLine($"Player deletion failed: {ex.Message}", ConsoleColor.Red);
        }
    }
    
    private void SavePlayerChanges(Player player, string name, int health, int level,
        Archetype archetype, int archetypeId, decimal gold, decimal capacity)
    {
        var originalName = player.Name;
        var originalHealth = player.MaxHealth;
        var originalLevel = player.Level;
        var originalArchetype = player.Archetype;
        var originalArchetypeId = player.ArchetypeId;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;

        try
        {
            player.Name = name;
            player.MaxHealth = health;
            player.Level = level;
            player.Archetype = archetype;
            player.ArchetypeId = archetypeId;
            player.Inventory.Gold = gold;
            player.Inventory.Capacity = capacity;

            _playerDao.UpdatePlayer(player);
        }
        catch (Exception ex)
        {
            // Restore the caller's entity if persistence fails.
            player.Name = originalName;
            player.MaxHealth = originalHealth;
            player.Level = originalLevel;
            player.Archetype = originalArchetype;
            player.ArchetypeId = originalArchetypeId;
            player.Inventory.Gold = originalGold;
            player.Inventory.Capacity = originalCapacity;

            if (ex is InvalidOperationException or InventoryException or ArgumentOutOfRangeException)
            {
                _outputManager.WriteLine($"Player update failed: {ex.Message}", ConsoleColor.Red);
                return;
            }

            throw;
        }

        _outputManager.WriteLine($"Changes to player [{player.Name}] saved successfully.", ConsoleColor.Green);
    }

    private Player? SelectPlayer(string action)
    {
        var players = _playerDao.GetAllPlayers();

        if (players.Count == 0)
        {
            _outputManager.WriteLine($"No players available to {action}.", ConsoleColor.Yellow);
            return null;
        }

        var player = _inputManager.Selector(players,
            ColorfulToStringHelper.PlayerToString,
            $"Select a player to {action}",
            p => ColorfulToStringHelper.GetArchetypeColor(p.Archetype));

        if (player == null)
            _outputManager.WriteLine("Player selection cancelled.", ConsoleColor.Yellow);

        return player;
    }

    private void DisplayCreationCancelled()
    {
        _outputManager.WriteLine("Player creation cancelled. No player was created.", ConsoleColor.Yellow);
    }

    private void DisplayFieldEditCancelled()
    {
        _outputManager.WriteLine("Field edit cancelled. Previous value retained.", ConsoleColor.Yellow);
    }
    
    private int? ReadOptionalPositiveInt(string prompt)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);

            if (input == null)
                return null;

            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.CurrentCulture, out int value) && value > 0)
                return value;

            _outputManager.WriteLine("Enter a whole number greater than zero.", ConsoleColor.Yellow);
        }
    }

    private decimal? ReadOptionalNonNegativeDecimal(string prompt)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);

            if (input == null)
                return null;

            if (decimal.TryParse(input, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal value) &&
                value >= 0)
                return value;

            _outputManager.WriteLine("Enter a number greater than or equal to zero.", ConsoleColor.Yellow);
        }
    }
}