using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Helpers;

/// <summary>
/// Calculates incoming damage after applying the target's defenses.
/// </summary>
public static class DamageCalculator
{
    private const decimal MinimumStandardDamage = 1M;
    private const decimal HybridMitigationMultiplier = 0.50M;
    private const decimal ElementalResilienceMultiplier = 0.50M;
    private const decimal ElementalVulnerabilityMultiplier = 1.50M;

    #region Standard Damage

    /// <summary>
    /// Calculates damage after applying the appropriate defense or resistance.
    /// </summary>
    public static decimal CalculateStandardDamage(decimal incomingDamage, DamageType damageType, decimal defense, decimal resistance)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(incomingDamage);
        ArgumentOutOfRangeException.ThrowIfNegative(defense);
        ArgumentOutOfRangeException.ThrowIfNegative(resistance);

        if (!Enum.IsDefined(damageType))
            throw new ArgumentOutOfRangeException(nameof(damageType));

        if (incomingDamage == 0M)
            return 0M;

        var mitigation = damageType switch
        {
            DamageType.Martial => defense,
            DamageType.Magical => resistance,
            DamageType.Hybrid => Math.Max(defense, resistance) * HybridMitigationMultiplier,
            _ => throw new ArgumentOutOfRangeException(nameof(damageType))
        };

        return Math.Max(MinimumStandardDamage, incomingDamage - mitigation);
    }

    #endregion

    #region Elemental Damage

    public static decimal CalculateMonsterPrimordialDamage(decimal incomingDamage, ElementType element, ElementType? resilience, ElementType? vulnerability)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(incomingDamage);

        if (!Enum.IsDefined(element))
            throw new ArgumentOutOfRangeException(nameof(element));

        if (resilience.HasValue && !Enum.IsDefined(resilience.Value))
            throw new ArgumentOutOfRangeException(nameof(resilience));

        if (vulnerability.HasValue && !Enum.IsDefined(vulnerability.Value))
            throw new ArgumentOutOfRangeException(nameof(vulnerability));

        if (incomingDamage == 0M)
            return 0M;

        if (resilience == element)
            return incomingDamage * ElementalResilienceMultiplier;

        if (vulnerability == element)
            return incomingDamage * ElementalVulnerabilityMultiplier;

        return incomingDamage;
    }

    public static decimal CalculatePlayerPrimordialDamage(decimal incomingDamage, int resilience)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(incomingDamage);
        ArgumentOutOfRangeException.ThrowIfNegative(resilience);

        return Math.Max(0M, incomingDamage - resilience);
    }

    #endregion

    #region Combined Damage

    public static (decimal StandardDamage, decimal ElementalDamage) CalculatePlayerDamage(AttackDamage attack, PlayerDamageModifiers modifiers)
    {
        ValidateInputs(attack);
        ValidatePlayerModifiers(modifiers);

        var standardDamage = CalculateStandardDamage(attack.StandardDamage, attack.DamageType, modifiers.Defense, modifiers.Resistance);

        var elementalDamage = attack.ElementalDamage == 0M
            ? 0M
            : CalculatePlayerPrimordialDamage(attack.ElementalDamage, modifiers.ArmorResilience);

        return (standardDamage, elementalDamage);
    }

    public static (decimal StandardDamage, decimal ElementalDamage) CalculateMonsterDamage(AttackDamage attack, MonsterDamageModifiers modifiers)
    {
        ValidateInputs(attack);
        ValidateMonsterModifiers(modifiers);

        var standardDamage = CalculateStandardDamage(attack.StandardDamage, attack.DamageType, modifiers.Defense, modifiers.Resistance);

        var elementalDamage = attack.ElementalDamage == 0M
            ? 0M
            : CalculateMonsterPrimordialDamage(attack.ElementalDamage, attack.Element!.Value, modifiers.Resilience, modifiers.Vulnerability);

        return (standardDamage, elementalDamage);
    }

    #endregion

    #region Elemental Status Modifiers

    public static AttackDamage ApplyBlindedBonus(AttackDamage attack, decimal blindedBonus)
    {
        ArgumentNullException.ThrowIfNull(attack);
        ArgumentOutOfRangeException.ThrowIfNegative(blindedBonus);

        if (blindedBonus == 0M)
            return attack;

        var hasStandardDamage = attack.StandardDamage > 0M;
        var hasElementalDamage = attack.ElementalDamage > 0M;

        decimal standardBonus = 0M;
        decimal elementalBonus = 0M;

        if (hasStandardDamage && hasElementalDamage)
        {
            standardBonus = blindedBonus / 2M;
            elementalBonus = blindedBonus - standardBonus;
        }
        else if (hasStandardDamage)
        {
            standardBonus = blindedBonus;
        }
        else if (hasElementalDamage)
        {
            elementalBonus = blindedBonus;
        }

        return attack with
        {
            StandardDamage = attack.StandardDamage + standardBonus,
            ElementalDamage = attack.ElementalDamage + elementalBonus
        };
    }

    #endregion

    #region Final Damage Rounding

    /// <summary>
    /// Converts resolved decimal damage into an integer amount
    /// that can be applied to a target's health.
    /// </summary>
    public static int RoundFinalDamage(decimal damage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);

        var roundedDamage = Math.Round(damage, MidpointRounding.AwayFromZero);

        return (int)Math.Min(int.MaxValue, roundedDamage);
    }

    #endregion

    #region Validation

    /// <summary>
    /// Validates incoming damage and its damage types.
    /// </summary>
    public static void ValidateInputs(AttackDamage attack)
    {
        ArgumentNullException.ThrowIfNull(attack);

        if (attack.StandardDamage < 0M)
            throw new ArgumentOutOfRangeException(nameof(attack), "Standard damage cannot be negative.");

        if (!Enum.IsDefined(attack.DamageType))
            throw new ArgumentOutOfRangeException(nameof(attack), "Standard damage type is not defined.");

        if (attack.ElementalDamage < 0M)
            throw new ArgumentOutOfRangeException(nameof(attack), "Elemental damage cannot be negative.");

        if (attack.ElementalDamage > 0M && (attack.Element is null || !Enum.IsDefined(attack.Element.Value)))
            throw new ArgumentOutOfRangeException(nameof(attack), "Element type is not defined.");

        if (attack is { StandardDamage: 0M, ElementalDamage: 0M })
            throw new ArgumentOutOfRangeException(nameof(attack), "At least one damage component must be greater than zero.");
    }

    public static void ValidateMonsterModifiers(MonsterDamageModifiers modifiers)
    {
        ArgumentNullException.ThrowIfNull(modifiers);
        ArgumentOutOfRangeException.ThrowIfNegative(modifiers.Defense);
        ArgumentOutOfRangeException.ThrowIfNegative(modifiers.Resistance);

        if (modifiers.Resilience.HasValue && !Enum.IsDefined(modifiers.Resilience.Value))
            throw new ArgumentOutOfRangeException(nameof(modifiers), "Resilience is not defined.");

        if (modifiers.Vulnerability.HasValue && !Enum.IsDefined(modifiers.Vulnerability.Value))
            throw new ArgumentOutOfRangeException(nameof(modifiers), "Vulnerability is not defined.");
    }

    public static void ValidatePlayerModifiers(PlayerDamageModifiers modifiers)
    {
        ArgumentNullException.ThrowIfNull(modifiers);
        ArgumentOutOfRangeException.ThrowIfNegative(modifiers.Defense);
        ArgumentOutOfRangeException.ThrowIfNegative(modifiers.Resistance);
        ArgumentOutOfRangeException.ThrowIfNegative(modifiers.ArmorResilience);
    }

    #endregion
}