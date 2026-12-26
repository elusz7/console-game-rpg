using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class TacticianStrategy(IMonsterSkillSelector skillSelector) : DefaultStrategy(skillSelector)
{
    protected override decimal BasicAttackMultiplier => 1.0M;

    private const decimal OffensiveModifierWeight = 0.65M;
    private const decimal DefensiveModifierWeight = 0.60M;
    private const decimal SpeedModifierWeight = 0.40M;

    private static readonly StatType[] SupportStats =
    [
        .. Enum.GetValues<StatType>()
            .Where(stat => GetModifierWeight(stat) > 0M)
    ];

    private sealed record TacticalAction(decimal Score, Skill? Skill, Func<AttackResolutionResult> Execute);

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        var multiplier = GetBasicAttackMultiplier(monster);
        var basicDamage = SkillSelector.EstimateBasicAttackDamage(monster, target, multiplier);

        var candidates = new List<TacticalAction>
        {
            new(basicDamage, null, () => monster.MakeBasicAttack(target, multiplier))
        };

        AddDamageCandidate(context, candidates, multiplier);
        AddSelfHealingCandidate(context, candidates, basicDamage);
        AddAllyHealingCandidate(context, candidates, basicDamage);

        foreach (var stat in SupportStats)
        {
            AddSelfBuffCandidate(context, candidates, basicDamage, stat);
            AddDebuffCandidate(context, candidates, basicDamage, stat);
            AddAllyBuffCandidate(context, candidates, basicDamage, stat);
        }

        var selectedAction = candidates
            .OrderByDescending(action => action.Score)
            .ThenBy(action => action.Skill != null)
            .ThenBy(action => action.Skill?.Cooldown ?? 0)
            .First();

        return selectedAction.Execute();
    }

    // -------------------------------------------------------
    // Damage skills
    // -------------------------------------------------------

    private void AddDamageCandidate(
        MonsterCombatContext context,
        List<TacticalAction> candidates,
        decimal multiplier)
    {
        var monster = context.Caster;
        var target = context.Target;

        var skill = SkillSelector.GetHighestDamageSkill(monster, target, multiplier);

        if (skill is not DamageSkill damageSkill)
            return;

        var estimatedDamage = SkillSelector.EstimateSkillDamage(damageSkill, monster, target);

        if (estimatedDamage <= 0)
            return;

        candidates.Add(new TacticalAction(
            estimatedDamage,
            damageSkill,
            () => ExecuteDamageSkill(damageSkill, monster, target)));
    }

    // -------------------------------------------------------
    // Self-healing
    // -------------------------------------------------------

    private void AddSelfHealingCandidate(
        MonsterCombatContext context,
        List<TacticalAction> candidates,
        decimal basicDamage)
    {
        var monster = context.Caster;

        if (monster.CurrentHealth <= 0 || monster.MaxHealth <= 0)
            return;

        var missingHealth = GetMissingHealth(monster);

        if (missingHealth <= 0)
            return;

        var skill = SkillSelector.GetHealingSkill(monster, missingHealth);

        if (skill == null)
            return;

        var benefit = CalculateHealingBenefit(skill, monster, monster);

        if (benefit <= 0)
            return;

        candidates.Add(new TacticalAction(
            basicDamage + benefit,
            skill,
            () => ExecuteSupportSkill(skill, monster, context.Target)));
    }

    // -------------------------------------------------------
    // Ally healing
    // -------------------------------------------------------

    private void AddAllyHealingCandidate(
        MonsterCombatContext context,
        List<TacticalAction> candidates,
        decimal basicDamage)
    {
        var selection = SkillSelector.GetAllyHealingSkill(context);

        if (selection == null)
            return;

        var benefit = selection.Targets
            .OfType<IMonster>()
            .Sum(ally => CalculateHealingBenefit(selection.Skill, context.Caster, ally));

        if (benefit <= 0)
            return;

        candidates.Add(new TacticalAction(
            basicDamage + benefit,
            selection.Skill,
            () => ExecuteAllySupportSkill(selection, context)));
    }

    // -------------------------------------------------------
    // Self-buffs
    // -------------------------------------------------------

    private void AddSelfBuffCandidate(
        MonsterCombatContext context,
        List<TacticalAction> candidates,
        decimal basicDamage,
        StatType stat)
    {
        var monster = context.Caster;

        var skill = SkillSelector.GetBuffSkill(monster, stat);

        if (skill == null)
            return;

        var benefit = CalculateModifierBenefit(skill, monster, monster);

        if (benefit <= 0)
            return;

        candidates.Add(new TacticalAction(
            basicDamage + benefit,
            skill,
            () => ExecuteSupportSkill(skill, monster, context.Target)));
    }

    // -------------------------------------------------------
    // Player debuffs
    // -------------------------------------------------------

    private void AddDebuffCandidate(
        MonsterCombatContext context,
        List<TacticalAction> candidates,
        decimal basicDamage,
        StatType stat)
    {
        var monster = context.Caster;
        var target = context.Target;

        var skill = SkillSelector.GetDebuffSkill(monster, target, stat);

        if (skill == null)
            return;

        var benefit = CalculateModifierBenefit(skill, monster, target);

        if (benefit <= 0)
            return;

        candidates.Add(new TacticalAction(
            basicDamage + benefit,
            skill,
            () => ExecuteSupportSkill(skill, monster, target)));
    }

    // -------------------------------------------------------
    // Ally buffs
    // -------------------------------------------------------

    private void AddAllyBuffCandidate(
        MonsterCombatContext context,
        List<TacticalAction> candidates,
        decimal basicDamage,
        StatType stat)
    {
        var selection = SkillSelector.GetAllyBuffSkill(context, stat);

        if (selection == null)
            return;

        var benefit = selection.EstimatedBenefit * GetModifierWeight(stat);

        if (benefit <= 0)
            return;

        candidates.Add(new TacticalAction(
            basicDamage + benefit,
            selection.Skill,
            () => ExecuteAllySupportSkill(selection, context)));
    }

    // -------------------------------------------------------
    // Healing evaluation
    // -------------------------------------------------------
    private static decimal CalculateHealingBenefit(SupportSkill skill, IMonster caster, IMonster recipient)
    {
        if (recipient.CurrentHealth <= 0 || recipient.MaxHealth <= 0)
            return 0M;

        if (recipient.CurrentHealth >= recipient.MaxHealth)
            return 0M;

        var healingPower = skill.CalculateSupportPower(caster, recipient);
        var healingReduction = recipient.ActiveEffectManager.GetHealingReduction();

        var result = HealingCalculator.CalculateHealing(healingPower, healingReduction, recipient.CurrentHealth, recipient.MaxHealth);

        return result.Restored * GetHealingWeight(recipient);
    }

    private static decimal GetHealingWeight(IMonster recipient)
    {
        var healthRatio = Math.Clamp((decimal)recipient.CurrentHealth / recipient.MaxHealth, 0.0M, 1.0M);

        return healthRatio switch
        {
            <= 0.20M => 1.50M,
            <= 0.40M => 1.25M,
            <= 0.70M => 0.85M,
            _ => 0.40M
        };
    }

    // -------------------------------------------------------
    // Temporary modifier evaluation
    // -------------------------------------------------------
    private static decimal CalculateModifierBenefit(SupportSkill skill, IMonster caster, ITargetable recipient)
    {
        if (skill.Duration <= 0)
            return 0M;

        var applicableModifier = skill.CalculateApplicableSupportPower(caster, recipient);

        if (skill.SupportEffect == SupportEffectType.Reduce)
        {
            applicableModifier = Math.Min(applicableModifier, recipient.GetStat(skill.StatAffected));
        }

        if (applicableModifier <= 0M)
            return 0M;

        var duration = skill.Duration + 1L;
        var weight = GetModifierWeight(skill.StatAffected);

        return applicableModifier * duration * weight;
    }

    private static decimal GetModifierWeight(StatType stat)
    {
        return stat switch
        {
            StatType.Attack or StatType.Magic => OffensiveModifierWeight,
            StatType.Defense or StatType.Resistance => DefensiveModifierWeight,
            StatType.Speed => SpeedModifierWeight,
            _ => 0.0M
        };
    }
}