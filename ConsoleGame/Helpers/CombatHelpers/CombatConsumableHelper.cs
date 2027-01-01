using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Handles consumable selection, repair target selection,
/// consumable execution, and result presentation during combat.
/// </summary>
public class CombatConsumableHelper(
    IInputManager inputManager,
    IOutputManager outputManager,
    ILogger<CombatConsumableHelper> logger)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly ILogger<CombatConsumableHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <summary>
    /// Attempts to use a consumable during combat.
    /// Returns false when selection is cancelled, unavailable, or unsuccessful.
    /// </summary>
    public bool UseConsumable(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        var consumables = player.Inventory.Items.Where(i => i is Consumable).ToList();

        _logger.LogTrace(
            "Evaluated available consumables for player {PlayerName}. Available consumables: {ConsumableCount}",
            player.Name, consumables.Count);

        if (consumables.Count == 0)
        {
            _logger.LogDebug("No consumables available for player {PlayerName}.",
                player.Name);

            _outputManager.WriteLine("No consumables available for use.", ConsoleColor.Red);

            return false;
        }

        _outputManager.WriteLine("\n=== Use Consumable ===", ConsoleColor.Cyan);

        var item = _inputManager.SelectItem("Select a consumable to use", consumables);

        if (item == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled consumable selection.",
                player.Name);

            _outputManager.WriteLine("Consumable selection cancelled.", ConsoleColor.Yellow);

            return false;
        }

        // Validate the selected runtime item before applying any effects.
        if (item is not Consumable consumable ||
            !ContainsReference(consumables, item) ||
            !ContainsReference(player.Inventory.Items, item))
        {
            DisplayInvalidConsumableSelection(player, item);

            return false;
        }

        _logger.LogTrace(
            "Player {PlayerName} selected consumable {ConsumableName}. Consumable type: {ConsumableType}, Power: {ConsumablePower}, Remaining uses: {Durability}",
            player.Name, consumable.Name, consumable.ConsumableType, consumable.Power, consumable.Durability);

        var usesBefore = consumable.Durability;
        var healthBefore = player.CurrentHealth;
        var resourceBefore = player.Archetype.CurrentResource;

        try
        {
            switch (consumable.ConsumableType)
            {
                case ConsumableType.Durability:
                    if (!UseDurabilityConsumable(player, consumable))
                        return false;

                    break;

                default:
                    consumable.UseOn(player);
                    break;
            }

            _logger.LogDebug(
                "Player {PlayerName} successfully used consumable {ConsumableName}. Consumable type: {ConsumableType}, Power: {ConsumablePower}, Uses before: {UsesBefore}, Uses after: {UsesAfter}, Health before: {HealthBefore}, Health after: {HealthAfter}, Resource before: {ResourceBefore}, Resource after: {ResourceAfter}",
                player.Name, consumable.Name, consumable.ConsumableType, consumable.Power,
                usesBefore, consumable.Durability, healthBefore, player.CurrentHealth,
                resourceBefore, player.Archetype.CurrentResource);
        }
        catch (Exception ex) when (
            ex is ItemDurabilityException
                or InvalidTargetException)
        {
            _logger.LogDebug(ex,
                "Failed to use consumable {ConsumableName} for player {PlayerName}. Consumable type: {ConsumableType}, Reason: {Reason}",
                consumable.Name, player.Name, consumable.ConsumableType, ex.Message);

            _outputManager.WriteLine($"\nUnable to use {consumable.Name}.", ConsoleColor.Red);
            _outputManager.WriteLine(ex.Message, ConsoleColor.Red);

            return false;
        }

        OutputActionItems(player);

        return true;
    }

    /// <summary>
    /// Selects and repairs eligible equipment using a durability consumable.
    /// Does not consume the item when target selection is cancelled or invalid.
    /// </summary>
    private bool UseDurabilityConsumable(Player player, Consumable consumable)
    {
        var items = player.Inventory.Items.Where(IsRepairableEquipment).ToList();

        _logger.LogTrace(
            "Evaluated durability consumable targets for player {PlayerName}. Consumable: {ConsumableName}, Available targets: {TargetCount}",
            player.Name, consumable.Name, items.Count);

        if (items.Count == 0)
        {
            _logger.LogDebug(
                "No equipment available for durability consumable {ConsumableName} for player {PlayerName}.",
                consumable.Name, player.Name);

            _outputManager.WriteLine($"\nNo items available to use {consumable.Name} on.", ConsoleColor.Red);

            return false;
        }

        _outputManager.WriteLine("\n=== Repair Equipment ===", ConsoleColor.Cyan);

        var target = _inputManager.SelectItem("Select an item to increase durability", items);

        if (target == null)
        {
            _logger.LogTrace(
                "Player {PlayerName} cancelled target selection for durability consumable {ConsumableName}.",
                player.Name, consumable.Name);

            _outputManager.WriteLine("Repair target selection cancelled.", ConsoleColor.Yellow);

            return false;
        }

        // Revalidate ownership in case the consumable became unavailable
        // while equipment selection was in progress.
        if (!ContainsReference(player.Inventory.Items, consumable))
        {
            DisplayInvalidConsumableSelection(player, consumable);

            return false;
        }

        // The target must still belong to the player, must have been offered,
        // and must remain eligible for durability restoration.
        if (!ContainsReference(items, target) ||
            !ContainsReference(player.Inventory.Items, target) ||
            !IsRepairableEquipment(target))
        {
            _logger.LogDebug(
                "Selected durability consumable target {ItemName} is no longer available for player {PlayerName}. Consumable: {ConsumableName}, Item ID: {ItemId}",
                target.Name, player.Name, consumable.Name, target.Id);

            _outputManager.WriteLine($"{target.Name} is not available for repair.", ConsoleColor.Red);

            return false;
        }

        var durabilityBefore = target.Durability;

        consumable.UseOn(target);

        _logger.LogDebug(
            "Player {PlayerName} used durability consumable {ConsumableName} on item {ItemName}. Item ID: {ItemId}, Durability before: {DurabilityBefore}, Durability after: {DurabilityAfter}",
            player.Name, consumable.Name, target.Name, target.Id, durabilityBefore, target.Durability);

        return true;
    }

    /// <summary>
    /// Determines whether an item is currently eligible for durability restoration.
    /// </summary>
    private static bool IsRepairableEquipment(Item item) =>
        item is IEquippable &&
        item.Durability is > 0 and < Item.MAX_DURABILITY;

    /// <summary>
    /// Checks runtime item identity rather than persisted IDs or item names.
    /// </summary>
    private static bool ContainsReference(IEnumerable<Item> items, Item selected) =>
        items.Any(item => ReferenceEquals(item, selected));

    private void DisplayInvalidConsumableSelection(Player player, Item item)
    {
        _logger.LogDebug(
            "Selected consumable {ItemName} is no longer available for player {PlayerName}. Item ID: {ItemId}",
            item.Name, player.Name, item.Id);

        _outputManager.WriteLine($"{item.Name} is not available for use.", ConsoleColor.Red);
    }

    /// <summary>
    /// Displays pending player action messages in their original sequence order.
    /// Clears messages only after the output has been successfully displayed.
    /// </summary>
    private void OutputActionItems(Player player)
    {
        var actions = player.ActionItems
            .OrderBy(action => action.Key)
            .ToList();

        if (actions.Count > 0)
        {
            _outputManager.WriteLine("\n=== Combat Results ===", ConsoleColor.Cyan);

            foreach (var action in actions)
            {
                _outputManager.WriteLine(action.Value, ConsoleColor.Cyan);
            }
        }

        _outputManager.Display();

        player.ClearActionItems();
    }
}