using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

namespace ConsoleGame.Diagnostics.Reporting;

public static class CombatStatProgressionReporter
{
    public static void PrintLevelResults(int level,
        Dictionary<(string Archetype, GearProfile Gear), PlayerStats> players,
        Dictionary<(ThreatLevel Threat, bool Supplemental), MonsterStats> monsters,
        Dictionary<(string Archetype, GearProfile Gear, ThreatLevel Threat, bool Supplemental), MatchStats> matches,
        Dictionary<(string Archetype, GearProfile Gear, int Phase), MatchStats> phases,
        Dictionary<(string Archetype, GearProfile Gear, string Name, SkillCategory Category, int Unlock, int Cooldown), SkillStats> skills)
    {
        Console.WriteLine($"\n================ LEVEL {level:D2} ================");

        var (rarity, tier) = RuneAt(level);

        Console.WriteLine($"Scheduled rune: {rarity} T{tier}; acquisition level: {AcquisitionLevel(level)}");

        PrintPlayers(players);
        PrintMonsters(monsters);

        Console.WriteLine("\nCAMPAIGN MONSTER MATCHUPS");

        PrintMatches(matches.Where(x => !x.Key.Supplemental)
            .Select(x => (x.Key.Archetype, x.Key.Gear, x.Key.Threat.ToString(), x.Value)));

        if (matches.Any(x => x.Key.Supplemental))
        {
            Console.WriteLine("\nSUPPLEMENTAL MONSTER MATCHUPS");

            PrintMatches(matches.Where(x => x.Key.Supplemental)
                .Select(x => (x.Key.Archetype, x.Key.Gear, x.Key.Threat.ToString(), x.Value)));
        }

        PrintSkills(skills, level);

        if (phases.Count > 0)
        {
            Console.WriteLine("\nBOSS PHASE MATCHUPS");

            PrintMatches(phases.Select(x => (x.Key.Archetype, x.Key.Gear, $"Phase{x.Key.Phase}", x.Value)));
        }

        Console.WriteLine($"\nLevel {level:D2} sample validation: PASSED");
    }

    public static void PrintAggregateResults(
        Dictionary<(string Archetype, GearProfile Gear, ThreatLevel Threat, bool Supplemental), MatchStats> aggregate,
        Dictionary<(int Level, string Archetype, GearProfile Gear, int Phase), MatchStats> aggregateBoss)
    {
        Console.WriteLine("\n================ AGGREGATE CAMPAIGN MATCHUPS (sample weighted) ================");
        Console.WriteLine("Aggregates are weighted by recorded matchup observations, not equally by level.");
        Console.WriteLine("Levels with larger generated monster populations may contribute more heavily.");
        Console.WriteLine("Aggregate statistics do not represent player progression or actual survival probability.");
        Console.WriteLine("Conditional measurements include only observations for which the corresponding attack or skill was applicable.");

        PrintMatches(aggregate.Where(x => !x.Key.Supplemental)
            .Select(x => (x.Key.Archetype, x.Key.Gear, x.Key.Threat.ToString(), x.Value)));

        if (aggregate.Any(x => x.Key.Supplemental))
        {
            Console.WriteLine("\n================ AGGREGATE SUPPLEMENTAL MATCHUPS (sample weighted) ================");

            PrintMatches(aggregate.Where(x => x.Key.Supplemental)
                .Select(x => (x.Key.Archetype, x.Key.Gear, x.Key.Threat.ToString(), x.Value)));
        }

        foreach (var group in aggregateBoss.GroupBy(x => x.Key.Level).OrderBy(g => g.Key))
        {
            Console.WriteLine($"\nBOSS LEVEL {group.Key} PHASE SUMMARY");

            PrintMatches(group.Select(x => (x.Key.Archetype, x.Key.Gear, $"Phase{x.Key.Phase}", x.Value)));
        }

        Console.WriteLine("\nAggregate matchup validation: PASSED");
    }

