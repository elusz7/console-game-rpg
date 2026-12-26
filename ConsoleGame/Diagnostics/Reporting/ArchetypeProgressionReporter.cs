using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Models.ArchetypeProgressionSettings;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Reporting;

internal static class ArchetypeProgressionReporter
{
    private const string SignedFormat = "+0.00;-0.00;0.00";

    #region Header Reporting

    internal static void PrintHeader(int maximumLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumLevel);

        Console.WriteLine("\nARCHETYPE RESOURCE AND SKILL PROGRESSION");

        Console.WriteLine($"Levels: 1-{maximumLevel}");
        Console.WriteLine($"Enemy counts: {string.Join(", ", TargetCounts)}");
        Console.WriteLine($"Measured encounter durations: {string.Join(", ", EncounterDurations)} rounds");
        Console.WriteLine($"Warmup: {WARMUP_TURNS} rounds for {SUSTAINED_ROUNDS}-round scenarios only; short encounters start full.");

        PrintSection("SIMULATION SCOPE");

        Console.WriteLine("Equipment profile: Scheduled; fixed selection seed=42; includes intermediate enchantments.");
        Console.WriteLine("Damage model: target-aware, zero defense and resistance; enemy count remains constant.");
        Console.WriteLine("SingleEnemy hits one enemy; AllEnemies hits every enemy.");
        Console.WriteLine("Resource cost and cooldown apply once per activation, regardless of target count.");
        Console.WriteLine("Runes, dodge, elemental status effects, support effects, consumables, overkill and enemy deaths are excluded.");
        Console.WriteLine("Resource recovery and cooldown advancement occur at the end of each round.");
        Console.WriteLine("Ordinary skills initialize ready; ultimate skills require an initial charge.");

        PrintSection("ROTATION STRATEGIES");

        Console.WriteLine("Greedy: highest immediately available damage.");
        Console.WriteLine("BurstDamage: uses a greedy warmup in sustained scenarios, then plans the measured horizon; it can spend down resources at the end.");
        Console.WriteLine($"BurstDamage uses approximate finite-horizon planning with beam width {BURST_BEAM_WIDTH}; best of the beam plan and greedy benchmark.");
        Console.WriteLine("ResourceEfficient: highest extra damage above a basic attack per resource spent.");
        Console.WriteLine("UltimatePriority: prioritize ready ultimates and reserve resource for the next charge.");
        Console.WriteLine("Balanced: preserve enough resource for the most expensive affordable non-damage skill; support is not cast.");

        PrintSection("RESOURCE AND ACTION DEFINITIONS");

        Console.WriteLine("Resource-starved: no beneficial ready skill affordable.");
        Console.WriteLine("Resource-limited: a stronger ready skill is unaffordable.");
        Console.WriteLine("Strategic basic: basic attack chosen despite an affordable beneficial skill.");
        Console.WriteLine("Minimum and average resource pools are measured after recovery.");
        Console.WriteLine("Ending resource includes final-round recovery.");
        Console.WriteLine("Resource restriction observations are not necessarily mutually exclusive.");
        Console.WriteLine("Wasted recovery represents potential resource recovery that exceeds available capacity.");

        PrintSection("MEASUREMENT CONVENTIONS");

        Console.WriteLine("Combat profiles, damage estimates, resource calculations and statistical ratios retain decimal precision.");
        Console.WriteLine("Damage previews reflect production damage calculations against the controlled zero-mitigation target.");
        Console.WriteLine("Expected damage describes modeled damage, not actual HP removed during a live encounter.");
        Console.WriteLine("Cooldowns, skill activations, basic attacks and round counts remain integral.");
        Console.WriteLine("DPR = total modeled damage per measured round.");
        Console.WriteLine("Per-enemy DPR distributes total modeled damage across the configured enemy population.");
        Console.WriteLine("Incremental skill damage compares one skill activation against one replacement basic attack.");
        Console.WriteLine("Basic attack benchmarks assume one basic attack every measured round.");
        Console.WriteLine("Ratios with unavailable denominators are displayed as '-'.");
        Console.WriteLine("Signed differences distinguish improvements from reductions.");
        Console.WriteLine("Finite-horizon performance does not necessarily represent indefinitely sustainable damage.");

