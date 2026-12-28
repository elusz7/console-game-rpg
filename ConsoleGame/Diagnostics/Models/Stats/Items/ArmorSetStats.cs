using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Helpers.ArmorContributionCalculator;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Items;

public sealed class ArmorSetStats
{
    public readonly Metric Defense = new(), Resistance = new(), Cost = new(), Count = new();

    public int Samples => Count.Count;

    public void Add(List<Armor> armor)
    {
        ArgumentNullException.ThrowIfNull(armor);

        if (armor.Select(a => a.ArmorType).Distinct().Count() != armor.Count)
            throw new InvalidOperationException("Armor benchmark contains duplicate equipment slots.");

        Defense.Add(CalculateArmorContribution(armor.Select(a => a.DefensePower)));
        Resistance.Add(CalculateArmorContribution(armor.Select(a => a.Resistance)));
        Cost.Add(armor.Sum(a => a.GetBuyPrice()));
        Count.Add(armor.Count);
    }

    public void Validate(int expectedSamples, int maximumSlots)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Armor set sample count does not reconcile.");

        if (Defense.Count != Samples || Resistance.Count != Samples || Cost.Count != Samples)
            throw new InvalidOperationException("Armor set observations do not reconcile.");

        if (Samples == 0) return;

        if (Count.Minimum < 0 || Count.Maximum > maximumSlots)
            throw new InvalidOperationException("Invalid armor slot coverage.");

        if (Defense.Minimum < 0 || Resistance.Minimum < 0 || Cost.Minimum < 0)
            throw new InvalidOperationException("Negative armor benchmark statistics.");
    }
}