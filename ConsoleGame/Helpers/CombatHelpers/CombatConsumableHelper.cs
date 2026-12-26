using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Helpers.CombatHelpers;

public class CombatConsumableHelper(
    IInputManager inputManager,
    IOutputManager outputManager,
    ILogger<CombatConsumableHelper> logger)
{
    private readonly IInputManager
        _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));

    private readonly IOutputManager _outputManager =
        outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    private readonly ILogger<CombatConsumableHelper>
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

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

        _outputManager.WriteLine();

        var item = _inputManager.SelectItem("Select a consumable to use", consumables);

        if (item == null)
        {
            _logger.LogTrace("Player {PlayerName} cancelled consumable selection.",
                player.Name);

            return false;
        }

        if (item is Consumable consumable)
        {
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
                    case ModelEnums.ConsumableType.Durability:
                    {
                        if (!UseDurabilityConsumable(player, consumable))
                            return false;

                        break;
                    }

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
        }

        OutputActionItems(player);
        return true;
    }

    private bool UseDurabilityConsumable(Player player, Consumable consumable)
    {
        var items = player.Inventory.Items.Where(i => i is IEquippable &&
                                                      i.Durability is > 0 and < Item.MAX_DURABILITY).ToList();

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

        _outputManager.WriteLine();

        var target = _inputManager.SelectItem("Select an item to increase durability", items);

        if (target == null)
        {
            _logger.LogTrace(
                "Player {PlayerName} cancelled target selection for durability consumable {ConsumableName}.",
                player.Name, consumable.Name);

            return false;
        }

        var durabilityBefore = target.Durability;

        consumable.UseOn(target);

        _logger.LogDebug(
            "Player {PlayerName} used durability consumable {ConsumableName} on item {ItemName}. Item ID: {ItemId}, Durability before: {DurabilityBefore}, Durability after: {DurabilityAfter}",
            player.Name, consumable.Name, target.Name, target.Id, durabilityBefore, target.Durability);

        return true;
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