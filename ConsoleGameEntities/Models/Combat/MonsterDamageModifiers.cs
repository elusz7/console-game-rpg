using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Combat;

public record MonsterDamageModifiers(
    decimal Defense,
    decimal Resistance,
    ElementType? Resilience,
    ElementType? Vulnerability);