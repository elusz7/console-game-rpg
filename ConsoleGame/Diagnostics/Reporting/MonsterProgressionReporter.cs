using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Reporting;

public static class MonsterProgressionReporter
{
    #region Header and Footer

    public static void PrintHeader(int iterations, int maximumLevel, int selectionSeed)
    {
        Console.WriteLine("================ MONSTER PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine($"Campaign floors sampled per level: {iterations:N0}; levels: 1-{maximumLevel}; template selection seed: {selectionSeed}");

        Console.WriteLine();
        Console.WriteLine("SAMPLING AND SCALING");
        Console.WriteLine("Monster combat statistics are procedurally generated using shared reference scaling profiles.");
        Console.WriteLine("Campaign samples use production factory including assigned skills.");
        Console.WriteLine("Supplemental samples use production SetLevel scaling without skill assignment or random elemental identities.");
        Console.WriteLine("Supplemental samples are recorded separately whenever an eligible threat is absent from an individual generated floor.");
        Console.WriteLine("Supplemental samples are excluded from campaign population, strategy exposure, skill assignment and boss progression statistics.");
        Console.WriteLine("Production randomness is not controlled by selection seed.");

        Console.WriteLine();
        Console.WriteLine("COMBAT STATISTICS");
        Console.WriteLine("Triples = min/mean/max; '-' indicates no applicable observations.");
        Console.WriteLine("Effective combat statistics and damage calculations retain decimal precision.");
        Console.WriteLine("Maximum health, skill costs, cooldowns, durations and assignment counts remain integral.");
        Console.WriteLine("Raw damage measurements are recorded before final damage rounding.");
        Console.WriteLine("Floor damage totals describe generated monster strength, not simultaneous incoming damage.");
        Console.WriteLine("Dodge percentages describe calculated dodge probability, not observed combat dodge frequency.");

        Console.WriteLine();
        Console.WriteLine("SKILL ASSIGNMENT AND READINESS");
        Console.WriteLine("Skill power values represent percentages of the applicable offensive or support stat.");
        Console.WriteLine("Damage ratios compare calculated raw skill damage against calculated raw basic attack damage, including basic elemental damage.");
        Console.WriteLine("Damage comparisons exclude target mitigation, dodge, future elemental effects and strategy multipliers.");
        Console.WriteLine("Assigned skills include all recorded assignments, including locked entries.");
        Console.WriteLine("Unlocked skills satisfy the monster's level requirement.");
        Console.WriteLine("Ready skills satisfy level eligibility and opening cooldown readiness.");
        Console.WriteLine("Assigned, unlocked and ready damage observations are reported separately.");
        Console.WriteLine("Off-type damage assignments are permitted and are informational rather than validation failures.");
        Console.WriteLine("Monster skill costs are informational, not player-style resource constraints.");
        Console.WriteLine("Opening readiness does not guarantee that a strategy will select or successfully activate a skill.");

        Console.WriteLine();
        Console.WriteLine("BOSS PROGRESSION");
        Console.WriteLine("Boss phases use neutral elemental damage to trigger actual transitions; no player combat.");
        Console.WriteLine("Intermediate phase transitions are not monster defeats.");
        Console.WriteLine("Boss phase HP totals describe cumulative maximum health across reached phases, excluding healing.");

        Console.WriteLine();
        Console.WriteLine("STATISTICAL VALIDATION");
        Console.WriteLine("Shared skill instances refer to runtime object references shared between different monsters on the same floor.");
        Console.WriteLine("Duplicate skill references refer to repeated references within an individual monster's loadout.");
        Console.WriteLine("Duplicate skill names and duplicate runtime references are distinct observations.");
        Console.WriteLine("Production loadout violations are reported; statistical reconciliation failures terminate the diagnostic.");
    }

    public static void PrintFooter()
    {
        Console.WriteLine("\nAggregate statistical validation: PASSED");

        Console.WriteLine("Production skill and elemental configuration violations are reported separately.");
        Console.WriteLine("Supplemental samples are excluded from campaign population, skill assignment, utilization and boss progression statistics.");
        Console.WriteLine("Skill assignment and opening readiness statistics describe generated loadouts, not actual combat skill utilization.");
        Console.WriteLine("Aggregate rates use pooled observations rather than averages of level percentages.");
        Console.WriteLine("Behavior and threat distributions are descriptive and do not establish independent combat effectiveness.");

        Console.WriteLine("\n================ END MONSTER PROGRESSION ================");
    }

    #endregion

    #region Level Reporting

    public static void PrintLevel(int level,
        Dictionary<ThreatLevel, List<Monster>> eligible,
        Dictionary<ThreatLevel, MonsterProgressionStats> totals,
        Dictionary<(ThreatLevel Threat, DamageType Damage), MonsterProgressionStats> campaign,
        Dictionary<ThreatLevel, MonsterProgressionStats> supplemental,
        MonsterFloorStats floors, BossProgressionStats bosses)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        ArgumentNullException.ThrowIfNull(eligible);
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(supplemental);
        ArgumentNullException.ThrowIfNull(floors);
        ArgumentNullException.ThrowIfNull(bosses);

        Console.WriteLine($"\n================ LEVEL {level:D2} ================");

        PrintFloorStatistics(floors);

        PrintThreatAvailability(level, eligible, totals, supplemental);

        PrintStatsHeader("CAMPAIGN STATS BY THREAT");

        foreach (var (threat, row) in totals.OrderBy(x => x.Key))
            PrintStats(threat.ToString(), row);

        PrintStatsHeader("CAMPAIGN STATS BY THREAT / DAMAGE TYPE");

        foreach (var (key, row) in campaign.OrderBy(x => x.Key))
            PrintStats($"{key.Threat}/{key.Damage}", row);

        PrintPopulationDistributions(totals);

        if (supplemental.Count > 0)
        {
            PrintStatsHeader("SUPPLEMENTAL STATS BY THREAT (stat-only samples; not actual encounters)");

            foreach (var (threat, row) in supplemental.OrderBy(x => x.Key))
                PrintStats(threat.ToString(), row);
        }

        Console.WriteLine("\nSKILL LOADOUTS BY THREAT");

        foreach (var (threat, row) in totals.OrderBy(x => x.Key))
            PrintSkillLoadout(threat, row);

        if (bosses.Completed > 0)
            PrintBosses(bosses);

        Console.WriteLine($"\nLevel {level:D2} statistical validation: PASSED");
    }

