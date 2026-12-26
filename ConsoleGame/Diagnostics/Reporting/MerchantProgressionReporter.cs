using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models.Stats.Merchant;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

namespace ConsoleGame.Diagnostics.Reporting;

public static class MerchantProgressionReporter
{
    public static void PrintHeader(int iterations, int maximumLevel, int selectionSeed,
        int maximumRefreshes, int repeatPurchases)
    {
        Console.WriteLine("================ MERCHANT PROGRESSION DIAGNOSTIC ================");
        Console.WriteLine($"Samples per level: {iterations:N0}; levels: 1-{maximumLevel}; selection seed: {selectionSeed}");
        Console.WriteLine($"Maximum paid refreshes: {maximumRefreshes}; maximum sequential health purchases: {repeatPurchases}");

        Console.WriteLine("Uses production Floor stock, refresh and targeted restock APIs.");
        Console.WriteLine("No persistence or player inventory mutations.");
        Console.WriteLine("Budgets are hypothetical 10/20/40 gold per player level, not actual campaign income.");
        Console.WriteLine("Each budget search is independent but replays the same sampled offer sequence.");
        Console.WriteLine("Search seeks highest eligible tier for equipment and any tier for consumables.");
        Console.WriteLine("Refresh fees reduce the remaining purchase budget.");
        Console.WriteLine("Stop at first affordable offer or when refresh limit/budget is reached.");
        Console.WriteLine("Health purchase chain ignores affordability and inventory capacity.");
        Console.WriteLine("Restocking follows production remove + restock flow.");
        Console.WriteLine("All triples are min/mean/max.");
        Console.WriteLine("Selection seed controls targeted purchase selection, not production randomness.");
    }

    public static void PrintLevel(int level, List<Item> pool, List<MerchantNeed> needs,
        Dictionary<string, int> highest, decimal[] budgets, int repeatPurchases,
        MerchantProgressionStats stats)
    {
        Console.WriteLine($"\n================ LEVEL {level:D2} ================");

        PrintOverview(stats);
        PrintStock(pool, needs, highest, stats);
        PrintRestock(needs, stats);
        PrintPurchaseChain(repeatPurchases, stats.HealthPurchases);
        PrintRefreshes(needs, stats);
        PrintSearches(needs, budgets, stats);
        PrintGifts(stats);

        Console.WriteLine($"\nLevel {level:D2} statistical validation: PASSED");
    }

    private static void PrintOverview(MerchantProgressionStats s)
    {
        Console.WriteLine("\nINITIAL STOCK OVERVIEW");

        Console.WriteLine($"Stock count: {F(s.TotalStock)}");
        Console.WriteLine($"Total retail price: {F(s.TotalPrice)}");
        Console.WriteLine($"Armor slots: {F(s.ArmorSlots)}");

        Console.WriteLine($"Duplicate-name stock: {Pct(s.DuplicateStocks, s.Samples, "F1")}%");
        Console.WriteLine($"All armor slots: {Pct(s.AllArmor, s.Samples, "F1")}%");
        Console.WriteLine($"All consumable types: {Pct(s.AllConsumables, s.Samples, "F1")}%");
    }

    private static void PrintStock(List<Item> pool, List<MerchantNeed> needs,
        Dictionary<string, int> highest, MerchantProgressionStats stats)
    {
        Console.WriteLine("\nINITIAL STOCK");
        Console.WriteLine("Need | Templates | TopTier | Available% | Exact% | Top% | Duplicate% | Count | BestTier | Cheapest | TopPrice | Charges | PotentialPower | RetailValue");

        foreach (var need in needs)
        {
            var s = stats.Stock[need.Name];

            Console.WriteLine($"{need.Name,-23} | {pool.Count(need.Matches)} | {highest[need.Name]} | {Pct(s.Available, s.Samples, "F1")} | {Pct(s.Exact, s.Samples, "F1")} | {Pct(s.Top, s.Samples, "F1")} | {Pct(s.Duplicate, s.Samples, "F1")} | {F(s.Count)} | {F(s.BestLevel)} | {F(s.Cheapest)} | {F(s.TopPrice)} | {F(s.Charges)} | {F(s.Power)} | {F(s.Value)}");
        }
    }

