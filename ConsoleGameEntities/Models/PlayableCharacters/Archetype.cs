using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.PlayableCharacters;

public class Archetype(IRandomProvider random) : IArchetype
{
    private readonly IRandomProvider _random = random ?? throw new ArgumentNullException(nameof(random));

    public int Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public bool IsCore { get; set; }

    public int HealthBase { get; set; }
    public decimal AttackBonus { get; set; }
    public decimal MagicBonus { get; set; }
    public decimal DefenseBonus { get; set; }
    public decimal ResistanceBonus { get; set; }
    public decimal Speed { get; set; }
    public ArchetypeType ArchetypeType { get; set; }

    public virtual ICollection<Skill> Skills { get; set; } = new List<Skill>();

    public string ResourceName { get; set; }
    [NotMapped] public int CurrentResource { get; private set; }
    public int MaxResource { get; private set; }
    public int RecoveryRate { get; private set; }
    public decimal AttackMultiplier { get; set; }
    public decimal MagicMultiplier { get; set; }
    public decimal DefenseMultiplier { get; set; }
    public decimal ResistanceMultiplier { get; set; }
    public decimal SpeedMultiplier { get; set; }
    public decimal ResourceMultiplier { get; set; }
    public decimal RecoveryGrowth { get; set; }

    public Archetype() : this(new RandomProvider())
    {
    }

    public Archetype(int maxResource, int recoveryRate = 2) : this(new RandomProvider())
    {
        SetMaxResource(maxResource);
        SetRecoveryRate(recoveryRate);
        CurrentResource = MaxResource;
    }

    public void InitializeResource()
    {
        CurrentResource = MaxResource;
    }

