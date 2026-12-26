using ConsoleGame.Exceptions;
using ConsoleGameEntities.Models.Items;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Managers;

public class InputManager(IOutputManager outputManager, IConsoleTerminal terminal) : IInputManager
{
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IConsoleTerminal _terminal = terminal ?? throw new ArgumentNullException(nameof(terminal));

    private string ReadLine() => _terminal.ReadLine()?.Trim() ?? throw new InputClosedException();

    public ConsoleKeyInfo ReadKey()
    {
        if (!_terminal.IsInputRedirected)
        {
            try { return _terminal.ReadKey(true); }
            catch (InvalidOperationException) when (_terminal.IsInputRedirected) { }
        }

        while (true)
        {
            var input = ReadLine();
            if (input.Length == 0) return new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false);
            if (TryParseKey(input, out var key)) return key;
            Error("Enter a single key or an arrow direction (left/right/up/down).");
        }
    }

    private static bool TryParseKey(string input, out ConsoleKeyInfo key)
    {
        key = default;
        var arrow = input.ToLowerInvariant() switch
        {
            "left" => ConsoleKey.LeftArrow, "right" => ConsoleKey.RightArrow,
            "up" => ConsoleKey.UpArrow, "down" => ConsoleKey.DownArrow,
            _ => (ConsoleKey?)null
        };
        if (arrow.HasValue)
        {
            key = new ConsoleKeyInfo('\0', arrow.Value, false, false, false);
            return true;
        }
        if (input.Length != 1) return false;
        char c = input[0];
        char upper = char.ToUpperInvariant(c);
        var code = upper is >= 'A' and <= 'Z' or >= '0' and <= '9' ? (ConsoleKey)upper : (ConsoleKey)0;
        key = new ConsoleKeyInfo(c, code, false, false, false);
        return true;
    }

    private void Error(string message)
    {
        _outputManager.WriteLine(message, ConsoleColor.Red);
        _outputManager.Display();
    }

    public int ReadMenuKey(int maxValue) => ReadMenuChoice(maxValue);

    public int ReadMenuChoice(int maxValue, bool allowBack = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxValue, 1);
        int min = allowBack ? 0 : 1;
        _outputManager.Display();
        if (maxValue > 9 || _terminal.IsInputRedirected)
            return ReadBoundedInt($"Select an option ({min}-{maxValue}): ", min, maxValue);

        while (true)
        {
            var key = ReadKey();
            if (key.KeyChar is >= '0' and <= '9')
            {
                int choice = key.KeyChar - '0';
                if (choice >= min && choice <= maxValue) return choice;
            }
            Error($"\nInvalid selection. Please enter a number between {min} and {maxValue}.");
        }
    }

    public int ReadInt(string prompt, int? max = null, bool cancel = false)
    {
        int upper = max ?? int.MaxValue;
        ArgumentOutOfRangeException.ThrowIfLessThan(upper, 1, nameof(max));
        return ReadInteger(prompt, 1, upper, cancel, false);
    }

    public int ReadBoundedInt(string prompt, int min, int max = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, min);
        return ReadInteger(prompt, min, max, false, false);
    }

    public int? ReadSelection(string prompt, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
        {
            EmptyList(true);
            return null;
        }
        int choice = ReadInteger($"{prompt} (0 to cancel): ", 1, count, true, true);
        return choice <= 0 ? null : choice;
    }

    private int ReadInteger(string prompt, int min, int max, bool legacyCancel, bool zeroCancel)
    {
        while (true)
        {
            _outputManager.Write(prompt);
            _outputManager.Display();
            if (int.TryParse(ReadLine(), out int value) &&
                ((value >= min && value <= max) || (legacyCancel && value == -1) || (zeroCancel && value == 0))) return value;
            string cancel = zeroCancel ? " (0 or -1 to cancel)" : legacyCancel ? " (-1 to cancel)" : "";
            prompt = $"Invalid input. Enter an integer between {min} and {max}{cancel}: ";
        }
    }

    public decimal ReadDecimal(string prompt) => ReadBoundedDecimal(prompt, 0M);

    public decimal ReadBoundedDecimal(string prompt, decimal min, decimal max = decimal.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, min);
        while (true)
        {
            _outputManager.Write(prompt);
            _outputManager.Display();
            if (decimal.TryParse(ReadLine(), out var value) && value >= min && value <= max) return value;
            prompt = $"Invalid input. Enter a decimal between {min} and {max}: ";
        }
    }

    public string ReadString(string prompt, string[]? validation = null) => ReadText(prompt, validation, false)!;

    public string? ReadOptionalString(string prompt, string[]? validation = null) => ReadText(prompt + " (/cancel to cancel): ", validation, true);

    private string? ReadText(string prompt, string[]? validation, bool allowCancel)
    {
        if (validation != null && !validation.Any(v => !string.IsNullOrWhiteSpace(v)))
            throw new ArgumentException("Validation must contain at least one nonempty value.", nameof(validation));
        if (allowCancel && validation?.Any(v => string.Equals(v, "/cancel", StringComparison.OrdinalIgnoreCase)) == true)
            throw new ArgumentException("/cancel is reserved for cancellation.", nameof(validation));
        while (true)
        {
            _outputManager.Write(prompt);
            _outputManager.Display();
            var input = ReadLine();
            if (allowCancel && string.Equals(input, "/cancel", StringComparison.OrdinalIgnoreCase)) return null;
            if (input.Length > 0 && (validation == null || validation.Any(v => string.Equals(v, input, StringComparison.OrdinalIgnoreCase)))) return input;
            prompt = validation == null ? "Invalid input. Enter nonempty text: " : $"Invalid input. Enter one of: {string.Join(", ", validation)}: ";
            if (allowCancel) prompt += "(/cancel to cancel) ";
        }
    }

    private void EmptyList(bool selection)
    {
        _outputManager.WriteLine(selection ? "No items available to select." : "No items available to display.", ConsoleColor.Yellow);
        _outputManager.Display();
    }

    private T? Browse<T>(List<T> items, Func<T, string> displayTextSelector, string prompt, Func<T, ConsoleColor>? colorSelector, bool selection)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(displayTextSelector);
        if (items.Count == 0)
        {
            EmptyList(selection);
            return default;
        }
        if (items.Count >= 13) return Paginate(items, displayTextSelector, prompt, colorSelector, selection);
        RenderItems(items, displayTextSelector, colorSelector);
        if (!selection)
        {
            _outputManager.WriteLine();
            return default; // Preserve legacy viewer buffering.
        }
        int? choice = ReadSelection(prompt, items.Count);
        return choice.HasValue ? items[choice.Value - 1] : default;
    }

    private void RenderItems<T>(List<T> items, Func<T, string> displayTextSelector, Func<T, ConsoleColor>? colorSelector)
    {
        for (int i = 0; i < items.Count; i++)
            _outputManager.WriteLine($"{i + 1}. {displayTextSelector(items[i])}", colorSelector?.Invoke(items[i]) ?? ConsoleColor.White);
    }

    private T? Paginate<T>(List<T> items, Func<T, string> displayTextSelector, string prompt, Func<T, ConsoleColor>? colorSelector, bool selection)
    {
        const int pageSize = 9;
        int page = 0;
        int pages = (items.Count - 1) / pageSize + 1;
        while (true)
        {
            var pageItems = items.Skip(page * pageSize).Take(pageSize).ToList();
            _outputManager.WriteLine("=== List ===", ConsoleColor.Cyan);
            RenderItems(pageItems, displayTextSelector, colorSelector);
            _outputManager.WriteLine($"\nPage {page + 1} of {pages}", ConsoleColor.DarkGreen);
            _outputManager.WriteLine("Use left/right arrows (or type left/right when redirected) to navigate.");
            if (selection) _outputManager.WriteLine($"Enter 1-{pageItems.Count} to select: {prompt}");
            _outputManager.WriteLine("0 or Q to exit.");
            _outputManager.Display();
            while (true)
            {
                var key = ReadKey();
                if (key.Key == ConsoleKey.Q || key.KeyChar == '0')
                {
                    _outputManager.Clear();
                    return default;
                }
                if (key.Key is ConsoleKey.RightArrow or ConsoleKey.DownArrow)
                {
                    if (page == pages - 1) { Error("Already on the last page."); continue; }
                    page++;
                    break;
                }
                if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.UpArrow)
                {
                    if (page == 0) { Error("Already on the first page."); continue; }
                    page--;
                    break;
                }
                if (selection && key.KeyChar is >= '1' and <= '9')
                {
                    int choice = key.KeyChar - '0';
                    if (choice <= pageItems.Count) return pageItems[choice - 1];
                }
                Error(selection ? $"Invalid selection. Enter 1-{pageItems.Count}, an arrow, or 0/Q." : "Invalid input. Use an arrow or 0/Q.");
            }
            _outputManager.Clear();
        }
    }

    public T? Selector<T>(List<T> items, Func<T, string> displayTextSelector, string prompt, Func<T, ConsoleColor>? colorSelector = null)
        => Browse(items, displayTextSelector, prompt, colorSelector, true);

    public T? Viewer<T>(List<T> items, Func<T, string> displayTextSelector, string prompt, Func<T, ConsoleColor>? colorSelector = null)
        => Browse(items, displayTextSelector, prompt, colorSelector, false);

    public T? GetOptionalEnumChoice<T>(string prompt) where T : struct, Enum
    {
        var values = Enum.GetValues<T>().ToList();
        RenderItems(values, value => value.ToString(), null);
        int? choice = ReadSelection(prompt, values.Count);
        return choice.HasValue ? values[choice.Value - 1] : null;
    }

    public Item? SelectItem(string prompt, List<Item> items, string? purpose = null)
    {
        return Selector(
            items,
            i =>
            {
                decimal? value = purpose switch
                {
                    "enchant" => i is IEnchantable e ? e.GetEnchantmentPrice() : null,
                    "reforge" => i is IReforgable r ? r.GetReforgePrice() : null,
                    "purify" => i is ICursable c ? c.GetPurificationPrice() : null,
                    "buy" => i.GetBuyPrice(),
                    "sell" => i.GetSellPrice(),
                    _ => null
                };

                return ColorfulToStringHelper.ItemStatsString(i, value);
            },
            prompt,
            i => ColorfulToStringHelper.GetItemColor(i)
        );
    }

    public bool LoopAgain(string action)
    {
        string again = ReadString($"Would you like to {action} another? (y/n): ", ["y", "n"]);
        return string.Equals(again, "y", StringComparison.OrdinalIgnoreCase);
    }

    public bool ConfirmAction(string action)
    {
        string confirm = ReadString($"\nPlease confirm {action} (y/n): ", ["y", "n"]);
        return string.Equals(confirm, "y", StringComparison.OrdinalIgnoreCase);
    }

    public T GetEnumChoice<T>(string prompt) where T : Enum
    {
        var values = Enum.GetValues(typeof(T)).Cast<T>().ToList();

        if (values.Count == 0) throw new ArgumentException("Enum must contain at least one value.", nameof(T));

        for (int i = 0; i < values.Count; i++)
        {
            _outputManager.WriteLine($"{i + 1}. {values[i]}");
        }

        var choice = ReadInt($"\n{prompt}: ", values.Count);
        return values[choice - 1];
    }

    public int DisplayEditMenu(List<string> properties)
    {
        for (int i = 0; i < properties.Count; i++)
        {
            _outputManager.WriteLine($"{i + 1}. Change {properties[i]}");
        }

        _outputManager.WriteLine($"{properties.Count + 1}. Exit", ConsoleColor.Red);

        return ReadInt("\nWhat property would you like to edit? ", properties.Count + 1);
    }
}