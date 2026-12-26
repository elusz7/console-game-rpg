using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Reporting;

public static class EncounterDifficultyReporter
{
    #region Header and Configuration

    public static void PrintHeader(int iterations, int maximumLevel, int seed, AdventureMode mode, int cap, bool synthetic, bool allGear, bool sharedWorld = false)
    {
        Console.WriteLine("================ ENCOUNTER DIFFICULTY DIAGNOSTIC ================");
        Console.WriteLine($"Mode={mode}; levels=1-{maximumLevel}; {(sharedWorld ? "common-seeded" : "independent")} floors per configuration={iterations}; selection seed={seed}; cap per threat/size/floor={(cap == 0 ? "all" : cap.ToString())}; synthetic={synthetic}; all gear profiles={allGear}");
        
        Console.WriteLine();
        Console.WriteLine("SIMULATION SCOPE");
        Console.WriteLine("Production floor generation, combat, enemy strategies, skills, equipment wear, rune effects and DoT.");
        Console.WriteLine("Boss rooms excluded.");
        Console.WriteLine("Fresh independent player per encounter.");
        Console.WriteLine("No loot, shopping, navigation, persistence or ongoing campaign economy.");
        Console.WriteLine("Synthetic groups use separately generated floors.");

        Console.WriteLine();
        Console.WriteLine("PLAYER PREPARATION");
        Console.WriteLine("Limited supplies: one highest-tier item per consumable type.");
        Console.WriteLine("Stocked supplies: three items per consumable type.");
        Console.WriteLine("None: no consumable supplies.");
        Console.WriteLine("Depleted: 60% starting HP and equipment durability capped at 20.");
        Console.WriteLine("Resource starts full in both starting conditions.");
        Console.WriteLine("FullProgression is a theoretical runed and enchanted loadout, not an acquisition claim.");

        Console.WriteLine();
        Console.WriteLine("MEASUREMENT CONVENTIONS");
        Console.WriteLine("Triples = min/mean/max; '-' indicates no applicable observations.");
        Console.WriteLine("Percentiles use the nearest-rank method.");
        Console.WriteLine("Combat calculations preserve decimal precision until final damage or restoration is applied.");
        Console.WriteLine("Resolved damage may include overkill; actual HP damage excludes overkill.");
        Console.WriteLine("Minimum HP is observed at enemy action boundaries and round completion.");
        Console.WriteLine("Round health loss measures net HP change, not necessarily total damage received.");
        Console.WriteLine("Healing records requested power, effect prevention, overhealing, signed rounding and actual restoration.");
        Console.WriteLine("Rounding adjustments are recorded separately from wasted healing power.");
        Console.WriteLine("DoT tracks raw damage, mitigation, amplification, signed rounding, resolved damage and actual HP removal.");

        Console.WriteLine();
        Console.WriteLine("COMBAT OBSERVATIONS");
        Console.WriteLine("Enemy attack categories classify returned strategy attack results.");
        Console.WriteLine("Suppressed or unreturned attack results are not counted separately.");
        Console.WriteLine("Support activations are recorded independently from returned attack results.");
        Console.WriteLine("Combat observations use scheduled turn snapshots.");
        Console.WriteLine("Player-first observations include production player-wins-ties ordering.");
        Console.WriteLine("Mean player speed samples once per scheduled round.");
        Console.WriteLine("Mean monster speed samples once per scheduled monster turn.");
        Console.WriteLine("One-hit kills are direct player actions killing a full-HP target.");
        Console.WriteLine("Damage-free victories require no actual HP loss, even if later healing restores HP.");
        Console.WriteLine("Death attribution distinguishes direct attacks, DoT and posthumous DoT.");

        Console.WriteLine();
        Console.WriteLine("SAMPLING AND COMPARISON LIMITATIONS");
        Console.WriteLine("Actual room results are sample-weighted, not floor-population weighted when capped.");
        Console.WriteLine("Synthetic stress groups are never mixed into actual encounter summaries.");
        if (sharedWorld)
        {
            Console.WriteLine("Floor generation, room selection and synthetic scenarios use common deterministic event seeds.");
            Console.WriteLine("Shared generated content and archetype-specific observations are validated separately.");

            if (mode == AdventureMode.Adventure)
                Console.WriteLine("Nonzero archetype scaling may change generated populations, room composition and synthetic encounter availability.");
            else
                Console.WriteLine("Campaign population identity is compared separately from archetype-specific monster statistics.");

            Console.WriteLine("Combat simulation outcomes remain independent across archetypes.");
        }
        else
        {
            Console.WriteLine("Production RNG is independent; configurations are not paired.");
        }
        Console.WriteLine("Pooled ratios use aggregate numerators and denominators rather than averages of encounter percentages.");
        Console.WriteLine("Strategy observations are descriptive and do not independently control for monster composition.");
    }

    public static void PrintConfiguration(int level, EncounterConfiguration configuration, int iterations, int emptyFloors, int excludedBossRooms,
        Dictionary<EncounterGroup, int> available, Dictionary<EncounterGroup, int> selected, Dictionary<string, int> unavailable,
        Dictionary<EncounterGroup, EncounterDifficultyStats> rows)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        ArgumentNullException.ThrowIfNull(available);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(unavailable);
        ArgumentNullException.ThrowIfNull(rows);

        Console.WriteLine();
        Console.WriteLine("==========================================================================");
        Console.WriteLine($"LEVEL {level:D2} | {configuration.Archetype} | {configuration.Gear} | {configuration.Policy} | {configuration.Supplies} | {configuration.Condition}");
        Console.WriteLine("==========================================================================");

        Console.WriteLine($"Floors without ordinary/elite encounters={emptyFloors}/{iterations}; excluded boss rooms={excludedBossRooms}");
        Console.WriteLine($"Sampled battles={selected.Values.Sum(count => (long)count):N0}");

        PrintAvailability(available, selected, unavailable);

        if (rows.Count == 0)
        {
            Console.WriteLine("No eligible encounters sampled; no outcome rate calculated.");
            return;
        }

        foreach (var stats in rows.Values)
            stats.Validate();

        PrintGroupedOutcomes(rows);
        PrintActualSummary(rows);
        PrintCompositionDetails(rows);

