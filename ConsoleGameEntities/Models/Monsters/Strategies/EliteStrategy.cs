using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class EliteStrategy(IMonsterSkillSelector skillSelector, IMonsterStrategy strategy) : DefaultStrategy(skillSelector)
{
    private readonly IMonsterStrategy _strategy = strategy ?? throw new ArgumentNullException(nameof(strategy));

    public EliteStrategy(IMonsterSkillSelector skillSelector, MonsterBehaviorType behavior) : this(skillSelector, Monster.GetStrategyFor(behavior, skillSelector))
    {
    }

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        var ultimateSkill = SkillSelector.GetUltimateSkill(monster, target);

        return ultimateSkill is { IsReady: true } ?
            ExecuteDamageSkill(ultimateSkill, monster, target) :
            _strategy.ExecuteAttack(context);
    }
}