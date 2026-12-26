using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Merchant;

public sealed class MerchantStockStats
{
    public int Samples, Available, Exact, Top, Duplicate;

    public readonly Metric Count = new(), BestLevel = new();
    public readonly Metric Cheapest = new(), TopPrice = new();
    public readonly Metric Charges = new(), Power = new(), Value = new();

    public void Add(IEnumerable<Item> source, int level, int top)
    {
        ArgumentNullException.ThrowIfNull(source);

        var items = source.ToList();
        var consumables = items.OfType<Consumable>().ToList();

        Samples++;

        Count.Add(items.Count);
        Value.Add(items.Sum(i => i.GetBuyPrice()));
        Charges.Add(consumables.Sum(c => (long)c.Durability));
        Power.Add(consumables.Sum(PotentialPower));

        if (items.Count == 0)
            return;

        Available++;

        if (items.Any(i => i.RequiredLevel == level))
            Exact++;

        if (items.Select(i => i.Name).Distinct(StringComparer.Ordinal).Count() < items.Count)
            Duplicate++;

        BestLevel.Add(items.Max(i => i.RequiredLevel));
        Cheapest.Add(items.Min(i => i.GetBuyPrice()));

        var topItems = items.Where(i => top > 0 && i.RequiredLevel == top).ToList();

        if (topItems.Count > 0)
        {
            Top++;
            TopPrice.Add(topItems.Min(i => i.GetBuyPrice()));
        }
    }

    public void Validate(int expectedSamples)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Merchant stock samples do not reconcile.");

        Metric[] required = [Count, Value, Charges, Power];

        if (required.Any(m => m.Count != Samples))
            throw new InvalidOperationException("Required merchant stock observations do not reconcile.");

        if (Available < 0 || Available > Samples ||
            Exact < 0 || Exact > Available ||
            Top < 0 || Top > Available ||
            Duplicate < 0 || Duplicate > Available)
            throw new InvalidOperationException("Invalid merchant availability counters.");

        if (BestLevel.Count != Available || Cheapest.Count != Available || TopPrice.Count != Top)
            throw new InvalidOperationException("Conditional merchant stock observations do not reconcile.");

        if (Samples == 0) return;

        if (Count.Minimum < 0 || Value.Minimum < 0 ||
            Charges.Minimum < 0 || Power.Minimum < 0)
            throw new InvalidOperationException("Negative merchant stock measurements.");

        if (BestLevel.Count > 0 && BestLevel.Minimum <= 0)
            throw new InvalidOperationException("Invalid merchant item tier.");

        if (Cheapest.Count > 0 && Cheapest.Minimum < 0)
            throw new InvalidOperationException("Negative merchant item price.");

        if (TopPrice.Count > 0 && TopPrice.Minimum < 0)
            throw new InvalidOperationException("Negative top-tier item price.");
    }
}