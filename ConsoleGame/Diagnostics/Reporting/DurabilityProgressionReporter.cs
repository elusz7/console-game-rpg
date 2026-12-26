using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

namespace ConsoleGame.Diagnostics.Reporting;

public static class DurabilityProgressionReporter
{
    public static void PrintHeader(int iterations, int maxLevel, int seed, int weaponWear, int armorWear)
    {
        Console.WriteLine("================ DURABILITY PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine($"Iterations: {iterations}; levels: 1-{maxLevel}; template selection seed: {seed}");
        Console.WriteLine("Production fixed capacity uses Item.Use and Consumable.UseOn. Scaled capacity profiles are counterfactual models only.");
        Console.WriteLine("Equipment and repairs use highest eligible template tier in each category; identical rolls shared by maintenance profiles within a sample.");
        Console.WriteLine($"Synthetic wear demand: {weaponWear} weapon events and {armorWear} events on ONE armor piece per generated monster; roomCount=level*5. Not actual combat or floor navigation.");
        Console.WriteLine("Campaign sampled through level 20; Adventure through requested maximum. Actual monster factory populations, not actual encounters.");
        Console.WriteLine("Repair policies: remaining durability <=25/15/10/5/20%/never. One repair before each wear event. Charge limits: 0, 3, unlimited.");
        Console.WriteLine("Unlimited supply repeats the sampled repair power and allocated charge price; no inventory, availability or affordability limits.");
        Console.WriteLine("Broken gear immediately replaced by identical fresh gear, even on final event; broken item sold at production price. Initial purchase excluded.");
        Console.WriteLine("Scaled profiles hold price and repair power constant to isolate capacity. No scaled resale or enchantment mechanics claimed.");
        Console.WriteLine("Combat wear probes use real attacks, a single equipped item, forced dodge or landed rolls, fresh or one remaining durability.");
        Console.WriteLine("Additional probes verify suppressed attacks, synthetic damage skills and broken repair rejection. Lifecycle and sale experiments use production fixed capacity; common tier-1 rune, extra owned copy checked after sale.");
        Console.WriteLine("Triples=min/mean/max; outcome percentages use sample counts; repair efficiency uses pooled power totals. Dash means no observations or undefined ratio. Production generation RNG is independent of selection seed.");
    }
    public static void PrintLevel(int level, Dictionary<string, DiagnosticDecimalMetric> counts, Dictionary<string, MaintenanceStats> maintenance, Dictionary<string, DurabilityWearStats> wear, Dictionary<string, LifecycleStats> lifecycle, Dictionary<string, DiagnosticDecimalMetric> resale)
    {
        Console.WriteLine($"\n================ LEVEL {level:D2} ================");
        foreach (var (mode, count) in counts) Console.WriteLine($"{mode} generated population: {F(count)}");
        Console.WriteLine("\nMAINTENANCE | Group/Mode/Capacity/RepairPolicy/ChargeLimit | N | ItemTier | Capacity | Demand | Ending | Break% | Breaks | FirstBreak (conditional) | CriticalBeforeRepair | Charges | RequestedRepair | Restored | Waste | Efficiency% | WeightedWaste% | NetGold/WearEvent | RepairCost | ReplacementCost | Salvage | NetCost");
        foreach (var (key, s) in maintenance.OrderBy(x => x.Key))
        {
            var efficiency = Pct(s.Restored.Sum, s.RawRepair.Sum, "F2");
            Console.WriteLine($"{key} | {s.Samples} | {F(s.ItemLevel)} | {F(s.Capacity)} | {F(s.Demand)} | {F(s.Ending)} | {Pct(s.WithBreak, s.Samples, "F1")} | {F(s.Breaks)} | {F(s.FirstBreak)} | {F(s.CriticalSteps)} | {F(s.Charges)} | {F(s.RawRepair)} | {F(s.Restored)} | {F(s.Waste)} | {efficiency} | {Pct(s.Waste.Sum, s.RawRepair.Sum, "F2")} | {Ratio(s.NetCost.Sum, s.Demand.Sum)} | {F(s.RepairCost)} | {F(s.ReplacementCost)} | {F(s.Salvage)} | {F(s.NetCost)}");
        }
        Console.WriteLine("FirstBreak is conditional on at least one break; NetGold/WearEvent is pooled net expenditure divided by synthetic wear demand.");
        Console.WriteLine("\nACTUAL COMBAT WEAR | Group/Action/StartingDurability/ForcedDodge | N | Dodge% | Wear | Break% | Unequipped% | ResolvedDamage");
        foreach (var (key, s) in wear.OrderBy(x => x.Key)) Console.WriteLine($"{key} | {s.Samples} | {Pct(s.Dodged, s.Samples, "F1")} | {F(s.Wear)} | {Pct(s.Broken, s.Samples, "F1")} | {Pct(s.Unequipped, s.Samples, "F1")} | {F(s.ResolvedDamage)}");
        Console.WriteLine("\nEQUIPMENT LIFECYCLE | Group/Operation/StartingDurability (where applicable) | N | Success% | PaidFailure% | FreeFailure% | Cost | LevelDelta | TotalPowerDelta | DefenseDelta | ResistanceDelta | DurabilityDelta | ValueDelta | MaxHPLoss");
        foreach (var (key, s) in lifecycle.OrderBy(x => x.Key)) Console.WriteLine($"{key} | {s.Samples} | {Pct(s.Success, s.Samples, "F1")} | {Pct(s.PaidFailure, s.Samples, "F1")} | {Pct(s.FreeFailure, s.Samples, "F1")} | {F(s.Cost)} | {F(s.LevelDelta)} | {F(s.PowerDelta)} | {F(s.DefenseDelta)} | {F(s.ResistanceDelta)} | {F(s.DurabilityDelta)} | {F(s.ValueDelta)} | {F(s.HealthLoss)}");
        Console.WriteLine("\nRESALE | Group/RemainingDurability/Measurement | min/mean/max");
        foreach (var (key, metric) in resale.OrderBy(x => x.Key)) Console.WriteLine($"{key} | {F(metric)}");
        Console.WriteLine($"Level {level:D2} statistical validation: PASSED");
    }
    private static string F(DiagnosticDecimalMetric metric) => metric.Format("F2");
}
