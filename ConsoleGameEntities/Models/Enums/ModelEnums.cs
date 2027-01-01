namespace ConsoleGameEntities.Models.Enums;

public partial class ModelEnums
{
    public enum ArchetypeType
    {
        Martial = 0,
        Magical = 1,
        Hybrid = 2
    }

    public enum StatType
    {
        Health = 0,
        Attack = 1,
        Magic = 2,
        Defense = 3,
        Resistance = 4,
        Speed = 5
    }

    public enum RarityLevel
    {
        Common = 0,
        Uncommon = 1,
        Rare = 2,
        Epic = 3,
        Legendary = 4,
        Mythic = 5
    }

    public enum ComponentType
    {
        Core = 0,
        Essence = 1,
        MonsterPart = 2
    }
}