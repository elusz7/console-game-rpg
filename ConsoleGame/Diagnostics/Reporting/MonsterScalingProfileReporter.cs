using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;

namespace ConsoleGame.Diagnostics.Reporting;

public static class MonsterScalingProfileReporter
{
    public static void PrintHeader(decimal archetypeWeight)
    {
        Console.WriteLine($"Monster scaling: {DescribeScalingMode(archetypeWeight)}");
        Console.WriteLine($"Archetype scaling weight: {archetypeWeight:0.00##}");
        Console.WriteLine($"Archetype-specific contribution: {archetypeWeight:0.##%}");
        Console.WriteLine($"Shared reference contribution: {1M - archetypeWeight:0.##%}");
        Console.WriteLine("Reference profiles are independent of actual equipment and randomized player health.");
        Console.WriteLine("Effective profiles determine the scaling inputs used for monster generation.");
    }

    public static void PrintProfiles(int level, IEnumerable<Archetype> archetypes, MonsterScalingProfile sharedProfile,
        IReadOnlyDictionary<int, MonsterScalingProfile> normalizedProfiles, decimal archetypeWeight)
    {
        Console.WriteLine($"\nL{level:D2} MONSTER SCALING PROFILES");
        Console.WriteLine($"Shared reference: Damage={sharedProfile.BaseDamage}, HP={sharedProfile.MaxHealth}");
        Console.WriteLine($"Archetype weight: {archetypeWeight:0.00##}");
        Console.WriteLine($"Scaling mode: {DescribeScalingMode(archetypeWeight)}");

        Console.WriteLine($"{"Archetype",-12} {"Raw DMG",8} {"Raw HP",8} {"Final DMG",10} {"Final HP",9} {"DMG Change",11} {"HP Change",11}");

        foreach (var archetype in archetypes)
        {
            var individual = MonsterScalingProfileHelper.FromArchetypeTemplate(archetype, level);
            var effective = normalizedProfiles[archetype.Id];

            var damageChange = (effective.BaseDamage - individual.BaseDamage) / individual.BaseDamage;
            var healthChange = (effective.MaxHealth - (decimal)individual.MaxHealth) / individual.MaxHealth;

            Console.WriteLine($"{archetype.Name,-12} {individual.BaseDamage,8} {individual.MaxHealth,8} {effective.BaseDamage,10} {effective.MaxHealth,9} {damageChange,11:+0.0%;-0.0%;0.0%} {healthChange,11:+0.0%;-0.0%;0.0%}");
        }

        Console.WriteLine("Raw values represent individual archetype reference profiles.");
        Console.WriteLine("Final values represent effective monster scaling profiles.");
        Console.WriteLine("Percentage changes are relative to the individual archetype reference.");
    }

    private static string DescribeScalingMode(decimal archetypeWeight) => archetypeWeight switch
    {
        0M => "Fully normalized shared reference",
        1M => "Fully archetype-specific reference",
        > 0M and < 1M => "Blended shared and archetype-specific references",
        _ => throw new ArgumentOutOfRangeException(nameof(archetypeWeight), archetypeWeight, "Archetype scaling weight must be between 0 and 1.")
    };
}