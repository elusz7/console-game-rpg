using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Items;

public sealed class ConsumableStockStats
{
    public int Rolls, Available, TopTier;

    public readonly Metric Count = new(), Charges = new(), Power = new();
    public readonly Metric Price = new(), BestLevel = new();

    public void Add(List<Consumable> items, int highest)
    {
        ArgumentNullException.ThrowIfNull(items);

        Rolls++;

        Count.Add(items.Count);
        Charges.Add(items.Sum(c => (long)c.Durability));
        Power.Add(items.Sum(PotentialPower));

        if (items.Count == 0)
            return;

        Available++;

        var best = items.Max(c => c.RequiredLevel);

        BestLevel.Add(best);

        if (highest > 0 && best == highest)
            TopTier++;

        Price.Add(items.Min(c => c.GetBuyPrice()));
    }

    public void Validate(int expectedRolls)
    {
        if (Rolls != expectedRolls)
            throw new InvalidOperationException("Merchant stock roll count does not reconcile.");

        if (Count.Count != Rolls || Charges.Count != Rolls || Power.Count != Rolls)
            throw new InvalidOperationException("Merchant stock observations do not reconcile.");

        if (Available < 0 || Available > Rolls || TopTier < 0 || TopTier > Available)
            throw new InvalidOperationException("Invalid merchant availability counters.");

        if (BestLevel.Count != Available || Price.Count != Available)
            throw new InvalidOperationException("Conditional merchant observations do not reconcile.");
    }
}