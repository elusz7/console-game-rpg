using ConsoleGameEntities.Interfaces;

namespace ConsoleGameEntities.Models.Combat;

public sealed record MonsterCombatContext(
    IMonster Caster,
    IPlayer Target,
    IReadOnlyList<IMonster> Allies);