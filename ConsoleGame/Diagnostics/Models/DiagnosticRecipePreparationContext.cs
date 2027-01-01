using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

/// <summary>Recipe definitions and a lazily captured ingredient snapshot for one progression operation.
/// Refresh after a successful transaction, before preparing any further recipes.</summary>
internal sealed class DiagnosticRecipePreparationContext(Player player, DiagnosticRuneRecipeCatalog catalog)
{
    private readonly Player _player = player ?? throw new ArgumentNullException(nameof(player));
    private readonly DiagnosticRuneRecipeCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly DiagnosticRunePreparationWorkspace _workspace = new();
    private readonly HashSet<Recipe> _rejected = new(ReferenceEqualityComparer.Instance);
    private bool _inventoryCaptured;

    public void RefreshInventory()
    {
        _inventoryCaptured = false;
        _rejected.Clear();
        _workspace.Plan.Clear();
    }

    // Borrowed plan: consume synchronously before the next request/refresh.
    public bool CanPrepareRecipe(Recipe recipe, out List<int> plan)
    {
        DiagnosticProfiler.Add(ProfileCount.RuneRecipePreparationRequests);
        plan = _workspace.Plan;
        plan.Clear();
        if (_rejected.Contains(recipe))
        {
            DiagnosticProfiler.Add(ProfileCount.RuneRecipePreparationRejectedHits);
            return false;
        }

        using var profile = DiagnosticProfiler.Measure(ProfileArea.RuneRecipePreparation, allocations: true);
        var inventory = _workspace.InventoryQuantities;
        if (!_inventoryCaptured)
        {
            using var snapshotProfile = DiagnosticProfiler.Measure(ProfileArea.RuneIngredientSnapshotBuild, allocations: true);
            inventory.Clear();
            foreach (var id in _catalog.Ingredients.Keys) inventory.Add(id, 0);
            foreach (var entry in _player.Inventory.Ingredients)
                if (inventory.TryGetValue(entry.IngredientId, out var quantity))
                    inventory[entry.IngredientId] = checked(quantity + entry.Quantity);
            _inventoryCaptured = true;
        }

        var requirements = _catalog.GetRequirements(recipe);
        foreach (var requirement in requirements.Components)
        {
            if (inventory.GetValueOrDefault(requirement.IngredientId) >= requirement.Quantity) continue;
            _rejected.Add(recipe);
            return false;
        }
        if (requirements.Essences.Length == 0) return true;

        using var transmutationProfile = DiagnosticProfiler.Measure(ProfileArea.RuneTransmutationPlanning, allocations: true);
        var quantities = _workspace.HypotheticalQuantities;
        quantities.Clear();
        foreach (var essence in _catalog.Essences.Values) quantities[essence.Id] = inventory[essence.Id];
        foreach (var requirement in requirements.Essences)
            if (inventory.TryGetValue(requirement.IngredientId, out var quantity))
                quantities.TryAdd(requirement.IngredientId, quantity);

        foreach (var requirement in requirements.Essences)
        {
            if (requirement.Ingredient.EssenceRarity is not { } rarity || !EnsureEssence(rarity, requirement.Quantity, _catalog.Essences, quantities, plan))
            {
                _rejected.Add(recipe);
                plan.Clear();
                return false;
            }
            quantities[requirement.IngredientId] -= requirement.Quantity;
        }
        return true;
    }

    private static bool EnsureEssence(RarityLevel rarity, int needed,
        Dictionary<RarityLevel, Ingredient> essences, Dictionary<int, int> quantities, List<int> plan)
    {
        if (!essences.TryGetValue(rarity, out var target)) return false;

        while (quantities[target.Id] < needed)
        {
            if (rarity == RarityLevel.Common || !essences.TryGetValue(rarity - 1, out var lower))
                return false;

            if (!EnsureEssence(rarity - 1, 5, essences, quantities, plan))
                return false;

            quantities[lower.Id] -= 5;
            quantities[target.Id]++;
            plan.Add(lower.Id);
        }

        return true;
    }

}
