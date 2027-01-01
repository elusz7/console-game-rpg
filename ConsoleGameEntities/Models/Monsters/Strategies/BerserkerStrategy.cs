using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class BerserkerStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    protected override decimal GetBasicAttackMultiplier(IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monster.MaxHealth);

        var healthRatio = Math.Clamp((decimal)monster.CurrentHealth / monster.MaxHealth, 0.0M, 1.0M);

        return healthRatio switch
        {
            <= 0.20M => 1.50M,
            <= 0.40M => 1.35M,
            <= 0.70M => 1.20M,
            _ => 1.00M
        };
    }

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return FinishAttack(monster, target);
    }
}