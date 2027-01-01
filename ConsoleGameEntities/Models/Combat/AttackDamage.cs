using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Combat;

public record AttackDamage(
    decimal StandardDamage,
    DamageType DamageType,
    decimal ElementalDamage,
    ElementType? Element);