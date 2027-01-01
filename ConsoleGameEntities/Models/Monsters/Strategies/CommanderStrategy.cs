using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class CommanderStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    protected override decimal BasicAttackMultiplier => 1.0M;

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return TryOffensiveGroupBuff(context)
               ?? TryDefensiveGroupBuff(context)
               ?? TryGroupBuff(context, StatType.Speed)
               ?? TryAllyHeal(context, 0.30M)
               ?? TryOffensiveAllyBuff(context)
               ?? TryDefensiveAllyBuff(context)
               ?? TryAllyBuff(context, StatType.Speed)
               ?? TryDamageAmplifyingDebuff(monster, target)
               ?? TryOffensiveBuff(monster, target)
               ?? FinishAttack(monster, target);
    }
}