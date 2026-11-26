using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class OffensiveStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    /*
     *  Use damage skill if able
     *  use buff or healing skill if able
     *  basic attack with a slightly higher power
     */
    public override AttackResolutionResult ExecuteAttack(IMonster monster, IPlayer target)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);
        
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

        var buffSkill = SkillSelector.GetBuffSkill(monster);
        if (buffSkill != null)
        {
            var skillResult = buffSkill.Activate(monster);
            return monster.MakeBasicAttack(target, 1.2) with {SkillResult = skillResult};
        }

        var healingThreshold = monster.MaxHealth * 0.67;

        if (monster.CurrentHealth < healingThreshold)
        {
            var healthLost = (int)Math.Clamp((long)monster.MaxHealth - monster.CurrentHealth, 0L, int.MaxValue);
            var skillResult = SkillSelector.GetHealingSkill(monster, healthLost)?.Activate(monster);
            
            if (skillResult != null)
                return monster.MakeBasicAttack(target, 1.2) with {SkillResult = skillResult};
            
        }

        return monster.MakeBasicAttack(target, 1.2);
    }
}