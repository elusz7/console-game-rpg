using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Coordinates the display of combat menus and pending combat actions.
/// </summary>
public class CombatDisplayHelper(CombatActionDisplayHelper actionDisplayHelper, CombatMenuDisplayHelper menuDisplayHelper)
{
    private readonly CombatActionDisplayHelper _actionDisplayHelper = actionDisplayHelper ?? throw new ArgumentNullException(nameof(actionDisplayHelper));
    private readonly CombatMenuDisplayHelper _menuDisplayHelper = menuDisplayHelper ?? throw new ArgumentNullException(nameof(menuDisplayHelper));

    public void DisplayActionItems(Player player, List<Monster> monsters)
    {
        _actionDisplayHelper.DisplayActionItems(player, monsters);
    }

    public void DisplayOptions(IEnumerable<string> options)
    {
        _menuDisplayHelper.DisplayOptions(options);
    }
}