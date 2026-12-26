using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Interfaces.Attributes;

public interface IMonsterSkillSelector
{
    Skill? GetHighestDamageSkill(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1.0M);
    BossSkill? GetStrongestBossSkill(IMonster monster, IPlayer target);

    UltimateSkill? GetUltimateSkill(IMonster monster, IPlayer target);
    List<SupportSkill> GetSupportSkills(IMonster monster);
    SupportSkill? GetDebuffSkill(IMonster monster, IPlayer target, StatType? affectedStat = null);
    SupportSkill? GetBuffSkill(IMonster monster, StatType? affectedStat = null);
    SupportSkill? GetHealingSkill(IMonster monster, decimal desiredHealingPower);
    SupportSkillSelection? GetAllyBuffSkill(MonsterCombatContext context, StatType? affectedStat = null, TargetType? targetType = null, int minimumTargets = 1);

    SupportSkillSelection? GetAllyHealingSkill(MonsterCombatContext context, decimal healthThreshold = 1.0M);

    SupportSkillSelection? GetBestAllySupportSkill(MonsterCombatContext context, StatType? affectedStat = null, decimal healingThreshold = 1.0M);
    bool CanBasicAttackDefeatTarget(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1.0M);

    Skill? GetFinishingDamageSkill(IMonster monster, IPlayer target);

    decimal EstimateBasicAttackDamage(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1.0M);

    decimal EstimateSkillDamage(DamageSkill skill, IMonster monster, IPlayer target);
}