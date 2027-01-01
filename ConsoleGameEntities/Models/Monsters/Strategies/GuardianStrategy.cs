using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class GuardianStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    protected override decimal BasicAttackMultiplier => 0.8M;

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return TryAllyHeal(context, 0.25M)
               ?? TryDefensiveAllyBuff(context)
               ?? TryOffensiveStatReduction(monster, target)
               ?? TryAllyHeal(context, 0.75M)
               ?? TryDefensiveBuff(monster, target)
               ?? TryHeal(monster, target, 0.40M)
               ?? FinishAttack(monster, target);
    }
}