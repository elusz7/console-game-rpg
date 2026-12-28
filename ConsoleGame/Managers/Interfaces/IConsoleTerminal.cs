namespace ConsoleGame.Managers.Interfaces;

public interface IConsoleTerminal
{
    bool IsInputRedirected { get; }

    bool IsOutputRedirected { get; }

    string? ReadLine();

    ConsoleKeyInfo ReadKey(bool intercept = true);

    void Write(string message);

    bool TryClear();

    bool TrySetForegroundColor(ConsoleColor color);

    bool TryResetColor();
}