using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class OffensiveStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    protected override decimal BasicAttackMultiplier => 1.2M;

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return TryOffensiveBuff(monster, target)
               ?? TryOffensiveAllyBuff(context)
               ?? TryDamageAmplifyingDebuff(monster, target)
               ?? TryDamageSkill(monster, target)
               ?? TryHeal(monster, target, 0.50M)
               ?? TryAllyBuff(context, StatType.Speed)
               ?? TryAllyHeal(context, 0.30M)
               ?? monster.MakeBasicAttack(target, GetBasicAttackMultiplier(monster));
    }
}