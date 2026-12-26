using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMonsterScalingHelper;
using static ConsoleGame.Diagnostics.Reporting.MonsterProgressionReporter;
using static ConsoleGame.Diagnostics.Validation.MonsterProgressionValidator;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticMonsterSampleHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class MonsterProgressionDiagnostic
{
    public static void MonsterProgressionDiagnosticLoop(IServiceProvider services, int iterations = 1000,
        int maximumLevel = 20, int selectionSeed = 42, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (maximumLevel is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        var factory = provider.GetRequiredService<IMonsterFactory>();
        var templates = provider.GetRequiredService<IMonsterDao>().GetAllMonsters();
        var skillDao = provider.GetRequiredService<ISkillDao>();

        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(a => a.IsCore).OrderBy(a => a.Id).ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        var availableSkillDefinitions = skillDao.GetUnassignedSkillsByMaxLevel(maximumLevel)
            .Where(s => !s.ArchetypeId.HasValue && !s.MonsterId.HasValue)
            .ToList();

        var random = new System.Random(selectionSeed);

        var aggregateTotals = new Dictionary<ThreatLevel, MonsterProgressionStats>();
        var aggregateAssignments = new MonsterSkillAssignmentStats();

        PrintHeader(iterations, maximumLevel, selectionSeed);

        Console.WriteLine("Monster scaling: Shared reference profiles");
        Console.WriteLine($"Core archetypes contributing to scaling: {archetypes.Count}");
        Console.WriteLine("Monster statistics are procedurally generated.");
        Console.WriteLine("Supplemental samples provide coverage for absent eligible threats.");

        var totalIterations = checked(maximumLevel * iterations);
        var reportInterval = Math.Max(1, totalIterations / 100);

        long totalMonsters = 0;
        long totalSupplemental = 0;
        long totalBosses = 0;

        var reporter = new DiagnosticProgressReporter("MonsterProgression", totalIterations, progress, reportInterval);

        reporter.Report($"{maximumLevel} levels | {templates.Count} monster templates | {availableSkillDefinitions.Count} available skill definitions | {totalIterations:N0} population samples");

        for (var level = 1; level <= maximumLevel; level++)
        {
            var scalingProfile = CreateReferenceProfile(archetypes, level);

            var campaign = new Dictionary<(ThreatLevel Threat, DamageType Damage), MonsterProgressionStats>();
            var totals = new Dictionary<ThreatLevel, MonsterProgressionStats>();
            var supplemental = new Dictionary<ThreatLevel, MonsterProgressionStats>();

            var floors = new MonsterFloorStats();
            var bosses = new BossProgressionStats();
            var assignments = new MonsterSkillAssignmentStats();

            var expectedCampaign = new Dictionary<ThreatLevel, int>();
            var expectedSupplemental = new Dictionary<ThreatLevel, int>();
            var expectedBosses = 0;

            var eligible = templates.Where(m => m.Level <= level)
                .GroupBy(m => m.ThreatLevel)
                .ToDictionary(g => g.Key, g => g.ToList());

            Console.WriteLine($"\nL{level:D2} MONSTER SCALING | Reference damage: {scalingProfile.BaseDamage} | Reference HP: {scalingProfile.MaxHealth}");

            reporter.Report($"L{level:D2} starting | Reference damage: {scalingProfile.BaseDamage} | Reference HP: {scalingProfile.MaxHealth} | {eligible.Count} eligible threats");

            for (var i = 0; i < iterations; i++)
            {
                var monsters = factory.GenerateMonsters(level, campaign: true, roomCount: Math.Max(1, level * 5), profile: scalingProfile);

                floors.Add(monsters);
                assignments.AddFloor(monsters);

                totalMonsters += monsters.Count;

                var present = monsters.Select(m => m.ThreatLevel).ToHashSet();

                foreach (var monster in monsters)
                {
                    Increment(expectedCampaign, monster.ThreatLevel);

                    Get(totals, monster.ThreatLevel).Add(monster, includeSkills: true);

                    Get(campaign, (monster.ThreatLevel, monster.DamageType)).Add(monster, includeSkills: false);

                    if (monster is BossMonster)
                    {
                        expectedBosses++;
                        totalBosses++;
                    }
                }

                totalSupplemental += EvaluateSupplementalSamples(level, eligible, present, random, supplemental, expectedSupplemental, scalingProfile);

                // Boss transitions mutate the monster, so evaluate them only after
                // all opening population statistics have been recorded.
                foreach (var boss in monsters.OfType<BossMonster>())
                    bosses.Add(boss, monsters.Count == 1);

                reporter.Advance($"L{level:D2}/{maximumLevel:D2} | Iteration {i + 1}/{iterations} | Population: {monsters.Count} | {totalMonsters:N0} campaign monsters | {totalSupplemental:N0} supplemental monsters | {totalBosses:N0} bosses");
            }

            ValidateLevel(level, iterations, totals, campaign, supplemental, eligible,
                expectedCampaign, expectedSupplemental, floors, bosses, assignments, expectedBosses);

            foreach (var (threat, stats) in totals)
                Get(aggregateTotals, threat).Merge(stats);

            aggregateAssignments.Merge(assignments);

            PrintLevel(level, eligible, totals, campaign, supplemental, floors, bosses);

            reporter.Report($"Level {level:D2} completed and passed validation.");
        }

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Monster progression iteration count mismatch.");

        reporter.Report("Population sampling completed. Validating aggregate statistics...");

        ValidateAggregate(aggregateTotals, aggregateAssignments);

        reporter.Report("Aggregate validation passed. Writing final results...");

        PrintAggregateSummary(aggregateTotals, aggregateAssignments);

        PrintSkillPoolUtilization(availableSkillDefinitions, aggregateAssignments.AssignedSkillNames);

        PrintFooter();

        reporter.Report($"All {reporter.Completed:N0} population samples completed and passed validation | {totalMonsters:N0} campaign monsters | {totalSupplemental:N0} supplemental monsters | {totalBosses:N0} bosses.");
    }

    private static int EvaluateSupplementalSamples(int level, Dictionary<ThreatLevel, List<Monster>> eligible,
        HashSet<ThreatLevel> present, System.Random random,
        Dictionary<ThreatLevel, MonsterProgressionStats> supplemental,
        Dictionary<ThreatLevel, int> expectedSupplemental, MonsterScalingProfile scalingProfile)
    {
        var generated = 0;

        foreach (var (threat, pool) in eligible.OrderBy(x => x.Key))
        {
            if (pool.Count == 0 || present.Contains(threat))
                continue;

            var template = PickMonster(pool, random);
            var monster = CreateStatSample(template, level, scalingProfile);

            Get(supplemental, threat).Add(monster, includeSkills: false);

            Increment(expectedSupplemental, threat);

            generated++;
        }

        return generated;
    }
}