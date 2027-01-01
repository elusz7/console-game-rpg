using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Helpers;

public static class MonsterScalingProfileHelper
{
    public static MonsterScalingProfile FromPlayer(Player player, int referenceWeaponPower = 0)
    {
        ArgumentNullException.ThrowIfNull(player);

        return Create(player.Archetype, player.Level, player.Level, referenceWeaponPower);
    }

    public static MonsterScalingProfile FromPlayerAtLevel(Player player, int targetLevel, int referenceWeaponPower = 0)
    {
        ArgumentNullException.ThrowIfNull(player);

        return Create(player.Archetype, player.Level, targetLevel, referenceWeaponPower);
    }

    public static MonsterScalingProfile FromArchetypeTemplate(Archetype archetype, int targetLevel, int referenceWeaponPower = 0)
    {
        return Create(archetype, 1, targetLevel, referenceWeaponPower);
    }

    public static MonsterScalingProfile FromArchetypeTemplates(IEnumerable<Archetype> archetypes, int targetLevel, int referenceWeaponPower = 0)
    {
        ArgumentNullException.ThrowIfNull(archetypes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(referenceWeaponPower);

        var profiles = archetypes
            .Where(a => a.IsCore)
            .Select(a => FromArchetypeTemplate(a, targetLevel, referenceWeaponPower))
            .ToArray();

        if (profiles.Length == 0)
            throw new InvalidOperationException("Cannot calculate a shared monster scaling profile without core archetypes.");

        var baseDamage = Math.Max(1M, profiles.Average(p => p.BaseDamage));
        var maxHealth = Math.Max(1, checked((int)Math.Round(profiles.Average(p => p.MaxHealth))));

        var profile = new MonsterScalingProfile(baseDamage, maxHealth);

        profile.Validate();

        return profile;
    }

    private static MonsterScalingProfile Create(Archetype archetype, int currentLevel, int targetLevel, int referenceWeaponPower)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(currentLevel);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(referenceWeaponPower);

        if (targetLevel < currentLevel)
            throw new ArgumentOutOfRangeException(nameof(targetLevel), "Target level cannot be below the current archetype level.");

        var projectedArchetype = archetype;

        if (targetLevel > currentLevel)
        {
            projectedArchetype = archetype.Clone();

            for (var level = currentLevel; level < targetLevel; level++)
                projectedArchetype.LevelUp(level + 1);
        }

        var intrinsicDamage = projectedArchetype.ArchetypeType switch
        {
            ArchetypeType.Martial => projectedArchetype.AttackBonus + projectedArchetype.DefenseBonus,

            ArchetypeType.Magical => projectedArchetype.MagicBonus + projectedArchetype.ResistanceBonus,

            ArchetypeType.Hybrid =>
                ((projectedArchetype.AttackBonus + projectedArchetype.DefenseBonus)
                 + (projectedArchetype.MagicBonus + projectedArchetype.ResistanceBonus)) / 2M,

            _ => throw new InvalidOperationException($"Unsupported archetype type: {projectedArchetype.ArchetypeType}.")
        };

        var baseDamage = Math.Max(1M, intrinsicDamage + referenceWeaponPower);
        var maxHealth = HealthProgressionCalculator.CalculateExpectedMaxHealth(projectedArchetype.HealthBase, targetLevel);

        var profile = new MonsterScalingProfile(baseDamage, maxHealth);

        profile.Validate();

        return profile;
    }
}