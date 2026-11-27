using System.ComponentModel.DataAnnotations.Schema;
using System.Security.AccessControl;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Entities;

public class Archetype(IRandomProvider random) : IArchetype
{
    private readonly IRandomProvider _random = random ?? throw new ArgumentNullException(nameof(random));

    public int Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public bool IsCore {get;set;}
    public int HealthBase { get; set; } // health gained on level up
    public int AttackBonus { get; set; } //bonus damage to weapons
    public int MagicBonus { get; set; } //bonus damage to skills (spells)
    public int DefenseBonus { get; set; } //a bonus to reducing incoming melee damage
    public int ResistanceBonus { get; set; } //a bonus to reducing incoming magic damage
    public int Speed { get; set; } //used for establishing turn order

    public ArchetypeType ArchetypeType { get; set; } //martial or magic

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
    public int RecoveryGrowth { get; set; }
    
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

    public int LevelUp(int newLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(newLevel);

        if (HealthBase < 2 || HealthBase == int.MaxValue)
            throw new InvalidOperationException(
                "Archetype HealthBase must be between 2 and int.MaxValue - 1.");

        // Calculate all new values before modifying the archetype.
        var newAttackBonus = AttackBonus;
        var newMagicBonus = MagicBonus;

        switch (ArchetypeType)
        {
            case ArchetypeType.Martial:
                newAttackBonus = checked(
                    AttackBonus + checked((int)Math.Floor(newLevel * AttackMultiplier)));
                break;

            case ArchetypeType.Magical:
                newMagicBonus = checked(
                    MagicBonus + checked((int)Math.Floor(newLevel * MagicMultiplier)));
                break;

            default:
                throw new InvalidOperationException(
                    $"Unsupported archetype type: {ArchetypeType}.");
        }

        var newDefenseBonus = checked(
            DefenseBonus + checked((int)Math.Floor(newLevel * DefenseMultiplier)));

        var newResistanceBonus = checked(
            ResistanceBonus + checked((int)Math.Floor(newLevel * ResistanceMultiplier)));

        var newSpeed = checked(
            Speed + checked((int)Math.Floor(newLevel * SpeedMultiplier)));

        var newMaxResource = checked(
            MaxResource + checked((int)Math.Floor(newLevel * ResourceMultiplier)));

        var newRecoveryRate = checked(
            RecoveryRate + RecoveryGrowth);

        // Validate calculated resource values.
        if (newMaxResource < 0)
            throw new InvalidOperationException(
                "Leveling cannot produce a negative maximum resource.");

        if (newRecoveryRate < 0)
            throw new InvalidOperationException(
                "Leveling cannot produce a negative recovery rate.");

        // Cap recovery at one-third of maximum resources.
        newRecoveryRate = Math.Min(
            newMaxResource / 3,
            newRecoveryRate);

        // Generate health before committing any stat changes.
        var healthIncrease = _random.Next(2, HealthBase + 1);

        // All operations succeeded. Commit the new stats.
        AttackBonus = newAttackBonus;
        MagicBonus = newMagicBonus;
        DefenseBonus = newDefenseBonus;
        ResistanceBonus = newResistanceBonus;
        Speed = newSpeed;

        MaxResource = newMaxResource;
        CurrentResource = MaxResource;
        RecoveryRate = newRecoveryRate;

        return healthIncrease;
    }
}