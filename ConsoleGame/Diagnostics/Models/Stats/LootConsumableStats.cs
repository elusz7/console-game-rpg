using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class LootConsumableStats
{
    public int Samples, Available;

    public long Items, Charges, Power;

    public void Add(IEnumerable<Consumable> consumables)
    {
        ArgumentNullException.ThrowIfNull(consumables);

        var items = consumables.ToList();

        Samples++;

        if (items.Count > 0)
            Available++;

        Items += items.Count;
        Charges += items.Sum(c => (long)c.Durability);
        Power += items.Sum(PotentialPower);
    }

    public void Validate(int expectedSamples)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Loot consumable sample count does not reconcile.");

        if (Available < 0 || Available > Samples)
            throw new InvalidOperationException("Invalid consumable availability count.");

        if (Items < Available || Charges < 0 || Power < 0)
            throw new InvalidOperationException("Invalid consumable loot quantities.");

        if (Available == 0 && (Items != 0 || Charges != 0 || Power != 0))
            throw new InvalidOperationException("Consumable quantities recorded without availability.");
    }
}