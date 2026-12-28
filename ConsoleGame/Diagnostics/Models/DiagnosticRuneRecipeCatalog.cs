using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

/// <summary>Read-only reference definitions for the owning diagnostic DI scope.
/// Definitions must not be mutated while this catalog is in use. No player state is retained.</summary>
public sealed class DiagnosticRuneRecipeCatalog
{
    internal IReadOnlyList<Recipe> WeaponRecipes { get; }
    internal IReadOnlyList<Recipe> ArmorRecipes { get; }
    internal Dictionary<int, Ingredient> Ingredients { get; }
    internal Dictionary<RarityLevel, Ingredient> Essences { get; }
    private readonly Dictionary<Recipe, (RecipeIngredient[] Components, RecipeIngredient[] Essences)> _requirements = new(ReferenceEqualityComparer.Instance);

    public DiagnosticRuneRecipeCatalog(IEnumerable<Recipe> recipes, IEnumerable<Ingredient> ingredients)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.RuneRecipeCatalogBuild, allocations: true);
        ArgumentNullException.ThrowIfNull(recipes);
        ArgumentNullException.ThrowIfNull(ingredients);
        var ordered = recipes.ToArray();
        WeaponRecipes = Array.AsReadOnly(ordered.Where(r => r.Rune is WeaponRune).ToArray());
        ArmorRecipes = Array.AsReadOnly(ordered.Where(r => r.Rune is ArmorRune).ToArray());
        Ingredients = ingredients.ToDictionary(i => i.Id);
        Essences = Ingredients.Values.Where(i => i is { ComponentType: ComponentType.Essence, EssenceRarity: not null }).ToDictionary(i => i.EssenceRarity!.Value);
        DiagnosticProfiler.Add(ProfileCount.RuneRecipeCatalogBuilds);
    }

    internal (RecipeIngredient[] Components, RecipeIngredient[] Essences) GetRequirements(Recipe recipe)
    {
        if (_requirements.TryGetValue(recipe, out var requirements)) return requirements;
        requirements = (recipe.Ingredients.Where(i => i.Ingredient.ComponentType != ComponentType.Essence).ToArray(),
            recipe.Ingredients.Where(i => i.Ingredient.ComponentType == ComponentType.Essence).OrderByDescending(i => i.Ingredient.EssenceRarity).ToArray());
        _requirements.Add(recipe, requirements);
        return requirements;
    }
}
