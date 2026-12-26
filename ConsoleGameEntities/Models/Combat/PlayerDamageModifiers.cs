namespace ConsoleGameEntities.Models.Combat;

public record PlayerDamageModifiers(
    decimal Defense,
    decimal Resistance,
    int ArmorResilience);