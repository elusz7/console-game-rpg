using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats.Merchant;

namespace ConsoleGame.Diagnostics.Validation;

public static class MerchantProgressionValidator
{
    public static void ValidateLevel(int level, int iterations, int maximumRefreshes,
        int repeatPurchases, List<MerchantNeed> needs, decimal[] budgets,
        Dictionary<string, int> highest, MerchantProgressionStats stats)
    {
        stats.Validate(iterations, maximumRefreshes, repeatPurchases);

        var expectedNeeds = needs.Select(n => n.Name).ToHashSet();

        if (!expectedNeeds.SetEquals(stats.Stock.Keys) ||
            !expectedNeeds.SetEquals(stats.Restock.Keys) ||
            !expectedNeeds.SetEquals(stats.Seen.Keys) ||
            !expectedNeeds.SetEquals(highest.Keys))
            throw new InvalidOperationException($"Level {level}: merchant need categories do not reconcile.");

        var expectedSearches = needs.SelectMany(n => budgets.Select(b => (n.Name, b))).ToHashSet();

        if (!expectedSearches.SetEquals(stats.Searches.Keys))
            throw new InvalidOperationException($"Level {level}: merchant budget search rows do not reconcile.");

        foreach (var need in needs)
        {
            var name = need.Name;
            var stock = stats.Stock[name];
            var seen = stats.Seen[name];

            var initialDesired = name.StartsWith("Consumable ", StringComparison.Ordinal)
                ? stock.Available
                : stock.Top;

            if (seen[0] != initialDesired)
                throw new InvalidOperationException($"Level {level}/{name}: initial desired availability does not reconcile.");

            var previousFound = 0;

            foreach (var budget in budgets.OrderBy(b => b))
            {
                var search = stats.Searches[(name, budget)];

                if (search.Found > seen[^1])
                    throw new InvalidOperationException($"Level {level}/{name}: successful searches exceed observed offers.");

                if (search.Found + search.Unaffordable > seen[^1])
                    throw new InvalidOperationException($"Level {level}/{name}: desired offer encounters exceed availability.");

                if (search.Found < previousFound)
                    throw new InvalidOperationException($"Level {level}/{name}: increasing budget reduced successful searches.");

                previousFound = search.Found;
            }
        }
    }
}