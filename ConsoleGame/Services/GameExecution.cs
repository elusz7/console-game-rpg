using Microsoft.Extensions.Logging;

namespace ConsoleGame.Services;

public static class GameExecution
{
    public static int Run(
        Action runGame,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(runGame);
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            runGame();
            return 0;
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "An unhandled exception terminated the game.");

            Console.Error.WriteLine("An unexpected error occurred. Please check the application logs.");

            return 1;
        }
    }
}