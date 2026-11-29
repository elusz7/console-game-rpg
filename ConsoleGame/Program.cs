using ConsoleGame.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ConsoleGame;

public static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            using var serviceProvider = BuildServices();
            using var scope = serviceProvider.CreateScope();

            var logger = scope.ServiceProvider
                .GetRequiredService<ILogger<GameEngine>>();

            var gameEngine = scope.ServiceProvider
                .GetRequiredService<GameEngine>();

            return GameExecution.Run(
                gameEngine.Run,
                logger);
        }
        catch (Exception ex)
        {
            // Fallback for errors before logging is available.
            Console.Error.WriteLine(
                "Application startup or shutdown failed.");

            Console.Error.WriteLine(ex);

            return 1;
        }
    }

    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();

        Startup.ConfigureServices(services);

        return services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            });
    }
}