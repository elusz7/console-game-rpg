using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class DefensiveStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    /*
     * 1. Try To Heal
     * 2. If not heal, try to use a damage skill or debuff skill
     * 3. slightly weaker basic attack as last resort or followup
     */
    public override AttackResolutionResult ExecuteAttack(IMonster monster, IPlayer target)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);
        
        // 1. Prioritize healing if below max HP
        if (monster.CurrentHealth < monster.MaxHealth)
        {
            var healthLost = (int)Math.Clamp((long)monster.MaxHealth - monster.CurrentHealth, 0L, int.MaxValue);
            var healingSkill = SkillSelector.GetHealingSkill(monster, healthLost);

            if (healingSkill != null)
            {
                var skillResult = healingSkill.Activate(monster);
                return monster.MakeBasicAttack(target, 0.8) with {SkillResult = skillResult};
            }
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

        // 3. If no damage skill, try debuffing the player
        var debuffResult = SkillSelector.GetDebuffSkill(monster)?.Activate(monster, target);

        if (debuffResult != null)
            return monster.MakeBasicAttack(target, 0.8) with {SkillResult = debuffResult};
        
        return monster.MakeBasicAttack(target, 0.8);
    }
}