    private static void PrintFloorStatistics(MonsterFloorStats floors)
    {
        Console.WriteLine();
        Console.WriteLine("GENERATED FLOOR COMBAT STATISTICS");

        Console.WriteLine($"Floors sampled: {floors.Count.Count:N0}");
        Console.WriteLine($"Total monsters generated: {floors.TotalMonsters:N0}");
        Console.WriteLine($"Monsters per floor: {floors.Count}");
        Console.WriteLine($"Opening HP sum per floor: {floors.HP}");

        Console.WriteLine($"Standard attack sum per floor: {floors.StandardAttack}");
        Console.WriteLine($"Elemental attack sum per floor: {floors.ElementalAttack}");
        Console.WriteLine($"Combined raw basic attack sum per floor: {floors.Attack}");

        Console.WriteLine($"Defense sum per floor: {floors.Defense}");
        Console.WriteLine($"Resistance sum per floor: {floors.Resistance}");
        Console.WriteLine($"Speed sum per floor: {floors.Speed}");

        Console.WriteLine();
        Console.WriteLine("POOLED MONSTER AVERAGES");

        Console.WriteLine($"HP per monster: {Ratio(floors.HP.Sum, floors.TotalMonsters)}");
        Console.WriteLine($"Standard attack per monster: {Ratio(floors.StandardAttack.Sum, floors.TotalMonsters)}");
        Console.WriteLine($"Elemental attack per monster: {Ratio(floors.ElementalAttack.Sum, floors.TotalMonsters)}");
        Console.WriteLine($"Combined raw basic attack per monster: {Ratio(floors.Attack.Sum, floors.TotalMonsters)}");
        Console.WriteLine($"Defense per monster: {Ratio(floors.Defense.Sum, floors.TotalMonsters)}");
        Console.WriteLine($"Resistance per monster: {Ratio(floors.Resistance.Sum, floors.TotalMonsters)}");
        Console.WriteLine($"Speed per monster: {Ratio(floors.Speed.Sum, floors.TotalMonsters)}");

        Console.WriteLine($"Elemental share of raw basic damage: {Pct(floors.ElementalAttack.Sum, floors.Attack.Sum)}%");

        Console.WriteLine();
        Console.WriteLine("Floor totals describe the complete generated population.");
        Console.WriteLine("Pooled monster averages divide total recorded power by total generated monsters.");
        Console.WriteLine("These are not averages of individual floor means.");
    }

    private static void PrintThreatAvailability(int level,
        Dictionary<ThreatLevel, List<Monster>> eligible,
        Dictionary<ThreatLevel, MonsterProgressionStats> totals,
        Dictionary<ThreatLevel, MonsterProgressionStats> supplemental)
    {
        Console.WriteLine("\nTHREAT AVAILABILITY");

        Console.WriteLine($"{"Threat",-10} | {"Eligible templates",18} | {"Newly eligible",14} | {"Campaign monsters",17} | {"Supplemental samples",20}");

        foreach (var threat in Enum.GetValues<ThreatLevel>())
        {
            var pool = eligible.GetValueOrDefault(threat) ?? [];

            var campaignCount = totals.TryGetValue(threat, out var campaignRow) ? campaignRow.Count : 0;
            var supplementalCount = supplemental.TryGetValue(threat, out var supplementalRow) ? supplementalRow.Count : 0;

            Console.WriteLine(
                $"{threat,-10} | {pool.Count,18:N0} | {pool.Count(m => m.Level == level),14:N0} | {campaignCount,17:N0} | {supplementalCount,20:N0}");
        }
    }

    #endregion

    #region Combat Statistics

    private static void PrintStatsHeader(string title)
    {
        Console.WriteLine($"\n{title}");

        Console.WriteLine(
            $"{"Group",-26} {"N",8} {"HP",24} {"Attack",24} {"Defense",24} {"Resistance",24} {"Speed",24} {"Dodge%",24} {"Elemental",24}");
    }

    private static void PrintStats(string name, MonsterProgressionStats s)
    {
        Console.WriteLine(
            $"{name,-26} {s.Count,8:N0} {s.HP.Format(),24} {s.Attack.Format(),24} {s.Defense.Format(),24} {s.Resistance.Format(),24} {s.Speed.Format(),24} {s.Dodge.Format(),24} {s.Elemental.Format(),24}");
    }