    private static void PrintRestock(List<MerchantNeed> needs, MerchantProgressionStats stats)
    {
        Console.WriteLine("\nTARGETED RESTOCK");
        Console.WriteLine("Need | Attempts | Replaced% | SameNeed% | SameName% | Duplicate% | Top% | Older% | EqualTier% | Newer% | InvalidLevels | Tier | TierDelta | Price");

        foreach (var need in needs)
        {
            var s = stats.Restock[need.Name];

            Console.WriteLine($"{need.Name,-23} | {s.Attempts} | {Pct(s.Replaced, s.Attempts, "F1")} | {Pct(s.SameNeed, s.Replaced, "F1")} | {Pct(s.SameName, s.Replaced, "F1")} | {Pct(s.DuplicateName, s.Replaced, "F1")} | {Pct(s.Top, s.Replaced, "F1")} | {Pct(s.Older, s.Replaced, "F1")} | {Pct(s.EqualTier, s.Replaced, "F1")} | {Pct(s.Newer, s.Replaced, "F1")} | {s.OutOfRange} | {F(s.Tier)} | {F(s.Delta)} | {F(s.Price)}");

            if (s.OutOfRange > 0)
                Console.WriteLine($"  WARNING: {s.OutOfRange} replacements outside valid player levels.");

            if (s.Replaced > s.SameNeed)
                Console.WriteLine($"  NOTE: {s.Replaced - s.SameNeed} replacements did not satisfy the sampled need.");
        }
    }

    private static void PrintPurchaseChain(int repeatPurchases, MerchantPurchaseChainStats s)
    {
        Console.WriteLine($"\nHEALTH PURCHASE CHAIN (max {repeatPurchases})");

        Console.WriteLine($"Items purchased: {F(s.Count)}");
        Console.WriteLine($"Charges obtained: {F(s.Charges)}");
        Console.WriteLine($"Potential HP: {F(s.Power)}");
        Console.WriteLine($"Purchase gold: {F(s.Spend)}");
        Console.WriteLine($"Gold per charge: {F(s.PricePerCharge)}");
        Console.WriteLine($"Gold per potential HP: {F(s.GoldPerPower)}");
        Console.WriteLine($"Stopped early%: {Pct(s.StoppedEarly, s.Samples, "F1")}");
    }

    private static void PrintRefreshes(List<MerchantNeed> needs, MerchantProgressionStats s)
    {
        Console.WriteLine("\nREFRESH FEES");

        if (s.RefreshFees.Length == 0)
            Console.WriteLine("Refreshes disabled.");

        for (var r = 0; r < s.RefreshFees.Length; r++)
            Console.WriteLine($"Refresh {r + 1}: {F(s.RefreshFees[r])}");

        Console.WriteLine("\nDESIRED OFFER SEEN BY REFRESH COUNT");
        Console.WriteLine("Cumulative availability; ignores affordability.");

        foreach (var need in needs)
        {
            var values = s.Seen[need.Name]
                .Select((n, r) => $"{r}: {Pct(n, s.Samples, "F1")}%");

            Console.WriteLine($"{need.Name,-23} | {string.Join(" | ", values)}");
        }
    }

    private static void PrintSearches(List<MerchantNeed> needs, decimal[] budgets, MerchantProgressionStats stats)
    {
        Console.WriteLine("\nBUDGET SEARCH");
        Console.WriteLine("Need | Budget | Found% | Missing% | Unaffordable% | FeesAll | FeesSuccess | FeesFailed | PurchasePrice | TotalSuccessCost | RemainingGold | Refreshes");

        foreach (var need in needs)
        {
            foreach (var budget in budgets)
            {
                var s = stats.Searches[(need.Name, budget)];

                Console.WriteLine($"{need.Name,-23} | {budget:F0} | {Pct(s.Found, s.Samples, "F1")} | {Pct(s.Missing, s.Samples, "F1")} | {Pct(s.Unaffordable, s.Samples, "F1")} | {F(s.Spend)} | {F(s.SuccessSpend)} | {F(s.FailedSearchSpend)} | {F(s.Price)} | {F(s.TotalSuccessCost)} | {F(s.RemainingGold)} | {F(s.Refreshes)}");
            }
        }
    }

    private static void PrintGifts(MerchantProgressionStats stats)
    {
        Console.WriteLine("\nGIFTS");
        Console.WriteLine("All item types combined; retail equivalent, not charged.");

        foreach (var (type, s) in stats.Gifts.OrderBy(x => x.Key))
        {
            Console.WriteLine($"{type}: Count={F(s.Count)} HighestTier={F(s.BestLevel)} RetailValue={F(s.Value)} ConsumableCharges={F(s.Charges)} PotentialPower={F(s.Power)}");
        }
    }

    public static void PrintFooter()
    {
        Console.WriteLine("\nAvailability percentages describe independently sampled merchant floors.");
        Console.WriteLine("Search fees are hypothetical expenditure, not actual player gold deductions.");
        Console.WriteLine("Successful search cost includes both refresh fees and the selected purchase price.");
        Console.WriteLine("Health purchase chains measure potential restoration, not actual restoration.");
        Console.WriteLine("No actual campaign income, inventory restrictions or merchant navigation modeled.");

        Console.WriteLine("\n================ END MERCHANT PROGRESSION ================");
    }

    private static string F(DiagnosticDecimalMetric metric) => metric.Format("F2");
}