using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class CunningStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    protected override decimal BasicAttackMultiplier => 1.1M;

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return TryHeal(monster, target, 0.25M)
               ?? TryAdaptiveDebuff(monster, target)
               ?? TryDamageAmplifyingDebuff(monster, target)
               ?? TryOffensiveBuff(monster, target)
               ?? TryOffensiveAllyBuff(context)
               ?? TryAllyBuff(context, StatType.Speed)
               ?? TryDamageSkill(monster, target)
               ?? TryHeal(monster, target, 0.65M)
               ?? TryAllyHeal(context, 0.40M)
               ?? TryDebuff(monster, target, StatType.Speed)
               ?? TryDefensiveAllyBuff(context)
               ?? monster.MakeBasicAttack(target, GetBasicAttackMultiplier(monster));
    }

    private AttackResolutionResult? TryAdaptiveDebuff(IMonster monster, IPlayer target)
    {
        return monster.MoreMartialDamageTaken()
            ? TryDebuff(monster, target, StatType.Attack)
            : TryDebuff(monster, target, StatType.Magic);
    }
}