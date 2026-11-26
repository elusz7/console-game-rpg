using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters.Strategies;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters;

public class EliteMonster(IRandomProvider randomProvider) : Monster(randomProvider)
{
    public EliteMonster() : this(new RandomProvider())
    {
    }

    public EliteMonster(IMonsterSkillSelector skillSelector, MonsterBehaviorType behavior) : this(new RandomProvider())
    {
        Strategy = new EliteStrategy(skillSelector, behavior);
    }
}