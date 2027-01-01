using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Combat.Messages;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.PlayableCharacters.Behaviors;

public class PlayerCombatBehavior
{
    private readonly IRandomProvider _random;
    private readonly PlayerEquipmentManager _equipmentManager;
    private DamageResolver _damageResolver;

    public PlayerCombatBehavior(IRandomProvider randomProvider)
    {
        _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));
        _equipmentManager = new PlayerEquipmentManager(_random);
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

    public AttackResolutionResult Attack(Player player, ITargetable target)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(target);

        var (weapon, standard, elemental) = CalculatePlayerDamage(player);

        var element = elemental > 0
            ? weapon.EquippedRune?.InventoryRune.Rune.Element
            : null;

        var attack = new AttackDamage(standard, weapon.DamageType, elemental, element);

        player.AddActionItem(CombatActionMessages.PlayerAttack(weapon.Name));

        if (elemental > 0 && element.HasValue)
        {
            player.AddActionItem(CombatActionMessages.PlayerWeaponElementalAttack(elemental, element.Value));
        }

        var result = target.TakeDamage(attack);

        if (result is { IsDodged: false, FinalElementalDamage: > 0 })
        {
            if (weapon.ApplyEquippedRuneStatusEffect())
                RegisterStatusEffect(player, weapon, target);

            RegisterDotEffect(player, weapon, target);
        }

        PlayerEquipmentManager.CheckWeaponDurability(player);

        return result;
    }

    private static (Weapon weapon, decimal standard, decimal elemental) CalculatePlayerDamage(Player player)
    {
        var weapon = PlayerEquipmentManager.EquippedWeapon(player)
                     ?? throw new EquipmentException("You need to equip a weapon before attacking.");

        var standardDamage = PlayerStatCalculator.GetBasicAttackPower(player, weapon.DamageType);

        var corruptedModifier = player.ActiveEffectManager.GetOutgoingDamageDecrease();

        var actualStandardDamage = Math.Max(0M, standardDamage - corruptedModifier);
        var actualElementalDamage = Math.Max(0M, weapon.GetEquippedRuneElementalPower() - corruptedModifier);

        if (actualStandardDamage == 0M && actualElementalDamage == 0M)
            throw new AttackException("Your attack is completely suppressed!");

        return (weapon, actualStandardDamage, actualElementalDamage);
    }

    #endregion

    #region Defensive Combat

    public AttackResolutionResult TakeDamage(Player player, AttackDamage attack)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(attack);

        var modifiers = player.GetDamageModifiers(attack.Element);

        var updatedAttack = DamageCalculator.ApplyBlindedBonus(attack, player.ActiveEffectManager.GetIncomingDamageIncrease());

        var result = _damageResolver.ResolvePlayerDamage(updatedAttack, modifiers, player.GetEffectiveDodgeChance());

        if (result.IsDodged)
        {
            player.AddActionItem(CombatActionMessages.PlayerDodges());
            return result;
        }

        var totalDamage = (long)result.FinalStandardDamage + result.FinalElementalDamage;

        player.CurrentHealth = (int)Math.Max(int.MinValue, player.CurrentHealth - totalDamage);

        player.AddActionItem(CombatActionMessages.PlayerTakesDamage(result.FinalStandardDamage, player.CurrentHealth, player.MaxHealth));

        if (result.FinalElementalDamage != 0)
        {
            player.AddActionItem(CombatActionMessages.PlayerTakesElementalDamage(result.FinalElementalDamage, result.Element, player.CurrentHealth, player.MaxHealth));
        }

        if (result is { IncomingElementalDamage: > 0M, FinalElementalDamage: 0 })
        {
            player.AddActionItem(CombatActionMessages.PlayerNegatesElementalDamage(result.Element, player.CurrentHealth, player.MaxHealth));
        }

        _equipmentManager.CheckArmorDurability(player, result.StandardDamageType);

        if (player.CurrentHealth <= 0)
            return result with { TargetDied = true };

        return result;
    }

    public static DoTEffectResult ApplyElementalDamage(Player player, decimal damage, ElementType element)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentOutOfRangeException.ThrowIfNegative(damage);

        if (!Enum.IsDefined(element))
            throw new ArgumentOutOfRangeException(nameof(element));

        var healthBefore = player.CurrentHealth;

        var resilience = PlayerEquipmentManager.EquippedResilience(player, element);

        var actualDamage = DamageCalculator.CalculatePlayerPrimordialDamage(damage, resilience);
        var appliedDamage = DamageCalculator.RoundFinalDamage(actualDamage);

        player.CurrentHealth = (int)Math.Max(int.MinValue, (long)player.CurrentHealth - appliedDamage);

        var dead = player.CurrentHealth <= 0;

        if (appliedDamage > 0)
        {
            player.AddActionItem(CombatActionMessages.PlayerTakesElementalDoTDamage(
                element, appliedDamage, player.CurrentHealth, player.MaxHealth));
        }

        return new DoTEffectResult(damage, appliedDamage, element, dead)
        {
            MitigatedDamage = actualDamage,
            TargetHealthBefore = healthBefore,
            TargetHealthAfter = player.CurrentHealth
        };
    }

    #endregion

    #region Healing

    public static void Heal(Player player, decimal regainedHealth)
    {
        ArgumentNullException.ThrowIfNull(player);

        var result = HealingCalculator.CalculateHealing(
            regainedHealth,
            player.ActiveEffectManager.GetHealingReduction(),
            player.CurrentHealth,
            player.MaxHealth);

        player.CurrentHealth += result.Restored;

        player.AddActionItem(CombatActionMessages.PlayerHeals(result.Restored, player.CurrentHealth, player.MaxHealth));
    }

    #endregion

    #region Elemental Effects

    private static void RegisterDotEffect(Player player, Weapon weapon, ITargetable target)
    {
        var rune = weapon.GetEquippedRune();
        var dotEffects = weapon.GetEquippedRuneDoT();

        var elementalDoTEffect = new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(rune.Element),
            dotEffects.dotDamage,
            rune.Duration,
            sourceCaster: player,
            sourceRune: rune);

        var dotResult = target.ActiveEffectManager.Register(elementalDoTEffect);

        if (dotResult.Registration == RegistrationStatus.Registered)
        {
            player.AddActionItem(CombatActionMessages.PlayerAppliesWeaponDoT(dotEffects.dotDamageType));
        }
        else if (dotResult.Registration == RegistrationStatus.Strengthened)
        {
            player.AddActionItem(CombatActionMessages.PlayerStrengthensWeaponDoT(dotEffects.dotDamageType));
        }
    }

    private static void RegisterStatusEffect(Player player, Weapon weapon, ITargetable target)
    {
        var rune = weapon.GetEquippedRune();
        var statusEffect = weapon.GetEquippedRuneElementalStatusEffect();

        var statusActiveEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(statusEffect),
            weapon.GetEquippedRuneStatusEffectPower(),
            rune.Duration,
            sourceCaster: player,
            sourceRune: rune);

        var statusResult = target.ActiveEffectManager.Register(statusActiveEffect);

        if (statusResult.Registration == RegistrationStatus.Registered)
        {
            player.AddActionItem(CombatActionMessages.PlayerAppliesElementalStatus(statusEffect));
        }
        else if (statusResult.Registration == RegistrationStatus.Strengthened)
        {
            player.AddActionItem(CombatActionMessages.PlayerStrengthensElementalStatus(statusEffect));
        }
    }

    #endregion
}