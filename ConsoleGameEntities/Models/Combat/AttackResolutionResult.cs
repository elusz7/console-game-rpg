using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Combat;

/// <summary>
/// Represents the outcome of resolving an incoming attack.
/// Incoming damage retains decimal precision, while final damage
/// represents the integer amount applied to the target.
/// </summary>
public record AttackResolutionResult(
    decimal IncomingStandardDamage,
    int FinalStandardDamage,
    DamageType StandardDamageType,
    decimal IncomingElementalDamage,
    int FinalElementalDamage,
    ElementType? Element,
    bool IsDodged,
    bool IsCritical)
{
    public bool TargetDied { get; init; }

    public SkillResolutionResult? SkillResult { get; init; }
}