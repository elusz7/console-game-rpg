using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;

namespace ConsoleGameEntities.Models.Rules;

/// <summary>Persisted fields editable through player administration. No runtime state or navigation graphs.</summary>
public sealed record PlayerDefinitionValues(string Name, int MaxHealth, int Level, int ArchetypeId, decimal Gold, decimal Capacity)
{
    public static PlayerDefinitionValues From(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        var inventory = player.Inventory ?? throw new InventoryException("A player must have an inventory.");
        return new(player.Name, player.MaxHealth, player.Level, player.ArchetypeId, inventory.Gold, inventory.Capacity);
    }
}

public static class PlayerDefinitionRules
{
    public const decimal MaximumStoredDecimal = 9999999999999999.99M;

    // Administrative input guard only, not a gameplay progression limit.
    // Loading a player reconstructs archetype progression one level at a time.
    public const int MaximumAdministrativeLevel = 1000;

    public static bool IsStoredDecimal(decimal value) =>
        value >= 0M && value <= MaximumStoredDecimal && value == Math.Round(value, 2);

    public static string? GetError(PlayerDefinitionValues values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (string.IsNullOrWhiteSpace(values.Name))
            return "Player name cannot be empty.";
        if (values.MaxHealth < 1)
            return "Maximum health must be at least 1.";
        if (values.Level is < 1 or > MaximumAdministrativeLevel)
            return $"Level must be between 1 and {MaximumAdministrativeLevel}.";
        if (values.ArchetypeId <= 0)
            return "Select a persisted archetype.";
        if (!IsStoredDecimal(values.Gold))
            return "Gold must be nonnegative and fit decimal(18,2).";
        if (!IsStoredDecimal(values.Capacity))
            return "Inventory capacity must be nonnegative and fit decimal(18,2).";

        return null;
    }

    public static void Validate(PlayerDefinitionValues values)
    {
        if (GetError(values) is { } error)
            throw new ArgumentException(error, nameof(values));
    }
}