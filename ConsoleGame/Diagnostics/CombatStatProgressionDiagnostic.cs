using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMonsterScalingHelper;
using static ConsoleGame.Diagnostics.Reporting.CombatStatProgressionReporter;
using static ConsoleGame.Diagnostics.Validation.CombatStatProgressionValidator;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticMonsterSampleHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class CombatStatProgressionDiagnostic
{
    public static void CombatStatProgressionDiagnosticLoop(IServiceProvider services, int iterations = 100,
        int maximumLevel = 20, int selectionSeed = 42, Action<string>? progress = null, DiagnosticRandomOptions? randomOptions = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (maximumLevel is < 1 or > 20)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        randomOptions ??= new DiagnosticRandomOptions();
        DiagnosticSharedBattleScenario.ValidateOptions(provider, randomOptions, 0M);
        var randomContext = randomOptions.IsSharedWorld ? provider.GetRequiredService<DiagnosticRandomContext>() : null;
        var runtimeRandom = randomOptions.IsSharedWorld ? provider.GetRequiredService<IRandomProvider>() : null;

        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(a => a.IsCore)
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.Id)
            .ToList();

        if (archetypes.Count == 0)
            throw new InvalidOperationException("No core archetypes found.");

        var items = provider.GetRequiredService<IItemDao>();
        var factory = provider.GetRequiredService<IMonsterFactory>();
        var templates = provider.GetRequiredService<IMonsterDao>().GetAllMonsters();

        var runes = provider.GetRequiredService<IRecipeDao>().GetAllRecipes()
            .Select(r => r.Rune)
            .DistinctBy(r => r.Id)
            .ToDictionary(r => (r is WeaponRune, r.Element, r.Rarity));

        var pools = Enumerable.Range(1, maximumLevel).ToDictionary(l => l,
            l => items.GetItemsAvailableAtLevel(l).Where(i => i is Weapon or Armor).ToList());

        var profiles = Enum.GetValues<GearProfile>();
        var random = new System.Random(selectionSeed);

        var aggregate = new Dictionary<(string Archetype, GearProfile Gear, ThreatLevel Threat, bool Supplemental), MatchStats>();
        var aggregateBoss = new Dictionary<(int Level, string Archetype, GearProfile Gear, int Phase), MatchStats>();

        PrintHeader(iterations, maximumLevel, selectionSeed, randomOptions);

        Console.WriteLine("Monster scaling: Shared reference profiles");
        Console.WriteLine("Monster populations are shared across archetypes and gear profiles within each iteration.");

        var totalIterations = checked(maximumLevel * iterations);
        var reportInterval = Math.Max(1, totalIterations / 100);

        long totalGeneratedMonsters = 0;
        long totalSupplementalMonsters = 0;
        long totalBosses = 0;

        var reporter = new DiagnosticProgressReporter("CombatStatProgression", totalIterations, progress, reportInterval);

        reporter.Report($"{maximumLevel} levels | {archetypes.Count} archetypes | {profiles.Length} gear profiles | {totalIterations:N0} sampling iterations");

        for (var level = 1; level <= maximumLevel; level++)
        {
            var scalingProfile = CreateReferenceProfile(archetypes, level);
            scalingProfile.Validate();

            var players = new Dictionary<(string Archetype, GearProfile Gear), PlayerStats>();
            var monsters = new Dictionary<(ThreatLevel Threat, bool Supplemental), MonsterStats>();
            var matches = new Dictionary<(string Archetype, GearProfile Gear, ThreatLevel Threat, bool Supplemental), MatchStats>();
            var phases = new Dictionary<(string Archetype, GearProfile Gear, int Phase), MatchStats>();
            var skills = new Dictionary<(string Archetype, GearProfile Gear, string Name, SkillCategory Category, int Unlock, int Cooldown), SkillStats>();

            var eligible = templates.Where(m => m.Level <= level)
                .GroupBy(m => m.ThreatLevel)
                .ToDictionary(g => g.Key, g => g.ToList());

            var expectedMonsters = new Dictionary<(ThreatLevel Threat, bool Supplemental), int>();
            var expectedBosses = 0;
            var sharedValidation = randomOptions.IsSharedWorld ? new DiagnosticSharedBattleValidation() : null;

            Console.WriteLine($"\nL{level:D2} MONSTER SCALING | Reference damage: {scalingProfile.BaseDamage} | Reference HP: {scalingProfile.MaxHealth}");

            reporter.Report($"L{level:D2} starting | Reference damage: {scalingProfile.BaseDamage} | Reference HP: {scalingProfile.MaxHealth}");

            for (var i = 0; i < iterations; i++)
            {
                var scenario = randomOptions.IsSharedWorld ? new DiagnosticScenarioKey(randomOptions.BaseSeed, "combat-stat", AdventureMode.Campaign, i, level) : null;
                List<Monster> generated;
                using (scenario == null ? null : randomContext!.BeginSimulation(DiagnosticSeedGenerator.GenerateEvent(scenario, DiagnosticRandomDomain.OpponentGeneration, 0)))
                    generated = factory.GenerateMonsters(level, campaign: true, roomCount: Math.Max(1, level * 5), profile: scalingProfile);

                var bosses = generated.OfType<BossMonster>().ToList();

                List<MonsterSample> samples;
                using (scenario == null ? null : randomContext!.BeginSimulation(DiagnosticSeedGenerator.GenerateEvent(scenario, DiagnosticRandomDomain.OpponentGeneration, 1)))
                    samples = BuildSamples(generated, eligible, level, scenario == null ? random : new System.Random(DiagnosticSeedGenerator.GenerateEvent(scenario, DiagnosticRandomDomain.EncounterSelection, 1)), scalingProfile, runtimeRandom);

                expectedBosses = checked(expectedBosses + bosses.Count);

                totalGeneratedMonsters = checked(totalGeneratedMonsters + generated.Count);
                totalBosses = checked(totalBosses + bosses.Count);

                foreach (var sample in samples)
                {
                    var key = (sample.Monster.ThreatLevel, sample.Supplemental);

                    Increment(expectedMonsters, key);
                    Get(monsters, key).Add(sample.Monster, sample.Supplemental);

                    if (sample.Supplemental)
                        totalSupplementalMonsters = checked(totalSupplementalMonsters + 1);
                }

                var loadouts = new List<(string Name, GearProfile Profile, Player Player, Loadout Gear)>();

                for (var a = 0; a < archetypes.Count; a++)
                {
                    var template = archetypes[a];

                    using var shared = scenario == null ? null : new DiagnosticSharedBattleScenario(provider, scenario, template.Id, CombatPolicy.Skills, "CombatStat", sharedValidation!, scalingWeightOverride: 0M);
                    var p = shared?.CreatePlayer(template, level, $"Diagnostic {template.Name}") ?? new Player
                    {
                        Name = $"Diagnostic {template.Name}",
                        ArchetypeId = template.Id,
                        Archetype = template.CreateRuntimeArchetype(1)
                    };

                    if (shared == null)
                    {
                        p.Initialize();
                        while (p.Level < level) p.LevelUp();
                    }
                    else
                    {
                        shared.Events.Record(DiagnosticRandomDomain.OpponentGeneration, generated.Select(DiagnosticSharedBattleScenario.DescribeOpponent).ToArray(), 0);
                        shared.Events.Record(DiagnosticRandomDomain.OpponentGeneration, samples.Where(sample => sample.Supplemental).Select(sample => DiagnosticSharedBattleScenario.DescribeOpponent(sample.Monster)).ToArray(), 1);
                    }

                    p.Inventory.Capacity = decimal.MaxValue;

                    using var preparation = shared?.CreatePreparation();
                    foreach (var profile in profiles)
                    {
                        var gear = BuildLoadout(p, profile, level, i, a, selectionSeed, pools, runes, shared?.World, shared?.RuntimeRandom);
                        if (preparation != null) shared!.RecordLoadout(preparation, p, profile, gear);

                        Get(players, (template.Name, profile)).Add(p, gear);

                        foreach (var sample in samples)
                        {
                            var key = (template.Name, profile, sample.Monster.ThreatLevel, sample.Supplemental);

                            Get(matches, key).Add(p, sample.Monster, sample.Supplemental);
                        }

                        foreach (var skill in p.Archetype.Skills.Where(s => s.RequiredLevel <= level))
                        {
                            var key = (template.Name, profile, skill.Name, skill.SkillCategory, skill.RequiredLevel, skill.Cooldown);

                            Get(skills, key).Add(p, skill);
                        }

                        if (bosses.Count > 0)
                            loadouts.Add((template.Name, profile, p, gear));
                    }
                    if (shared != null)
                    {
                        shared.Observe(preparation!);
                        shared.Complete(2, 0, 0);
                    }
                }

                foreach (var boss in bosses)
                {
                    EvaluatePhases(boss, (currentBoss, phase) =>
                    {
                        foreach (var sample in loadouts)
                        {
                            RestoreLoadout(sample.Player, sample.Gear);

                            Get(phases, (sample.Name, sample.Profile, phase)).Add(sample.Player, currentBoss);
                        }
                    });
                }

                reporter.Advance($"L{level:D2}/{maximumLevel:D2} | Iteration {i + 1}/{iterations} | {totalGeneratedMonsters:N0} generated monsters | {totalSupplementalMonsters:N0} supplemental monsters | {totalBosses:N0} bosses");
            }

            ValidateLevelSamples(level, iterations, archetypes.Select(a => a.Name), profiles,
                players, monsters, matches, phases, expectedMonsters, expectedBosses);

            var expectedSkills = archetypes.SelectMany(a => profiles.SelectMany(profile => a.Skills
                .Where(skill => skill.RequiredLevel <= level)
                .Select(skill => (a.Name, profile, skill.Name, skill.SkillCategory, skill.RequiredLevel, skill.Cooldown))))
                .ToHashSet();

            if (!expectedSkills.SetEquals(skills.Keys))
                throw new InvalidOperationException($"Level {level}: skill progression row coverage does not reconcile.");

            foreach (var (key, stats) in skills)
            {
                try { stats.Validate(iterations); }
                catch (InvalidOperationException ex)
                {
                    throw new InvalidOperationException($"Level {level}: invalid skill progression row {key}.", ex);
                }
            }

            foreach (var (key, stats) in matches)
            {
                stats.Validate();
                Get(aggregate, key).Merge(stats);
            }

            foreach (var (key, stats) in phases)
            {
                stats.Validate();
                aggregateBoss.Add((level, key.Archetype, key.Gear, key.Phase), stats);
            }

            PrintLevelResults(level, players, monsters, matches, phases, skills);
            sharedValidation?.WriteSummary("COMBAT STAT", level);

            reporter.Report($"Level {level:D2} completed and passed validation.");
        }

        if (reporter.Completed != reporter.Total)
            throw new InvalidOperationException("Combat stat progression iteration count mismatch.");

        reporter.Report("Sampling completed. Validating aggregate statistics...");

        foreach (var stats in aggregate.Values)
            stats.Validate();

        reporter.Report("Aggregate validation completed. Writing final results...");

        PrintAggregateResults(aggregate, aggregateBoss);

        Console.WriteLine("\n================ END COMBAT STAT PROGRESSION ================");

        reporter.Report($"All {reporter.Completed:N0} sampling iterations completed and passed validation.");

        reporter.Report($"{totalGeneratedMonsters:N0} generated monsters | {totalSupplementalMonsters:N0} supplemental monsters | {totalBosses:N0} bosses");
    }
}