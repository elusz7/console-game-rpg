using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMonsterScalingHelper;
using static ConsoleGame.Diagnostics.Reporting.FloorGenerationReporter;
using static ConsoleGame.Diagnostics.Validation.FloorGenerationValidator;

namespace ConsoleGame.Diagnostics;

public static class FloorGenerationDiagnostic
{
    public static void FloorGenerationDiagnosticLoop(IServiceProvider services, int iterations = 100, int maximumLevel = 20,
        AdventureMode adventureMode = AdventureMode.Campaign, bool randomMap = true, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLevel);

        if (!Enum.IsDefined(adventureMode))
            throw new ArgumentOutOfRangeException(nameof(adventureMode));

        var campaign = adventureMode == AdventureMode.Campaign;

        if (campaign && maximumLevel > 20)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        var factory = provider.GetRequiredService<IFloorFactory>();
        var templateCount = provider.GetRequiredService<IRoomDao>().GetAllRooms().Count;

        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(a => a.IsCore)
            .OrderBy(a => a.Id)
            .ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        PrintHeader(iterations, maximumLevel, campaign, randomMap);

        Console.WriteLine($"Available room templates: {templateCount}");
        Console.WriteLine("Monster scaling: Shared reference profiles");
        Console.WriteLine($"Core archetypes contributing to reference profiles: {archetypes.Count}");

        var reporter = new DiagnosticProgressReporter("FloorGeneration", maximumLevel, progress);

        long totalFloors = 0;

        reporter.Report($"{adventureMode} | RandomMap: {randomMap} | {maximumLevel} levels | {iterations:N0} iterations per level | {(long)maximumLevel * iterations:N0} total floors");

        for (var level = 1; level <= maximumLevel; level++)
        {
            var scalingProfile = CreateReferenceProfile(archetypes, level);

            var stats = new FloorGenerationStats();

            Console.WriteLine($"\nL{level:D2} MONSTER SCALING | Reference damage: {scalingProfile.BaseDamage} | Reference HP: {scalingProfile.MaxHealth}");

            for (var iteration = 0; iteration < iterations; iteration++)
            {
                try
                {
                    var floor = factory.CreateFloor(level, campaign, randomMap, scalingProfile);

                    var entrance = ValidateFloor(floor, level, campaign, randomMap, templateCount);

                    stats.Add(floor, entrance);

                    totalFloors++;
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"Floor generation audit failed: mode={adventureMode}, randomMap={randomMap}, level={level}, iteration={iteration + 1}/{iterations}.", ex);
                }
            }

            stats.Validate(iterations);

            PrintLevel(level, stats);

            reporter.Advance($"{adventureMode} | RandomMap: {randomMap} | Level {level}/{maximumLevel} | Reference damage: {scalingProfile.BaseDamage} | Reference HP: {scalingProfile.MaxHealth} | {totalFloors:N0} total floors validated");
        }

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Floor generation level count mismatch.");

        if (totalFloors != (long)maximumLevel * iterations)
            throw new InvalidOperationException("Floor generation sample count mismatch.");

        Console.WriteLine("\nAll requested levels passed structural and statistical validation.");
        Console.WriteLine("================ END FLOOR GENERATION ================");

        reporter.Report($"All {reporter.Completed:N0} levels and {totalFloors:N0} floors completed and passed validation.");
    }
}