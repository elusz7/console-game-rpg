using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Helpers.CombatHelpers;

/// <summary>
/// Handles the presentation of the player's combat action menu.
/// </summary>
public class CombatMenuDisplayHelper(IOutputManager outputManager)
{
    private readonly IOutputManager _outputManager =
        outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    /// <summary>
    /// Displays the available combat actions as a numbered menu.
    /// </summary>
    public void DisplayOptions(IEnumerable<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _outputManager.WriteLine("\n=== Combat Actions ===", ConsoleColor.Cyan);

        var index = 1;

        foreach (var option in options)
        {
            _outputManager.WriteLine($"{index}. {option}", ConsoleColor.Yellow);
            index++;
        }

        if (index == 1)
        {
            _outputManager.WriteLine(
                "No combat actions are available.",
                ConsoleColor.Yellow);
        }
    }
}