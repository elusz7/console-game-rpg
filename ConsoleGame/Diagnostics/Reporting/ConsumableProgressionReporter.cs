using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Items;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Reporting;

public static class ConsumableProgressionReporter
{
    public static void PrintHeader(int iterations, int maximumLevel, int selectionSeed)
    {
        Console.WriteLine("================ CONSUMABLE PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine($"Iterations: {iterations:N0}; levels: 1-{maximumLevel}; template selection seed: {selectionSeed}");

        Console.WriteLine("Triples = min/mean/max. Fresh generated consumables use production stat, value and price methods.");
        Console.WriteLine("Current = highest eligible tier; Random = uniform eligible template; Lagged = eligible pool three player levels earlier.");
        Console.WriteLine("Restoration uses production UseOn methods on independent deficits.");
        Console.WriteLine("Health retains at least 1 HP; repair retains at least 1 durability. Resource may be empty.");
        Console.WriteLine("100% deficit means maximum legal deficit, not revival or repair of broken equipment.");
        Console.WriteLine("No combat, inventory constraints, purchases, natural recovery between charges, or persistence.");
        Console.WriteLine("Merchant stock is independently sampled; not restock simulation.");
        Console.WriteLine("Selection seed controls template selection, not production randomness.");
        Console.WriteLine("Gold/unit uses allocated fresh purchase price per charge, not marginal cash payment.");
    }

    public static void PrintExactTierHeader()
    {
        Console.WriteLine("\nEXACT TEMPLATE TIERS (fresh items)");
        Console.WriteLine("Level Type         Templates | RequiredLvl | Power | Charges | TotalPower | Buy | Sell | Gold/charge | Power/gold | Weight");
    }

    public static void PrintItem(int level, ConsumableType type, string profile, ConsumableItemStats s)
    {
        Console.WriteLine(
            $"{level,2} {type,-10} {profile,-9} | {F(s.Level)} | {F(s.Power)} | {F(s.Charges)} | {F(s.Total)} | {F(s.Price)} | {F(s.Sell)} | {F(s.PricePerCharge)} | {F(s.PowerPerGold)} | {F(s.Weight)}");
    }

    public static void PrintItems(int level,
        Dictionary<(ConsumableType Type, string Profile), ConsumableItemStats> rows)
    {
        Console.WriteLine("\nGENERATED CONSUMABLES BY PROFILE");
        Console.WriteLine("Level Type         Profile | RequiredLvl | Power | Charges | TotalPower | Buy | Sell | Gold/charge | Power/gold | Weight");

        foreach (var (key, stats) in rows.OrderBy(x => x.Key.Type).ThenBy(x => x.Key.Profile))
            PrintItem(level, key.Type, key.Profile, stats);
    }

    public static void PrintUses(
        Dictionary<(ConsumableType Type, string Profile, string Target, int Deficit), ConsumableUseStats> rows)
    {
        Console.WriteLine("\nACTUAL SINGLE-CHARGE RESTORATION (independent deficit scenarios)");
        Console.WriteLine("Type Profile Target Missing% N | Capacity | Deficit | Raw%Cap | Restored | Restored%Cap | Waste%Power | Gold/unit | RecoveryRoundsEquivalent | ChargeEquivalentsToFill | ChargesToFill | Full% | AnyWaste% | WastedPower | RemainingDeficit | ZeroRestore%");

        foreach (var (key, s) in rows.OrderBy(x => x.Key.Type).ThenBy(x => x.Key.Profile)
                     .ThenBy(x => x.Key.Target).ThenBy(x => x.Key.Deficit))
        {
            Console.WriteLine(
                $"{key.Type,-10} {key.Profile,-8} {key.Target,-10} {key.Deficit,3} {s.Samples,5} | {F(s.Capacity)} | {F(s.Deficit)} | {F(s.PotentialPct)} | {F(s.Restored)} | {F(s.RestoredPct)} | {F(s.WastePct)} | {F(s.GoldPerUnit)} | {F(s.RecoveryRounds)} | {F(s.ChargeEquivalentsToFill)} | {F(s.UsesToFill)} | {Pct(s.FullRestores, s.Samples, "F1")} | {Pct(s.Wasted, s.Samples, "F1")} | {F(s.WastedPower)} | {F(s.RemainingDeficit)} | {Pct(s.ZeroRestores, s.Samples, "F1")}");
        }
    }

    public static void PrintStocks(Dictionary<ConsumableType, ConsumableStockStats> rows)
    {
        Console.WriteLine("\nMERCHANT INITIAL STOCK (conditional best tier and cheapest price; count, charges and power include zero-stock rolls)");
        Console.WriteLine("Type Rolls Available% TopTier% | Count | Charges | TotalPotentialPower | BestTier | CheapestBuy");

        foreach (var (type, s) in rows.OrderBy(x => x.Key))
        {
            Console.WriteLine(
                $"{type,-10} {s.Rolls,5} {Pct(s.Available, s.Rolls, "F1"),9} {Pct(s.TopTier, s.Rolls, "F1"),8} | {F(s.Count)} | {F(s.Charges)} | {F(s.Power)} | {F(s.BestLevel)} | {F(s.Price)}");
        }
    }

    public static void PrintFooter()
    {
        Console.WriteLine("\nChargeEquivalentsToFill = deficit/requested power; ChargesToFill = ceiling of that ratio.");
        Console.WriteLine("Both ignore effects, rounding and intervening recovery; neither simulates repeated use or available charges.");
        Console.WriteLine("RecoveryRoundsEquivalent excludes natural regeneration during the action.");
        Console.WriteLine("Repair restores one piece at a time; broken equipment cannot be repaired.");
        Console.WriteLine("No assumptions about actual combat damage, consumption frequency, or gold income.");
        Console.WriteLine("\n================ END CONSUMABLE PROGRESSION ================");
    }

    public static void PrintEfficiency(
        Dictionary<(ConsumableType Type, string Profile, string Target, int Deficit), ConsumableUseStats> rows)
    {
        Console.WriteLine("\nSINGLE-CHARGE RESTORATION EFFICIENCY");
        Console.WriteLine("Type Profile Target Missing% N | Requested | Prevented | Excess | Applicable | Rounding | Restored | DeficitRestored% | Efficiency% | WeightedEfficiency% | WeightedWaste% | GoldSpent/RestoredUnit");

        foreach (var (key, s) in rows.OrderBy(x => x.Key.Type).ThenBy(x => x.Key.Profile)
                     .ThenBy(x => x.Key.Target).ThenBy(x => x.Key.Deficit))
        {
            Console.WriteLine($"{key.Type,-10} {key.Profile,-8} {key.Target,-10} {key.Deficit,3} {s.Samples,5} | {F(s.RawPower)} | {F(s.PreventedByEffects)} | {F(s.ExcessPower)} | {F(s.ApplicablePower)} | {s.RoundingAdjustment.Format("F3")} | {F(s.Restored)} | {F(s.DeficitRestoredPct)} | {F(s.EfficiencyPct)} | {Pct(s.Restored.Sum, s.RawPower.Sum, "F2")} | {Pct(s.WastedPower.Sum, s.RawPower.Sum, "F2")} | {Ratio(s.ChargePrice.Sum, s.Restored.Sum)}");
        }

        Console.WriteLine("Efficiency% describes the minimum, mean and maximum individual restoration efficiencies.");
        Console.WriteLine("WeightedEfficiency% = total restored power divided by total requested power. WeightedWaste% uses the same denominator.");
        Console.WriteLine("Excess represents healing, repair or resource power exceeding the available deficit.");
        Console.WriteLine("Applicable + signed rounding = restored; requested = applicable + prevented + excess.");
        Console.WriteLine("GoldSpent/RestoredUnit uses allocated charge prices, including charges restoring zero; Gold/unit above is conditional on positive restoration.");
        Console.WriteLine("Independent deficit scenarios have no active combat effects. A dash denotes no observations or an undefined ratio.");
    }

    private static string F(DiagnosticMetric metric) => metric.Format("F1");
}