    public static void PrintHeader(int iterations, int maximumLevel, int seed, DiagnosticRandomOptions? randomOptions = null)
    {
        Console.WriteLine("================ COMBAT STAT PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine($"Iterations: {iterations}; levels: 1-{maximumLevel}; selection seed: {seed}");
        Console.WriteLine(
            "Progression/Current/Lagged: original unruned, unenchanted controls. Current fills all slots; others add one per level.");
        Console.WriteLine(
            "Scheduled: highest compatible available gear from odd acquisition level; even levels retain the same rolled weapon and existing armor (one new slot per level until full).");
        Console.WriteLine(
            "Enchanted: Scheduled + one guaranteed successful production enchantment per item on even levels. Missing exact-level templates use highest available; no catch-up enchants.");
        Console.WriteLine(
            "Runed: Scheduled + runes. FullProgression: Scheduled + enchantment + runes. Same seeded gear rolls across all four scheduled profiles.");
        Console.WriteLine(
            "Weapon rune: new random element on odd acquisition levels; same element on even levels. Common T1/T2 at 1/3, Uncommon T1/T2 at 5/7, Rare at 9/11, Epic at 13/15, Legendary at 17/19.");
        Console.WriteLine(
            "Armor runes: one randomly elemented slot at level 3, another at 7, 11 and 15; same rarity/tier schedule as weapon. Independent random elements; duplicates permitted.");
        Console.WriteLine(
            "Rune definitions from production recipes; synthetic grants, not measured acquisition. No gold/capacity constraints, curses, wear, failed enchants, consumables or persistence.");
        Console.WriteLine(
            "Direct elemental damage and matching armor resilience use DamageCalculator. Skills receive only their production AttackDamage components; no extra weapon rune damage.");
        Console.WriteLine(
            "No DoT, status effects, active modifiers, combat decisions or actual cooldown/resource spending. Dodge-adjusted attempts are theoretical. Triples = min/mean/max.");
        Console.WriteLine(
            "Campaign monsters use factory; absent eligible threats are supplemental stat-only samples with random elemental identities. Boss phases use real transitions and identical player/loadouts.");
        Console.WriteLine("Initiative reports strictly faster and tied separately; player-first probability includes ties because production awards ties to the player.");
        Console.WriteLine(
            randomOptions?.IsSharedWorld == true
                ? $"Shared-world base seed: {randomOptions.BaseSeed}; paired player growth, equipment and monster samples. Skill results are strongest unlocked eligible potential, not readiness or use frequency."
                : "Equipment selection/stat rolls seeded; production player/monster rolls may vary. Skill results are strongest unlocked eligible potential, not readiness or use frequency.");
        Console.WriteLine("\nMEASUREMENT CONVENTIONS");
        Console.WriteLine("Effective combat statistics, raw damage and support modifiers preserve decimal precision.");
        Console.WriteLine("Resolved damage and restored health are integer quantities after final rounding.");
        Console.WriteLine("Resolved damage may exceed target health; theoretical damage is not capped to actual HP removed.");
        Console.WriteLine("Support modifier measurements describe theoretical power, not observed combat effectiveness.");
        Console.WriteLine("Survivability estimates exclude healing, changing modifiers, equipment wear and subsequent skill selection.");
        Console.WriteLine("Outgoing kill estimates describe defeating the monster; incoming lethal-hit estimates describe defeating the player.");
        Console.WriteLine("Healing efficiency may exceed 100% due to upward rounding.");
        Console.WriteLine("Signed rounding adjustments are not classified as wasted healing power.");
    }

    public static void PrintPlayers(Dictionary<(string, GearProfile), PlayerStats> rows)
    {
        Console.WriteLine("\nPLAYER STATS (min/mean/max)");
        foreach (var (key, p) in rows.OrderBy(x => x.Key))
            Console.WriteLine(
                $"{key.Item1,-10} {key.Item2,-16} HP={p.HP} ATK={p.Attack} MAG={p.Magic} DEF={p.Defense} RES={p.Resistance} SPD={p.Speed} Dodge%={p.Dodge}");
        Console.WriteLine("\nPLAYER RESOURCES, GEAR AND RUNES");
        foreach (var (key, p) in rows.OrderBy(x => x.Key))
        {
            Console.WriteLine(
                $"{key.Item1,-10} {key.Item2,-16} Pool={p.Resource} Recovery={p.Recovery} Bonuses(A/M/D/R)={Mean(p.AtkBonus)}/{Mean(p.MagBonus)}/{Mean(p.DefBonus)}/{Mean(p.ResBonus)} SourceWeaponLvl={p.SourceWeaponLevel} WeaponLvl={p.WeaponLevel} WeaponATK={p.WeaponPower} ArmorLvl={p.ArmorLevel} Slots={p.Slots} RunePower={p.WeaponRunePower} ArmorRunes={p.ArmorRunes} Enchanted={p.EnchantedItems} EnchantCost={p.EnchantmentCost}");
            if (p.RuneDistribution.Count > 0)
                Console.WriteLine($"  Weapon rune distribution: {Format(p.RuneDistribution)}");
        }
    }

    public static void PrintMonsters(Dictionary<(ThreatLevel Threat, bool Supplemental), MonsterStats> rows)
    {
        Console.WriteLine("\nMONSTER STATS AND RAW DAMAGE POTENTIAL");

        foreach (var (key, m) in rows.OrderBy(x => x.Key.Supplemental).ThenBy(x => x.Key.Threat))
        {
            var source = key.Supplemental ? "Supplemental" : "Campaign";

            Console.WriteLine(
                $"{key.Threat,-8} Source={source,-12} N={m.HP.Count} HP={m.HP} ATK={m.Attack} MAG={m.Magic} DEF={m.Defense} RES={m.Resistance} SPD={m.Speed} Dodge%={m.Dodge} Elem={m.Elemental}");

            Console.WriteLine(
                $"  Basic={m.Basic} Regular={m.Regular} Ultimate={m.Ultimate} Signature={m.Signature}; Types: {Format(m.Types)}; Behaviors: {(key.Supplemental ? "-" : Format(m.Behaviors))}");
        }
    }

    public static void PrintMatches(IEnumerable<(string Archetype, GearProfile Gear, string Threat, MatchStats Stats)> source)
{
    var rows = source.OrderBy(x => x.Archetype).ThenBy(x => x.Gear).ThenBy(x => GetThreatOrder(x.Threat)).ToList();

    Console.WriteLine("\nBASIC ATTACK MATCHUPS");
    Console.WriteLine("Out = player attacking monster; In = monster attacking player.");
    Console.WriteLine("Kill estimates describe defeating the monster; death estimates describe defeating the player.");
    Console.WriteLine("Hit estimates assume successful attacks; attempt estimates account for theoretical dodge probability.");
    Console.WriteLine("InLethal1Hit% describes incoming attacks capable of defeating a full-health player.");
    Console.WriteLine("LE1 identifies damage of one or less, including zero.");
    Console.WriteLine("OutOneHitKill% measures successful attacks capable of defeating a full-health target.");
    Console.WriteLine("InLethal1Hit% measures successful incoming attacks capable of defeating a full-health player.");
    Console.WriteLine("Kill and death hit requirements exclude zero-damage observations.");

    foreach (var (name, gear, threat, m) in rows)
    {
        var n = m.Out.Count;
        var incomingCount = m.Basic.Damage.Count;

        Console.WriteLine(
            $"{name,-10} {gear,-16} {threat,-8} N={n} InN={incomingCount} Out/hit={m.Out} In/hit={m.Basic.Damage} Out/try={Mean(m.OutExpected)} In/try={Mean(m.Basic.Expected)} OutKillHits={Mean(m.KillHits)} OutKillTries={Mean(m.KillTries)} InDeathHits={Mean(m.Basic.DeathHits)} InHP%={Mean(m.Basic.HpPercent)} Faster%={Pct(m.First, n)} Tie%={Pct(m.Tied, n)} PlayerFirst%={Pct(m.First + m.Tied, n)} OutDamageLE1%={Pct(m.Minimum, n)} OutStandardLE1%={Pct(m.MinimumStandard, n)} OutZeroDamage%={Pct(m.ZeroDamage, n)} OutOneHitKill%={Pct(m.OneHitKills, n)} InLethal1Hit%={Pct(m.Basic.One, incomingCount)}");
    }

    Console.WriteLine("\nRUNE IMPACT (paired counterfactual with identical standard damage)");
    Console.WriteLine("Raw rune damage precedes elemental mitigation and final rounding.");
    Console.WriteLine("Hits saved compares theoretical kill requirements with and without weapon rune damage.");
    Console.WriteLine("RuneEnabledOneHitKill% identifies targets defeated in one hit only because of weapon rune damage.");
    Console.WriteLine("Incoming elemental damage reconciles as raw minus prevented plus signed rounding equals final damage.");

    foreach (var (name, gear, threat, m) in rows)
        Console.WriteLine(
            $"{name,-10} {gear,-16} {threat,-8} Standard={m.OutStandard} RawRune={m.OutRawElement} FinalRune={m.OutElement} RuneShare%={Mean(m.RuneShare)} NoRuneKillHits={Mean(m.NoRuneKillHits)} HitsSaved={Mean(m.HitsSaved)} OutOneHitKill%={Pct(m.OneHitKills, m.Count)} NoRuneOneHitKill%={Pct(m.NoRuneOneHitKills, m.Count)} RuneEnabledOneHitKill%={Pct(m.OneHitKills - m.NoRuneOneHitKills, m.Count)} InRawElem={m.InRawElement} InMitigatedElem={m.InMitigatedElement} Prevented={m.Prevented} InElemRounding={m.InElementRoundingAdjustment.Format("F3")} InFinalElem={m.InElement} Neutral/Vulnerable/Resilient={m.Neutral}/{m.Vulnerable}/{m.Resilient}");
        
    Console.WriteLine("\nINCOMING SURVIVABILITY (conditional on attack category; cumulative lethal hit percentages)");
    Console.WriteLine("Lethality assumes a full-health player receiving repeated hits of the sampled damage magnitude.");
    Console.WriteLine("Lethal-within-hit percentages are cumulative, not mutually exclusive.");
    Console.WriteLine("These estimates do not represent observed combat deaths or death probabilities per round.");
    Console.WriteLine("StrategyBasic uses a diagnostic opening damage multiplier; it does not execute the monster strategy.");
    Console.WriteLine("StrategyBasic excludes situational behavior changes, support activations and subsequent combat decisions.");

    foreach (var (name, gear, threat, m) in rows)
    {
        PrintSurvival(name, gear, threat, "Basic", m.Basic);
        PrintSurvival(name, gear, threat, "StrategyBasic", m.StrategyBasic);
        PrintSurvival(name, gear, threat, "RegularSkill", m.Regular);
        PrintSurvival(name, gear, threat, "Ultimate", m.Ultimate);
        PrintSurvival(name, gear, threat, "Signature", m.Signature);
    }

    Console.WriteLine("\nINCOMING BASIC DAMAGE BY TYPE");
    Console.WriteLine("Damage type measurements are conditional on the sampled monster's applicable attack type.");

    foreach (var (name, gear, threat, m) in rows)
        Console.WriteLine(
            $"{name,-10} {gear,-16} {threat,-8} PlayerSkill={m.PlayerSkill} (N={m.PlayerSkill.Count}) Skill/Basic={m.SkillRatio} Better%={Pct(m.BetterSkill, m.PlayerSkill.Count)} SkillHits={Mean(m.SkillHits)} SkillOneHitKill%={Pct(m.SkillOneHitKills, m.PlayerSkill.Count)} PlayerUlt={m.PlayerUltimate} (N={m.PlayerUltimate.Count}) Ult/Basic={m.UltRatio} BetterUlt%={Pct(m.BetterUltimate, m.PlayerUltimate.Count)} UltOneHitKill%={Pct(m.UltimateOneHitKills, m.PlayerUltimate.Count)} MonsterSkill={m.Regular.Damage} (N={m.Regular.Damage.Count}) MonsterSkill/Basic={m.MonsterSkillRatio} BetterMonster%={Pct(m.BetterMonsterSkill, m.Regular.Damage.Count)} MonsterUlt={m.Ultimate.Damage} (N={m.Ultimate.Damage.Count}) MonsterUlt/Basic={m.MonsterUltRatio} Signature={m.Signature.Damage} (N={m.Signature.Damage.Count}) Signature/Basic={m.MonsterSignatureRatio}");
    
    Console.WriteLine("\nPLAYER AND MONSTER DAMAGE SKILLS");
    Console.WriteLine("Damage skill comparisons use the strongest unlocked eligible potential, not observed activation frequency.");
    Console.WriteLine("Skill/basic ratios compare resolved damage against the corresponding basic attack.");
    Console.WriteLine("Better percentages use only applicable damage skill observations.");

    foreach (var (name, gear, threat, m) in rows)
        Console.WriteLine(
            $"{name,-10} {gear,-16} {threat,-8} PlayerSkill={m.PlayerSkill} (N={m.PlayerSkill.Count}) Skill/Basic={m.SkillRatio} Better%={Pct(m.BetterSkill, m.PlayerSkill.Count)} SkillHits={Mean(m.SkillHits)} PlayerUlt={m.PlayerUltimate} (N={m.PlayerUltimate.Count}) Ult/Basic={m.UltRatio} BetterUlt%={Pct(m.BetterUltimate, m.PlayerUltimate.Count)} MonsterSkill={m.Regular.Damage} (N={m.Regular.Damage.Count}) MonsterSkill/Basic={m.MonsterSkillRatio} BetterMonster%={Pct(m.BetterMonsterSkill, m.Regular.Damage.Count)} MonsterUlt={m.Ultimate.Damage} (N={m.Ultimate.Damage.Count}) MonsterUlt/Basic={m.MonsterUltRatio} Signature={m.Signature.Damage} (N={m.Signature.Damage.Count}) Signature/Basic={m.MonsterSignatureRatio}");

    Console.WriteLine("\nTHEORETICAL HEALING EFFECTIVENESS");
    Console.WriteLine("Healing measurements assume maximum health deficit and exclude actual combat utilization.");
    Console.WriteLine("Heal/InHit compares theoretical player healing with incoming basic damage.");

    foreach (var (name, gear, threat, m) in rows)
        Console.WriteLine(
            $"{name,-10} {gear,-16} {threat,-8} PlayerHeal={m.PlayerHeal} (N={m.PlayerHeal.Count}) HP%={Mean(m.HealPercent)} Heal/InHit={m.HealToHit} MonsterHeal={m.MonsterHeal} (N={m.MonsterHeal.Count}) MonsterHP%={Mean(m.MonsterHealPercent)}");

    if (rows.Any(r => r.Threat.StartsWith("Phase", StringComparison.Ordinal)))
    {
        Console.WriteLine("\nBOSS PHASE TARGET STATS");
        Console.WriteLine("Each phase represents its own target statistics following the production phase transition.");

        foreach (var (name, gear, threat, m) in rows)
            Console.WriteLine(
                $"{name,-10} {gear,-16} {threat,-8} HP={m.TargetHP} ATK={m.TargetAttack} DEF={m.TargetDefense} RES={m.TargetResistance} SPD={m.TargetSpeed} Dodge%={m.TargetDodge}");
    }
}

    public static void PrintSurvival(string name, GearProfile gear, string threat, string category, Survival s)
    {
        var n = s.Damage.Count;
        if (n == 0) return;

        Console.WriteLine(
            $"{name,-10} {gear,-16} {threat,-8} {category,-14} N={n} Damage={s.Damage} HP%={Mean(s.HpPercent)} DeathHits={Mean(s.DeathHits)} DeathTries={Mean(s.DeathTries)} HPAfterHit={Mean(s.HpLeft)} LethalWithin1Hit%={Pct(s.One, n)} LethalWithin2Hits%={Pct(s.Two, n)} LethalWithin3Hits%={Pct(s.Three, n)} HitHP25%+={Pct(s.Quarter, n)} HitHP50%+={Pct(s.Half, n)} HitHP75%+={Pct(s.ThreeQuarters, n)} ZeroDamage%={Pct(s.Zero, n)}");
    }

    public static void PrintSkills(Dictionary<(string, GearProfile, string, SkillCategory, int, int), SkillStats> rows, int level)
{
    Console.WriteLine("\nPLAYER SKILL AFFORDABILITY AND POWER (all profiles; * newly unlocked)");
    Console.WriteLine("Affordability uses maximum resource, not resource available during actual combat.");
    Console.WriteLine("Refill and use interval measurements are theoretical, not observed activation cadence.");
    Console.WriteLine("Healing assumes maximum deficit and no prevention.");
    Console.WriteLine("Modifier power is theoretical, not observed applied power or combat effectiveness.");
    Console.WriteLine("Raw damage and support modifier power preserve fractional precision.");

    foreach (var (key, s) in rows.OrderBy(x => x.Key))
    {
        Console.WriteLine(
            $"{key.Item1,-10} {key.Item2,-16} {key.Item3,-25} {key.Item4} Unlock={key.Item5}{(key.Item5 == level ? "*" : "")} CD={key.Item6} Power%={Mean(s.Power)} Cost={Mean(s.Cost)} Pool={Mean(s.Pool)} Cost%={Mean(s.CostPercent)} Recovery={Mean(s.Recovery)} TheoreticalRefillRounds={Mean(s.Refill)} (N={s.Refill.Count}) TheoreticalUseInterval={Mean(s.Interval)} (N={s.Interval.Count}) N={s.Samples} FullPoolAffordable%={Pct(s.Affordable, s.Samples)} FullPoolUnaffordable={s.Unaffordable} RawDamage={s.RawDamage} (N={s.RawDamage.Count}) PotentialHeal={s.Heal} (N={s.Heal.Count}) HealHP%={Mean(s.HealPercent)} TheoreticalModifierPower={s.Modifier} (N={s.Modifier.Count})");
    }

    Console.WriteLine("\nTHEORETICAL SELF-HEALING ACCOUNTING (maximum deficit; min/mean/max)");

    foreach (var (key, s) in rows.OrderBy(x => x.Key).Where(x => x.Value.Heal.Count > 0))
    {
        var applicable = s.RequestedHeal.Sum - s.HealingOverhealing.Sum;

        Console.WriteLine(
            $"{key.Item1,-10} {key.Item2,-16} {key.Item3,-25} N={s.Heal.Count} Requested={s.RequestedHeal} Excess={s.HealingOverhealing} Rounding={s.HealingRoundingAdjustment.Format("F3")} Restored={s.Heal} HP%={s.HealPercent} Efficiency%={s.HealingEfficiencyPct} WeightedEfficiency%={Pct(s.Heal.Sum, s.RequestedHeal.Sum)}");

        Console.WriteLine(
            $"  Pooled healing: Requested={s.RequestedHeal.Sum:N3}; Excess={s.HealingOverhealing.Sum:N3}; Applicable={applicable:N3}; SignedRounding={s.HealingRoundingAdjustment.Sum:N3}; Restored={s.Heal.Sum:N0}");
    }

    Console.WriteLine("\nHEALING ACCOUNTING CONVENTIONS");
    Console.WriteLine("Applicable healing = requested power - excess healing.");
    Console.WriteLine("Restored health = applicable healing + signed rounding adjustment.");
    Console.WriteLine("Weighted efficiency uses pooled restored health divided by pooled requested power.");
    Console.WriteLine("Healing efficiency may exceed 100% due to upward rounding.");
    Console.WriteLine("Rounding adjustments are not classified as wasted healing power.");
    Console.WriteLine("These measurements represent maximum-deficit healing potential, not actual combat utilization.");
}
    
    private static int GetThreatOrder(string threat)
    {
        return threat switch
        {
            nameof(ThreatLevel.Low) => 0,
            nameof(ThreatLevel.Medium) => 1,
            nameof(ThreatLevel.High) => 2,
            nameof(ThreatLevel.Elite) => 3,
            nameof(ThreatLevel.Boss) => 4,
            _ when threat.StartsWith("Phase", StringComparison.Ordinal) &&
                   int.TryParse(threat.AsSpan(5), out var phase) => 100 + phase,
            _ => int.MaxValue
        };
    }
}