using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Merchant;

public sealed class MerchantProgressionStats
{
    public int Samples, DuplicateStocks, AllArmor, AllConsumables;

    public readonly Metric TotalStock = new(), TotalPrice = new(), ArmorSlots = new();

    public Dictionary<string, MerchantStockStats> Stock { get; }

    public Dictionary<string, MerchantRestockStats> Restock { get; }

    public Dictionary<(string Need, decimal Budget), MerchantSearchStats> Searches { get; }

    public Dictionary<string, int[]> Seen { get; }

    public Metric[] RefreshFees { get; }

    public MerchantPurchaseChainStats HealthPurchases { get; } = new();

    public Dictionary<ArchetypeType, MerchantStockStats> Gifts { get; } =
        Enum.GetValues<ArchetypeType>()
            .ToDictionary(type => type, _ => new MerchantStockStats());

    public MerchantProgressionStats(List<MerchantNeed> needs, decimal[] budgets, int maximumRefreshes)
    {
        ArgumentNullException.ThrowIfNull(needs);
        ArgumentNullException.ThrowIfNull(budgets);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumRefreshes);

        Stock = needs.ToDictionary(n => n.Name, _ => new MerchantStockStats());

        Restock = needs.ToDictionary(n => n.Name, _ => new MerchantRestockStats());

        Searches = needs.SelectMany(n => budgets.Select(b => (n.Name, b)))
            .ToDictionary(k => k, _ => new MerchantSearchStats());

        Seen = needs.ToDictionary(n => n.Name, _ => new int[maximumRefreshes + 1]);

        RefreshFees = Enumerable.Range(0, maximumRefreshes)
            .Select(_ => new Metric()).ToArray();
    }

    public void RecordInitialStock(MerchantStockSnapshot stock, List<MerchantNeed> needs,
        Dictionary<string, int> highest, int level)
    {
        Samples++;

        TotalStock.Add(stock.Count);
        TotalPrice.Add(stock.TotalPrice);
        ArmorSlots.Add(stock.ArmorSlots);

        if (stock.DuplicateNames) DuplicateStocks++;
        if (stock.AllArmorSlots) AllArmor++;
        if (stock.AllConsumableTypes) AllConsumables++;

        foreach (var need in needs)
            Stock[need.Name].Add(stock.Matching(need), level, highest[need.Name]);
    }

    public void RecordRefreshFees(IReadOnlyList<int> fees)
    {
        if (fees.Count != RefreshFees.Length)
            throw new InvalidOperationException("Merchant refresh fee sequence length does not reconcile.");

        for (var r = 0; r < fees.Count; r++)
            RefreshFees[r].Add(fees[r]);
    }

    public void RecordAvailability(string need, bool[] availability)
    {
        var counts = Seen[need];

        if (counts.Length != availability.Length)
            throw new InvalidOperationException("Merchant availability sequence length does not reconcile.");

        for (var r = 0; r < availability.Length; r++)
        {
            if (r > 0 && availability[r - 1] && !availability[r])
                throw new InvalidOperationException("Cumulative merchant availability decreased.");

            if (availability[r])
                counts[r]++;
        }
    }

    public void RecordGift(ArchetypeType type, IEnumerable<Item> items, int level)
    {
        Gifts[type].Add(items, level, top: 0);
    }

    public void Validate(int iterations, int maximumRefreshes, int repeatPurchases)
    {
        if (Samples != iterations)
            throw new InvalidOperationException("Merchant progression samples do not reconcile.");

        if (TotalStock.Count != Samples || TotalPrice.Count != Samples || ArmorSlots.Count != Samples)
            throw new InvalidOperationException("Initial merchant stock observations do not reconcile.");

        if (DuplicateStocks < 0 || DuplicateStocks > Samples ||
            AllArmor < 0 || AllArmor > Samples ||
            AllConsumables < 0 || AllConsumables > Samples)
            throw new InvalidOperationException("Invalid merchant stock counters.");

        if (Samples > 0 && (TotalStock.Minimum < 0 || TotalPrice.Minimum < 0 ||
            ArmorSlots.Minimum < 0 || ArmorSlots.Maximum > Enum.GetValues<ArmorType>().Length))
            throw new InvalidOperationException("Invalid merchant stock measurements.");

        foreach (var stats in Stock.Values)
            stats.Validate(iterations);

        foreach (var stats in Restock.Values)
            stats.Validate(iterations);

        foreach (var (key, stats) in Searches)
            stats.Validate(iterations, key.Budget, maximumRefreshes);

        foreach (var stats in Gifts.Values)
            stats.Validate(iterations);

        HealthPurchases.Validate(iterations, repeatPurchases);

        if (RefreshFees.Length != maximumRefreshes)
            throw new InvalidOperationException("Merchant refresh fee rows do not reconcile.");

        if (RefreshFees.Any(m => m.Count != iterations || m.Minimum < 0))
            throw new InvalidOperationException("Merchant refresh fee samples do not reconcile.");

        foreach (var counts in Seen.Values)
        {
            if (counts.Length != maximumRefreshes + 1)
                throw new InvalidOperationException("Merchant availability rows do not reconcile.");

            for (var r = 0; r < counts.Length; r++)
            {
                if (counts[r] < 0 || counts[r] > iterations)
                    throw new InvalidOperationException("Invalid merchant availability count.");

                if (r > 0 && counts[r] < counts[r - 1])
                    throw new InvalidOperationException("Cumulative merchant availability decreased.");
            }
        }
    }
}