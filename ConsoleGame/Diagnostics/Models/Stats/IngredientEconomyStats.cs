using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticRuneProgressionHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class IngredientEconomyStats
{
    public int Samples;

    public long Monsters, Drops;
    public long Crafts, Fusions, Transmutations, AssistedCrafts, SamplesWithCrafting, RunesReplaced;
    public long EquipmentSamples, WeaponRuned, ArmorRuned, FullyRuned, FirstFullyRuned;
    public long WeaponRunePower, ArmorRunePower, UnequippedCopies, DistinctElements;
    public readonly Dictionary<string, long> EquippedRunes = new();

    public long Ingredients, IngredientsConsumed;
    public long StartingIngredients;

    public long RuneCopies, StartingRuneCopies;
    public long Affordable, EligibleRecipes, AffordableEligibleRecipes;

    public long WeaponOwned, ArmorOwned, BothOwned;

    public readonly Dictionary<ComponentType, long> Components = new();
    public readonly Dictionary<string, long> Runes = new();
    public readonly Dictionary<int, long> Blockers = new();
    public readonly Dictionary<int, long> IngredientDrops = new();

    public void BeginFloor(Player p, int monsterCount)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentOutOfRangeException.ThrowIfNegative(monsterCount);

        Samples++;
        Monsters += monsterCount;

        StartingIngredients += p.Inventory.Ingredients.Sum(i => (long)i.Quantity);
        StartingRuneCopies += p.Inventory.Runes.Sum(r => (long)r.Quantity);
    }

    public void RecordDrop(Ingredient ingredient, int quantity = 1)
    {
        ArgumentNullException.ThrowIfNull(ingredient);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);

        Drops += quantity;

        Increment(Components, ingredient.ComponentType, quantity);
        Increment(IngredientDrops, ingredient.Id, quantity);
    }

    public void RecordProgression(RuneProgressionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        result.Validate();

        Crafts += result.RunesCrafted;
        if (result.RunesCrafted > 0) SamplesWithCrafting++;
        Fusions += result.RunesFused;
        Transmutations += result.EssenceTransmutations;
        IngredientsConsumed += result.IngredientsConsumed;

        if (result.CraftedRune is { } rune)
        {
            Increment(Runes, $"Crafted/{rune.RuneType}/{rune.Rarity}");

            if (result.AssistedByTransmutation)
                AssistedCrafts++;
        }

        foreach (var (rarity, count) in result.FusedRunesByRarity)
            Increment(Runes, $"Fused/{rarity}", count);
    }

    public void RecordAdaptiveProgression(CombatEnduranceStats result, int maxCraftsPerFloor)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.RunesCrafted < 0 || result.RunesCrafted > maxCraftsPerFloor || result.RunesFused < 0 ||
            result.RunesReplaced < 0 || result.IngredientsConsumed < 0 || result.EssenceTransmutations < 0 ||
            result.RuneCraftsAssistedByTransmutation < 0 || result.RuneCraftsAssistedByTransmutation > result.RunesCrafted ||
            result.RuneCraftsAssistedByTransmutation > result.EssenceTransmutations ||
            result.CraftedRunesByRarity.Values.Sum() != result.RunesCrafted ||
            result.FusedRunesByRarity.Values.Sum() != result.RunesFused)
            throw new InvalidOperationException("Invalid Adaptive rune progression counters.");

        Crafts += result.RunesCrafted;
        if (result.RunesCrafted > 0) SamplesWithCrafting++;
        Fusions += result.RunesFused;
        Transmutations += result.EssenceTransmutations;
        IngredientsConsumed += result.IngredientsConsumed;
        AssistedCrafts += result.RuneCraftsAssistedByTransmutation;
        RunesReplaced += result.RunesReplaced;
        foreach (var (rarity, count) in result.CraftedRunesByRarity) Increment(Runes, $"Crafted/{rarity}", count);
        foreach (var (rarity, count) in result.FusedRunesByRarity) Increment(Runes, $"Fused/{rarity}", count);
    }

    public bool RecordAdaptiveEquipment(Player p)
    {
        var equipment = p.Equipment.ToList();
        var armorSlots = Enum.GetValues<ArmorType>().Length;
        if (equipment.OfType<Weapon>().Count() != 1 || equipment.OfType<Armor>().Count() != armorSlots ||
            equipment.OfType<Armor>().Select(a => a.ArmorType).Distinct().Count() != armorSlots ||
            equipment.Count != 1 + armorSlots || equipment.OfType<Item>().Any(i => i.Durability <= 0))
            throw new InvalidOperationException("Invalid controlled Adaptive equipment loadout.");

        var equipped = new HashSet<EquippedRune>(ReferenceEqualityComparer.Instance);
        var elements = new HashSet<ElementType>();
        var weaponCount = 0;
        var armorCount = 0;
        foreach (var item in equipment)
        {
            if (item.EquippedRune is not { } rune) continue;
            var owned = rune.InventoryRune;
            if (!equipped.Add(rune) || !p.Inventory.Runes.Contains(owned) || !owned.EquippedRunes.Contains(rune) ||
                rune.Tier != owned.Tier || rune.RuneId != owned.RuneId ||
                (item is Weapon w && (owned.Rune is not WeaponRune || !ReferenceEquals(rune.Weapon, w))) ||
                (item is Armor a && (owned.Rune is not ArmorRune || !ReferenceEquals(rune.Armor, a))))
                throw new InvalidOperationException("Adaptive equipped rune ownership does not reconcile.");
            if (item is Weapon) { weaponCount++; WeaponRunePower += rune.GetElementalPower(); }
            else { armorCount++; ArmorRunePower += rune.GetElementalPower(); }
            elements.Add(owned.Rune.Element);
            Increment(EquippedRunes, $"{owned.Rune.RuneType}/{owned.Rune.Element}/{owned.Rune.Rarity}/T{rune.Tier}");
        }
        foreach (var owned in p.Inventory.Runes)
        {
            if (owned.Quantity < 0 || owned.GetNumberOfUnequippedCopies() < 0 || owned.EquippedRunes.Any(r => !equipped.Contains(r)))
                throw new InvalidOperationException("Invalid Adaptive rune inventory.");
        }
        if (p.Inventory.Runes.Sum(r => r.EquippedRunes.Count) != equipped.Count)
            throw new InvalidOperationException("Adaptive equipped rune counts differ.");

        EquipmentSamples++;
        WeaponRuned += weaponCount;
        ArmorRuned += armorCount;
        UnequippedCopies += p.Inventory.Runes.Sum(r => (long)r.GetNumberOfUnequippedCopies());
        DistinctElements += elements.Count;
        var full = weaponCount == 1 && armorCount == armorSlots;
        if (full) FullyRuned++;
        return full;
    }

    public void RecordInventory(Player p, List<Recipe> candidates, RuneProgressionState? progression)
    {
        ArgumentNullException.ThrowIfNull(p);

        if (p.Inventory.Ingredients.Any(i => i.Quantity < 0) || p.Inventory.Runes.Any(r => r.Quantity < 0))
            throw new InvalidOperationException("Negative ingredient or rune inventory quantity.");
        Ingredients += p.Inventory.Ingredients.Sum(i => (long)i.Quantity);
        Affordable += candidates.Count(r => IsRecipeAffordable(p, r));

        // The specialized eligibility rule is not the Adaptive equipment-aware rule.
        // For Adaptive, report direct affordability across all recipes; do not invent an eligibility count.
        var eligible = progression == null ? new List<Recipe>() : candidates.Where(r => IsEligibleRuneRecipe(p, r, progression)).ToList();

        EligibleRecipes += eligible.Count;
        AffordableEligibleRecipes += eligible.Count(r => IsRecipeAffordable(p, r));

        var owned = p.Inventory.Runes.Where(r => r.Quantity > 0).ToList();

        RuneCopies += owned.Sum(r => (long)r.Quantity);

        var weapon = owned.Any(r => r.Rune is WeaponRune);
        var armor = owned.Any(r => r.Rune is ArmorRune);

        if (weapon) WeaponOwned++;
        if (armor) ArmorOwned++;
        if (weapon && armor) BothOwned++;

        foreach (var rune in owned)
            Increment(Runes, $"Owned/{rune.Rune.RuneType}/{rune.Rune.Rarity}/T{rune.Tier}", rune.Quantity);

        foreach (var recipe in progression == null ? candidates : eligible)
        {
            foreach (var requirement in recipe.Ingredients)
            {
                if (GetIngredientQuantity(p, requirement.IngredientId) < requirement.Quantity)
                    Increment(Blockers, requirement.IngredientId);
            }
        }
    }

    public void Validate(int expectedSamples, int maxCraftsPerSample = 1, bool adaptive = false)
    {
        if (Samples != expectedSamples)
            throw new InvalidOperationException("Ingredient economy samples do not reconcile.");

        if (Monsters < 0 || Drops < 0 || Crafts < 0 || Fusions < 0 ||
            Transmutations < 0 || IngredientsConsumed < 0)
            throw new InvalidOperationException("Negative ingredient economy counters.");

        if (StartingIngredients < 0 || Ingredients < 0 ||
            StartingRuneCopies < 0 || RuneCopies < 0)
            throw new InvalidOperationException("Negative inventory quantities recorded.");

        if (Components.Values.Sum() != Drops || IngredientDrops.Values.Sum() != Drops)
            throw new InvalidOperationException("Ingredient drop distributions do not reconcile.");

        if (Crafts > (long)Samples * maxCraftsPerSample || SamplesWithCrafting < 0 || SamplesWithCrafting > Samples ||
            SamplesWithCrafting > Crafts || Crafts > SamplesWithCrafting * maxCraftsPerSample ||
            RunesReplaced < 0 || (!adaptive && RunesReplaced != 0) || AssistedCrafts < 0 || AssistedCrafts > Crafts ||
            AssistedCrafts > Transmutations)
            throw new InvalidOperationException("Invalid crafting progression counters.");

        if (WeaponOwned < 0 || WeaponOwned > Samples ||
            ArmorOwned < 0 || ArmorOwned > Samples ||
            BothOwned < 0 || BothOwned > WeaponOwned || BothOwned > ArmorOwned)
            throw new InvalidOperationException("Invalid rune ownership counters.");

        if (WeaponOwned + ArmorOwned - BothOwned > Samples)
            throw new InvalidOperationException("Rune ownership populations do not reconcile.");

        if (AffordableEligibleRecipes > EligibleRecipes || AffordableEligibleRecipes > Affordable)
            throw new InvalidOperationException("Affordable recipe observations do not reconcile.");

        var expectedIngredients = StartingIngredients + Drops - IngredientsConsumed - 4L * Transmutations;

        if (Ingredients != expectedIngredients)
            throw new InvalidOperationException($"Ingredient conservation failed: expected {expectedIngredients}, actual {Ingredients}.");

        var expectedRunes = StartingRuneCopies + Crafts - 2L * Fusions - RunesReplaced;

        if (RuneCopies != expectedRunes)
            throw new InvalidOperationException($"Rune conservation failed: expected {expectedRunes}, actual {RuneCopies}.");

        var armorSlots = Enum.GetValues<ArmorType>().Length;
        if (adaptive && (EquipmentSamples != Samples || WeaponRuned < 0 || WeaponRuned > Samples ||
            ArmorRuned < 0 || ArmorRuned > (long)Samples * armorSlots || FullyRuned < 0 || FullyRuned > WeaponRuned ||
            FullyRuned * armorSlots > ArmorRuned || FirstFullyRuned < 0 || FirstFullyRuned > FullyRuned ||
            WeaponRunePower < 0 || ArmorRunePower < 0 || DistinctElements < 0 || DistinctElements > WeaponRuned + ArmorRuned ||
            UnequippedCopies < 0 || UnequippedCopies + WeaponRuned + ArmorRuned != RuneCopies ||
            EquippedRunes.Values.Sum() != WeaponRuned + ArmorRuned))
            throw new InvalidOperationException("Adaptive equipment statistics do not reconcile.");
        if (!adaptive && EquipmentSamples != 0)
            throw new InvalidOperationException("Unexpected equipment observations in non-Adaptive strategy.");

        var recordedCrafts = Runes.Where(x => x.Key.StartsWith("Crafted/", StringComparison.Ordinal)).Sum(x => x.Value);
        var recordedFusions = Runes.Where(x => x.Key.StartsWith("Fused/", StringComparison.Ordinal)).Sum(x => x.Value);
        var recordedOwned = Runes.Where(x => x.Key.StartsWith("Owned/", StringComparison.Ordinal)).Sum(x => x.Value);

        if (recordedCrafts != Crafts || recordedFusions != Fusions || recordedOwned != RuneCopies)
            throw new InvalidOperationException("Rune distributions do not reconcile.");
    }
}