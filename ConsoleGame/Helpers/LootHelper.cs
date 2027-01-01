using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Helpers;

public class LootHelper(IIoManager ioManager, ILootService lootService, ILogger<LootHelper> logger) : ILootHelper
{
    private readonly IIoManager _ioManager = ioManager ?? throw new ArgumentNullException(nameof(ioManager));
    private readonly ILootService _lootService = lootService ?? throw new ArgumentNullException(nameof(lootService));
    private readonly ILogger<LootHelper> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <summary>
    /// Examines and collects outstanding loot from a defeated monster
    /// in the player's current adventure room.
    /// </summary>
    public void Examine(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        Examine(
            session.Player,
            session.CurrentFloor.Level,
            false,
            monster => _lootService.LootMonster(session, monster, collectTreasure: true));
    }

    /// <summary>
    /// Examines and collects outstanding loot from a defeated monster
    /// in the player's current dungeon room.
    /// </summary>
    public void Examine(DungeonSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        Examine(
            session.Player,
            session.Dungeon.Level,
            true,
            monster => _lootService.LootMonster(session, monster, collectTreasure: true));
    }

    /// <summary>
    /// Handles monster selection, selection validation, loot collection,
    /// and player feedback for either exploration mode.
    /// </summary>
    private void Examine(IPlayer player, int explorationLevel, bool isDungeon, Action<IMonster> collectLoot)
    {
        var currentRoom = player.CurrentRoom
                          ?? throw new InvalidOperationException("Current room is null.");

        var monsters = currentRoom.Monsters
            .Where(monster => monster.CurrentHealth <= 0)
            .ToList();

        if (monsters.Count == 0)
        {
            _ioManager.OutputManager.WriteLine(
                "\nThere are no monsters to examine.",
                ConsoleColor.Yellow);

            return;
        }

        _ioManager.OutputManager.WriteLine();

        var selection = _ioManager.InputManager.Selector(
            monsters,
            monster => monster.Name,
            "Select a monster to examine");

        if (selection == null)
        {
            _ioManager.OutputManager.WriteLine(
                "\nMonster inspection cancelled.",
                ConsoleColor.Yellow);

            return;
        }

        var selectionAvailable =
            ReferenceEquals(player.CurrentRoom, currentRoom) &&
            monsters.Any(monster => ReferenceEquals(monster, selection)) &&
            currentRoom.Monsters.Any(monster => ReferenceEquals(monster, selection)) &&
            selection.CurrentHealth <= 0;

        if (!selectionAvailable)
        {
            _ioManager.OutputManager.WriteLine(
                "\nThe selected monster is no longer available to examine.",
                ConsoleColor.Yellow);

            return;
        }

        try
        {
            collectLoot(selection);
        }
        catch (TreasureException ex)
        {
            if (isDungeon)
            {
                _logger.LogWarning(ex,
                    "Treasure collection failed for player {PlayerName}. Player ID: {PlayerId}, Dungeon: {DungeonLevel}, Room: {RoomName}, Monster: {MonsterName}",
                    player.Name, player.Id, explorationLevel,
                    player.CurrentRoom?.Name, selection.Name);
            }
            else
            {
                _logger.LogWarning(ex,
                    "Treasure collection failed for player {PlayerName}. Player ID: {PlayerId}, Floor: {FloorLevel}, Room: {RoomName}, Monster: {MonsterName}",
                    player.Name, player.Id, explorationLevel,
                    player.CurrentRoom?.Name, selection.Name);
            }

            _ioManager.OutputManager.WriteLine(
                $"\n{ex.Message}",
                ConsoleColor.Red);
        }
        finally
        {
            DisplayPlayerActionItems(player);
            _ioManager.OutputManager.Display();
        }
    }

    private void DisplayPlayerActionItems(IPlayer player)
    {
        if (player.ActionItems.Count == 0)
            return;

        _ioManager.OutputManager.WriteLine();

        foreach (var kvp in player.ActionItems)
        {
            _ioManager.OutputManager.WriteLine(
                kvp.Value,
                ConsoleColor.Magenta);
        }

        player.ClearActionItems();
    }
    
    public void CollectRemainingRewards(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        try
        {
            _lootService.CollectRemainingRewards(session);
        }
        finally
        {
            DisplayPlayerActionItems(session.Player);
            _ioManager.OutputManager.Display();
        }
    }

    public void CollectRemainingRewards(DungeonSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        try
        {
            _lootService.CollectRemainingRewards(session);
        }
        finally
        {
            DisplayPlayerActionItems(session.Player);
            _ioManager.OutputManager.Display();
        }
    }
}