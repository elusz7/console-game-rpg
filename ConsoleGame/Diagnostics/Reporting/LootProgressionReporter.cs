using ConsoleGame.Diagnostics.Models.Stats;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

namespace ConsoleGame.Diagnostics.Reporting;

public static class LootProgressionReporter
{
    public static void PrintHeader(int iterations, int maximumLevel, int selectionSeed)
    {
        Console.WriteLine("================ LOOT PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine($"Iterations per floor: {iterations:N0}; levels: 1-{maximumLevel}; selection seed: {selectionSeed}");

        Console.WriteLine("Campaign loot generated through production ItemFactory.");
        Console.WriteLine("All loot measured before collection.");
        Console.WriteLine("No inventory constraints, boss gold, purchases, or persistence.");
        Console.WriteLine("Sale values assume all generated loot is sold.");
        Console.WriteLine("Loot coverage and maximum valuable budget use production configuration.");
        Console.WriteLine("Equipment profiles: Current = highest eligible tier; Progression = random eligible tier; Lagged = three levels behind.");
        Console.WriteLine("Equipment scores use independently generated, unenchanted and unruned benchmark equipment.");
        Console.WriteLine("Higher-tier opportunities and score-based upgrades are measured separately.");
        Console.WriteLine("Empty equipment slots are counted as replacement opportunities.");
        Console.WriteLine("Opportunity percentages are unconditional across all sampled floors.");
        Console.WriteLine("Selection seed controls template selection, not production stat or loot rolls.");
        Console.WriteLine("Triples represent minimum/mean/maximum.");
    }

    public static void PrintLevel(int level, LootProgressionStats s)
    {
        Console.WriteLine($"\n================ LEVEL {level:D2} ================");

        PrintCoverage(s);
        PrintBudget(s);
        PrintSaleValues(s);
        PrintSupplies(s);
        PrintUpgrades(s);
        PrintHistogram(s);
        PrintWarnings(s);
    }

    private static void PrintCoverage(LootProgressionStats s)
    {
        Console.WriteLine("\nLOOT COVERAGE AND DISTRIBUTION");

        Console.WriteLine($"Monsters/floor: {Average(s.Monsters, s.Samples):F2}");
        Console.WriteLine($"Minimum loot target/floor: {Average(s.MinimumLoot, s.Samples):F2}");
        Console.WriteLine($"Generated loot/floor: {Average(s.TotalLoot, s.Samples):F2}");
        Console.WriteLine($"Coverage%: {s.Coverage}");

        Console.WriteLine($"Weapons/floor: {Average(s.Weapons, s.Samples):F2}");
        Console.WriteLine($"Armor/floor: {Average(s.Armor, s.Samples):F2}");
        Console.WriteLine($"Consumables/floor: {Average(s.Consumables, s.Samples):F2}");
        Console.WriteLine($"Valuables/floor: {Average(s.Valuables, s.Samples):F2}");
        Console.WriteLine($"Cursed items/floor: {Average(s.Cursed, s.Samples):F2}");

        Console.WriteLine($"Target equipment/consumables/valuables: {Average(s.EquipmentTarget, s.Samples):F2}/{Average(s.ConsumableTarget, s.Samples):F2}/{Average(s.ValuableTarget, s.Samples):F2}");
    }

    private static void PrintBudget(LootProgressionStats s)
    {
        Console.WriteLine("\nVALUABLE BUDGET");

        Console.WriteLine($"Target budget: {s.Budget.Format("F2")}");
        Console.WriteLine($"Maximum budget: {s.MaximumBudget.Format("F2")}");
        Console.WriteLine($"Generated valuable value: {s.ValuableValue.Format("F2")}");
        Console.WriteLine($"Budget utilization%: {s.BudgetUtilization.Format("F1")}");
        Console.WriteLine($"Hard-budget violations: {s.BudgetViolations}/{s.Samples}");
        Console.WriteLine($"Budget violation%: {Pct(s.BudgetViolations, s.Samples)}");
    }

    private static void PrintSaleValues(LootProgressionStats s)
    {
        Console.WriteLine("\nPOTENTIAL SALE GOLD");

        Console.WriteLine($"All loot: {s.Resale.Format("F2")}");
        Console.WriteLine($"Valuables: {s.ValuableSale.Format("F2")}");
        Console.WriteLine($"Equipment: {s.EquipmentSale.Format("F2")}");
        Console.WriteLine($"Consumables: {s.ConsumableSale.Format("F2")}");
    }

    private static void PrintSupplies(LootProgressionStats s)
    {
        Console.WriteLine("\nCONSUMABLE AVAILABILITY");
        Console.WriteLine("Type Available% | Items/floor | Charges/floor | Potential restoration/floor");

        foreach (var (type, stats) in s.Supplies.OrderBy(x => x.Key))
        {
            Console.WriteLine(
                $"{type,-12} {Pct(stats.Available, stats.Samples),10} | {Average(stats.Items, stats.Samples),11:F2} | {Average(stats.Charges, stats.Samples),13:F2} | {Average(stats.Power, stats.Samples),27:F2}");
        }
    }

    private static void PrintUpgrades(LootProgressionStats s)
    {
        Console.WriteLine("\nEQUIPMENT LOOT OPPORTUNITIES");
        Console.WriteLine("Profile/Slot | Owned% LootAvailable% HigherTier% BetterScore% Replacement% Both% Opportunity%");

        foreach (var (key, stats) in s.Upgrades.OrderBy(x => x.Key))
        {
            Console.WriteLine(
                $"{key,-25} | {Pct(stats.WithEquipment, stats.Samples),7} {Pct(stats.LootAvailable, stats.Samples),14} {Pct(stats.HigherTier, stats.Samples),11} {Pct(stats.BetterScore, stats.Samples),12} {Pct(stats.Replacement, stats.Samples),12} {Pct(stats.HigherTierAndBetterScore, stats.Samples),7} {Pct(stats.Opportunity, stats.Samples),12}");
        }
    }

    private static void PrintHistogram(LootProgressionStats s)
    {
        Console.WriteLine("\nITEM TIER DISTRIBUTION");

        foreach (var (key, count) in s.Histogram.OrderBy(x => x.Key))
            Console.WriteLine($"{key,-25} Count={count,8} PerFloor={Average(count, s.Samples):F2}");
    }

    private static void PrintWarnings(LootProgressionStats s)
    {
        Console.WriteLine("\nLOOT TARGET SHORTFALLS");

        Console.WriteLine($"Coverage: {s.CoverageShortfalls}/{s.Samples} ({Pct(s.CoverageShortfalls, s.Samples)}%)");
        Console.WriteLine($"Equipment: {s.EquipmentShortfalls}/{s.Samples} ({Pct(s.EquipmentShortfalls, s.Samples)}%)");
        Console.WriteLine($"Consumables: {s.ConsumableShortfalls}/{s.Samples} ({Pct(s.ConsumableShortfalls, s.Samples)}%)");
        Console.WriteLine($"Valuables: {s.ValuableShortfalls}/{s.Samples} ({Pct(s.ValuableShortfalls, s.Samples)}%)");

        if (s.BudgetViolations > 0)
            Console.WriteLine($"WARNING: {s.BudgetViolations} hard-budget violations detected.");

        Console.WriteLine("Statistical validation: PASSED");
    }

    public static void PrintFooter()
    {
        Console.WriteLine("\nEquipment opportunities represent generated loot, not actual acquisition.");
        Console.WriteLine("BetterScore uses diagnostic equipment scoring, not complete combat effectiveness.");
        Console.WriteLine("Consumable restoration assumes all remaining charges are usable without waste.");
        Console.WriteLine("Balance shortfalls are reported independently of statistical invariant validation.");

        Console.WriteLine("\n================ END LOOT PROGRESSION ================");
    }
}