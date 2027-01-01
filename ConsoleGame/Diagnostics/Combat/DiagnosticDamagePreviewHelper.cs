using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Behaviors;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticDamagePreviewHelper
{
    private const decimal MaximumDodgeChance = 0.33M;

    #region Damage Preview Model

    public readonly record struct DamagePreview(
        decimal RawStandardDamage,
        decimal RawElementalDamage,
        decimal MitigatedStandardDamage,
        decimal MitigatedElementalDamage,
        int FinalStandardDamage,
        int FinalElementalDamage)
    {
        public decimal RawTotal => RawStandardDamage + RawElementalDamage;
        public decimal MitigatedTotal => MitigatedStandardDamage + MitigatedElementalDamage;
        public decimal FinalTotal => (decimal)FinalStandardDamage + FinalElementalDamage;

        public decimal StandardDamagePrevented => Math.Max(0M, RawStandardDamage - MitigatedStandardDamage);
        public decimal ElementalDamagePrevented => Math.Max(0M, RawElementalDamage - MitigatedElementalDamage);

        public decimal TotalDamagePrevented => StandardDamagePrevented + ElementalDamagePrevented;

        public decimal StandardRoundingAdjustment => FinalStandardDamage - MitigatedStandardDamage;
        public decimal ElementalRoundingAdjustment => FinalElementalDamage - MitigatedElementalDamage;
        public decimal TotalRoundingAdjustment => StandardRoundingAdjustment + ElementalRoundingAdjustment;

        public int Standard => FinalStandardDamage;
        public int Elemental => FinalElementalDamage;
        public decimal RawElemental => RawElementalDamage;
        public decimal Total => FinalTotal;
    }

    #endregion

    #region Basic Attack Construction

    public static AttackDamage? CreatePlayerBasicAttackDamage(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        var weapon = DiagnosticEquipmentHelper.GetEquippedWeapon(player);

        if (weapon == null || weapon.Durability <= 0)
            return null;

        var attackPower = PlayerStatCalculator.GetBasicAttackPower(player, weapon.DamageType);
        var reduction = player.ActiveEffectManager.GetOutgoingDamageDecrease();

        var standardDamage = Math.Max(0M, attackPower - reduction);
        var elementalDamage = Math.Max(0M, weapon.GetEquippedRuneElementalPower() - reduction);
        var element = elementalDamage > 0M ? weapon.EquippedRune?.InventoryRune.Rune.Element : null;

        return new AttackDamage(standardDamage, weapon.DamageType, elementalDamage, element);
    }

    #endregion

    #region Damage Resolution Previews

    public static DamagePreview PreviewDamageToMonster(AttackDamage attack, Monster target)
    {
        using var profileDamageResolutionPreview = DiagnosticProfiler.Measure(ProfileArea.DamageResolutionPreview);
        ArgumentNullException.ThrowIfNull(attack);
        ArgumentNullException.ThrowIfNull(target);

        if (attack is { StandardDamage: 0M, ElementalDamage: 0M })
            return default;

        DamageCalculator.ValidateInputs(attack);

        var modifiers = target.GetDamageModifiers();

        var updatedAttack = DamageCalculator.ApplyBlindedBonus(attack, target.ActiveEffectManager.GetIncomingDamageIncrease());

        var (standardDamage, elementalDamage) = DamageCalculator.CalculateMonsterDamage(updatedAttack, modifiers);

        return CreateDamagePreview(updatedAttack, standardDamage, elementalDamage);
    }

    public static DamagePreview PreviewDamageToPlayer(AttackDamage attack, Player target)
    {
        using var profileDamageResolutionPreview = DiagnosticProfiler.Measure(ProfileArea.DamageResolutionPreview);
        ArgumentNullException.ThrowIfNull(attack);
        ArgumentNullException.ThrowIfNull(target);

        if (attack is { StandardDamage: 0M, ElementalDamage: 0M })
            return default;

        DamageCalculator.ValidateInputs(attack);

        var modifiers = target.GetDamageModifiers(attack.Element);

        var updatedAttack = DamageCalculator.ApplyBlindedBonus(attack, target.ActiveEffectManager.GetIncomingDamageIncrease());

        var (standardDamage, elementalDamage) = DamageCalculator.CalculatePlayerDamage(updatedAttack, modifiers);

        return CreateDamagePreview(updatedAttack, standardDamage, elementalDamage);
    }

    private static DamagePreview CreateDamagePreview(AttackDamage attack, decimal standardDamage, decimal elementalDamage)
    {
        return new DamagePreview(
            attack.StandardDamage,
            attack.ElementalDamage,
            standardDamage,
            elementalDamage,
            DamageCalculator.RoundFinalDamage(standardDamage),
            DamageCalculator.RoundFinalDamage(elementalDamage));
    }

    #endregion

    #region Basic Attack Previews

    public static DamagePreview PreviewBasicAttack(AttackDamage? attack, Monster target)
    {
        using var profileBasicDamagePreview = DiagnosticProfiler.Measure(ProfileArea.BasicDamagePreview);
        ArgumentNullException.ThrowIfNull(target);

        return attack == null ? default : PreviewDamageToMonster(attack, target);
    }

    public static DamagePreview PreviewBasicAttack(Player player, Monster target)
    {
        using var profileBasicDamagePreview = DiagnosticProfiler.Measure(ProfileArea.BasicDamagePreview);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(target);

        var attack = CreatePlayerBasicAttackDamage(player);

        return attack == null ? default : PreviewDamageToMonster(attack, target);
    }

    public static DamagePreview PreviewBasicAttack(Monster monster, Player target, decimal multiplier = 1M)
    {
        using var profileBasicDamagePreview = DiagnosticProfiler.Measure(ProfileArea.BasicDamagePreview);
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegative(multiplier);

        return PreviewDamageToPlayer(monster.CreateBasicAttackDamage(multiplier), target);
    }

    #endregion

    #region Skill Damage Previews

    public static DamagePreview PreviewSkillDamage(AttackDamage attack, Monster target)
    {
        using var profileSkillDamagePreview = DiagnosticProfiler.Measure(ProfileArea.SkillDamagePreview);

        return PreviewDamageToMonster(attack, target);
    }

    public static DamagePreview PreviewSkillDamage(AttackDamage attack, Player target)
    {
        using var profileSkillDamagePreview = DiagnosticProfiler.Measure(ProfileArea.SkillDamagePreview);

        return PreviewDamageToPlayer(attack, target);
    }

    public static DamagePreview PreviewSkillDamage(Player player, DamageSkill skill, Monster target)
    {
        using var profileSkillDamagePreview = DiagnosticProfiler.Measure(ProfileArea.SkillDamagePreview);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(target);

        return PreviewDamageToMonster(skill.CreateAttackDamage(player), target);
    }

    public static DamagePreview PreviewSkillDamage(Monster monster, DamageSkill skill, Player target)
    {
        using var profileSkillDamagePreview = DiagnosticProfiler.Measure(ProfileArea.SkillDamagePreview);
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(target);

        return PreviewDamageToPlayer(skill.CreateAttackDamage(monster), target);
    }

    #endregion

    #region Basic Attack Estimation

    public static decimal EstimateBasicAttackDamage(Player player, Monster target)
    {
        return PreviewBasicAttack(player, target).FinalTotal;
    }

    public static decimal EstimateBasicAttackDamage(Monster monster, Player target, decimal multiplier = 1M)
    {
        return PreviewBasicAttack(monster, target, multiplier).FinalTotal;
    }

    #endregion

    #region Skill Damage Estimation

    public static decimal EstimateSkillDamage(Player player, DamageSkill skill, Monster target)
    {
        return PreviewSkillDamage(player, skill, target).FinalTotal;
    }

    public static decimal EstimateSkillDamage(Monster monster, DamageSkill skill, Player target)
    {
        return PreviewSkillDamage(monster, skill, target).FinalTotal;
    }

    public static decimal EstimateSkillDamage(Player player, DamageSkill skill, List<Monster> targets)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(targets);

        var attack = skill.CreateAttackDamage(player);
        var allEnemies = skill.TargetType == TargetType.AllEnemies;

        decimal total = 0M;

        foreach (var target in targets)
        {
            if (target.CurrentHealth <= 0)
                continue;

            var damage = PreviewDamageToMonster(attack, target);

            total += EstimateEffectiveDamage(damage, target.CurrentHealth);

            if (!allEnemies)
                break;
        }

        return total;
    }

    #endregion

    #region Effective and Expected Damage

    public static decimal EstimateEffectiveDamage(DamagePreview damage, int currentHealth)
    {
        return Math.Min(Math.Max(0, currentHealth), damage.FinalTotal);
    }

    public static decimal EstimateExpectedDamage(DamagePreview damage, decimal dodgeChance)
    {
        var effectiveDodgeChance = Math.Clamp(dodgeChance, 0M, MaximumDodgeChance);

        return damage.FinalTotal * (1M - effectiveDodgeChance);
    }

    #endregion

    #region Raw Damage Estimation

    public static decimal Raw(AttackDamage attack)
    {
        ArgumentNullException.ThrowIfNull(attack);

        return attack.StandardDamage + attack.ElementalDamage;
    }

    public static decimal GetRawBasicDamage(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return Raw(monster.CreateBasicAttackDamage());
    }

    public static decimal GetRawSkillDamage(Monster monster, DamageSkill skill)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(skill);

        return Raw(skill.CreateAttackDamage(monster));
    }

    #endregion

    #region Dodge Estimation

    public static decimal MonsterDodge(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return Math.Clamp(monster.GetEffectiveDodgeChance(), 0M, MaximumDodgeChance);
    }

    #endregion
}