        Console.WriteLine();
        Console.WriteLine("This diagnostic isolates offensive rotation and resource behavior.");
        Console.WriteLine("Use SkillProgression for actual skill activation and support mechanics.");
        Console.WriteLine("Use CombatSurvival and CombatEndurance for combat survivability and campaign resource demands.");
    }

    internal static void PrintArchetypeHeader(Archetype archetype, IReadOnlyCollection<Skill> skills)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        ArgumentNullException.ThrowIfNull(skills);

        Console.WriteLine($"\n{new string('=', 90)}");
        Console.WriteLine($"ARCHETYPE: {archetype.Name.ToUpperInvariant()}");
        Console.WriteLine(new string('=', 90));

        Console.WriteLine($"Total skills: {skills.Count:N0}");
        Console.WriteLine($"Damage skills: {skills.OfType<DamageSkill>().Count():N0}");
        Console.WriteLine($"Non-damage skills: {skills.Count(skill => skill is not DamageSkill):N0}");
        Console.WriteLine($"Ultimate skills: {skills.OfType<UltimateSkill>().Count():N0}");

        Console.WriteLine("Skill totals describe the archetype's complete supplied skill pool, including locked skills.");
    }

    #endregion

    #region Level Reporting

    internal static void PrintLevelHeader(int level, CombatProfile profile, int totalSkills, List<Skill> unlockedSkills,
        List<Skill> newlyUnlockedSkills, decimal supportReserve)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegative(totalSkills);

        ArgumentNullException.ThrowIfNull(unlockedSkills);
        ArgumentNullException.ThrowIfNull(newlyUnlockedSkills);

        Console.WriteLine($"\nLEVEL {level:D2}");

        PrintCombatProfile(profile, supportReserve);

        PrintSkillAvailability(profile, totalSkills, unlockedSkills, newlyUnlockedSkills);
    }

    private static void PrintCombatProfile(CombatProfile profile, decimal supportReserve)
    {
        PrintSection("COMBAT PROFILE");

        Console.WriteLine($"Maximum resource: {profile.MaxResource:F2}");
        Console.WriteLine($"Natural recovery per round: {profile.RecoveryPerTurn:F2}");
        Console.WriteLine($"Single-target basic attack damage: {profile.BasicAttackDamage:F2}");

        Console.WriteLine($"Recovery per round as percentage of maximum pool: {FormatPercent(profile.RecoveryPerTurn, profile.MaxResource)}");

        Console.WriteLine($"Theoretical recovery rounds from empty: {GetRecoveryTurns(profile.MaxResource, profile.RecoveryPerTurn)}");

        Console.WriteLine($"Balanced support reserve: {supportReserve:F2}");
        Console.WriteLine($"Support reserve as percentage of maximum pool: {FormatPercent(supportReserve, profile.MaxResource)}");

        var discretionaryResource = Math.Max(0M, profile.MaxResource - supportReserve);

        Console.WriteLine($"Resource available above support reserve: {discretionaryResource:F2}");

        Console.WriteLine($"Discretionary resource share: {FormatPercent(discretionaryResource, profile.MaxResource)}");

        Console.WriteLine("Recovery rounds assume uninterrupted natural recovery without further expenditure.");
    }

    private static void PrintSkillAvailability(CombatProfile profile, int totalSkills, List<Skill> unlockedSkills,
        List<Skill> newlyUnlockedSkills)
    {
        PrintSection("SKILL AVAILABILITY");

        var affordable = unlockedSkills.Count(skill => skill.Cost <= profile.MaxResource);
        var unaffordable = unlockedSkills.Count - affordable;

        Console.WriteLine($"Unlocked skills: {PctWithCount(unlockedSkills.Count, totalSkills)}");
        Console.WriteLine($"Locked skills: {totalSkills - unlockedSkills.Count:N0}");

        Console.WriteLine($"Affordable unlocked skills: {PctWithCount(affordable, unlockedSkills.Count)}");
        Console.WriteLine($"Unaffordable unlocked skills: {PctWithCount(unaffordable, unlockedSkills.Count)}");

        var damageSkills = unlockedSkills.OfType<DamageSkill>().ToArray();

        var affordableDamage = damageSkills.Count(skill => skill.Cost <= profile.MaxResource);

        Console.WriteLine($"Unlocked damage skills: {damageSkills.Length:N0}");
        Console.WriteLine($"Affordable unlocked damage skills: {PctWithCount(affordableDamage, damageSkills.Length)}");

        var ultimates = unlockedSkills.OfType<UltimateSkill>().ToArray();

        var affordableUltimates = ultimates.Count(skill => skill.Cost <= profile.MaxResource);

        Console.WriteLine($"Unlocked ultimate skills: {ultimates.Length:N0}");
        Console.WriteLine($"Affordable unlocked ultimate skills: {PctWithCount(affordableUltimates, ultimates.Length)}");

        if (newlyUnlockedSkills.Count > 0)
        {
            Console.WriteLine($"New skills: {string.Join(", ", newlyUnlockedSkills.OrderBy(skill => skill.Name).Select(skill => skill.Name))}");
        }

        if (unaffordable > 0)
        {
            Console.WriteLine("Unlocked but unaffordable:");

            foreach (var skill in unlockedSkills.Where(skill => skill.Cost > profile.MaxResource).OrderBy(skill => skill.Cost).ThenBy(skill => skill.Name))
                Console.WriteLine($"  {skill.Name}: cost={skill.Cost}; pool={profile.MaxResource:F2}; shortfall={skill.Cost - profile.MaxResource:F2}");
        }

        Console.WriteLine("Affordability is evaluated against maximum resource capacity, not current cooldown readiness.");
    }

    #endregion

    #region Individual Skill Analysis

    internal static void PrintSkillDetails(List<Skill> skills, List<DamageOption> damageOptions, CombatProfile profile,
        IReadOnlyDictionary<(int SkillId, int EnemyCount), decimal> soloDamage)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(damageOptions);
        ArgumentNullException.ThrowIfNull(soloDamage);

        var orderedSkills = skills.OrderBy(skill => skill.RequiredLevel).ThenBy(skill => skill.Name).ToArray();

        var orderedDamage = damageOptions.OrderBy(option => option.Skill.RequiredLevel).ThenBy(option => option.Skill.Name).ToArray();

        PrintSkillResourceRequirements(orderedSkills, profile);
        PrintSkillDamageByTargetCount(orderedDamage);
        PrintSkillDamageAdvantage(orderedDamage, profile);
        PrintSkillDamageEfficiency(orderedDamage, profile);
        PrintIndividualSustainedDamage(orderedDamage, profile, soloDamage);
    }

    private static void PrintSkillResourceRequirements(IReadOnlyCollection<Skill> skills, CombatProfile profile)
    {
        PrintSection("INDIVIDUAL SKILL RESOURCE REQUIREMENTS");

        if (skills.Count == 0)
        {
            Console.WriteLine("No unlocked skills.");
            return;
        }

        Console.WriteLine(
            $"{"Skill",-30} {"Unlock",6} {"Cost",8} {"Pool %",10} {"Recover",9} {"CD",5} {"Target",15} {"Affordable",12}");

        Console.WriteLine(new string('-', 110));

        foreach (var skill in skills)
        {
            var cost = (decimal)skill.Cost;

            var percentage = FormatPercent(cost, profile.MaxResource, "F1");

            var affordable = cost <= profile.MaxResource;

            var recoveryTurns = GetRecoveryTurns(cost, profile.RecoveryPerTurn);

            Console.WriteLine(
                $"{skill.Name,-30} {skill.RequiredLevel,6} {cost,8:F2} {percentage,10} {recoveryTurns,9} {skill.Cooldown,5} {skill.TargetType,15} {(affordable ? "Yes" : "No"),12}");
        }

        Console.WriteLine();
        Console.WriteLine("Recover = theoretical uninterrupted natural recovery rounds required to replace one activation's cost.");
        Console.WriteLine("Recover does not include cooldown waiting time.");
        Console.WriteLine("A finite recovery time does not make a skill affordable when its cost exceeds maximum resource.");
    }

    private static void PrintSkillDamageByTargetCount(IReadOnlyCollection<DamageOption> options)
    {
        PrintSection("MODELED SKILL DAMAGE BY ENEMY COUNT");

        if (options.Count == 0)
        {
            Console.WriteLine("No unlocked damage skills.");
            return;
        }

        var headers = GetTargetHeaders();

        Console.WriteLine($"{"Skill",-30} {"Target",15} {headers}");
        Console.WriteLine(new string('-', 46 + TargetCounts.Length * 15));

        foreach (var option in options)
        {
            var columns = string.Join(" ", TargetCounts.Select(count => $"{option.GetExpectedDamage(count),14:F2}"));

            Console.WriteLine($"{option.Skill.Name,-30} {option.Skill.TargetType,15} {columns}");
        }

        Console.WriteLine();
        Console.WriteLine("Damage is the total modeled damage across all affected targets.");
        Console.WriteLine("Single-target skills do not gain damage merely because additional enemies are present.");
    }

    private static void PrintSkillDamageAdvantage(IReadOnlyCollection<DamageOption> options, CombatProfile profile)
    {
        PrintSection("INCREMENTAL SKILL DAMAGE ABOVE ONE BASIC ATTACK");

        if (options.Count == 0)
        {
            Console.WriteLine("No unlocked damage skills.");
            return;
        }

        var headers = GetTargetHeaders();

        Console.WriteLine($"{"Skill",-30} {headers}");
        Console.WriteLine(new string('-', 31 + TargetCounts.Length * 15));

        foreach (var option in options)
        {
            var columns = string.Join(" ", TargetCounts.Select(count =>
            {
                var advantage = option.GetExpectedDamage(count) - profile.BasicAttackDamage;

                return $"{advantage.ToString(SignedFormat),14}";
            }));

            Console.WriteLine($"{option.Skill.Name,-30} {columns}");
        }

        Console.WriteLine();
        Console.WriteLine($"Replacement basic attack benchmark: {profile.BasicAttackDamage:F2}");
        Console.WriteLine("Positive values indicate additional damage from replacing one basic attack with the skill.");
        Console.WriteLine("Negative values indicate a damage loss under the controlled model.");
        Console.WriteLine("This comparison does not account for support effects, elemental effects or tactical utility.");
    }

    private static void PrintSkillDamageEfficiency(IReadOnlyCollection<DamageOption> options, CombatProfile profile)
    {
        PrintSection("INCREMENTAL SKILL DAMAGE PER RESOURCE");

        if (options.Count == 0)
        {
            Console.WriteLine("No unlocked damage skills.");
            return;
        }

        var headers = GetTargetHeaders();

        Console.WriteLine($"{"Skill",-30} {headers}");
        Console.WriteLine(new string('-', 31 + TargetCounts.Length * 15));

        foreach (var option in options)
        {
            var cost = (decimal)option.Skill.Cost;

            var columns = string.Join(" ", TargetCounts.Select(count =>
            {
                var advantage = option.GetExpectedDamage(count) - profile.BasicAttackDamage;

                return $"{FormatResourceEfficiency(advantage, cost),14}";
            }));

            var affordability = cost > profile.MaxResource ? " [UNAFFORDABLE]" : string.Empty;

            Console.WriteLine($"{option.Skill.Name,-30} {columns}{affordability}");
        }

        Console.WriteLine();
        Console.WriteLine("Efficiency = (skill damage - replacement basic attack damage) / skill resource cost.");
        Console.WriteLine("This is incremental damage efficiency, not total skill damage per resource.");
        Console.WriteLine("FREE+ indicates additional damage without resource expenditure.");
        Console.WriteLine("FREE= indicates equivalent damage without resource expenditure.");
        Console.WriteLine("FREE- indicates lower damage without resource expenditure.");
        Console.WriteLine("Efficiency does not account for cooldown availability or future resource recovery.");
    }

    private static void PrintIndividualSustainedDamage(IReadOnlyCollection<DamageOption> options, CombatProfile profile,
        IReadOnlyDictionary<(int SkillId, int EnemyCount), decimal> soloDamage)
    {
        PrintSection("INDIVIDUAL SKILL SUSTAINED DAMAGE PER ROUND");

        Console.WriteLine("Greedy single-skill rotation with basic attacks between activations.");

        if (options.Count == 0)
        {
            Console.WriteLine("No unlocked damage skills.");
            return;
        }

        var headers = GetTargetHeaders();

        Console.WriteLine($"{"Skill",-30} {headers}");
        Console.WriteLine(new string('-', 31 + TargetCounts.Length * 15));

        foreach (var option in options)
        {
            var columns = string.Join(" ", TargetCounts.Select(count =>
            {
                if (!soloDamage.TryGetValue((option.Skill.Id, count), out var damage))
                    throw new InvalidOperationException($"Missing individual sustained damage measurement for {option.Skill.Name}, {count} enemies.");

                return $"{damage,14:F2}";
            }));

            Console.WriteLine($"{option.Skill.Name,-30} {columns}");
        }

        PrintSection("INDIVIDUAL SUSTAINED IMPROVEMENT ABOVE BASIC ATTACKS");

        Console.WriteLine($"{"Skill",-30} {headers}");
        Console.WriteLine(new string('-', 31 + TargetCounts.Length * 15));

        foreach (var option in options)
        {
            var columns = string.Join(" ", TargetCounts.Select(count =>
            {
                var damage = soloDamage[(option.Skill.Id, count)];

                return $"{FormatImprovement(damage, profile.BasicAttackDamage),14}";
            }));

            Console.WriteLine($"{option.Skill.Name,-30} {columns}");
        }

        Console.WriteLine();
        Console.WriteLine("Sustained damage includes basic attacks during cooldown and resource waits.");
        Console.WriteLine("The individual skill benchmark does not include interactions with other damage skills.");
        Console.WriteLine("Improvement is relative to performing one basic attack every round.");
    }

    #endregion

    #region Rotation Comparisons

    internal static void PrintRotationComparison(CombatProfile profile,
        IReadOnlyDictionary<RotationStrategy, ArchetypeSimulationResult> results, int enemyCount, int duration,
        bool usedGreedyFallback)
    {
        ArgumentNullException.ThrowIfNull(results);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(enemyCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(duration);

        Console.WriteLine(
            $"\nTARGET-AWARE ROTATION COMPARISON - {enemyCount} {(enemyCount == 1 ? "ENEMY" : "ENEMIES")} / {duration} MEASURED ROUNDS");

        if (results.Count == 0)
        {
            Console.WriteLine("No rotation results.");
            return;
        }

        var ordered = results.OrderBy(pair => pair.Key).ToArray();

        PrintBasicAttackBenchmark(profile, enemyCount, duration);

        PrintRotationDamage(profile, ordered, enemyCount, duration);

        PrintRotationActionUtilization(ordered, duration);

        PrintRotationResourceEconomy(profile, ordered, duration);

        PrintRotationRelativePerformance(ordered, duration);

        PrintRotationExtrema(ordered);

        if (usedGreedyFallback)
            Console.WriteLine("BurstDamage: greedy fallback outperformed the bounded beam plan.");

        Console.WriteLine("Rotation comparisons apply only to the configured enemy count and measured horizon.");
    }

    private static void PrintBasicAttackBenchmark(CombatProfile profile, int enemyCount, int duration)
    {
        var basicTotal = profile.BasicAttackDamage * duration;

        PrintSection("BASIC-ATTACK-ONLY BENCHMARK");

        Console.WriteLine($"Measured rounds: {duration:N0}");
        Console.WriteLine($"Enemy count: {enemyCount:N0}");

        Console.WriteLine($"Damage per basic attack: {profile.BasicAttackDamage:F2}");
        Console.WriteLine($"Total benchmark damage: {basicTotal:F2}");
        Console.WriteLine($"Benchmark DPR: {profile.BasicAttackDamage:F2}");

        Console.WriteLine($"Benchmark DPR per configured enemy: {Ratio(profile.BasicAttackDamage, enemyCount)}");

        Console.WriteLine("One basic attack per round; no modeled skill resource expenditure.");
    }

    private static void PrintRotationDamage(CombatProfile profile,
        IReadOnlyCollection<KeyValuePair<RotationStrategy, ArchetypeSimulationResult>> results, int enemyCount,
        int duration)
    {
        PrintSection("ROTATION DAMAGE PERFORMANCE");

        Console.WriteLine(
            $"{"Strategy",-20} {"Total damage",15} {"DPR",12} {"DPR/enemy",12} {"Extra damage",15} {"Extra DPR",12} {"Improvement",14}");

        Console.WriteLine(new string('-', 108));

        var basicTotal = profile.BasicAttackDamage * duration;

        foreach (var (strategy, result) in results)
        {
            var extraDamage = result.TotalDamage - basicTotal;

            var extraDpr = result.DamagePerTurn - profile.BasicAttackDamage;

            var improvement = FormatImprovement(result.DamagePerTurn, profile.BasicAttackDamage);

            Console.WriteLine(
                $"{strategy,-20} {result.TotalDamage,15:F2} {result.DamagePerTurn,12:F2} {result.DamagePerTurn / enemyCount,12:F2} {extraDamage.ToString(SignedFormat),15} {extraDpr.ToString(SignedFormat),12} {improvement,14}");
        }

        Console.WriteLine();
        Console.WriteLine("Extra damage and extra DPR are relative to the basic-attack-only benchmark.");
        Console.WriteLine("DPR/enemy distributes total damage across the configured enemy count; it does not imply equal damage to every target.");
    }

    private static void PrintRotationActionUtilization(
        IReadOnlyCollection<KeyValuePair<RotationStrategy, ArchetypeSimulationResult>> results, int duration)
    {
        PrintSection("ROTATION ACTION UTILIZATION");

        Console.WriteLine(
            $"{"Strategy",-20} {"Skills",8} {"Basic",8} {"Ultimates",10} {"Skill %",10} {"Basic %",10} {"Ult %",10} {"Strategic",10} {"Strategic %",12}");

        Console.WriteLine(new string('-', 116));

        foreach (var (strategy, result) in results)
        {
            Console.WriteLine(
                $"{strategy,-20} {result.SkillUses,8:N0} {result.BasicAttacks,8:N0} {result.UltimateUses,10:N0} {FormatPercent(result.SkillUses, duration),10} {FormatPercent(result.BasicAttacks, duration),10} {FormatPercent(result.UltimateUses, duration),10} {result.StrategicBasicAttacks,10:N0} {FormatPercent(result.StrategicBasicAttacks, duration),12}");
        }

        Console.WriteLine();
        Console.WriteLine("Skill, basic, ultimate and strategic-basic percentages use measured rounds as their denominator.");
        Console.WriteLine("Ultimate activations are included in skill activations.");
        Console.WriteLine("Strategic basic attacks are included in basic attacks.");

        PrintSection("CONDITIONAL ACTION UTILIZATION");

        Console.WriteLine(
            $"{"Strategy",-20} {"Ordinary skills",16} {"Ult/skills %",15} {"Strategic/basic %",19} {"Other basics",14}");

        Console.WriteLine(new string('-', 92));

        foreach (var (strategy, result) in results)
        {
            var ordinarySkills = result.SkillUses - result.UltimateUses;

            var otherBasics = result.BasicAttacks - result.StrategicBasicAttacks;

            Console.WriteLine(
                $"{strategy,-20} {ordinarySkills,16:N0} {FormatPercent(result.UltimateUses, result.SkillUses),15} {FormatPercent(result.StrategicBasicAttacks, result.BasicAttacks),19} {otherBasics,14:N0}");
        }

        Console.WriteLine();
        Console.WriteLine("Other basic attacks are basic attacks not classified as strategic.");
        Console.WriteLine("They may reflect cooldown restrictions, resource restrictions or a lack of beneficial damage skills.");
    }

    private static void PrintRotationResourceEconomy(CombatProfile profile,
        IReadOnlyCollection<KeyValuePair<RotationStrategy, ArchetypeSimulationResult>> results, int duration)
    {
        PrintSection("ROTATION RESOURCE AVAILABILITY");

        Console.WriteLine(
            $"{"Strategy",-20} {"Starved",9} {"Starved %",11} {"Limited",9} {"Limited %",11} {"Min pool",12} {"Avg pool",12} {"End pool",12}");

        Console.WriteLine(new string('-', 103));

        foreach (var (strategy, result) in results)
        {
            Console.WriteLine(
                $"{strategy,-20} {result.ResourceStarvedTurns,9:N0} {FormatPercent(result.ResourceStarvedTurns, duration),11} {result.ResourceLimitedTurns,9:N0} {FormatPercent(result.ResourceLimitedTurns, duration),11} {result.MinimumResource,12:F2} {result.AverageResource,12:F2} {result.EndingResource,12:F2}");
        }

        PrintSection("NORMALIZED RESOURCE POOL OBSERVATIONS");

        Console.WriteLine(
            $"{"Strategy",-20} {"Min pool %",14} {"Avg pool %",14} {"End pool %",14} {"Ending deficit",17} {"Deficit %",12}");

        Console.WriteLine(new string('-', 96));

        foreach (var (strategy, result) in results)
        {
            var endingDeficit = profile.MaxResource - result.EndingResource;

            Console.WriteLine(
                $"{strategy,-20} {FormatPercent(result.MinimumResource, profile.MaxResource),14} {FormatPercent(result.AverageResource, profile.MaxResource),14} {FormatPercent(result.EndingResource, profile.MaxResource),14} {endingDeficit,17:F2} {FormatPercent(endingDeficit, profile.MaxResource),12}");
        }

        PrintSection("RESOURCE RECOVERY UTILIZATION");

        var potentialRecovery = profile.RecoveryPerTurn * duration;

        Console.WriteLine($"Potential natural recovery over measured horizon: {potentialRecovery:F2}");

        Console.WriteLine();

        Console.WriteLine(
            $"{"Strategy",-20} {"Recovered",14} {"Wasted",14} {"Recovery %",14} {"Waste %",12} {"Waste/round",14}");

        Console.WriteLine(new string('-', 93));

        foreach (var (strategy, result) in results)
        {
            var recovered = potentialRecovery - result.WastedResource;

            Console.WriteLine(
                $"{strategy,-20} {recovered,14:F2} {result.WastedResource,14:F2} {FormatPercent(recovered, potentialRecovery),14} {FormatPercent(result.WastedResource, potentialRecovery),12} {Ratio(result.WastedResource, duration),14}");
        }

        Console.WriteLine();
        Console.WriteLine("Potential recovery assumes the configured natural recovery amount is offered at every measured round end.");
        Console.WriteLine("Recovered resource is derived from potential recovery minus recorded wasted recovery.");
        Console.WriteLine("Recovery utilization is not equivalent to damage efficiency.");
        Console.WriteLine("An offensive rotation may intentionally consume resources near the end of its measured horizon.");

        PrintSection("ENDING RESOURCE RECOVERY REQUIREMENTS");

        Console.WriteLine(
            $"{"Strategy",-20} {"End pool",14} {"Missing resource",19} {"Refill rounds",16}");

        Console.WriteLine(new string('-', 72));

        foreach (var (strategy, result) in results)
        {
            var deficit = profile.MaxResource - result.EndingResource;

            var refillRounds = GetRecoveryTurns(deficit, profile.RecoveryPerTurn);

            Console.WriteLine(
                $"{strategy,-20} {result.EndingResource,14:F2} {deficit,19:F2} {refillRounds,16}");
        }

        Console.WriteLine();
        Console.WriteLine("Refill rounds describe theoretical recovery without additional skill expenditure.");
        Console.WriteLine("They do not include travel time, encounter cleanup or cooldown advancement outside the modeled rounds.");
    }

    #endregion

    #region Relative Rotation Performance

    private static void PrintRotationRelativePerformance(
        IReadOnlyCollection<KeyValuePair<RotationStrategy, ArchetypeSimulationResult>> results, int duration)
    {
        PrintSection("ROTATION PERFORMANCE RELATIVE TO GREEDY");

        var greedyEntry = results.FirstOrDefault(pair => pair.Key == RotationStrategy.Greedy);

        if (greedyEntry.Value == null)
        {
            Console.WriteLine("Greedy benchmark unavailable.");
            return;
        }

        var greedy = greedyEntry.Value;

        Console.WriteLine(
            $"{"Strategy",-20} {"Damage change",16} {"DPR change",14} {"Damage %",12} {"End pool delta",17} {"Starved pp",13}");

        Console.WriteLine(new string('-', 99));

        foreach (var (strategy, result) in results)
        {
            var damageDifference = result.TotalDamage - greedy.TotalDamage;

            var dprDifference = result.DamagePerTurn - greedy.DamagePerTurn;

            var resourceDifference = result.EndingResource - greedy.EndingResource;

            var starvationDifference = PercentageValue((decimal)result.ResourceStarvedTurns - greedy.ResourceStarvedTurns, duration);

            Console.WriteLine(
                $"{strategy,-20} {damageDifference.ToString(SignedFormat),16} {dprDifference.ToString(SignedFormat),14} {FormatImprovement(result.TotalDamage, greedy.TotalDamage),12} {resourceDifference.ToString(SignedFormat),17} {starvationDifference.ToString(SignedFormat),13}");
        }

        Console.WriteLine();
        Console.WriteLine("Positive damage changes indicate improvement over Greedy.");
        Console.WriteLine("Positive ending resource changes indicate more resource retained.");
        Console.WriteLine("Negative starvation changes indicate fewer resource-starved rounds.");
        Console.WriteLine("Starved pp = difference in percentage points, not relative percentage change.");
    }

    private static void PrintRotationExtrema(
        IReadOnlyCollection<KeyValuePair<RotationStrategy, ArchetypeSimulationResult>> results)
    {
        PrintSection("ROTATION PERFORMANCE EXTREMA");

        PrintHighest("Highest total damage", result => result.TotalDamage);
        PrintHighest("Highest damage per round", result => result.DamagePerTurn);
        PrintHighest("Highest average resource", result => result.AverageResource);
        PrintHighest("Highest minimum resource", result => result.MinimumResource);
        PrintHighest("Highest ending resource", result => result.EndingResource);

        PrintLowest("Fewest resource-starved rounds", result => result.ResourceStarvedTurns, "N0");
        PrintLowest("Fewest resource-limited rounds", result => result.ResourceLimitedTurns, "N0");
        PrintLowest("Least wasted recovery", result => result.WastedResource);

        PrintHighest("Most ultimate activations", result => result.UltimateUses, "N0");

        Console.WriteLine();
        Console.WriteLine("Tied strategies are reported together.");
        Console.WriteLine("No single metric establishes the universally best rotation.");
        Console.WriteLine("Damage, resource preservation and ultimate availability may represent competing objectives.");

        void PrintHighest(string label, Func<ArchetypeSimulationResult, decimal> selector, string format = "F2")
        {
            var value = results.Max(pair => selector(pair.Value));

            var strategies = results.Where(pair => selector(pair.Value) == value).Select(pair => pair.Key);

            Console.WriteLine($"  {label,-38}: {value.ToString(format)} | {string.Join(", ", strategies)}");
        }

        void PrintLowest(string label, Func<ArchetypeSimulationResult, decimal> selector, string format = "F2")
        {
            var value = results.Min(pair => selector(pair.Value));

            var strategies = results.Where(pair => selector(pair.Value) == value).Select(pair => pair.Key);

            Console.WriteLine($"  {label,-38}: {value.ToString(format)} | {string.Join(", ", strategies)}");
        }
    }

    #endregion

    #region Individual Rotation Summaries

    internal static void PrintRotationSummary(RotationStrategy strategy, ArchetypeSimulationResult result,
        List<Skill> skills, int enemyCount)
    {
        ArgumentNullException.ThrowIfNull(skills);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(enemyCount);

        Console.WriteLine();
        Console.WriteLine($"  {strategy.ToString().ToUpperInvariant()}");

        Console.WriteLine($"    Total damage: {result.TotalDamage:F2}");
        Console.WriteLine($"    Damage per round: {result.DamagePerTurn:F2}");

        Console.WriteLine($"    Skill activations: {result.SkillUses:N0}");
        Console.WriteLine($"    Basic attacks: {result.BasicAttacks:N0}");
        Console.WriteLine($"    Strategic basic attacks: {result.StrategicBasicAttacks:N0}");
        Console.WriteLine($"    Ultimate activations: {result.UltimateUses:N0}");

        Console.WriteLine($"    Resource-starved rounds: {result.ResourceStarvedTurns:N0}");
        Console.WriteLine($"    Resource-limited rounds: {result.ResourceLimitedTurns:N0}");

        Console.WriteLine($"    Minimum resource: {result.MinimumResource:F2}");
        Console.WriteLine($"    Average resource: {result.AverageResource:F2}");
        Console.WriteLine($"    Ending resource: {result.EndingResource:F2}");
        Console.WriteLine($"    Wasted recovery: {result.WastedResource:F2}");
        
        Console.WriteLine($"    Opening resource: {result.OpeningResource:F2}");
        Console.WriteLine($"    Resource spent: {result.ResourceSpent:F2}");
        Console.WriteLine($"    Resource recovered: {result.ResourceRecovered:F2}");
        Console.WriteLine($"    Net resource change: {result.NetResourceChange:+0.00;-0.00;0.00}");

        Console.WriteLine($"    Basic attack damage: {result.BasicAttackDamageDealt:F2}");
        Console.WriteLine($"    Non-ultimate skill damage: {result.NonUltimateSkillDamageDealt:F2}");
        Console.WriteLine($"    Ultimate damage: {result.UltimateDamageDealt:F2}");

        Console.WriteLine($"    Basic damage/round: {result.BasicDamagePerTurn:F2}");
        Console.WriteLine($"    Skill damage/round: {result.SkillDamagePerTurn:F2}");
        Console.WriteLine($"    Ultimate damage/round: {result.UltimateDamagePerTurn:F2}");

        Console.WriteLine($"    Skill damage/resource: {Ratio(result.SkillDamageDealt, result.ResourceSpent)}");
        Console.WriteLine($"    Recovery efficiency: {FormatPercent(result.ResourceRecovered, result.PotentialResourceRecovery)}");
        Console.WriteLine($"    Recovery coverage: {FormatPercent(result.ResourceRecovered, result.ResourceSpent)}");

        PrintSkillUsage(result, skills, enemyCount);
    }

    private static void PrintSkillUsage(ArchetypeSimulationResult result, List<Skill> skills, int enemyCount)
{
    var damageSkills = skills.OfType<DamageSkill>()
        .OrderBy(skill => skill.RequiredLevel).ThenBy(skill => skill.Name).ToArray();

    Console.WriteLine();
    Console.WriteLine("    SKILL UTILIZATION");

    if (damageSkills.Length == 0)
    {
        Console.WriteLine("      No unlocked damage skills.");
        return;
    }

    Console.WriteLine(
        $"      {"Skill",-28} {"Casts",8} {"Cast %",10} {"Targets",8} {"Hits",10} {"Resource",12}");

    Console.WriteLine(new string('-', 91));

    long totalSkillUses = 0;
    long totalTargetHits = 0;
    decimal totalResourceSpent = 0M;

    foreach (var skill in damageSkills)
    {
        var count = result.GetSkillUses(skill.Id);
        var targets = skill.TargetType == TargetType.AllEnemies ? enemyCount : 1;
        var hits = checked((long)count * targets);
        var resourceSpent = (decimal)count * skill.Cost;

        checked
        {
            totalSkillUses += count;
            totalTargetHits += hits;
            totalResourceSpent += resourceSpent;
        }

        Console.WriteLine(
            $"      {skill.Name,-28} {count,8:N0} {FormatPercent(count, result.SkillUses),10} {targets,8:N0} {hits,10:N0} {resourceSpent,12:F2}");
    }

    Console.WriteLine(new string('-', 91));
    Console.WriteLine(
        $"      {"TOTAL",-28} {totalSkillUses,8:N0} {FormatPercent(totalSkillUses, result.SkillUses),10} {"-",8} {totalTargetHits,10:N0} {totalResourceSpent,12:F2}");

    Console.WriteLine();
    Console.WriteLine("    INDIVIDUAL SKILL DAMAGE CONTRIBUTIONS");

    Console.WriteLine(
        $"      {"Skill",-28} {"Damage",14} {"Damage %",11} {"Skill dmg %",13} {"Per cast",12} {"DPR",10} {"Dmg/resource",14}");

    Console.WriteLine(new string('-', 120));

    decimal totalSkillDamage = 0M;

    foreach (var skill in damageSkills)
    {
        var count = result.GetSkillUses(skill.Id);
        var damage = result.GetSkillDamage(skill.Id);
        var resourceSpent = (decimal)count * skill.Cost;

        totalSkillDamage += damage;

        Console.WriteLine(
            $"      {skill.Name,-28} {damage,14:F2} {FormatPercent(damage, result.TotalDamage),11} {FormatPercent(damage, result.SkillDamageDealt),13} {Ratio(damage, count),12} {Ratio(damage, result.MeasuredTurns),10} {Ratio(damage, resourceSpent),14}");
    }

    Console.WriteLine(new string('-', 120));

    Console.WriteLine(
        $"      {"TOTAL",-28} {totalSkillDamage,14:F2} {FormatPercent(totalSkillDamage, result.TotalDamage),11} {FormatPercent(totalSkillDamage, result.SkillDamageDealt),13} {Ratio(totalSkillDamage, totalSkillUses),12} {Ratio(totalSkillDamage, result.MeasuredTurns),10} {Ratio(totalSkillDamage, totalResourceSpent),14}");

    Console.WriteLine();
    Console.WriteLine($"    Total modeled skill target hits: {totalTargetHits:N0}");
    Console.WriteLine($"    Total modeled basic target hits: {result.BasicAttacks:N0}");
    Console.WriteLine($"    Combined modeled target hits: {totalTargetHits + result.BasicAttacks:N0}");
    Console.WriteLine($"    Mean targets per skill activation: {Ratio(totalTargetHits, totalSkillUses)}");

    Console.WriteLine($"    Resource spent from recorded skill usage: {totalResourceSpent:F2}");
    Console.WriteLine($"    Independently recorded resource spent: {result.ResourceSpent:F2}");
    Console.WriteLine($"    Mean resource cost per skill activation: {Ratio(result.ResourceSpent, result.SkillUses)}");

    const decimal tolerance = 0.000001M;

    if (totalSkillUses != result.SkillUses)
        Console.WriteLine("    WARNING: displayed skill activations do not reconcile with recorded activations.");

    if (Math.Abs(totalSkillDamage - result.SkillDamageDealt) > tolerance)
        Console.WriteLine("    WARNING: displayed skill damage does not reconcile with recorded skill damage.");

    if (Math.Abs(totalResourceSpent - result.ResourceSpent) > tolerance)
        Console.WriteLine("    WARNING: skill definition costs do not reconcile with recorded resource expenditure.");

    Console.WriteLine("    Target hits are modeled target applications, not observed successful combat hits.");
    Console.WriteLine("    Damage percentages use total rotation damage; skill damage percentages use total skill damage.");
}

    #endregion

    #region Formatting Helpers

    private static string GetTargetHeaders()
    {
        return string.Join(" ", TargetCounts.Select(count =>
        {
            var label = $"{count} {(count == 1 ? "Enemy" : "Enemies")}";

            return $"{label,14}";
        }));
    }

    private static string GetRecoveryTurns(decimal cost, decimal recovery)
    {
        if (cost <= 0M)
            return "0";

        if (recovery <= 0M)
            return "Never";

        return Math.Ceiling(cost / recovery).ToString("F0");
    }

    private static string FormatPercent(decimal numerator, decimal denominator, string format = "F2")
    {
        return denominator == 0M ? "-" : $"{Pct(numerator, denominator, format)}%";
    }

    private static string FormatImprovement(decimal observed, decimal baseline)
    {
        if (baseline == 0M)
            return "-";

        var improvement = PercentageValue(observed - baseline, baseline);

        return $"{improvement.ToString(SignedFormat)}%";
    }

    private static string FormatResourceEfficiency(decimal advantage, decimal cost)
    {
        if (cost < 0M)
            throw new ArgumentOutOfRangeException(nameof(cost));

        if (cost > 0M)
            return Ratio(advantage, cost);

        return advantage switch
        {
            > 0M => "FREE+",
            < 0M => "FREE-",
            _ => "FREE="
        };
    }

    private static void PrintSection(string title)
    {
        Console.WriteLine();
        Console.WriteLine(title);
        Console.WriteLine(new string('-', 90));
    }

    #endregion
}