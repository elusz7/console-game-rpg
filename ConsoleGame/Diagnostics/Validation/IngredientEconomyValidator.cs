using ConsoleGame.Diagnostics.Models.Stats;

namespace ConsoleGame.Diagnostics.Validation;

public static class IngredientEconomyValidator
{
    public static void Validate(IngredientEconomyStats[] baseline, IngredientEconomyStats[] active,
        int iterations, int maximumLevel, IngredientEconomyStats[]? adaptive = null, int maxAdaptiveCraftsPerFloor = 10)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(active);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAdaptiveCraftsPerFloor);
        if (baseline.Length != maximumLevel + 1 || active.Length != maximumLevel + 1 ||
            (adaptive != null && adaptive.Length != maximumLevel + 1))
            throw new InvalidOperationException("Ingredient economy floor rows do not reconcile.");

        for (var level = 1; level <= maximumLevel; level++)
        {
            var b = baseline[level];
            var a = active[level];

            b.Validate(iterations);
            a.Validate(iterations);

            ValidatePairedDrops(level, b, a);
            ValidateBaseline(level, b);
            ValidateContinuity(level, baseline);
            ValidateContinuity(level, active);
            if (adaptive != null)
            {
                var d = adaptive[level];
                d.Validate(iterations, maxAdaptiveCraftsPerFloor, adaptive: true);
                ValidatePairedDrops(level, b, d);
                ValidateContinuity(level, adaptive);
                if (d.FullyRuned != adaptive[level - 1].FullyRuned + d.FirstFullyRuned ||
                    d.WeaponRuned < adaptive[level - 1].WeaponRuned || d.ArmorRuned < adaptive[level - 1].ArmorRuned)
                    throw new InvalidOperationException($"Level {level}: permanent equipment rune coverage regressed.");
            }
        }
    }

    private static void ValidatePairedDrops(int level, IngredientEconomyStats baseline, IngredientEconomyStats active)
    {
        if (baseline.Monsters != active.Monsters || baseline.Drops != active.Drops)
            throw new InvalidOperationException($"Level {level}: paired monster or ingredient counts do not reconcile.");

        if (baseline.IngredientDrops.Count != active.IngredientDrops.Count ||
            baseline.IngredientDrops.Any(x => active.IngredientDrops.GetValueOrDefault(x.Key) != x.Value))
            throw new InvalidOperationException($"Level {level}: paired ingredient rewards differ.");

        if (baseline.Components.Count != active.Components.Count ||
            baseline.Components.Any(x => active.Components.GetValueOrDefault(x.Key) != x.Value))
            throw new InvalidOperationException($"Level {level}: paired component distributions differ.");
    }

    private static void ValidateBaseline(int level, IngredientEconomyStats baseline)
    {
        if (baseline.Crafts != 0 || baseline.Fusions != 0 || baseline.Transmutations != 0 ||
            baseline.IngredientsConsumed != 0 || baseline.AssistedCrafts != 0)
            throw new InvalidOperationException($"Level {level}: baseline performed rune progression.");

        if (baseline.RuneCopies != 0 || baseline.WeaponOwned != 0 ||
            baseline.ArmorOwned != 0 || baseline.BothOwned != 0)
            throw new InvalidOperationException($"Level {level}: baseline unexpectedly owns runes.");
    }

    private static void ValidateContinuity(int level, IngredientEconomyStats[] rows)
    {
        var current = rows[level];
        var previous = rows[level - 1];

        if (current.StartingIngredients != previous.Ingredients)
            throw new InvalidOperationException($"Level {level}: ingredient inventory continuity failed.");

        if (current.StartingRuneCopies != previous.RuneCopies)
            throw new InvalidOperationException($"Level {level}: rune inventory continuity failed.");
    }
}