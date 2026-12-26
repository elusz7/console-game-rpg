using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class MonsterSkillSelector : IMonsterSkillSelector
{
    #region Skill Availability

    private static bool MeetsRequirements(Skill skill, IMonster monster)
    {
        return skill.RequiredLevel <= monster.Level &&
               (!skill.MinimumThreatLevel.HasValue ||
                (int)monster.ThreatLevel >= (int)skill.MinimumThreatLevel.Value);
    }

    private static List<Skill> GetAvailableSkills(IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return
        [
            .. monster.Skills
                .Where(s => MeetsRequirements(s, monster))
                .Where(s => !s.IsOnCooldown)
                .Where(s => s is not UltimateSkill && s is not BossSkill)
        ];
    }

    private static IEnumerable<DamageSkill> GetAvailableDamageSkills(IMonster monster)
    {
        return GetAvailableSkills(monster)
            .OfType<DamageSkill>()
            .Where(s => s.SkillCategory == SkillCategory.Basic)
            .Where(s => s.TargetType == TargetType.SingleEnemy);
    }

    public virtual List<SupportSkill> GetSupportSkills(IMonster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return GetAvailableSkills(monster)
            .OfType<SupportSkill>()
            .Where(s => s.SkillCategory == SkillCategory.Support)
            .ToList();
    }

    private IEnumerable<SupportSkill> GetAllySupportSkills(IMonster monster)
    {
        return GetSupportSkills(monster)
            .Where(s => s.SupportEffect == SupportEffectType.Boost)
            .Where(s => s.TargetType is TargetType.SingleAlly or TargetType.AllAllies);
    }

    #endregion

    #region Damage Skill Selection

    public virtual Skill? GetHighestDamageSkill(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1M)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegative(basicAttackMultiplier);

        var basicDamage = EstimateBasicAttackDamage(monster, target, basicAttackMultiplier);

        return GetAvailableDamageSkills(monster)
            .Select(s => new
            {
                Skill = s,
                EstimatedDamage = EstimateSkillDamage(s, monster, target)
            })
            .Where(s => s.EstimatedDamage > basicDamage)
            .OrderByDescending(s => s.EstimatedDamage)
            .ThenBy(s => s.Skill.Cooldown)
            .Select(s => s.Skill)
            .FirstOrDefault();
    }

    public virtual bool CanBasicAttackDefeatTarget(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1M)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegative(basicAttackMultiplier);

        if (target.CurrentHealth <= 0)
            return false;

        var estimatedDamage = EstimateBasicAttackDamage(monster, target, basicAttackMultiplier);

        return estimatedDamage >= target.CurrentHealth;
    }

    public virtual Skill? GetFinishingDamageSkill(IMonster monster, IPlayer target)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        if (target.CurrentHealth <= 0)
            return null;

        return GetAvailableDamageSkills(monster)
            .Select(s => new
            {
                Skill = s,
                EstimatedDamage = EstimateSkillDamage(s, monster, target)
            })
            .Where(s => s.EstimatedDamage >= target.CurrentHealth)
            .OrderByDescending(s => s.EstimatedDamage)
            .ThenBy(s => s.Skill.Cooldown)
            .Select(s => s.Skill)
            .FirstOrDefault();
    }

    public virtual BossSkill? GetStrongestBossSkill(IMonster monster, IPlayer target)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        if (monster is not BossMonster)
            return null;

        return monster.Skills
            .OfType<BossSkill>()
            .Where(skill => skill.IsReady && MeetsRequirements(skill, monster) && skill.TargetType == TargetType.SingleEnemy)
            .Select(skill => new
            {
                Skill = skill,
                EstimatedDamage = EstimateSkillDamage(skill, monster, target)
            })
            .Where(candidate => candidate.EstimatedDamage > 0)
            .OrderByDescending(candidate => candidate.EstimatedDamage)
            .ThenBy(candidate => candidate.Skill.Cooldown)
            .Select(candidate => candidate.Skill)
            .FirstOrDefault();
    }

    public virtual UltimateSkill? GetUltimateSkill(IMonster monster, IPlayer target)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        if (monster is not (EliteMonster or BossMonster))
            return null;

        return monster.Skills
            .OfType<UltimateSkill>()
            .Where(skill => skill.IsReady && MeetsRequirements(skill, monster) && skill.TargetType == TargetType.SingleEnemy)
            .Select(skill => new
            {
                Skill = skill,
                EstimatedDamage = EstimateSkillDamage(skill, monster, target)
            })
            .Where(candidate => candidate.EstimatedDamage > 0)
            .OrderByDescending(candidate => candidate.EstimatedDamage)
            .ThenBy(candidate => candidate.Skill.Cooldown)
            .Select(candidate => candidate.Skill)
            .FirstOrDefault();
    }

    #endregion

    #region Damage Estimation

    public virtual decimal EstimateSkillDamage(DamageSkill skill, IMonster monster, IPlayer target)
    {
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        var attack = skill.CreateAttackDamage(monster);

        return EstimateIncomingPlayerDamage(target, attack);
    }

    public virtual decimal EstimateBasicAttackDamage(IMonster monster, IPlayer target, decimal basicAttackMultiplier = 1M)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegative(basicAttackMultiplier);

        var attack = monster.CreateBasicAttackDamage(basicAttackMultiplier);

        return EstimateIncomingPlayerDamage(target, attack);
    }

    private static decimal EstimateIncomingPlayerDamage(IPlayer target, AttackDamage attack)
    {
        if (attack is { StandardDamage: 0M, ElementalDamage: 0M })
            return 0M;

        DamageCalculator.ValidateInputs(attack);

        var modifiers = target.GetDamageModifiers(attack.Element);
        var updatedAttack = DamageCalculator.ApplyBlindedBonus(attack, target.ActiveEffectManager.GetIncomingDamageIncrease());

        var (standardDamage, elementalDamage) = DamageCalculator.CalculatePlayerDamage(updatedAttack, modifiers);

        var finalStandardDamage = DamageCalculator.RoundFinalDamage(standardDamage);
        var finalElementalDamage = DamageCalculator.RoundFinalDamage(elementalDamage);

        return (decimal)finalStandardDamage + finalElementalDamage;
    }

    #endregion

    #region Individual Support Skill Selection

    public virtual SupportSkill? GetDebuffSkill(IMonster monster, IPlayer target, StatType? affectedStat = null)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return GetSupportSkills(monster)
            .Where(s => s.SupportEffect == SupportEffectType.Reduce)
            .Where(s => s.StatAffected != StatType.Health)
            .Where(s => s.TargetType == TargetType.SingleEnemy)
            .Where(s => affectedStat == null || s.StatAffected == affectedStat)
            .Where(s => CanApplyModifier(s, monster, target))
            .OrderByDescending(s => CalculateDebuffValue(s, monster, target))
            .ThenBy(s => s.Cooldown)
            .FirstOrDefault();
    }

    public virtual SupportSkill? GetHealingSkill(IMonster monster, decimal desiredHealingPower)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegative(desiredHealingPower);

        var missingHealth = GetMissingHealth(monster);

        if (desiredHealingPower == 0M || missingHealth == 0 || monster.CurrentHealth <= 0)
            return null;

        var desiredHealing = Math.Min(desiredHealingPower, missingHealth);

        return GetSupportSkills(monster)
            .Where(s => s.StatAffected == StatType.Health)
            .Where(s => s.SupportEffect == SupportEffectType.Boost)
            .Where(s => s.TargetType == TargetType.Self)
            .Select(s => new
            {
                Skill = s,
                Healing = CalculateEffectiveHealing(s, monster, monster)
            })
            .Where(s => s.Healing > 0M)
            .OrderBy(s => Math.Abs(s.Healing - desiredHealing))
            .ThenBy(s => s.Skill.Cooldown)
            .Select(s => s.Skill)
            .FirstOrDefault();
    }

    public virtual SupportSkill? GetBuffSkill(IMonster monster, StatType? affectedStat = null)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return GetSupportSkills(monster)
            .Where(s => s.SupportEffect == SupportEffectType.Boost)
            .Where(s => s.StatAffected != StatType.Health)
            .Where(s => s.TargetType == TargetType.Self)
            .Where(s => affectedStat == null || s.StatAffected == affectedStat)
            .Where(s => CanBenefitFromOffensiveBuff(monster, s.StatAffected))
            .Where(s => CanApplyModifier(s, monster, monster))
            .OrderByDescending(s => CalculateBuffValue(s, monster))
            .ThenBy(s => s.Cooldown)
            .FirstOrDefault();
    }

    #endregion

    #region Ally Support Skill Selection

    public virtual SupportSkillSelection? GetAllyBuffSkill(MonsterCombatContext context, StatType? affectedStat = null, TargetType? targetType = null, int minimumTargets = 1)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minimumTargets);

        if (targetType.HasValue && targetType is not (TargetType.SingleAlly or TargetType.AllAllies))
            throw new ArgumentOutOfRangeException(nameof(targetType), "Only ally target types are supported.");

        var allies = GetLivingAllies(context);

        if (allies.Count < minimumTargets)
            return null;

        var selections = new List<SupportSkillSelection>();

        var skills = GetAllySupportSkills(context.Caster)
            .Where(s => s.StatAffected != StatType.Health)
            .Where(s => affectedStat == null || s.StatAffected == affectedStat)
            .Where(s => targetType == null || s.TargetType == targetType);

        foreach (var skill in skills)
        {
            var eligibleAllies = allies
                .Where(ally => CanApplyAllyBuff(skill, context.Caster, ally))
                .ToList();

            if (eligibleAllies.Count < minimumTargets)
                continue;

            switch (skill.TargetType)
            {
                case TargetType.SingleAlly:
                    if (minimumTargets > 1)
                        continue;

                    foreach (var ally in eligibleAllies)
                    {
                        var benefit = CalculateAllyBuffValue(skill, context.Caster, ally);

                        selections.Add(new SupportSkillSelection(skill, [ally], benefit));
                    }

                    break;

                case TargetType.AllAllies:
                    var totalBenefit = eligibleAllies.Sum(ally => CalculateAllyBuffValue(skill, context.Caster, ally));

                    selections.Add(new SupportSkillSelection(skill, [.. eligibleAllies], totalBenefit));

                    break;
            }
        }

        return selections
            .Where(selection => selection.EstimatedBenefit > 0M)
            .OrderByDescending(selection => selection.EstimatedBenefit)
            .ThenBy(selection => selection.Skill.Cooldown)
            .FirstOrDefault();
    }

    public virtual SupportSkillSelection? GetAllyHealingSkill(MonsterCombatContext context, decimal healthThreshold = 1M)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (healthThreshold is < 0M or > 1M)
            throw new ArgumentOutOfRangeException(nameof(healthThreshold));

        var allies = GetLivingAllies(context);

        if (allies.Count == 0)
            return null;

        var selections = new List<SupportSkillSelection>();

        var skills = GetAllySupportSkills(context.Caster)
            .Where(s => s.StatAffected == StatType.Health);

        foreach (var skill in skills)
        {
            var healingTargets = allies
                .Select(ally => new
                {
                    Ally = ally,
                    Healing = CalculateEffectiveHealing(skill, context.Caster, ally)
                })
                .Where(candidate => candidate.Healing > 0M)
                .ToList();

            if (healingTargets.Count == 0)
                continue;

            switch (skill.TargetType)
            {
                case TargetType.SingleAlly:
                    foreach (var candidate in healingTargets.Where(c => IsEligibleHealingTarget(c.Ally, healthThreshold)))
                    {
                        selections.Add(new SupportSkillSelection(skill, [candidate.Ally], candidate.Healing));
                    }

                    break;

                case TargetType.AllAllies:
                    if (!healingTargets.Any(c => IsEligibleHealingTarget(c.Ally, healthThreshold)))
                        continue;

                    var totalHealing = healingTargets.Sum(candidate => candidate.Healing);

                    selections.Add(new SupportSkillSelection(skill, [.. healingTargets.Select(c => c.Ally)], totalHealing));

                    break;
            }
        }

        return selections
            .OrderByDescending(selection => selection.EstimatedBenefit)
            .ThenBy(selection => selection.Skill.Cooldown)
            .FirstOrDefault();
    }

    public virtual SupportSkillSelection? GetBestAllySupportSkill(MonsterCombatContext context, StatType? affectedStat = null, decimal healingThreshold = 1M)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (healingThreshold is < 0M or > 1M)
            throw new ArgumentOutOfRangeException(nameof(healingThreshold));

        if (affectedStat == StatType.Health)
            return GetAllyHealingSkill(context, healingThreshold);

        if (affectedStat.HasValue)
            return GetAllyBuffSkill(context, affectedStat);

        return GetAllyHealingSkill(context, healingThreshold)
               ?? GetAllyBuffSkill(context);
    }

    #endregion

    #region Healing Estimation

    private static int GetMissingHealth(IMonster monster)
    {
        return (int)Math.Clamp((long)monster.MaxHealth - monster.CurrentHealth, 0L, int.MaxValue);
    }

    private static decimal CalculateEffectiveHealing(SupportSkill skill, IMonster caster, IMonster target)
    {
        if (target.CurrentHealth <= 0 || target.MaxHealth <= 0)
            return 0M;

        if (target.CurrentHealth >= target.MaxHealth)
            return 0M;

        var healingPower = skill.CalculateSupportPower(caster, target);
        var healingReduction = target.ActiveEffectManager.GetHealingReduction();

        var result = HealingCalculator.CalculateHealing(healingPower, healingReduction, target.CurrentHealth, target.MaxHealth);

        return result.Restored;
    }

    private static bool IsEligibleHealingTarget(IMonster ally, decimal healthThreshold)
    {
        return ally is { CurrentHealth: > 0, MaxHealth: > 0 } &&
               ally.CurrentHealth < ally.MaxHealth &&
               ally.CurrentHealth <= ally.MaxHealth * healthThreshold;
    }

    #endregion

    #region Support Modifier Evaluation

    private static bool CanApplyModifier(SupportSkill skill, ITargetable caster, ITargetable target)
    {
        if (skill.Duration <= 0 || skill.Duration >= skill.Cooldown)
            return false;

        if (target.ActiveEffectManager.GetByIdentityKey(new SupportSkillEffectKey(skill)) != null)
            return false;

        if (skill.CalculateApplicableSupportPower(caster, target) <= 0M)
            return false;

        return skill.SupportEffect != SupportEffectType.Reduce || target.GetStat(skill.StatAffected) > 0M;
    }

    private static decimal CalculateBuffValue(SupportSkill skill, IMonster monster)
    {
        var modifier = skill.CalculateApplicableSupportPower(monster, monster);

        return modifier * (skill.Duration + 1L);
    }

    private static decimal CalculateDebuffValue(SupportSkill skill, IMonster monster, IPlayer target)
    {
        var modifier = skill.CalculateApplicableSupportPower(monster, target);
        var usefulReduction = Math.Min(modifier, target.GetStat(skill.StatAffected));

        return usefulReduction * (skill.Duration + 1L);
    }

    private static decimal CalculateAllyBuffValue(SupportSkill skill, IMonster caster, IMonster ally)
    {
        var modifier = skill.CalculateApplicableSupportPower(caster, ally);

        return modifier * (skill.Duration + 1L);
    }

    private static bool CanApplyAllyBuff(SupportSkill skill, IMonster caster, IMonster ally)
    {
        if (ally.CurrentHealth <= 0)
            return false;

        if (ReferenceEquals(caster, ally))
            return false;

        return CanBenefitFromOffensiveBuff(ally, skill.StatAffected) && CanApplyModifier(skill, caster, ally);
    }

    private static bool CanBenefitFromOffensiveBuff(IMonster monster, StatType stat)
    {
        if (stat is not (StatType.Attack or StatType.Magic))
            return true;

        var compatibleDamageTypes = stat switch
        {
            StatType.Attack => new[] { DamageType.Martial, DamageType.Hybrid },
            StatType.Magic => new[] { DamageType.Magical, DamageType.Hybrid },
            _ => []
        };

        if (compatibleDamageTypes.Contains(monster.DamageType))
            return true;

        return monster.Skills
            .OfType<DamageSkill>()
            .Any(s => MeetsRequirements(s, monster) &&
                      compatibleDamageTypes.Contains(s.DamageType));
    }

    #endregion

    #region Ally Targeting

    private static List<IMonster> GetLivingAllies(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.Caster);
        ArgumentNullException.ThrowIfNull(context.Allies);

        return
        [
            .. context.Allies
                .Where(ally => ally is not null)
                .Where(ally => !ReferenceEquals(ally, context.Caster))
                .Where(ally => ally.CurrentHealth > 0)
                .Distinct<IMonster>(ReferenceEqualityComparer.Instance)
        ];
    }

    #endregion
}