    private static void PrintPopulationDistributions(Dictionary<ThreatLevel, MonsterProgressionStats> totals)
    {
        Console.WriteLine();
        Console.WriteLine("CAMPAIGN MONSTER POPULATION DISTRIBUTIONS");

        foreach (var (threat, row) in totals.OrderBy(x => x.Key))
        {
            if (row.Count == 0)
                continue;

            Console.WriteLine();
            Console.WriteLine($"  {threat}: N={row.Count:N0}");

            Console.WriteLine($"    Natural damage types: {Format(row.DamageTypes)}");
            Console.WriteLine($"    Behaviors: {Format(row.Behaviors)}");
            Console.WriteLine($"    Threat classifications: {Format(row.Threats)}");

            Console.WriteLine("    Behavior distribution:");

            foreach (var (behavior, count) in row.Behaviors.OrderBy(x => x.Key))
                Console.WriteLine($"      {behavior,-24} {PctWithCount(count, row.Count)}");

            Console.WriteLine("    Behavior / threat distribution:");

            foreach (var (key, count) in row.StrategyDistribution.OrderBy(x => x.Key.Threat).ThenBy(x => x.Key.Behavior))
                Console.WriteLine($"      {key.Behavior,-24} {key.Threat,-12} {PctWithCount(count, row.Count)}");
        }

        Console.WriteLine();
        Console.WriteLine("Population distributions include all generated campaign monsters, regardless of assigned skills.");
        Console.WriteLine("Strategy population observations are not combat exposure or effectiveness measurements.");
    }

    #endregion

    #region Boss Phase Reporting

    private static void PrintBosses(BossProgressionStats bosses)
    {
        PrintStatsHeader("ACTUAL BOSS PHASE TRANSITIONS");

        for (var p = 0; p < MAXIMUM_PHASES; p++)
            PrintStats($"Phase {p + 1}", bosses.Phases[p]);

        Console.WriteLine();
        Console.WriteLine("BOSS PHASE SKILL AND DAMAGE PROGRESSION");

        for (var p = 0; p < MAXIMUM_PHASES; p++)
        {
            var phase = bosses.Phases[p];

            if (phase.Count == 0)
                continue;

            Console.WriteLine();
            Console.WriteLine($"  PHASE {p + 1} — N={phase.Count:N0}");

            Console.WriteLine($"    Maximum HP: {phase.HP}");
            Console.WriteLine($"    Attack: {phase.Attack}");
            Console.WriteLine($"    Defense: {phase.Defense}");
            Console.WriteLine($"    Resistance: {phase.Resistance}");
            Console.WriteLine($"    Speed: {phase.Speed}");
            Console.WriteLine($"    Dodge%: {phase.Dodge}");
            Console.WriteLine($"    Elemental attack power: {phase.Elemental}");

            Console.WriteLine($"    Raw basic attack damage: {bosses.BasicAttackDamage[p]}");

            Console.WriteLine($"    Eligible signatures: {bosses.SignatureCount[p]}");
            Console.WriteLine($"    Eligible ultimates: {bosses.UltimateCount[p]}");

            Console.WriteLine(
                $"    Raw boss signature damage: {bosses.BossSkillDamage[p]} (N={bosses.BossSkillDamage[p].Count:N0})");

            Console.WriteLine(
                $"    Raw ultimate damage: {bosses.UltimateSkillDamage[p]} (N={bosses.UltimateSkillDamage[p].Count:N0})");

            Console.WriteLine(
                $"    Strongest signature damage per boss: {bosses.StrongestBossSkillDamage[p]} (N={bosses.StrongestBossSkillDamage[p].Count:N0})");

            Console.WriteLine(
                $"    Strongest signature/basic ratio: {bosses.StrongestBossSkillRatio[p]} (N={bosses.StrongestBossSkillRatio[p].Count:N0})");

            Console.WriteLine(
                $"    Signature damage observations per boss: {Ratio(bosses.BossSkillDamage[p].Count, phase.Count)}");

            Console.WriteLine(
                $"    Ultimate damage observations per boss: {Ratio(bosses.UltimateSkillDamage[p].Count, phase.Count)}");

            Console.WriteLine(
                $"    Bosses with measurable signature/basic ratio: {PctWithCount(bosses.StrongestBossSkillRatio[p].Count, phase.Count)}");
        }

        PrintBossPhaseComparisons(bosses);

        Console.WriteLine();
        Console.WriteLine("BOSS PROGRESSION SUMMARY");

        Console.WriteLine($"Bosses transitioned through all phases: {bosses.Completed:N0}");
        Console.WriteLine($"Total phase HP per boss: {bosses.TotalHP}");
        Console.WriteLine($"Potential gold reward per boss: {bosses.Reward}");

        Console.WriteLine(
            $"Pooled total maximum HP across boss phases: {bosses.TotalHP.Sum:N0}");

        Console.WriteLine(
            $"Mean cumulative boss HP: {Ratio(bosses.TotalHP.Sum, bosses.Completed)}");

        Console.WriteLine(
            $"Mean potential gold reward: {Ratio(bosses.Reward.Sum, bosses.Completed)}");

        Console.WriteLine();
        Console.WriteLine("Phase statistics describe actual production phase transitions.");
        Console.WriteLine("Raw damage measurements exclude mitigation, dodge and strategy multipliers.");
        Console.WriteLine("Skill damage triples are skill-assignment weighted; strongest-skill triples are boss weighted.");
        Console.WriteLine("Potential gold rewards are recorded without loot collection.");
    }

