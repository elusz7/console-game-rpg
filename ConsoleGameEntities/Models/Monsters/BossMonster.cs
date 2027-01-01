using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.Messages;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters;

public class BossMonster(IRandomProvider randomProvider) : Monster(randomProvider)
{
    #region Constants

    private const int MaxPhases = 3;

    private const decimal PhaseOneHealthMultiplier = 0.90M;
    private const decimal PhaseTwoHealthMultiplier = 0.70M;
    private const decimal PhaseThreeHealthMultiplier = 0.50M;

    private const decimal PhaseOneAttackMultiplier = 0.85M;
    private const decimal PhaseTwoAttackMultiplier = 0.75M;
    private const decimal PhaseThreeAttackMultiplier = 0.60M;

    private const decimal PhaseAggressionIncrease = 3M;

    private const decimal BaseLevelScale = 0.20M;
    private const decimal AdditionalLevelScale = 1.20M;
    private const decimal AdditionalAttackScalePerLevel = 0.03M;
    private const decimal ExtendedAttackScalePerLevel = 0.006M;
    private const int InitialAttackScalingLevels = 5;
    private const int LevelScalingThreshold = 10;

    #endregion

    #region Runtime Fields

    private int _currentPhase = 1;
    private int _baseHealth;
    private decimal _baseAttack;
    private int _baseElementalPower;

    #endregion

    #region Runtime Properties

    [NotMapped] public int CurrentPhase => _currentPhase;
    [NotMapped] public override decimal DodgeChance { get; set; } = 0.01M;
    [NotMapped] public bool GoldLooted { get; set; }

    public event Action<BossMonster>? PhaseChanged;

    #endregion

    #region Constructors

    public BossMonster() : this(new RandomProvider())
    {
    }

    public BossMonster(IMonsterSkillSelector skillSelector) : this(new RandomProvider())
    {
        InitializeStrategy(skillSelector);
    }

    public BossMonster(IMonsterSkillSelector skillSelector, IRandomProvider randomProvider) : this(randomProvider)
    {
        InitializeStrategy(skillSelector);
    }

    #endregion

    #region Strategy Management

    public override void SetStrategy(MonsterBehaviorType behavior, IMonsterSkillSelector skillSelector)
    {
        if (behavior != MonsterBehaviorType.Boss)
            throw new ArgumentException("Boss monsters must use the Boss behavior type.", nameof(behavior));

        InitializeStrategy(skillSelector);
    }

    private void InitializeStrategy(IMonsterSkillSelector skillSelector)
    {
        ArgumentNullException.ThrowIfNull(skillSelector);

        var strategy = new BossStrategy(skillSelector, Random);

        BehaviorType = MonsterBehaviorType.Boss;
        Strategy = strategy;
    }

    #endregion

    #region Stat Scaling

    private static decimal GetHealthMultiplier(int phase)
    {
        return phase switch
        {
            1 => PhaseOneHealthMultiplier,
            2 => PhaseTwoHealthMultiplier,
            3 => PhaseThreeHealthMultiplier,
            _ => throw new ArgumentOutOfRangeException(nameof(phase))
        };
    }

    private static decimal GetAttackMultiplier(int phase)
    {
        return phase switch
        {
            1 => PhaseOneAttackMultiplier,
            2 => PhaseTwoAttackMultiplier,
            3 => PhaseThreeAttackMultiplier,
            _ => throw new ArgumentOutOfRangeException(nameof(phase))
        };
    }

    private decimal GetAttackLevelMultiplier()
    {
        if (Level < LevelScalingThreshold)
            return 1M;

        var additionalLevels = Level - LevelScalingThreshold;

        var initialLevels = Math.Min(additionalLevels, InitialAttackScalingLevels);
        var extendedLevels = Math.Max(0, additionalLevels - InitialAttackScalingLevels);

        var initialScaling = (InitialAttackScalingLevels + initialLevels) * AdditionalAttackScalePerLevel / 2M;
        var extendedScaling = extendedLevels * ExtendedAttackScalePerLevel;

        return 1M + initialScaling + extendedScaling;
    }

    private decimal ScaleAttackPower(decimal value, decimal phaseMultiplier)
    {
        return ScaleCombatStat(value * GetAttackLevelMultiplier(), phaseMultiplier);
    }

    private decimal GetLevelBonus()
    {
        var baseBonus = Level * BaseLevelScale;
        var additionalBonus = Math.Max(0, Level - LevelScalingThreshold) * AdditionalLevelScale;

        return baseBonus + additionalBonus;
    }

    private int ScaleIntegerStat(int value, decimal multiplier)
    {
        var scaledValue = ScaleCombatStat(value, multiplier);

        return checked((int)Math.Round(scaledValue, MidpointRounding.AwayFromZero));
    }

