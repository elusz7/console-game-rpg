using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using ConsoleGameEntities.Exceptions;
using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Models.Combat;

namespace ConsoleGameEntities.Models.Skills;

public class UltimateSkill : DamageSkill
{
    // "Cooldown" here means the charge-up time before the ultimate can be used again.
    // ElapsedTime must meet or exceed Cooldown.
    [NotMapped] public bool IsReady => ElapsedTime >= Cooldown;
    private int _previousScaledLevel = int.MinValue;
    private int _basePower;
    private int _baseCooldown;
    private bool _baselineInitialized;

    public override void InitializeSkill(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegative(Power);
        ArgumentOutOfRangeException.ThrowIfNegative(Cooldown);

        // Preserve the previous state in case scaling fails.
        var previousBasePower = _basePower;
        var previousBaseCooldown = _baseCooldown;
        var previousScaledLevel = _previousScaledLevel;
        var previousBaselineInitialized = _baselineInitialized;

        // Capture the original definition values only once.
        if (!_baselineInitialized)
        {
            _basePower = Power;
            _baseCooldown = Cooldown;
            _baselineInitialized = true;
        }

        // Force recalculation from the original baseline.
        _previousScaledLevel = int.MinValue;

        try
        {
            ScalePowerWithLevel(level);
        }
        catch
        {
            _basePower = previousBasePower;
            _baseCooldown = previousBaseCooldown;
            _previousScaledLevel = previousScaledLevel;
            _baselineInitialized = previousBaselineInitialized;

            throw;
        }

        Reset();
    }

    public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
    {
        ValidateCasterLevel(caster);
        ValidateDamageTargets(caster, singleEnemy, multipleEnemies);

        if (caster is Player p)
            ScalePowerWithLevel(p.Level);
        else if (caster is Monster m)
            ScalePowerWithLevel(m.Level);
        
        // Scaling can change Power.
        ArgumentOutOfRangeException.ThrowIfNegative(Power);

        if (!IsReady)
            throw new SkillCooldownException();
        
        var attack = new AttackDamage(Power, DamageType, 0, null);
        List<AttackResolutionResult> results = new();
        
        if (caster is Player player)
        {
            results.AddRange(PlayerCast(player, attack, singleEnemy, multipleEnemies));
        }
        else if (caster is Monster monster)
        {
            try
            {
                monster.AddActionItem(this);
                results.Add(singleEnemy!.TakeDamage(attack));
            }
            finally
            {
                Reset();
            }
        }

        return new SkillResolutionResult(this, results);
    }

    private List<AttackResolutionResult> PlayerCast(Player player, AttackDamage attack, ITargetable? singleEnemy, List<ITargetable>? multipleEnemies)
    {
        ConsumePlayerResources(player);

        List<AttackResolutionResult> results = new();

        try
        {
            switch (TargetType)
            {
                case TargetType.SingleEnemy:
                    player.AddActionItem(this);
                    results.Add(singleEnemy!.TakeDamage(attack));
                    break;

                case TargetType.AllEnemies:
                    player.AddActionItem(this);

                    foreach (var target in multipleEnemies!)
                    {
                        results.Add(target.TakeDamage(attack));
                    }
                    break;
            }
        }
        finally
        {
            Reset();
        }

        return results;
    }

    private void ScalePowerWithLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (level == _previousScaledLevel)
            return;

        var levelScale = Math.Max(1L, (long)level - 3);

        var multiplier = 1 + Math.Pow(levelScale, 1.2) / 5;

        if (!double.IsFinite(multiplier) ||
            multiplier > int.MaxValue)
        {
            throw new OverflowException(
                "Ultimate skill power multiplier exceeds the supported range.");
        }

        var powerMultiplier = (int)multiplier;

        // Calculate everything before updating the skill.
        var newPower = checked(_basePower * powerMultiplier);
        var newCooldown = checked(_baseCooldown + level % 2);

        Power = newPower;
        Cooldown = newCooldown;
        _previousScaledLevel = level;
    }

    public override UltimateSkill Clone()
    {
        var clone = new UltimateSkill
        {
            DamageType = DamageType,
            _previousScaledLevel = _previousScaledLevel,
            _basePower = _basePower,
            _baseCooldown = _baseCooldown,
            _baselineInitialized = _baselineInitialized
        };

        CopyTo(clone);

        return clone;
    }
}