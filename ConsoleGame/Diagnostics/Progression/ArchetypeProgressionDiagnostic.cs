using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.Diagnostics.Validation;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Models.ArchetypeProgressionSettings;

namespace ConsoleGame.Diagnostics.Progression;

public static class ArchetypeProgressionDiagnostic
{
    #region Diagnostic Orchestration

    public static void Run(SeedDataAudit audit, IReadOnlyCollection<Archetype> archetypes, IReadOnlyCollection<Skill> skills,
        Func<Archetype, int, CombatProfile> getCombatProfile, Func<Archetype, int, DamageSkill, decimal> getSkillDamage, int maximumLevel = 20)
    {
        ArgumentNullException.ThrowIfNull(audit);
        ArgumentNullException.ThrowIfNull(archetypes);
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(getCombatProfile);
        ArgumentNullException.ThrowIfNull(getSkillDamage);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLevel);

        ArchetypeProgressionReporter.PrintHeader(maximumLevel);

        foreach (var archetype in archetypes.OrderBy(a => a.Id))
        {
            var archetypeSkills = skills.Where(s => s.ArchetypeId == archetype.Id)
                .OrderBy(s => s.RequiredLevel).ThenBy(s => s.Id).ToList();

            RunArchetype(audit, archetype, archetypeSkills, getCombatProfile, getSkillDamage, maximumLevel);
        }
    }

    private static void RunArchetype(SeedDataAudit audit, Archetype archetype, List<Skill> skills,
        Func<Archetype, int, CombatProfile> getCombatProfile, Func<Archetype, int, DamageSkill, decimal> getSkillDamage, int maximumLevel)
    {
        ArchetypeProgressionReporter.PrintArchetypeHeader(archetype, skills);

        for (var level = 1; level <= maximumLevel; level++)
        {
            var key = $"{archetype.Name}/L{level}";

            var profile = getCombatProfile(archetype, level);

            if (!ArchetypeProgressionValidator.ValidateCombatProfile(audit, key, profile))
                continue;

            RunLevel(audit, key, archetype, level, skills, profile, getSkillDamage);
        }
    }

    private static void RunLevel(SeedDataAudit audit, string key, Archetype archetype, int level, List<Skill> skills,
        CombatProfile profile, Func<Archetype, int, DamageSkill, decimal> getSkillDamage)
    {
        var unlockedSkills = skills.Where(s => s.RequiredLevel <= level).ToList();

        var newlyUnlockedSkills = unlockedSkills.Where(s => s.RequiredLevel == level).ToList();

        ArchetypeProgressionValidator.ValidateSkillAffordability(audit, archetype, unlockedSkills, profile, level);

        var validSkills = unlockedSkills.Where(s => ArchetypeProgressionValidator.ValidateSkill(audit, key, s)).ToList();

        var damageOptions = BuildDamageOptions(audit, key, archetype, level, validSkills, getSkillDamage);

        var supportReserve = CalculateSupportReserve(validSkills, profile);

        ArchetypeProgressionValidator.ValidateSupportReserve(audit, key, profile, validSkills, supportReserve);

        ArchetypeProgressionReporter.PrintLevelHeader(level, profile, skills.Count, unlockedSkills, newlyUnlockedSkills, supportReserve);

        var soloDamage = SimulateIndividualSkills(audit, key, profile, damageOptions);

        ArchetypeProgressionReporter.PrintSkillDetails(unlockedSkills, damageOptions, profile, soloDamage);

        foreach (var enemyCount in TargetCounts)
            RunTargetScenarios(audit, key, profile, damageOptions, unlockedSkills, enemyCount, supportReserve);
    }

    #endregion

    #region Skill Options

    private static List<DamageOption> BuildDamageOptions(SeedDataAudit audit, string key, Archetype archetype, int level,
        List<Skill> validSkills, Func<Archetype, int, DamageSkill, decimal> getSkillDamage)
    {
        var options = new List<DamageOption>();

        foreach (var skill in validSkills.OfType<DamageSkill>())
        {
            if (!ArchetypeProgressionValidator.ValidateDamageTarget(audit, key, skill))
                continue;

            var damage = getSkillDamage(archetype, level, skill);

            if (!ArchetypeProgressionValidator.ValidateDamage(audit, key, skill, damage))
                continue;

            var option = new DamageOption(skill, damage);

            if (!ArchetypeProgressionValidator.ValidateDamageOption(audit, key, option))
                continue;

            options.Add(option);
        }

        return options;
    }

    private static decimal CalculateSupportReserve(IReadOnlyCollection<Skill> validSkills, CombatProfile profile)
    {
        return validSkills.Where(s => s is not DamageSkill && s.Cost <= profile.MaxResource)
            .Select(s => (decimal)s.Cost)
            .DefaultIfEmpty(0M)
            .Max();
    }

    #endregion

    #region Individual Skill Simulations

    private static Dictionary<(int SkillId, int EnemyCount), decimal> SimulateIndividualSkills(SeedDataAudit audit, string key,
        CombatProfile profile, List<DamageOption> options)
    {
        var results = new Dictionary<(int SkillId, int EnemyCount), decimal>();

        foreach (var option in options)
        {
            foreach (var enemyCount in TargetCounts)
            {
                var scenarioKey = $"{key}/Solo/{option.Skill.Id}/{enemyCount}Enemies";

                List<DamageOption> soloOptions = [option];

                var actions = ArchetypeProgressionSimulator.BuildActions(soloOptions, profile, enemyCount);

                var result = ArchetypeProgressionSimulator.Simulate(profile, actions, RotationStrategy.Greedy, SUSTAINED_ROUNDS, 0M);

                ArchetypeProgressionValidator.ValidateSimulationResult(
                    audit, scenarioKey, profile, result, SUSTAINED_ROUNDS, soloOptions, enemyCount);

                ArchetypeProgressionValidator.ValidateSoloSimulation(
                    audit, scenarioKey, profile, result, option);

                results.Add((option.Skill.Id, enemyCount), result.DamagePerTurn);
            }
        }

        return results;
    }

    #endregion

    #region Target-Aware Rotation Simulations

    private static void RunTargetScenarios(SeedDataAudit audit, string key, CombatProfile profile, List<DamageOption> options,
        List<Skill> unlockedSkills, int enemyCount, decimal supportReserve)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(enemyCount);

        var actions = ArchetypeProgressionSimulator.BuildActions(options, profile, enemyCount);

        foreach (var duration in EncounterDurations)
        {
            var scenarioKey = $"{key}/{enemyCount}Enemies/{duration}Rounds";

            var results = new Dictionary<RotationStrategy, ArchetypeSimulationResult>();

            foreach (var strategy in Strategies)
            {
                var strategyKey = $"{scenarioKey}/{strategy}";

                var result = ArchetypeProgressionSimulator.Simulate(profile, actions, strategy, duration, supportReserve);

                ArchetypeProgressionValidator.ValidateSimulationResult(
                    audit, strategyKey, profile, result, duration, options, enemyCount);

                results.Add(strategy, result);
            }

            // Validate the original simulation results before any reporting fallback.
            // A fallback must never conceal an invalid raw beam plan.
            var usedGreedyFallback = ApplyGreedyFallback(audit, scenarioKey, results);

            ArchetypeProgressionValidator.ValidateRotationComparison(
                audit, scenarioKey, results, duration);

            ArchetypeProgressionReporter.PrintRotationComparison(
                profile, results, enemyCount, duration, usedGreedyFallback);

            foreach (var (strategy, result) in results)
            {
                ArchetypeProgressionReporter.PrintRotationSummary(
                    strategy, result, unlockedSkills, enemyCount);
            }
        }
    }

    private static bool ApplyGreedyFallback(SeedDataAudit audit, string key,
        Dictionary<RotationStrategy, ArchetypeSimulationResult> results)
    {
        var hasGreedy = results.TryGetValue(RotationStrategy.Greedy, out var greedy);

        var hasBurst = results.TryGetValue(RotationStrategy.BurstDamage, out var burst);

        audit.Require(hasGreedy && hasBurst, "Archetype simulation", key,
            "Greedy or BurstDamage comparison result is missing.");

        if (!hasGreedy || !hasBurst || greedy == null || burst == null)
            return false;

        if (burst.TotalDamage >= greedy.TotalDamage)
            return false;

        // Use the complete Greedy result, not only its damage total.
        // Its resource, action and damage attribution measurements must remain consistent.
        results[RotationStrategy.BurstDamage] = greedy;

        return true;
    }

    #endregion
}