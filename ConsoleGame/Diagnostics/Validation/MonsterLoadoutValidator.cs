using ConsoleGame.Diagnostics.Models.Stats.Monsters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class MonsterLoadoutValidator
{
    public static void ValidateElements(Monster monster, MonsterProgressionStats stats)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(stats);

        if (monster.Vulnerability != null && monster.Vulnerability == monster.Resilience)
            stats.Overlap++;

        var invalidEnum = !Enum.IsDefined(monster.Affinity) ||
                          (monster.AttackElement.HasValue && !Enum.IsDefined(monster.AttackElement.Value)) ||
                          (monster.Vulnerability.HasValue && !Enum.IsDefined(monster.Vulnerability.Value)) ||
                          (monster.Resilience.HasValue && !Enum.IsDefined(monster.Resilience.Value));

        var invalid = monster.ThreatLevel switch
        {
            ThreatLevel.Low => monster.AttackElement != null || (monster.ElementalPower ?? 0) != 0 ||
                               monster.Vulnerability != null || monster.Resilience != null,
            ThreatLevel.Medium => monster.AttackElement == null || (monster.ElementalPower ?? 0) <= 0 ||
                                  monster.Vulnerability != null || monster.Resilience != null,
            ThreatLevel.High => monster.AttackElement == null || (monster.ElementalPower ?? 0) <= 0 ||
                                monster.Vulnerability == null || monster.Resilience != null,
            ThreatLevel.Elite or ThreatLevel.Boss => monster.AttackElement == null ||
                                                     (monster.ElementalPower ?? 0) <= 0 ||
                                                     monster.Vulnerability == null || monster.Resilience == null,
            _ => true
        } || monster.AttackElement.HasValue && monster.AttackElement != monster.Affinity || monster.AttackElement.HasValue && monster.AttackElement == monster.Vulnerability;

        if (invalid || invalidEnum)
            stats.InvalidElement++;
    }

    public static void ValidateLoadout(Monster monster, List<DamageSkill> ordinary,
        List<SupportSkill> support, List<UltimateSkill> ultimates, List<BossSkill> bossSkills,
        MonsterProgressionStats stats)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(ordinary);
        ArgumentNullException.ThrowIfNull(support);
        ArgumentNullException.ThrowIfNull(ultimates);
        ArgumentNullException.ThrowIfNull(bossSkills);
        ArgumentNullException.ThrowIfNull(stats);

        var (minimumRegular, maximumRegular) = GetRegularBudget(monster.ThreatLevel);

        var regularCount = ordinary.Count + support.Count;

        if (regularCount > maximumRegular)
            stats.RegularBudgetViolations++;

        if (regularCount < minimumRegular)
            stats.BelowMinimumRegularBudget++;

        var specialized = monster is EliteMonster or BossMonster;

        if (ultimates.Count > (specialized ? 1 : 0))
            stats.UltimateLimitViolations++;

        if (bossSkills.Count > (monster is BossMonster ? 3 : 0))
            stats.BossSkillLimitViolations++;

        ValidateHealing(specialized, support, stats);
        ValidateGroupSupport(monster.ThreatLevel, support, stats);
        ValidateModifiers(support, stats);

        if (ordinary.Count(s => s.Power >= 175) > (specialized ? 2 : 1))
            stats.BurstLimitViolations++;

        if (monster.BehaviorType == MonsterBehaviorType.Berserker && support.Count > 0)
            stats.BerserkerSupportViolations++;

        foreach (var skill in monster.Skills)
        {
            if (skill is DamageSkill && skill.TargetType != TargetType.SingleEnemy)
                stats.InvalidTarget++;

            if (skill is SupportSkill supportSkill && !IsValidSupportConfiguration(supportSkill))
                stats.InvalidSupport++;
        }
    }

    private static void ValidateHealing(bool specialized, List<SupportSkill> support, MonsterProgressionStats stats)
    {
        var healing = support.Where(s => s.StatAffected == StatType.Health).ToList();

        if (healing.Count > (specialized ? 2 : 1) ||
            healing.Count(s => s.TargetType == TargetType.Self) > 1 ||
            healing.Count(s => s.TargetType == TargetType.SingleAlly) > 1 ||
            healing.Count(s => s.TargetType == TargetType.AllAllies) > 1)
        {
            stats.HealingLimitViolations++;
        }
    }

    private static void ValidateGroupSupport(ThreatLevel threat, List<SupportSkill> support, MonsterProgressionStats stats)
    {
        var groupSupport = support.Where(s => s.TargetType == TargetType.AllAllies).ToList();

        var maximumGroupBuffs = threat switch
        {
            ThreatLevel.Low or ThreatLevel.Medium => 0,
            ThreatLevel.High => 1,
            ThreatLevel.Elite or ThreatLevel.Boss => 2,
            _ => 0
        };

        if (((int)threat < (int)ThreatLevel.High && groupSupport.Count > 0) ||
            groupSupport.Count(s => s.StatAffected != StatType.Health) > maximumGroupBuffs)
        {
            stats.GroupSupportViolations++;
        }
    }

    private static void ValidateModifiers(List<SupportSkill> support, MonsterProgressionStats stats)
    {
        if (support.Where(s => s.StatAffected != StatType.Health)
            .GroupBy(s => (s.StatAffected, s.TargetType, s.SupportEffect))
            .Any(g => g.Count() > 1))
        {
            stats.DuplicateModifierViolations++;
        }
    }

    public static (int Minimum, int Maximum) GetRegularBudget(ThreatLevel threat)
    {
        return threat switch
        {
            ThreatLevel.Low => (0, 1),
            ThreatLevel.Medium => (1, 3),
            ThreatLevel.High => (3, 5),
            ThreatLevel.Elite => (5, 7),
            ThreatLevel.Boss => (7, 9),
            _ => throw new ArgumentOutOfRangeException(nameof(threat))
        };
    }

    public static bool IsValidSupportConfiguration(SupportSkill skill)
    {
        if (!Enum.IsDefined(skill.StatAffected) || !Enum.IsDefined(skill.SupportEffect) || !Enum.IsDefined(skill.TargetType))
            return false;

        if (skill.StatAffected == StatType.Health)
        {
            if (skill.Duration != 0 || skill.SupportEffect != SupportEffectType.Boost)
                return false;
        }
        else if (skill.Duration <= 0 || skill.Duration >= skill.Cooldown)
        {
            return false;
        }

        return skill.TargetType switch
        {
            TargetType.Self => skill.SupportEffect == SupportEffectType.Boost,

            TargetType.SingleEnemy => skill.SupportEffect == SupportEffectType.Reduce &&
                                      skill.StatAffected != StatType.Health,

            TargetType.SingleAlly or TargetType.AllAllies => skill.SupportEffect == SupportEffectType.Boost,

            _ => false
        };
    }
}