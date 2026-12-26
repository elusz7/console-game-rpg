using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Skills;

public abstract class Skill : ISkill
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public bool IsCore { get; set; }
    public int RequiredLevel { get; set; }
    public ThreatLevel? MinimumThreatLevel { get; set; }
    public int Cost { get; set; }
    public int Power { get; set; }
    [NotMapped] public int ElapsedTime { get; set; }
    public int Cooldown { get; set; }
    [NotMapped] public bool IsOnCooldown => ElapsedTime < Cooldown;
    public TargetType TargetType { get; set; }
    public string SkillType { get; set; }
    public SkillCategory SkillCategory { get; set; }

    public int? ArchetypeId { get; set; }
    public virtual Archetype? Archetype { get; set; }
    public int? MonsterId { get; set; }
    public virtual Monster? Monster { get; set; }
    [NotMapped] protected virtual bool AllowsAllyTargets => false;
    
    protected const decimal PERCENTAGE_DIVISOR = 100M;

    /// <summary>
    /// Calculates skill power as a percentage of the supplied baseline,
    /// adjusted by the provided multiplier.
    /// </summary>
    protected decimal CalculatePercentagePower(decimal baseValue, bool minimumOne = false, decimal multiplier = 1M)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(Power);
        ArgumentOutOfRangeException.ThrowIfNegative(multiplier);

        if (baseValue <= 0M || Power == 0 || multiplier == 0M)
            return 0M;

        var percentage = Power / PERCENTAGE_DIVISOR;
        var calculatedPower = baseValue * percentage * multiplier;

        return minimumOne ? Math.Max(1M, calculatedPower) : calculatedPower;
    }

    public virtual void InitializeSkill(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfNegative(Cooldown);

        ElapsedTime = Cooldown == int.MaxValue
            ? int.MaxValue
            : Cooldown + 1;
    }

    public abstract SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null);

    protected void ValidateCasterRequirements(ITargetable caster)
    {
        ArgumentNullException.ThrowIfNull(caster);
        ArgumentOutOfRangeException.ThrowIfNegative(Power);
        
        if (MinimumThreatLevel.HasValue && !Enum.IsDefined(MinimumThreatLevel.Value))
            throw new InvalidSkillConfigurationException("Invalid minimum threat level.");

        switch (caster)
        {
            case Player player:
                if (player.Level < RequiredLevel)
                    throw new InvalidSkillLevelException($"{player.Name} does not meet the required level ({RequiredLevel}) for '{Name}'.");

                if (MinimumThreatLevel.HasValue)
                    throw new InvalidSkillConfigurationException("Players cannot use monster threat-restricted skills.");

                break;

            case Monster monster:
                if (monster.Level < RequiredLevel)
                    throw new InvalidSkillLevelException($"{monster.Name} does not meet the required level ({RequiredLevel}) for '{Name}'.");

                if (MinimumThreatLevel.HasValue && (int)monster.ThreatLevel < (int)MinimumThreatLevel.Value)
                    throw new InvalidSkillConfigurationException($"{monster.Name} does not meet the minimum threat level ({MinimumThreatLevel}) for '{Name}'.");

                break;

            default:
                throw new InvalidOperationException("Invalid caster type.");
        }
    }

    protected void ValidateTargets(ITargetable caster, ITargetable? singleEnemy, List<ITargetable>? multipleEnemies)
{
    ArgumentNullException.ThrowIfNull(caster);

    if (!Enum.IsDefined(TargetType))
        throw new InvalidTargetException("Unsupported skill target type.");

    if (caster is not (Player or Monster _))
        throw new InvalidTargetException("Unsupported skill caster.");

    switch (TargetType)
    {
        case TargetType.Self:
            break;

        case TargetType.SingleEnemy:
            if (singleEnemy == null)
                throw new InvalidTargetException("Single enemy target not provided.");

            ValidateEnemyTarget(caster, singleEnemy);
            break;

        case TargetType.AllEnemies:
            if (multipleEnemies == null || multipleEnemies.Count == 0)
                throw new InvalidTargetException("Multiple enemies not provided.");

            foreach (var target in multipleEnemies)
                ValidateEnemyTarget(caster, target);

            ValidateUniqueTargets(multipleEnemies);
            break;

        case TargetType.SingleAlly:
            if (!AllowsAllyTargets)
                throw new InvalidSkillConfigurationException("This skill does not support ally targeting.");

            if (singleEnemy == null)
                throw new InvalidTargetException("Single ally target not provided.");

            ValidateAllyTarget(caster, singleEnemy);
            break;

        case TargetType.AllAllies:
            if (!AllowsAllyTargets)
                throw new InvalidSkillConfigurationException("This skill does not support ally targeting.");

            if (multipleEnemies == null || multipleEnemies.Count == 0)
                throw new InvalidTargetException("Multiple allies not provided.");

            foreach (var target in multipleEnemies)
                ValidateAllyTarget(caster, target);

            ValidateUniqueTargets(multipleEnemies);
            break;

        default:
            throw new InvalidTargetException("Unsupported skill target type.");
    }
}
    private static void ValidateAllyTarget(ITargetable caster, ITargetable target)
    {
        if (caster is not Monster _ || target is not Monster _)
            throw new InvalidTargetException("Ally-targeting skills require monster combatants.");

        if (ReferenceEquals(caster, target))
            throw new InvalidTargetException("A monster cannot target itself with an ally skill.");

        if (target.GetStat(StatType.Health) <= 0)
            throw new InvalidTargetException("Defeated monsters cannot receive ally support.");
    }
    
    private static void ValidateUniqueTargets(List<ITargetable> targets)
    {
        if (targets.Distinct(ReferenceEqualityComparer.Instance).Count() != targets.Count)
            throw new InvalidTargetException("Duplicate skill targets are not allowed.");
    }

    private static void ValidateEnemyTarget(ITargetable caster, ITargetable target)
    {
        var isValid = caster switch
        {
            Player => target is Monster,
            Monster _ => target is Player,
            _ => false
        };

        if (!isValid)
            throw new InvalidTargetException("Invalid enemy target.");
    }

    protected void ConsumePlayerResources(Player player)
    {
        player.UseResource(Cost);
    }
    
    protected void RefundPlayerResources(Player player)
    {
        player.RefundResource(Cost);
    }

    public virtual void UpdateElapsedTime()
    {
        if (ElapsedTime < int.MaxValue)
            ElapsedTime++;
    }

    public virtual void Reset()
    {
        ElapsedTime = 0;
    }

    public abstract Skill Clone();

    protected void CopyTo(Skill clone)
    {
        clone.Name = Name;
        clone.Description = Description;
        clone.IsCore = IsCore;
        clone.RequiredLevel = RequiredLevel;
        clone.MinimumThreatLevel = MinimumThreatLevel;
        clone.Cost = Cost;
        clone.Power = Power;
        clone.Cooldown = Cooldown;
        clone.TargetType = TargetType;
        clone.SkillType = SkillType;
        clone.SkillCategory = SkillCategory;
    }
}