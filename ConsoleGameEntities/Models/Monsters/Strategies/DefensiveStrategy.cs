using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class DefensiveStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    protected override decimal BasicAttackMultiplier => 0.8M;

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return TryHeal(monster, target, 0.35M)
               ?? TryDefensiveBuff(monster, target)
               ?? TryOffensiveStatReduction(monster, target)
               ?? TryHeal(monster, target, 0.80M)
               ?? TryAllyHeal(context, 0.60M)
               ?? TryDefensiveAllyBuff(context)
               ?? FinishAttack(monster, target);
    }
}