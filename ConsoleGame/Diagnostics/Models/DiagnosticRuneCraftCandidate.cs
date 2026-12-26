using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

/// <summary>Ranking keys are captured before sorting, while the loadout is unchanged.</summary>
internal readonly record struct DiagnosticRuneCraftCandidate
{
    public IEquippable Item { get; }
    public Recipe Recipe { get; }
    public int TargetTier { get; }
    public long RemainingCopies { get; }
    public decimal Gain { get; }
    public int OriginalIndex { get; }
    private bool HasRune { get; }
    private bool IsTierOne { get; }
    private bool IsWeapon { get; }
    private long RankedRemainingCopies { get; }
    private int Rarity { get; }
    private int RecipeId { get; }

    // Retain the original constructor for callers and regression tests.
    public DiagnosticRuneCraftCandidate(IEquippable item, Recipe recipe, int targetTier, long remainingCopies, decimal gain, int originalIndex)
        : this(item, recipe, targetTier, remainingCopies, gain, originalIndex, item.EquippedRune != null, recipe.Rune.Rarity) { }

    internal DiagnosticRuneCraftCandidate(IEquippable item, Recipe recipe, int targetTier, long remainingCopies, decimal gain, int originalIndex, bool hasRune, RarityLevel rarity)
    {
        Item = item;
        Recipe = recipe;
        TargetTier = targetTier;
        RemainingCopies = remainingCopies;
        Gain = gain;
        OriginalIndex = originalIndex;
        HasRune = hasRune;
        IsTierOne = targetTier == 1;
        IsWeapon = item is Weapon;
        RankedRemainingCopies = IsTierOne ? 0L : remainingCopies;
        Rarity = (int)rarity;
        RecipeId = recipe.Id;
    }

    internal static readonly Comparison<DiagnosticRuneCraftCandidate> Order = static (left, right) =>
    {
        var comparison = left.HasRune.CompareTo(right.HasRune);
        if (comparison != 0) return comparison;
        comparison = right.IsTierOne.CompareTo(left.IsTierOne);
        if (comparison != 0) return comparison;
        comparison = right.IsWeapon.CompareTo(left.IsWeapon);
        if (comparison != 0) return comparison;
        comparison = left.RankedRemainingCopies.CompareTo(right.RankedRemainingCopies);
        if (comparison != 0) return comparison;
        comparison = right.Gain.CompareTo(left.Gain);
        if (comparison != 0) return comparison;
        comparison = right.Rarity.CompareTo(left.Rarity);
        if (comparison != 0) return comparison;
        comparison = left.RecipeId.CompareTo(right.RecipeId);
        return comparison != 0 ? comparison : left.OriginalIndex.CompareTo(right.OriginalIndex);
    };
}
