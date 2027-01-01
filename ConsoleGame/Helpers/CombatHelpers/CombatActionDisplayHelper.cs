using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Collects, orders, and displays pending combat action messages.
/// </summary>
public class CombatActionDisplayHelper(IOutputManager outputManager)
{
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    /// <summary>
    /// Displays pending action messages from the player and monsters
    /// in their original sequence order, then clears their message collections.
    /// Returns true when action messages were displayed.
    /// </summary>
    public bool DisplayActionItems(Player player, List<Monster> monsters, bool includeHeading = true)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);

        var actions = new List<KeyValuePair<long, string>>(player.ActionItems);

        foreach (var monster in monsters)
        {
            actions.AddRange(monster.ActionItems);
        }

        if (actions.Count == 0)
            return false;

        if (includeHeading)
            _outputManager.WriteLine("\n=== Combat Results ===", ConsoleColor.Cyan);

        foreach (var action in actions.OrderBy(a => a.Key))
        {
            _outputManager.WriteLine(action.Value, ConsoleColor.Cyan);
        }

        // Clear pending messages only after all output succeeds.
        player.ClearActionItems();

        foreach (var monster in monsters)
        {
            monster.ClearActionItems();
        }

        return true;
    }
}