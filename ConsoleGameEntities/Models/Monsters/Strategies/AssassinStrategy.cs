using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class AssassinStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    protected override decimal BasicAttackMultiplier => 1.15M;

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return TryFinishingAttack(monster, target)
               ?? TryDamageAmplifyingDebuff(monster, target)
               ?? TryOffensiveBuff(monster, target)
               ?? TryBuff(monster, target, StatType.Speed)
               ?? TryDamageSkill(monster, target)
               ?? TryDebuff(monster, target, StatType.Speed)
               ?? monster.MakeBasicAttack(target, GetBasicAttackMultiplier(monster));
    }
}