    private static void PrintBossPhaseComparisons(BossProgressionStats bosses)
    {
        if (bosses.Completed == 0 || bosses.Phases[0].Count == 0)
            return;

        Console.WriteLine();
        Console.WriteLine("BOSS PHASE GROWTH RELATIVE TO PHASE ONE");

        Console.WriteLine(
            $"{"Phase",-8} {"HP ratio",12} {"Attack ratio",14} {"Defense ratio",15} {"Resistance ratio",18} {"Speed ratio",13} {"Basic damage ratio",20}");

        var opening = bosses.Phases[0];
        var openingBasic = bosses.BasicAttackDamage[0];

        for (var p = 0; p < MAXIMUM_PHASES; p++)
        {
            var phase = bosses.Phases[p];

            if (phase.Count == 0)
                continue;

            Console.WriteLine(
                $"{p + 1,-8} {Ratio(phase.HP.Mean, opening.HP.Mean),12} {Ratio(phase.Attack.Mean, opening.Attack.Mean),14} {Ratio(phase.Defense.Mean, opening.Defense.Mean),15} {Ratio(phase.Resistance.Mean, opening.Resistance.Mean),18} {Ratio(phase.Speed.Mean, opening.Speed.Mean),13} {Ratio(bosses.BasicAttackDamage[p].Mean, openingBasic.Mean),20}");
        }

        Console.WriteLine("Phase growth ratios compare aggregate phase means, not means of individual boss growth ratios.");
        Console.WriteLine("A ratio of 1.00 represents no change relative to phase one.");
    }

    #endregion

    #region Skill Loadout Reporting

    private static void PrintSkillLoadout(ThreatLevel threat, MonsterProgressionStats row)
    {
        Console.WriteLine();
        Console.WriteLine($"  {threat.ToString().ToUpperInvariant()}");

        Console.WriteLine($"    Monster samples: {row.Count:N0}");
        Console.WriteLine($"    Skill loadout samples: {row.SkillSamples:N0}");
        Console.WriteLine($"    Loadout observation coverage: {PctWithCount(row.SkillSamples, row.Count)}");

        if (row.SkillSamples == 0)
        {
            Console.WriteLine("    No skill loadout observations.");
            return;
        }

        PrintLoadoutComposition(row);
        PrintLoadoutCoverage(row);
        PrintLoadoutDamage(row);
        PrintLoadoutDistributions(row);
        PrintLoadoutAudit(row);
        PrintSkillAssignments(row);
    }

    private static void PrintLoadoutComposition(MonsterProgressionStats row)
    {
        Console.WriteLine();
        Console.WriteLine("    UNLOCKED SKILL COMPOSITION (min/mean/max per monster)");

        Console.WriteLine($"      Regular skills: {row.Regular}");
        Console.WriteLine($"      Ordinary damage skills: {row.Ordinary}");
        Console.WriteLine($"      Support skills: {row.Support}");
        Console.WriteLine($"      Ultimate skills: {row.Ultimate}");
        Console.WriteLine($"      Boss signature skills: {row.Boss}");
        Console.WriteLine($"      Ready skills: {row.Ready}");

        var assigned = row.Skills.Values.Sum(s => (long)s.Power.Count);
        var unlocked = row.Skills.Values.Sum(s => (long)s.Unlocked);
        var ready = row.Skills.Values.Sum(s => (long)s.Ready);

        var locked = assigned - unlocked;
        var onCooldown = unlocked - ready;

        Console.WriteLine();
        Console.WriteLine("    ASSIGNMENT AND READINESS TOTALS");

        Console.WriteLine($"      Assigned skill entries: {assigned:N0}");
        Console.WriteLine($"      Unlocked skill entries: {unlocked:N0}");
        Console.WriteLine($"      Ready skill entries: {ready:N0}");
        Console.WriteLine($"      Locked skill entries: {locked:N0}");
        Console.WriteLine($"      Unlocked entries on cooldown: {onCooldown:N0}");

        Console.WriteLine($"      Assigned skills per monster: {Ratio(assigned, row.SkillSamples)}");
        Console.WriteLine($"      Unlocked skills per monster: {Ratio(unlocked, row.SkillSamples)}");
        Console.WriteLine($"      Ready skills per monster: {Ratio(ready, row.SkillSamples)}");

        Console.WriteLine($"      Unlock rate: {PctWithCount(unlocked, assigned)}");
        Console.WriteLine($"      Opening readiness among unlocked skills: {PctWithCount(ready, unlocked)}");
        Console.WriteLine($"      Opening readiness among all assignments: {PctWithCount(ready, assigned)}");
    }

    private static void PrintLoadoutCoverage(MonsterProgressionStats row)
    {
        Console.WriteLine();
        Console.WriteLine("    MONSTER LOADOUT COVERAGE");

        Console.WriteLine($"      No unlocked skills: {PctWithCount(row.NoSkills, row.SkillSamples)}");
        Console.WriteLine($"      No regular damage skills: {PctWithCount(row.NoDamage, row.SkillSamples)}");
        Console.WriteLine($"      No ready skills: {PctWithCount(row.NoReadySkills, row.SkillSamples)}");

        Console.WriteLine(
            $"      Ultimate coverage: {PctWithCount(row.MonstersWithUltimate, row.SkillSamples)}");

        Console.WriteLine(
            $"      Signature coverage: {PctWithCount(row.MonstersWithBossSkills, row.SkillSamples)}");
    }

