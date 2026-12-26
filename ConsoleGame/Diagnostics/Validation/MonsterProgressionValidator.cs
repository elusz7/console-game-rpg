using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class MonsterProgressionValidator
{
    public static void ValidateLevel(int level, int iterations,
        Dictionary<ThreatLevel, MonsterProgressionStats> totals,
        Dictionary<(ThreatLevel Threat, DamageType Damage), MonsterProgressionStats> campaign,
        Dictionary<ThreatLevel, MonsterProgressionStats> supplemental,
        Dictionary<ThreatLevel, List<Monster>> eligible,
        Dictionary<ThreatLevel, int> expectedCampaign,
        Dictionary<ThreatLevel, int> expectedSupplemental,
        MonsterFloorStats floors, BossProgressionStats bosses,
        MonsterSkillAssignmentStats assignments, int expectedBosses)
    {
        floors.Validate(iterations);
        assignments.Validate();
        bosses.Validate(expectedBosses);

        if (floors.Count.Sum != assignments.TotalMonsters)
            throw new InvalidOperationException($"Level {level}: floor monster counts do not reconcile.");

        if (totals.Values.Sum(s => (long)s.Count) != assignments.TotalMonsters)
            throw new InvalidOperationException($"Level {level}: threat observations do not reconcile.");

        if (campaign.Values.Sum(s => (long)s.Count) != assignments.TotalMonsters)
            throw new InvalidOperationException($"Level {level}: damage-type observations do not reconcile.");

        if (!expectedCampaign.Keys.ToHashSet().SetEquals(totals.Keys))
            throw new InvalidOperationException($"Level {level}: campaign threat rows do not reconcile.");

        foreach (var (threat, count) in expectedCampaign)
        {
            var stats = totals[threat];

            stats.Validate(count, includeSkills: true);

            var damageRows = campaign.Where(x => x.Key.Threat == threat).ToList();

            if (damageRows.Sum(x => (long)x.Value.Count) != count)
                throw new InvalidOperationException($"Level {level}/{threat}: campaign damage-type counts do not reconcile.");

            foreach (var (key, row) in damageRows)
            {
                row.Validate(row.Count, includeSkills: false);

                if (row.DamageTypes.Count != 1 || row.DamageTypes.GetValueOrDefault(key.Damage.ToString()) != row.Count)
                    throw new InvalidOperationException($"Level {level}/{key}: damage type classification failed.");
            }

            var groupedHealth = damageRows.Sum(x => x.Value.HP.Sum);

            if (Math.Abs(groupedHealth - stats.HP.Sum) > 0.000001M)
                throw new InvalidOperationException($"Level {level}/{threat}: grouped monster health does not reconcile.");
        }

        var recordedAssignments = totals.Values
            .SelectMany(s => s.Skills.Values)
            .Sum(s => (long)s.Count);

        if (recordedAssignments != assignments.TotalAssignments)
            throw new InvalidOperationException($"Level {level}: monster skill assignment counts do not reconcile.");

        ValidateSupplemental(level, iterations, eligible, expectedSupplemental, supplemental);

        var campaignHealth = totals.Values.Sum(s => s.HP.Sum);
        var campaignAttack = totals.Values.Sum(s => s.Attack.Sum + s.Elemental.Sum);

        if (Math.Abs(campaignHealth - floors.HP.Sum) > 0.000001M)
            throw new InvalidOperationException($"Level {level}: floor health totals do not reconcile.");

        if (Math.Abs(campaignAttack - floors.Attack.Sum) > 0.000001M)
            throw new InvalidOperationException($"Level {level}: floor attack totals do not reconcile.");
    }

    private static void ValidateSupplemental(int level, int iterations,
        Dictionary<ThreatLevel, List<Monster>> eligible,
        Dictionary<ThreatLevel, int> expectedSupplemental,
        Dictionary<ThreatLevel, MonsterProgressionStats> supplemental)
    {
        foreach (var (threat, count) in expectedSupplemental)
        {
            if (count < 0 || count > iterations)
                throw new InvalidOperationException($"Level {level}/{threat}: invalid supplemental sample count.");

            if (!eligible.TryGetValue(threat, out var pool) || pool.Count == 0)
                throw new InvalidOperationException($"Level {level}/{threat}: supplemental samples requested for an ineligible threat.");
        }

        var expectedThreats = expectedSupplemental
            .Where(x => x.Value > 0)
            .Select(x => x.Key)
            .ToHashSet();

        if (!expectedThreats.SetEquals(supplemental.Keys))
            throw new InvalidOperationException($"Level {level}: supplemental threat rows do not reconcile.");

        foreach (var (threat, stats) in supplemental)
        {
            stats.Validate(expectedSupplemental[threat], includeSkills: false);
        }

        var expectedCount = expectedSupplemental.Values.Sum(count => (long)count);
        var actualCount = supplemental.Values.Sum(stats => (long)stats.Count);

        if (actualCount != expectedCount)
            throw new InvalidOperationException($"Level {level}: supplemental monster counts do not reconcile.");
    }

    public static void ValidateAggregate(Dictionary<ThreatLevel, MonsterProgressionStats> totals,
        MonsterSkillAssignmentStats assignments)
    {
        assignments.Validate();

        foreach (var stats in totals.Values)
            stats.Validate(stats.Count, includeSkills: true);

        if (totals.Values.Sum(s => (long)s.Count) != assignments.TotalMonsters)
            throw new InvalidOperationException("Aggregate monster counts do not reconcile.");

        if (totals.Values.SelectMany(s => s.Skills.Values).Sum(s => (long)s.Count) != assignments.TotalAssignments)
            throw new InvalidOperationException("Aggregate skill assignment counts do not reconcile.");

        var names = totals.Values
            .SelectMany(s => s.Skills)
            .GroupBy(x => x.Key.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(x => (long)x.Value.Count), StringComparer.OrdinalIgnoreCase);

        if (names.Count != assignments.AssignedSkillNames.Count ||
            names.Any(x => assignments.AssignedSkillNames.GetValueOrDefault(x.Key) != x.Value))
        {
            throw new InvalidOperationException("Aggregate skill name distributions do not reconcile.");
        }
    }
}