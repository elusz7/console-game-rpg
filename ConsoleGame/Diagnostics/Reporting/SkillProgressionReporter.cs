using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGame.Diagnostics.Combat.DiagnosticSkillProgressionHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Reporting;

public static class SkillProgressionReporter
{
    #region Header and Footer

    public static void PrintHeader(int iterations, int minimumLevel, int maximumLevel, int seed, int rounds,
        GearProfile[] profiles, DiagnosticRandomOptions? randomOptions = null)
    {
        Console.WriteLine("================ SKILL PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine(
            $"Trials per scenario: {iterations:N0}; levels: {minimumLevel}-{maximumLevel}; timeline rounds: {rounds}; selection seed: {seed}");
        Console.WriteLine("Gear profiles: " + string.Join(", ", profiles));

        Console.WriteLine();
        Console.WriteLine("SIMULATION SCOPE");
        Console.WriteLine(
            "Actual player Skill.Activate, resource use, damage resolution, healing, support registration and round-based effect expiration.");
        Console.WriteLine("Controlled single-skill timelines, not full combat.");
        Console.WriteLine(
            "No enemy actions, resource supplies, basic follow-up attacks, equipment wear or encounter cleanup between rounds.");
        Console.WriteLine("Every round replenishes target HP and recreates the specified healing deficit.");
        Console.WriteLine("Target effects persist until production expiration.");
        Console.WriteLine(
            "One selected skill is attempted whenever production availability allows; other skills only advance cooldowns.");

        Console.WriteLine();
        Console.WriteLine("BURST AND SUSTAINED ACTIVATION");
        Console.WriteLine("Burst probes explicitly charge the selected skill and fill resources.");
        Console.WriteLine("Sustained timelines retain ordinary and ultimate initialization behavior.");
        Console.WriteLine(
            $"Frozen burst control uses an explicitly registered Frozen status of power {FROZEN_BENCHMARK_POWER}, duration 3.");
        Console.WriteLine("Frozen is excluded from sustained timelines.");
        Console.WriteLine("Opening readiness and affordability are measured independently.");
        Console.WriteLine(
            "Cooldown-only, resource-only, both-blocked and ready-affordable classifications are mutually exclusive.");

        Console.WriteLine();
        Console.WriteLine("TARGETS AND RANDOMNESS");
        Console.WriteLine("Targets are neutral stat-only monsters, including eligible elite stat rolls.");
        Console.WriteLine("Targets use actual level-scaled statistics and dodge probabilities.");
        Console.WriteLine("Boss phases and enemy strategies are excluded.");
        Console.WriteLine("Target stat banks and dodge seeds are shared across skills and gear within a sample.");
        Console.WriteLine("Player base stats are reused across gear profiles within each sample.");
        Console.WriteLine(randomOptions?.IsSharedWorld == true
            ? $"Shared-world base seed: {randomOptions.BaseSeed}; paired target cohorts, player growth and loadout inputs; independent skill trial streams."
            : "Player archetype growth and other production randomness may remain unseeded.");

        Console.WriteLine();
        Console.WriteLine("MEASUREMENT CONVENTIONS");
        Console.WriteLine("Triples = min/mean/max; '-' indicates no applicable observations.");
        Console.WriteLine(
            "Combat calculations preserve decimal precision until final damage or restoration is applied.");
        Console.WriteLine("Raw damage, expected damage and support modifier power retain decimal precision.");
        Console.WriteLine("Resolved damage, actual HP removed and actual HP restored remain integral combat outcomes.");
        Console.WriteLine("Resolved damage may include overkill; actual HP removed excludes overkill.");
        Console.WriteLine(
            "Healing records requested power, prevention, overhealing, applicable power, signed rounding and actual restoration.");
        Console.WriteLine("Healing rounding adjustments are separate from wasted healing power.");
        Console.WriteLine("Modifier measurements distinguish requested, applicable and actually applied power.");
        Console.WriteLine("Healing deficits use ceil(percent * maximum health), retaining at least 1 HP.");
        Console.WriteLine(
            "Pooled ratios use aggregate numerators and denominators, not averages of individual ratios.");

        Console.WriteLine();
        Console.WriteLine("Only player skills are activated here.");
        Console.WriteLine("Actual monster skill selection is covered by encounter, boss and survival diagnostics.");
    }

    public static void PrintFooter()
    {
        Console.WriteLine();
        Console.WriteLine("INTERPRETATION");

        Console.WriteLine();
        Console.WriteLine("ACTIVATION AND RESOURCE ECONOMY");
        Console.WriteLine("FullCharge isolates a single activation from charging time.");
        Console.WriteLine("NoReady means the selected skill never became cooldown-ready during the timeline.");
        Console.WriteLine("NoCast means no successful activation was recorded.");
        Console.WriteLine("Actual activation intervals include cooldown and resource waits.");
        Console.WriteLine("Cooldown/resource block classifications are mutually exclusive.");
        Console.WriteLine("Resource recovery waste represents recovery exceeding available resource capacity.");
        Console.WriteLine(
            "Pooled resource efficiency includes only resource expenditure represented by the corresponding activation statistics.");

        Console.WriteLine();
        Console.WriteLine("DAMAGE EFFECTIVENESS");
        Console.WriteLine("Activation triples aggregate all targets of one cast, not individual target hits.");
        Console.WriteLine("Resolved damage may include overkill.");
        Console.WriteLine("HPRemoved is capped by actual target health at each attempt.");
        Console.WriteLine("Skill HP removed per round excludes basic attacks and DoT.");
        Console.WriteLine("Expected damage previews are dodge-weighted and HP-capped for outgoing damage.");
        Console.WriteLine(
            "The basic comparator represents one target, even when the selected skill attacks multiple targets.");
        Console.WriteLine("Basic damage comparisons include direct rune damage, not DoT or status effects.");
        Console.WriteLine("Preview differences are descriptive and do not represent guaranteed combat outcomes.");

        Console.WriteLine();
        Console.WriteLine("HEALING EFFECTIVENESS");
        Console.WriteLine("Healing waste equals prevention plus overhealing.");
        Console.WriteLine("Applicable healing equals requested healing minus waste.");
        Console.WriteLine("Actual restored HP equals applicable healing plus signed rounding adjustment.");
        Console.WriteLine("Healing efficiency uses actual restored HP divided by requested healing power.");
        Console.WriteLine("Healing efficiency may exceed 100% due to upward rounding.");
        Console.WriteLine("Healing waste measurements describe recorded successful activations only.");
        Console.WriteLine("Rejected and refunded attempts are tracked separately from charged healing activations.");
        Console.WriteLine(
            "Frozen comparisons are controlled healing-reduction probes, not complete elemental combat simulations.");

        Console.WriteLine();
        Console.WriteLine("SUPPORT EFFECTIVENESS");
        Console.WriteLine(
            "Support power uses each actual recipient's base stat, production caps and effect registration.");
        Console.WriteLine("Requested power describes the modifier before applicability restrictions.");
        Console.WriteLine("Applicable power describes the modifier permitted by production restrictions.");
        Console.WriteLine("Applied power describes the actual effective stat change.");
        Console.WriteLine("Outgoing basic damage change measures the expected change against one target.");
        Console.WriteLine("Incoming basic damage change sums hypothetical direct enemy basic attacks.");
        Console.WriteLine("Negative incoming damage changes indicate reduced expected incoming damage.");
        Console.WriteLine("Incoming damage estimates are not simultaneous round predictions.");
        Console.WriteLine(
            "Uptime counts recipients with the selected effect at the start of completed rounds; the casting round itself is not counted.");

        Console.WriteLine();
        Console.WriteLine("STACKING");
        Console.WriteLine("Stacking uses independent refilled resources.");
        Console.WriteLine("Stacking tests same-stat, same-direction pairs that can share a recipient.");
        Console.WriteLine("Ordered pairs are distinct; reversing activation order may change applicability.");
        Console.WriteLine("Stacking is a modifier capacity test, not a feasible action rotation.");

        Console.WriteLine();
        Console.WriteLine("LIMITATIONS");
        Console.WriteLine(
            "No economic acquisition, enemy AI, actual multi-skill rotations, initiative pressure or campaign survival claims.");
        Console.WriteLine("Use EncounterDifficulty and CombatSurvival for those interactions.");

        Console.WriteLine("================ END SKILL PROGRESSION ================");
    }

