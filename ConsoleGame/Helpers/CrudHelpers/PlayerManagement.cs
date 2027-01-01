using System.Globalization;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rules;

namespace ConsoleGame.Helpers.CrudHelpers;

public class PlayerManagement(IInputManager inputManager, IOutputManager outputManager, IPlayerDao playerDao,
    IArchetypeDao archetypeDao, InventoryManagement inventoryManagement)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IPlayerDao _playerDao = playerDao ?? throw new ArgumentNullException(nameof(playerDao));
    private readonly IArchetypeDao _archetypeDao = archetypeDao ?? throw new ArgumentNullException(nameof(archetypeDao));
    private readonly InventoryManagement _inventoryManagement = inventoryManagement ?? throw new ArgumentNullException(nameof(inventoryManagement));

    public void CreatePlayer()
    {
        _outputManager.WriteLine("\n=== Create Player ===", ConsoleColor.Cyan);

        var archetypes = _archetypeDao.GetAllArchetypes().Where(a => a.Id > 0).ToList();
        if (archetypes.Count == 0)
        {
            _outputManager.WriteLine("Cannot create player: No archetypes available.", ConsoleColor.Yellow);
            return;
        }

        var name = ReadName("Enter player name");
        if (name == null)
        {
            DisplayCreationCancelled();
            return;
        }

        var archetype = SelectArchetype(archetypes, "Select archetype for new player");
        if (archetype == null)
        {
            DisplayCreationCancelled();
            return;
        }

        var health = ReadPositiveInt("Enter player's health");
        if (!health.HasValue)
        {
            DisplayCreationCancelled();
            return;
        }

        var gold = ReadStoredDecimal("Enter player's gold", roundGold: true);
        if (!gold.HasValue)
        {
            DisplayCreationCancelled();
            return;
        }

        var capacity = ReadStoredDecimal("Enter player's weight carrying capacity");
        if (!capacity.HasValue)
        {
            DisplayCreationCancelled();
            return;
        }

        var draft = new PlayerDefinitionValues(name, health.Value, 1, archetype.Id, gold.Value, capacity.Value);
        if (!ValidateDraft(draft))
            return;

        _outputManager.WriteLine("\n=== New Player Summary ===", ConsoleColor.Cyan);
        DisplayDraft(draft, archetype.Name);
        DisplayCapacity(new Inventory(), draft.Capacity);

        if (!_inputManager.ConfirmAction($"creation of player [{draft.Name}]"))
        {
            DisplayCreationCancelled();
            return;
        }

        var player = new Player
        {
            Name = draft.Name,
            ArchetypeId = draft.ArchetypeId,
            MaxHealth = draft.MaxHealth,
            Level = draft.Level,
            Inventory = new Inventory { Gold = draft.Gold, Capacity = draft.Capacity }
        };

        try
        {
            _playerDao.AddPlayer(player);
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Player creation failed: {ex.Message}", ConsoleColor.Red);
            return;
        }

        _outputManager.WriteLine($"Player [{draft.Name}] created successfully.", ConsoleColor.Green);

        if (_inputManager.ConfirmAction($"assigning starting items to [{draft.Name}]"))
            _inventoryManagement.Menu(player);
        else
            _outputManager.WriteLine("Starting items can be assigned later through inventory management.");
    }

    public void EditPlayer()
    {
        _outputManager.WriteLine("\n=== Edit Player ===", ConsoleColor.Cyan);

        var player = SelectPlayer("edit");
        if (player == null)
            return;

        var original = PlayerDefinitionValues.From(player);
        var draft = original;
        string archetypeName = player.Archetype.Name;

        while (true)
        {
            bool hasChanges = draft != original;

            _outputManager.WriteLine($"\n=== Editing Player [{original.Name}] (ID: {player.Id}) ===", ConsoleColor.Cyan);
            _outputManager.WriteLine(hasChanges ? "Status: Unsaved changes" : "Status: No changes",
                hasChanges ? ConsoleColor.Yellow : ConsoleColor.White);

            _outputManager.WriteLine($"1. Name: {draft.Name}" +
                                     $"\n2. Health: {draft.MaxHealth}" +
                                     $"\n3. Level: {draft.Level}" +
                                     $"\n4. Archetype: {archetypeName}" +
                                     $"\n5. Gold: {draft.Gold:0.00}" +
                                     $"\n6. Inventory capacity: {draft.Capacity:0.00}" +
                                     "\n7. Save Changes" +
                                     "\n0. Cancel");

            DisplayCapacity(player.Inventory, draft.Capacity);

            switch (_inputManager.ReadMenuChoice(7, allowBack: true))
            {
                case 1:
                {
                    var name = ReadName("Enter new player name");
                    if (name == null)
                        DisplayFieldEditCancelled();
                    else
                        draft = draft with { Name = name };
                    break;
                }
                case 2:
                    EditValue(() => ReadPositiveInt("Enter new health"), v => draft = draft with { MaxHealth = v });
                    break;
                case 3:
                    EditValue(() => ReadPositiveInt("Enter new level", PlayerDefinitionRules.MaximumAdministrativeLevel),
                        v => draft = draft with { Level = v });
                    break;
                case 4:
                {
                    var archetypes = _archetypeDao.GetAllArchetypes().Where(a => a.Id > 0).ToList();
                    if (archetypes.Count == 0)
                    {
                        _outputManager.WriteLine("No archetypes available.", ConsoleColor.Yellow);
                        break;
                    }

                    var selected = SelectArchetype(archetypes, "Select a new archetype");
                    if (selected == null)
                    {
                        DisplayFieldEditCancelled();
                        break;
                    }

                    draft = draft with { ArchetypeId = selected.Id };
                    archetypeName = selected.Name;
                    break;
                }
                case 5:
                    EditValue(() => ReadStoredDecimal("Enter new gold", roundGold: true), v => draft = draft with { Gold = v });
                    break;
                case 6:
                {
                    var capacity = ReadStoredDecimal("Enter new inventory capacity");
                    if (!capacity.HasValue)
                    {
                        DisplayFieldEditCancelled();
                        break;
                    }

                    if (!ValidateCapacity(player.Inventory, capacity.Value))
                        break;

                    draft = draft with { Capacity = capacity.Value };
                    break;
                }
                case 7:
                {
                    if (!hasChanges)
                    {
                        _outputManager.WriteLine("No changes to save.");
                        return;
                    }

                    if (!ValidateDraft(draft) || !ValidateCapacity(player.Inventory, draft.Capacity))
                        break;

                    _outputManager.WriteLine("\n=== Proposed Player Changes ===", ConsoleColor.Cyan);
                    DisplayDraft(draft, archetypeName);
                    DisplayCapacity(player.Inventory, draft.Capacity);

                    if (draft.ArchetypeId != original.ArchetypeId || draft.Level != original.Level)
                        _outputManager.WriteLine("Archetype statistics and skills will be reconstructed at the saved level on the next gameplay load. Maximum health, gold and inventory remain independently configured.", ConsoleColor.Yellow);

                    if (!_inputManager.ConfirmAction($"saving changes to player [{original.Name}] (ID: {player.Id})"))
                    {
                        _outputManager.WriteLine("Save cancelled. Changes remain unsaved.", ConsoleColor.Yellow);
                        break;
                    }

                    try
                    {
                        // Pass scalar values only. Never attach or mutate the menu snapshot.
                        _playerDao.UpdatePlayerDefinition(player.Id, original, draft);
                    }
                    catch (Exception ex) when (IsExpectedFailure(ex))
                    {
                        _outputManager.WriteLine($"Player update failed: {ex.Message}", ConsoleColor.Red);
                        return;
                    }

                    _outputManager.WriteLine($"Changes to player [{draft.Name}] saved successfully.", ConsoleColor.Green);
                    return;
                }
                case 0:
                    if (hasChanges && !_inputManager.ConfirmAction($"discarding unsaved changes to [{original.Name}]"))
                        break;

                    _outputManager.WriteLine("Player editing cancelled. No changes were saved.", ConsoleColor.Yellow);
                    return;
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
        _outputManager.WriteLine($"Archetype: {player.Archetype.Name}, Level: {player.Level}");
        _outputManager.WriteLine($"Gold: {player.Inventory.Gold:0.00}, Items: {player.Inventory.Items.Count}, Rune stacks: {player.Inventory.Runes.Count}, Ingredient stacks: {player.Inventory.Ingredients.Count}");
        _outputManager.WriteLine("WARNING: This permanently deletes the player and their inventory record.", ConsoleColor.Yellow);
        _outputManager.WriteLine("Gold, rune copies and ingredients will be lost. Physical items will be released without equipment or rune attachments.", ConsoleColor.Yellow);

        if (!_inputManager.ConfirmAction($"deletion of player [{player.Name}] (ID: {player.Id})"))
        {
            _outputManager.WriteLine($"Deletion cancelled. Player [{player.Name}] was not deleted.", ConsoleColor.Yellow);
            return;
        }

        try
        {
            _playerDao.DeletePlayer(player);
            _outputManager.WriteLine($"Player [{player.Name}] deleted successfully.", ConsoleColor.Green);
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Player deletion failed: {ex.Message}", ConsoleColor.Red);
        }
    }

    private Player? SelectPlayer(string action)
    {
        List<Player> players;
        try
        {
            players = _playerDao.GetAllPlayers();
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Players could not be loaded: {ex.Message}", ConsoleColor.Red);
            return null;
        }

        if (players.Count == 0)
        {
            _outputManager.WriteLine($"No players available to {action}.", ConsoleColor.Yellow);
            return null;
        }

        // The browse query does not include inventory items. Do not display a misleading weight.
        var selected = _inputManager.Selector(players,
            p => $"{p.Name} (ID: {p.Id}) [Level {p.Level} {p.Archetype.Name}] - Health: {p.MaxHealth}",
            $"Select a player to {action}", p => ColorfulToStringHelper.GetArchetypeColor(p.Archetype));

        if (selected == null)
        {
            _outputManager.WriteLine("Player selection cancelled.", ConsoleColor.Yellow);
            return null;
        }

        if (selected.Id <= 0 || !players.Any(p => p.Id == selected.Id))
        {
            _outputManager.WriteLine("The selected player is no longer available.", ConsoleColor.Yellow);
            return null;
        }

        try
        {
            var player = _playerDao.GetPlayerByIdNoTracking(selected.Id);
            if (player == null || player.Id != selected.Id)
            {
                _outputManager.WriteLine("Player is no longer available.", ConsoleColor.Yellow);
                return null;
            }

            if (player.Inventory == null || player.Inventory.Id <= 0 || player.Archetype == null ||
                player.ArchetypeId <= 0 || player.Archetype.Id != player.ArchetypeId)
            {
                _outputManager.WriteLine("The player has an invalid inventory or archetype association.", ConsoleColor.Yellow);
                return null;
            }

            return player;
        }
        catch (Exception ex) when (IsExpectedFailure(ex))
        {
            _outputManager.WriteLine($"Player could not be loaded: {ex.Message}", ConsoleColor.Red);
            return null;
        }
    }

    private Archetype? SelectArchetype(List<Archetype> archetypes, string prompt)
    {
        var selected = _inputManager.Selector(archetypes, ColorfulToStringHelper.ArchetypeToString, prompt,
            ColorfulToStringHelper.GetArchetypeColor);

        if (selected == null)
            return null;

        var archetype = selected.Id > 0 ? archetypes.FirstOrDefault(a => a.Id == selected.Id) : null;
        if (archetype == null)
            _outputManager.WriteLine("The selected archetype is no longer available.", ConsoleColor.Yellow);

        return archetype;
    }

    private bool ValidateDraft(PlayerDefinitionValues draft)
    {
        if (PlayerDefinitionRules.GetError(draft) is not { } error)
            return true;

        _outputManager.WriteLine(error, ConsoleColor.Yellow);
        return false;
    }

    private bool ValidateCapacity(Inventory inventory, decimal capacity)
    {
        if (InventoryCapacityRules.GetCapacityChangeError(inventory, capacity) is not { } error)
            return true;

        _outputManager.WriteLine(error.Message, ConsoleColor.Yellow);
        return false;
    }

    private void DisplayDraft(PlayerDefinitionValues draft, string archetypeName)
    {
        _outputManager.WriteLine($"Name: {draft.Name}");
        _outputManager.WriteLine($"Archetype: {archetypeName}");
        _outputManager.WriteLine($"Level: {draft.Level}");
        _outputManager.WriteLine($"Health: {draft.MaxHealth}");
        _outputManager.WriteLine($"Gold: {draft.Gold:0.00}");
        _outputManager.WriteLine($"Inventory capacity: {draft.Capacity:0.00}");
    }

    private void DisplayCapacity(Inventory inventory, decimal capacity)
    {
        decimal weight = InventoryCapacityRules.GetCarryingWeight(inventory);
        _outputManager.WriteLine($"Equipment weight: {weight:0.00} / {capacity:0.00}",
            weight > capacity ? ConsoleColor.Yellow : ConsoleColor.White);

        if (capacity < 0)
        {
            _outputManager.WriteLine("Inventory capacity cannot be negative.", ConsoleColor.Yellow);
            return;
        }

        int limit = InventoryCapacityRules.GetConsumableLimit(capacity);
        _outputManager.WriteLine($"Consumable limit: {limit} per type");

        foreach (var group in inventory.Items.OfType<Consumable>().GroupBy(c => c.ConsumableType))
        {
            int count = group.Count();
            _outputManager.WriteLine($"  {group.Key}: {count}/{limit}", count >= limit ? ConsoleColor.Yellow : ConsoleColor.White);
        }
    }

    private string? ReadName(string prompt)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);
            if (input == null)
                return null;

            if (!string.IsNullOrWhiteSpace(input))
                return input.Trim();

            _outputManager.WriteLine("Player name cannot be empty.", ConsoleColor.Yellow);
        }
    }

    private int? ReadPositiveInt(string prompt, int max = int.MaxValue)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);
            if (input == null)
                return null;

            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.CurrentCulture, out int value) && value >= 1 && value <= max)
                return value;

            _outputManager.WriteLine($"Enter a whole number between 1 and {max}.", ConsoleColor.Yellow);
        }
    }

    private decimal? ReadStoredDecimal(string prompt, bool roundGold = false)
    {
        while (true)
        {
            var input = _inputManager.ReadOptionalString(prompt);
            if (input == null)
                return null;

            if (decimal.TryParse(input, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal value) && value >= 0M)
            {
                // Keep the existing gold rounding policy; capacity must be exact.
                decimal proposed = roundGold ? GoldCalculator.Round(value) : value;
                if (PlayerDefinitionRules.IsStoredDecimal(proposed))
                    return proposed;
            }

            _outputManager.WriteLine(roundGold
                ? $"Enter nonnegative gold that fits within {PlayerDefinitionRules.MaximumStoredDecimal} after rounding."
                : $"Enter a nonnegative value within {PlayerDefinitionRules.MaximumStoredDecimal} with at most two decimal places.", ConsoleColor.Yellow);
        }
    }

    private void EditValue<T>(Func<T?> read, Action<T> apply) where T : struct
    {
        var value = read();
        if (value.HasValue)
            apply(value.Value);
        else
            DisplayFieldEditCancelled();
    }

    private static bool IsExpectedFailure(Exception ex) =>
        ex is ArgumentException or InvalidOperationException or InventoryException or RuneException or OverflowException;

    private void DisplayCreationCancelled() =>
        _outputManager.WriteLine("Player creation cancelled. No player was created.", ConsoleColor.Yellow);

    private void DisplayFieldEditCancelled() =>
        _outputManager.WriteLine("Field edit cancelled. Previous value retained.", ConsoleColor.Yellow);
}