namespace ConsoleGameEntities.Models.Enums;

public partial class ModelEnums
{
    public enum SkillType
    {
        MartialSkill = 0,
        MagicSkill = 1,
        SupportSkill = 2,
        UltimateSkill = 3,
        BossSkill = 4
    }
    
    public enum SkillCategory
    {
        Basic = 0,
        Support = 1,
        Ultimate = 2
    }
    
    public enum SupportEffectType
    {
        Boost = 0,
        Reduce = 1
    }
}