using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Coordinates the presentation of combatant information,
/// pending combat actions, and available player actions.
/// </summary>
public class CombatDisplayHelper(CombatActionDisplayHelper actionDisplayHelper, CombatMenuDisplayHelper menuDisplayHelper)
{
    private readonly CombatActionDisplayHelper _actionDisplayHelper = actionDisplayHelper ?? throw new ArgumentNullException(nameof(actionDisplayHelper));
    private readonly CombatMenuDisplayHelper _menuDisplayHelper = menuDisplayHelper ?? throw new ArgumentNullException(nameof(menuDisplayHelper));

    /// <summary>
    /// Displays pending combat actions, optionally including
    /// the combat results heading.
    /// </summary>
    public bool DisplayActionItems(Player player, List<Monster> monsters, bool includeHeading = true)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(monsters);

        return _actionDisplayHelper.DisplayActionItems(player, monsters, includeHeading);
    }

    /// <summary>
    /// Displays the available player actions in their supplied order.
    /// </summary>
    public void DisplayOptions(IEnumerable<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _menuDisplayHelper.DisplayOptions(options);
    }
}