        Console.WriteLine();
        Console.WriteLine("Statistical reconciliation: PASSED");
    }

    #endregion

    #region Encounter Availability

    private static void PrintAvailability(Dictionary<EncounterGroup, int> available,
        Dictionary<EncounterGroup, int> selected, Dictionary<string, int> unavailable)
    {
        PrintSection("AVAILABLE / SELECTED BY COMPOSITION");

        Console.WriteLine($"{"Source",-12} {"Threat",-12} {"Size",6} {"Available",12} {"Selected",12} {"Selected%",12} Composition");

        foreach (var (key, count) in available.OrderBy(x => x.Key.Source)
                     .ThenBy(x => x.Key.Threat)
                     .ThenBy(x => x.Key.Size)
                     .ThenBy(x => x.Key.Composition))
        {
            var selectedCount = selected.GetValueOrDefault(key);

            Console.WriteLine($"{key.Source,-12} {key.Threat,-12} {key.Size,6} {count,12} {selectedCount,12} {Pct(selectedCount, count, "F1"),12} {key.Composition}");
        }

        if (unavailable.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Unavailable synthetic groups: " + FormatDistribution(unavailable));
        }

        Console.WriteLine();
        Console.WriteLine("Selected% describes sampling coverage, not encounter success.");
    }

    #endregion

    #region Grouped Outcomes

    private static void PrintGroupedOutcomes(Dictionary<EncounterGroup, EncounterDifficultyStats> rows)
    {
        PrintSection("OUTCOME SUMMARY BY SOURCE / HIGHEST THREAT / GROUP SIZE");

        var groups = rows.GroupBy(x => (x.Key.Source, x.Key.Threat, x.Key.Size))
            .OrderBy(g => g.Key.Source)
            .ThenBy(g => g.Key.Threat)
            .ThenBy(g => g.Key.Size);

        foreach (var group in groups)
        {
            var combined = new EncounterDifficultyStats();

            foreach (var row in group)
                combined.Merge(row.Value);

            combined.Validate();

            if (combined.Samples == 0)
                continue;

            PrintOutcome($"{group.Key.Source}/{group.Key.Threat}/N{group.Key.Size}", combined);
        }
    }

    private static void PrintActualSummary(Dictionary<EncounterGroup, EncounterDifficultyStats> rows)
    {
        var actual = new EncounterDifficultyStats();

        foreach (var row in rows.Where(x => x.Key.Source == "Actual"))
            actual.Merge(row.Value);

        if (actual.Samples == 0)
            return;

        actual.Validate();

        PrintSection("ACTUAL SAMPLE-WEIGHTED TOTAL");

        PrintOutcome("All sampled actual encounters", actual);
        PrintHealingAccounting(actual);
        PrintDamageComposition(actual);
        PrintDeathAttribution(actual);
        PrintStrategyStatistics(actual);

        Console.WriteLine();
        Console.WriteLine("This summary excludes all synthetic encounters.");
        Console.WriteLine("Each sampled actual encounter contributes one observation.");
        Console.WriteLine("Capped sampling may change the represented encounter composition.");
    }

    private static void PrintCompositionDetails(Dictionary<EncounterGroup, EncounterDifficultyStats> rows)
    {
        PrintSection("DETAILED ENCOUNTER COMPOSITION RESULTS");

        foreach (var (key, s) in rows.OrderBy(x => x.Key.Source)
                     .ThenBy(x => x.Key.Threat)
                     .ThenBy(x => x.Key.Size)
                     .ThenBy(x => x.Key.Composition))
        {
            if (s.Samples == 0)
                continue;

            Console.WriteLine();
            Console.WriteLine("==========================================================================");
            Console.WriteLine($"{key.Source} | {key.Threat} | N={key.Size} | {key.Composition}");
            Console.WriteLine("==========================================================================");

            PrintOutcome($"{key.Source}/{key.Composition}", s);

            PrintMeasurements(s);
            PrintHealingAccounting(s);
            PrintConsumableEfficiency(s);

            PrintDamageComposition(s);
            PrintDoTStatistics("OUTGOING DAMAGE OVER TIME", s.OutgoingDoT);
            PrintDoTStatistics("INCOMING DAMAGE OVER TIME", s.IncomingDoT);

            PrintEnemySupport(s);
            PrintDeathAttribution(s);
            PrintDistributions(s);
            PrintStrategyStatistics(s);
        }
    }

    #endregion

    #region Outcome Reporting

    private static void PrintOutcome(string label, EncounterDifficultyStats s)
    {
        Console.WriteLine();
        Console.WriteLine($"{label} | N={s.Samples:N0}");

        if (s.Samples == 0)
        {
            Console.WriteLine("  No encounter observations.");
            return;
        }

        Console.WriteLine($"  Victories={PctWithCount(s.Victories, s.Samples)}; deaths={PctWithCount(s.Deaths, s.Samples)}; stalls={PctWithCount(s.Stalls, s.Samples)}; timeouts={PctWithCount(s.Timeouts, s.Samples)}");

        Console.WriteLine($"  Early deaths={s.EarlyDeaths}; deaths with remaining healing={s.DeathsWithHealing}");

        Console.WriteLine($"  Early-death share of deaths%={Pct(s.EarlyDeaths, s.Deaths)}; deaths with remaining healing%={Pct(s.DeathsWithHealing, s.Deaths)}");

        Console.WriteLine($"  Rounds={s.Measurements["Rounds"]}");

        Console.WriteLine($"  Round percentiles P50/P90/P95={Percentile(s.RoundHistogram, 0.50M)}/{Percentile(s.RoundHistogram, 0.90M)}/{Percentile(s.RoundHistogram, 0.95M)}");

        Console.WriteLine($"  HP lost percentiles P50/P95={Percentile(s.HealthLossHistogram, 0.50M)}/{Percentile(s.HealthLossHistogram, 0.95M)}");

        Console.WriteLine($"  Ending HP%={s.Measurements["EndingHP%"]}");

        PrintInitiative(s);
        PrintCombatEffectiveness(s);
    }

    #endregion

    #region Initiative and Combat Effectiveness

    private static void PrintInitiative(EncounterDifficultyStats s)
    {
        decimal Sum(string name) => s.Total(name);

        Console.WriteLine();
        Console.WriteLine("  Initiative:");

        Console.WriteLine($"    Player-first round percentages={s.Measurements["PlayerFirstRoundPercent"]}");
        Console.WriteLine($"    Player-first encounter percentages={s.Measurements["PlayerFirstEncounterPercent"]}");

        Console.WriteLine($"    Pooled player-first round%={Pct(Sum("PlayerFirstRounds"), Sum("InitiativeRounds"))}");
        Console.WriteLine($"    Pooled player-first encounter%={Pct(Sum("PlayerFirstEncounters"), Sum("ObservedCombatEncounters"))}");

        Console.WriteLine($"    Initiative ties={Sum("InitiativeTies"):N0}");

        Console.WriteLine($"    Per-encounter mean player speed={s.Measurements["MeanPlayerEffectiveSpeed"]}");
        Console.WriteLine($"    Per-encounter mean monster speed={s.Measurements["MeanMonsterEffectiveSpeed"]}");

        Console.WriteLine($"    Pooled effective speed player/monster={Ratio(Sum("PlayerEffectiveSpeedTotal"), Sum("PlayerEffectiveSpeedSamples"))}/{Ratio(Sum("MonsterEffectiveSpeedTotal"), Sum("MonsterEffectiveSpeedSamples"))}");

        Console.WriteLine();
        Console.WriteLine("  Enemy turns:");

        Console.WriteLine($"    Executed turns per encounter={s.Measurements["ExecutedEnemyTurnsPerEncounter"]}");

        Console.WriteLine($"    Scheduled enemy turns skipped={Sum("ScheduledEnemyTurnsSkipped"):N0}");
        Console.WriteLine($"    Enemy actions prevented by defeat={Sum("EnemyActionsPreventedByDefeat"):N0}");
        Console.WriteLine($"    Combined prevented enemy turns={Sum("EnemyTurnsPreventedByDefeat"):N0}");

        Console.WriteLine($"    Monsters defeated before first action={Sum("MonstersDefeatedBeforeFirstAction"):N0}");
        Console.WriteLine($"    Defeated-before-action%={Pct(Sum("MonstersDefeatedBeforeFirstAction"), Sum("DiagnosticMonstersKilled"))}");
    }

    private static void PrintCombatEffectiveness(EncounterDifficultyStats s)
    {
        decimal Sum(string name) => s.Total(name);

        var kills = Sum("DiagnosticMonstersKilled");
        var attempts = Sum("EnemyAttackAttempts");
        var landed = Sum("EnemyAttacksNotDodged");
        var dodged = Sum("DodgedEnemyAttacks");

        Console.WriteLine();
        Console.WriteLine("  Combat effectiveness:");

        Console.WriteLine($"    Diagnostic monsters defeated={kills:N0}");

        Console.WriteLine($"    One-hit kills={s.Measurements["OneHitKills"]}; pooled kill share%={Pct(Sum("OneHitKills"), kills)}");

        Console.WriteLine($"    One-round victory percentages={s.Measurements["OneRoundVictoryPercent"]}");
        Console.WriteLine($"    Damage-free victory percentages={s.Measurements["DamageFreeVictoryPercent"]}");

        Console.WriteLine($"    One-round victories/attempts%={Pct(Sum("OneRoundVictories"), s.Samples)}");
        Console.WriteLine($"    One-round victories/successful encounters%={Pct(Sum("OneRoundVictories"), s.Victories)}");
        Console.WriteLine($"    Damage-free victories/successful encounters%={Pct(Sum("DamageFreeVictories"), s.Victories)}");

        Console.WriteLine($"    Direct-hit kills={Sum("DirectHitKills"):N0}; DoT kills={Sum("DotKills"):N0}");

        Console.WriteLine($"    Direct-hit kill share%={Pct(Sum("DirectHitKills"), kills)}; DoT kill share%={Pct(Sum("DotKills"), kills)}");

        Console.WriteLine($"    Basic attacks per defeated monster={Ratio(Sum("BasicAttacks"), kills)}");
        Console.WriteLine($"    Resolved basic attack damage={s.Measurements["BasicAttackResolvedDamage"]}");
        Console.WriteLine($"    Resolved damage per basic attack={Ratio(Sum("BasicAttackResolvedDamage"), Sum("BasicAttacks"))}");

        Console.WriteLine();
        Console.WriteLine("  Enemy attack effectiveness:");

        Console.WriteLine($"    Attack attempts={attempts:N0}; not dodged={landed:N0}; dodged={dodged:N0}");
        Console.WriteLine($"    Hit rate%={Pct(landed, attempts)}; dodge rate%={Pct(dodged, attempts)}");
        Console.WriteLine($"    Attack attempts per encounter={Ratio(attempts, s.Samples)}");

        Console.WriteLine($"    Player attack results dodged={Sum("DodgedPlayerAttacks"):N0}");
        Console.WriteLine($"    Actual player HP damage={s.Measurements["ActualPlayerHPDamage"]}");
    }

    #endregion

    #region General Measurements

    private static void PrintMeasurements(EncounterDifficultyStats s)
    {
        PrintSection("MEASUREMENTS (MIN / MEAN / MAX)");

        Console.WriteLine($"{"Measurement",-40} {"Min / Mean / Max",32}");
        Console.WriteLine(new string('-', 74));

        foreach (var (name, metric) in s.Measurements)
            Console.WriteLine($"{name,-40} {metric.Format("F2"),32}");

        Console.WriteLine();
        Console.WriteLine("ECONOMIC MEASUREMENTS");

        foreach (var (name, metric) in s.Costs)
            Console.WriteLine($"{name,-40} {metric.Format("F2"),32}");

        Console.WriteLine();
        Console.WriteLine("Economic values represent controlled loadout and consumable retail equivalents.");
    }

    #endregion

    #region Healing Accounting

    private static void PrintHealingAccounting(EncounterDifficultyStats s)
    {
        PrintSection("PLAYER COMBAT HEALING ACCOUNTING");

        decimal Sum(string name) => s.Total(name);

        var consumableRequested = Sum("HealingRequested");
        var consumablePrevented = Sum("HealingEffectLoss");
        var consumableOverhealing = Sum("Overhealing");
        var consumableRounding = Sum("HealingRoundingAdjustment");
        var consumableRestored = Sum("ConsumableHealing");

        var skillRequested = Sum("SkillHealingRequested");
        var skillPrevented = Sum("SkillHealingEffectLoss");
        var skillOverhealing = Sum("SkillOverhealing");
        var skillRounding = Sum("SkillHealingRoundingAdjustment");
        var skillRestored = Sum("SkillHealing");

        Console.WriteLine($"{"Source",-12} {"Requested",13} {"Prevented",13} {"Overhealing",13} {"Waste",13} {"Applicable",13} {"Rounding",12} {"Restored",13} {"Efficiency%",12}");

        PrintHealingRow("Consumable", consumableRequested, consumablePrevented, consumableOverhealing,
            consumableRounding, consumableRestored);

        PrintHealingRow("Skill", skillRequested, skillPrevented, skillOverhealing,
            skillRounding, skillRestored);

        PrintHealingRow("Combined", consumableRequested + skillRequested, consumablePrevented + skillPrevented,
            consumableOverhealing + skillOverhealing, consumableRounding + skillRounding,
            consumableRestored + skillRestored);

        Console.WriteLine();
        Console.WriteLine("Healing effectiveness:");

        Console.WriteLine($"  Consumable healing prevention%={Pct(consumablePrevented, consumableRequested)}");
        Console.WriteLine($"  Consumable overhealing%={Pct(consumableOverhealing, consumableRequested)}");
        Console.WriteLine($"  Consumable healing waste%={Pct(Sum("HealthWaste"), consumableRequested)}");

        Console.WriteLine($"  Skill healing prevention%={Pct(skillPrevented, skillRequested)}");
        Console.WriteLine($"  Skill overhealing%={Pct(skillOverhealing, skillRequested)}");
        Console.WriteLine($"  Skill healing waste%={Pct(Sum("SkillHealingWaste"), skillRequested)}");

        var totalRestored = consumableRestored + skillRestored;
        var totalRequested = consumableRequested + skillRequested;

        Console.WriteLine($"  Combined healing efficiency%={Pct(totalRestored, totalRequested)}");

        Console.WriteLine($"  Consumable share of combat healing%={Pct(consumableRestored, totalRestored)}");
        Console.WriteLine($"  Skill share of combat healing%={Pct(skillRestored, totalRestored)}");

        Console.WriteLine($"  Combat healing per encounter={Ratio(totalRestored, s.Samples)}");
        Console.WriteLine($"  Combat healing relative to actual incoming HP damage%={Pct(totalRestored, Sum("ActualPlayerHPDamage"))}");

        Console.WriteLine();
        Console.WriteLine("Waste = prevented power + overhealing.");
        Console.WriteLine("Applicable = requested power - waste.");
        Console.WriteLine("Restored = applicable power + signed rounding adjustment.");
        Console.WriteLine("Healing efficiency may exceed 100% due to upward rounding.");
        Console.WriteLine("Healing quantities are pooled totals across the represented encounters.");
    }

    private static void PrintHealingRow(string source, decimal requested, decimal prevented, decimal overhealing,
        decimal rounding, decimal restored)
    {
        var waste = prevented + overhealing;
        var applicable = requested - waste;

        Console.WriteLine($"{source,-12} {requested,13:N2} {prevented,13:N2} {overhealing,13:N2} {waste,13:N2} {applicable,13:N2} {rounding,12:+0.00;-0.00;0.00} {restored,13:N0} {Pct(restored, requested),12}");
    }

    #endregion

    #region Consumable Efficiency

    private static void PrintConsumableEfficiency(EncounterDifficultyStats s)
    {
        PrintSection("COMBAT CONSUMABLE EFFICIENCY");

        decimal Sum(string name) => s.Total(name);

        Console.WriteLine($"{"Type",-10} {"Uses",9} {"Requested",13} {"Restored",13} {"Waste",13} {"Prevented",13} {"Excess",13} {"Rounding",12} {"Efficiency%",12}");

        PrintRow("Health",
            Sum("HealthUses"),
            Sum("HealingRequested"),
            Sum("ConsumableHealing"),
            Sum("HealthWaste"),
            Sum("HealingEffectLoss"),
            Sum("Overhealing"),
            Sum("HealingRoundingAdjustment"));

        PrintRow("Repair",
            Sum("RepairUses"),
            Sum("RepairRestored") + Sum("RepairWaste"),
            Sum("RepairRestored"),
            Sum("RepairWaste"),
            0M,
            Sum("RepairWaste"),
            0M);

        PrintRow("Resource",
            Sum("ResourceUses"),
            Sum("ResourceRestored") + Sum("ResourceWaste"),
            Sum("ResourceRestored"),
            Sum("ResourceWaste"),
            0M,
            Sum("ResourceWaste"),
            0M);

        Console.WriteLine();
        Console.WriteLine("CHARGE EFFECTIVENESS");

        Console.WriteLine($"{"Type",-10} {"Uses/Encounter",16} {"Power/Charge",14} {"Restored/Charge",16} {"Waste/Charge",14}");

        PrintChargeRow("Health", Sum("HealthUses"), Sum("HealingRequested"), Sum("ConsumableHealing"), Sum("HealthWaste"));

        PrintChargeRow("Repair", Sum("RepairUses"), Sum("RepairRestored") + Sum("RepairWaste"),
            Sum("RepairRestored"), Sum("RepairWaste"));

        PrintChargeRow("Resource", Sum("ResourceUses"), Sum("ResourceRestored") + Sum("ResourceWaste"),
            Sum("ResourceRestored"), Sum("ResourceWaste"));

        Console.WriteLine();
        Console.WriteLine("Uses count consumed charges rather than individual consumable items.");
        Console.WriteLine("Requested health power is recorded independently of actual restored HP.");
        Console.WriteLine("Repair and resource restoration do not currently use fractional healing modifiers.");
        Console.WriteLine("Efficiency uses pooled restored power divided by pooled requested power.");
        Console.WriteLine("'-' indicates no applicable denominator.");

        static void PrintRow(string type, decimal uses, decimal requested, decimal restored,
            decimal waste, decimal prevented, decimal excess, decimal rounding)
        {
            Console.WriteLine($"{type,-10} {uses,9:N0} {requested,13:N2} {restored,13:N0} {waste,13:N2} {prevented,13:N2} {excess,13:N2} {rounding,12:+0.00;-0.00;0.00} {Pct(restored, requested),12}");
        }

        void PrintChargeRow(string type, decimal uses, decimal requested, decimal restored, decimal waste)
        {
            Console.WriteLine($"{type,-10} {Ratio(uses, s.Samples),16} {Ratio(requested, uses),14} {Ratio(restored, uses),16} {Ratio(waste, uses),14}");
        }
    }

    #endregion

    #region Damage Composition

    private static void PrintDamageComposition(EncounterDifficultyStats s)
    {
        decimal Sum(string name) => s.Total(name);

        PrintSection("OUTGOING DAMAGE COMPOSITION");

        var standard = s.TotalStandardDamage;
        var elemental = s.TotalDirectElementalDamage;
        var direct = s.TotalDirectDamage;
        var dot = s.OutgoingDoT.FinalDamage;

        var total = s.TotalResolvedDamage;
        var totalElemental = s.TotalElementalDamage;

        Console.WriteLine($"Standard direct damage={standard:N0}");
        Console.WriteLine($"Elemental direct damage={elemental:N0}");
        Console.WriteLine($"Elemental DoT damage={dot:N0}");

        Console.WriteLine($"Total resolved outgoing damage={total:N0}");
        Console.WriteLine($"Total elemental damage including DoT={totalElemental:N0}");

        Console.WriteLine();
        Console.WriteLine($"Standard damage share%={Pct(standard, total)}");
        Console.WriteLine($"Direct elemental damage share%={Pct(elemental, total)}");
        Console.WriteLine($"Total elemental damage share%={Pct(totalElemental, total)}");
        Console.WriteLine($"DoT damage share%={Pct(dot, total)}");

        Console.WriteLine($"Resolved damage per encounter={Ratio(total, s.Samples)}");
        Console.WriteLine($"Resolved damage per defeated monster={Ratio(total, Sum("DiagnosticMonstersKilled"))}");

        PrintSection("INCOMING DAMAGE COMPOSITION");

        var rawIncoming = Sum("EnemyRawDamage");
        var resolvedIncoming = Sum("EnemyResolvedDamage");
        var actualDirect = Sum("EnemyActionHPLoss");
        var directOverkill = Sum("EnemyOverkill");

        var actualDot = s.IncomingDoT.ActualHealthRemoved;
        var totalActual = Sum("ActualPlayerHPDamage");

        Console.WriteLine("Direct enemy damage:");

        Console.WriteLine($"  Raw damage={rawIncoming:N2}");
        Console.WriteLine($"  Resolved damage={resolvedIncoming:N0}");
        Console.WriteLine($"  Actual HP removed={actualDirect:N0}");
        Console.WriteLine($"  Overkill={directOverkill:N0}");

        Console.WriteLine($"  Direct overkill%={Pct(directOverkill, resolvedIncoming)}");

        Console.WriteLine($"  Resolved damage per attack={Ratio(resolvedIncoming, Sum("EnemyAttackAttempts"))}");
        Console.WriteLine($"  Resolved damage per landed attack={Ratio(resolvedIncoming, Sum("EnemyAttacksNotDodged"))}");
        Console.WriteLine($"  Actual HP damage per attack={Ratio(actualDirect, Sum("EnemyAttackAttempts"))}");

        Console.WriteLine();
        Console.WriteLine("Actual incoming HP damage:");

        Console.WriteLine($"  Direct HP damage={actualDirect:N0}");
        Console.WriteLine($"  DoT HP damage={actualDot:N0}");
        Console.WriteLine($"  Total actual HP damage={totalActual:N0}");

        Console.WriteLine($"  Direct HP damage share%={Pct(actualDirect, totalActual)}");
        Console.WriteLine($"  DoT HP damage share%={Pct(actualDot, totalActual)}");

        Console.WriteLine($"  Actual HP damage per encounter={Ratio(totalActual, s.Samples)}");

        Console.WriteLine();
        Console.WriteLine("Outgoing resolved damage may include overkill.");
        Console.WriteLine("Incoming actual HP damage excludes overkill.");
        Console.WriteLine("Total elemental damage includes direct elemental damage and elemental DoT.");
        Console.WriteLine("Direct elemental damage is a subset of direct resolved damage.");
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
        Console.WriteLine($"  Prevented damage={s.DamagePrevented:N2}");
        Console.WriteLine($"  Amplified damage={s.DamageAmplified:N2}");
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
        Console.WriteLine("ELEMENTAL DISTRIBUTION");

        Console.WriteLine($"{"Element",-14} {"Ticks",12} {"Damage",14} {"Kills",10} {"Damage/Tick",14} {"DamageShare%",14}");

        foreach (var element in Enum.GetValues<ElementType>())
        {
            var ticks = s.TicksByElement.GetValueOrDefault(element);
            var damage = s.DamageByElement.GetValueOrDefault(element);
            var kills = s.KillsByElement.GetValueOrDefault(element);

            if (ticks == 0 && damage == 0 && kills == 0)
                continue;

            Console.WriteLine($"{element,-14} {ticks,12:N0} {damage,14:N2} {kills,10:N0} {Ratio(damage, ticks),14} {Pct(damage, s.FinalDamage),14}");
        }

        Console.WriteLine();
        Console.WriteLine("Mitigated damage = raw damage - prevented damage + amplified damage.");
        Console.WriteLine("Final damage = mitigated damage + signed rounding adjustment.");
        Console.WriteLine("Health-accounted damage = actual HP removed + overkill.");
    }

    #endregion

    #region Enemy Support

    private static void PrintEnemySupport(EncounterDifficultyStats s)
    {
        PrintSection("ENEMY SUPPORT EFFECTIVENESS");

        var strategies = s.StrategyStats.Values;

        var activations = strategies.Sum(x => x.SupportSkillsUsed);

        var healingActions = strategies.Sum(x => x.HealingSkillsUsed);
        var buffActions = strategies.Sum(x => x.BuffSkillsUsed);
        var debuffActions = strategies.Sum(x => x.DebuffSkillsUsed);

        var healingTargets = strategies.Sum(x => x.HealingTargets);
        var buffTargets = strategies.Sum(x => x.BuffTargets);
        var debuffTargets = strategies.Sum(x => x.DebuffTargets);

        Console.WriteLine($"Support activations={activations:N0}");
        Console.WriteLine($"Support activations per encounter={Ratio(activations, s.Samples)}");

        Console.WriteLine($"Healing/buff/debuff activations={healingActions}/{buffActions}/{debuffActions}");
        Console.WriteLine($"Healing/buff/debuff targets={healingTargets}/{buffTargets}/{debuffTargets}");

        if (activations == 0)
        {
            Console.WriteLine("No enemy support observations.");
            return;
        }

        Console.WriteLine($"Self/ally/enemy targets={strategies.Sum(x => x.SelfSupportTargets)}/{strategies.Sum(x => x.AllySupportTargets)}/{strategies.Sum(x => x.EnemySupportTargets)}");

        Console.WriteLine();
        Console.WriteLine("Enemy healing:");

        var requested = strategies.Sum(x => x.HealingRequested);
        var prevented = strategies.Sum(x => x.HealingPrevented);
        var overhealing = strategies.Sum(x => x.HealingOverhealing);
        var rounding = strategies.Sum(x => x.HealingRoundingAdjustment);
        var restored = strategies.Sum(x => x.HealingRestored);

        var waste = prevented + overhealing;
        var applicable = requested - waste;

        Console.WriteLine($"  Requested healing={requested:N2}");
        Console.WriteLine($"  Prevented healing={prevented:N2}");
        Console.WriteLine($"  Overhealing={overhealing:N2}");
        Console.WriteLine($"  Total waste={waste:N2}");
        Console.WriteLine($"  Applicable healing={applicable:N2}");
        Console.WriteLine($"  Signed rounding adjustment={rounding:+0.00;-0.00;0.00}");
        Console.WriteLine($"  Actual healing restored={restored:N0}");

        Console.WriteLine($"  Healing efficiency%={Pct(restored, requested)}");
        Console.WriteLine($"  Prevention%={Pct(prevented, requested)}");
        Console.WriteLine($"  Overhealing%={Pct(overhealing, requested)}");
        Console.WriteLine($"  Healing waste%={Pct(waste, requested)}");

        Console.WriteLine($"  Self healing={strategies.Sum(x => x.SelfHealingRestored):N0}");
        Console.WriteLine($"  Ally healing={strategies.Sum(x => x.AllyHealingRestored):N0}");

        Console.WriteLine($"  Healing per activation={Ratio(restored, healingActions)}");
        Console.WriteLine($"  Healing per target={Ratio(restored, healingTargets)}");
        Console.WriteLine($"  Healing per encounter={Ratio(restored, s.Samples)}");

        PrintModifierStatistics("Enemy buffs",
            strategies.Sum(x => x.BuffPowerRequested),
            strategies.Sum(x => x.BuffPowerApplicable),
            strategies.Sum(x => x.BuffPowerApplied));

        PrintModifierStatistics("Enemy debuffs",
            strategies.Sum(x => x.DebuffPowerRequested),
            strategies.Sum(x => x.DebuffPowerApplicable),
            strategies.Sum(x => x.DebuffPowerApplied));

        Console.WriteLine();

        var totalDuration = strategies.Sum(x => x.SupportModifierDurationTotal);

        Console.WriteLine($"Total applied modifier duration={totalDuration:N0}");
        Console.WriteLine($"Mean modifier duration per target={Ratio(totalDuration, (decimal)buffTargets + debuffTargets)}");

        Console.WriteLine();
        Console.WriteLine("Support skills: " + FormatDistribution(s.EnemySupportSkills));
        Console.WriteLine("Support types: " + FormatDistribution(s.EnemySupportTypes));
        Console.WriteLine("Support activations by behavior: " + FormatDistribution(s.EnemySupportBehaviors));

        Console.WriteLine("Buff targets by stat: " + FormatDistribution(s.EnemyBuffTargetsByStat));
        Console.WriteLine("Debuff targets by stat: " + FormatDistribution(s.EnemyDebuffTargetsByStat));

        var buffPowerByStat = new Dictionary<StatType, decimal>();
        var debuffPowerByStat = new Dictionary<StatType, decimal>();

        foreach (var stats in strategies)
        {
            MergeCounts(buffPowerByStat, stats.BuffPowerByStat);
            MergeCounts(debuffPowerByStat, stats.DebuffPowerByStat);
        }

        Console.WriteLine("Applied buff power by stat: " + FormatDistribution(buffPowerByStat));
        Console.WriteLine("Applied debuff power by stat: " + FormatDistribution(debuffPowerByStat));

        Console.WriteLine();
        Console.WriteLine("Support activations and attack attempts are independent observations.");
        Console.WriteLine("Support followed by a basic attack contributes to both categories.");
        Console.WriteLine("Modifier power totals combine different affected stats and are not a direct measure of equivalent combat value.");
    }

    private static void PrintModifierStatistics(string heading, decimal requested, decimal applicable, decimal applied)
    {
        Console.WriteLine();
        Console.WriteLine($"{heading}:");

        Console.WriteLine($"  Requested={requested:N2}");
        Console.WriteLine($"  Applicable={applicable:N2}");
        Console.WriteLine($"  Applied={applied:N2}");

        Console.WriteLine($"  Inapplicable={requested - applicable:N2}");
        Console.WriteLine($"  Unrealized={applicable - applied:N2}");

        Console.WriteLine($"  Applicability%={Pct(applicable, requested)}");
        Console.WriteLine($"  Application efficiency%={Pct(applied, applicable)}");
        Console.WriteLine($"  Overall application%={Pct(applied, requested)}");
    }

    #endregion

    #region Death Attribution

    private static void PrintDeathAttribution(EncounterDifficultyStats s)
    {
        PrintSection("PLAYER DEATH ATTRIBUTION");

        decimal Sum(string name) => s.Total(name);

        var attributed = Sum("AttributedPlayerDeaths");
        var unattributed = Sum("UnattributedPlayerDeaths");

        var direct = s.StrategyStats.Values.Sum(x => x.DirectPlayerKills);
        var dot = s.StrategyStats.Values.Sum(x => x.DoTPlayerKills);
        var posthumous = s.StrategyStats.Values.Sum(x => x.PosthumousDoTPlayerKills);

        Console.WriteLine($"Total deaths={s.Deaths:N0}");
        Console.WriteLine($"Death rate%={Pct(s.Deaths, s.Samples)}");

        Console.WriteLine($"Deaths before first action={s.EarlyDeaths:N0}");
        Console.WriteLine($"Early-death share of deaths%={Pct(s.EarlyDeaths, s.Deaths)}");

        Console.WriteLine($"Deaths with remaining health charges={s.DeathsWithHealing:N0}");
        Console.WriteLine($"Deaths without remaining health charges={s.Deaths - s.DeathsWithHealing:N0}");
        Console.WriteLine($"Deaths with remaining healing%={Pct(s.DeathsWithHealing, s.Deaths)}");

        Console.WriteLine();
        Console.WriteLine($"Attributed deaths={attributed:N0}");
        Console.WriteLine($"Unattributed deaths={unattributed:N0}");
        Console.WriteLine($"Attribution coverage%={Pct(attributed, s.Deaths)}");

        Console.WriteLine($"Attributed direct deaths={direct:N0}");
        Console.WriteLine($"Attributed DoT deaths={dot:N0}");
        Console.WriteLine($"Posthumous DoT deaths={posthumous:N0}");

        Console.WriteLine($"Direct share of attributed deaths%={Pct(direct, attributed)}");
        Console.WriteLine($"DoT share of attributed deaths%={Pct(dot, attributed)}");
        Console.WriteLine($"Posthumous share of attributed DoT deaths%={Pct(posthumous, dot)}");

        Console.WriteLine();
        Console.WriteLine("Unattributed incoming DoT:");

        Console.WriteLine($"  Ticks={Sum("UnattributedDoTTicks"):N0}");
        Console.WriteLine($"  Resolved damage={Sum("UnattributedDoTDamage"):N0}");
        Console.WriteLine($"  Actual HP removed={Sum("UnattributedDoTHPDamage"):N0}");

        Console.WriteLine();
        Console.WriteLine("Death sources: " + FormatDistribution(s.DeathSources));
        Console.WriteLine("Death causes: " + FormatDistribution(s.DeathCauses));
        Console.WriteLine("Deaths by behavior: " + FormatDistribution(s.DeathsByBehavior));
        Console.WriteLine("DoT deaths by element: " + FormatDistribution(s.DoTDeathsByElement));

        Console.WriteLine();
        Console.WriteLine("Posthumous DoT deaths are a subset of attributed DoT deaths.");
        Console.WriteLine("Posthumous means the original effect caster was defeated before its effect caused the player death.");
        Console.WriteLine("Remaining health charges do not establish that the player could have survived through healing.");
    }

    #endregion

    #region Distributions

    private static void PrintDistributions(EncounterDifficultyStats s)
    {
        PrintSection("ENCOUNTER AND ENEMY DISTRIBUTIONS");

        Console.WriteLine("Opening behaviors by threat: " + FormatDistribution(s.OpeningBehaviorThreats));
        Console.WriteLine("Enemy attacks by behavior and threat: " + FormatDistribution(s.EnemyBehaviorThreats));

        Console.WriteLine();
        Console.WriteLine("Enemy actions: " + FormatDistribution(s.EnemyActions));
        Console.WriteLine("Enemy skill names: " + FormatDistribution(s.EnemySkills));
        Console.WriteLine("Enemy actions by behavior: " + FormatDistribution(s.EnemyBehaviors));

        Console.WriteLine();
        Console.WriteLine("Enemy support skills: " + FormatDistribution(s.EnemySupportSkills));
        Console.WriteLine("Enemy support types: " + FormatDistribution(s.EnemySupportTypes));
        Console.WriteLine("Enemy support activations by behavior: " + FormatDistribution(s.EnemySupportBehaviors));

        Console.WriteLine();
        Console.WriteLine("Enemy buff targets by stat: " + FormatDistribution(s.EnemyBuffTargetsByStat));
        Console.WriteLine("Enemy debuff targets by stat: " + FormatDistribution(s.EnemyDebuffTargetsByStat));
    }

    #endregion

    #region Monster Strategy Statistics

    private static void PrintStrategyStatistics(EncounterDifficultyStats s)
    {
        PrintSection("MONSTER STRATEGY EFFECTIVENESS");

        if (s.StrategyStats.Count == 0)
        {
            Console.WriteLine("No monster strategy observations.");
            return;
        }

        PrintStrategyExposureTable(s);
        PrintStrategyAttackTable(s);
        PrintStrategyDamageTable(s);
        PrintStrategySupportTable(s);

        Console.WriteLine();
        Console.WriteLine("DETAILED STRATEGY EFFECTIVENESS");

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
        Console.WriteLine("Strategy observations are grouped by behavior and threat.");
        Console.WriteLine("Exposure includes all enemies actually encountered, including survivors.");
        Console.WriteLine("Multiple strategies can contribute to the same encounter.");
        Console.WriteLine("Fatal encounter presence does not require the strategy to deliver the lethal blow.");
        Console.WriteLine("Attributed player deaths identify the recorded lethal source.");
        Console.WriteLine("Damage per monster uses all encountered monsters, including monsters defeated before acting.");
        Console.WriteLine("Strategy observations are descriptive and may reflect group composition, target selection and encounter duration.");
    }

    private static void PrintStrategyExposureTable(EncounterDifficultyStats s)
    {
        Console.WriteLine();
        Console.WriteLine("STRATEGY EXPOSURE AND OUTCOMES");

        Console.WriteLine("Behavior          Threat     Encounters Monsters Defeated Survived Defeat% FatalEncounters PlayerDeaths Deaths/100Monsters");

        foreach (var (key, stats) in s.StrategyStats.OrderBy(x => x.Key.Threat).ThenBy(x => x.Key.Behavior))
        {
            Console.WriteLine($"{key.Behavior,-17} {key.Threat,-10} {stats.EncountersPresent,10} {stats.MonstersEncountered,8} {stats.MonstersDefeated,8} {stats.MonstersSurvived,8} {Pct(stats.MonstersDefeated, stats.MonstersEncountered, "F1"),7} {stats.FatalEncountersPresent,15} {stats.PlayerDeathsCaused,12} {Pct(stats.PlayerDeathsCaused, stats.MonstersEncountered),18}");
        }
    }

    private static void PrintStrategyAttackTable(EncounterDifficultyStats s)
    {
        Console.WriteLine();
        Console.WriteLine("STRATEGY ATTACK EFFECTIVENESS");

        Console.WriteLine("Behavior          Threat      Turns Actions Attempts Landed Dodged Hit% Basic DamageSkill Ultimate Signature");

        foreach (var (key, stats) in s.StrategyStats.OrderBy(x => x.Key.Threat).ThenBy(x => x.Key.Behavior))
        {
            Console.WriteLine($"{key.Behavior,-17} {key.Threat,-10} {stats.TurnsStarted,6} {stats.ActionsExecuted,7} {stats.AttackAttempts,8} {stats.AttacksLanded,6} {stats.AttacksDodged,6} {Pct(stats.AttacksLanded, stats.AttackAttempts, "F1"),5} {stats.BasicAttacks,5} {stats.DamageSkillsUsed,11} {stats.UltimateSkillsUsed,8} {stats.BossSkillsUsed,9}");
        }
    }

    private static void PrintStrategyDamageTable(EncounterDifficultyStats s)
    {
        Console.WriteLine();
        Console.WriteLine("STRATEGY DAMAGE AND LETHALITY");

        Console.WriteLine("Behavior          Threat       Standard    Elemental      DoT    ActualHP    DoTHP   HP/Monster DirectKills DoTKills PosthumousKills");

        foreach (var (key, stats) in s.StrategyStats.OrderBy(x => x.Key.Threat).ThenBy(x => x.Key.Behavior))
        {
            Console.WriteLine($"{key.Behavior,-17} {key.Threat,-10} {stats.StandardDamageDealt,12} {stats.ElementalDamageDealt,12} {stats.DoTDamageDealt,9} {stats.ActualPlayerHPDamage,11} {stats.ActualDoTHPDamage,8} {Ratio(stats.ActualPlayerHPDamage, stats.MonstersEncountered),12} {stats.DirectPlayerKills,11} {stats.DoTPlayerKills,8} {stats.PosthumousDoTPlayerKills,15}");
        }
    }

    private static void PrintStrategySupportTable(EncounterDifficultyStats s)
    {
        Console.WriteLine();
        Console.WriteLine("STRATEGY SUPPORT ACTIVITY");

        Console.WriteLine("Behavior          Threat     Support Heal Buff Debuff HealTargets BuffTargets DebuffTargets SelfTargets AllyTargets EnemyTargets");

        foreach (var (key, stats) in s.StrategyStats.OrderBy(x => x.Key.Threat).ThenBy(x => x.Key.Behavior))
        {
            Console.WriteLine($"{key.Behavior,-17} {key.Threat,-10} {stats.SupportSkillsUsed,7} {stats.HealingSkillsUsed,4} {stats.BuffSkillsUsed,4} {stats.DebuffSkillsUsed,6} {stats.HealingTargets,11} {stats.BuffTargets,11} {stats.DebuffTargets,13} {stats.SelfSupportTargets,11} {stats.AllySupportTargets,11} {stats.EnemySupportTargets,12}");
        }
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

        Console.WriteLine($"      Defeated-before-action share of exposed monsters%={Pct(stats.MonstersDefeatedBeforeFirstAction, stats.MonstersEncountered)}");
    }

    private static void PrintStrategyCombat(MonsterStrategyStats stats)
    {
        Console.WriteLine();
        Console.WriteLine("    Combat effectiveness:");

        Console.WriteLine($"      Turns started={stats.TurnsStarted:N0}; actions executed={stats.ActionsExecuted:N0}");

        Console.WriteLine($"      Attack attempts={stats.AttackAttempts:N0}; landed={stats.AttacksLanded:N0}; dodged={stats.AttacksDodged:N0}");

        Console.WriteLine($"      Hit rate%={Pct(stats.AttacksLanded, stats.AttackAttempts)}");
        Console.WriteLine($"      Dodge rate%={Pct(stats.AttacksDodged, stats.AttackAttempts)}");

        Console.WriteLine($"      Basic/damage skill/ultimate/signature={stats.BasicAttacks}/{stats.DamageSkillsUsed}/{stats.UltimateSkillsUsed}/{stats.BossSkillsUsed}");

        var directResolved = (decimal)stats.StandardDamageDealt + stats.ElementalDamageDealt;
        var totalResolved = directResolved + stats.DoTDamageDealt;
        var directHPDamage = (decimal)stats.ActualPlayerHPDamage - stats.ActualDoTHPDamage;

        Console.WriteLine($"      Standard damage={stats.StandardDamageDealt:N0}");
        Console.WriteLine($"      Elemental damage={stats.ElementalDamageDealt:N0}");
        Console.WriteLine($"      DoT damage={stats.DoTDamageDealt:N0}");

        Console.WriteLine($"      Total resolved damage={totalResolved:N0}");
        Console.WriteLine($"      Actual player HP removed={stats.ActualPlayerHPDamage:N0}");

        Console.WriteLine($"      Actual direct HP damage={directHPDamage:N0}");
        Console.WriteLine($"      Actual DoT HP damage={stats.ActualDoTHPDamage:N0}");

        Console.WriteLine($"      Direct overkill={directResolved - directHPDamage:N0}");

        Console.WriteLine($"      Resolved damage per monster={Ratio(totalResolved, stats.MonstersEncountered)}");
        Console.WriteLine($"      Actual HP removed per monster={Ratio(stats.ActualPlayerHPDamage, stats.MonstersEncountered)}");

        Console.WriteLine($"      Resolved direct damage per attack={Ratio(directResolved, stats.AttackAttempts)}");
        Console.WriteLine($"      Actual direct HP removed per attack={Ratio(directHPDamage, stats.AttackAttempts)}");
        Console.WriteLine($"      Actual direct HP removed per landed attack={Ratio(directHPDamage, stats.AttacksLanded)}");
    }

    private static void PrintStrategyDoT(MonsterStrategyStats stats)
    {
        if (stats.DoTTicks == 0)
            return;

        Console.WriteLine();
        Console.WriteLine("    Damage over time:");

        var mitigated = stats.RawDoTDamage - stats.DoTDamagePrevented + stats.DoTDamageAmplified;
        var zeroTicks = stats.DoTTicks - stats.DamagingDoTTicks;

        Console.WriteLine($"      Ticks={stats.DoTTicks:N0}; damaging={stats.DamagingDoTTicks:N0}; zero={zeroTicks:N0}");

        Console.WriteLine($"      Raw damage={stats.RawDoTDamage:N2}");
        Console.WriteLine($"      Prevented={stats.DoTDamagePrevented:N2}");
        Console.WriteLine($"      Amplified={stats.DoTDamageAmplified:N2}");
        Console.WriteLine($"      Mitigated={mitigated:N2}");
        Console.WriteLine($"      Signed rounding={stats.DoTRoundingAdjustment:+0.00;-0.00;0.00}");

        Console.WriteLine($"      Final resolved damage={stats.DoTDamageDealt:N0}");
        Console.WriteLine($"      Actual HP removed={stats.ActualDoTHPDamage:N0}");

        Console.WriteLine($"      Final damage per tick={Ratio(stats.DoTDamageDealt, stats.DoTTicks)}");
        Console.WriteLine($"      Zero-damage tick%={Pct(zeroTicks, stats.DoTTicks)}");
        Console.WriteLine($"      DoT share of actual HP damage%={Pct(stats.ActualDoTHPDamage, stats.ActualPlayerHPDamage)}");

        Console.WriteLine($"      Posthumous ticks={stats.PosthumousDoTTicks:N0}");
        Console.WriteLine($"      Posthumous damage={stats.PosthumousDoTDamage:N0}");

        Console.WriteLine($"      Posthumous tick share%={Pct(stats.PosthumousDoTTicks, stats.DoTTicks)}");
        Console.WriteLine($"      Posthumous damage share%={Pct(stats.PosthumousDoTDamage, stats.DoTDamageDealt)}");

        Console.WriteLine($"      Attributed lethal DoT ticks={stats.DoTPlayerKills:N0}");
    }

    private static void PrintStrategySupport(MonsterStrategyStats stats)
    {
        Console.WriteLine();
        Console.WriteLine("    Support effectiveness:");

        Console.WriteLine($"      Activations={stats.SupportSkillsUsed:N0}");
        Console.WriteLine($"      Activations per encountered monster={Ratio(stats.SupportSkillsUsed, stats.MonstersEncountered)}");

        Console.WriteLine($"      Heal/buff/debuff activations={stats.HealingSkillsUsed}/{stats.BuffSkillsUsed}/{stats.DebuffSkillsUsed}");

        Console.WriteLine($"      Heal/buff/debuff targets={stats.HealingTargets}/{stats.BuffTargets}/{stats.DebuffTargets}");
        Console.WriteLine($"      Self/ally/enemy targets={stats.SelfSupportTargets}/{stats.AllySupportTargets}/{stats.EnemySupportTargets}");

        var healingWaste = stats.HealingPrevented + stats.HealingOverhealing;
        var applicableHealing = stats.HealingRequested - healingWaste;

        Console.WriteLine($"      Healing requested={stats.HealingRequested:N2}");
        Console.WriteLine($"      Healing prevented={stats.HealingPrevented:N2}");
        Console.WriteLine($"      Overhealing={stats.HealingOverhealing:N2}");
        Console.WriteLine($"      Healing waste={healingWaste:N2}");
        Console.WriteLine($"      Applicable healing={applicableHealing:N2}");
        Console.WriteLine($"      Healing rounding={stats.HealingRoundingAdjustment:+0.00;-0.00;0.00}");

        Console.WriteLine($"      Actual healing restored={stats.HealingRestored:N0}");
        Console.WriteLine($"      Healing efficiency%={Pct(stats.HealingRestored, stats.HealingRequested)}");

        Console.WriteLine($"      Healing per activation={Ratio(stats.HealingRestored, stats.HealingSkillsUsed)}");
        Console.WriteLine($"      Healing per target={Ratio(stats.HealingRestored, stats.HealingTargets)}");

        Console.WriteLine($"      Self healing={stats.SelfHealingRestored:N0}; ally healing={stats.AllyHealingRestored:N0}");

        Console.WriteLine($"      Ally share of healing%={Pct(stats.AllyHealingRestored, stats.HealingRestored)}");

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

    #region Formatting and Footer

    private static void PrintSection(string heading)
    {
        Console.WriteLine();
        Console.WriteLine(heading);
        Console.WriteLine(new string('-', 74));
    }

    public static void PrintFooter()
    {
        Console.WriteLine();
        Console.WriteLine("REPORT INTERPRETATION");

        Console.WriteLine("ConsumedChargeValue allocates original retail price across original charges; it is not actual cash spent.");
        Console.WriteLine("GearRetail represents opening equipment retail equivalent.");
        Console.WriteLine("Benchmark enchant cost is not additional campaign expenditure.");

        Console.WriteLine("EnemyHealing measures actual HP restored by enemy support, including self-healing and ally healing.");
        Console.WriteLine("Support activations are observed independently from returned attacks.");
        Console.WriteLine("Support activations may occur without a resolved follow-up attack.");

        Console.WriteLine("Raw damage and healing power retain decimal precision.");
        Console.WriteLine("Resolved damage and actual restored or removed HP represent integer combat outcomes.");
        Console.WriteLine("Signed rounding adjustments reconcile decimal calculations with those integer outcomes.");

        Console.WriteLine("Attack results not dodged may still resolve to zero damage.");
        Console.WriteLine("Resolved damage may include overkill.");
        Console.WriteLine("Actual HP damage excludes overkill.");

        Console.WriteLine("Pooled ratios use aggregate numerators and denominators.");
        Console.WriteLine("Per-encounter measurement distributions remain separate from pooled ratios.");
        Console.WriteLine("Actual encounter summaries exclude synthetic stress groups.");
        Console.WriteLine("Strategy comparisons are descriptive, not independent causal estimates.");

        Console.WriteLine("================ END ENCOUNTER DIFFICULTY ================");
    }

    #endregion
}