    #endregion

    #region Level Availability

    public static void PrintLevelAvailability(int level, IReadOnlyList<Archetype> archetypes,
        Dictionary<ThreatLevel, int> templates)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentNullException.ThrowIfNull(archetypes);
        ArgumentNullException.ThrowIfNull(templates);

        Console.WriteLine($"\n================ LEVEL {level:D2} ================");

        Console.WriteLine("Eligible non-boss target templates: " + FormatDistribution(templates));

        var totalTemplates = templates.Values.Sum(count => (long)count);

        Console.WriteLine($"Total eligible target templates: {totalTemplates:N0}");

        var unavailable = templates.Where(x => x.Value == 0).Select(x => x.Key.ToString()).ToArray();

        Console.WriteLine(
            $"Unavailable target threats: {(unavailable.Length == 0 ? "-" : string.Join(", ", unavailable))}");

        Console.WriteLine();
        Console.WriteLine("PLAYER SKILL AVAILABILITY");

        foreach (var a in archetypes)
        {
            var unlocked = a.Skills.Where(s => s.RequiredLevel <= level).ToArray();

            var locked = a.Skills.Where(s => s.RequiredLevel > level)
                .OrderBy(s => s.RequiredLevel).ThenBy(s => s.Name).ToArray();

            Console.WriteLine();
            Console.WriteLine($"  {a.Name}:");

            Console.WriteLine($"    Unlocked skills: {PctWithCount(unlocked.Length, a.Skills.Count)}");
            Console.WriteLine($"    Locked skills: {locked.Length:N0}");

            Console.WriteLine(
                $"    Available: {(unlocked.Length == 0 ? "-" : string.Join(", ", unlocked.OrderBy(s => s.RequiredLevel).ThenBy(s => s.Name).Select(s => s.Name)))}");

            Console.WriteLine(
                $"    Locked: {(locked.Length == 0 ? "-" : string.Join(", ", locked.Select(s => $"{s.Name} (L{s.RequiredLevel})")))}");
        }
    }

    #endregion

    #region Level Reporting

    public static void PrintLevel(int level, Dictionary<SkillProgressionKey, SkillProgressionStats> rows,
        Dictionary<SkillStackingKey, SkillStackingStats> stacking)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(stacking);

        var ordered = rows.OrderBy(x => x.Key.Archetype)
            .ThenBy(x => x.Key.Gear)
            .ThenBy(x => x.Key.Unlock)
            .ThenBy(x => x.Key.Skill)
            .ThenBy(x => x.Key.Threat)
            .ThenBy(x => x.Key.Enemies)
            .ThenBy(x => x.Key.MissingPercent)
            .ToArray();

        PrintLevelSummary(rows, stacking);

        PrintSection("SKILL AVAILABILITY AND SUSTAINED ACTIVATION TIMELINES");

        foreach (var (key, s) in ordered)
            PrintTimeline(key, s);

        PrintSection("DAMAGE SKILL EFFECTIVENESS (FULL-CHARGE VS SUSTAINED)");

        foreach (var (key, s) in ordered.Where(x => x.Key.Kind is "Damage" or "Ultimate"))
        {
            PrintScenarioHeading(key, s.Trials);

            PrintDamage("FullCharge", s.Burst, s.BurstUnaffordable);
            PrintDamage("Sustained", s.Sustained, null);

            PrintSustainedDamage(s);
        }

        PrintSection("HEALING SKILL EFFECTIVENESS");

        foreach (var (key, s) in ordered.Where(x => x.Key.Kind == "SelfHealing"))
        {
            PrintScenarioHeading(key, s.Trials);

            PrintHealing("FullCharge", s.Burst, s.BurstUnaffordable);
            PrintHealing("FrozenFullCharge", s.FrozenBurst, s.BurstUnaffordable);
            PrintHealing("Sustained", s.Sustained, null);

            PrintFrozenComparison(s);
            PrintSustainedHealing(s);
        }

        PrintSection("SUPPORT MODIFIER EFFECTIVENESS");

        foreach (var (key, s) in ordered.Where(x => x.Key.Kind is not ("Damage" or "Ultimate" or "SelfHealing")))
        {
            PrintScenarioHeading(key, s.Trials);

            PrintSupport("FullCharge", s.Burst, s.BurstUnaffordable);
            PrintSupport("Sustained", s.Sustained, null);

            PrintSupportUptime(s);
        }

        PrintStacking(stacking);

        Console.WriteLine(
            $"\nLevel {level:D2} validation: PASSED ({rows.Count:N0} skill scenarios; {stacking.Count:N0} stacking scenarios).");
    }

    private static void PrintLevelSummary(Dictionary<SkillProgressionKey, SkillProgressionStats> rows,
        Dictionary<SkillStackingKey, SkillStackingStats> stacking)
    {
        PrintSection("LEVEL SCENARIO SUMMARY");

        var trials = rows.Values.Sum(s => (long)s.Trials);

        Console.WriteLine($"Skill scenarios: {rows.Count:N0}");
        Console.WriteLine($"Skill scenario trials: {trials:N0}");
        Console.WriteLine($"Stacking scenarios: {stacking.Count:N0}");
        Console.WriteLine($"Stacking trials: {stacking.Values.Sum(s => (long)s.Trials):N0}");

        foreach (var group in rows.GroupBy(x => x.Key.Kind).OrderBy(x => x.Key))
        {
            Console.WriteLine(
                $"  {group.Key}: scenarios={group.Count():N0}; trials={group.Sum(x => (long)x.Value.Trials):N0}");
        }

        Console.WriteLine();
        Console.WriteLine(
            "Scenario totals describe diagnostic sampling volume, not production skill selection frequency.");
    }

    private static string Label(SkillProgressionKey key)
        =>
            $"{key.Archetype}/{key.Gear} | {key.Skill} [{key.Kind}] | {key.Threat} x{key.Enemies}; Missing={key.MissingPercent}%";

    private static void PrintScenarioHeading(SkillProgressionKey key, long trials)
    {
        Console.WriteLine();
        Console.WriteLine(Label(key));

        Console.WriteLine(
            $"  N={trials:N0}; Unlock=L{key.Unlock}; Power={key.Power}%; Cost={key.Cost}; Cooldown={key.Cooldown}; Target={key.Target}; {key.Detail}");
    }

    #endregion

    #region Activation Timelines

    private static void PrintTimeline(SkillProgressionKey key, SkillProgressionStats s)
    {
        PrintScenarioHeading(key, s.Trials);

        PrintResourceAvailability(s);
        PrintOpeningReadiness(s);
        PrintRoundAvailability(s);
        PrintActivationEconomy(s);
        PrintRejectionProbes(s);
    }

    private static void PrintResourceAvailability(SkillProgressionStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Resource availability:");

        Console.WriteLine($"    Resource pool: {s.Pool}");
        Console.WriteLine($"    Natural recovery rate: {s.Recovery}");
        Console.WriteLine($"    Skill cost as percentage of resource pool: {s.CostPct}");

        Console.WriteLine($"    Never affordable: {PctWithCount(s.NeverAffordable, s.Trials)}");
        Console.WriteLine(
            $"    Affordable at full resource capacity: {PctWithCount(s.Trials - s.NeverAffordable, s.Trials)}");

        Console.WriteLine($"    Ending resource: {s.EndResource}");
    }

    private static void PrintOpeningReadiness(SkillProgressionStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Opening readiness:");

        Console.WriteLine($"    Opening cooldown-ready: {PctWithCount(s.OpeningReady, s.Trials)}");

        Console.WriteLine($"    Opening ready and affordable: {PctWithCount(s.OpeningUsable, s.Trials)}");

        Console.WriteLine(
            $"    Opening ready but unaffordable: {PctWithCount(s.OpeningReady - s.OpeningUsable, s.Trials)}");

        Console.WriteLine($"    First cooldown-ready round: {s.FirstReadyRound} (N={s.FirstReadyRound.Count:N0})");

        Console.WriteLine(
            $"    First successful activation round: {s.FirstActivationRound} (N={s.FirstActivationRound.Count:N0})");

        Console.WriteLine(
            $"    Actual activation interval: {s.ActivationInterval} (N={s.ActivationInterval.Count:N0})");

        Console.WriteLine($"    Never cooldown-ready: {PctWithCount(s.NoReady, s.Trials)}");

        Console.WriteLine($"    No successful activation: {PctWithCount(s.NoActivation, s.Trials)}");

        Console.WriteLine(
            $"    Trials with successful activation: {PctWithCount(s.Trials - s.NoActivation, s.Trials)}");
    }

    private static void PrintRoundAvailability(SkillProgressionStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Round availability:");

        Console.WriteLine($"    Total timeline rounds: {s.Rounds:N0}");

        Console.WriteLine($"    Blocked by cooldown only: {PctWithCount(s.CooldownOnly, s.Rounds)}");

        Console.WriteLine($"    Blocked by resources only: {PctWithCount(s.ResourceOnly, s.Rounds)}");

        Console.WriteLine($"    Blocked by both: {PctWithCount(s.BothBlocked, s.Rounds)}");

        Console.WriteLine($"    Ready and affordable: {PctWithCount(s.ReadyAffordable, s.Rounds)}");

        Console.WriteLine();
        Console.WriteLine("  Combined availability restrictions:");

        Console.WriteLine($"    Any cooldown restriction: {PctWithCount(s.CooldownBlockedRounds, s.Rounds)}");

        Console.WriteLine($"    Any resource restriction: {PctWithCount(s.ResourceBlockedRounds, s.Rounds)}");

        Console.WriteLine($"    Any activation restriction: {PctWithCount(s.BlockedRounds, s.Rounds)}");

        Console.WriteLine();
        Console.WriteLine("  Activation outcomes across all rounds:");

        Console.WriteLine($"    Successful activation rounds: {PctWithCount(s.SuccessfulRounds, s.Rounds)}");

        Console.WriteLine($"    Rejected rounds: {PctWithCount(s.RejectedRounds, s.Rounds)}");

        Console.WriteLine($"    Suppressed rounds: {PctWithCount(s.SuppressedRounds, s.Rounds)}");

        Console.WriteLine();
        Console.WriteLine("  Outcomes conditional on readiness and affordability:");

        Console.WriteLine($"    Ready-affordable activation attempts={s.AttemptedRounds:N0}");

        Console.WriteLine($"    Successful activations: {PctWithCount(s.SuccessfulRounds, s.ReadyAffordable)}");

        Console.WriteLine($"    Rejected activations: {PctWithCount(s.RejectedRounds, s.ReadyAffordable)}");

        Console.WriteLine($"    Suppressed activations: {PctWithCount(s.SuppressedRounds, s.ReadyAffordable)}");

        Console.WriteLine("    Combined cooldown and resource restrictions overlap when both gates block activation.");
    }

    private static void PrintActivationEconomy(SkillProgressionStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Sustained activation and resource economy:");

        Console.WriteLine($"    Activations per trial: {s.ActivationsPerTrial}");

        Console.WriteLine($"    Pooled activations per trial: {Ratio(s.Sustained.Activations, s.Trials)}");

        Console.WriteLine($"    Pooled activations per round: {Ratio(s.Sustained.Activations, s.Rounds)}");

        Console.WriteLine($"    Resource spent per trial: {s.ResourceSpent}");

        Console.WriteLine($"    Resource recovered per trial: {s.ResourceRecovered}");

        Console.WriteLine($"    Recovery wasted per trial: {s.RecoveryWasted}");

        Console.WriteLine($"    Ending resource: {s.EndResource}");

        var opening = s.TotalOpeningResource;
        var ending = s.TotalEndingResource;
        var spent = s.TotalResourceSpent;
        var recovered = s.TotalResourceRecovered;
        var wasted = s.TotalWastedRecovery;
        var potentialRecovery = s.TotalPotentialRecovery;

        Console.WriteLine();
        Console.WriteLine("    Pooled resource accounting:");

        Console.WriteLine($"      Opening resource: {opening:N2}");

        Console.WriteLine($"      Resource spent: {spent:N2}");

        Console.WriteLine($"      Resource recovered: {recovered:N2}");

        Console.WriteLine($"      Ending resource: {ending:N2}");

        Console.WriteLine($"      Net resource change: {s.NetResourceChange:+0.00;-0.00;0.00}");

        Console.WriteLine($"      Total ending resource deficit: {s.TotalEndingResourceDeficit:N2}");

        Console.WriteLine($"      Ending resource relative to capacity%: {Pct(ending, opening)}");

        Console.WriteLine(
            $"      Average ending resource deficit per trial: {Ratio(s.TotalEndingResourceDeficit, s.Trials)}");

        Console.WriteLine();
        Console.WriteLine("    Natural recovery accounting:");

        Console.WriteLine($"      Potential recovery: {potentialRecovery:N2}");

        Console.WriteLine($"      Actual recovered resource: {recovered:N2}");

        Console.WriteLine($"      Wasted recovery: {wasted:N2}");

        Console.WriteLine($"      Recovery efficiency%: {Pct(recovered, potentialRecovery)}");

        Console.WriteLine($"      Recovery waste%: {Pct(wasted, potentialRecovery)}");

        Console.WriteLine($"      Recovery relative to expenditure%: {Pct(recovered, spent)}");

        Console.WriteLine();
        Console.WriteLine("    Resource utilization:");

        Console.WriteLine($"      Resource expenditure per round: {Ratio(spent, s.Rounds)}");

        Console.WriteLine($"      Resource recovery per round: {Ratio(recovered, s.Rounds)}");

        Console.WriteLine($"      Wasted recovery per round: {Ratio(wasted, s.Rounds)}");

        Console.WriteLine($"      Resource expenditure per activation: {Ratio(spent, s.Sustained.Activations)}");

        Console.WriteLine($"      Net resource consumption per round: {Ratio(opening - ending, s.Rounds)}");

        Console.WriteLine($"      Potential recovery per round: {Ratio(potentialRecovery, s.Rounds)}");

        Console.WriteLine(
            "      Sustained trials start with full resources; recovery cannot exceed measured expenditure.");
    }

    private static void PrintRejectionProbes(SkillProgressionStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Production availability probes:");

        Console.WriteLine($"    Cooldown rejection probes: {s.CooldownProbes}");

        Console.WriteLine($"    Resource rejection probes: {s.ResourceProbes}");

        Console.WriteLine($"    Full-health rejection probes: {s.FullHealthProbes}");

        Console.WriteLine($"    Duplicate modifier rejection probes: {s.DuplicateProbes}");
    }

    #endregion

    #region Damage Effectiveness

    private static void PrintDamage(string name, SkillActivationStats s, long? unaffordable)
    {
        PrintActivationSummary(name, s, unaffordable);

        Console.WriteLine($"      Targets={s.Targets:N0}; dodged={s.Dodges:N0}; not dodged={s.Targets - s.Dodges:N0}");

        Console.WriteLine(
            $"      Dodge rate%={Pct(s.Dodges, s.Targets)}; hit rate%={Pct(s.Targets - s.Dodges, s.Targets)}");

        Console.WriteLine($"      Kills={s.Kills:N0}; kills per activation={Ratio(s.Kills, s.Activations)}");

        Console.WriteLine($"      Targets per activation={Ratio(s.Targets, s.Activations)}");

        Console.WriteLine();
        Console.WriteLine("      Damage per activation (min/mean/max):");

        Console.WriteLine($"        Raw damage: {s.RawDamage}");
        Console.WriteLine($"        Resolved damage: {s.ResolvedDamage}");
        Console.WriteLine($"        Actual HP removed: {s.HpRemoved}");
        Console.WriteLine($"        Overkill: {s.Overkill}");
        Console.WriteLine($"        HP removed per resource: {s.DamagePerResource}");

        var raw = s.TotalRawDamage;
        var resolved = s.TotalResolvedDamage;
        var removed = s.TotalHPRemoved;
        var overkill = s.TotalOverkill;
        var resource = s.ResourceSpent.Sum;

        Console.WriteLine();
        Console.WriteLine("      Pooled damage accounting:");

        Console.WriteLine($"        Raw damage={raw:N2}");
        Console.WriteLine($"        Resolved damage={resolved:N0}");
        Console.WriteLine($"        Actual HP removed={removed:N0}");
        Console.WriteLine($"        Overkill={overkill:N0}");

        Console.WriteLine($"        Overkill%={Pct(overkill, resolved)}");

        Console.WriteLine($"        Actual HP removal efficiency%={Pct(removed, resolved)}");

        Console.WriteLine($"        Raw damage per target={Ratio(raw, s.Targets)}");

        Console.WriteLine($"        Resolved damage per target={Ratio(resolved, s.Targets)}");

        Console.WriteLine($"        Actual HP removed per target={Ratio(removed, s.Targets)}");

        Console.WriteLine($"        Actual HP removed per non-dodged target={Ratio(removed, s.Targets - s.Dodges)}");

        Console.WriteLine($"        Actual HP removed per activation={Ratio(removed, s.Activations)}");

        Console.WriteLine($"        Weighted HP removed per resource={Ratio(removed, resource)}");

        PrintDamagePreview(s);
    }

    private static void PrintDamagePreview(SkillActivationStats s)
    {
        Console.WriteLine();
        Console.WriteLine("      Expected damage comparison:");

        Console.WriteLine($"        Expected skill HP removal: {s.ExpectedSkill}");

        Console.WriteLine($"        Expected single basic attack HP removal: {s.ExpectedBasic}");

        Console.WriteLine($"        Expected skill minus basic HP removal: {s.ExpectedAdvantage}");

        Console.WriteLine(
            $"        Pooled expected skill/basic ratio: {Ratio(s.ExpectedSkill.Sum, s.ExpectedBasic.Sum)}");

        Console.WriteLine(
            $"        Expected skill advantage relative to basic%: {Pct(s.ExpectedAdvantage.Sum, s.ExpectedBasic.Sum)}");

        Console.WriteLine($"        Expected skill preview samples: {s.ExpectedSkill.Count:N0}");

        Console.WriteLine($"        Expected basic preview samples: {s.ExpectedBasic.Count:N0}");

        Console.WriteLine($"        Expected advantage samples: {s.ExpectedAdvantage.Count:N0}");
    }

    private static void PrintSustainedDamage(SkillProgressionStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Sustained damage effectiveness:");

        Console.WriteLine($"    Skill HP removed per round (trial distribution): {s.DamagePerRound}");

        Console.WriteLine($"    Pooled skill HP removed per round: {Ratio(s.Sustained.HpRemoved.Sum, s.Rounds)}");

        Console.WriteLine($"    Pooled raw damage per round: {Ratio(s.Sustained.RawDamage.Sum, s.Rounds)}");

        Console.WriteLine($"    Pooled resolved damage per round: {Ratio(s.Sustained.ResolvedDamage.Sum, s.Rounds)}");

        Console.WriteLine($"    Pooled HP removed per trial: {Ratio(s.Sustained.HpRemoved.Sum, s.Trials)}");

        Console.WriteLine(
            $"    Weighted skill HP removed per resource: {Ratio(s.Sustained.HpRemoved.Sum, s.Sustained.ResourceSpent.Sum)}");

        Console.WriteLine();
        Console.WriteLine("  Burst versus sustained damage:");

        var burstMean = SafeRatio(s.Burst.HpRemoved.Sum, s.Burst.Activations);
        var sustainedMean = SafeRatio(s.Sustained.HpRemoved.Sum, s.Sustained.Activations);

        Console.WriteLine(
            $"    Full-charge HP removed per activation: {Ratio(s.Burst.HpRemoved.Sum, s.Burst.Activations)}");

        Console.WriteLine(
            $"    Sustained HP removed per activation: {Ratio(s.Sustained.HpRemoved.Sum, s.Sustained.Activations)}");

        if (s.Burst.Activations > 0 && s.Sustained.Activations > 0)
        {
            Console.WriteLine(
                $"    Sustained minus full-charge HP per activation: {sustainedMean - burstMean:+0.00;-0.00;0.00}");

            Console.WriteLine($"    Sustained/full-charge HP per activation ratio: {Ratio(sustainedMean, burstMean)}");
        }
        else
        {
            Console.WriteLine("    Sustained versus full-charge comparison: -");
        }
    }

    #endregion

    #region Healing Effectiveness

    private static void PrintHealing(string name, SkillActivationStats s, long? unaffordable)
    {
        PrintActivationSummary(name, s, unaffordable);

        Console.WriteLine();
        Console.WriteLine("      Healing per activation (min/mean/max):");

        Console.WriteLine($"        Requested healing power: {s.HealingPower}");

        Console.WriteLine($"        Healing prevented by effects: {s.HealingPrevented}");

        Console.WriteLine($"        Overhealing: {s.Overhealing}");

        Console.WriteLine($"        Signed rounding adjustment: {s.HealingRoundingAdjustment}");

        Console.WriteLine($"        Actual healing restored: {s.HealingRestored}");

        Console.WriteLine($"        HP restored per resource: {s.HealingPerResource}");

        var requested = s.TotalHealingRequested;
        var prevented = s.TotalHealingPrevented;
        var overhealing = s.TotalOverhealing;
        var rounding = s.TotalHealingRounding;
        var restored = s.TotalHealingRestored;

        var waste = s.TotalHealingWaste;
        var afterPrevention = s.TotalHealingAfterPrevention;
        var applicable = s.TotalApplicableHealing;

        Console.WriteLine();
        Console.WriteLine("      Pooled healing accounting:");

        Console.WriteLine($"        Requested healing={requested:N2}");

        Console.WriteLine($"        Healing prevented={prevented:N2}");

        Console.WriteLine($"        Healing after prevention={afterPrevention:N2}");

        Console.WriteLine($"        Overhealing={overhealing:N2}");

        Console.WriteLine($"        Total healing waste={waste:N2}");

        Console.WriteLine($"        Applicable healing={applicable:N2}");

        Console.WriteLine($"        Signed rounding adjustment={rounding:+0.00;-0.00;0.00}");

        Console.WriteLine($"        Actual HP restored={restored:N0}");

        Console.WriteLine();
        Console.WriteLine("      Healing effectiveness:");

        Console.WriteLine($"        Prevention%={Pct(prevented, requested)}");

        Console.WriteLine($"        Overhealing%={Pct(overhealing, requested)}");

        Console.WriteLine($"        Healing waste%={Pct(waste, requested)}");

        Console.WriteLine($"        Applicable healing%={Pct(applicable, requested)}");

        Console.WriteLine($"        Weighted healing efficiency%={Pct(restored, requested)}");

        Console.WriteLine($"        Requested power per activation={Ratio(requested, s.Activations)}");

        Console.WriteLine($"        Applicable power per activation={Ratio(applicable, s.Activations)}");

        Console.WriteLine($"        Actual healing per activation={Ratio(restored, s.Activations)}");

        Console.WriteLine($"        Wasted power per activation={Ratio(waste, s.Activations)}");

        Console.WriteLine($"        Weighted HP restored per resource={Ratio(restored, s.ResourceSpent.Sum)}");
    }

    private static void PrintFrozenComparison(SkillProgressionStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Frozen healing comparison:");

        var normal = s.Burst;
        var frozen = s.FrozenBurst;

        Console.WriteLine($"    Scheduled trials={s.Trials:N0}");

        Console.WriteLine($"    Affordable trials={s.AffordableTrials:N0}");

        Console.WriteLine($"    Unaffordable trials: {PctWithCount(s.BurstUnaffordable, s.Trials)}");

        Console.WriteLine();
        Console.WriteLine("    Activation outcomes:");

        Console.WriteLine($"      Normal attempts={normal.Attempts:N0}");

        Console.WriteLine($"      Frozen attempts={frozen.Attempts:N0}");

        Console.WriteLine($"      Normal successful activations: {PctWithCount(normal.Activations, normal.Attempts)}");

        Console.WriteLine($"      Frozen successful activations: {PctWithCount(frozen.Activations, frozen.Attempts)}");

        Console.WriteLine($"      Normal rejected attempts: {PctWithCount(normal.Rejected, normal.Attempts)}");

        Console.WriteLine($"      Frozen rejected attempts: {PctWithCount(frozen.Rejected, frozen.Attempts)}");

        Console.WriteLine($"      Normal suppressed attempts: {PctWithCount(normal.Suppressed, normal.Attempts)}");

        Console.WriteLine($"      Frozen suppressed attempts: {PctWithCount(frozen.Suppressed, frozen.Attempts)}");

        Console.WriteLine();
        Console.WriteLine("    Pooled healing effectiveness:");

        Console.WriteLine($"      Normal total healing={normal.TotalHealingRestored:N0}");

        Console.WriteLine($"      Frozen total healing={frozen.TotalHealingRestored:N0}");

        Console.WriteLine($"      Normal healing per scheduled trial={Ratio(normal.TotalHealingRestored, s.Trials)}");

        Console.WriteLine($"      Frozen healing per scheduled trial={Ratio(frozen.TotalHealingRestored, s.Trials)}");

        Console.WriteLine(
            $"      Normal healing per attempted activation={Ratio(normal.TotalHealingRestored, normal.Attempts)}");

        Console.WriteLine(
            $"      Frozen healing per attempted activation={Ratio(frozen.TotalHealingRestored, frozen.Attempts)}");

        Console.WriteLine(
            $"      Normal healing efficiency%={Pct(normal.TotalHealingRestored, normal.TotalHealingRequested)}");

        Console.WriteLine(
            $"      Frozen healing efficiency%={Pct(frozen.TotalHealingRestored, frozen.TotalHealingRequested)}");

        Console.WriteLine(
            $"      Normal prevention%={Pct(normal.TotalHealingPrevented, normal.TotalHealingRequested)}");

        Console.WriteLine(
            $"      Frozen prevention%={Pct(frozen.TotalHealingPrevented, frozen.TotalHealingRequested)}");

        Console.WriteLine($"      Normal overhealing%={Pct(normal.TotalOverhealing, normal.TotalHealingRequested)}");

        Console.WriteLine($"      Frozen overhealing%={Pct(frozen.TotalOverhealing, frozen.TotalHealingRequested)}");

        Console.WriteLine($"      Normal healing waste%={Pct(normal.TotalHealingWaste, normal.TotalHealingRequested)}");

        Console.WriteLine($"      Frozen healing waste%={Pct(frozen.TotalHealingWaste, frozen.TotalHealingRequested)}");

        Console.WriteLine(
            $"      Normal healing per resource={Ratio(normal.TotalHealingRestored, normal.ResourceSpent.Sum)}");

        Console.WriteLine(
            $"      Frozen healing per resource={Ratio(frozen.TotalHealingRestored, frozen.ResourceSpent.Sum)}");

        if (s.Trials > 0)
        {
            var trialDifference = s.AverageFrozenHealingPerTrial - s.AverageBurstHealingPerTrial;

            Console.WriteLine(
                $"      Frozen minus normal healing per scheduled trial={trialDifference:+0.00;-0.00;0.00}");

            Console.WriteLine(
                $"      Overall frozen healing reduction%={Pct(normal.TotalHealingRestored - frozen.TotalHealingRestored, normal.TotalHealingRestored)}");

            Console.WriteLine(
                $"      Overall frozen/normal healing ratio={Ratio(frozen.TotalHealingRestored, normal.TotalHealingRestored)}");
        }

        Console.WriteLine();
        Console.WriteLine("    Successful-activation comparison:");

        if (normal.Activations == 0 || frozen.Activations == 0)
        {
            Console.WriteLine("      No comparable successful activation observations.");
        }
        else
        {
            var normalMean = normal.AverageRestoredHealing;
            var frozenMean = frozen.AverageRestoredHealing;

            Console.WriteLine($"      Normal HP restored per activation={normalMean:F2}");

            Console.WriteLine($"      Frozen HP restored per activation={frozenMean:F2}");

            Console.WriteLine(
                $"      Frozen minus normal healing={s.FrozenHealingDifferencePerActivation:+0.00;-0.00;0.00}");

            Console.WriteLine($"      Frozen healing reduction%={Pct(normalMean - frozenMean, normalMean)}");

            Console.WriteLine($"      Frozen/normal healing ratio={Ratio(frozenMean, normalMean)}");
        }

        Console.WriteLine();
        Console.WriteLine("    Successful-activation comparisons exclude rejected attempts.");
        Console.WriteLine("    Per-attempt comparisons include unsuccessful activation attempts.");
        Console.WriteLine("    Per-scheduled-trial comparisons also include unaffordable trials.");
        Console.WriteLine("    Detailed prevention and waste measurements cover successful activations only.");
        Console.WriteLine("    Normal and Frozen successful activation populations may differ.");
    }

    private static void PrintSustainedHealing(SkillProgressionStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Sustained healing effectiveness:");

        var healing = s.Sustained;

        var requested = healing.HealingPower.Sum;
        var prevented = healing.HealingPrevented.Sum;
        var overhealing = healing.Overhealing.Sum;
        var restored = healing.HealingRestored.Sum;

        Console.WriteLine($"    Healing per round (trial distribution): {s.HealingPerRound}");

        Console.WriteLine($"    Pooled healing per round: {Ratio(restored, s.Rounds)}");

        Console.WriteLine($"    Requested healing per round: {Ratio(requested, s.Rounds)}");

        Console.WriteLine($"    Prevented healing per round: {Ratio(prevented, s.Rounds)}");

        Console.WriteLine($"    Overhealing per round: {Ratio(overhealing, s.Rounds)}");

        Console.WriteLine($"    Wasted healing per round: {Ratio(prevented + overhealing, s.Rounds)}");

        Console.WriteLine($"    Actual healing per trial: {Ratio(restored, s.Trials)}");

        Console.WriteLine($"    Weighted healing efficiency%: {Pct(restored, requested)}");

        Console.WriteLine($"    Weighted healing per resource: {Ratio(restored, healing.ResourceSpent.Sum)}");

        Console.WriteLine($"    Full-health rejection probes: {s.FullHealthProbes}");
    }

    #endregion

    #region Support Modifier Effectiveness

    private static void PrintSupport(string name, SkillActivationStats s, long? unaffordable)
    {
        PrintActivationSummary(name, s, unaffordable);

        Console.WriteLine($"      Applied targets={s.AppliedTargets:N0}");

        Console.WriteLine($"      Applied targets per activation={Ratio(s.AppliedTargets, s.Activations)}");

        Console.WriteLine();
        Console.WriteLine("      Modifier power per activation (min/mean/max):");

        Console.WriteLine($"        Requested modifier: {s.RequestedModifier}");

        Console.WriteLine($"        Applicable modifier: {s.ApplicableModifier}");

        Console.WriteLine($"        Applied modifier: {s.AppliedModifier}");

        Console.WriteLine($"        Registered duration: {s.ModifierDuration}");

        var requested = s.TotalRequestedModifier;
        var applicable = s.TotalApplicableModifier;
        var applied = s.TotalAppliedModifier;

        Console.WriteLine();
        Console.WriteLine("      Pooled modifier accounting:");

        Console.WriteLine($"        Requested power={requested:N2}");

        Console.WriteLine($"        Applicable power={applicable:N2}");

        Console.WriteLine($"        Applied power={applied:N2}");

        Console.WriteLine($"        Inapplicable power={s.TotalInapplicableModifier:N2}");

        Console.WriteLine($"        Unrealized applicable power={s.TotalUnrealizedModifier:N2}");

        Console.WriteLine($"        Total unapplied power={s.TotalUnappliedModifier:N2}");

        Console.WriteLine();
        Console.WriteLine("      Modifier effectiveness:");

        Console.WriteLine($"        Applicability%={Pct(applicable, requested)}");

        Console.WriteLine($"        Application efficiency%={Pct(applied, applicable)}");

        Console.WriteLine($"        Overall application%={Pct(applied, requested)}");

        Console.WriteLine($"        Requested power per activation={Ratio(requested, s.Activations)}");

        Console.WriteLine($"        Applied power per activation={Ratio(applied, s.Activations)}");

        Console.WriteLine($"        Applied power per applied target={Ratio(applied, s.AppliedTargets)}");

        Console.WriteLine($"        Applied power per resource={Ratio(applied, s.ResourceSpent.Sum)}");

        PrintSupportDamageImpact(s);
    }

    private static void PrintSupportDamageImpact(SkillActivationStats s)
    {
        Console.WriteLine();
        Console.WriteLine("      Expected direct combat impact:");

        Console.WriteLine($"        Change in expected single basic HP removal: {s.OutgoingBasicChange}");

        Console.WriteLine($"        Change in summed expected enemy basic damage: {s.IncomingBasicChange}");

        Console.WriteLine($"        Mean outgoing basic damage change: {Mean(s.OutgoingBasicChange)}");

        Console.WriteLine($"        Mean incoming basic damage change: {Mean(s.IncomingBasicChange)}");

        Console.WriteLine($"        Outgoing damage change samples: {s.OutgoingBasicChange.Count:N0}");

        Console.WriteLine($"        Incoming damage change samples: {s.IncomingBasicChange.Count:N0}");

        Console.WriteLine("        Positive outgoing change indicates increased expected player damage.");

        Console.WriteLine("        Negative incoming change indicates reduced expected enemy damage.");
    }

    private static void PrintSupportUptime(SkillProgressionStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Sustained support uptime:");

        Console.WriteLine($"    Round-start uptime per trial: {s.UptimePct}");

        Console.WriteLine($"    Active target-round observations: {s.ActiveTargetRounds:N0}");

        Console.WriteLine($"    Possible target-round observations: {s.PossibleTargetRounds:N0}");

        Console.WriteLine(
            $"    Inactive target-round observations: {s.PossibleTargetRounds - s.ActiveTargetRounds:N0}");

        Console.WriteLine(
            $"    Weighted round-start uptime: {PctWithCount(s.ActiveTargetRounds, s.PossibleTargetRounds)}");

        Console.WriteLine(
            $"    Weighted inactive target-round share%: {Pct(s.PossibleTargetRounds - s.ActiveTargetRounds, s.PossibleTargetRounds)}");

        Console.WriteLine($"    Active target-rounds per trial: {Ratio(s.ActiveTargetRounds, s.Trials)}");

        Console.WriteLine(
            $"    Active target-rounds per activation: {Ratio(s.ActiveTargetRounds, s.Sustained.Activations)}");

        Console.WriteLine(
            $"    Active target-rounds per resource: {Ratio(s.ActiveTargetRounds, s.Sustained.ResourceSpent.Sum)}");

        Console.WriteLine($"    Duplicate modifier rejection probes: {s.DuplicateProbes}");

        Console.WriteLine(
            "    Active target-rounds describe effect presence, not actual attacks performed while affected.");
    }

    #endregion

    #region Support Stacking

    private static void PrintStacking(Dictionary<SkillStackingKey, SkillStackingStats> stacking)
    {
        PrintSection("SAME-STAT SUPPORT STACKING");

        Console.WriteLine("Ordered pairs; full-resource control; single recipient.");

        if (stacking.Count == 0)
        {
            Console.WriteLine("No eligible same-direction, same-recipient modifier pairs at this level.");
            return;
        }

        foreach (var (key, s) in stacking.OrderBy(x => x.Key.Archetype)
                     .ThenBy(x => x.Key.Gear)
                     .ThenBy(x => x.Key.First)
                     .ThenBy(x => x.Key.Second))
        {
            Console.WriteLine();

            Console.WriteLine($"{key.Archetype}/{key.Gear} | {key.First} -> {key.Second}");

            Console.WriteLine(
                $"  Stat={key.Stat}; Effect={key.Effect}; Reference threat={key.Threat}; N={s.Trials:N0}");

            PrintStackingOutcomes(s);
            PrintStackingModifiers(s);
        }

        PrintStackingSummary(stacking);
    }

    private static void PrintStackingOutcomes(SkillStackingStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Stacking outcomes:");

        Console.WriteLine($"    Total scheduled trials={s.Trials:N0}");

        Console.WriteLine($"    Unaffordable trials: {PctWithCount(s.Unaffordable, s.Trials)}");

        Console.WriteLine($"    Affordable trials: {PctWithCount(s.AffordableTrials, s.Trials)}");

        Console.WriteLine($"    First activation rejected: {PctWithCount(s.FirstRejected, s.Trials)}");

        Console.WriteLine($"    Second activation rejected: {PctWithCount(s.SecondRejected, s.Trials)}");

        Console.WriteLine($"    Both modifiers applied: {PctWithCount(s.BothApplied, s.Trials)}");

        Console.WriteLine();
        Console.WriteLine("    Conditional stacking outcomes:");

        Console.WriteLine(
            $"      First applied among affordable trials: {PctWithCount(s.FirstApplied, s.AffordableTrials)}");

        Console.WriteLine(
            $"      First rejected among affordable trials: {PctWithCount(s.FirstRejected, s.AffordableTrials)}");

        Console.WriteLine($"      Second modifier attempts={s.SecondAttempts:N0}");

        Console.WriteLine(
            $"      Second applied among attempted second activations: {PctWithCount(s.BothApplied, s.SecondAttempts)}");

        Console.WriteLine(
            $"      Second rejected among attempted second activations: {PctWithCount(s.SecondRejected, s.SecondAttempts)}");

        Console.WriteLine(
            $"      Both applied among affordable trials: {PctWithCount(s.BothApplied, s.AffordableTrials)}");
    }

    private static void PrintStackingModifiers(SkillStackingStats s)
    {
        Console.WriteLine();
        Console.WriteLine("  Modifier stacking measurements:");

        Console.WriteLine($"    Second requested modifier: {s.RequestedSecond} (N={s.RequestedSecond.Count:N0})");

        Console.WriteLine($"    Second applicable modifier: {s.ApplicableSecond} (N={s.ApplicableSecond.Count:N0})");

        Console.WriteLine($"    Second applied modifier: {s.AppliedSecond} (N={s.AppliedSecond.Count:N0})");

        Console.WriteLine($"    Combined effective modifier: {s.CombinedModifier} (N={s.CombinedModifier.Count:N0})");

        var requested = s.TotalRequestedSecond;
        var applicable = s.TotalApplicableSecond;
        var applied = s.TotalAppliedSecond;

        Console.WriteLine();
        Console.WriteLine("  Pooled second-modifier accounting:");

        Console.WriteLine($"    Requested power={requested:N2}");

        Console.WriteLine($"    Applicable power={applicable:N2}");

        Console.WriteLine($"    Applied power={applied:N2}");

        Console.WriteLine($"    Inapplicable power={s.TotalInapplicableSecond:N2}");

        Console.WriteLine($"    Unrealized applicable power={s.TotalUnrealizedSecond:N2}");

        Console.WriteLine($"    Total unapplied power={s.TotalUnappliedSecond:N2}");

        Console.WriteLine($"    Second modifier applicability%={Pct(applicable, requested)}");

        Console.WriteLine($"    Second modifier application efficiency%={Pct(applied, applicable)}");

        Console.WriteLine($"    Second modifier overall application%={Pct(applied, requested)}");
    }

    private static void PrintStackingSummary(Dictionary<SkillStackingKey, SkillStackingStats> stacking)
    {
        PrintSection("POOLED STACKING OUTCOMES");

        var trials = stacking.Values.Sum(s => (long)s.Trials);

        var unaffordable = stacking.Values.Sum(s => (long)s.Unaffordable);

        var firstRejected = stacking.Values.Sum(s => (long)s.FirstRejected);

        var secondRejected = stacking.Values.Sum(s => (long)s.SecondRejected);

        var bothApplied = stacking.Values.Sum(s => (long)s.BothApplied);

        Console.WriteLine($"Total stacking trials={trials:N0}");

        Console.WriteLine($"Unaffordable trials: {PctWithCount(unaffordable, trials)}");

        Console.WriteLine($"First activation rejected: {PctWithCount(firstRejected, trials)}");

        Console.WriteLine($"Second activation rejected: {PctWithCount(secondRejected, trials)}");

        Console.WriteLine($"Both modifiers applied: {PctWithCount(bothApplied, trials)}");

        Console.WriteLine(
            $"Both modifiers applied among affordable trials: {PctWithCount(bothApplied, trials - unaffordable)}");

        Console.WriteLine();
        Console.WriteLine("STACKING OUTCOMES BY STAT AND EFFECT");

        foreach (var group in stacking.GroupBy(x => (x.Key.Stat, x.Key.Effect))
                     .OrderBy(g => g.Key.Stat).ThenBy(g => g.Key.Effect))
        {
            var groupTrials = group.Sum(x => (long)x.Value.Trials);
            var groupBothApplied = group.Sum(x => (long)x.Value.BothApplied);

            Console.WriteLine();
            Console.WriteLine($"  {group.Key.Stat}/{group.Key.Effect}:");

            Console.WriteLine($"    Trials={groupTrials:N0}");

            Console.WriteLine($"    Both modifiers applied: {PctWithCount(groupBothApplied, groupTrials)}");

            var requested = group.Sum(x => x.Value.RequestedSecond.Sum);
            var applicable = group.Sum(x => x.Value.ApplicableSecond.Sum);
            var applied = group.Sum(x => x.Value.AppliedSecond.Sum);

            Console.WriteLine($"    Second requested/applicable/applied={requested:N2}/{applicable:N2}/{applied:N2}");

            Console.WriteLine($"    Applicability%={Pct(applicable, requested)}");

            Console.WriteLine($"    Application efficiency%={Pct(applied, applicable)}");

            Console.WriteLine($"    Overall application%={Pct(applied, requested)}");
        }

        Console.WriteLine();
        Console.WriteLine("Stacking power is pooled only within matching stat and effect classifications.");
        Console.WriteLine("Different stat modifier powers are not directly interchangeable measures of combat value.");

        var affordable = trials - unaffordable;
        var firstApplied = secondRejected + bothApplied;

        Console.WriteLine();
        Console.WriteLine("Conditional pooled stacking outcomes:");

        Console.WriteLine($"First applied among affordable trials: {PctWithCount(firstApplied, affordable)}");

        Console.WriteLine($"First rejected among affordable trials: {PctWithCount(firstRejected, affordable)}");

        Console.WriteLine($"Second modifier attempts={firstApplied:N0}");

        Console.WriteLine(
            $"Second applied among attempted second activations: {PctWithCount(bothApplied, firstApplied)}");

        Console.WriteLine(
            $"Second rejected among attempted second activations: {PctWithCount(secondRejected, firstApplied)}");
    }

    #endregion

    #region Shared Activation Reporting

    private static void PrintActivationSummary(string name, SkillActivationStats s, long? unaffordable)
    {
        Console.WriteLine();
        Console.WriteLine($"    {name}:");

        Console.WriteLine($"      Total activation attempts={s.Attempts:N0}");

        Console.WriteLine($"      Successful activations: {PctWithCount(s.Activations, s.Attempts)}");

        Console.WriteLine($"      Rejected attempts: {PctWithCount(s.Rejected, s.Attempts)}");

        Console.WriteLine($"      Suppressed attempts: {PctWithCount(s.Suppressed, s.Attempts)}");

        if (unaffordable.HasValue)
        {
            var scheduled = checked(s.Attempts + unaffordable.Value);

            Console.WriteLine($"      Scheduled full-charge trials={scheduled:N0}");

            Console.WriteLine($"      Unaffordable full-charge trials: {PctWithCount(unaffordable.Value, scheduled)}");

            Console.WriteLine($"      Attempted full-charge trials: {PctWithCount(s.Attempts, scheduled)}");

            Console.WriteLine(
                $"      Successful activations per scheduled trial: {PctWithCount(s.Activations, scheduled)}");
        }

        Console.WriteLine($"      Resource spent per activation: {s.ResourceSpent}");

        Console.WriteLine($"      Total resource spent={s.ResourceSpent.Sum:N2}");

        Console.WriteLine(
            $"      Weighted resource expenditure per activation={Ratio(s.ResourceSpent.Sum, s.Activations)}");
    }

    private static void PrintSection(string heading)
    {
        Console.WriteLine();
        Console.WriteLine(heading);
        Console.WriteLine(new string('-', 90));
    }

    #endregion
}