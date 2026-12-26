using ConsoleGameEntities.Models.Items;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Items;

public sealed class EquipmentItemStats
{
    public readonly Metric Power = new(), Defense = new(), Resistance = new();
    public readonly Metric Buy = new(), Sell = new(), Weight = new();

    public int Count => Power.Count;

    public void Add(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        switch (item)
        {
            case Weapon weapon:
                Power.Add(weapon.AttackPower);
                break;

            case Armor armor:
                Power.Add((decimal)armor.DefensePower + armor.Resistance);
                Defense.Add(armor.DefensePower);
                Resistance.Add(armor.Resistance);
                break;

            default:
                throw new ArgumentException("Expected weapon or armor.", nameof(item));
        }

        Buy.Add(item.GetBuyPrice());
        Sell.Add(item.GetSellPrice());
        Weight.Add(item.Weight);
    }

    public void Validate(int expectedSamples, bool armor)
    {
        if (Count != expectedSamples || Buy.Count != Count || Sell.Count != Count || Weight.Count != Count)
            throw new InvalidOperationException("Equipment item observations do not reconcile.");

        var expectedArmor = armor ? Count : 0;

        if (Defense.Count != expectedArmor || Resistance.Count != expectedArmor)
            throw new InvalidOperationException("Armor contribution observations do not reconcile.");

        if (Count == 0) return;

        if (Power.Minimum < 0 || Buy.Minimum < 0 || Sell.Minimum < 0 || Weight.Minimum < 0)
            throw new InvalidOperationException("Negative equipment statistics recorded.");

        if (armor)
        {
            if (Defense.Minimum < 0 || Resistance.Minimum < 0)
                throw new InvalidOperationException("Negative armor statistics recorded.");

            if (Power.Sum != Defense.Sum + Resistance.Sum)
                throw new InvalidOperationException("Armor power components do not reconcile.");
        }
    }
}