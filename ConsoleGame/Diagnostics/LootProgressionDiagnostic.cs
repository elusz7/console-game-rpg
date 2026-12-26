using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLootUpgradeHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMonsterScalingHelper;
using static ConsoleGame.Diagnostics.Reporting.LootProgressionReporter;
using static ConsoleGame.Diagnostics.Validation.LootProgressionValidator;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class LootProgressionDiagnostic
{
    private static readonly string[] Profiles = ["Current", "Progression", "Lagged"];
    private static readonly DamageType[] WeaponTypes = [DamageType.Martial, DamageType.Magical];
    private static readonly ArmorType[] ArmorSlots = Enum.GetValues<ArmorType>();

    public static void LootProgressionDiagnosticLoop(IServiceProvider services, int iterations = 1000,
        int maximumLevel = 20, int selectionSeed = 42, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (maximumLevel is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        using var scope = services.CreateScope();

        var provider = scope.ServiceProvider;

        var factory = provider.GetRequiredService<IItemFactory>() as ItemFactory
            ?? throw new InvalidOperationException("Loot progression requires the production ItemFactory.");

        var monsters = provider.GetRequiredService<IMonsterFactory>();
        var dao = provider.GetRequiredService<IItemDao>();

        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(a => a.IsCore).OrderBy(a => a.Id).ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        var random = new System.Random(selectionSeed);

        var pools = Enumerable.Range(1, maximumLevel).ToDictionary(level => level,
            level => dao.GetItemsAvailableAtLevel(level).Where(i => i is Weapon or Armor).ToList());

        PrintHeader(iterations, maximumLevel, selectionSeed);

        Console.WriteLine("Monster scaling: Shared reference profiles");
        Console.WriteLine("Loot generation uses a fixed campaign population count per level.");

        var totalIterations = checked(maximumLevel * iterations);
        var reportInterval = Math.Max(1, totalIterations / 100);

        long totalLootGenerated = 0;

        var reporter = new DiagnosticProgressReporter("LootProgression", totalIterations, progress, reportInterval);

        reporter.Report($"{maximumLevel} levels | {Profiles.Length} equipment profiles | {WeaponTypes.Length} weapon types | {ArmorSlots.Length} armor slots | {totalIterations:N0} loot samples");

        for (var level = 1; level <= maximumLevel; level++)
        {
            var stats = new LootProgressionStats();

            var scalingProfile = CreateReferenceProfile(archetypes, level);
            scalingProfile.Validate();

            var monsterCount = monsters.GenerateMonsters(level, true, level * 5, scalingProfile).Count;
            if (monsterCount <= 0)
                throw new InvalidOperationException($"Level {level}: empty loot benchmark population.");

            var minimumLoot = ItemFactory.CalculateMinimumLootCount(monsterCount);
            if (minimumLoot < 0 || minimumLoot > monsterCount)
                throw new InvalidOperationException($"Level {level}: invalid minimum loot count.");
            var allocations = ItemFactory.CalculateLootAllocations(minimumLoot);

            var pool = pools[level];
            var lagged = pools[Math.Max(1, level - GEAR_LAG)];

            reporter.Report($"L{level:D2} starting | {monsterCount} monsters | Minimum loot: {minimumLoot} | {iterations:N0} samples");

            for (var i = 0; i < iterations; i++)
            {
                var budget = factory.CalculateValuableBudget(level, monsterCount, true);
                var maximumBudget = ItemFactory.CalculateMaximumValuableBudget(budget);

                if (budget < 0M || maximumBudget < budget)
                    throw new InvalidOperationException($"Level {level}, sample {i + 1}: invalid valuable budget.");

                var loot = factory.GenerateLoot(level, monsterCount, true, budget);

                ValidateGeneratedLoot(loot, level, monsterCount);

                stats.Add(loot, monsterCount, minimumLoot, budget, maximumBudget, allocations);

                EvaluateEquipmentOpportunities(level, pool, lagged, loot, stats, random);

                totalLootGenerated = checked(totalLootGenerated + loot.Count);

                reporter.Advance($"L{level:D2}/{maximumLevel:D2} | Iteration {i + 1}/{iterations} | {monsterCount} monsters | {loot.Count} loot items | {totalLootGenerated:N0} total items generated");
            }

            ValidateLevel(level, iterations, stats, Profiles, WeaponTypes, ArmorSlots);

            PrintLevel(level, stats);

            reporter.Report($"Level {level:D2} completed and passed validation.");
        }

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Loot progression iteration count mismatch.");

        PrintFooter();

        reporter.Report($"All {reporter.Completed:N0} loot samples completed and passed validation | {totalLootGenerated:N0} total items generated.");
    }

    private static void EvaluateEquipmentOpportunities(int level, List<Item> pool, List<Item> lagged,
        List<Item> loot, LootProgressionStats stats, System.Random random)
    {
        var lootWeapons = loot.OfType<Weapon>().ToList();
        var lootArmor = loot.OfType<Armor>().ToList();

        foreach (var profile in Profiles)
        {
            var candidates = profile == "Lagged" ? lagged : pool;
            var highest = profile == "Current";

            var weapons = candidates.OfType<Weapon>().ToList();
            var armor = candidates.OfType<Armor>().ToList();

            foreach (var type in WeaponTypes)
            {
                var upgrade = Get(stats.Upgrades, $"{profile}/{type}");

                EvaluateWeapon(weapons, lootWeapons, type, level, highest, random, upgrade);
            }

            foreach (var slot in ArmorSlots)
            {
                var upgrade = Get(stats.Upgrades, $"{profile}/{slot}");

                EvaluateArmor(armor, lootArmor, slot, level, highest, random, upgrade);
            }
        }
    }
}