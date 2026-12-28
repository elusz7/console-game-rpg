using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Managers;

public class OutputManager(IConsoleTerminal terminal) : IOutputManager
{
    private readonly IConsoleTerminal _terminal =
        terminal ?? throw new ArgumentNullException(nameof(terminal));

    private readonly List<(string Message, ConsoleColor Color)> _outputBuffer = [];

    public void Clear()
    {
        _outputBuffer.Clear();
        _terminal.TryClear();
    }

    public void Display()
    {
        foreach (var (message, color) in _outputBuffer)
        {
            WriteColorToConsole(message, color);
        }

        _outputBuffer.Clear();
    }

    public void Write(string message, ConsoleColor color = ConsoleColor.White)
    {
        _outputBuffer.Add((message, color));
    }

    public void WriteLine(string message, ConsoleColor color = ConsoleColor.White)
    {
        _outputBuffer.Add((message + Environment.NewLine, color));
    }

    public void WriteLine()
    {
        _outputBuffer.Add((Environment.NewLine, ConsoleColor.White));
    }

    private void WriteColorToConsole(string message, ConsoleColor color)
    {
        bool colorApplied = _terminal.TrySetForegroundColor(color);

        try
        {
            _terminal.Write(message);
        }
        finally
        {
            if (colorApplied)
                _terminal.TryResetColor();
        }
    }
}