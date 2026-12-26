using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Combat.Messages;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Behaviors;

public class MonsterCombatBehavior
{
    private readonly IRandomProvider _random;
    private DamageResolver _damageResolver;

    private int _martialDamageCount;
    private int _magicalDamageCount;

    public MonsterCombatBehavior(IRandomProvider randomProvider)
    {
        _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));
        _damageResolver = new DamageResolver(_random);
    }

    #region Configuration

    public void ConfigureDamageResolver(ILogger<DamageResolver> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        _damageResolver = new DamageResolver(_random, logger);
    }

    #endregion

    #region Offensive Combat

    public static AttackResolutionResult MakeBasicAttack(Monster monster, IPlayer target, Func<bool> applyStatusEffect, decimal multiplier = 1.0M)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(applyStatusEffect);

        var attack = CreateBasicAttackDamage(monster, multiplier);

        if (attack is { StandardDamage: 0, ElementalDamage: 0 })
            throw new AttackException($"{monster.Name}'s attack has been completely suppressed!");

        DamageCalculator.ValidateInputs(attack);

        if (attack.StandardDamage > 0)
        {
            monster.AddActionItem(CombatActionMessages.MonsterStandardAttack(monster.Name, attack.StandardDamage, monster.DamageType));
        }

        if (attack.ElementalDamage > 0)
        {
            monster.AddActionItem(CombatActionMessages.MonsterElementalAttack(monster.Name, attack.ElementalDamage, monster.AttackElement));
        }

        var result = target.TakeDamage(attack);

        if (result is { IsDodged: false, FinalElementalDamage: > 0 })
        {
            if (applyStatusEffect())
                RegisterElementalStatusEffect(monster, target);

            RegisterElementalDoTEffect(monster, target);
        }

        return result;
    }

    public static AttackDamage CreateBasicAttackDamage(Monster monster, decimal multiplier = 1.0M)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegative(multiplier);

        var scaledDamage = monster.GetEffectiveOffensiveStat(monster.DamageType) * multiplier;
        var corruptedModifier = monster.ActiveEffectManager.GetOutgoingDamageDecrease();

        var effectiveStandardDamage = Math.Max(0M, scaledDamage - corruptedModifier);
        var effectiveElementalDamage = Math.Max(0M, (monster.ElementalPower ?? 0) - corruptedModifier);

        return new AttackDamage(effectiveStandardDamage, monster.DamageType, effectiveElementalDamage,
            effectiveElementalDamage > 0M ? monster.AttackElement : null);
    }

    #endregion

    #region Defensive Combat

    public AttackResolutionResult TakeDamage(Monster monster, AttackDamage attack)
{
    ArgumentNullException.ThrowIfNull(monster);
    ArgumentNullException.ThrowIfNull(attack);

    var modifiers = monster.GetDamageModifiers();

    var updatedAttack = DamageCalculator.ApplyBlindedBonus(attack, monster.ActiveEffectManager.GetIncomingDamageIncrease());

    var result = _damageResolver.ResolveMonsterDamage(updatedAttack, modifiers, monster.GetEffectiveDodgeChance());

    if (result.IsDodged)
    {
        monster.AddActionItem(CombatActionMessages.MonsterDodges(monster.Name));
        return result;
    }

    // Calculate damage safely before modifying health.
    var totalDamage = (long)result.FinalStandardDamage + result.FinalElementalDamage;

    var newHealth = (int)Math.Max(int.MinValue, monster.CurrentHealth - totalDamage);

    // Calculate damage record changes before modifying state.
    var damageType = result.StandardDamageType;

    int? newDamageCount = damageType switch
    {
        DamageType.Martial => checked(_martialDamageCount + 1),
        DamageType.Magical => checked(_magicalDamageCount + 1),
        _ => null
    };

    // Apply damage record changes.
    if (newDamageCount.HasValue)
    {
        switch (damageType)
        {
            case DamageType.Martial:
                _martialDamageCount = newDamageCount.Value;
                break;

            case DamageType.Magical:
                _magicalDamageCount = newDamageCount.Value;
                break;
        }
    }

    monster.AddActionItem(CombatActionMessages.MonsterTakesDamage(monster.Name, result.FinalStandardDamage));

    if (result.FinalElementalDamage != 0)
    {
        monster.AddActionItem(CombatActionMessages.MonsterTakesElementalDamage(monster.Name, result.FinalElementalDamage, result.Element));
    }

    if (result is { IncomingElementalDamage: > 0M, FinalElementalDamage: 0 })
    {
        monster.AddActionItem(CombatActionMessages.MonsterNegatesElementalDamage(monster.Name, result.Element));
    }

    monster.CurrentHealth = newHealth;

    return result with { TargetDied = monster.CurrentHealth <= 0 };
}

    public static DoTEffectResult ApplyElementalDamage(Monster monster, decimal damage, ElementType element)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegative(damage);

        if (!Enum.IsDefined(element))
            throw new ArgumentOutOfRangeException(nameof(element));

        var healthBefore = monster.CurrentHealth;
        var actualDamage = damage;

        if (monster.Resilience == element)
        {
            actualDamage = 0M;
        }
        else if (monster.Vulnerability == element)
        {
            actualDamage *= 1.50M;
        }

        var finalDamage = DamageCalculator.RoundFinalDamage(actualDamage);

        monster.CurrentHealth = (int)Math.Max(int.MinValue, (long)monster.CurrentHealth - finalDamage);

        var died = monster.CurrentHealth <= 0;

        monster.AddActionItem(finalDamage > 0
            ? CombatActionMessages.MonsterTakesElementalDoTDamage(monster.Name, element, finalDamage)
            : CombatActionMessages.MonsterResistsElementalDoT(monster.Name, element));

        return new DoTEffectResult(damage, finalDamage, element, died)
        {
            MitigatedDamage = actualDamage,
            TargetHealthBefore = healthBefore,
            TargetHealthAfter = monster.CurrentHealth
        };
    }

    #endregion

    #region Damage History

    public bool MoreMartialDamageTaken()
    {
        return _martialDamageCount > _magicalDamageCount;
    }

    #endregion

    #region Healing

    public static void Heal(Monster monster, decimal regainedHealth)
    {
        ArgumentNullException.ThrowIfNull(monster);

        var result = HealingCalculator.CalculateHealing(regainedHealth, monster.ActiveEffectManager.GetHealingReduction(), monster.CurrentHealth, monster.MaxHealth);

        monster.CurrentHealth += result.Restored;

        monster.AddActionItem(CombatActionMessages.MonsterHeals(monster.Name, result.Restored));
    }

    #endregion

    #region Elemental Effects

    public bool ApplyStatusEffect(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);

        return ApplyElementalStatusEffect(monster, _random.NextDouble());
    }

    public static bool ApplyElementalStatusEffect(Monster monster, double roll)
    {
        ArgumentNullException.ThrowIfNull(monster);

        if (!double.IsFinite(roll) || roll < 0.0 || roll >= 1.0)
            throw new ArgumentOutOfRangeException(nameof(roll));

        var chance = monster.ThreatLevel switch
        {
            ThreatLevel.Low => 0.0,
            ThreatLevel.Medium => 5.0,
            ThreatLevel.High => 10.0,
            ThreatLevel.Elite => 20.0,
            ThreatLevel.Boss => 30.0,
            _ => throw new AttackException("Invalid Threat Level for monster")
        };

        return roll < chance / 100.0;
    }

    private static void RegisterElementalStatusEffect(Monster monster, IPlayer target)
    {
        var statusDuration = monster.ThreatLevel switch
        {
            ThreatLevel.Medium => 2,
            ThreatLevel.High => 3,
            ThreatLevel.Elite => 4,
            ThreatLevel.Boss => 6,
            _ => 0
        };

        var statusPower = monster.ThreatLevel switch
        {
            ThreatLevel.Medium => 3,
            ThreatLevel.High => 4,
            ThreatLevel.Elite => 5,
            ThreatLevel.Boss => 7,
            _ => 0
        };

        var statusType = GetStatusEffectType(monster.AttackElement!.Value);

        var statusEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(statusType),
            statusPower,
            statusDuration,
            sourceCaster: monster);

        var statusResult = target.ActiveEffectManager.Register(statusEffect);

        if (statusResult.Registration == RegistrationStatus.Registered)
        {
            monster.AddActionItem(CombatActionMessages.MonsterAppliesElementalStatus(monster.AttackElement.Value));
        }
        else if (statusResult.Registration == RegistrationStatus.Strengthened)
        {
            monster.AddActionItem(CombatActionMessages.MonsterStrengthensElementalStatus(monster.AttackElement.Value));
        }
    }

    private static void RegisterElementalDoTEffect(Monster monster, IPlayer target)
    {
        var dotPower = Math.Max(1M, monster.ElementalPower!.Value / 4M);

        var elementalDoTEffect = new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(monster.AttackElement!.Value),
            dotPower,
            3,
            sourceCaster: monster);

        var dotResult = target.ActiveEffectManager.Register(elementalDoTEffect);

        if (dotResult.Registration == RegistrationStatus.Registered)
        {
            monster.AddActionItem(CombatActionMessages.MonsterAppliesElementalDoT(monster.AttackElement.Value));
        }
        else if (dotResult.Registration == RegistrationStatus.Strengthened)
        {
            monster.AddActionItem(CombatActionMessages.MonsterStrengthensElementalDoT(monster.AttackElement.Value));
        }
    }

    #endregion
}