    private static void PrintLoadoutDamage(MonsterProgressionStats row)
    {
        Console.WriteLine();
        Console.WriteLine("    SKILL DAMAGE COMPARISONS");

        Console.WriteLine(
            $"      Strongest unlocked damage/basic ratio: {row.StrongestRatio} (N={row.StrongestRatio.Count:N0})");

        Console.WriteLine(
            $"      Strongest ready damage/basic ratio: {row.StrongestReadyRatio} (N={row.StrongestReadyRatio.Count:N0})");

        Console.WriteLine(
            $"      Unlocked damage ratio observation coverage: {PctWithCount(row.StrongestRatio.Count, row.SkillSamples)}");

        Console.WriteLine(
            $"      Ready damage ratio observation coverage: {PctWithCount(row.StrongestReadyRatio.Count, row.SkillSamples)}");

        Console.WriteLine();
        Console.WriteLine("      Assigned damage classification:");

        Console.WriteLine($"        Matching damage={row.MatchingDamage:N0}");
        Console.WriteLine($"        Off-type damage={row.OffTypeDamage:N0}");
        Console.WriteLine($"        Hybrid damage={row.HybridDamage:N0}");

        var assignedDamage = (decimal)row.MatchingDamage + row.OffTypeDamage + row.HybridDamage;

        Console.WriteLine($"        Matching share%={Pct(row.MatchingDamage, assignedDamage)}");
        Console.WriteLine($"        Off-type share%={Pct(row.OffTypeDamage, assignedDamage)}");
        Console.WriteLine($"        Hybrid share%={Pct(row.HybridDamage, assignedDamage)}");

        Console.WriteLine("      Damage ratios retain decimal precision.");
        Console.WriteLine("      Ratio coverage excludes monsters without an applicable damage/basic comparison.");
    }

    private static void PrintLoadoutDistributions(MonsterProgressionStats row)
    {
        Console.WriteLine();
        Console.WriteLine("    LOADOUT DISTRIBUTIONS");

        Console.WriteLine($"      Strategies: {Format(row.Strategies)}");
        Console.WriteLine($"      Natural damage types: {Format(row.DamageTypes)}");
        Console.WriteLine($"      Assigned damage types: {Format(row.SkillDamageTypes)}");
        Console.WriteLine($"      Elements: {Format(row.Elements)}");
        Console.WriteLine($"      Support effects: {Format(row.Supports)}");
        Console.WriteLine($"      Behavior loadouts: {Format(row.BehaviorLoadouts)}");
    }

    private static void PrintLoadoutAudit(MonsterProgressionStats row)
    {
        Console.WriteLine();
        Console.WriteLine("    PRODUCTION LOADOUT AUDIT");

        Console.WriteLine(
            $"      Eligibility: locked={row.Locked}; minimum threat violations={row.ThreatViolations}; ownership violations={row.OwnershipViolations}; duplicate names={row.DuplicateNames}");

        Console.WriteLine(
            $"      Configuration: invalid damage targets={row.InvalidTarget}; invalid support={row.InvalidSupport}; invalid elements={row.InvalidElement}; vulnerability/resilience overlap={row.Overlap}");

        Console.WriteLine(
            $"      Budget: above regular maximum={row.RegularBudgetViolations}; below regular minimum={row.BelowMinimumRegularBudget}; ultimate violations={row.UltimateLimitViolations}; signature violations={row.BossSkillLimitViolations}");

        Console.WriteLine(
            $"      Restrictions: healing={row.HealingLimitViolations}; group support={row.GroupSupportViolations}; duplicate modifiers={row.DuplicateModifierViolations}; burst damage={row.BurstLimitViolations}; Berserker support={row.BerserkerSupportViolations}");

        Console.WriteLine(
            $"      Opening readiness: unexpected regular cooldowns={row.UnexpectedRegularCooldowns}; unexpected specialized readiness={row.UnexpectedSpecializedReadiness}");
    }

    private static void PrintSkillAssignments(MonsterProgressionStats row)
    {
        Console.WriteLine();
        Console.WriteLine("    INDIVIDUAL SKILL ASSIGNMENTS");

        if (row.Skills.Count == 0)
        {
            Console.WriteLine("      No assigned skills.");
            return;
        }

        foreach (var (key, skill) in row.Skills.OrderBy(x => x.Key.Unlock).ThenBy(x => x.Key.Name))
        {
            Console.WriteLine();
            Console.WriteLine($"      {key.Name} | {key.Type} | Unlock L{key.Unlock} | Threat={key.MinimumThreat?.ToString() ?? "Any"} | Target={key.Target}");

            Console.WriteLine(
                $"        Assigned={skill.Power.Count:N0}; unlocked={skill.Unlocked:N0}; ready={skill.Ready:N0}; locked={skill.Unavailable:N0}; unlocked on cooldown={skill.UnlockedOnCooldown:N0}");

            Console.WriteLine(
                $"        Assignment frequency per 100 sampled monsters={Pct(skill.Power.Count, row.SkillSamples)}");

            Console.WriteLine(
                $"        Unlock%={Pct(skill.Unlocked, skill.Power.Count)}; ready among unlocked%={Pct(skill.Ready, skill.Unlocked)}; ready among assigned%={Pct(skill.Ready, skill.Power.Count)}");

            Console.WriteLine(
                $"        Damage assignments={skill.DamageAssignments:N0}; support assignments={skill.SupportAssignments:N0}");

            Console.WriteLine(
                $"        Power%={skill.Power}; cooldown={skill.Cooldown}; cost={skill.Cost}; duration={skill.Duration}");

            if (skill.RawDamage.Count > 0)
            {
                Console.WriteLine(
                    $"        Assigned raw damage={skill.RawDamage} (N={skill.RawDamage.Count:N0})");

                Console.WriteLine(
                    $"        Unlocked raw damage={skill.UnlockedRawDamage} (N={skill.UnlockedRawDamage.Count:N0})");

                Console.WriteLine(
                    $"        Ready raw damage={skill.ReadyRawDamage} (N={skill.ReadyRawDamage.Count:N0})");
            }
        }

        Console.WriteLine();
        Console.WriteLine("      Assignment frequency is assignments per 100 sampled monsters, not unique monster coverage.");
        Console.WriteLine("      Duplicate assignments can increase assignment frequency above 100.");
        Console.WriteLine("      Raw damage samples are separated by assignment, eligibility and opening readiness.");
        Console.WriteLine("      Readiness percentages do not measure actual skill activation frequency.");
    }

