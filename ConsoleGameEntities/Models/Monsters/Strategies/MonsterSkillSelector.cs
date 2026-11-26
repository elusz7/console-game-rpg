using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class MonsterSkillSelector : IMonsterSkillSelector
{
    private static List<Skill> GetAvailableSkills(IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        
        return monster.Skills
            .Where(s => s.RequiredLevel <= monster.Level)
            .Where(s => s is not UltimateSkill && s is not BossSkill && !s.IsOnCooldown)
            .ToList();
    }

    public virtual Skill? GetHighestDamageSkill(IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        
        return GetAvailableSkills(monster)
            .Where(s => monster.DamageType switch
            {
                DamageType.Martial => s is MartialSkill,
                DamageType.Magical => s is MagicSkill,
                DamageType.Hybrid => s is MartialSkill or MagicSkill,
                _ => false
            })
            .Where(s => s.TargetType != TargetType.AllEnemies)
            .OrderByDescending(s => s.Power)
            .FirstOrDefault();
    }

    public virtual BossSkill? GetStrongestBossSkill(IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        
        return monster.Skills.OfType<BossSkill>()
            .Where(s => s.IsReady && s.RequiredLevel <= monster.Level)
            .OrderByDescending(s => s.Power).FirstOrDefault();
    }

    public virtual List<SupportSkill> GetSupportSkills(IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        
        return [..GetAvailableSkills(monster).OfType<SupportSkill>()];
    }

    public virtual SupportSkill? GetDebuffSkill(IMonster monster, StatType? affectedStat = null)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return GetSupportSkills(monster)
            .Where(s => affectedStat == null || s.StatAffected == affectedStat)
            .Where(s => s.TargetType == TargetType.SingleEnemy)
            .OrderByDescending(s => s.Power)
            .FirstOrDefault();
    }

    public virtual SupportSkill? GetHealingSkill(IMonster monster, int desiredHealingPower)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return GetSupportSkills(monster)
            .Where(s => s is { StatAffected: StatType.Health, TargetType: TargetType.Self })
            .OrderBy(skill =>
                Math.Abs((long)skill.Power - desiredHealingPower))
            .FirstOrDefault();
    }

    public virtual SupportSkill? GetBuffSkill(IMonster monster, StatType? affectedStat = null)
    {
        ArgumentNullException.ThrowIfNull(monster);
        
        return GetSupportSkills(monster)
            .Where(s => s.StatAffected != StatType.Health)
            .Where(s => affectedStat == null || s.StatAffected == affectedStat)
            .Where(s => s.TargetType == TargetType.Self)
            .OrderByDescending(s => s.Power)
            .FirstOrDefault();
    }

    public virtual UltimateSkill? GetUltimateSkill(IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        
        return monster.Skills.OfType<UltimateSkill>()
            .FirstOrDefault(s => s.IsReady && s.RequiredLevel <= monster.Level);
    }
}