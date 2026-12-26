using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Reporting;

public static class CombatSurvivalReporter
{
    public static void PrintHeader(int iterations, int seed, CombatSurvivalConfiguration config, long total,
        CombatDecisionPolicy decisionPolicy, decimal archetypeWeight, bool sharedWorld = false)
    {
        Console.WriteLine("================ COMBAT SURVIVAL DIAGNOSTIC ================");
        Console.WriteLine($"Mode={config.Mode}; runs/configuration={iterations:N0}; levels={string.Join(",", config.Levels.Order())}; selection seed={seed}; total sequences={total:N0}");
        Console.WriteLine($"Gear={string.Join(",", config.GearProfiles)}; combat={string.Join(",", config.CombatPolicies)}; recovery={string.Join(",", config.RecoveryPolicies)}; threats={string.Join(",", config.ThreatLevels)}");

        Console.WriteLine("Kill caps: " + string.Join(", ", config.ThreatLevels.Select(t => $"{t}={config.KillLimits[t]}")));
        Console.WriteLine("Boss levels: " + (config.BossLevels == null ? "all eligible" : string.Join(",", config.BossLevels)));

        Console.WriteLine();
        Console.WriteLine("SIMULATION SCOPE");
        Console.WriteLine("Independent fresh players per level, threat, gear, policy, recovery and iteration.");
        Console.WriteLine("One same-level enemy at a time; no loot, shopping or level-up between battles.");
        Console.WriteLine("Threats are sampled from eligible templates, not campaign floor distributions.");
        Console.WriteLine("All boss phases count as one kill.");
        if (sharedWorld)
        {
            Console.WriteLine("Opponent generation uses common deterministic event seeds indexed by encounter attempt.");

            Console.WriteLine(archetypeWeight == 0M
                ? "Complete generated opponent statistics are compared across applicable configurations."
                : "Shared opponent identity and archetype-specific generated statistics are validated separately.");

            Console.WriteLine("Sequence lengths and combat outcomes may differ between configurations.");
        }
        else
        {
            Console.WriteLine("Opponents are independently generated for each encounter.");
        }
        
        Console.WriteLine();
        Console.WriteLine("RECOVERY POLICIES");
        Console.WriteLine("Resource starts full per independent sequence and persists between encounters under every recovery policy.");
        Console.WriteLine("Normal round recovery and permitted consumable use remain enabled.");
        Console.WriteLine("Effects clear after each encounter; cooldowns carry forward.");
        Console.WriteLine("PureCombat restores gear between successful encounters, including broken items.");
        Console.WriteLine("FullRecovery also restores HP.");
        Console.WriteLine("Neither recovery policy prevents equipment wear within an encounter.");
        Console.WriteLine("WearAndTear provides no free health or durability recovery.");
        Console.WriteLine("Limited/Stocked supply one/three items per consumable type for the entire sequence.");
        Console.WriteLine("Supplies are not replenished.");

        Console.WriteLine();
        Console.WriteLine("MEASUREMENT CONVENTIONS");
        Console.WriteLine("Triples = min/mean/max; '-' indicates no applicable observations.");
        Console.WriteLine("Kill cap is right-censoring.");
        Console.WriteLine("Kill means and percentiles describe observed capped counts, not uncapped life expectancy.");
        Console.WriteLine("Kill percentiles use the nearest-rank method.");
        Console.WriteLine("Victory milestones include only sequences reaching the specified number of kills.");
        Console.WriteLine("Survival kill milestones count successful encounters only.");
        Console.WriteLine("Diagnostic monster defeats also include opponents defeated during fatal encounters.");
        Console.WriteLine("Resource minima and net expenditure are sampled at encounter start, after player actions and at round completion.");
        Console.WriteLine("Natural resource recovery is sampled resource gain minus measured consumable restoration.");
        Console.WriteLine("Combat calculations preserve decimal precision until final damage or restoration is applied.");
        Console.WriteLine("Resolved damage may include overkill; actual HP removed excludes overkill.");
        Console.WriteLine("Healing records requested power, effect prevention, overhealing, signed rounding and actual restoration.");
        Console.WriteLine("Rounding adjustments are not classified as wasted restoration power.");
        Console.WriteLine("Free recovery between encounters is excluded from combat healing efficiency.");
        Console.WriteLine("Attack attempts and support activations are counted independently.");
        Console.WriteLine("Player-first initiative includes production player-wins-ties ordering.");
        Console.WriteLine("Damage-free victories require no actual HP loss, even if later healing restores HP.");

        Console.WriteLine();
        Console.WriteLine("COMPARISON LIMITATIONS");
        if (sharedWorld)
        {
            Console.WriteLine("Common event seeds control applicable opponent generation and preparation inputs.");
            Console.WriteLine("Matching event seeds alone do not establish identical generated content.");
            Console.WriteLine("Combat simulation seeds are separate from shared generation seeds.");
            Console.WriteLine("Different survival lengths may result in unpaired opponent observations.");
        }
        else
        {
            Console.WriteLine("Selection seeds do not control all production RNG.");
        }

        Console.WriteLine("Reported comparisons are descriptive differences between aggregate capped means, not paired statistical estimates.");
        Console.WriteLine("Recovery policy differences are not controlled causal estimates.");
        Console.WriteLine("Sequences reaching their kill cap may have survived additional encounters.");

        Console.WriteLine();
        Console.WriteLine($"Combat decision policy: {decisionPolicy}");

        MonsterScalingProfileReporter.PrintHeader(archetypeWeight);

        Console.WriteLine("Scaling profiles remain constant throughout each survival sequence.");
    }

    public static void PrintAvailability(int level, Dictionary<ThreatLevel, int> eligible)
    {
        ArgumentNullException.ThrowIfNull(eligible);

        Console.WriteLine($"\n================ LEVEL {level:D2} ================");
        Console.WriteLine("Eligible templates: " + Format(eligible));

        var unavailable = eligible.Where(x => x.Value == 0).Select(x => x.Key).ToArray();

        Console.WriteLine("Unavailable threats skipped: " + (unavailable.Length == 0 ? "-" : string.Join(", ", unavailable)));
    }

