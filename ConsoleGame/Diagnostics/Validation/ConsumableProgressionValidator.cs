using ConsoleGame.Diagnostics.Models.Stats.Items;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class ConsumableProgressionValidator
{
    public static void ValidateLevel(int level, int iterations,
        Dictionary<(ConsumableType Type, string Profile), List<Consumable>> candidates,
        Dictionary<(ConsumableType Type, string Profile), ConsumableItemStats> items,
        Dictionary<(ConsumableType Type, string Profile, string Target, int Deficit), ConsumableUseStats> uses,
        Dictionary<ConsumableType, ConsumableStockStats> stocks)
    {
        var expectedRows = candidates.Count(x => x.Value.Count > 0);

        if (items.Count != expectedRows)
            throw new InvalidOperationException($"Level {level}: consumable profile rows do not reconcile.");

        foreach (var (key, templates) in candidates)
        {
            if (templates.Count == 0)
                continue;

            if (!items.TryGetValue(key, out var stats))
                throw new InvalidOperationException($"Level {level}: missing consumable profile {key}.");

            stats.Validate(iterations);

            if (stats.Level.Maximum > level)
                throw new InvalidOperationException($"Level {level}: generated consumable exceeds player level.");

            if (stats.Level.Minimum < templates.Min(c => c.RequiredLevel) ||
                stats.Level.Maximum > templates.Max(c => c.RequiredLevel))
                throw new InvalidOperationException($"Level {level}: generated consumable tier is outside its template pool.");
        }

        foreach (var (key, stats) in uses)
        {
            if (!items.ContainsKey((key.Type, key.Profile)))
                throw new InvalidOperationException($"Level {level}: restoration observations have no corresponding item profile.");

            stats.Validate();

            if (stats.Samples > iterations)
                throw new InvalidOperationException($"Level {level}: excessive restoration observations for {key}.");

            if (key.Type == ConsumableType.Durability && stats.Samples != iterations)
                throw new InvalidOperationException($"Level {level}: missing durability restoration observations for {key}.");
        }

        if (stocks.Count != Enum.GetValues<ConsumableType>().Length)
            throw new InvalidOperationException($"Level {level}: merchant stock categories do not reconcile.");

        foreach (var stats in stocks.Values)
            stats.Validate(iterations);
    }
}