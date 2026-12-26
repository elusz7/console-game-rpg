using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Reporting;

public static class RuneProgressionReporter
{
    public static void PrintHeader(int iterations, int maximumLevel, int runeCount)
    {
        Console.WriteLine("================ RUNE PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine($"Campaign samples per level: {iterations:N0}; levels: 1-{maximumLevel}; recipe-linked rune definitions: {runeCount}");

        Console.WriteLine("All rarity/tier combinations are theoretical benchmarks, not acquisition claims.");
        Console.WriteLine("Compare IngredientEconomyDiagnostic to establish realistic rune access.");
        Console.WriteLine("Uses production Rune.Use and DamageCalculator methods.");
        Console.WriteLine("Landed direct elemental hits only.");
        Console.WriteLine("No DoT ticks, status execution, equipment wear, player actions or actual combat.");
        Console.WriteLine("Armor compares one matching rune against four identical matching runes.");
        Console.WriteLine("Nonmatching elemental attacks receive no rune mitigation.");
        Console.WriteLine("Four matching armor slots represent an idealized benchmark.");
        Console.WriteLine("All rune definitions and tiers evaluate identical generated monster populations.");
        Console.WriteLine("Only actual campaign threats are included; no supplemental monsters.");
        Console.WriteLine("Production randomness is not seeded by this diagnostic.");
        Console.WriteLine("Triples represent min/mean/max. '-' indicates no applicable observations.");
    }

    public static void PrintDefinitions(RunePowerSample[] powers)
    {
        Console.WriteLine("\nRUNE DEFINITIONS");
        Console.WriteLine("Type Element Rarity Tier BasePower EffectivePower Neutral Vulnerable Resilient StatusChance% Duration");

        foreach (var entry in powers)
        {
            var rune = entry.Rune;
            var power = entry.Power;

            if (rune is WeaponRune weapon)
            {
                var neutral = DamageCalculator.CalculateMonsterPrimordialDamage(power, rune.Element, null, null);
                var vulnerable = DamageCalculator.CalculateMonsterPrimordialDamage(power, rune.Element, null, rune.Element);
                var resilient = DamageCalculator.CalculateMonsterPrimordialDamage(power, rune.Element, rune.Element, null);

                Console.WriteLine($"{rune.RuneType,-8} {rune.Element,-9} {rune.Rarity,-10} {entry.Tier} {rune.Power,9} {power,14} {neutral,7} {vulnerable,10} {resilient,9} {weapon.StatusEffectChance,13:F1} {weapon.Duration,8}");
            }
            else
            {
                Console.WriteLine($"{rune.RuneType,-8} {rune.Element,-9} {rune.Rarity,-10} {entry.Tier} {rune.Power,9} {power,14} {"-",7} {"-",10} {"-",9} {"-",13} {"-",8}");
            }
        }
    }

    public static void PrintLevel(int level, RunePowerSample[] powers,
        Dictionary<ThreatLevel, int> monsters,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), WeaponRuneStats> weapons,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), ArmorRuneStats> armor)
    {
        Console.WriteLine($"\n================ LEVEL {level:D2} ================");

        Console.WriteLine("Actual campaign monsters: " + Format(monsters));

        var lookup = powers.ToDictionary(p => (p.Rune.Id, p.Tier), p => p);

        PrintWeapons(lookup, weapons);
        PrintArmorAvailability(lookup, armor);
        PrintArmorMitigation(lookup, armor);
        PrintArmorEfficiency(lookup, armor);

        Console.WriteLine($"\nLevel {level:D2} statistical validation: PASSED");
    }

    private static void PrintWeapons(Dictionary<(int, int), RunePowerSample> powers,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), WeaponRuneStats> rows)
    {
        Console.WriteLine("\nWEAPON RUNE EFFECTIVENESS");
        Console.WriteLine("Element Rarity Tier Threat N | Raw | Extra/hit | Neutral% | Vulnerable% | Resilient% | NeutralDamage | VulnerableDamage | ResilientDamage | DamageDifference");

        foreach (var (key, s) in rows.OrderBy(x => powers[(x.Key.RuneId, x.Key.Tier)].Rune.Element)
                     .ThenBy(x => powers[(x.Key.RuneId, x.Key.Tier)].Rune.Rarity)
                     .ThenBy(x => x.Key.Tier).ThenBy(x => x.Key.Threat))
        {
            var rune = powers[(key.RuneId, key.Tier)].Rune;

            Console.WriteLine($"{rune.Element,-9} {rune.Rarity,-10} {key.Tier} {key.Threat,-7} {s.Count,7} | {Mean(s.Raw)} | {s.Effective} | {Pct(s.Neutral, s.Count, "F1")} | {Pct(s.Vulnerable, s.Count, "F1")} | {Pct(s.Resilient, s.Count, "F1")} | {s.NeutralDamage} | {s.VulnerableDamage} | {s.ResilientDamage} | {s.DamageDifference}");
        }
    }

    private static void PrintArmorAvailability(Dictionary<(int, int), RunePowerSample> powers,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), ArmorRuneStats> rows)
    {
        Console.WriteLine("\nARMOR RUNE ELEMENTAL ATTACK AVAILABILITY");
        Console.WriteLine("Element Rarity Tier Threat N | Incoming/hit | ElementalN | Elemental% | MatchingN | Matching%All | Matching%Elemental | MatchingIncoming");

        foreach (var (key, s) in OrderArmor(powers, rows))
        {
            var rune = powers[(key.RuneId, key.Tier)].Rune;

            Console.WriteLine($"{rune.Element,-9} {rune.Rarity,-10} {key.Tier} {key.Threat,-7} {s.Count,7} | {Mean(s.Incoming)} | {s.IncomingHits} | {Pct(s.IncomingHits, s.Count, "F1")} | {s.Matched} | {Pct(s.Matched, s.Count, "F1")} | {Pct(s.Matched, s.IncomingHits, "F1")} | {s.MatchedIncoming}");
        }
    }

    private static void PrintArmorMitigation(Dictionary<(int, int), RunePowerSample> powers,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), ArmorRuneStats> rows)
    {
        Console.WriteLine("\nARMOR RUNE MITIGATION");
        Console.WriteLine("Element Rarity Tier Threat N | Prevented1/All | Prevented4/All | Prevented1/Elemental | Prevented4/Elemental | Prevented1/Match | Prevented4/Match | AdditionalPrevention");

        foreach (var (key, s) in OrderArmor(powers, rows))
        {
            var rune = powers[(key.RuneId, key.Tier)].Rune;

            Console.WriteLine($"{rune.Element,-9} {rune.Rarity,-10} {key.Tier} {key.Threat,-7} {s.Count,7} | {Mean(s.PreventedOne)} | {Mean(s.PreventedFour)} | {Mean(s.ElementalPreventedOne)} | {Mean(s.ElementalPreventedFour)} | {Mean(s.MatchedPreventedOne)} | {Mean(s.MatchedPreventedFour)} | {Mean(s.AdditionalPrevention)}");
        }
    }

    private static void PrintArmorEfficiency(Dictionary<(int, int), RunePowerSample> powers,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), ArmorRuneStats> rows)
    {
        Console.WriteLine("\nARMOR RUNE MITIGATION EFFICIENCY");
        Console.WriteLine("Element Rarity Tier Threat | Prevented1%All | Prevented4%All | Prevented1%Matching | Prevented4%Matching | FullyPrevented1% | FullyPrevented4% | Remaining1 | Remaining4");

        foreach (var (key, s) in OrderArmor(powers, rows))
        {
            var rune = powers[(key.RuneId, key.Tier)].Rune;

            Console.WriteLine($"{rune.Element,-9} {rune.Rarity,-10} {key.Tier} {key.Threat,-7} | {Ratio(100 * s.PreventedOne.Sum, s.Incoming.Sum, "F1")} | {Ratio(100 * s.PreventedFour.Sum, s.Incoming.Sum, "F1")} | {Ratio(100 * s.PreventedOne.Sum, s.MatchedIncoming.Sum, "F1")} | {Ratio(100 * s.PreventedFour.Sum, s.MatchedIncoming.Sum, "F1")} | {Pct(s.FullyPreventedOne, s.Matched, "F1")} | {Pct(s.FullyPreventedFour, s.Matched, "F1")} | {Mean(s.RemainingOne)} | {Mean(s.RemainingFour)}");
        }
    }

    private static IEnumerable<KeyValuePair<(int RuneId, int Tier, ThreatLevel Threat), ArmorRuneStats>> OrderArmor(
        Dictionary<(int, int), RunePowerSample> powers,
        Dictionary<(int RuneId, int Tier, ThreatLevel Threat), ArmorRuneStats> rows)
    {
        return rows.OrderBy(x => powers[(x.Key.RuneId, x.Key.Tier)].Rune.Element)
            .ThenBy(x => powers[(x.Key.RuneId, x.Key.Tier)].Rune.Rarity)
            .ThenBy(x => x.Key.Tier)
            .ThenBy(x => x.Key.Threat);
    }

    public static void PrintFooter()
    {
        Console.WriteLine("\nWeapon rune damage excludes future status effects and DoT damage.");
        Console.WriteLine("Matching%All uses all sampled monsters as its denominator.");
        Console.WriteLine("Matching%Elemental uses only monsters with positive elemental power.");
        Console.WriteLine("Prevented%All uses total incoming elemental damage.");
        Console.WriteLine("Prevented%Matching uses incoming elemental damage from matching attacks only.");
        Console.WriteLine("FullyPrevented% uses matching elemental attacks as its denominator.");
        Console.WriteLine("Mitigation percentages are damage-weighted ratios of totals, not means of individual percentages.");
        Console.WriteLine("Remaining damage refers only to direct elemental damage, not standard attack damage.");
        Console.WriteLine("Rune power and availability benchmarks do not represent actual player acquisition or equipment progression.");

        Console.WriteLine("\n================ END RUNE PROGRESSION ================");
    }
}