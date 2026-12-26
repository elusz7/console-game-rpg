using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class DefaultStrategy(IMonsterSkillSelector skillSelector) : IMonsterStrategy
{
    protected readonly IMonsterSkillSelector SkillSelector = skillSelector ?? throw new ArgumentNullException(nameof(skillSelector));

    protected virtual decimal BasicAttackMultiplier => 1.0M;

    public DefaultStrategy() : this(new MonsterSkillSelector())
    {
    }

    public virtual AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        return TryHeal(monster, target, 0.33M)
               ?? TryAllyHeal(context, 0.30M)
               ?? TryBuff(monster, target)
               ?? TryDebuff(monster, target)
               ?? TryAllySupport(context, healingThreshold: 0.50M)
               ?? FinishAttack(monster, target);
    }

    protected static int GetMissingHealth(IMonster monster)
    {
        return (int)Math.Clamp((long)monster.MaxHealth - monster.CurrentHealth, 0L, int.MaxValue);
    }

    private static bool IsBelowHealthThreshold(IMonster monster, decimal threshold)
    {
        ArgumentNullException.ThrowIfNull(monster);

        if (threshold is < 0M or > 1M)
            throw new ArgumentOutOfRangeException(nameof(threshold));

        return monster is { CurrentHealth: > 0, MaxHealth: > 0 } &&
               monster.CurrentHealth <= monster.MaxHealth * threshold;
    }

    protected static AttackResolutionResult ExecuteDamageSkill(Skill skill, IMonster monster, IPlayer target)
    {
        var skillResult = skill.Activate(monster, target);

        if (skillResult.AttackResults.Count != 1)
            throw new InvalidOperationException("Monster damage skills must produce exactly one attack result.");

        return skillResult.AttackResults[0] with { SkillResult = skillResult };
    }

    protected AttackResolutionResult ExecuteSupportSkill(SupportSkill skill, IMonster monster, IPlayer target)
    {
        var skillResult = skill.TargetType switch
        {
            TargetType.Self => skill.Activate(monster),
            TargetType.SingleEnemy when skill.SupportEffect == SupportEffectType.Reduce => skill.Activate(monster, target),
            _ => throw new InvalidOperationException("Unsupported monster support target.")
        };

        return monster.MakeBasicAttack(target, GetBasicAttackMultiplier(monster)) with { SkillResult = skillResult };
    }

    protected AttackResolutionResult? TryHeal(IMonster monster, IPlayer target, decimal threshold)
    {
        if (!IsBelowHealthThreshold(monster, threshold))
            return null;

        var missingHealth = GetMissingHealth(monster);

        if (missingHealth == 0)
            return null;

        var skill = SkillSelector.GetHealingSkill(monster, missingHealth);

        return skill == null ? null : ExecuteSupportSkill(skill, monster, target);
    }

    protected AttackResolutionResult? TryBuff(IMonster monster, IPlayer target, StatType? affectedStat = null)
    {
        var skill = SkillSelector.GetBuffSkill(monster, affectedStat);

        return skill == null ? null : ExecuteSupportSkill(skill, monster, target);
    }

    protected AttackResolutionResult? TryDebuff(IMonster monster, IPlayer target, StatType? affectedStat = null)
    {
        var skill = SkillSelector.GetDebuffSkill(monster, target, affectedStat);

        return skill == null ? null : ExecuteSupportSkill(skill, monster, target);
    }

    protected AttackResolutionResult? TryOffensiveStatReduction(IMonster monster, IPlayer target)
    {
        var attack = target.GetStat(StatType.Attack);
        var magic = target.GetStat(StatType.Magic);

        return attack >= magic
            ? TryDebuff(monster, target, StatType.Attack) ?? TryDebuff(monster, target, StatType.Magic)
            : TryDebuff(monster, target, StatType.Magic) ?? TryDebuff(monster, target, StatType.Attack);
    }
    
    protected AttackResolutionResult? TryDominantMitigationReduction(IMonster monster, IPlayer target)
    {
        var defense = target.GetStat(StatType.Defense);
        var resistance = target.GetStat(StatType.Resistance);

        return defense >= resistance
            ? TryDebuff(monster, target, StatType.Defense) ?? TryDebuff(monster, target, StatType.Resistance)
            : TryDebuff(monster, target, StatType.Resistance) ?? TryDebuff(monster, target, StatType.Defense);
    }
    
    protected AttackResolutionResult? TryOffensiveBuff(IMonster monster, IPlayer target)
    {
        return monster.DamageType switch
        {
            DamageType.Martial => TryBuff(monster, target, StatType.Attack),
            DamageType.Magical => TryBuff(monster, target, StatType.Magic),
            DamageType.Hybrid => TryBuff(monster, target, StatType.Attack) ?? TryBuff(monster, target, StatType.Magic),
            _ => throw new ArgumentOutOfRangeException(nameof(monster), "Invalid monster damage type.")
        };
    }

    protected AttackResolutionResult? TryDamageAmplifyingDebuff(IMonster monster, IPlayer target)
    {
        return monster.DamageType switch
        {
            DamageType.Martial => TryDebuff(monster, target, StatType.Defense),
            DamageType.Magical => TryDebuff(monster, target, StatType.Resistance),
            DamageType.Hybrid => TryDominantMitigationReduction(monster, target),
            _ => throw new ArgumentOutOfRangeException(nameof(monster), "Invalid monster damage type.")
        };
    }

    protected AttackResolutionResult? TryDamageSkill(IMonster monster, IPlayer target)
    {
        var skill = SkillSelector.GetHighestDamageSkill(monster, target, GetBasicAttackMultiplier(monster));

        return skill == null ? null : ExecuteDamageSkill(skill, monster, target);
    }
    
    protected AttackResolutionResult? TryFinishingAttack(IMonster monster, IPlayer target)
    {
        if (target.CurrentHealth <= 0)
            return null;

        var multiplier = GetBasicAttackMultiplier(monster);

        if (SkillSelector.CanBasicAttackDefeatTarget(monster, target, multiplier))
            return monster.MakeBasicAttack(target, multiplier);

        var skill = SkillSelector.GetFinishingDamageSkill(monster, target);

        return skill == null ? null : ExecuteDamageSkill(skill, monster, target);
    }

    protected AttackResolutionResult FinishAttack(IMonster monster, IPlayer target)
    {
        return TryDamageSkill(monster, target)
               ?? monster.MakeBasicAttack(target, GetBasicAttackMultiplier(monster));
    }
    
    protected AttackResolutionResult ExecuteAllySupportSkill(SupportSkillSelection selection, MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(context);

        var skillResult = selection.Skill.TargetType switch
        {
            TargetType.SingleAlly when selection.Targets.Count == 1 =>
                selection.Skill.Activate(context.Caster, selection.Targets[0]),

            TargetType.AllAllies when selection.Targets.Count > 0 =>
                selection.Skill.Activate(context.Caster, multipleEnemies: selection.Targets.ToList()),

            _ => throw new InvalidOperationException("Invalid monster ally support target configuration.")
        };

        return context.Caster.MakeBasicAttack(context.Target, GetBasicAttackMultiplier(context.Caster)) with { SkillResult = skillResult };
    }
    
    protected AttackResolutionResult? TryAllyHeal(MonsterCombatContext context, decimal healthThreshold = 1.0M)
    {
        var selection = SkillSelector.GetAllyHealingSkill(context, healthThreshold);

        return selection == null ? null : ExecuteAllySupportSkill(selection, context);
    }
    
    protected AttackResolutionResult? TryAllyBuff(MonsterCombatContext context, StatType? affectedStat = null, TargetType? targetType = null, int minimumTargets = 1)
    {
        var selection = SkillSelector.GetAllyBuffSkill(context, affectedStat, targetType, minimumTargets);

        return selection == null ? null : ExecuteAllySupportSkill(selection, context);
    }
    
    protected AttackResolutionResult? TryGroupBuff(MonsterCombatContext context, StatType? affectedStat = null)
    {
        return TryAllyBuff(context, affectedStat, TargetType.AllAllies, 2);
    }

    protected AttackResolutionResult? TryOffensiveGroupBuff(MonsterCombatContext context)
    {
        return TryOffensiveAllyBuff(context, TargetType.AllAllies, 2);
    }

    protected AttackResolutionResult? TryDefensiveGroupBuff(MonsterCombatContext context)
    {
        return TryDefensiveAllyBuff(context, TargetType.AllAllies, 2);
    }
    
    protected AttackResolutionResult? TryDefensiveBuff(IMonster monster, IPlayer target)
    {
        return monster.MoreMartialDamageTaken()
            ? TryBuff(monster, target, StatType.Defense) ?? TryBuff(monster, target, StatType.Resistance)
            : TryBuff(monster, target, StatType.Resistance) ?? TryBuff(monster, target, StatType.Defense);
    }
    
    private AttackResolutionResult? TryAllySupport(MonsterCombatContext context, StatType? affectedStat = null, decimal healingThreshold = 1.0M)
    {
        var selection = SkillSelector.GetBestAllySupportSkill(context, affectedStat, healingThreshold);

        return selection == null ? null : ExecuteAllySupportSkill(selection, context);
    }
    
    protected AttackResolutionResult? TryOffensiveAllyBuff(MonsterCombatContext context, TargetType? targetType = null, int minimumTargets = 1)
    {
        var attackBuff = SkillSelector.GetAllyBuffSkill(context, StatType.Attack, targetType, minimumTargets);
        var magicBuff = SkillSelector.GetAllyBuffSkill(context, StatType.Magic, targetType, minimumTargets);

        var selection = GetBestBuffSelection(attackBuff, magicBuff);

        return selection == null ? null : ExecuteAllySupportSkill(selection, context);
    }
    
    protected AttackResolutionResult? TryDefensiveAllyBuff(MonsterCombatContext context, TargetType? targetType = null, int minimumTargets = 1)
    {
        var defenseBuff = SkillSelector.GetAllyBuffSkill(context, StatType.Defense, targetType, minimumTargets);
        var resistanceBuff = SkillSelector.GetAllyBuffSkill(context, StatType.Resistance, targetType, minimumTargets);

        var selection = GetBestBuffSelection(defenseBuff, resistanceBuff);

        return selection == null ? null : ExecuteAllySupportSkill(selection, context);
    }
    
    private static SupportSkillSelection? GetBestBuffSelection(params SupportSkillSelection?[] selections)
    {
        return selections
            .OfType<SupportSkillSelection>()
            .OrderByDescending(s => s.EstimatedBenefit)
            .ThenBy(s => s.Skill.Cooldown)
            .FirstOrDefault();
    }
    
    protected virtual decimal GetBasicAttackMultiplier(IMonster monster)
    {
        return BasicAttackMultiplier;
    }
}