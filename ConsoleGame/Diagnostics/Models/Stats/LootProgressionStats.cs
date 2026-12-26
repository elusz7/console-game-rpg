using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class LootProgressionStats
{
    public int Samples;

    public long Monsters, MinimumLoot, TotalLoot;
    public long Weapons, Armor, Consumables, Valuables, Cursed;

    public long EquipmentTarget, ConsumableTarget, ValuableTarget;

    public int CoverageShortfalls, BudgetViolations;
    public int EquipmentShortfalls, ConsumableShortfalls, ValuableShortfalls;

    public readonly Metric Budget = new(), MaximumBudget = new();
    public readonly Metric ValuableValue = new(), BudgetUtilization = new();
    public readonly Metric Resale = new(), ValuableSale = new(), EquipmentSale = new(), ConsumableSale = new();
    public readonly Metric Coverage = new();

    public readonly Dictionary<string, int> Histogram = new();
    public readonly Dictionary<string, LootUpgradeStats> Upgrades = new();

    public readonly Dictionary<ConsumableType, LootConsumableStats> Supplies =
        Enum.GetValues<ConsumableType>().ToDictionary(t => t, _ => new LootConsumableStats());

    public void Add(List<Item> loot, int monsterCount, int minimumLoot,
        decimal budget, decimal maximumBudget,
        (int Equipment, int Consumables, int Valuables) allocations)
    {
        ArgumentNullException.ThrowIfNull(loot);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monsterCount);
        ArgumentOutOfRangeException.ThrowIfNegative(minimumLoot);
        ArgumentOutOfRangeException.ThrowIfNegative(budget);

        if (maximumBudget < budget)
            throw new ArgumentOutOfRangeException(nameof(maximumBudget));

        var weapons = loot.OfType<Weapon>().ToList();
        var armor = loot.OfType<Armor>().ToList();
        var consumables = loot.OfType<Consumable>().ToList();
        var valuables = loot.OfType<Valuable>().ToList();

        var valuableValue = valuables.Sum(v => v.Value);

        Samples++;

        Monsters += monsterCount;
        MinimumLoot += minimumLoot;
        TotalLoot += loot.Count;

        Weapons += weapons.Count;
        Armor += armor.Count;
        Consumables += consumables.Count;
        Valuables += valuables.Count;

        Cursed += loot.OfType<ICursable>().Count(i => i.IsCursed());

        EquipmentTarget += allocations.Equipment;
        ConsumableTarget += allocations.Consumables;
        ValuableTarget += allocations.Valuables;

        Budget.Add(budget);
        MaximumBudget.Add(maximumBudget);
        ValuableValue.Add(valuableValue);

        if (budget > 0)
            BudgetUtilization.Add(valuableValue / budget * 100M);

        Coverage.Add(100M * loot.Count / monsterCount);

        Resale.Add(loot.Sum(i => i.GetSellPrice()));
        ValuableSale.Add(valuables.Sum(i => i.GetSellPrice()));
        EquipmentSale.Add(weapons.Sum(i => i.GetSellPrice()) + armor.Sum(i => i.GetSellPrice()));
        ConsumableSale.Add(consumables.Sum(i => i.GetSellPrice()));

        if (loot.Count < minimumLoot) CoverageShortfalls++;
        if (valuableValue > maximumBudget) BudgetViolations++;

        if (weapons.Count + armor.Count < allocations.Equipment) EquipmentShortfalls++;
        if (consumables.Count < allocations.Consumables) ConsumableShortfalls++;
        if (valuables.Count < allocations.Valuables) ValuableShortfalls++;

        foreach (var item in loot)
            Increment(Histogram, $"{item.ItemType} L{item.RequiredLevel}");

        foreach (var (type, stats) in Supplies)
            stats.Add(consumables.Where(c => c.ConsumableType == type));
    }

    public void Validate(int expectedSamples)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Loot progression samples do not reconcile.");

        Metric[] required =
        [
            Budget, MaximumBudget, ValuableValue, Coverage,
            Resale, ValuableSale, EquipmentSale, ConsumableSale
        ];

        if (required.Any(m => m.Count != Samples))
            throw new InvalidOperationException("Required loot observations do not reconcile.");

        if (BudgetUtilization.Count > Samples)
            throw new InvalidOperationException("Invalid budget utilization sample count.");

        if (Weapons < 0 || Armor < 0 || Consumables < 0 || Valuables < 0 || TotalLoot < 0)
            throw new InvalidOperationException("Negative loot quantities recorded.");

        if (TotalLoot != Weapons + Armor + Consumables + Valuables)
            throw new InvalidOperationException("Loot item categories do not reconcile.");

        if (Histogram.Values.Sum(v => (long)v) != TotalLoot)
            throw new InvalidOperationException("Loot histogram does not reconcile.");

        if (Cursed < 0 || Cursed > TotalLoot)
            throw new InvalidOperationException("Invalid cursed loot count.");

        if (CoverageShortfalls < 0 || CoverageShortfalls > Samples ||
            BudgetViolations < 0 || BudgetViolations > Samples ||
            EquipmentShortfalls < 0 || EquipmentShortfalls > Samples ||
            ConsumableShortfalls < 0 || ConsumableShortfalls > Samples ||
            ValuableShortfalls < 0 || ValuableShortfalls > Samples)
            throw new InvalidOperationException("Invalid loot shortfall counters.");

        if (MinimumLoot != EquipmentTarget + ConsumableTarget + ValuableTarget)
            throw new InvalidOperationException("Loot allocation targets do not reconcile.");

        if (Resale.Sum != ValuableSale.Sum + EquipmentSale.Sum + ConsumableSale.Sum)
            throw new InvalidOperationException("Loot resale values do not reconcile.");

        foreach (var stats in Supplies.Values)
            stats.Validate(expectedSamples);

        if (Supplies.Values.Sum(s => s.Items) != Consumables)
            throw new InvalidOperationException("Consumable loot categories do not reconcile.");

        foreach (var stats in Upgrades.Values)
            stats.Validate(expectedSamples);

        if (Samples == 0) return;

        if (Monsters <= 0 || MinimumLoot < 0)
            throw new InvalidOperationException("Invalid monster or loot allocation quantities.");

        if (Budget.Minimum < 0 || MaximumBudget.Minimum < 0 ||
            ValuableValue.Minimum < 0 || Coverage.Minimum < 0 || Resale.Minimum < 0)
            throw new InvalidOperationException("Negative loot economy measurements.");

        if (MaximumBudget.Sum < Budget.Sum)
            throw new InvalidOperationException("Maximum valuable budget is below the target budget.");
    }
}