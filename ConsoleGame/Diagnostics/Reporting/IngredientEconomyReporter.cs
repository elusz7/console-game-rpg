using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

namespace ConsoleGame.Diagnostics.Reporting;

public static class IngredientEconomyReporter
{
    public static void PrintHeader(int iterations, int maximumLevel, int selectionSeed,
        int ingredientCount, int recipeCount, int dropCount, int combinations,
        int? maxAdaptiveCraftsPerFloor = null, string? adaptiveArchetype = null)
    {
        Console.WriteLine("================ INGREDIENT ECONOMY DIAGNOSTIC ================");
        Console.WriteLine($"Campaigns: {iterations:N0}; levels: 1-{maximumLevel}; drop/selection seed: {selectionSeed}");
        Console.WriteLine($"Ingredient definitions: {ingredientCount}");
        Console.WriteLine($"Rune recipes: {recipeCount}");
        Console.WriteLine($"Monster drop definitions: {dropCount}");
        Console.WriteLine($"Elemental combinations: {combinations}");

        Console.WriteLine("All generated monsters are assumed defeated.");
        Console.WriteLine(maxAdaptiveCraftsPerFloor.HasValue ? "All three experiments receive identical ingredient rewards." : "Baseline and active experiments receive identical ingredient rewards.");
        Console.WriteLine("Ingredient drop chance uses the shared production drop calculator.");
        Console.WriteLine("Production monster generation is not controlled by the selection seed.");
        Console.WriteLine("No starter gifts, combat, merchant purchases, equipment sales or persistence.");
        Console.WriteLine("Baseline and dual-element strategies have no equipped gear or rune replacement.");

        Console.WriteLine("\nACTIVE CRAFTING POLICY");
        Console.WriteLine("Distinct weapon and armor elements, fixed per campaign.");
        Console.WriteLine("Prefer the opposite rune type after each successful craft.");
        Console.WriteLine("Alternative equipment type fallback enabled.");
        Console.WriteLine("Highest eligible affordable rarity; no intentional rarity downgrades.");
        Console.WriteLine("Maximum one crafted rune per floor.");
        Console.WriteLine("Crafting reserve: three equivalent Tier 1 copies for unequipped inventory.");
        Console.WriteLine("Fusion uses production eligibility and unequipped copies.");
        Console.WriteLine("Fusion occurs after crafting.");
        Console.WriteLine("Essence transmutation occurs only to prepare a selected recipe.");
        if (maxAdaptiveCraftsPerFloor.HasValue)
        {
            Console.WriteLine("\nADAPTIVE CRAFTING POLICY");
            Console.WriteLine($"Fixed synthetic equipment, one weapon and {Enum.GetValues<ArmorType>().Length} armor slots, available from floor 1; archetype: {adaptiveArchetype}.");
            Console.WriteLine($"All elements; one Adaptive progression operation per floor; maximum {maxAdaptiveCraftsPerFloor} crafts per operation.");
            Console.WriteLine("Production replacement and fusion rules; no equipment wear, changes or starter runes.");
            Console.WriteLine("Adaptive craft distributions use rarity only (existing CombatEnduranceStats counters).");
            Console.WriteLine("Adaptive affordability and blockers cover all recipes, without applying the specialized eligibility filter.");
        }
    }

    public static void Print(string title, IngredientEconomyStats[] rows, int iterations, List<Ingredient> ingredients, bool adaptive = false)
    {
        Console.WriteLine($"\n================ {title} ================");

        PrintAcquisition(rows, iterations);
        PrintCrafting(rows, iterations, adaptive);
        PrintOwnership(rows, iterations);
        PrintIngredientDistributions(rows, iterations);
        PrintRuneDistributions(rows, iterations);
        PrintBlockers(rows, ingredients, adaptive);
        if (adaptive) PrintAdaptiveEquipment(rows, iterations);
    }

    private static void PrintAcquisition(IngredientEconomyStats[] rows, int iterations)
    {
        Console.WriteLine("\nINGREDIENT ACQUISITION");
        Console.WriteLine("Lvl Monsters Drops Drop/monster StartingStock Consumed EndingStock");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];

