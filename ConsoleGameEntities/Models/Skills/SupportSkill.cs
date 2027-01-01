using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Skills;

public class SupportSkill : Skill
{
    public int Duration { get; set; }
    public StatType StatAffected { get; set; }
    public SupportEffectType SupportEffect { get; set; }

    [NotMapped] protected override bool AllowsAllyTargets => true;

    public event Action<ITargetable, SkillResolutionResult>? ActivationResolved;

    #region Skill Execution

    public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
    {
        if (IsOnCooldown)
            throw new SkillCooldownException();

        ValidateCasterRequirements(caster);
        ValidateSupportTargets(caster, singleEnemy, multipleEnemies);

        if (StatAffected == StatType.Health)
            return ExecuteSkill(caster, singleEnemy, multipleEnemies);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Duration);

        return Duration >= Cooldown
            ? throw new InvalidSkillConfigurationException("Support effect duration must be shorter than cooldown.")
            : ExecuteSkill(caster, singleEnemy, multipleEnemies);
    }

    private SkillResolutionResult ExecuteSkill(ITargetable self, ITargetable? singleEnemy, List<ITargetable>? multipleEnemies)
    {
        if (self is Player player)
            ConsumePlayerResources(player);

        var appliedResults = new List<SupportEffectResolutionResult>();

        void ApplyToTarget(ITargetable target)
        {
            var result = TryApplyEffect(self, target);

            if (result != null)
                appliedResults.Add(result);
        }

        try
        {
            switch (TargetType)
            {
                case TargetType.Self:
                    ApplyToTarget(self);
                    break;

                case TargetType.SingleEnemy:
                case TargetType.SingleAlly:
                    ApplyToTarget(singleEnemy!);
                    break;

                case TargetType.AllEnemies:
                case TargetType.AllAllies:
                    foreach (var target in multipleEnemies!)
                        ApplyToTarget(target);

                    break;

                default:
                    throw new InvalidSkillConfigurationException("Unsupported support skill target type.");
            }

            if (appliedResults.Count == 0)
                throw new InvalidTargetException("Support");

            self.AddActionItem(this);

            Reset();
        }
        catch
        {
            if (appliedResults.Count == 0)
            {
                if (self is Player p)
                    RefundPlayerResources(p);
            }
            else
            {
                Reset();
            }

            throw;
        }

        var skillResult = new SkillResolutionResult(this, [])
        {
            SupportResults = appliedResults.AsReadOnly()
        };

        ActivationResolved?.Invoke(self, skillResult);

        return skillResult;
    }

    #endregion

    #region Effect Application

    private SupportEffectResolutionResult? TryApplyEffect(ITargetable caster, ITargetable target)
    {
        var requestedPower = CalculateSupportPower(caster, target);

        if (requestedPower <= 0M)
            return null;

        return StatAffected == StatType.Health
            ? TryApplyHealing(target, requestedPower)
            : TryApplyStatModifier(caster, target, requestedPower);
    }

    private static SupportEffectResolutionResult? TryApplyHealing(ITargetable target, decimal requestedHealing)
    {
        var currentHealth = checked((int)target.GetStat(StatType.Health));
        var maxHealth = GetMaximumHealth(target);

        if (currentHealth <= 0 || currentHealth >= maxHealth)
            return null;

        var healingReduction = target.ActiveEffectManager.GetHealingReduction();

        var result = HealingCalculator.CalculateHealing(
            requestedHealing, healingReduction, currentHealth, maxHealth);

        if (result.Restored <= 0)
            return null;

        target.Heal(requestedHealing);

        var healthAfter = target.GetStat(StatType.Health);

        return new SupportEffectResolutionResult(
            target,
            StatType.Health,
            SupportEffectType.Boost,
            requestedHealing,
            result.EffectivePower - result.Overhealing,
            currentHealth,
            healthAfter,
            0)
        {
            Healing = result
        };
    }

    private SupportEffectResolutionResult? TryApplyStatModifier(ITargetable caster, ITargetable target, decimal requestedPower)
    {
        var identityKey = new SupportSkillEffectKey(this);

        if (target.ActiveEffectManager.GetByIdentityKey(identityKey) != null)
            return null;

        var baseStat = Math.Max(0M, target.GetBaseStat(StatAffected));
        var statBefore = target.GetStat(StatAffected);

        var applicablePower = target.ActiveEffectManager.GetApplicableSupportModifier(
            StatAffected, SupportEffect, baseStat, requestedPower);

        if (applicablePower <= 0M)
            return null;

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            identityKey,
            power: requestedPower,
            duration: Duration,
            sourceCaster: caster,
            sourceSkill: this);

        var result = target.ActiveEffectManager.Register(effect);

        if (result.Registration != RegistrationStatus.Registered)
            return null;

        var statAfter = target.GetStat(StatAffected);

        return new SupportEffectResolutionResult(
            target,
            StatAffected,
            SupportEffect,
            requestedPower,
            applicablePower,
            statBefore,
            statAfter,
            Duration);
    }

    #endregion

    #region Power Calculation

    public decimal CalculateSupportPower(ITargetable caster, ITargetable target)
    {
        ArgumentNullException.ThrowIfNull(caster);
        ArgumentNullException.ThrowIfNull(target);

        if (caster is not (Player or Monster _))
            throw new InvalidOperationException("Invalid caster type.");

        var isHealing = StatAffected == StatType.Health;

        var baseValue = isHealing
            ? GetMaximumHealth(target)
            : target.GetBaseStat(StatAffected);

        return CalculatePercentagePower(baseValue, minimumOne: isHealing);
    }

    public decimal CalculateApplicableSupportPower(ITargetable caster, ITargetable target)
    {
        ArgumentNullException.ThrowIfNull(caster);
        ArgumentNullException.ThrowIfNull(target);

        var requestedPower = CalculateSupportPower(caster, target);

        if (StatAffected == StatType.Health)
            return requestedPower;

        var baseStat = Math.Max(0M, target.GetBaseStat(StatAffected));

        return target.ActiveEffectManager.GetApplicableSupportModifier(
            StatAffected, SupportEffect, baseStat, requestedPower);
    }

    private static int GetMaximumHealth(ITargetable target)
    {
        return target switch
        {
            Player player => player.MaxHealth,
            Monster monster => monster.MaxHealth,
            _ => throw new InvalidOperationException("Invalid target type.")
        };
    }

    #endregion

    #region Validation

    private void ValidateSupportTargets(ITargetable caster, ITargetable? singleEnemy, List<ITargetable>? multipleEnemies)
    {
        ValidateTargets(caster, singleEnemy, multipleEnemies);

        if (!Enum.IsDefined(StatAffected))
            throw new InvalidSkillConfigurationException("Invalid support stat.");

        if (!Enum.IsDefined(SupportEffect))
            throw new InvalidSkillConfigurationException("Invalid support effect.");

        if (StatAffected == StatType.Health)
        {
            if (SupportEffect != SupportEffectType.Boost)
                throw new InvalidSkillConfigurationException("Health support skills must restore health.");

            if (Duration != 0)
                throw new InvalidSkillConfigurationException("Healing skills must have a duration of zero.");
        }

        switch (TargetType)
        {
            case TargetType.Self:
                if (SupportEffect != SupportEffectType.Boost)
                    throw new InvalidSkillConfigurationException("Self-targeting support skills must boost stats.");

                break;

            case TargetType.SingleEnemy:
            case TargetType.AllEnemies:
                if (SupportEffect != SupportEffectType.Reduce)
                    throw new InvalidSkillConfigurationException("Enemy-targeting support skills must reduce stats.");

                if (caster is Monster && TargetType == TargetType.AllEnemies)
                    throw new InvalidSkillConfigurationException("Monsters can only target a single enemy.");

                break;

            case TargetType.SingleAlly:
            case TargetType.AllAllies:
                if (caster is not Monster _)
                    throw new InvalidSkillConfigurationException("Only monsters can use ally-targeting skills.");

                if (SupportEffect != SupportEffectType.Boost)
                    throw new InvalidSkillConfigurationException("Ally-targeting support skills must boost stats.");

                break;

            default:
                throw new InvalidSkillConfigurationException("Unsupported support skill target type.");
        }
    }

    #endregion

    #region Cloning

    public override SupportSkill Clone()
    {
        var clone = new SupportSkill
        {
            Duration = Duration,
            StatAffected = StatAffected,
            SupportEffect = SupportEffect
        };

        CopyTo(clone);

        return clone;
    }

    #endregion
}