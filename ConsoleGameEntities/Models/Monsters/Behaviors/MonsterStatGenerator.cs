using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Behaviors;

public class MonsterStatGenerator(IRandomProvider randomProvider)
{
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private const int StatPrecision = 2;
    private const decimal DodgeChancePerLevel = 0.003M;
    private const int MinimumRegularMonsterHealth = 14;
    private const int MinimumRegularMonsterHealthUpperBound = 25;

    private const decimal EarlyHealthMultiplier = 0.75M;
    private const decimal EarlyHealthGrowthPerLevel = 0.05M;
    private const int EarlyHealthScalingStart = 5;
    private const int FullHealthScalingLevel = 10;

    private const decimal LateHealthGrowthPerLevel = 0.08M;

    #region Stat Generation

    public void SetLevel(Monster monster, int newLevel, MonsterScalingProfile profile)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(newLevel);
        ArgumentNullException.ThrowIfNull(profile);
        profile.Validate();

        var (healthMin, healthMax) = GetHealthRange(monster.ThreatLevel, newLevel, profile);
        var (attackMin, attackMax) = GetAttackRange(monster.ThreatLevel, profile);
        var (mitigationMin, mitigationMax) = GetMitigationRange(monster.ThreatLevel, newLevel);
        var (speedMin, speedMax) = GetSpeedRange(monster.ThreatLevel);

        // Generate all statistics before modifying the monster.
        var newAttack = GenerateDecimalStat(attackMin, attackMax);
        var (newDefense, newResistance) = GenerateMitigationStats(monster.DamageType, mitigationMin, mitigationMax);
        var newSpeed = GenerateDecimalStat(speedMin, speedMax);
        var newMaxHealth = _random.Next(healthMin, healthMax);
        var newDodgeChance = DodgeChancePerLevel * newLevel;

        // Apply the generated statistics.
        monster.Level = newLevel;
        monster.AttackPower = newAttack;
        monster.DefensePower = newDefense;
        monster.Resistance = newResistance;
        monster.AggressionLevel = newSpeed;
        monster.MaxHealth = newMaxHealth;