    private decimal ScaleCombatStat(decimal value, decimal multiplier)
    {
        return Math.Max(1M, checked(value * multiplier + GetLevelBonus()));
    }

    #endregion

    #region Phase Management

    private void CheckPhaseChange()
    {
        var nextPhase = _currentPhase + 1;

        if (nextPhase > MaxPhases)
            throw new MonsterDeathException();

        var baseHealth = _baseHealth == 0 ? MaxHealth : _baseHealth;
        var baseAttack = _baseAttack == 0M ? AttackPower : _baseAttack;

        var baseElementalPower = _baseElementalPower > 0
            ? _baseElementalPower
            : ElementalPower ?? Math.Max(1, checked((int)Math.Round(baseAttack * 0.15M, MidpointRounding.AwayFromZero)));

        var healthMultiplier = GetHealthMultiplier(nextPhase);
        var attackMultiplier = GetAttackMultiplier(nextPhase);

        // Calculate all new statistics before modifying the boss.
        var newMaxHealth = ScaleIntegerStat(baseHealth, healthMultiplier);
        var newAttackPower = ScaleAttackPower(baseAttack, attackMultiplier);
        var newElementalPower = ScaleIntegerStat(baseElementalPower, attackMultiplier);

        var newAggression = checked(AggressionLevel + PhaseAggressionIncrease);

        var newDefense = checked(DefensePower + (DamageType == DamageType.Martial ? 2M : 1M));
        var newResistance = checked(Resistance + (DamageType == DamageType.Martial ? 1M : 2M));

        // All calculations succeeded. Commit the new phase.
        _baseHealth = baseHealth;
        _baseAttack = baseAttack;
        _baseElementalPower = baseElementalPower;
        _currentPhase = nextPhase;

        MaxHealth = newMaxHealth;
        CurrentHealth = newMaxHealth;

        AttackPower = newAttackPower;
        ElementalPower = newElementalPower;

        AggressionLevel = newAggression;
        DefensePower = newDefense;
        Resistance = newResistance;

        foreach (var skill in Skills.OfType<BossSkill>())
        {
            skill.Phase = nextPhase;
        }

        AddActionItem(CombatActionMessages.BossPhaseChanged(Name, nextPhase));

        PhaseChanged?.Invoke(this);
    }

    #endregion

    #region Combat

    public override AttackResolutionResult TakeDamage(AttackDamage attack)
    {
        var result = base.TakeDamage(attack);

        if (result.TargetDied)
        {
            try
            {
                CheckPhaseChange();

                // The boss survived by transitioning to another phase.
                result = result with { TargetDied = false };
            }
            catch (MonsterDeathException)
            {
                // No phases remain. The boss is actually defeated.
            }
        }

        return result;
    }

    public override DoTEffectResult ApplyElementalDamage(decimal damage, ElementType element)
    {
        var phaseBefore = CurrentPhase;
        var result = base.ApplyElementalDamage(damage, element);

        if (result.TargetDied)
        {
            try
            {
                CheckPhaseChange();
            }
            catch (MonsterDeathException)
            {
                // No phases remain.
            }
        }

        return result with
        {
            TargetDied = CurrentHealth <= 0,
            BossPhaseBefore = phaseBefore,
            BossPhaseAfter = CurrentPhase
        };
    }

    protected override void HandleDeath()
    {
        if (CurrentPhase >= MaxPhases)
            base.HandleDeath();
    }

    #endregion

    #region Stat Generation

    public override void SetLevel(int newLevel, MonsterScalingProfile profile)
    {
        base.SetLevel(newLevel, profile);

        _currentPhase = 1;
        _baseHealth = MaxHealth;
        _baseAttack = AttackPower;

        // Elemental properties are assigned by MonsterFactory after SetLevel.
        // Capture the actual elemental power during the first phase transition.
        _baseElementalPower = 0;

        MaxHealth = ScaleIntegerStat(_baseHealth, GetHealthMultiplier(1));
        CurrentHealth = MaxHealth;

        AttackPower = ScaleAttackPower(_baseAttack, GetAttackMultiplier(1));

        foreach (var skill in Skills.OfType<BossSkill>())
        {
            skill.Phase = 1;
        }
    }

    #endregion

    #region Rewards

    public decimal CalculateGoldReward(bool bossOnlyFloor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Level);

        var baseReward = (decimal)Level * Level + 5M * Level;
        var multiplier = bossOnlyFloor ? 1.5M : 1.0M;

        return GoldCalculator.Round(baseReward * multiplier);
    }

    #endregion
}