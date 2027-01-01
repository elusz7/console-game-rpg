using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Skills;

public abstract class DamageSkill : Skill
{
    public DamageType DamageType { get; set; }

    #region Skill Execution

    protected SkillResolutionResult ExecuteDamageSkill(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
    {
        if (IsOnCooldown)
            throw new SkillCooldownException("This skill is still on cooldown.");

        ValidateCasterRequirements(caster);
        ValidateDamageTargets(caster, singleEnemy, multipleEnemies);

        var results = new List<AttackResolutionResult>();

        var attack = CreateAttackDamage(caster);

        if (attack.StandardDamage <= 0M)
            throw new AttackException($"{Name}'s damage has been completely suppressed!");

        switch (caster)
        {
            case Player player:
                ConsumePlayerResources(player);

                try
                {
                    player.AddActionItem(this);

                    switch (TargetType)
                    {
                        case TargetType.SingleEnemy:
                            results.Add(singleEnemy!.TakeDamage(attack));
                            break;

                        case TargetType.AllEnemies:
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

                break;

            case Monster monster:
                try
                {
                    monster.AddActionItem(this);
                    results.Add(singleEnemy!.TakeDamage(attack));
                }
                finally
                {
                    Reset();
                }

                break;

            default:
                throw new InvalidOperationException("Invalid caster type.");
        }

        return new SkillResolutionResult(this, results);
    }

    #endregion

    #region Validation

    protected void ValidateDamageTargets(ITargetable caster, ITargetable? singleEnemy, List<ITargetable>? multipleEnemies)
    {
        ValidateTargets(caster, singleEnemy, multipleEnemies);

        if (caster is Player && TargetType == TargetType.Self)
            throw new InvalidSkillConfigurationException("Player damage skills cannot target self!");

        if (caster is Monster && TargetType != TargetType.SingleEnemy)
            throw new InvalidSkillConfigurationException("Monster damage skills can only target a single enemy.");
    }

    #endregion

    #region Damage Calculation

    public virtual decimal CalculateDamagePower(ITargetable caster)
    {
        ArgumentNullException.ThrowIfNull(caster);

        if (caster is not (Player or Monster _))
            throw new InvalidOperationException("Invalid caster type.");

        return CalculatePercentagePower(GetOffensiveStat(caster));
    }

    protected decimal GetOffensiveStat(ITargetable caster)
    {
        ArgumentNullException.ThrowIfNull(caster);

        return DamageType switch
        {
            DamageType.Martial => caster.GetStat(StatType.Attack),
            DamageType.Magical => caster.GetStat(StatType.Magic),
            DamageType.Hybrid => caster.GetStat(StatType.Attack) / 2M + caster.GetStat(StatType.Magic) / 2M,
            _ => throw new InvalidSkillConfigurationException("Invalid damage type.")
        };
    }

    public AttackDamage CreateAttackDamage(ITargetable caster)
    {
        ArgumentNullException.ThrowIfNull(caster);

        var damage = CalculateDamagePower(caster);
        var corruptedModifier = caster.ActiveEffectManager.GetOutgoingDamageDecrease();

        var effectiveDamage = Math.Clamp(damage - corruptedModifier, 0M, int.MaxValue);

        return new AttackDamage(effectiveDamage, DamageType, 0, null);
    }

    #endregion
}