    #endregion

    #region Aggregate Reporting

    public static void PrintAggregateSummary(Dictionary<ThreatLevel, MonsterProgressionStats> totals,
        MonsterSkillAssignmentStats assignments)
    {
        ArgumentNullException.ThrowIfNull(totals);
        ArgumentNullException.ThrowIfNull(assignments);

        Console.WriteLine("\n================ AGGREGATE MONSTER PROGRESSION ================");

        PrintAggregateAssignments(assignments);

        PrintStatsHeader("AGGREGATE CAMPAIGN COMBAT STATS BY THREAT");

        foreach (var (threat, row) in totals.OrderBy(x => x.Key))
            PrintStats(threat.ToString(), row);

        PrintPopulationDistributions(totals);

        PrintAggregateLoadouts(totals);
        PrintAggregateLoadoutAudit(totals);
        PrintAssignmentFrequency(assignments);
    }

    private static void PrintAggregateAssignments(MonsterSkillAssignmentStats assignments)
    {
        Console.WriteLine();
        Console.WriteLine("CAMPAIGN POPULATION AND SKILL ASSIGNMENTS");

        Console.WriteLine($"Total generated floors: {assignments.TotalFloors:N0}");
        Console.WriteLine($"Total monsters generated: {assignments.TotalMonsters:N0}");
        Console.WriteLine($"Total skill assignments: {assignments.TotalAssignments:N0}");
        Console.WriteLine($"Unique assigned skill names: {assignments.AssignedSkillNames.Count:N0}");

        Console.WriteLine(
            $"Mean monsters per floor: {Ratio(assignments.TotalMonsters, assignments.TotalFloors)}");

        Console.WriteLine(
            $"Mean skill assignments per floor: {Ratio(assignments.TotalAssignments, assignments.TotalFloors)}");

        Console.WriteLine(
            $"Mean skill assignments per monster: {Ratio(assignments.TotalAssignments, assignments.TotalMonsters)}");

        Console.WriteLine(
            $"Monsters without assigned skills: {PctWithCount(assignments.MonstersWithoutSkills, assignments.TotalMonsters)}");

        Console.WriteLine(
            $"Monsters with assigned skills: {PctWithCount(assignments.TotalMonsters - assignments.MonstersWithoutSkills, assignments.TotalMonsters)}");

        Console.WriteLine();
        Console.WriteLine("RUNTIME SKILL INSTANCE INTEGRITY");

        Console.WriteLine($"Unique runtime skill instance observations: {assignments.UniqueSkillInstances:N0}");
        Console.WriteLine($"Shared runtime skill instances within floors: {assignments.SharedSkillInstances:N0}");
        Console.WriteLine($"Duplicate runtime references within monster loadouts: {assignments.DuplicateSkillReferences:N0}");

        Console.WriteLine(
            $"Monsters affected by shared runtime instances: {PctWithCount(assignments.MonstersWithSharedSkills, assignments.TotalMonsters)}");

        Console.WriteLine(
            $"Monsters affected by duplicate references: {PctWithCount(assignments.MonstersWithDuplicateSkillReferences, assignments.TotalMonsters)}");

        Console.WriteLine(
            $"Floors containing shared runtime instances: {PctWithCount(assignments.FloorsWithSharedSkills, assignments.TotalFloors)}");

        Console.WriteLine(
            $"Floors containing duplicate references: {PctWithCount(assignments.FloorsWithDuplicateSkillReferences, assignments.TotalFloors)}");

        Console.WriteLine(
            $"Shared instance observations%: {Pct(assignments.SharedSkillInstances, assignments.UniqueSkillInstances)}");

        Console.WriteLine(
            $"Duplicate reference entries%: {Pct(assignments.DuplicateSkillReferences, assignments.TotalAssignments)}");

        Console.WriteLine(
            $"Shared skill names: {Format(assignments.SharedSkillNames)}");

        Console.WriteLine(
            $"Duplicate reference skill names: {Format(assignments.DuplicateSkillNames)}");

        Console.WriteLine();
        Console.WriteLine("Runtime instance observations use reference identity within each generated floor.");
        Console.WriteLine("The same skill name assigned to different monsters is not itself a shared-reference violation.");
        Console.WriteLine("Shared instances can cause cooldown state to leak between monsters.");
        Console.WriteLine("Affected monster and floor classifications can overlap.");
    }

