using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Combat.DiagnosticRuneEffectHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMonsterScalingHelper;
using static ConsoleGame.Diagnostics.Reporting.RuneProgressionReporter;
using static ConsoleGame.Diagnostics.Validation.RuneProgressionValidator;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class RuneProgressionDiagnostic
{
    public static void RuneProgressionDiagnosticLoop(IServiceProvider services, int iterations = 1000,
        int maximumLevel = 20, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (maximumLevel is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        var factory = provider.GetRequiredService<IMonsterFactory>();
        var recipes = provider.GetRequiredService<IRecipeDao>().GetAllRecipes();

        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(a => a.IsCore).OrderBy(a => a.Id).ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        var runes = recipes.Select(r => r.Rune)
            .DistinctBy(r => r.Id)
            .OrderBy(r => r.RuneType)
            .ThenBy(r => r.Element)
            .ThenBy(r => r.Rarity)
            .ThenBy(r => r.Id)
            .ToList();

        var powers = CreatePowerSamples(runes);
        var weaponSamples = powers.Count(p => p.Rune is WeaponRune);
        var armorSamples = powers.Count(p => p.Rune is ArmorRune);

        progress?.Invoke("[RuneProgression] Validating rune definitions and tier scaling...");

        ValidateDefinitions(runes, powers);

        PrintHeader(iterations, maximumLevel, runes.Count);

        Console.WriteLine("Monster scaling: Shared reference profiles");
        Console.WriteLine($"Core archetypes contributing to scaling: {archetypes.Count}");
        Console.WriteLine("All rune definitions and tiers are evaluated against common generated monster populations.");

        PrintDefinitions(powers);

        var totalIterations = checked(maximumLevel * iterations);
        var reportInterval = Math.Max(1, totalIterations / 100);

        long totalMonsters = 0;
        long totalWeaponEvaluations = 0;
        long totalArmorEvaluations = 0;

        var reporter = new DiagnosticProgressReporter("RuneProgression", totalIterations, progress, reportInterval);

        reporter.Report($"Rune definitions passed validation | {maximumLevel} levels | {runes.Count} rune definitions | {totalIterations:N0} population samples");

        for (var level = 1; level <= maximumLevel; level++)
        {
            var scalingProfile = CreateReferenceProfile(archetypes, level);
            scalingProfile.Validate();

            var weapons = new Dictionary<(int RuneId, int Tier, ThreatLevel Threat), WeaponRuneStats>();
            var armor = new Dictionary<(int RuneId, int Tier, ThreatLevel Threat), ArmorRuneStats>();

            var expectedMonsters = new Dictionary<ThreatLevel, int>();

            Console.WriteLine($"\nL{level:D2} MONSTER SCALING | Reference damage: {scalingProfile.BaseDamage} | Reference HP: {scalingProfile.MaxHealth}");

            reporter.Report($"L{level:D2} starting | Reference damage: {scalingProfile.BaseDamage} | Reference HP: {scalingProfile.MaxHealth}");

            for (var i = 0; i < iterations; i++)
            {
                var monsters = factory.GenerateMonsters(level, campaign: true, roomCount: level * 5, profile: scalingProfile);

                if (monsters.Count == 0)
                    throw new InvalidOperationException($"Level {level}, sample {i + 1}: empty rune benchmark population.");

                totalMonsters = checked(totalMonsters + monsters.Count);

                foreach (var monster in monsters)
                {
                    Increment(expectedMonsters, monster.ThreatLevel);

                    foreach (var entry in powers)
                    {
                        var key = (entry.Rune.Id, entry.Tier, monster.ThreatLevel);

                        switch (entry.Rune)
                        {
                            case WeaponRune weapon:
                                var weaponEffect = EvaluateWeapon(weapon, entry.Power, monster);

                                Get(weapons, key).Add(weaponEffect);

                                totalWeaponEvaluations = checked(totalWeaponEvaluations + 1);
                                break;

                            case ArmorRune armorRune:
                                var armorEffect = EvaluateArmor(armorRune, entry.Power, monster);

                                Get(armor, key).Add(entry.Power, armorEffect);

                                totalArmorEvaluations = checked(totalArmorEvaluations + 1);
                                break;

                            default:
                                throw new InvalidOperationException("Unsupported rune type.");
                        }
                    }
                }

                reporter.Advance($"L{level:D2}/{maximumLevel:D2} | Iteration {i + 1}/{iterations} | Population: {monsters.Count} | {totalMonsters:N0} total monsters | {totalWeaponEvaluations + totalArmorEvaluations:N0} rune evaluations");
            }

            ValidateLevel(level, powers, expectedMonsters, weapons, armor);

            PrintLevel(level, powers, expectedMonsters, weapons, armor);

            reporter.Report($"Level {level:D2} completed and passed validation.");
        }

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Rune progression iteration count mismatch.");

        if (totalWeaponEvaluations != checked(totalMonsters * weaponSamples) ||
            totalArmorEvaluations != checked(totalMonsters * armorSamples))
            throw new InvalidOperationException("Rune progression evaluation counts do not reconcile.");

        PrintFooter();

        reporter.Report($"All {reporter.Completed:N0} population samples completed and passed validation.");

        reporter.Report($"{totalMonsters:N0} monsters | {totalWeaponEvaluations:N0} weapon rune evaluations | {totalArmorEvaluations:N0} armor rune evaluations | {totalWeaponEvaluations + totalArmorEvaluations:N0} total rune evaluations");
    }
}