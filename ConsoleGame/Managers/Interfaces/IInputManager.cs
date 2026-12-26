using ConsoleGameEntities.Models.Items;

namespace ConsoleGame.Managers.Interfaces;

public interface IInputManager
{
    ConsoleKeyInfo ReadKey();
    int ReadMenuKey(int maxValue);
    int ReadInt(string prompt, int? max = null, bool cancel = false);
    decimal ReadDecimal(string prompt);
    string ReadString(string prompt, string[]? validation = null);

    // New opt-in contracts; legacy methods retain their return values.
    int ReadMenuChoice(int maxValue, bool allowBack = false);
    int ReadBoundedInt(string prompt, int min, int max = int.MaxValue);
    decimal ReadBoundedDecimal(string prompt, decimal min, decimal max = decimal.MaxValue);
    int? ReadSelection(string prompt, int count);
    string? ReadOptionalString(string prompt, string[]? validation = null);
    T? GetOptionalEnumChoice<T>(string prompt) where T : struct, Enum;

    T? Selector<T>(List<T> items, Func<T, string> displayTextSelector, string prompt,
        Func<T, ConsoleColor>? colorSelector = null);

    T? Viewer<T>(List<T> items, Func<T, string> displayTextSelector, string prompt,
        Func<T, ConsoleColor>? colorSelector = null);

    Item? SelectItem(string prompt, List<Item> items, string? purpose = null);
    bool LoopAgain(string action);
    bool ConfirmAction(string action);
    T GetEnumChoice<T>(string prompt) where T : Enum;
    int DisplayEditMenu(List<string> properties);
}