    private static void PrintAggregateLoadouts(Dictionary<ThreatLevel, MonsterProgressionStats> totals)
    {
        Console.WriteLine();
        Console.WriteLine("AGGREGATE SKILL LOADOUTS BY THREAT");

        foreach (var (threat, row) in totals.OrderBy(x => x.Key))
        {
            Console.WriteLine();
            Console.WriteLine($"  {threat}: N={row.Count:N0}; skill samples={row.SkillSamples:N0}");

            if (row.SkillSamples == 0)
            {
                Console.WriteLine("    No skill loadout observations.");
                continue;
            }

            PrintLoadoutComposition(row);
            PrintLoadoutCoverage(row);
            PrintLoadoutDamage(row);
            PrintLoadoutDistributions(row);
        }

        var samples = totals.Values.Sum(s => (long)s.SkillSamples);

        var assigned = totals.Values.Sum(s => s.Skills.Values.Sum(skill => (long)skill.Power.Count));
        var unlocked = totals.Values.Sum(s => s.Skills.Values.Sum(skill => (long)skill.Unlocked));
        var ready = totals.Values.Sum(s => s.Skills.Values.Sum(skill => (long)skill.Ready));

        Console.WriteLine();
        Console.WriteLine("POOLED SKILL ASSIGNMENT AND READINESS");

        Console.WriteLine($"Monster loadout samples: {samples:N0}");
        Console.WriteLine($"Assigned skill entries: {assigned:N0}");
        Console.WriteLine($"Unlocked skill entries: {unlocked:N0}");
        Console.WriteLine($"Ready skill entries: {ready:N0}");
        Console.WriteLine($"Locked entries: {assigned - unlocked:N0}");
        Console.WriteLine($"Unlocked entries on cooldown: {unlocked - ready:N0}");

        Console.WriteLine($"Assigned skills per monster: {Ratio(assigned, samples)}");
        Console.WriteLine($"Unlocked skills per monster: {Ratio(unlocked, samples)}");
        Console.WriteLine($"Ready skills per monster: {Ratio(ready, samples)}");

        Console.WriteLine($"Pooled unlock rate: {PctWithCount(unlocked, assigned)}");
        Console.WriteLine($"Pooled unlocked readiness rate: {PctWithCount(ready, unlocked)}");
        Console.WriteLine($"Pooled assignment readiness rate: {PctWithCount(ready, assigned)}");

        Console.WriteLine(
            $"Ultimate coverage: {PctWithCount(totals.Values.Sum(s => (long)s.MonstersWithUltimate), samples)}");

        Console.WriteLine(
            $"Signature coverage: {PctWithCount(totals.Values.Sum(s => (long)s.MonstersWithBossSkills), samples)}");

        Console.WriteLine(
            $"Monsters without ready skills: {PctWithCount(totals.Values.Sum(s => (long)s.NoReadySkills), samples)}");
    }

    private static void PrintAggregateLoadoutAudit(Dictionary<ThreatLevel, MonsterProgressionStats> totals)
    {
        Console.WriteLine();
        Console.WriteLine("AGGREGATE PRODUCTION LOADOUT AUDIT");

        Console.WriteLine();
        Console.WriteLine("  ELIGIBILITY AND OWNERSHIP");

        PrintAudit("Locked skill entries", s => s.Locked);
        PrintAudit("Minimum threat violations", s => s.ThreatViolations);
        PrintAudit("Skill ownership violations", s => s.OwnershipViolations);
        PrintAudit("Duplicate skill names", s => s.DuplicateNames);

        Console.WriteLine();
        Console.WriteLine("  SKILL AND ELEMENTAL CONFIGURATION");

        PrintAudit("Invalid damage targets", s => s.InvalidTarget);
        PrintAudit("Invalid support configurations", s => s.InvalidSupport);
        PrintAudit("Invalid elemental configurations", s => s.InvalidElement);
        PrintAudit("Elemental resilience/vulnerability overlaps", s => s.Overlap);

        Console.WriteLine();
        Console.WriteLine("  LOADOUT BUDGETS");

        PrintAudit("Regular budget maximum violations", s => s.RegularBudgetViolations);
        PrintAudit("Loadouts below minimum regular budget", s => s.BelowMinimumRegularBudget);
        PrintAudit("Ultimate limit violations", s => s.UltimateLimitViolations);
        PrintAudit("Boss signature limit violations", s => s.BossSkillLimitViolations);

        Console.WriteLine();
        Console.WriteLine("  STRATEGY AND SUPPORT RESTRICTIONS");

        PrintAudit("Healing limit violations", s => s.HealingLimitViolations);
        PrintAudit("Group support violations", s => s.GroupSupportViolations);
        PrintAudit("Duplicate modifier violations", s => s.DuplicateModifierViolations);
        PrintAudit("Burst damage limit violations", s => s.BurstLimitViolations);
        PrintAudit("Berserker support violations", s => s.BerserkerSupportViolations);

        Console.WriteLine();
        Console.WriteLine("  OPENING COOLDOWN READINESS");

        PrintAudit("Unexpected regular cooldowns", s => s.UnexpectedRegularCooldowns);
        PrintAudit("Unexpected specialized readiness", s => s.UnexpectedSpecializedReadiness);

        Console.WriteLine();
        Console.WriteLine("Audit observations can overlap.");
        Console.WriteLine("A monster or skill assignment may contribute to multiple violation categories.");
        Console.WriteLine("Violation totals must not be interpreted as unique affected monster counts.");

        void PrintAudit(string label, Func<MonsterProgressionStats, long> selector)
        {
            var count = totals.Values.Sum(selector);

            Console.WriteLine($"    {label,-48} {count,10:N0}");
        }
    }

