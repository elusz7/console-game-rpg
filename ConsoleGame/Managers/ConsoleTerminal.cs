using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Managers;

public class ConsoleTerminal : IConsoleTerminal
{
    public bool IsInputRedirected => Console.IsInputRedirected;

    public bool IsOutputRedirected => Console.IsOutputRedirected;

    public string? ReadLine()
    {
        return Console.ReadLine();
    }

    public ConsoleKeyInfo ReadKey(bool intercept = true)
    {
        return Console.ReadKey(intercept);
    }

    public void Write(string message)
    {
        Console.Write(message);
    }

    public bool TryClear()
    {
        return TryPresentationOperation(Console.Clear);
    }

    public bool TrySetForegroundColor(ConsoleColor color)
    {
        return TryPresentationOperation(() => Console.ForegroundColor = color);
    }

    public bool TryResetColor()
    {
        return TryPresentationOperation(Console.ResetColor);
    }

    private bool TryPresentationOperation(Action operation)
    {
        if (IsOutputRedirected)
            return false;

        try
        {
            operation();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }
}