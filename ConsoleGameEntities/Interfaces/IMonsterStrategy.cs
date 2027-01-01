using ConsoleGameEntities.Models.Combat;

namespace ConsoleGameEntities.Interfaces;

public interface IMonsterStrategy
{
    AttackResolutionResult ExecuteAttack(MonsterCombatContext context);
}