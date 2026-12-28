using ConsoleGameEntities.Models.Items;

namespace ConsoleGame.Managers.Interfaces;

public interface IInputManager
{
    // Low-level keyboard input
    ConsoleKeyInfo ReadKey();

    // Menu navigation and selection
    int ReadMenuChoice(int maxValue, bool allowBack = false);
    int? ReadSelection(string prompt, int count);

    // Numeric input
    int ReadBoundedInt(string prompt, int min, int max = int.MaxValue);
    decimal ReadBoundedDecimal(string prompt, decimal min, decimal max = decimal.MaxValue);

    // Text input
    string ReadString(string prompt, string[]? validation = null);
    string? ReadOptionalString(string prompt, string[]? validation = null);

    // Enum selection
    T GetEnumChoice<T>(string prompt) where T : Enum;
    T? GetOptionalEnumChoice<T>(string prompt) where T : struct, Enum;

    // Collection interaction
    T? Selector<T>(List<T> items, Func<T, string> displayTextSelector, string prompt,
        Func<T, ConsoleColor>? colorSelector = null);

    T? Viewer<T>(List<T> items, Func<T, string> displayTextSelector, string prompt,
        Func<T, ConsoleColor>? colorSelector = null);

    // Item interaction
    Item? SelectItem(string prompt, List<Item> items, string? purpose = null);

    // Confirmation
    bool LoopAgain(string action);
    bool ConfirmAction(string action);

    // Editing
    int DisplayEditMenu(List<string> properties);
}