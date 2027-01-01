namespace ConsoleGameEntities.Models.Enums;

public partial class ModelEnums
{
    public record StatusRecord(StatusRecordType Source, int Type, int Duration, int Power);

    public enum StatusRecordType
    {
        Skill = 0,
        ElementalStatus = 1,
        ElementalDamage = 2
    }
    
    public enum TargetType
    {
        Self = 0, // Buffs, heals yourself
        SingleEnemy = 1, // Single-target attacks, debuffs
        AllEnemies = 2, // AoE attacks, mass debuff
        SingleAlly = 3,
        AllAllies = 4
    }
    
    public enum DamageType
    {
        Martial = 0,
        Magical = 1,
        Hybrid = 2
    }
}