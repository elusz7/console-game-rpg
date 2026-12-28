using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGame.Diagnostics.Reporting.CombatStatProgressionReporter;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticMonsterSampleHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class CombatStatProgressionValidator
{
    public static void ValidateLevelSamples(int level, int iterations,
        IEnumerable<string> archetypes, IEnumerable<GearProfile> profiles,
        Dictionary<(string Archetype, GearProfile Gear), PlayerStats> players,
        Dictionary<(ThreatLevel Threat, bool Supplemental), MonsterStats> monsters,
        Dictionary<(string Archetype, GearProfile Gear, ThreatLevel Threat, bool Supplemental),
            MatchStats> matches,
        Dictionary<(string Archetype, GearProfile Gear, int Phase), MatchStats> phases,
        Dictionary<(ThreatLevel Threat, bool Supplemental), int> expectedMonsters,
        int expectedBosses)
    {
        var archetypeNames = archetypes.ToList();
        var gearProfiles = profiles.ToList();

        var expectedPlayerRows = checked(archetypeNames.Count * gearProfiles.Count);
        var expectedMatchRows = checked(expectedPlayerRows * expectedMonsters.Count);
        var expectedPhaseRows = expectedBosses == 0 ? 0 : checked(expectedPlayerRows * MAXIMUM_PHASES);

        if (players.Count != expectedPlayerRows)
            throw new InvalidOperationException($"Level {level}: player statistics row count does not reconcile.");

        if (monsters.Count != expectedMonsters.Count)
            throw new InvalidOperationException($"Level {level}: monster statistics row count does not reconcile.");

        if (matches.Count != expectedMatchRows)
            throw new InvalidOperationException($"Level {level}: matchup statistics row count does not reconcile.");

        if (phases.Count != expectedPhaseRows)
            throw new InvalidOperationException($"Level {level}: boss phase statistics row count does not reconcile.");

        foreach (var (key, expected) in expectedMonsters)
        {
            if (!monsters.TryGetValue(key, out var stats))
                throw new InvalidOperationException($"Level {level}: missing monster statistics for {key}.");

            if (stats.HP.Count != expected)
                throw new InvalidOperationException(
                    $"Level {level}: monster samples for {key}: expected {expected}, actual {stats.HP.Count}.");

            var expectedCampaign = key.Supplemental ? 0 : expected;
            var expectedSupplemental = key.Supplemental ? expected : 0;

            if (stats.Campaign != expectedCampaign || stats.Supplemental != expectedSupplemental)
                throw new InvalidOperationException($"Level {level}: mixed monster sample populations for {key}.");
        }

        foreach (var archetype in archetypeNames)
        {
            foreach (var profile in gearProfiles)
            {
                if (!players.TryGetValue((archetype, profile), out var playerStats))
                    throw new InvalidOperationException(
                        $"Level {level}: missing player statistics for {archetype}/{profile}.");

                if (playerStats.HP.Count != iterations)
                    throw new InvalidOperationException(
                        $"Level {level}: player samples for {archetype}/{profile}: expected {iterations}, actual {playerStats.HP.Count}.");

                foreach (var (monsterKey, expected) in expectedMonsters)
                {
                    var key = (archetype, profile, monsterKey.Threat, monsterKey.Supplemental);

                    if (!matches.TryGetValue(key, out var matchStats))
                        throw new InvalidOperationException($"Level {level}: missing matchup statistics for {key}.");

                    if (matchStats.Count != expected)
                        throw new InvalidOperationException(
                            $"Level {level}: matchup samples for {key}: expected {expected}, actual {matchStats.Count}.");

                    var expectedStrategySamples = monsterKey.Supplemental ? 0 : expected;

                    if (matchStats.StrategyBasic.Count != expectedStrategySamples)
                        throw new InvalidOperationException(
                            $"Level {level}: incorrect strategy sample count for {key}.");
                }

                if (expectedBosses == 0)
                    continue;

                for (var phase = 1; phase <= MAXIMUM_PHASES; phase++)
                {
                    var key = (archetype, profile, phase);

                    if (!phases.TryGetValue(key, out var phaseStats))
                        throw new InvalidOperationException($"Level {level}: missing boss phase statistics for {key}.");

                    if (phaseStats.Count != expectedBosses)
                        throw new InvalidOperationException(
                            $"Level {level}: boss samples for {key}: expected {expectedBosses}, actual {phaseStats.Count}.");

                    if (phaseStats.StrategyBasic.Count != expectedBosses)
                        throw new InvalidOperationException(
                            $"Level {level}: incorrect boss strategy sample count for {key}.");
                }
            }
        }
    }
}