    public void SetMaxResource(int maxResource)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxResource);

        MaxResource = maxResource;
        CurrentResource = Math.Min(CurrentResource, MaxResource);
    }

    public void SetRecoveryRate(int recoveryRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(recoveryRate);

        RecoveryRate = recoveryRate;
    }

    public void UseResource(int cost)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cost);

        if (CurrentResource < cost)
            throw new SkillResourceException("Not enough resource.");

        CurrentResource -= cost;
    }

    public void RefundResource(int cost) //keep the long typecast to avoid overflowing integers
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cost);

        var availableCapacity = Math.Max(0L, (long)MaxResource - CurrentResource);
        var refund = Math.Min((long)cost, availableCapacity);

        CurrentResource = (int)Math.Min(
            MaxResource,
            (long)CurrentResource + refund);
    }

    public void RecoverResource()
    {
        RecoverResource(RecoveryRate);
    }

    public void RecoverResource(int recoveryPower) //keep the long typecast to avoid overflowing integers
    {
        ArgumentOutOfRangeException.ThrowIfNegative(recoveryPower);

        var availableCapacity = Math.Max(0L, (long)MaxResource - CurrentResource);
        var recovery = Math.Min((long)recoveryPower, availableCapacity);

        CurrentResource = (int)Math.Min(
            MaxResource,
            (long)CurrentResource + recovery);
    }

    public virtual int LevelUpWithHealthIncrease(int newLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(newLevel);

        HealthProgressionCalculator.ValidateHealthBase(HealthBase);

        // Generate health before committing any stat changes.
        var healthIncrease = _random.Next(2, HealthBase + 1);

        LevelUp(newLevel);

        return healthIncrease;
    }

    public void LevelUp(int newLevel)
{
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(newLevel);

    if (newLevel == 1)
        return;

    // Calculate all new values before modifying the archetype.
    var newAttackBonus = AttackBonus;
    var newMagicBonus = MagicBonus;

    switch (ArchetypeType)
    {
        case ArchetypeType.Martial:
            newAttackBonus = checked(AttackBonus + CalculateCombatStatIncrease(newLevel, AttackMultiplier));
            break;

        case ArchetypeType.Magical:
            newMagicBonus = checked(MagicBonus + CalculateCombatStatIncrease(newLevel, MagicMultiplier));
            break;

        case ArchetypeType.Hybrid:
            newAttackBonus = checked(AttackBonus + CalculateCombatStatIncrease(newLevel, AttackMultiplier));
            newMagicBonus = checked(MagicBonus + CalculateCombatStatIncrease(newLevel, MagicMultiplier));
            break;

        default:
            throw new InvalidOperationException($"Unsupported archetype type: {ArchetypeType}.");
    }

    var newDefenseBonus = checked(DefenseBonus + CalculateCombatStatIncrease(newLevel, DefenseMultiplier));
    var newResistanceBonus = checked(ResistanceBonus + CalculateCombatStatIncrease(newLevel, ResistanceMultiplier));
    var newSpeed = checked(Speed + CalculateCombatStatIncrease(newLevel, SpeedMultiplier));

    var newMaxResource = checked(MaxResource + CalculateResourceStatIncrease(newLevel, ResourceMultiplier));
    var newRecoveryRate = checked(RecoveryRate + CalculateResourceStatIncrease(newLevel, RecoveryGrowth));

    // Validate calculated resource values.
    if (newMaxResource < 0)
        throw new InvalidOperationException("Leveling cannot produce a negative maximum resource.");

    if (newRecoveryRate < 0)
        throw new InvalidOperationException("Leveling cannot produce a negative recovery rate.");

    // Cap recovery at one-third of maximum resources.
    newRecoveryRate = Math.Min(newMaxResource / 3, newRecoveryRate);

    // All operations succeeded. Commit the new stats.
    AttackBonus = newAttackBonus;
    MagicBonus = newMagicBonus;
    DefenseBonus = newDefenseBonus;
    ResistanceBonus = newResistanceBonus;
    Speed = newSpeed;

    MaxResource = newMaxResource;
    CurrentResource = MaxResource;
    RecoveryRate = newRecoveryRate;
}

    public Archetype CreateRuntimeArchetype(int playerLevel, IRandomProvider? randomProvider = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playerLevel);

        var runtimeArchetype = Clone(randomProvider);

        // Level 1 represents the original archetype stats.
        // Apply each subsequent level's progression.
        for (var level = 1; level < playerLevel; level++)
        {
            runtimeArchetype.LevelUp(level + 1);
        }

        return runtimeArchetype;
    }

    public Archetype Clone(IRandomProvider? randomProvider = null)
    {
        return new Archetype(randomProvider ?? _random)
        {
            Id = Id,
            Name = Name,
            Description = Description,
            IsCore = IsCore,

            ArchetypeType = ArchetypeType,

            // Base stats
            HealthBase = HealthBase,
            AttackBonus = AttackBonus,
            MagicBonus = MagicBonus,
            DefenseBonus = DefenseBonus,
            ResistanceBonus = ResistanceBonus,
            Speed = Speed,

            // Independent skill instances
            Skills = [.. Skills.Select(s => s.Clone())],

            // Resource properties
            ResourceName = ResourceName,
            MaxResource = MaxResource,
            CurrentResource = MaxResource,
            RecoveryRate = RecoveryRate,

            // Progression multipliers
            AttackMultiplier = AttackMultiplier,
            MagicMultiplier = MagicMultiplier,
            DefenseMultiplier = DefenseMultiplier,
            ResistanceMultiplier = ResistanceMultiplier,
            SpeedMultiplier = SpeedMultiplier,
            ResourceMultiplier = ResourceMultiplier,
            RecoveryGrowth = RecoveryGrowth
        };
    }

    private static decimal CalculateCombatStatIncrease(int newLevel, decimal multiplier)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(newLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(multiplier);

        return newLevel == 1 ? 0M : multiplier;
    }

    private static int CalculateResourceStatIncrease(int newLevel, decimal multiplier)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(newLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(multiplier);

        if (newLevel == 1)
            return 0;

        var previousGrowth = Math.Floor((newLevel - 2) * multiplier);
        var currentGrowth = Math.Floor((newLevel - 1) * multiplier);

        return checked((int)(currentGrowth - previousGrowth));
    }
}