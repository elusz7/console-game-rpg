using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters;

public class BossMonster(IRandomProvider randomProvider) : Monster(randomProvider)
{
    private int _currentPhase = 1;
    private const int MaxPhases = 3;
    private int _baseHealth;
    private int _baseAttack;
    [NotMapped] public override double DodgeChance { get; set; } = 0.01;
    [NotMapped] public bool GoldLooted { get; set; }
    [NotMapped] public override IMonsterStrategy Strategy { get; set; }

    public BossMonster() : this(new RandomProvider())
    {
    }

    public BossMonster(IMonsterSkillSelector skillSelector) : this(new RandomProvider())
    {
        Strategy = new BossStrategy(skillSelector);
    }
    
    public BossMonster(IMonsterSkillSelector skillSelector, IRandomProvider randomProvider) : this(randomProvider)
    {
        Strategy = new BossStrategy(skillSelector);
    }

    public override AttackResolutionResult Attack(IPlayer target)
    {
        ArgumentNullException.ThrowIfNull(target);
        
        return Strategy.ExecuteAttack(this, target);
    }

    private void CheckPhaseChange()
    {
        var nextPhase = _currentPhase + 1;

        if (nextPhase > MaxPhases)
            throw new MonsterDeathException();

        var baseHealth = _baseHealth == 0 ? MaxHealth : _baseHealth;
        var baseAttack = _baseAttack == 0 ? AttackPower : _baseAttack;

        var scale = nextPhase switch
        {
            2 => 0.75,
            3 => 0.50,
            _ => throw new InvalidOperationException(
                "Invalid boss phase.")
        };

        // Calculate the next phase's stats before changing the boss.
        var newMaxHealth = (int)(baseHealth * scale);
        var newAttackPower = (int)(baseAttack * scale);

        var newAggression = checked(AggressionLevel + 5);

        var newDefense = checked(
            DefensePower + (DamageType == DamageType.Martial ? 2 : 1));

        var newResistance = checked(
            Resistance + (DamageType == DamageType.Martial ? 1 : 2));

        // All calculations succeeded. Commit the new phase.
        _baseHealth = baseHealth;
        _baseAttack = baseAttack;
        _currentPhase = nextPhase;

        MaxHealth = newMaxHealth;
        AttackPower = newAttackPower;
        CurrentHealth = newMaxHealth;

        AggressionLevel = newAggression;
        DefensePower = newDefense;
        Resistance = newResistance;

        foreach (var skill in Skills.OfType<BossSkill>())
            skill.Phase = nextPhase;

        AddActionItem($"Boss [{Name}] has entered phase {nextPhase}!");
    }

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
    
    public override DoTEffectResult ApplyElementalDamage(
        int damage,
        ElementType element)
    {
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
            TargetDied = CurrentHealth <= 0
        };
    }

    public override void SetLevel(int newLevel)
    {
        base.SetLevel(newLevel);

        _currentPhase = 1;
        _baseHealth = MaxHealth;
        _baseAttack = AttackPower;

        foreach (var skill in Skills.OfType<BossSkill>())
            skill.Phase = 1;
    }
    
    public decimal CalculateGoldReward(bool bossOnlyFloor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Level);

        var baseReward = (decimal)Level * Level + 5M * Level;

        var multiplier = bossOnlyFloor ? 1.5M : 1.0M;

        return GoldCalculator.Round(baseReward * multiplier);
    }
}