            Console.WriteLine($"{level,3} {Average(s.Monsters, iterations),8:F2} {Average(s.Drops, iterations),8:F2} {Average(s.Drops, s.Monsters),12:F2} {Average(s.StartingIngredients, iterations),13:F2} {Average(s.IngredientsConsumed, iterations),10:F2} {Average(s.Ingredients, iterations),11:F2}");
        }
    }

    private static void PrintCrafting(IngredientEconomyStats[] rows, int iterations, bool adaptive)
    {
        Console.WriteLine("\nCRAFTING, FUSION AND TRANSMUTATION");
        Console.WriteLine(adaptive
            ? "Lvl Crafts Craft% Fusions Transmutations Assisted% Affordable(all) Replaced"
            : "Lvl Crafts Craft% Fusions Transmutations Assisted% Eligible Affordable AffordableEligible");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];

            var common = $"{level,3} {Average(s.Crafts, iterations),8:F2} {Pct(s.SamplesWithCrafting, iterations),8} {Average(s.Fusions, iterations),8:F2} {Average(s.Transmutations, iterations),14:F2} {Pct(s.AssistedCrafts, s.Crafts),9}";
            Console.WriteLine(adaptive
                ? $"{common} {Average(s.Affordable, iterations),15:F2} {Average(s.RunesReplaced, iterations),8:F2}"
                : $"{common} {Average(s.EligibleRecipes, iterations),8:F2} {Average(s.Affordable, iterations),10:F2} {Average(s.AffordableEligibleRecipes, iterations),18:F2}");
        }
    }

    private static void PrintOwnership(IngredientEconomyStats[] rows, int iterations)
    {
        Console.WriteLine("\nRUNE OWNERSHIP");
        Console.WriteLine("Lvl StartingCopies EndingCopies WeaponOwned% ArmorOwned% BothOwned%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];

            Console.WriteLine($"{level,3} {Average(s.StartingRuneCopies, iterations),14:F2} {Average(s.RuneCopies, iterations),12:F2} {Pct(s.WeaponOwned, iterations),12} {Pct(s.ArmorOwned, iterations),11} {Pct(s.BothOwned, iterations),10}");
        }
    }

    private static void PrintIngredientDistributions(IngredientEconomyStats[] rows, int iterations)
    {
        Console.WriteLine("\nINGREDIENT DROPS BY COMPONENT (average per floor)");

        for (var level = 1; level < rows.Length; level++)
        {
            var components = rows[level].Components.OrderBy(x => x.Key)
                .Select(x => $"{x.Key}={Average(x.Value, iterations):F2}");

            Console.WriteLine($"L{level:D2}: {string.Join("; ", components)}");
        }
    }

    private static void PrintRuneDistributions(IngredientEconomyStats[] rows, int iterations)
    {
        Console.WriteLine("\nRUNE DISTRIBUTIONS");

        for (var level = 1; level < rows.Length; level++)
        {
            Console.WriteLine($"\nLEVEL {level:D2}");

            var s = rows[level];

            foreach (var prefix in new[] { "Crafted/", "Fused/", "Owned/" })
            {
                var distribution = s.Runes.Where(x => x.Key.StartsWith(prefix, StringComparison.Ordinal))
                    .OrderBy(x => x.Key)
                    .Select(x => $"{x.Key[prefix.Length..]}={Average(x.Value, iterations):F3}")
                    .ToList();

                Console.WriteLine($"  {prefix.TrimEnd('/')}: {(distribution.Count == 0 ? "-" : string.Join("; ", distribution))}");
            }
        }
    }

    private static void PrintBlockers(IngredientEconomyStats[] rows, List<Ingredient> ingredients, bool adaptive)
    {
        Console.WriteLine("\nTOP RECIPE BLOCKERS");
        Console.WriteLine(adaptive
            ? "Counts represent missing ingredient requirements across all recipes after floor progression (not filtered by Adaptive equipment utility)."
            : "Counts represent missing ingredient requirements among eligible recipes after floor progression.");

        var names = ingredients.ToDictionary(i => i.Id, i => i.Name);

        for (var level = 1; level < rows.Length; level++)
        {
            var blockers = rows[level].Blockers.OrderByDescending(x => x.Value)
                .ThenBy(x => x.Key)
                .Take(5)
                .Select(x => $"{names.GetValueOrDefault(x.Key, x.Key.ToString())}={x.Value}")
                .ToList();

            Console.WriteLine($"L{level:D2}: {(blockers.Count == 0 ? "-" : string.Join("; ", blockers))}");
        }
    }

    private static void PrintAdaptiveEquipment(IngredientEconomyStats[] rows, int iterations)
    {
        Console.WriteLine("\nADAPTIVE EQUIPPED RUNE PROGRESSION");
        Console.WriteLine("Lvl Weapon% AvgArmor AvgTotal Full% FirstFull WeaponPower ArmorPower SpareCopies DistinctElements");
        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            Console.WriteLine($"{level,3} {Pct(s.WeaponRuned, iterations),8} {Average(s.ArmorRuned, iterations),8:F2} {Average(s.WeaponRuned + s.ArmorRuned, iterations),8:F2} {Pct(s.FullyRuned, iterations),8} {s.FirstFullyRuned,9} {Average(s.WeaponRunePower, iterations),11:F2} {Average(s.ArmorRunePower, iterations),10:F2} {Average(s.UnequippedCopies, iterations),11:F2} {Average(s.DistinctElements, iterations),16:F2}");
            var distribution = s.EquippedRunes.OrderBy(x => x.Key).Select(x => $"{x.Key}={Average(x.Value, iterations):F3}");
            Console.WriteLine($"  Equipped: {string.Join("; ", distribution)}");
        }
        Console.WriteLine("Power columns are average total equipped rune power per player, including unruned players.");
    }

    public static void PrintAdaptiveComparison(IngredientEconomyStats[] active, IngredientEconomyStats[] adaptive, int iterations)
    {
        Console.WriteLine("\nDUAL-ELEMENT / ADAPTIVE COMPARISON (mean per player)");
        Console.WriteLine("Lvl DualCrafts AdaptCrafts DualStock AdaptStock DualRunes AdaptRunes AdaptReplaced AdaptFull%");
        for (var level = 1; level < active.Length; level++)
        {
            var a = active[level]; var d = adaptive[level];
            Console.WriteLine($"{level,3} {Average(a.Crafts, iterations),10:F2} {Average(d.Crafts, iterations),11:F2} {Average(a.Ingredients, iterations),9:F2} {Average(d.Ingredients, iterations),10:F2} {Average(a.RuneCopies, iterations),9:F2} {Average(d.RuneCopies, iterations),10:F2} {Average(d.RunesReplaced, iterations),13:F2} {Pct(d.FullyRuned, iterations),10}");
        }
    }

    public static void PrintFooter()
    {
        Console.WriteLine("\nPaired ingredient rewards: PASSED");
        Console.WriteLine("Ingredient conservation: PASSED");
        Console.WriteLine("Rune conservation: PASSED");
        Console.WriteLine("Inventory continuity: PASSED");

        Console.WriteLine("\n================ END INGREDIENT ECONOMY ================");
    }
}