using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ConsoleGameEntities.Helpers;

/// <summary>
/// Resolves incoming attacks by determining dodge outcomes
/// and calculating final applied damage.
/// </summary>
public class DamageResolver(IRandomProvider randomProvider, ILogger<DamageResolver> logger)
{
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));
    private readonly ILogger<DamageResolver> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private const decimal MaximumDodgeChance = 0.33M;

    public DamageResolver(IRandomProvider randomProvider) : this(randomProvider, NullLogger<DamageResolver>.Instance)
    {
    }

    #region Damage Resolution

    /// <summary>
    /// Resolves an incoming attack against a monster.
    /// </summary>
    public AttackResolutionResult ResolveMonsterDamage(AttackDamage attack, MonsterDamageModifiers modifiers, decimal dodgeChance)
    {
        DamageCalculator.ValidateInputs(attack);
        DamageCalculator.ValidateMonsterModifiers(modifiers);

        LogIncomingAttack("Monster", attack);

        _logger.LogTrace("Monster defensive modifiers: Defense: {Defense}, Resistance: {Resistance}, Resilience: {Resilience}, Vulnerability: {Vulnerability}",
            modifiers.Defense, modifiers.Resistance, modifiers.Resilience, modifiers.Vulnerability);

        if (ResolveDodge("Monster", dodgeChance))
            return CreateDodgedResult("Monster", attack);

        var (standardDamage, elementalDamage) = DamageCalculator.CalculateMonsterDamage(attack, modifiers);

        var finalStandardDamage = DamageCalculator.RoundFinalDamage(standardDamage);
        var finalElementalDamage = DamageCalculator.RoundFinalDamage(elementalDamage);

        _logger.LogTrace("Standard damage calculated for {TargetType}. Incoming standard damage: {IncomingStandardDamage}, Damage type: {DamageType}, Defense: {Defense}, Resistance: {Resistance}, Final damage: {FinalStandardDamage}",
            "Monster", attack.StandardDamage, attack.DamageType, modifiers.Defense, modifiers.Resistance, finalStandardDamage);

        _logger.LogTrace("Monster elemental damage calculated. Incoming damage: {IncomingElementalDamage}, Element: {Element}, Resilience: {Resilience}, Vulnerability: {Vulnerability}, Final damage: {FinalElementalDamage}",
            attack.ElementalDamage, attack.Element, modifiers.Resilience, modifiers.Vulnerability, finalElementalDamage);

        return CreateResolvedResult("Monster", attack, finalStandardDamage, finalElementalDamage);
    }

    /// <summary>
    /// Resolves an incoming attack against a player.
    /// </summary>
    public AttackResolutionResult ResolvePlayerDamage(AttackDamage attack, PlayerDamageModifiers modifiers, decimal dodgeChance)
    {
        DamageCalculator.ValidateInputs(attack);
        DamageCalculator.ValidatePlayerModifiers(modifiers);

        LogIncomingAttack("Player", attack);

        _logger.LogTrace("Player defensive modifiers: Defense: {Defense}, Resistance: {Resistance}, Armor resilience: {ArmorResilience}",
            modifiers.Defense, modifiers.Resistance, modifiers.ArmorResilience);

        if (ResolveDodge("Player", dodgeChance))
            return CreateDodgedResult("Player", attack);

        var (standardDamage, elementalDamage) = DamageCalculator.CalculatePlayerDamage(attack, modifiers);

        var finalStandardDamage = DamageCalculator.RoundFinalDamage(standardDamage);
        var finalElementalDamage = DamageCalculator.RoundFinalDamage(elementalDamage);

        _logger.LogTrace("Standard damage calculated for {TargetType}. Incoming standard damage: {IncomingStandardDamage}, Damage type: {DamageType}, Defense: {Defense}, Resistance: {Resistance}, Final damage: {FinalStandardDamage}",
            "Player", attack.StandardDamage, attack.DamageType, modifiers.Defense, modifiers.Resistance, finalStandardDamage);

        _logger.LogTrace("Player elemental damage calculated. Incoming damage: {IncomingElementalDamage}, Element: {Element}, Armor resilience: {ArmorResilience}, Final damage: {FinalElementalDamage}",
            attack.ElementalDamage, attack.Element, modifiers.ArmorResilience, finalElementalDamage);

        return CreateResolvedResult("Player", attack, finalStandardDamage, finalElementalDamage);
    }

    #endregion

    #region Dodge Resolution

    private bool ResolveDodge(string targetType, decimal dodgeChance)
    {
        var chance = Math.Clamp(dodgeChance, 0M, MaximumDodgeChance);
        var randomRoll = _random.NextDouble();

        if (!double.IsFinite(randomRoll) || randomRoll < 0.0 || randomRoll >= 1.0)
            throw new InvalidOperationException("The random provider returned an invalid dodge roll.");

        var roll = (decimal)randomRoll;
        var dodged = roll < chance;

        _logger.LogTrace("Dodge roll resolved for {TargetType}. Requested chance: {RequestedDodgeChance}, Effective chance: {EffectiveDodgeChance}, Roll: {DodgeRoll}, Dodged: {IsDodged}",
            targetType, dodgeChance, chance, roll, dodged);

        return dodged;
    }

    #endregion

    #region Result Construction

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

    #endregion

    #region Logging

    private void LogIncomingAttack(string targetType, AttackDamage attack)
    {
        _logger.LogTrace("Resolving incoming damage against {TargetType}. Standard damage: {IncomingStandardDamage}, Damage type: {DamageType}, Elemental damage: {IncomingElementalDamage}, Element: {Element}",
            targetType, attack.StandardDamage, attack.DamageType, attack.ElementalDamage, attack.Element);
    }

    #endregion
}