    public static void PrintRow(int level, string archetype, GearProfile gear, CombatPolicy policy, ThreatLevel threat,
        SurvivalRecoveryPolicy recovery, CombatSurvivalStats s, int cap)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentException.ThrowIfNullOrWhiteSpace(archetype);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cap);

        Console.WriteLine();
        Console.WriteLine("==========================================================================");
        Console.WriteLine($"L{level:D2} | {archetype} | {gear} | {policy} | {threat} | {recovery} | N={s.Count:N0}");
        Console.WriteLine("==========================================================================");

        if (s.Count == 0)
        {
            Console.WriteLine("No survival observations.");
            return;
        }

        PrintOutcomes(s, cap);
        PrintSurvivalMilestones(s, cap);
        PrintHealthEndurance(s);
        PrintResourceEndurance(s);
        PrintHealingAccounting(s);
        PrintConsumableEfficiency(s);
        PrintEquipmentEndurance(s);
        PrintPlayerActivity(s);
        PrintInitiative(s);
        PrintCombatEffectiveness(s);
        PrintDamageComposition(s);
        PrintDoTStatistics("OUTGOING DAMAGE OVER TIME", s.OutgoingDoT);
        PrintDoTStatistics("INCOMING DAMAGE OVER TIME", s.IncomingDoT);
        PrintEnemyActivity(s);
        PrintEnemySupport(s);
        PrintDeathAttribution(s);
        PrintStrategyStatistics(s);

        Console.WriteLine();
        Console.WriteLine("END OF SURVIVAL CONFIGURATION");
    }

    #region Survival Outcomes

    private static void PrintOutcomes(CombatSurvivalStats s, int cap)
    {
        PrintSection("SURVIVAL OUTCOMES");

        Console.WriteLine($"Sequences={s.Count:N0}; kill cap={cap}");
        Console.WriteLine($"Kills min/mean/max={s.Kills}");
        Console.WriteLine($"Attempts min/mean/max={s.Attempts}");

        decimal[] percentiles = [0.05M, 0.25M, 0.50M, 0.75M, 0.95M];

        Console.WriteLine($"Kill percentiles P5/P25/P50/P75/P95={string.Join("/", percentiles.Select(p => s.Percentile(p)))}");

        Console.WriteLine("Outcomes: " + Format(s.Outcomes));

        foreach (var outcome in Enum.GetValues<SurvivalOutcome>())
        {
            var count = s.Outcomes.GetValueOrDefault(outcome);

            Console.WriteLine($"  {outcome}: {PctWithCount(count, s.Count)}");
        }

        Console.WriteLine($"Reached kill cap={PctWithCount(s.ReachedKills(cap), s.Count)}");
        Console.WriteLine($"First-monster deaths={PctWithCount(s.FirstMonsterDeaths, s.Count)}");

        Console.WriteLine($"Total successful encounters={s.Kills.Sum:N0}; attempted encounters={s.Attempts.Sum:N0}");
        Console.WriteLine($"Encounter success%={Pct(s.Kills.Sum, s.Attempts.Sum)}");

        Console.WriteLine($"Kill histogram: {Format(s.KillHistogram)}");

        Console.WriteLine($"Rounds={s.Rounds}");
        Console.WriteLine($"Rounds per attempted encounter={Ratio(s.Rounds.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"Rounds per successful encounter, including failed-encounter rounds={Ratio(s.Rounds.Sum, s.Kills.Sum)}");

        Console.WriteLine();
        Console.WriteLine("Kill-cap completions are censored observations, not player deaths.");
    }

    #endregion

    #region Survival Milestones

    private static void PrintSurvivalMilestones(CombatSurvivalStats s, int cap)
    {
        PrintSection("SURVIVAL MILESTONES");

        int[] milestones = [1, 2, 3, 5, 10, 15, 25, 50, cap];

        var selected = milestones.Distinct().Where(k => k <= cap).Order().ToArray();

        Console.WriteLine($"{"Kills",6} {"Reached",10} {"Reached%",10} {"HP% min/mean/max",24} {"Resource min/mean/max",26} {"Cumulative rounds",24}");

        foreach (var k in selected)
        {
            var reached = s.ReachedKills(k);

            if (s.HPAfterKill.TryGetValue(k, out var hp) &&
                s.ResourceAfterKill.TryGetValue(k, out var resource) &&
                s.RoundsAfterKill.TryGetValue(k, out var rounds))
            {
                Console.WriteLine($"{k,6} {reached,10} {Pct(reached, s.Count, "F1"),10} {hp,24} {resource,26} {rounds,24}");
            }
            else
            {
                Console.WriteLine($"{k,6} {reached,10} {Pct(reached, s.Count, "F1"),10} {"-",24} {"-",26} {"-",24}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("Reached% uses all started sequences as its denominator.");
        Console.WriteLine("Milestone HP, resource and round measurements condition on reaching that kill count.");
        Console.WriteLine("Milestone averages therefore describe progressively selected survivor populations.");
    }

    #endregion

    #region Health Endurance

    private static void PrintHealthEndurance(CombatSurvivalStats s)
    {
        PrintSection("HEALTH ENDURANCE");

        Console.WriteLine($"Opening HP={s.OpeningHP}; minimum observed HP={s.MinimumObservedHP}; ending HP={s.EndingHP}");

        Console.WriteLine($"HP lost={s.HealthLost}");
        Console.WriteLine($"HP lost per attempted encounter={Ratio(s.HealthLost.Sum, s.Attempts.Sum)}");

        Console.WriteLine($"Actual incoming combat HP damage={s.ActualPlayerHPDamage.Sum:N0}");

        Console.WriteLine();
        Console.WriteLine("Health recovery by source:");

        Console.WriteLine($"  Consumable healing={s.ConsumableHealing}");
        Console.WriteLine($"  Skill healing={s.SkillHealing}");
        Console.WriteLine($"  Free healing between encounters={s.FreeHealing}");

        var combatHealing = s.ConsumableHealing.Sum + s.SkillHealing.Sum;
        var totalHealing = combatHealing + s.FreeHealing.Sum;

        Console.WriteLine($"  Combat healing={combatHealing:N0} aggregate");
        Console.WriteLine($"  Total healing={totalHealing:N0} aggregate");

        Console.WriteLine($"  Mean combat healing per sequence={Ratio(combatHealing, s.Count)}");
        Console.WriteLine($"  Mean combat healing per attempted encounter={Ratio(combatHealing, s.Attempts.Sum)}");

        Console.WriteLine($"  Recovery share%: consumable={Pct(s.ConsumableHealing.Sum, totalHealing)}; skill={Pct(s.SkillHealing.Sum, totalHealing)}; free={Pct(s.FreeHealing.Sum, totalHealing)}");

        Console.WriteLine($"  Combat recovery relative to HP lost%={Pct(combatHealing, s.HealthLost.Sum)}");
        Console.WriteLine($"  Total recovery relative to HP lost%={Pct(totalHealing, s.HealthLost.Sum)}");

        Console.WriteLine();
        Console.WriteLine("Free healing is external to combat and is not included in skill or consumable healing efficiency.");
        Console.WriteLine("Recovery ratios compare pooled totals and are not averages of individual sequence percentages.");
    }

    #endregion

    #region Resource Endurance

    private static void PrintResourceEndurance(CombatSurvivalStats s)
    {
        PrintSection("RESOURCE ENDURANCE");

        Console.WriteLine($"Opening resource={s.OpeningResource}; minimum sampled resource={s.MinimumObservedResource}; ending resource={s.EndingResource}");

        Console.WriteLine($"Zero-resource encounter starts={s.ZeroResourceStarts}");
        Console.WriteLine($"Zero-resource encounter start%={Pct(s.ZeroResourceStarts.Sum, s.Attempts.Sum)}");

        Console.WriteLine($"Resource spent (net action cost)={s.ResourceSpent}");
        Console.WriteLine($"Natural resource recovery={s.NaturalResourceRecovery}");
        Console.WriteLine($"Consumable resource restoration={s.ResourceRestored}");

        var totalRecovered = s.NaturalResourceRecovery.Sum + s.ResourceRestored.Sum;

        Console.WriteLine($"Total resource recovered={totalRecovered:N0} aggregate");

        Console.WriteLine($"Resource spent per encounter={Ratio(s.ResourceSpent.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"Natural recovery per encounter={Ratio(s.NaturalResourceRecovery.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"Consumable resource recovery per encounter={Ratio(s.ResourceRestored.Sum, s.Attempts.Sum)}");

        Console.WriteLine($"Resource spent per round={Ratio(s.ResourceSpent.Sum, s.Rounds.Sum)}");
        Console.WriteLine($"Natural recovery per round={Ratio(s.NaturalResourceRecovery.Sum, s.Rounds.Sum)}");

        Console.WriteLine($"Recovery coverage%={Pct(totalRecovered, s.ResourceSpent.Sum)}");

        Console.WriteLine($"Recovery share%: natural={Pct(s.NaturalResourceRecovery.Sum, totalRecovered)}; consumable={Pct(s.ResourceRestored.Sum, totalRecovered)}");

        Console.WriteLine($"Unaffordable skill observations={s.Unaffordable}");
        Console.WriteLine($"Unaffordable observations per encounter={Ratio(s.Unaffordable.Sum, s.Attempts.Sum)}");

        Console.WriteLine();
        Console.WriteLine("Resource expenditure measures observed net action costs.");
        Console.WriteLine("Natural recovery excludes measured resource consumable restoration.");
        Console.WriteLine("Resource recovery coverage may exceed 100% because opening and ending resource differ.");
        Console.WriteLine("Minimum resource describes sampled states rather than a continuous minimum.");
    }

    #endregion

    #region Healing Accounting

    private static void PrintHealingAccounting(CombatSurvivalStats s)
    {
        PrintSection("COMBAT HEALING POWER ACCOUNTING");

        Console.WriteLine("Consumable healing:");

        Console.WriteLine($"  Requested={s.HealthRequested}");
        Console.WriteLine($"  Prevented={s.EffectPrevention}");
        Console.WriteLine($"  Overhealing={s.Overhealing}");
        Console.WriteLine($"  Waste={s.HealthWaste}");
        Console.WriteLine($"  Signed rounding={s.HealthRoundingAdjustment}");
        Console.WriteLine($"  Actual HP restored={s.ConsumableHealing}");

        Console.WriteLine();
        Console.WriteLine("Skill healing:");

        Console.WriteLine($"  Requested={s.SkillHealingRequested}");
        Console.WriteLine($"  Prevented={s.SkillHealingPrevented}");
        Console.WriteLine($"  Overhealing={s.SkillOverhealing}");
        Console.WriteLine($"  Waste={s.SkillHealingWaste}");
        Console.WriteLine($"  Signed rounding={s.SkillHealingRoundingAdjustment}");
        Console.WriteLine($"  Actual HP restored={s.SkillHealing}");

        Console.WriteLine();
        Console.WriteLine("Pooled healing accounting:");

        Console.WriteLine(
            $"{"Source",-12} {"Requested",13} {"Prevented",13} {"Overhealing",13} {"Waste",13} {"Applicable",13} {"Rounding",12} {"Restored",13} {"Efficiency%",12}");

        PrintRow("Consumable",
            s.HealthRequested.Sum,
            s.EffectPrevention.Sum,
            s.Overhealing.Sum,
            s.HealthRoundingAdjustment.Sum,
            s.ConsumableHealing.Sum);

        PrintRow("Skill",
            s.SkillHealingRequested.Sum,
            s.SkillHealingPrevented.Sum,
            s.SkillOverhealing.Sum,
            s.SkillHealingRoundingAdjustment.Sum,
            s.SkillHealing.Sum);

        PrintRow("Combined",
            s.HealthRequested.Sum + s.SkillHealingRequested.Sum,
            s.EffectPrevention.Sum + s.SkillHealingPrevented.Sum,
            s.Overhealing.Sum + s.SkillOverhealing.Sum,
            s.HealthRoundingAdjustment.Sum + s.SkillHealingRoundingAdjustment.Sum,
            s.ConsumableHealing.Sum + s.SkillHealing.Sum);

        Console.WriteLine();
        Console.WriteLine($"Consumable healing prevention%={Pct(s.EffectPrevention.Sum, s.HealthRequested.Sum)}");
        Console.WriteLine($"Consumable overhealing%={Pct(s.Overhealing.Sum, s.HealthRequested.Sum)}");
        Console.WriteLine($"Consumable healing waste%={Pct(s.HealthWaste.Sum, s.HealthRequested.Sum)}");

        Console.WriteLine($"Skill healing prevention%={Pct(s.SkillHealingPrevented.Sum, s.SkillHealingRequested.Sum)}");
        Console.WriteLine($"Skill overhealing%={Pct(s.SkillOverhealing.Sum, s.SkillHealingRequested.Sum)}");
        Console.WriteLine($"Skill healing waste%={Pct(s.SkillHealingWaste.Sum, s.SkillHealingRequested.Sum)}");

        var requested = s.HealthRequested.Sum + s.SkillHealingRequested.Sum;
        var restored = s.ConsumableHealing.Sum + s.SkillHealing.Sum;
        var waste = s.HealthWaste.Sum + s.SkillHealingWaste.Sum;

        Console.WriteLine($"Combined healing efficiency%={Pct(restored, requested)}");
        Console.WriteLine($"Combined healing waste%={Pct(waste, requested)}");

        Console.WriteLine();
        Console.WriteLine("Waste = prevented power + overhealing.");
        Console.WriteLine("Applicable = requested power - waste.");
        Console.WriteLine("Restored = applicable power + signed rounding adjustment.");
        Console.WriteLine("Healing efficiency may exceed 100% due to upward rounding.");
        Console.WriteLine("Free recovery is excluded from all combat healing power calculations.");

        static void PrintRow(string source, decimal requested, decimal prevented, decimal overhealing,
            decimal rounding, decimal restored)
        {
            var waste = prevented + overhealing;
            var applicable = requested - waste;

            Console.WriteLine($"{source,-12} {requested,13:N2} {prevented,13:N2} {overhealing,13:N2} {waste,13:N2} {applicable,13:N2} {rounding,12:+0.00;-0.00;0.00} {restored,13:N0} {Pct(restored, requested),12}");
        }
    }

    #endregion

    #region Consumable Efficiency

    private static void PrintConsumableEfficiency(CombatSurvivalStats s)
    {
        PrintSection("COMBAT CONSUMABLE EFFICIENCY");

        Console.WriteLine($"Health uses={s.HealthUses}; repair uses={s.RepairUses}; resource uses={s.ResourceUses}");
        Console.WriteLine($"Repair restored={s.RepairRestored}; resource restored={s.ResourceRestored}");

        Console.WriteLine();
        Console.WriteLine(
            $"{"Type",-10} {"Uses",9} {"Requested",13} {"Restored",13} {"Waste",13} {"Prevented",13} {"Excess",13} {"Rounding",12} {"Efficiency%",12}");

        PrintRow("Health",
            s.HealthUses.Sum,
            s.HealthRequested.Sum,
            s.ConsumableHealing.Sum,
            s.HealthWaste.Sum,
            s.EffectPrevention.Sum,
            s.Overhealing.Sum,
            s.HealthRoundingAdjustment.Sum);

        PrintRow("Repair",
            s.RepairUses.Sum,
            s.RepairRestored.Sum + s.RepairWaste.Sum,
            s.RepairRestored.Sum,
            s.RepairWaste.Sum,
            0M,
            s.RepairWaste.Sum,
            0M);

        PrintRow("Resource",
            s.ResourceUses.Sum,
            s.ResourceRestored.Sum + s.ResourceWaste.Sum,
            s.ResourceRestored.Sum,
            s.ResourceWaste.Sum,
            0M,
            s.ResourceWaste.Sum,
            0M);

        Console.WriteLine();
        Console.WriteLine("Charge effectiveness:");

        Console.WriteLine(
            $"{"Type",-10} {"Uses/Run",12} {"Uses/Attempt",14} {"Power/Charge",14} {"Restored/Charge",16} {"Waste/Charge",14}");

        PrintChargeRow("Health", s.HealthUses.Sum, s.HealthRequested.Sum, s.ConsumableHealing.Sum, s.HealthWaste.Sum);
        PrintChargeRow("Repair", s.RepairUses.Sum, s.RepairRestored.Sum + s.RepairWaste.Sum, s.RepairRestored.Sum, s.RepairWaste.Sum);
        PrintChargeRow("Resource", s.ResourceUses.Sum, s.ResourceRestored.Sum + s.ResourceWaste.Sum, s.ResourceRestored.Sum, s.ResourceWaste.Sum);

        Console.WriteLine();
        Console.WriteLine($"Remaining health charges={s.EndHealthCharges}");
        Console.WriteLine($"Remaining repair charges={s.EndRepairCharges}");
        Console.WriteLine($"Remaining resource charges={s.EndResourceCharges}");

        Console.WriteLine();
        Console.WriteLine("Uses count consumed charges, not consumable items.");
        Console.WriteLine("Efficiency uses pooled restoration divided by pooled requested power.");
        Console.WriteLine("Repair and resource restoration do not currently use fractional healing modifiers.");
        Console.WriteLine("Charge effectiveness is conditional on actual charge consumption.");

        static void PrintRow(string type, decimal uses, decimal requested, decimal restored,
            decimal waste, decimal prevented, decimal excess, decimal rounding)
        {
            Console.WriteLine($"{type,-10} {uses,9:N0} {requested,13:N2} {restored,13:N0} {waste,13:N2} {prevented,13:N2} {excess,13:N2} {rounding,12:+0.00;-0.00;0.00} {Pct(restored, requested),12}");
        }

        void PrintChargeRow(string type, decimal uses, decimal requested, decimal restored, decimal waste)
        {
            Console.WriteLine($"{type,-10} {Ratio(uses, s.Count),12} {Ratio(uses, s.Attempts.Sum),14} {Ratio(requested, uses),14} {Ratio(restored, uses),16} {Ratio(waste, uses),14}");
        }
    }

    #endregion

    #region Equipment Endurance

    private static void PrintEquipmentEndurance(CombatSurvivalStats s)
    {
        PrintSection("EQUIPMENT ENDURANCE");

        Console.WriteLine($"Durability wear={s.Wear}");
        Console.WriteLine($"Wear per attempted encounter={Ratio(s.Wear.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"Wear per round={Ratio(s.Wear.Sum, s.Rounds.Sum)}");

        Console.WriteLine($"Consumable durability restoration={s.RepairRestored}");
        Console.WriteLine($"Free durability restoration={s.FreeDurability}");

        var totalRestored = s.RepairRestored.Sum + s.FreeDurability.Sum;

        Console.WriteLine($"Total durability restored={totalRestored:N0} aggregate");

        Console.WriteLine($"Repair coverage%={Pct(s.RepairRestored.Sum, s.Wear.Sum)}");
        Console.WriteLine($"Total durability recovery coverage%={Pct(totalRestored, s.Wear.Sum)}");

        Console.WriteLine($"Weapon breaks={s.WeaponBreaks}; armor breaks={s.ArmorBreaks}");
        Console.WriteLine($"Weapon breaks per sequence={Ratio(s.WeaponBreaks.Sum, s.Count)}");
        Console.WriteLine($"Armor breaks per sequence={Ratio(s.ArmorBreaks.Sum, s.Count)}");

        Console.WriteLine($"Weapon breaks per attempted encounter={Ratio(s.WeaponBreaks.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"Armor breaks per attempted encounter={Ratio(s.ArmorBreaks.Sum, s.Attempts.Sum)}");

        Console.WriteLine($"Weaponless actions={s.NoWeapon}");
        Console.WriteLine($"Weaponless actions per attempted encounter={Ratio(s.NoWeapon.Sum, s.Attempts.Sum)}");

        Console.WriteLine($"Ending weapon durability={s.EndWeaponDurability}");
        Console.WriteLine($"Ending total armor durability={s.EndArmorDurability}");

        Console.WriteLine();
        Console.WriteLine("Free durability recovery occurs between successful encounters under applicable recovery policies.");
        Console.WriteLine("Breakages can still occur during encounters under those policies.");
        Console.WriteLine("Breakage counts describe events, not necessarily distinct equipment instances.");
    }

    #endregion

    #region Player Activity

    private static void PrintPlayerActivity(CombatSurvivalStats s)
    {
        PrintSection("PLAYER ACTIVITY");

        Console.WriteLine($"Basic attacks={s.Attacks}; skills={s.Skills}; ultimates={s.Ultimates}");

        Console.WriteLine($"Unaffordable skill observations={s.Unaffordable}; inferior skills skipped={s.Skipped}");

        Console.WriteLine();
        Console.WriteLine("Activity per attempted encounter:");

        Console.WriteLine($"  Basic attacks={Ratio(s.Attacks.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"  Skills={Ratio(s.Skills.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"  Ultimates={Ratio(s.Ultimates.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"  Unaffordable observations={Ratio(s.Unaffordable.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"  Inferior skill skips={Ratio(s.Skipped.Sum, s.Attempts.Sum)}");

        Console.WriteLine();
        Console.WriteLine($"Basic attacks per defeated monster={Ratio(s.Attacks.Sum, s.DiagnosticMonstersKilled.Sum)}");
        Console.WriteLine($"Skills per defeated monster={Ratio(s.Skills.Sum, s.DiagnosticMonstersKilled.Sum)}");
        Console.WriteLine($"Ultimates per defeated monster={Ratio(s.Ultimates.Sum, s.DiagnosticMonstersKilled.Sum)}");

        Console.WriteLine($"Ultimate share of skill activations%={Pct(s.Ultimates.Sum, s.Skills.Sum)}");

        Console.WriteLine($"Resolved basic attack damage={s.BasicAttackResolvedDamage.Sum:N0}");
        Console.WriteLine($"Resolved damage per basic attack={Ratio(s.BasicAttackResolvedDamage.Sum, s.Attacks.Sum)}");

        Console.WriteLine($"Player attack results dodged={s.DodgedPlayerAttacks.Sum:N0}");

        Console.WriteLine();
        Console.WriteLine("Activity counts include failed terminal encounters.");
        Console.WriteLine("Ultimate activations are a subset of skill activations.");
        Console.WriteLine("Inferior skill skips are damage skill observations rejected in favor of a basic attack.");
    }

    #endregion

    #region Initiative

    private static void PrintInitiative(CombatSurvivalStats s)
    {
        PrintSection("INITIATIVE AND TURN ORDER");

        Console.WriteLine($"Observed initiative rounds={s.InitiativeRounds.Sum:N0}");
        Console.WriteLine($"Observed encounters={s.ObservedCombatEncounters.Sum:N0}");

        Console.WriteLine($"Player-first rounds={s.PlayerFirstRounds.Sum:N0}; rate%={Pct(s.PlayerFirstRounds.Sum, s.InitiativeRounds.Sum)}");
        Console.WriteLine($"Player-first encounters={s.PlayerFirstEncounters.Sum:N0}; rate%={Pct(s.PlayerFirstEncounters.Sum, s.ObservedCombatEncounters.Sum)}");

        Console.WriteLine($"Initiative ties={s.InitiativeTies.Sum:N0}");
        Console.WriteLine($"Initiative tie rate%={Pct(s.InitiativeTies.Sum, s.InitiativeRounds.Sum)}");

        Console.WriteLine($"Mean effective speed: player={Ratio(s.PlayerEffectiveSpeedTotal.Sum, s.PlayerEffectiveSpeedSamples.Sum)}; enemy={Ratio(s.MonsterEffectiveSpeedTotal.Sum, s.MonsterEffectiveSpeedSamples.Sum)}");

        Console.WriteLine($"Effective speed samples: player={s.PlayerEffectiveSpeedSamples.Sum:N0}; enemy={s.MonsterEffectiveSpeedSamples.Sum:N0}");

        Console.WriteLine();
        Console.WriteLine($"Executed enemy turns={s.ExecutedEnemyTurns.Sum:N0}");
        Console.WriteLine($"Enemy turns per observed encounter={Ratio(s.ExecutedEnemyTurns.Sum, s.ObservedCombatEncounters.Sum)}");

        Console.WriteLine($"Scheduled enemy turns skipped={s.ScheduledEnemyTurnsSkipped.Sum:N0}");
        Console.WriteLine($"Enemy actions prevented by defeat={s.EnemyActionsPreventedByDefeat.Sum:N0}");
        Console.WriteLine($"Combined prevented enemy turns={s.EnemyTurnsPreventedByDefeat.Sum:N0}");

        Console.WriteLine($"Monsters defeated before first action={s.MonstersDefeatedBeforeFirstAction.Sum:N0}");

        Console.WriteLine($"Defeated-before-action%={Pct(s.MonstersDefeatedBeforeFirstAction.Sum, s.DiagnosticMonstersKilled.Sum)}");

        Console.WriteLine();
        Console.WriteLine("Player-first encounter observations use the first scheduled round.");
        Console.WriteLine("Player-first rates include production player-wins-ties ordering.");
        Console.WriteLine("Effective speed averages use individual scheduled speed observations.");
        Console.WriteLine("Executed enemy turns can include turns where lethal DoT prevents an enemy action.");
    }

    #endregion

    #region Combat Effectiveness

    private static void PrintCombatEffectiveness(CombatSurvivalStats s)
    {
        PrintSection("COMBAT EFFECTIVENESS");

        Console.WriteLine($"Diagnostic monsters defeated={s.DiagnosticMonstersKilled.Sum:N0}");
        Console.WriteLine($"Mutually fatal encounters={s.MutualDefeats:N0}; share of fatal encounters%={Pct(s.MutualDefeats, s.Deaths)}");

        Console.WriteLine($"One-hit kills={s.OneHitKills.Sum:N0}; share%={Pct(s.OneHitKills.Sum, s.DiagnosticMonstersKilled.Sum)}");

        Console.WriteLine($"One-round victories={s.OneRoundVictories.Sum:N0}");
        Console.WriteLine($"One-round victories per attempted encounter%={Pct(s.OneRoundVictories.Sum, s.Attempts.Sum)}");
        Console.WriteLine($"One-round victories per successful encounter%={Pct(s.OneRoundVictories.Sum, s.Kills.Sum)}");

        Console.WriteLine($"Damage-free victories={s.DamageFreeVictories.Sum:N0}; share of successful encounters%={Pct(s.DamageFreeVictories.Sum, s.Kills.Sum)}");

        Console.WriteLine($"Direct-hit kills={s.DirectHitKills.Sum:N0}; DoT kills={s.DotKills.Sum:N0}");

        Console.WriteLine($"Direct-hit kill share%={Pct(s.DirectHitKills.Sum, s.DiagnosticMonstersKilled.Sum)}");
        Console.WriteLine($"DoT kill share%={Pct(s.DotKills.Sum, s.DiagnosticMonstersKilled.Sum)}");

        Console.WriteLine();
        Console.WriteLine("Enemy attack effectiveness:");

        Console.WriteLine($"  Attack attempts={s.EnemyAttackAttempts.Sum:N0}");
        Console.WriteLine($"  Attacks not dodged={s.EnemyAttacksLanded.Sum:N0}");
        Console.WriteLine($"  Dodged attacks={s.DodgedEnemyAttacks.Sum:N0}");

        Console.WriteLine($"  Hit rate%={Pct(s.EnemyAttacksLanded.Sum, s.EnemyAttackAttempts.Sum)}");
        Console.WriteLine($"  Dodge rate%={Pct(s.DodgedEnemyAttacks.Sum, s.EnemyAttackAttempts.Sum)}");

        Console.WriteLine($"  Attack attempts per encounter={Ratio(s.EnemyAttackAttempts.Sum, s.Attempts.Sum)}");

        Console.WriteLine();
        Console.WriteLine("One-hit kills use diagnostic-observed defeated monsters as their denominator.");
        Console.WriteLine("One-round victory rates are reported relative to both attempted and successful encounters.");
        Console.WriteLine("Damage-free victories require no actual HP loss, not merely full ending HP.");
        Console.WriteLine("An attack that was not dodged may still resolve to zero damage.");
    }

    #endregion

    #region Damage Composition

    private static void PrintDamageComposition(CombatSurvivalStats s)
    {
        PrintSection("OUTGOING DAMAGE COMPOSITION");

        var standard = s.DirectDamage.Sum - s.DirectElemental.Sum;
        var elemental = s.DirectElemental.Sum;
        var dot = s.OutgoingDot.Sum;

        var total = s.DirectDamage.Sum + dot;
        var totalElemental = elemental + dot;

        Console.WriteLine($"Direct resolved damage={s.DirectDamage}");
        Console.WriteLine($"Direct elemental damage={s.DirectElemental}");
        Console.WriteLine($"Outgoing DoT damage={s.OutgoingDot}");

        Console.WriteLine();
        Console.WriteLine($"Standard direct damage={standard:N0} aggregate");
        Console.WriteLine($"Elemental direct damage={elemental:N0} aggregate");
        Console.WriteLine($"Elemental DoT damage={dot:N0} aggregate");

        Console.WriteLine($"Total resolved outgoing damage={total:N0}");
        Console.WriteLine($"Total elemental damage including DoT={totalElemental:N0}");

        Console.WriteLine($"Standard damage share%={Pct(standard, total)}");
        Console.WriteLine($"Total elemental damage share%={Pct(totalElemental, total)}");
        Console.WriteLine($"DoT share%={Pct(dot, total)}");

        Console.WriteLine($"Resolved damage per attempted encounter={Ratio(total, s.Attempts.Sum)}");
        Console.WriteLine($"Resolved damage per defeated monster={Ratio(total, s.DiagnosticMonstersKilled.Sum)}");

        Console.WriteLine();
        Console.WriteLine("INCOMING DAMAGE COMPOSITION");

        var directHPDamage = s.ActualPlayerHPDamage.Sum - s.IncomingDoT.ActualHealthRemoved;
        var dotHPDamage = s.IncomingDoT.ActualHealthRemoved;

        Console.WriteLine($"Actual incoming direct HP damage={directHPDamage:N0}");
        Console.WriteLine($"Actual incoming DoT HP damage={dotHPDamage:N0}");
        Console.WriteLine($"Total actual incoming HP damage={s.ActualPlayerHPDamage.Sum:N0}");

        Console.WriteLine($"Direct HP damage share%={Pct(directHPDamage, s.ActualPlayerHPDamage.Sum)}");
        Console.WriteLine($"DoT HP damage share%={Pct(dotHPDamage, s.ActualPlayerHPDamage.Sum)}");

        Console.WriteLine($"Actual incoming HP damage per encounter={Ratio(s.ActualPlayerHPDamage.Sum, s.Attempts.Sum)}");

        Console.WriteLine($"Actual direct HP damage per enemy attack={Ratio(directHPDamage, s.EnemyAttackAttempts.Sum)}");
        Console.WriteLine($"Actual direct HP damage per landed enemy attack={Ratio(directHPDamage, s.EnemyAttacksLanded.Sum)}");

        Console.WriteLine();
        Console.WriteLine("Outgoing damage represents resolved damage and may include overkill.");
        Console.WriteLine("Incoming actual HP damage excludes overkill.");
        Console.WriteLine("Incoming resolved DoT and actual DoT HP removal are distinct measurements.");
    }

    #endregion

    #region Damage Over Time

    private static void PrintDoTStatistics(string heading, DoTCombatStats s)
    {
        PrintSection(heading);

        Console.WriteLine($"Ticks={s.Ticks:N0}; damaging={s.DamagingTicks:N0}; zero-damage={s.ZeroDamageTicks:N0}");

        Console.WriteLine($"Lethal ticks={s.LethalTicks:N0}; boss phase transitions={s.BossPhaseTransitions:N0}");

        if (s.Ticks == 0)
        {
            Console.WriteLine("No DoT observations.");
            return;
        }

        Console.WriteLine();
        Console.WriteLine("Damage accounting:");

        Console.WriteLine($"  Raw damage={s.RawDamage:N2}");
        Console.WriteLine($"  Damage prevented={s.DamagePrevented:N2}");
        Console.WriteLine($"  Damage amplified={s.DamageAmplified:N2}");
        Console.WriteLine($"  Mitigated damage={s.MitigatedDamage:N2}");
        Console.WriteLine($"  Signed rounding adjustment={s.RoundingAdjustment:+0.00;-0.00;0.00}");
        Console.WriteLine($"  Final resolved damage={s.FinalDamage:N0}");

        Console.WriteLine();
        Console.WriteLine("Health accounting:");

        Console.WriteLine($"  Health-accounted ticks={s.HealthAccountedTicks:N0}");
        Console.WriteLine($"  Health-accounted damage={s.HealthAccountedDamage:N0}");
        Console.WriteLine($"  Actual HP removed={s.ActualHealthRemoved:N0}");
        Console.WriteLine($"  Overkill={s.Overkill:N0}");

        Console.WriteLine($"  Accounting coverage%={Pct(s.HealthAccountedTicks, s.Ticks)}");
        Console.WriteLine($"  Overkill%={Pct(s.Overkill, s.HealthAccountedDamage)}");

        Console.WriteLine();
        Console.WriteLine("Tick effectiveness:");

        Console.WriteLine($"  Raw damage per tick={Ratio(s.RawDamage, s.Ticks)}");
        Console.WriteLine($"  Mitigated damage per tick={Ratio(s.MitigatedDamage, s.Ticks)}");
        Console.WriteLine($"  Final damage per tick={Ratio(s.FinalDamage, s.Ticks)}");
        Console.WriteLine($"  Final damage per damaging tick={Ratio(s.FinalDamage, s.DamagingTicks)}");
        Console.WriteLine($"  Actual HP removed per health-accounted tick={Ratio(s.ActualHealthRemoved, s.HealthAccountedTicks)}");

        Console.WriteLine($"  Prevention%={Pct(s.DamagePrevented, s.RawDamage)}");
        Console.WriteLine($"  Amplification%={Pct(s.DamageAmplified, s.RawDamage)}");

        Console.WriteLine($"  Zero-damage tick%={Pct(s.ZeroDamageTicks, s.Ticks)}");
        Console.WriteLine($"  Lethal tick%={Pct(s.LethalTicks, s.Ticks)}");

        Console.WriteLine();
        Console.WriteLine("Elemental distribution:");

        Console.WriteLine($"  {"Element",-14} {"Ticks",12} {"Damage",14} {"Kills",10} {"Damage/Tick",14} {"DamageShare%",14}");

        foreach (var element in Enum.GetValues<ElementType>())
        {
            var ticks = s.TicksByElement.GetValueOrDefault(element);
            var damage = s.DamageByElement.GetValueOrDefault(element);
            var kills = s.KillsByElement.GetValueOrDefault(element);

            if (ticks == 0 && damage == 0 && kills == 0)
                continue;

            Console.WriteLine($"  {element,-14} {ticks,12:N0} {damage,14:N2} {kills,10:N0} {Ratio(damage, ticks),14} {Pct(damage, s.FinalDamage),14}");
        }

        Console.WriteLine();
        Console.WriteLine("Intermediate boss phase transitions are not lethal ticks.");
        Console.WriteLine("Overkill and actual HP removed use health-accounted damage.");
    }

    #endregion

    #region Enemy Activity

    private static void PrintEnemyActivity(CombatSurvivalStats s)
    {
        PrintSection("ENEMY CHARACTERISTICS AND ACTIVITY");

        Console.WriteLine($"Enemy opening HP per encounter={s.EnemyOpeningHP}");
        Console.WriteLine($"Enemy opening attack per encounter={s.EnemyOpeningAttack}");

        Console.WriteLine($"Enemy healing per sequence={s.EnemyHealing}");
        Console.WriteLine($"Maximum actual enemy action HP loss per sequence={s.MaximumEnemyActionLoss}");

        Console.WriteLine("Enemy actions: " + FormatDistribution(s.EnemyActions));
        Console.WriteLine("Enemy behaviors: " + FormatDistribution(s.EnemyBehaviors));

        Console.WriteLine();
        Console.WriteLine("Enemy direct damage:");

        Console.WriteLine($"  Raw incoming={s.EnemyRawIncoming}");
        Console.WriteLine($"  Resolved incoming={s.EnemyResolvedIncoming}");
        Console.WriteLine($"  Actual HP removed={s.EnemyActualIncoming}");
        Console.WriteLine($"  Overkill={s.EnemyIncomingOverkill}");

        Console.WriteLine($"  Mean resolved damage per attack={Ratio(s.EnemyResolvedIncoming.Sum, s.EnemyAttackAttempts.Sum)}");
        Console.WriteLine($"  Mean resolved damage per landed attack={Ratio(s.EnemyResolvedIncoming.Sum, s.EnemyAttacksLanded.Sum)}");
        Console.WriteLine($"  Direct overkill%={Pct(s.EnemyIncomingOverkill.Sum, s.EnemyResolvedIncoming.Sum)}");
    }

    #endregion

    #region Enemy Support

    private static void PrintEnemySupport(CombatSurvivalStats s)
    {
        PrintSection("ENEMY SUPPORT EFFECTIVENESS");

        Console.WriteLine($"Support activations={s.EnemySupportActivations}");
        Console.WriteLine($"Healing/buff/debuff activations={s.EnemyHealingActions} | {s.EnemyBuffActions} | {s.EnemyDebuffActions}");

        Console.WriteLine($"Healing/buff/debuff targets={s.EnemyHealingTargets} | {s.EnemyBuffTargets} | {s.EnemyDebuffTargets}");

        Console.WriteLine();
        Console.WriteLine("Enemy healing:");

        Console.WriteLine($"  Requested healing={s.EnemyHealingRequested}");
        Console.WriteLine($"  Prevented healing={s.EnemyHealingPrevented}");
        Console.WriteLine($"  Overhealing={s.EnemyOverhealing}");
        Console.WriteLine($"  Signed rounding={s.EnemyHealingRoundingAdjustment}");
        Console.WriteLine($"  Actual healing={s.EnemyHealing}");

        var healingWaste = s.EnemyHealingPrevented.Sum + s.EnemyOverhealing.Sum;

        Console.WriteLine($"  Healing efficiency%={Pct(s.EnemyHealing.Sum, s.EnemyHealingRequested.Sum)}");
        Console.WriteLine($"  Healing waste%={Pct(healingWaste, s.EnemyHealingRequested.Sum)}");

        Console.WriteLine($"  Healing per activation={Ratio(s.EnemyHealing.Sum, s.EnemyHealingActions.Sum)}");
        Console.WriteLine($"  Healing per target={Ratio(s.EnemyHealing.Sum, s.EnemyHealingTargets.Sum)}");

        PrintModifierStatistics("Enemy buffs",
            s.EnemyBuffRequested.Sum,
            s.EnemyBuffApplicable.Sum,
            s.EnemyBuffApplied.Sum);

        PrintModifierStatistics("Enemy debuffs",
            s.EnemyDebuffRequested.Sum,
            s.EnemyDebuffApplicable.Sum,
            s.EnemyDebuffApplied.Sum);

        Console.WriteLine($"Modifier duration={s.EnemyModifierDuration}");

        Console.WriteLine($"Mean modifier duration per target={Ratio(s.EnemyModifierDuration.Sum, s.EnemyBuffTargets.Sum + s.EnemyDebuffTargets.Sum)}");

        Console.WriteLine("Support skills: " + FormatDistribution(s.EnemySupportSkills));
        Console.WriteLine("Support types: " + FormatDistribution(s.EnemySupportTypes));

        Console.WriteLine("Buff targets by stat: " + FormatDistribution(s.EnemyBuffTargetsByStat));
        Console.WriteLine("Debuff targets by stat: " + FormatDistribution(s.EnemyDebuffTargetsByStat));

        Console.WriteLine();
        Console.WriteLine("Support activations are independent of attack attempts.");
        Console.WriteLine("Support followed by a basic attack contributes to both categories.");
    }

    private static void PrintModifierStatistics(string heading, decimal requested, decimal applicable, decimal applied)
    {
        Console.WriteLine();
        Console.WriteLine($"{heading} (aggregate):");

        Console.WriteLine($"  Requested={requested:N2}; applicable={applicable:N2}; applied={applied:N2}");
        Console.WriteLine($"  Inapplicable={requested - applicable:N2}; unrealized={applicable - applied:N2}");

        Console.WriteLine($"  Applicability%={Pct(applicable, requested)}");
        Console.WriteLine($"  Application efficiency%={Pct(applied, applicable)}");
        Console.WriteLine($"  Overall application%={Pct(applied, requested)}");
    }

    #endregion

    #region Death Attribution

    private static void PrintDeathAttribution(CombatSurvivalStats s)
    {
        PrintSection("PLAYER DEATH ATTRIBUTION");

        var deaths = s.Outcomes.GetValueOrDefault(SurvivalOutcome.Death);

        Console.WriteLine($"Total deaths={deaths:N0}");
        Console.WriteLine($"First-monster deaths={s.FirstMonsterDeaths:N0}");
        Console.WriteLine($"Deaths before first action in terminal encounter={s.EarlyDeaths:N0}");

        Console.WriteLine($"Early-death share of deaths%={Pct(s.EarlyDeaths, deaths)}");

        Console.WriteLine($"Deaths with remaining health charges={s.DeathsWithHealing:N0}");
        Console.WriteLine($"Deaths without remaining health charges={deaths - s.DeathsWithHealing:N0}");

        Console.WriteLine($"Deaths with remaining healing supply%={Pct(s.DeathsWithHealing, deaths)}");

        Console.WriteLine();
        Console.WriteLine($"Attributed deaths={s.AttributedPlayerDeaths.Sum:N0}");
        Console.WriteLine($"Unattributed deaths={s.UnattributedPlayerDeaths.Sum:N0}");

        Console.WriteLine($"Attribution coverage%={Pct(s.AttributedPlayerDeaths.Sum, deaths)}");

        Console.WriteLine($"Attributed direct deaths={s.DirectPlayerDeaths.Sum:N0}");
        Console.WriteLine($"Attributed DoT deaths={s.DoTPlayerDeaths.Sum:N0}");
        Console.WriteLine($"Posthumous DoT deaths={s.PosthumousDoTPlayerDeaths.Sum:N0}");

        Console.WriteLine($"DoT share of attributed deaths%={Pct(s.DoTPlayerDeaths.Sum, s.AttributedPlayerDeaths.Sum)}");
        Console.WriteLine($"Posthumous share of attributed DoT deaths%={Pct(s.PosthumousDoTPlayerDeaths.Sum, s.DoTPlayerDeaths.Sum)}");

        Console.WriteLine();
        Console.WriteLine("Death sources: " + FormatDistribution(s.DeathSources));
        Console.WriteLine("Death causes: " + FormatDistribution(s.DeathCauses));
        Console.WriteLine("Deaths by enemy behavior: " + FormatDistribution(s.DeathsByBehavior));
        Console.WriteLine("DoT deaths by element: " + FormatDistribution(s.DoTDeathsByElement));

        Console.WriteLine("Boss death phases: " + Format(s.BossDeathPhases));

        Console.WriteLine();
        Console.WriteLine("Unattributed incoming DoT:");

        Console.WriteLine($"  Ticks={s.UnattributedDoTTicks.Sum:N0}");
        Console.WriteLine($"  Resolved damage={s.UnattributedDoTDamage.Sum:N0}");
        Console.WriteLine($"  Actual HP removed={s.UnattributedDoTHPDamage.Sum:N0}");

        Console.WriteLine();
        Console.WriteLine("Direct and DoT death categories describe attributed deaths.");
        Console.WriteLine("Posthumous deaths are a subset of attributed DoT deaths.");
        Console.WriteLine("Posthumous means the original effect caster was defeated before its effect caused the player death.");
        Console.WriteLine("Remaining healing supplies do not establish that healing could have prevented the death.");
        Console.WriteLine("Stalls, timeouts and kill-cap completions are excluded from death classifications.");
    }

    #endregion

    #region Strategy Statistics

    private static void PrintStrategyStatistics(CombatSurvivalStats s)
    {
        PrintSection("MONSTER STRATEGY EFFECTIVENESS");

        if (s.StrategyStats.Count == 0)
        {
            Console.WriteLine("No strategy observations.");
            return;
        }

        foreach (var (key, stats) in s.StrategyStats.OrderBy(x => x.Key.Threat).ThenBy(x => x.Key.Behavior))
        {
            Console.WriteLine();
            Console.WriteLine($"  {key.Behavior} / {key.Threat}");

            PrintStrategyExposure(stats);
            PrintStrategyCombat(stats);
            PrintStrategyDoT(stats);

            if (stats.SupportSkillsUsed > 0)
                PrintStrategySupport(stats);
        }

        Console.WriteLine();
        Console.WriteLine("Strategy exposure counts enemies actually encountered.");
        Console.WriteLine("Fatal encounter presence and attributed player deaths are distinct measurements.");
        Console.WriteLine("Ratios use pooled observations across independent survival sequences.");
        Console.WriteLine("Comparisons remain descriptive and may reflect differences in enemy templates and survival duration.");
    }

    private static void PrintStrategyExposure(MonsterStrategyStats stats)
    {
        Console.WriteLine("    Exposure:");

        Console.WriteLine($"      Encounters={stats.EncountersPresent:N0}; monsters={stats.MonstersEncountered:N0}");
        Console.WriteLine($"      Defeated={stats.MonstersDefeated:N0}; survived={stats.MonstersSurvived:N0}");

        Console.WriteLine($"      Defeat%={Pct(stats.MonstersDefeated, stats.MonstersEncountered)}");

        Console.WriteLine($"      Fatal encounters={stats.FatalEncountersPresent:N0}; fatal encounter%={Pct(stats.FatalEncountersPresent, stats.EncountersPresent)}");

        Console.WriteLine($"      Player deaths caused={stats.PlayerDeathsCaused:N0}");
        Console.WriteLine($"      Player deaths per 100 exposed monsters={Pct(stats.PlayerDeathsCaused, stats.MonstersEncountered)}");

        Console.WriteLine($"      Direct/DoT/posthumous deaths={stats.DirectPlayerKills}/{stats.DoTPlayerKills}/{stats.PosthumousDoTPlayerKills}");

        Console.WriteLine($"      Defeated before first action={stats.MonstersDefeatedBeforeFirstAction:N0}");
    }

    private static void PrintStrategyCombat(MonsterStrategyStats stats)
    {
        Console.WriteLine();
        Console.WriteLine("    Combat effectiveness:");

        Console.WriteLine($"      Turns started={stats.TurnsStarted:N0}; actions executed={stats.ActionsExecuted:N0}");

        Console.WriteLine($"      Attack attempts={stats.AttackAttempts:N0}; landed={stats.AttacksLanded:N0}; dodged={stats.AttacksDodged:N0}");

        Console.WriteLine($"      Hit%={Pct(stats.AttacksLanded, stats.AttackAttempts)}");

        Console.WriteLine($"      Basic/damage skill/ultimate/signature={stats.BasicAttacks}/{stats.DamageSkillsUsed}/{stats.UltimateSkillsUsed}/{stats.BossSkillsUsed}");

        Console.WriteLine($"      Standard damage={stats.StandardDamageDealt:N0}");
        Console.WriteLine($"      Elemental damage={stats.ElementalDamageDealt:N0}");
        Console.WriteLine($"      DoT damage={stats.DoTDamageDealt:N0}");

        var directResolved = (decimal)stats.StandardDamageDealt + stats.ElementalDamageDealt;
        var totalResolved = directResolved + stats.DoTDamageDealt;
        var directHPDamage = stats.ActualPlayerHPDamage - stats.ActualDoTHPDamage;

        Console.WriteLine($"      Total resolved damage={totalResolved:N0}");
        Console.WriteLine($"      Actual player HP removed={stats.ActualPlayerHPDamage:N0}");

        Console.WriteLine($"      Actual direct HP damage={directHPDamage:N0}");
        Console.WriteLine($"      Actual DoT HP damage={stats.ActualDoTHPDamage:N0}");

        Console.WriteLine($"      Resolved damage per monster={Ratio(totalResolved, stats.MonstersEncountered)}");
        Console.WriteLine($"      Actual HP removed per monster={Ratio(stats.ActualPlayerHPDamage, stats.MonstersEncountered)}");

        Console.WriteLine($"      Resolved direct damage per attack={Ratio(directResolved, stats.AttackAttempts)}");
        Console.WriteLine($"      Actual direct HP removed per attack={Ratio(directHPDamage, stats.AttackAttempts)}");
    }

    private static void PrintStrategyDoT(MonsterStrategyStats stats)
    {
        if (stats.DoTTicks == 0)
            return;

        Console.WriteLine();
        Console.WriteLine("    Damage over time:");

        Console.WriteLine($"      Ticks={stats.DoTTicks:N0}; damaging={stats.DamagingDoTTicks:N0}; posthumous={stats.PosthumousDoTTicks:N0}");

        Console.WriteLine($"      Raw damage={stats.RawDoTDamage:N2}");
        Console.WriteLine($"      Prevented={stats.DoTDamagePrevented:N2}; amplified={stats.DoTDamageAmplified:N2}");

        var mitigated = stats.RawDoTDamage - stats.DoTDamagePrevented + stats.DoTDamageAmplified;

        Console.WriteLine($"      Mitigated={mitigated:N2}; rounding={stats.DoTRoundingAdjustment:+0.00;-0.00;0.00}");

        Console.WriteLine($"      Final damage={stats.DoTDamageDealt:N0}");
        Console.WriteLine($"      Actual HP removed={stats.ActualDoTHPDamage:N0}");

        Console.WriteLine($"      Final damage per tick={Ratio(stats.DoTDamageDealt, stats.DoTTicks)}");
        Console.WriteLine($"      DoT share of actual HP damage%={Pct(stats.ActualDoTHPDamage, stats.ActualPlayerHPDamage)}");

        Console.WriteLine($"      Posthumous DoT damage={stats.PosthumousDoTDamage:N0}");
        Console.WriteLine($"      Posthumous DoT share%={Pct(stats.PosthumousDoTDamage, stats.DoTDamageDealt)}");

        Console.WriteLine($"      Lethal DoT ticks attributed to strategy={stats.DoTPlayerKills:N0}");
    }

    private static void PrintStrategySupport(MonsterStrategyStats stats)
    {
        Console.WriteLine();
        Console.WriteLine("    Support effectiveness:");

        Console.WriteLine($"      Activations={stats.SupportSkillsUsed:N0}");
        Console.WriteLine($"      Heal/buff/debuff activations={stats.HealingSkillsUsed}/{stats.BuffSkillsUsed}/{stats.DebuffSkillsUsed}");

        Console.WriteLine($"      Heal/buff/debuff targets={stats.HealingTargets}/{stats.BuffTargets}/{stats.DebuffTargets}");
        Console.WriteLine($"      Self/ally/enemy targets={stats.SelfSupportTargets}/{stats.AllySupportTargets}/{stats.EnemySupportTargets}");

        Console.WriteLine($"      Healing requested={stats.HealingRequested:N2}");
        Console.WriteLine($"      Healing prevented={stats.HealingPrevented:N2}; overhealing={stats.HealingOverhealing:N2}");

        Console.WriteLine($"      Healing rounding={stats.HealingRoundingAdjustment:+0.00;-0.00;0.00}; actual restored={stats.HealingRestored:N0}");

        Console.WriteLine($"      Healing efficiency%={Pct(stats.HealingRestored, stats.HealingRequested)}");

        Console.WriteLine($"      Self healing={stats.SelfHealingRestored:N0}; ally healing={stats.AllyHealingRestored:N0}");

        Console.WriteLine($"      Buff requested/applicable/applied={stats.BuffPowerRequested:N2}/{stats.BuffPowerApplicable:N2}/{stats.BuffPowerApplied:N2}");

        Console.WriteLine($"      Buff applicability%={Pct(stats.BuffPowerApplicable, stats.BuffPowerRequested)}");
        Console.WriteLine($"      Buff application efficiency%={Pct(stats.BuffPowerApplied, stats.BuffPowerApplicable)}");
        Console.WriteLine($"      Buff overall application%={Pct(stats.BuffPowerApplied, stats.BuffPowerRequested)}");

        Console.WriteLine($"      Debuff requested/applicable/applied={stats.DebuffPowerRequested:N2}/{stats.DebuffPowerApplicable:N2}/{stats.DebuffPowerApplied:N2}");

        Console.WriteLine($"      Debuff applicability%={Pct(stats.DebuffPowerApplicable, stats.DebuffPowerRequested)}");
        Console.WriteLine($"      Debuff application efficiency%={Pct(stats.DebuffPowerApplied, stats.DebuffPowerApplicable)}");
        Console.WriteLine($"      Debuff overall application%={Pct(stats.DebuffPowerApplied, stats.DebuffPowerRequested)}");

        Console.WriteLine($"      Mean modifier duration={Ratio(stats.SupportModifierDurationTotal, (decimal)stats.BuffTargets + stats.DebuffTargets)}");

        Console.WriteLine("      Buff targets by stat: " + FormatDistribution(stats.BuffTargetsByStat));
        Console.WriteLine("      Debuff targets by stat: " + FormatDistribution(stats.DebuffTargetsByStat));

        Console.WriteLine("      Applied buff power by stat: " + FormatDistribution(stats.BuffPowerByStat));
        Console.WriteLine("      Applied debuff power by stat: " + FormatDistribution(stats.DebuffPowerByStat));
    }

    #endregion

    #region Recovery Policy Comparisons

    public static void PrintComparisons(Dictionary<SurvivalRecoveryPolicy, CombatSurvivalStats> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        PrintSection("RECOVERY POLICY COMPARISONS");

        PrintDifference("Durability penalty",
            SurvivalRecoveryPolicy.PureCombat,
            SurvivalRecoveryPolicy.WearAndTear);

        PrintDifference("Limited supply benefit",
            SurvivalRecoveryPolicy.LimitedSupplies,
            SurvivalRecoveryPolicy.WearAndTear);

        PrintDifference("Stocked supply benefit",
            SurvivalRecoveryPolicy.StockedSupplies,
            SurvivalRecoveryPolicy.WearAndTear);

        PrintDifference("Additional stocked supply benefit",
            SurvivalRecoveryPolicy.StockedSupplies,
            SurvivalRecoveryPolicy.LimitedSupplies);

        PrintDifference("Free health recovery benefit",
            SurvivalRecoveryPolicy.FullRecovery,
            SurvivalRecoveryPolicy.PureCombat);

        PrintDifference("Combined free recovery benefit",
            SurvivalRecoveryPolicy.FullRecovery,
            SurvivalRecoveryPolicy.WearAndTear);

        Console.WriteLine();
        Console.WriteLine("Differences compare independently sampled recovery configurations.");
        Console.WriteLine("Positive differences favor the first listed recovery policy.");
        Console.WriteLine("Mean kill differences are based on capped observations.");
        Console.WriteLine("Relative differences are unavailable when the reference mean is zero.");

        void PrintDifference(string name, SurvivalRecoveryPolicy a, SurvivalRecoveryPolicy b)
        {
            if (!rows.TryGetValue(a, out var x) || !rows.TryGetValue(b, out var y))
                return;

            if (x.Count == 0 || y.Count == 0)
                return;

            var difference = x.Kills.Mean - y.Kills.Mean;

            Console.WriteLine();
            Console.WriteLine($"  {name}: {a} minus {b}");

            Console.WriteLine($"    Samples={x.Count:N0}/{y.Count:N0}");
            Console.WriteLine($"    Mean kills={x.Kills.Mean:F2}/{y.Kills.Mean:F2}");

            Console.WriteLine($"    Mean kill difference={difference:+0.00;-0.00;0.00}");
            Console.WriteLine($"    Relative mean kill difference%={Pct(difference, y.Kills.Mean)}");

            PrintRateDifference("Kill-cap completion",
                x.Outcomes.GetValueOrDefault(SurvivalOutcome.KillLimit), x.Count,
                y.Outcomes.GetValueOrDefault(SurvivalOutcome.KillLimit), y.Count);

            PrintRateDifference("Death",
                x.Outcomes.GetValueOrDefault(SurvivalOutcome.Death), x.Count,
                y.Outcomes.GetValueOrDefault(SurvivalOutcome.Death), y.Count);

            PrintRateDifference("First-monster death",
                x.FirstMonsterDeaths, x.Count,
                y.FirstMonsterDeaths, y.Count);

            PrintRatioDifference("HP lost per encounter",
                x.HealthLost.Sum, x.Attempts.Sum,
                y.HealthLost.Sum, y.Attempts.Sum);

            PrintRatioDifference("Durability wear per encounter",
                x.Wear.Sum, x.Attempts.Sum,
                y.Wear.Sum, y.Attempts.Sum);

            PrintRatioDifference("Weapon breaks per encounter",
                x.WeaponBreaks.Sum, x.Attempts.Sum,
                y.WeaponBreaks.Sum, y.Attempts.Sum);

            PrintRatioDifference("Armor breaks per encounter",
                x.ArmorBreaks.Sum, x.Attempts.Sum,
                y.ArmorBreaks.Sum, y.Attempts.Sum);
        }
    }

    private static void PrintRateDifference(string label, decimal numeratorA, decimal denominatorA,
        decimal numeratorB, decimal denominatorB)
    {
        if (denominatorA == 0M || denominatorB == 0M)
        {
            Console.WriteLine($"    {label} rate difference=-");
            return;
        }

        var rateA = PercentageValue(numeratorA, denominatorA);
        var rateB = PercentageValue(numeratorB, denominatorB);

        Console.WriteLine($"    {label} rate={rateA:F2}%/{rateB:F2}%; difference={rateA - rateB:+0.00;-0.00;0.00} percentage points");
    }

    private static void PrintRatioDifference(string label, decimal numeratorA, decimal denominatorA,
        decimal numeratorB, decimal denominatorB)
    {
        if (denominatorA == 0M || denominatorB == 0M)
        {
            Console.WriteLine($"    {label} difference=-");
            return;
        }

        var ratioA = numeratorA / denominatorA;
        var ratioB = numeratorB / denominatorB;

        Console.WriteLine($"    {label}={ratioA:F2}/{ratioB:F2}; difference={ratioA - ratioB:+0.00;-0.00;0.00}");
    }

    #endregion

    #region Level Comparisons

    public static void PrintLevelComparisons(
        Dictionary<(string Archetype, GearProfile Gear, CombatPolicy Policy, ThreatLevel Threat, SurvivalRecoveryPolicy Recovery), decimal> means)
    {
        ArgumentNullException.ThrowIfNull(means);

        PrintSection("LEVEL COMPARISONS — DESCRIPTIVE CAPPED MEAN DIFFERENCES");

        foreach (var (key, mean) in means.OrderBy(x => x.Key))
        {
            var (archetype, gear, policy, threat, recovery) = key;

            var label = $"{archetype}/{gear}/{policy}/{threat}/{recovery}";

            if (policy == CombatPolicy.Skills &&
                means.TryGetValue((archetype, gear, CombatPolicy.Basic, threat, recovery), out var basic))
            {
                PrintMeanDifference(label, "Skills minus Basic", mean, basic);
            }

            if (policy == CombatPolicy.Basic &&
                means.TryGetValue((archetype, gear, CombatPolicy.BasicOnly, threat, recovery), out var basicOnly))
            {
                PrintMeanDifference(label, "Basic minus BasicOnly", mean, basicOnly);
            }

            if (policy == CombatPolicy.Skills &&
                means.TryGetValue((archetype, gear, CombatPolicy.BasicOnly, threat, recovery), out var skillsBasicOnly))
            {
                PrintMeanDifference(label, "Skills minus BasicOnly", mean, skillsBasicOnly);
            }

            if (gear == GearProfile.FullProgression &&
                means.TryGetValue((archetype, GearProfile.Scheduled, policy, threat, recovery), out var scheduled))
            {
                PrintMeanDifference(label, "FullProgression minus Scheduled", mean, scheduled);
            }

            if (gear == GearProfile.Scheduled &&
                means.TryGetValue((archetype, GearProfile.Lagged, policy, threat, recovery), out var lagged))
            {
                PrintMeanDifference(label, "Scheduled minus Lagged", mean, lagged);
            }

            if (gear == GearProfile.FullProgression &&
                means.TryGetValue((archetype, GearProfile.Lagged, policy, threat, recovery), out var fullLagged))
            {
                PrintMeanDifference(label, "FullProgression minus Lagged", mean, fullLagged);
            }
        }

        Console.WriteLine();
        Console.WriteLine("Positive differences favor the first listed configuration.");
        Console.WriteLine("Differences use capped mean kills, not uncapped survival estimates.");
        Console.WriteLine("Comparisons are descriptive and independently sampled.");
    }

    private static void PrintMeanDifference(string label, string comparison, decimal mean, decimal reference)
    {
        var difference = mean - reference;

        Console.WriteLine($"  {label} | {comparison}: {difference:+0.00;-0.00;0.00} kills; means={mean:F2}/{reference:F2}; relative difference%={Pct(difference, reference)}");
    }

    #endregion

    #region Formatting Helpers

    private static void PrintSection(string heading)
    {
        Console.WriteLine();
        Console.WriteLine(heading);
        Console.WriteLine(new string('-', 74));
    }

    #endregion
}