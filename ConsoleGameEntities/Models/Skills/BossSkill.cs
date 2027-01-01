using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGameEntities.Models.Skills;

public class BossSkill : DamageSkill
{
    private const decimal PhaseOneMultiplier = 1.00M;
    private const decimal PhaseTwoMultiplier = 1.20M;
    private const decimal PhaseThreeMultiplier = 1.45M;

    #region Runtime Properties

    [NotMapped] public int Phase { get; set; }

    [NotMapped] public bool IsReady => !IsOnCooldown;

    #endregion

    #region Initialization

    public override void InitializeSkill(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegative(Power);
        ArgumentOutOfRangeException.ThrowIfNegative(Cooldown);

        Phase = 1;
        Reset();
    }

    #endregion

    #region Skill Execution

    public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
    {
        if (!IsReady)
            throw new SkillCooldownException("This skill is still on cooldown.");

        ValidateCasterRequirements(caster);
        ValidateBossTargets(caster, singleEnemy, multipleEnemies);

        var attack = CreateAttackDamage(caster);

        if (attack.StandardDamage <= 0M)
            throw new AttackException($"{Name}'s damage has been completely suppressed!");

        // Start cooldown once activation is committed.
        Reset();

        caster.AddActionItem(this);

        var result = singleEnemy!.TakeDamage(attack);

        return new SkillResolutionResult(this, [result]);
    }

    #endregion

    #region Damage Calculation

    public override decimal CalculateDamagePower(ITargetable caster)
    {
        ArgumentNullException.ThrowIfNull(caster);

        if (caster is not BossMonster)
            throw new InvalidSkillConfigurationException("Only boss monsters can use boss skills.");

        var multiplier = Phase switch
        {
            1 => PhaseOneMultiplier,
            2 => PhaseTwoMultiplier,
            3 => PhaseThreeMultiplier,
            _ => throw new InvalidSkillConfigurationException($"Invalid boss skill phase: {Phase}.")
        };

        return CalculatePercentagePower(GetOffensiveStat(caster), multiplier: multiplier);
    }

    #endregion

    #region Validation

    private void ValidateBossTargets(ITargetable caster, ITargetable? singleEnemy, List<ITargetable>? multipleEnemies)
    {
        if (caster is not BossMonster)
            throw new InvalidSkillConfigurationException("Only boss monsters can use boss skills.");

        ValidateDamageTargets(caster, singleEnemy, multipleEnemies);

        if (singleEnemy is not Player)
            throw new InvalidTargetException("Boss skills must target a player.");
    }

    #endregion

    #region Cloning

    public override BossSkill Clone()
    {
        var clone = new BossSkill
        {
            DamageType = DamageType,
            Phase = Phase
        };

        CopyTo(clone);

        return clone;
    }

    #endregion
}