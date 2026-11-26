using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Entities;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class BossStrategy(IMonsterSkillSelector skillSelector, IRandomProvider randomProvider) : DefaultStrategy(skillSelector)
{
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    public BossStrategy(IMonsterSkillSelector skillSelector) : this(skillSelector, new RandomProvider())
    {
    }

    public override AttackResolutionResult ExecuteAttack(IMonster monster, IPlayer target)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);
        
        var strongestBossSkill = SkillSelector.GetStrongestBossSkill(monster);

        if (strongestBossSkill != null)
        {
            var skillResult = strongestBossSkill.Activate(monster, target);
            
            if (skillResult.AttackResults.Count != 1)
                throw new InvalidOperationException(
                    "Monster damage skills must produce exactly one attack result."); //this shouldn't ever throw because of all the target validation
            
            var attackAction = skillResult.AttackResults[0];

            return attackAction with { SkillResult = skillResult };
        }

        var supportSkills = SkillSelector.GetSupportSkills(monster);

        if (supportSkills.Count > 0)
        {
            var randomSkill = supportSkills[_random.Next(supportSkills.Count)];
            var skillResult = randomSkill.Activate(monster, target);
            return monster.MakeBasicAttack(target) with {SkillResult = skillResult };
        }

        var damageSkill = SkillSelector.GetHighestDamageSkill(monster);

        if (damageSkill != null)
        {
            var skillResult = damageSkill.Activate(monster, target);
            
            if (skillResult.AttackResults.Count != 1)
                throw new InvalidOperationException(
                    "Monster damage skills must produce exactly one attack result."); //this shouldn't ever throw because of all the target validation
            
            var attackAction = skillResult.AttackResults[0];

            return attackAction with { SkillResult = skillResult };
        }

        return monster.MakeBasicAttack(target);
    }
}