    private static void PrintAssignmentFrequency(MonsterSkillAssignmentStats assignments)
    {
        var assignedSkillNames = assignments.AssignedSkillNames;

        Console.WriteLine();
        Console.WriteLine("MOST FREQUENTLY ASSIGNED SKILLS");

        if (assignedSkillNames.Count == 0)
        {
            Console.WriteLine("  No skill assignments recorded.");
            return;
        }

        PrintFrequencyHeader();

        foreach (var (name, count) in assignedSkillNames.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(20))
            PrintFrequencyRow(name, count);

        Console.WriteLine();
        Console.WriteLine("LEAST FREQUENTLY ASSIGNED SKILLS");

        PrintFrequencyHeader();

        foreach (var (name, count) in assignedSkillNames.OrderBy(x => x.Value).ThenBy(x => x.Key).Take(20))
            PrintFrequencyRow(name, count);

        Console.WriteLine();
        Console.WriteLine("AssignmentShare% uses total skill assignments as its denominator.");
        Console.WriteLine("Assignments/100Monsters describes assignment frequency, not unique monster coverage.");
        Console.WriteLine("Skills that were never assigned are listed separately in the skill pool utilization report.");

        static void PrintFrequencyHeader()
        {
            Console.WriteLine(
                $"  {"Skill",-36} {"Assignments",14} {"AssignmentShare%",18} {"Assignments/100Monsters",25}");
        }

        void PrintFrequencyRow(string name, decimal count)
        {
            Console.WriteLine(
                $"  {name,-36} {count,14:N0} {Pct(count, assignments.TotalAssignments),18} {Pct(count, assignments.TotalMonsters),25}");
        }
    }

    #endregion

    #region Skill Pool Utilization

    public static void PrintSkillPoolUtilization<TCount>(IEnumerable<Skill> definitions,
        IReadOnlyDictionary<string, TCount> assignedSkills)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(assignedSkills);

        var pool = definitions.ToList();

        var assignedNames = assignedSkills.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var definitionNames = pool.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var used = pool.Where(s => assignedNames.Contains(s.Name)).ToList();
        var unused = pool.Where(s => !assignedNames.Contains(s.Name)).ToList();

        var unknownAssignedNames = assignedNames.Where(name => !definitionNames.Contains(name))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var duplicateDefinitionNames = pool.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Console.WriteLine("\n================ SKILL POOL UTILIZATION ================");

        Console.WriteLine("Utilization matches assigned skill names against available definitions using case-insensitive name comparison.");
        Console.WriteLine("Never assigned does not necessarily indicate an invalid or unreachable skill.");
        Console.WriteLine("Utilization measures whether a definition was assigned at least once, not activation frequency.");
        Console.WriteLine("Supplemental stat-only samples are excluded.");

        Console.WriteLine();
        Console.WriteLine($"Available definitions: {pool.Count:N0}");
        Console.WriteLine($"Unique available definition names: {definitionNames.Count:N0}");
        Console.WriteLine($"Assigned definitions: {used.Count:N0}");
        Console.WriteLine($"Never assigned definitions: {unused.Count:N0}");
        Console.WriteLine($"Unique observed assignment names: {assignedNames.Count:N0}");

        Console.WriteLine($"Pool utilization: {PctWithCount(used.Count, pool.Count)}");

        Console.WriteLine(
            $"Unique-name utilization: {PctWithCount(definitionNames.Count(assignedNames.Contains), definitionNames.Count)}");

        Console.WriteLine();
        Console.WriteLine("UTILIZATION BY MINIMUM THREAT");

        foreach (var group in pool.GroupBy(s => s.MinimumThreatLevel).OrderBy(g => g.Key))
        {
            var assigned = group.Count(s => assignedNames.Contains(s.Name));

            Console.WriteLine(
                $"  {group.Key?.ToString() ?? "Unrestricted",-20} {PctWithCount(assigned, group.Count())}");
        }

        Console.WriteLine();
        Console.WriteLine("UTILIZATION BY SKILL CATEGORY");

        foreach (var group in pool.GroupBy(GetSkillAssignmentCategory).OrderBy(g => g.Key))
        {
            var assigned = group.Count(s => assignedNames.Contains(s.Name));

            Console.WriteLine(
                $"  {group.Key,-20} {PctWithCount(assigned, group.Count())}");
        }

        Console.WriteLine();
        Console.WriteLine("UTILIZATION BY REQUIRED LEVEL");

        foreach (var group in pool.GroupBy(s => s.RequiredLevel).OrderBy(g => g.Key))
        {
            var assigned = group.Count(s => assignedNames.Contains(s.Name));

            Console.WriteLine(
                $"  Level {group.Key,-14} {PctWithCount(assigned, group.Count())}");
        }

        Console.WriteLine();
        Console.WriteLine("SKILL DEFINITION NAME INTEGRITY");

        Console.WriteLine($"Duplicate definition names: {duplicateDefinitionNames.Length:N0}");
        Console.WriteLine($"Assigned names without matching definitions: {unknownAssignedNames.Length:N0}");

        foreach (var group in duplicateDefinitionNames)
            Console.WriteLine($"  Duplicate definition name: {group.Key} ({group.Count():N0} definitions)");

        foreach (var name in unknownAssignedNames)
            Console.WriteLine($"  Unmatched assigned skill name: {name}");

        if (duplicateDefinitionNames.Length > 0)
        {
            Console.WriteLine("Name-based utilization cannot distinguish definitions sharing the same name.");
        }

        Console.WriteLine();
        Console.WriteLine("NEVER ASSIGNED SKILLS");

        if (unused.Count == 0)
        {
            Console.WriteLine("  None");
            return;
        }

        foreach (var skill in unused.OrderBy(s => s.RequiredLevel).ThenBy(s => s.Name))
        {
            Console.WriteLine(
                $"  {skill.Name,-36} Level={skill.RequiredLevel,2}; Threat={skill.MinimumThreatLevel?.ToString() ?? "Any"}; Category={GetSkillAssignmentCategory(skill)}");
        }

        Console.WriteLine();
        Console.WriteLine("Never-assigned definitions may be outside the sampled level range or restricted by threat, strategy or production loadout budgets.");
        Console.WriteLine("Unused definitions are informational and are not automatically classified as production violations.");
    }

    #endregion
}