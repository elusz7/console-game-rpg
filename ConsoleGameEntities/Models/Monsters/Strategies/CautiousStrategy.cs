using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class CautiousStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    protected override decimal BasicAttackMultiplier => 0.8M;

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return TryOffensiveStatReduction(monster, target)
               ?? TryAllyHeal(context, 0.75M)
               ?? TryDefensiveAllyBuff(context)
               ?? TryDebuff(monster, target, StatType.Speed)
               ?? TryHeal(monster, target, 0.75M)
               ?? TryBuff(monster, target, StatType.Defense)
               ?? TryBuff(monster, target, StatType.Resistance)
               ?? TryAllyBuff(context, StatType.Speed)
               ?? TryDebuff(monster, target)
               ?? TryOffensiveAllyBuff(context)
               ?? FinishAttack(monster, target);
    }
}