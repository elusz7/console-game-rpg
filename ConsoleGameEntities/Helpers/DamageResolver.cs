using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConsoleGameEntities.Helpers;

/// <summary>
/// Resolves incoming attacks by determining dodge outcomes
/// and calculating damage.
/// </summary>
public class DamageResolver(IRandomProvider randomProvider, ILogger<DamageResolver> logger)
{
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));
    private readonly ILogger<DamageResolver> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private const double MaximumDodgeChance = 0.33;

    public DamageResolver(IRandomProvider randomProvider) : this(randomProvider, NullLogger<DamageResolver>.Instance)
    {
    }

    /// <summary>
    /// Resolves an incoming attack against a monster.
    /// </summary>
    public AttackResolutionResult ResolveMonsterDamage(AttackDamage attack, MonsterDamageModifiers modifiers, double dodgeChance)
    {
        DamageCalculator.ValidateInputs(attack);
        DamageCalculator.ValidateMonsterModifiers(modifiers);

        LogIncomingAttack("Monster", attack);

        _logger.LogTrace("Monster defensive modifiers: Defense: {Defense}, Resistance: {Resistance}, Resilience: {Resilience}, Vulnerability: {Vulnerability}",
            modifiers.Defense, modifiers.Resistance, modifiers.Resilience, modifiers.Vulnerability);

        if (ResolveDodge("Monster", dodgeChance))
            return CreateDodgedResult("Monster", attack);

        var finalStandardDamage = CalculateStandardDamage("Monster", attack, modifiers.Defense, modifiers.Resistance);

        var finalElementalDamage = attack.ElementalDamage is 0
            ? 0
            : DamageCalculator.CalculateMonsterPrimordialDamage(
                attack.ElementalDamage, attack.Element!.Value, modifiers.Resilience, modifiers.Vulnerability);

        _logger.LogTrace("Monster elemental damage calculated. Incoming damage: {IncomingElementalDamage}, Element: {Element}, Resilience: {Resilience}, Vulnerability: {Vulnerability}, Final damage: {FinalElementalDamage}",
            attack.ElementalDamage, attack.Element, modifiers.Resilience, modifiers.Vulnerability, finalElementalDamage);

        return CreateResolvedResult("Monster", attack, finalStandardDamage, finalElementalDamage);
    }

    /// <summary>
    /// Resolves an incoming attack against a player.
    /// </summary>
    public AttackResolutionResult ResolvePlayerDamage(AttackDamage attack, PlayerDamageModifiers modifiers, double dodgeChance)
    {
        DamageCalculator.ValidateInputs(attack);
        DamageCalculator.ValidatePlayerModifiers(modifiers);

        LogIncomingAttack("Player", attack);

        _logger.LogTrace("Player defensive modifiers: Defense: {Defense}, Resistance: {Resistance}, Armor resilience: {ArmorResilience}",
            modifiers.Defense, modifiers.Resistance, modifiers.ArmorResilience);

        if (ResolveDodge("Player", dodgeChance))
            return CreateDodgedResult("Player", attack);

        var finalStandardDamage = CalculateStandardDamage("Player", attack, modifiers.Defense, modifiers.Resistance);

        var finalElementalDamage = attack.ElementalDamage is 0
            ? 0
            : DamageCalculator.CalculatePlayerPrimordialDamage(attack.ElementalDamage, modifiers.ArmorResilience);

        _logger.LogTrace("Player elemental damage calculated. Incoming damage: {IncomingElementalDamage}, Element: {Element}, Armor resilience: {ArmorResilience}, Final damage: {FinalElementalDamage}",
            attack.ElementalDamage, attack.Element, modifiers.ArmorResilience, finalElementalDamage);

        return CreateResolvedResult("Player", attack, finalStandardDamage, finalElementalDamage);
    }

    private void LogIncomingAttack(string targetType, AttackDamage attack)
    {
        _logger.LogTrace("Resolving incoming damage against {TargetType}. Standard damage: {IncomingStandardDamage}, Damage type: {DamageType}, Elemental damage: {IncomingElementalDamage}, Element: {Element}",
            targetType, attack.StandardDamage, attack.DamageType, attack.ElementalDamage, attack.Element);
    }

    private bool ResolveDodge(string targetType, double dodgeChance)
    {
        var chance = Math.Clamp(dodgeChance, 0.0, MaximumDodgeChance);
        var roll = _random.NextDouble();
        var dodged = roll < chance;

        _logger.LogTrace("Dodge roll resolved for {TargetType}. Requested chance: {RequestedDodgeChance}, Effective chance: {EffectiveDodgeChance}, Roll: {DodgeRoll}, Dodged: {IsDodged}",
            targetType, dodgeChance, chance, roll, dodged);

        return dodged;
    }

    private int CalculateStandardDamage(string targetType, AttackDamage attack, int defense, int resistance)
    {
        var finalStandardDamage = attack.StandardDamage == 0
            ? 0
            : DamageCalculator.CalculateStandardDamage(attack.StandardDamage, attack.DamageType, defense, resistance);

        _logger.LogTrace("Standard damage calculated for {TargetType}. Incoming damage: {IncomingStandardDamage}, Damage type: {DamageType}, Defense: {Defense}, Resistance: {Resistance}, Final damage: {FinalStandardDamage}",
            targetType, attack.StandardDamage, attack.DamageType, defense, resistance, finalStandardDamage);

        return finalStandardDamage;
    }

    private AttackResolutionResult CreateDodgedResult(string targetType, AttackDamage attack)
    {
        _logger.LogDebug("Attack against {TargetType} was dodged. Avoided standard damage: {IncomingStandardDamage}, Avoided elemental damage: {IncomingElementalDamage}, Damage type: {DamageType}, Element: {Element}",
            targetType, attack.StandardDamage, attack.ElementalDamage, attack.DamageType, attack.Element);

        return new AttackResolutionResult(
            attack.StandardDamage,
            0,
            attack.DamageType,
            attack.ElementalDamage,
            0,
            attack.Element,
            true,
            false);
    }

    private AttackResolutionResult CreateResolvedResult(string targetType, AttackDamage attack, int finalStandardDamage, int finalElementalDamage)
    {
        _logger.LogDebug("Damage resolution completed for {TargetType}. Incoming standard damage: {IncomingStandardDamage}, Final standard damage: {FinalStandardDamage}, Incoming elemental damage: {IncomingElementalDamage}, Final elemental damage: {FinalElementalDamage}, Total final damage: {TotalFinalDamage}",
            targetType, attack.StandardDamage, finalStandardDamage, attack.ElementalDamage, finalElementalDamage, (long)finalStandardDamage + finalElementalDamage);

        return new AttackResolutionResult(
            attack.StandardDamage,
            finalStandardDamage,
            attack.DamageType,
            attack.ElementalDamage,
            finalElementalDamage,
            attack.Element,
            false,
            false);
    }
}