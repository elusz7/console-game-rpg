using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Items;

public sealed class ConsumableItemStats
{
    public readonly Metric Level = new(), Power = new(), Charges = new(), Total = new();
    public readonly Metric Price = new(), Sell = new(), PricePerCharge = new(), PowerPerGold = new(), Weight = new();

    public int Count => Level.Count;

    public void Add(Consumable c)
    {
        ArgumentNullException.ThrowIfNull(c);

        var price = c.GetBuyPrice();
        var potential = PotentialPower(c);

        Level.Add(c.RequiredLevel);
        Power.Add(c.Power);
        Charges.Add(c.Durability);
        Total.Add(potential);
        Price.Add(price);
        Sell.Add(c.GetSellPrice());
        Weight.Add(c.Weight);

        if (c.Durability > 0)
            PricePerCharge.Add(price / c.Durability);

        if (price > 0)
            PowerPerGold.Add(potential / price);
    }

    public void Validate(int expectedSamples)
    {
        if (Count != expectedSamples)
            throw new InvalidOperationException("Consumable item sample count does not reconcile.");

        Metric[] required = [Power, Charges, Total, Price, Sell, Weight];

        if (required.Any(m => m.Count != Count))
            throw new InvalidOperationException("Consumable item observations do not reconcile.");

        if (PricePerCharge.Count != Count || PowerPerGold.Count > Count)
            throw new InvalidOperationException("Consumable efficiency observations do not reconcile.");

        if (Count == 0) return;

        if (Level.Minimum <= 0 || Charges.Minimum <= 0 || Power.Minimum < 0 ||
            Total.Minimum < 0 || Price.Minimum < 0 || Sell.Minimum < 0 || Weight.Minimum < 0)
            throw new InvalidOperationException("Invalid generated consumable statistics.");
    }
}