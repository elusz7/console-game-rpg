namespace ConsoleGameEntities.Models.Enums;

public partial class ModelEnums
{
    public enum ElementType
    {
        Fire = 0,
        Lightning = 1,
        Ice = 2,
        Nature = 3,
        Radiance = 4,
        Abyssal = 5
    }
    
    public enum ElementDamageType
    {
        Burning = 0,
        Static = 1,
        Frostbite = 2,
        Poisoned = 3,
        Weakened = 4,
        Despair = 5
    }
    
    public enum ElementalStatusEffectType
    {
        Charred = 0,
        Shocked = 1,
        Frozen = 2,
        Snared = 3,
        Blinded = 4,
        Corrupted = 5
    }
    
    public static ElementDamageType GetElementDotType(ElementType element)
    {
        return element switch
        {
            ElementType.Fire => ElementDamageType.Burning,
            ElementType.Lightning => ElementDamageType.Static,
            ElementType.Ice => ElementDamageType.Frostbite,
            ElementType.Nature => ElementDamageType.Poisoned,
            ElementType.Radiance => ElementDamageType.Weakened,
            ElementType.Abyssal => ElementDamageType.Despair,
            _ => throw new ArgumentOutOfRangeException(nameof(element), element, null)
        };
    }

    public static ElementalStatusEffectType GetStatusEffectType(ElementType element)
    {
        return element switch
        {
            ElementType.Fire => ElementalStatusEffectType.Charred,
            ElementType.Lightning => ElementalStatusEffectType.Shocked,
            ElementType.Ice => ElementalStatusEffectType.Frozen,
            ElementType.Nature => ElementalStatusEffectType.Snared,
            ElementType.Radiance => ElementalStatusEffectType.Blinded,
            ElementType.Abyssal => ElementalStatusEffectType.Corrupted,
            _ => throw new ArgumentOutOfRangeException(nameof(element), element, null)
        };
    }
}