        // Preserve existing behavior even if the level has not changed.
        monster.CurrentHealth = newMaxHealth;
        monster.DodgeChance = newDodgeChance;
    }

    #endregion

    #region Stat Ranges

    private static (int min, int max) GetHealthRange(ThreatLevel threatLevel, int level, MonsterScalingProfile profile)
    {
        var (minHealthFactor, maxHealthFactor) = threatLevel switch
        {
            ThreatLevel.Low => (1.0M, 3.0M),
            ThreatLevel.Medium => (2.0M, 4.0M),
            ThreatLevel.High => (3.0M, 6.0M),
            ThreatLevel.Elite => (5.0M, 7.0M),
            ThreatLevel.Boss => (8.0M, 12.0M),
            _ => throw new ArgumentOutOfRangeException(nameof(threatLevel))
        };

        var healthMultiplier = GetHealthMultiplier(threatLevel, level);

        var healthMin = Math.Max(1, checked((int)Math.Round(profile.BaseDamage * minHealthFactor * healthMultiplier)));
        var healthMax = Math.Max(healthMin, checked((int)Math.Round(profile.BaseDamage * maxHealthFactor * healthMultiplier)));

        if (threatLevel != ThreatLevel.Boss)
        {
            healthMin = Math.Max(healthMin, MinimumRegularMonsterHealth);
            healthMax = Math.Max(healthMax, MinimumRegularMonsterHealthUpperBound);
        }

        return (healthMin, healthMax);
    }

    private static (decimal min, decimal max) GetAttackRange(ThreatLevel threatLevel, MonsterScalingProfile profile)
    {
        var (minDamagePercent, maxDamagePercent) = threatLevel switch
        {
            ThreatLevel.Low => (0.15M, 0.30M),
            ThreatLevel.Medium => (0.25M, 0.45M),
            ThreatLevel.High => (0.35M, 0.60M),
            ThreatLevel.Elite => (0.45M, 0.75M),
            ThreatLevel.Boss => (0.55M, 0.85M),
            _ => throw new ArgumentOutOfRangeException(nameof(threatLevel))
        };

        var attackMin = Math.Max(1M, profile.MaxHealth * minDamagePercent);
        var attackMax = Math.Max(attackMin, profile.MaxHealth * maxDamagePercent);

        return (attackMin, attackMax);
    }

    private static (decimal min, decimal max) GetMitigationRange(ThreatLevel threatLevel, int level)
    {
        var (minMitigation, maxMitigation) = threatLevel switch
        {
            ThreatLevel.Low => (1.0M, 2.0M),
            ThreatLevel.Medium => (1.5M, 3.0M),
            ThreatLevel.High => (2.0M, 4.0M),
            ThreatLevel.Elite => (3.0M, 5.0M),
            ThreatLevel.Boss => (4.0M, 6.0M),
            _ => throw new ArgumentOutOfRangeException(nameof(threatLevel))
        };

        var mitigationMin = Math.Max(1M, level * minMitigation);
        var mitigationMax = Math.Max(mitigationMin, level * maxMitigation);

        return (mitigationMin, mitigationMax);
    }

    private static (decimal min, decimal max) GetSpeedRange(ThreatLevel threatLevel)
    {
        var threatModifier = (int)threatLevel + 1M;

        var speedMin = 1M + threatModifier;
        var speedMax = 3M + threatModifier;

        return (speedMin, speedMax);
    }

    #endregion

    #region Random Stat Generation

    private decimal GenerateDecimalStat(decimal min, decimal max)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(min);

        if (max < min)
            throw new ArgumentOutOfRangeException(nameof(max));

        if (min == max)
            return min;

        var roll = _random.NextDouble();

        if (!double.IsFinite(roll) || roll < 0.0 || roll >= 1.0)
            throw new InvalidOperationException("The random provider returned an invalid probability.");

        var generatedStat = min + (max - min) * (decimal)roll;

        return Math.Clamp(Math.Round(generatedStat, StatPrecision, MidpointRounding.AwayFromZero), min, max);
    }

    private (decimal defense, decimal resistance) GenerateMitigationStats(DamageType damageType, decimal min, decimal max)
    {
        var totalMitigation = GenerateDecimalStat(min, max);

        var minimumDominantMitigation = Math.Ceiling(totalMitigation * 0.5M * 100M) / 100M;
        var dominantMitigation = GenerateDecimalStat(minimumDominantMitigation, totalMitigation);
        var secondaryMitigation = totalMitigation - dominantMitigation;

        return damageType switch
        {
            DamageType.Martial => (dominantMitigation, secondaryMitigation),
            DamageType.Magical => (secondaryMitigation, dominantMitigation),
            DamageType.Hybrid => SplitMitigationEvenly(totalMitigation),
            _ => throw new ArgumentOutOfRangeException(nameof(damageType))
        };
    }

    private static (decimal defense, decimal resistance) SplitMitigationEvenly(decimal totalMitigation)
    {
        var defense = Math.Round(totalMitigation * 0.5M, StatPrecision, MidpointRounding.AwayFromZero);

        return (defense, totalMitigation - defense);
    }

    #endregion

    #region Health Multipliers

    private static decimal GetHealthMultiplier(ThreatLevel threatLevel, int level)
    {
        if (threatLevel == ThreatLevel.Boss)
            return 1M;

        var earlyScalingLevels = Math.Clamp(level - EarlyHealthScalingStart, 0, FullHealthScalingLevel - EarlyHealthScalingStart);
        var lateScalingLevels = Math.Max(0, level - FullHealthScalingLevel);

        return EarlyHealthMultiplier
               + earlyScalingLevels * EarlyHealthGrowthPerLevel
               + lateScalingLevels * LateHealthGrowthPerLevel;
    }

    #endregion
}