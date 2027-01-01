using ConsoleGameEntities.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace ConsoleGameEntities.Data
{
    public class GameContextFactory : IDesignTimeDbContextFactory<GameContext>
    {
        public GameContext CreateDbContext(string[] args)
        {
            // Build configuration
            var basePath = Directory.GetCurrentDirectory();

            var configuration = DatabaseConfiguration.GetConfiguration(basePath);

            // Get connection string
            var connectionString = configuration.GetConnectionString("DefaultConnection")
                                   ?? throw new InvalidOperationException(
                                       "The 'DefaultConnection' connection string is missing from configuration.");
            //var connectionString = configuration.GetConnectionString("DefaultConnection");
            //var connectionString = configuration.GetConnectionString("ProductionConnection");

            // Build options
            var optionsBuilder = new DbContextOptionsBuilder<GameContext>();
            DatabaseConfiguration.ConfigureDbContextOptions(optionsBuilder, connectionString);

            // Create and return the context
            return new GameContext(optionsBuilder.Options);
        }
    }
}