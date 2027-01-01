using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Combat;

public static class DiagnosticSkillHelper
{
    private const decimal PercentageDivisor = 100M;

    #region Skill Eligibility

    public static bool IsRegular(DamageSkill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        return skill is not (UltimateSkill or BossSkill);
    }

    public static bool MeetsThreatRequirement(Monster monster, Skill skill)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(skill);

        return skill.MinimumThreatLevel is not { } threat ||
               (Enum.IsDefined(threat) && (int)monster.ThreatLevel >= (int)threat);
    }

    public static bool Eligible(Monster monster, Skill skill)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(skill);

        return skill.RequiredLevel <= monster.Level && MeetsThreatRequirement(monster, skill);
    }

    public static bool Eligible(Player player, Skill skill)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(skill);

        return skill.RequiredLevel <= player.Level &&
               skill.MinimumThreatLevel == null;
    }

    public static bool IsSkillReady(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        return skill switch
        {
            BossSkill bossSkill => bossSkill.IsReady,
            UltimateSkill ultimateSkill => ultimateSkill.IsReady,
            _ => !skill.IsOnCooldown
        };
    }

    public static bool IsAffordable(Player player, Skill skill, bool maximumResource = false)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(skill);

        var resource = maximumResource
            ? player.Archetype.MaxResource
            : player.Archetype.CurrentResource;

        return skill.Cost <= resource;
    }

    #endregion

    #region Available Damage Skills

    public static List<DamageSkill> MonsterSkills(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return monster.Skills.OfType<DamageSkill>()
            .Where(skill => skill.TargetType == TargetType.SingleEnemy && Eligible(monster, skill))
            .ToList();
    }

    public static List<DamageSkill> PlayerSkills(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        return player.Archetype.Skills.OfType<DamageSkill>()
            .Where(skill => Eligible(player, skill) && IsAffordable(player, skill, maximumResource: true))
            .Where(skill => skill.TargetType is TargetType.SingleEnemy or TargetType.AllEnemies)
            .ToList();
    }

    #endregion

    #region Healing Skill Identification

    public static bool IsHealing(SupportSkill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        return skill is
        {
            StatAffected: StatType.Health,
            SupportEffect: SupportEffectType.Boost
        };
    }

    public static bool SelfHeal(SupportSkill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        return IsHealing(skill) && skill.TargetType == TargetType.Self;
    }

    #endregion

    #region Skill Power Estimation

    public static decimal PercentagePower(decimal value, int percentage, bool minimumOne = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(percentage);

        if (value <= 0M || percentage == 0)
            return 0M;

        var power = value * (percentage / PercentageDivisor);

        return minimumOne ? Math.Max(1M, power) : power;
    }

    #endregion

    #region Healing Estimation

    // Unrounded requested healing before status prevention,
    // missing-health restrictions or final HP rounding.
    public static decimal RequestedHealing(int health, SupportSkill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentOutOfRangeException.ThrowIfNegative(health);

        if (!IsHealing(skill))
            throw new ArgumentException("Skill must be a healing skill.", nameof(skill));

        if (health == 0)
            return 0M;

        return PercentagePower(health, skill.Power, minimumOne: true);
    }

    // Structured healing preview retaining requested power,
    // prevention, overhealing, rounding and actual restoration.
    public static HealingCalculator.HealingResult PreviewHealing(
        int maximumHealth, int currentHealth, SupportSkill skill, decimal healingReduction = 0M)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumHealth);
        ArgumentOutOfRangeException.ThrowIfNegative(currentHealth);
        ArgumentOutOfRangeException.ThrowIfNegative(healingReduction);

        if (currentHealth > maximumHealth)
            throw new ArgumentOutOfRangeException(nameof(currentHealth));

        var requested = RequestedHealing(maximumHealth, skill);

        return HealingCalculator.CalculateHealing(requested, healingReduction, currentHealth, maximumHealth);
    }

    // Preserve the existing theoretical maximum effective healing behavior.
    // The returned decimal represents a rounded integer HP outcome.
    public static decimal Healing(int health, SupportSkill skill)
    {
        return PreviewHealing(health, 0, skill).Restored;
    }

    // Effective healing for a specific health deficit and effect state.
    public static decimal EstimateHealing(
        int maximumHealth, int currentHealth, SupportSkill skill, decimal healingReduction = 0M)
    {
        return PreviewHealing(maximumHealth, currentHealth, skill, healingReduction).Restored;
    }

    // Healing remaining after status prevention, before missing-health
    // restrictions or final rounding.
    public static decimal DesiredHealing(
        int maximumHealth, SupportSkill skill, decimal healingReduction = 0M)
    {
        var preview = PreviewHealing(maximumHealth, 0, skill, healingReduction);

        return preview.Requested - preview.PreventedByEffects;
    }

    // Applicable unrounded healing after prevention and overhealing.
    public static decimal ApplicableHealing(
        int maximumHealth, int currentHealth, SupportSkill skill, decimal healingReduction = 0M)
    {
        var preview = PreviewHealing(maximumHealth, currentHealth, skill, healingReduction);

        return preview.Requested - preview.PreventedByEffects - preview.Overhealing;
    }

    #endregion

    #region Skill Assignment Classification

    public static string GetSkillAssignmentCategory(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        return skill switch
        {
            BossSkill => "BossSignature",
            UltimateSkill => "Ultimate",
            DamageSkill => "Damage",

            SupportSkill { StatAffected: StatType.Health } support => support.TargetType switch
            {
                TargetType.Self => "SelfHealing",
                TargetType.SingleAlly => "AllyHealing",
                TargetType.AllAllies => "GroupHealing",
                _ => "InvalidHealing"
            },

            SupportSkill support => support.TargetType switch
            {
                TargetType.Self => "SelfBuff",
                TargetType.SingleEnemy => "Debuff",
                TargetType.AllAllies => "GroupBuff",
                TargetType.SingleAlly => "AllyBuff",
                TargetType.AllEnemies => "GroupDebuff",
                _ => "InvalidSupport"
            },

            _ => "Unknown"
        };
    }

    #endregion
}