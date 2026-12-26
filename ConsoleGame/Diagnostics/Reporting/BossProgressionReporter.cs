using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;

namespace ConsoleGame.Diagnostics.Reporting;

public static class BossProgressionReporter
{
    public static void PrintHeader(int iterations, int maximumLevel, int seed, CombatDecisionPolicy decisionPolicy, decimal archetypeWeight, bool sharedWorld = false)
    {
        Console.WriteLine("================ BOSS PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine($"Battles per profile: {iterations:N0}; maximum campaign level: {maximumLevel}; selection seed: {seed}");

        Console.WriteLine();
        Console.WriteLine("SIMULATION SCOPE");
        Console.WriteLine("Production boss generation, strategies, combat coordinator, skills, effects, DoT and phase transitions.");
        Console.WriteLine("Only the generated boss is fought. Other floor monsters, exploration, acquisition, loot collection and persistence are excluded.");
        if (sharedWorld)
        {
            Console.WriteLine("Boss population generation and player growth inputs are paired across profiles.");

            Console.WriteLine(archetypeWeight == 0M
                ? "Normalized scaling: complete generated boss statistics are compared across archetypes."
                : "Archetype scaling: shared boss identity and archetype-specific generated statistics are validated separately.");

            Console.WriteLine("Shared event seeds and applicable generated content are validated by event fingerprints.");
            Console.WriteLine("Combat simulation seeds and outcomes remain independent across archetypes.");
        }
        else
        {
            Console.WriteLine("Boss populations and player stat rolls are independently randomized across profiles.");
            Console.WriteLine("Selection seed does not guarantee exact replay or paired boss rolls.");
        }
        Console.WriteLine();
        Console.WriteLine("STARTING CONDITIONS");
        Console.WriteLine("Fresh: full HP and fresh gear.");
        Console.WriteLine("Depleted: 60% starting HP and at most 20 durability per equipped piece.");
        Console.WriteLine("Both start with full resource, as in production encounter setup.");
        Console.WriteLine("None/Limited/Stocked: 0/1/3 fresh highest-eligible consumable items of EACH type.");
        Console.WriteLine("Supplies are provided at no charge, with inventory capacity expanded for this controlled experiment.");
        Console.WriteLine("Loadout profiles use the existing theoretical benchmark.");
        Console.WriteLine("Enchantments in FullProgression are forced successful, not acquisition claims.");

        Console.WriteLine();
        Console.WriteLine("MEASUREMENT CONVENTIONS");
        Console.WriteLine("Triples = min/mean/max; '-' means no applicable samples.");
        Console.WriteLine("Phase averages condition on reaching that phase.");
        Console.WriteLine("Phase entries and exits are observed at transition boundaries before the triggering action necessarily completes.");
        Console.WriteLine("Round-based player activity, healing, health loss and DoT are attributed to the phase at round START.");
        Console.WriteLine("A round crossing phases is counted once.");
        Console.WriteLine("Event-based boss attacks, support activations and detailed DoT observations are attributed to the phase where the event occurs.");
        Console.WriteLine("Raw damage retains decimal precision; resolved damage represents final integer damage and may include overkill.");
        Console.WriteLine("Actual HP removed excludes overkill.");
        Console.WriteLine("Healing records requested power, effect prevention, overhealing, signed rounding and actual HP restored.");
        Console.WriteLine("Rounding adjustments are not classified as wasted healing power.");
        Console.WriteLine("Support activations and attack attempts are counted independently.");
        Console.WriteLine("A support activation followed by a basic attack contributes to both categories.");
        Console.WriteLine("Player-first initiative includes player/monster speed ties.");
        Console.WriteLine("Damage-free wins require no observed HP loss, even if later healing restores HP.");
        Console.WriteLine("Consumed-charge retail equivalent allocates original item purchase price proportionally to charges used.");
        Console.WriteLine("No actual gold is spent and potential boss rewards are not collected.");

        Console.WriteLine();
        Console.WriteLine($"Combat decision policy: {decisionPolicy}");

        MonsterScalingProfileReporter.PrintHeader(archetypeWeight);

        Console.WriteLine("Boss floor discovery: Shared reference profiles.");
        Console.WriteLine(archetypeWeight == 0M
            ? "Boss combat uses the fully normalized shared reference profile."
            : "Boss combat uses effective archetype-specific scaling profiles.");
        Console.WriteLine("Scaling profiles remain constant across configurations for each archetype and level.");
    }

    public static void Print(int level, string archetype, GearProfile gear, CombatPolicy policy,
        BossSupplyProfile supply, BossStartingCondition condition, BossBattleStats s)
    {
        ArgumentNullException.ThrowIfNull(s);

        Console.WriteLine();
        Console.WriteLine("==========================================================================");
        Console.WriteLine($"L{level:D2} | {archetype} | {gear} | {policy} | {supply} | {condition}");
        Console.WriteLine("==========================================================================");

        if (s.Attempts == 0)
        {
            Console.WriteLine("No battle observations.");
            return;
        }

        s.Validate();

        PrintOutcomes(s);
        PrintBossCharacteristics(s);
        PrintInitiative(s);
        PrintCombatEffectiveness(s);
        PrintPlayerActivity(s);
        PrintRecovery(s);
        PrintBossCombat(s);
        PrintDoTStatistics("OUTGOING DAMAGE OVER TIME", s.OutgoingDoT);
        PrintDoTStatistics("INCOMING DAMAGE OVER TIME", s.IncomingDoT);
        PrintDeathAttribution(s);
        PrintEconomy(s);
        PrintStrategyStatistics(s);
        PrintPhases(s);

        Console.WriteLine();
        Console.WriteLine("Statistical validation: PASSED");
    }

    #region Battle Outcomes

    private static void PrintOutcomes(BossBattleStats s)
    {
        PrintSection("BATTLE OUTCOMES");

        Console.WriteLine($"Attempts={s.Attempts:N0}");
        Console.WriteLine($"Wins={PctWithCount(s.Wins, s.Attempts)}; deaths={PctWithCount(s.Deaths, s.Attempts)}; stalls={PctWithCount(s.Stalls, s.Attempts)}; timeouts={PctWithCount(s.Timeouts, s.Attempts)}");
        Console.WriteLine($"Early deaths={PctWithCount(s.EarlyDeaths, s.Deaths)}");

        Console.WriteLine($"Rounds={s.Rounds}; victory rounds={s.WinRounds}; death rounds={s.DeathRounds}");

        var rounds = s.RoundSamples.OrderBy(r => r).ToArray();

        Console.WriteLine($"Round percentiles (nearest rank): P50={Percentile(rounds, 0.50M)}; P90={Percentile(rounds, 0.90M)}; P95={Percentile(rounds, 0.95M)}");

        Console.WriteLine($"Final player HP={s.Final.HP}; HP%={s.Final.HPPct}; final boss HP={s.Final.BossHP}");
        Console.WriteLine($"Phase-crossing rounds={s.PhaseCrossingRounds}; share={Percentage(s.PhaseCrossingRoundRate)}");
    }

    #endregion

    #region Boss Characteristics

    private static void PrintBossCharacteristics(BossBattleStats s)
    {
        PrintSection("BOSS CHARACTERISTICS");

        Console.WriteLine($"Opening HP={s.BossOpeningHP}; opening attack={s.BossOpeningAttack}");
        Console.WriteLine($"Sum of maximum HP of phases reached={s.BossTotalPhaseHPReached}");

        Console.WriteLine("Boss identities: " + Format(s.BossNames));

        Console.WriteLine("Boss behaviors: " + FormatDistribution(s.BossBehaviors));
    }

    #endregion

    #region Initiative

    private static void PrintInitiative(BossBattleStats s)
    {
        PrintSection("INITIATIVE AND TURN ORDER");

        Console.WriteLine($"Observed initiative rounds={s.InitiativeRounds:N0}; observed encounters={s.ObservedCombatEncounters:N0}");

        Console.WriteLine($"Player-first rounds={Percentage(s.PlayerFirstRoundProbability)} ({s.PlayerFirstRounds}/{s.InitiativeRounds})");
        Console.WriteLine($"Player-first encounters={Percentage(s.PlayerFirstEncounterProbability)} ({s.PlayerFirstEncounters}/{s.ObservedCombatEncounters})");

        Console.WriteLine($"Initiative ties={s.InitiativeTies:N0}; tie rate={Percentage(SafeRatio(s.InitiativeTies, s.InitiativeRounds))}");

        Console.WriteLine($"Mean effective speed: player={s.MeanPlayerEffectiveSpeed:F2}; boss={s.MeanMonsterEffectiveSpeed:F2}");

        Console.WriteLine($"Speed samples: player={s.PlayerEffectiveSpeedSamples:N0}; boss={s.MonsterEffectiveSpeedSamples:N0}");

        Console.WriteLine($"Executed enemy turns={s.ExecutedEnemyTurns:N0}");
        Console.WriteLine($"Scheduled enemy turns skipped={s.ScheduledEnemyTurnsSkipped:N0}");
        Console.WriteLine($"Enemy actions prevented by defeat={s.EnemyActionsPreventedByDefeat:N0}");
        Console.WriteLine($"Combined prevented enemy turns={s.EnemyTurnsPreventedByDefeat:N0}");
        Console.WriteLine($"Monsters defeated before first action={s.MonstersDefeatedBeforeFirstAction:N0}");
    }

    #endregion

    #region Combat Effectiveness

    private static void PrintCombatEffectiveness(BossBattleStats s)
    {
        PrintSection("COMBAT EFFECTIVENESS");

        Console.WriteLine($"Enemy attacks: attempted={s.EnemyAttackAttempts:N0}; not dodged={s.EnemyAttacksLanded:N0}; dodged={s.DodgedEnemyAttacks:N0}");

        Console.WriteLine($"Enemy hit rate={Percentage(s.EnemyAttackHitRate)}; dodge rate={Percentage(s.EnemyAttackDodgeRate)}");

        Console.WriteLine($"Player attacks dodged={s.DodgedPlayerAttacks:N0}");

        Console.WriteLine($"One-hit kills={s.OneHitKills}/{s.DiagnosticMonstersKilled}");
        Console.WriteLine($"One-round victories={s.OneRoundVictories}/{s.ObservedCombatEncounters}");
        Console.WriteLine($"Damage-free victories={s.DamageFreeVictories}/{s.Wins} ({Percentage(s.DamageFreeVictoryRate)})");

        Console.WriteLine($"Boss defeats={s.DiagnosticMonstersKilled:N0}; direct-hit kills={s.DirectHitKills:N0}; DoT kills={s.DotKills:N0}");

        Console.WriteLine($"Basic attacks per kill={Ratio(s.Attacks.Sum, s.DiagnosticMonstersKilled)}");
        Console.WriteLine($"Resolved basic attack damage={s.BasicAttackResolvedDamage:N0}");

        Console.WriteLine($"Actual player HP damage={s.ActualPlayerHPDamage:N0}");
        Console.WriteLine($"Incoming direct HP damage={s.BossActualIncoming.Sum:N0}; incoming DoT HP damage={s.IncomingDoT.ActualHealthRemoved:N0}");
        Console.WriteLine($"Incoming DoT share of actual HP damage={Percentage(s.IncomingDoTShare)}");
    }

    #endregion

    #region Player Activity

    private static void PrintPlayerActivity(BossBattleStats s)
    {
        PrintSection("PLAYER ACTIVITY AND DAMAGE");

        Console.WriteLine($"Basic attacks={s.Attacks}; skills={s.Skills}; ultimates={s.Ultimates}");

        Console.WriteLine($"Unaffordable skill observations={s.UnaffordableSkills}; inferior skills skipped={s.InferiorSkillsSkipped}");

        Console.WriteLine($"No-weapon turns={s.NoWeaponTurns}");

        Console.WriteLine($"Direct resolved damage={s.Direct}; direct elemental damage={s.Elemental}");
        Console.WriteLine($"Outgoing DoT damage={s.OutDoT}; incoming DoT damage={s.InDoT}");

        var totalDamage = s.Direct.Sum + s.OutDoT.Sum;
        var standardDamage = s.Direct.Sum - s.Elemental.Sum;
        var elementalDamage = s.Elemental.Sum + s.OutDoT.Sum;

        Console.WriteLine($"Aggregate outgoing resolved damage={totalDamage:N0}");
        Console.WriteLine($"Standard direct damage={standardDamage:N0}; total elemental damage including DoT={elementalDamage:N0}");

        Console.WriteLine($"Outgoing DoT share={Percentage(SafeRatio(s.OutDoT.Sum, totalDamage))}");

        Console.WriteLine($"Total elemental damage share={Percentage(SafeRatio(elementalDamage, totalDamage))}");

        Console.WriteLine($"Player HP lost={s.HPRemoved}; actual combat healing={s.Healing}");

        Console.WriteLine($"Weapon breaks={s.WeaponBreaks}; armor breaks={s.ArmorBreaks}");
    }

    #endregion

    #region Recovery

    private static void PrintRecovery(BossBattleStats s)
    {
        PrintSection("PLAYER RECOVERY AND CONSUMABLES");

        Console.WriteLine($"Health uses={s.HealthUses}; repair uses={s.RepairUses}; resource uses={s.ResourceUses}");

        Console.WriteLine($"Consumable HP restored={s.HealthRestoredByConsumables}; skill HP restored={s.HealthRestoredBySkills}");

        Console.WriteLine();
        Console.WriteLine("  Consumable healing:");
        Console.WriteLine($"    Requested power={s.HealthRequested}");
        Console.WriteLine($"    Prevented by effects={s.HealthPrevented}");
        Console.WriteLine($"    Overhealing={s.Overhealing}");
        Console.WriteLine($"    Wasted power={s.HealthWaste}");
        Console.WriteLine($"    Signed rounding adjustment={s.HealthRoundingAdjustment}");
        Console.WriteLine($"    Actual HP restored={s.HealthRestoredByConsumables}");
        Console.WriteLine($"    Efficiency={Percentage(s.PlayerConsumableHealingEfficiency)}");
        Console.WriteLine($"    Requested power per charge={s.AverageRequestedHealingPerCharge:F2}");
        Console.WriteLine($"    HP restored per charge={s.AveragePlayerHealingPerCharge:F2}");
        Console.WriteLine($"    Wasted power per charge={s.AverageHealingWastePerCharge:F2}");

        Console.WriteLine();
        Console.WriteLine("  Skill healing:");
        Console.WriteLine($"    Requested power={s.SkillHealingRequested}");
        Console.WriteLine($"    Prevented by effects={s.SkillHealingPrevented}");
        Console.WriteLine($"    Overhealing={s.SkillOverhealing}");
        Console.WriteLine($"    Wasted power={s.SkillHealingWaste}");
        Console.WriteLine($"    Signed rounding adjustment={s.SkillHealingRoundingAdjustment}");
        Console.WriteLine($"    Actual HP restored={s.HealthRestoredBySkills}");
        Console.WriteLine($"    Efficiency={Percentage(s.PlayerSkillHealingEfficiency)}");

        Console.WriteLine();
        Console.WriteLine("  Combined healing (aggregate):");
        Console.WriteLine($"    Requested={s.TotalPlayerHealingRequested:N2}");
        Console.WriteLine($"    Prevented={s.TotalPlayerHealingPrevented:N2}");
        Console.WriteLine($"    Overhealing={s.TotalPlayerOverhealing:N2}");
        Console.WriteLine($"    Waste={s.TotalPlayerHealingWaste:N2}");
        Console.WriteLine($"    Rounding={s.TotalPlayerHealingRoundingAdjustment:+0.00;-0.00;0.00}");
        Console.WriteLine($"    Restored={s.Healing.Sum:N0}");
        Console.WriteLine($"    Overall efficiency={Percentage(s.PlayerHealingEfficiency)}");
        Console.WriteLine($"    Healing share: consumables={Percentage(s.PlayerConsumableHealingShare)}; skills={Percentage(s.PlayerSkillHealingShare)}");

        Console.WriteLine();
        Console.WriteLine("  Durability restoration:");
        Console.WriteLine($"    Restored={s.DurabilityRestored}; waste={s.RepairWaste}");
        Console.WriteLine($"    Efficiency={Percentage(SafeRatio(s.DurabilityRestored.Sum, s.DurabilityRestored.Sum + s.RepairWaste.Sum))}");

        Console.WriteLine();
        Console.WriteLine("  Resource restoration:");
        Console.WriteLine($"    Restored={s.ResourceRestored}; waste={s.ResourceWaste}");
        Console.WriteLine($"    Efficiency={Percentage(SafeRatio(s.ResourceRestored.Sum, s.ResourceRestored.Sum + s.ResourceWaste.Sum))}");
    }

    #endregion

    #region Boss Combat

    private static void PrintBossCombat(BossBattleStats s)
    {
        PrintSection("BOSS DAMAGE AND SUPPORT");

        Console.WriteLine($"Incoming direct damage: raw={s.BossRawIncoming}; resolved={s.BossResolvedIncoming}; actual HP removed={s.BossActualIncoming}; overkill={s.BossIncomingOverkill}");

        Console.WriteLine($"Mean resolved damage per attack={Ratio(s.BossResolvedIncoming.Sum, s.EnemyAttackAttempts)}");
        Console.WriteLine($"Mean resolved damage per landed attack={Ratio(s.BossResolvedIncoming.Sum, s.EnemyAttacksLanded)}");
        Console.WriteLine($"Mean actual HP removed per attack={Ratio(s.BossActualIncoming.Sum, s.EnemyAttackAttempts)}");

        Console.WriteLine($"Direct incoming overkill rate={Percentage(SafeRatio(s.BossIncomingOverkill.Sum, s.BossResolvedIncoming.Sum))}");

        Console.WriteLine();
        Console.WriteLine($"Support activations={s.BossSupportActivations}");

        Console.WriteLine($"Healing/buff/debuff activations={s.BossHealingActions} | {s.BossBuffActions} | {s.BossDebuffActions}");

        Console.WriteLine($"Healing/buff/debuff targets={s.BossHealingTargets} | {s.BossBuffTargets} | {s.BossDebuffTargets}");

        Console.WriteLine();
        Console.WriteLine("  Boss healing:");
        Console.WriteLine($"    Requested={s.BossHealingRequested}; prevented={s.BossHealingPrevented}; overhealing={s.BossOverhealing}");
        Console.WriteLine($"    Signed rounding={s.BossHealingRoundingAdjustment}; restored={s.BossHealing}");

        Console.WriteLine($"    Efficiency={Percentage(s.BossHealingEfficiency)}");
        Console.WriteLine($"    Restored per activation={Ratio(s.BossHealing.Sum, s.BossHealingActions.Sum)}");
        Console.WriteLine($"    Restored per target={Ratio(s.BossHealing.Sum, s.BossHealingTargets.Sum)}");

        PrintModifierStatistics("Boss buffs", s.BossBuffRequested.Sum, s.BossBuffApplicable.Sum, s.BossBuffApplied.Sum);
        PrintModifierStatistics("Boss debuffs", s.BossDebuffRequested.Sum, s.BossDebuffApplicable.Sum, s.BossDebuffApplied.Sum);

        Console.WriteLine($"  Modifier duration={s.BossModifierDuration}");
        Console.WriteLine($"  Mean duration per modifier target={Ratio(s.BossModifierDuration.Sum, s.BossBuffTargets.Sum + s.BossDebuffTargets.Sum)}");

        Console.WriteLine("  Support skills: " + Format(s.BossSupportSkills));
        Console.WriteLine("  Support types: " + Format(s.BossSupportTypes));

        Console.WriteLine("  Buff targets by stat: " + Format(s.BossBuffTargetsByStat));
        Console.WriteLine("  Debuff targets by stat: " + Format(s.BossDebuffTargetsByStat));
    }

    private static void PrintModifierStatistics(string name, decimal requested, decimal applicable, decimal applied)
    {
        Console.WriteLine();
        Console.WriteLine($"  {name} (aggregate):");

        Console.WriteLine($"    Requested={requested:N2}; applicable={applicable:N2}; applied={applied:N2}");

        Console.WriteLine($"    Inapplicable={requested - applicable:N2}; unrealized={applicable - applied:N2}");

        Console.WriteLine($"    Applicability={Percentage(SafeRatio(applicable, requested))}");
        Console.WriteLine($"    Application efficiency={Percentage(SafeRatio(applied, applicable))}");
        Console.WriteLine($"    Overall application={Percentage(SafeRatio(applied, requested))}");
    }

    #endregion

    #region Damage Over Time

    private static void PrintDoTStatistics(string heading, DoTCombatStats s)
    {
        PrintSection(heading);

        PrintDoTSummary(s, "");
    }

    private static void PrintDoTSummary(DoTCombatStats s, string indent)
    {
        Console.WriteLine($"{indent}Ticks={s.Ticks:N0}; damaging={s.DamagingTicks:N0}; zero-damage={s.ZeroDamageTicks:N0}; lethal={s.LethalTicks:N0}; phase transitions={s.BossPhaseTransitions:N0}");

        if (s.Ticks == 0)
            return;

        Console.WriteLine($"{indent}Raw damage={s.RawDamage:N2}");
        Console.WriteLine($"{indent}Prevented={s.DamagePrevented:N2}; amplified={s.DamageAmplified:N2}");
        Console.WriteLine($"{indent}Mitigated damage={s.MitigatedDamage:N2}");
        Console.WriteLine($"{indent}Signed rounding adjustment={s.RoundingAdjustment:+0.00;-0.00;0.00}");

        Console.WriteLine($"{indent}Final damage={s.FinalDamage:N0}; actual HP removed={s.ActualHealthRemoved:N0}; overkill={s.Overkill:N0}");

        Console.WriteLine($"{indent}Damage per tick: raw={Ratio(s.RawDamage, s.Ticks)}; mitigated={Ratio(s.MitigatedDamage, s.Ticks)}; final={Ratio(s.FinalDamage, s.Ticks)}");

        Console.WriteLine($"{indent}Mean damage per damaging tick={Ratio(s.FinalDamage, s.DamagingTicks)}");

        Console.WriteLine($"{indent}Prevention rate={Percentage(SafeRatio(s.DamagePrevented, s.RawDamage))}; amplification rate={Percentage(SafeRatio(s.DamageAmplified, s.RawDamage))}");

        Console.WriteLine($"{indent}Zero-damage tick rate={Percentage(SafeRatio(s.ZeroDamageTicks, s.Ticks))}; lethal tick rate={Percentage(SafeRatio(s.LethalTicks, s.Ticks))}");

        Console.WriteLine($"{indent}Health accounting coverage={Percentage(SafeRatio(s.HealthAccountedTicks, s.Ticks))}; accounted damage={s.HealthAccountedDamage:N0}");

        Console.WriteLine($"{indent}Overkill rate={Percentage(SafeRatio(s.Overkill, s.HealthAccountedDamage))}");

        Console.WriteLine($"{indent}Ticks by element: {FormatDistribution(s.TicksByElement)}");
        Console.WriteLine($"{indent}Damage by element: {FormatDistribution(s.DamageByElement)}");
        Console.WriteLine($"{indent}Kills by element: {FormatDistribution(s.KillsByElement)}");
    }

    #endregion

    #region Death Attribution

    private static void PrintDeathAttribution(BossBattleStats s)
    {
        PrintSection("PLAYER DEATH ATTRIBUTION");

        Console.WriteLine($"Deaths={s.Deaths:N0}; attributed={s.AttributedPlayerDeaths:N0}; unattributed={s.UnattributedPlayerDeaths:N0}");

        Console.WriteLine($"Attribution coverage={Percentage(s.AttributedDeathRate)}");

        Console.WriteLine($"Attributed direct deaths={s.DirectPlayerDeaths:N0}; attributed DoT deaths={s.DoTPlayerDeaths:N0}");

        Console.WriteLine($"Posthumous DoT deaths={s.PosthumousDoTPlayerDeaths:N0}");

        Console.WriteLine($"DoT share of attributed deaths={Percentage(SafeRatio(s.DoTPlayerDeaths, s.AttributedPlayerDeaths))}");

        Console.WriteLine($"Posthumous share of attributed DoT deaths={Percentage(SafeRatio(s.PosthumousDoTPlayerDeaths, s.DoTPlayerDeaths))}");

        Console.WriteLine("Death sources: " + Format(s.DeathSources));

        Console.WriteLine("Death causes: " + FormatDistribution(s.DeathCauses));

        Console.WriteLine("Deaths by boss behavior: " + FormatDistribution(s.DeathsByBehavior));

        Console.WriteLine("DoT deaths by element: " + FormatDistribution(s.DoTDeathsByElement));

        Console.WriteLine($"Unattributed incoming DoT: ticks={s.UnattributedDoTTicks:N0}; final damage={s.UnattributedDoTDamage:N0}; actual HP removed={s.UnattributedDoTHPDamage:N0}");
    }

    #endregion

    #region Economy

    private static void PrintEconomy(BossBattleStats s)
    {
        PrintSection("RETAIL EQUIVALENT AND BENCHMARK COSTS");

        Console.WriteLine($"Supplied consumables={s.SupplyRetailValue.Format("F2")}");
        Console.WriteLine($"Consumed charges={s.ConsumedSupplyRetailValue.Format("F2")}");

        Console.WriteLine($"Supply retail consumption rate={Percentage(SafeRatio(s.ConsumedSupplyRetailValue.Sum, s.SupplyRetailValue.Sum))}");

        Console.WriteLine($"Fresh equipped gear={s.GearRetailValue.Format("F2")}");
        Console.WriteLine($"Benchmark enchantment cost={s.EnchantCost.Format("F2")}");

        Console.WriteLine($"Potential boss gold={s.PotentialGoldReward.Format("F2")} (not collected)");

        Console.WriteLine("Retail equivalents are theoretical; no actual gold was spent.");
    }

    #endregion

    #region Strategy Statistics

    private static void PrintStrategyStatistics(BossBattleStats s)
    {
        PrintSection("BOSS STRATEGY EFFECTIVENESS");

        if (s.StrategyStats.Count == 0)
        {
            Console.WriteLine("No strategy observations.");
            return;
        }

        foreach (var (key, stats) in s.StrategyStats.OrderBy(pair => pair.Key.Behavior).ThenBy(pair => pair.Key.Threat))
        {
            Console.WriteLine();
            Console.WriteLine($"  {key.Behavior} / {key.Threat}");

            Console.WriteLine($"    Encounters={stats.EncountersPresent:N0}; monsters={stats.MonstersEncountered:N0}; defeated={stats.MonstersDefeated:N0}; survived={stats.MonstersSurvived:N0}");

            Console.WriteLine($"    Defeat rate={Percentage(stats.DefeatRate)}; fatal encounter rate={Percentage(stats.FatalEncounterRate)}");

            Console.WriteLine($"    Turns started={stats.TurnsStarted:N0}; actions executed={stats.ActionsExecuted:N0}");

            Console.WriteLine($"    Attack attempts={stats.AttackAttempts:N0}; landed={stats.AttacksLanded:N0}; dodged={stats.AttacksDodged:N0}; hit rate={Percentage(stats.AttackHitRate)}");

            Console.WriteLine($"    Basic/damage skill/ultimate/signature={stats.BasicAttacks}/{stats.DamageSkillsUsed}/{stats.UltimateSkillsUsed}/{stats.BossSkillsUsed}");

            Console.WriteLine($"    Resolved standard={stats.StandardDamageDealt:N0}; elemental={stats.ElementalDamageDealt:N0}; DoT={stats.DoTDamageDealt:N0}");

            Console.WriteLine($"    Actual player HP removed={stats.ActualPlayerHPDamage:N0}; actual DoT HP removed={stats.ActualDoTHPDamage:N0}");

            Console.WriteLine($"    Mean resolved damage per monster={Ratio(stats.ResolvedDamageDealt, stats.MonstersEncountered)}");

            Console.WriteLine($"    Player deaths={stats.PlayerDeathsCaused:N0}; direct={stats.DirectPlayerKills:N0}; DoT={stats.DoTPlayerKills:N0}; posthumous DoT={stats.PosthumousDoTPlayerKills:N0}");

            Console.WriteLine($"    DoT ticks={stats.DoTTicks:N0}; damaging ticks={stats.DamagingDoTTicks:N0}; posthumous ticks={stats.PosthumousDoTTicks:N0}");

            Console.WriteLine($"    Support activations={stats.SupportSkillsUsed:N0}; heal/buff/debuff={stats.HealingSkillsUsed}/{stats.BuffSkillsUsed}/{stats.DebuffSkillsUsed}");

            Console.WriteLine($"    Healing requested={stats.HealingRequested:N2}; prevented={stats.HealingPrevented:N2}; overhealing={stats.HealingOverhealing:N2}; rounding={stats.HealingRoundingAdjustment:+0.00;-0.00;0.00}; restored={stats.HealingRestored:N0}");

            Console.WriteLine($"    Healing efficiency={Percentage(SafeRatio(stats.HealingRestored, stats.HealingRequested))}");

            Console.WriteLine($"    Buff requested/applicable/applied={stats.BuffPowerRequested:N2}/{stats.BuffPowerApplicable:N2}/{stats.BuffPowerApplied:N2}");

            Console.WriteLine($"    Debuff requested/applicable/applied={stats.DebuffPowerRequested:N2}/{stats.DebuffPowerApplicable:N2}/{stats.DebuffPowerApplied:N2}");

            Console.WriteLine($"    Buff application={Percentage(SafeRatio(stats.BuffPowerApplied, stats.BuffPowerRequested))}; debuff application={Percentage(SafeRatio(stats.DebuffPowerApplied, stats.DebuffPowerRequested))}");

            Console.WriteLine("    Buff targets by stat: " + FormatDistribution(stats.BuffTargetsByStat));

            Console.WriteLine("    Debuff targets by stat: " + FormatDistribution(stats.DebuffTargetsByStat));

            Console.WriteLine("    Applied buff power by stat: " + FormatDistribution(stats.BuffPowerByStat));

            Console.WriteLine("    Applied debuff power by stat: " + FormatDistribution(stats.DebuffPowerByStat));
        }
    }

    #endregion

    #region Phase Statistics

    private static void PrintPhases(BossBattleStats s)
    {
        PrintSection("PHASE PROGRESSION");

        for (var i = 0; i < s.Phases.Length; i++)
        {
            var p = s.Phases[i];

            Console.WriteLine();
            Console.WriteLine($"  PHASE {i + 1}");

            Console.WriteLine($"    Entered={PctWithCount(p.Entered, s.Attempts)}; completed={PctWithCount(p.Completed, p.Entered)}; deaths={PctWithCount(p.Deaths, p.Entered)}; stalls={p.Stalls}; timeouts={p.Timeouts}");

            if (p.Entered == 0)
                continue;

            PrintSnapshot("Entry", p.Entry);
            PrintSnapshot("Exit ", p.Exit);

            PrintPhaseInitiative(p);
            PrintPhaseBossActivity(p);
            PrintPhaseSupport(p);
            PrintPhasePlayerActivity(p);

            Console.WriteLine();
            Console.WriteLine("    Event-based outgoing DoT:");
            PrintDoTSummary(p.ActualOutgoingDoT, "      ");

            Console.WriteLine();
            Console.WriteLine("    Event-based incoming DoT:");
            PrintDoTSummary(p.ActualIncomingDoT, "      ");
        }
    }

    private static void PrintPhaseInitiative(BossPhaseBattleStats p)
    {
        Console.WriteLine();
        Console.WriteLine("    Initiative:");

        Console.WriteLine($"      Rounds started={p.Rounds}; phase-crossing rounds={p.PhaseCrossingRounds}");

        Console.WriteLine($"      Player-first rounds={p.PlayerFirstRounds}/{p.InitiativeRounds} ({Percentage(SafeRatio(p.PlayerFirstRounds, p.InitiativeRounds))})");

        Console.WriteLine($"      Initiative ties={p.InitiativeTies}");

        Console.WriteLine($"      Mean effective speed: player={Ratio(p.PlayerSpeedTotal, p.PlayerSpeedSamples)}; boss={Ratio(p.BossSpeedTotal, p.BossSpeedSamples)}");
    }

    private static void PrintPhaseBossActivity(BossPhaseBattleStats p)
    {
        Console.WriteLine();
        Console.WriteLine("    Boss attacks:");

        Console.WriteLine($"      Attack attempts={p.Actions}; basic={p.Basic}; regular={p.Regular}; ultimate={p.Ultimate}; signature={p.Signature}");

        Console.WriteLine($"      Support-associated basic attacks={p.Support}; other={p.Other}");

        Console.WriteLine($"      Dodged attacks={p.Dodged}; dodge rate={Percentage(SafeRatio(p.Dodged, p.Actions.Sum))}");

        Console.WriteLine($"      Raw incoming damage={p.RawIncoming}");
        Console.WriteLine($"      Resolved incoming damage={p.ResolvedIncoming}");
        Console.WriteLine($"      Actual HP removed={p.ActualIncoming}; overkill={p.IncomingOverkill}");

        Console.WriteLine($"      Max actual HP removed per attack={p.MaxActionHP}");

        Console.WriteLine("      Attack skills: " + Format(p.Skills));
    }

    private static void PrintPhaseSupport(BossPhaseBattleStats p)
    {
        Console.WriteLine();
        Console.WriteLine("    Boss support:");

        Console.WriteLine($"      Support activations={p.SupportActivations}");

        Console.WriteLine($"      Healing/buff/debuff activations={p.HealingActions}/{p.BuffActions}/{p.DebuffActions}");

        Console.WriteLine($"      Healing/buff/debuff targets={p.HealingTargets} | {p.BuffTargets} | {p.DebuffTargets}");

        Console.WriteLine($"      Healing requested={p.BossHealingRequested}; prevented={p.BossHealingPrevented}; overhealing={p.BossOverhealing}");

        Console.WriteLine($"      Healing rounding={p.BossHealingRoundingAdjustment}; actual restored={p.BossHealing}");

        Console.WriteLine($"      Healing efficiency={Percentage(SafeRatio(p.BossHealing.Sum, p.BossHealingRequested.Sum))}");

        Console.WriteLine($"      Buff requested/applicable/applied={p.BuffRequested} | {p.BuffApplicable} | {p.BuffApplied}");

        Console.WriteLine($"      Debuff requested/applicable/applied={p.DebuffRequested} | {p.DebuffApplicable} | {p.DebuffApplied}");

        Console.WriteLine($"      Buff application={Percentage(SafeRatio(p.BuffApplied.Sum, p.BuffRequested.Sum))}; debuff application={Percentage(SafeRatio(p.DebuffApplied.Sum, p.DebuffRequested.Sum))}");

        Console.WriteLine($"      Modifier duration={p.ModifierDuration}");

        Console.WriteLine("      Support skills: " + Format(p.SupportSkills));

        Console.WriteLine("      Support types: " + Format(p.SupportTypes));

        Console.WriteLine("      Buff targets by stat: " + Format(p.BuffTargetsByStat));

        Console.WriteLine("      Debuff targets by stat: " + Format(p.DebuffTargetsByStat));
    }

    private static void PrintPhasePlayerActivity(BossPhaseBattleStats p)
    {
        Console.WriteLine();
        Console.WriteLine("    Player activity (round-based):");

        Console.WriteLine($"      HP lost={p.RoundHP}; max HP lost per round={p.MaxRoundHP}");

        Console.WriteLine($"      Outgoing direct/elemental/DoT={p.Direct} | {p.DirectElemental} | {p.OutDoT}");

        Console.WriteLine($"      Incoming DoT={p.InDoT}");

        Console.WriteLine($"      Basic attacks/skills/ultimates={p.PlayerAttacks} | {p.PlayerSkills} | {p.PlayerUltimates}");

        Console.WriteLine($"      Actual healing={p.Healing}");

        Console.WriteLine($"      Health/repair/resource uses={p.HealthUses} | {p.RepairUses} | {p.ResourceUses}");
    }

    private static void PrintSnapshot(string name, BossSnapshotStats s)
    {
        Console.WriteLine();
        Console.WriteLine($"    {name}:");

        Console.WriteLine($"      Player HP={s.HP} ({s.HPPct}%); resource={s.Resource} ({s.ResourcePct}%)");

        Console.WriteLine($"      Weapon/total armor durability={s.WeaponDurability} | {s.ArmorDurability}");

        Console.WriteLine($"      Charges H/D/R={s.HealthCharges} | {s.RepairCharges} | {s.ResourceCharges}");

        Console.WriteLine($"      Active effects player/boss={s.PlayerEffects} | {s.BossEffects}");

        Console.WriteLine($"      Player speed={s.PlayerSpeed}; dodge%={s.PlayerDodge}");

        Console.WriteLine($"      Boss HP={s.BossHP}; maximum HP={s.BossMaxHP}");

        Console.WriteLine($"      Boss attack/elemental/defense/resistance={s.BossAttack} | {s.BossElemental} | {s.BossDefense} | {s.BossResistance}");

        Console.WriteLine($"      Boss speed={s.BossSpeed}; dodge%={s.BossDodge}");

        Console.WriteLine("      Boss behaviors: " + FormatDistribution(s.BossBehaviors));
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

    public static void PrintFooter(int bossLevels, long battles)
    {
        Console.WriteLine();
        Console.WriteLine($"Boss levels sampled: {bossLevels}; completed observations: {battles:N0}");

        if (bossLevels == 0)
            Console.WriteLine("No campaign boss floors in the selected level range.");

        Console.WriteLine("================ END BOSS PROGRESSION ================");
    }
}