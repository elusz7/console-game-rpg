using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Interfaces;

public interface IArchetype
{
    int Id { get; set; }
    string Name { get; set; }
    string Description { get; set; }
    bool IsCore { get; set; }

    int HealthBase { get; set; }
    decimal AttackBonus { get; set; }
    decimal MagicBonus { get; set; }
    decimal DefenseBonus { get; set; }
    decimal ResistanceBonus { get; set; }
    decimal Speed { get; set; }
    
    decimal AttackMultiplier { get; set; }
    decimal MagicMultiplier { get; set; }
    decimal DefenseMultiplier { get; set; }
    decimal ResistanceMultiplier { get; set; }
    decimal SpeedMultiplier { get; set; }

    ArchetypeType ArchetypeType { get; set; }

    string ResourceName { get; set; }
    int CurrentResource { get; }
    int MaxResource { get; }
    decimal ResourceMultiplier { get; set; }
    int RecoveryRate { get; }
    decimal RecoveryGrowth { get; set; }

    ICollection<Skill> Skills { get; set; }

    void InitializeResource();
    void SetMaxResource(int maxResource);
    void SetRecoveryRate(int recoveryRate);
    void UseResource(int cost);
    void RecoverResource();
    int LevelUpWithHealthIncrease(int newLevel);
    void LevelUp(int newLevel);
}