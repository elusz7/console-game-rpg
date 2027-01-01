using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Monsters.Strategies;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters;

public class EliteMonster(IRandomProvider randomProvider) : Monster(randomProvider)
{
    public EliteMonster() : this(new RandomProvider())
    {
    }

    public EliteMonster(IMonsterSkillSelector skillSelector, MonsterBehaviorType behavior) : this(skillSelector, behavior, new RandomProvider())
    {
    }

    public EliteMonster(IMonsterSkillSelector skillSelector, MonsterBehaviorType behavior, IRandomProvider randomProvider) : this(randomProvider)
    {
        InitializeStrategy(behavior, skillSelector);
    }

    public override void SetStrategy(MonsterBehaviorType behavior, IMonsterSkillSelector skillSelector) => InitializeStrategy(behavior, skillSelector);

    private void InitializeStrategy(MonsterBehaviorType behavior, IMonsterSkillSelector skillSelector)
    {
        ArgumentNullException.ThrowIfNull(skillSelector);

        if (behavior == MonsterBehaviorType.Boss)
            throw new ArgumentException("Elite monsters cannot use the Boss behavior type.", nameof(behavior));

        var strategy = new EliteStrategy(skillSelector, GetStrategyFor(behavior, skillSelector));

        BehaviorType = behavior;
        Strategy = strategy;
    }
}