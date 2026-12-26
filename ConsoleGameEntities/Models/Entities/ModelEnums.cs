namespace ConsoleGameEntities.Models.Entities;

public class ModelEnums
{
    public record StatusRecord(StatusRecordType Source, int Type, int Duration, int Power);

    public enum ItemType
    {
        Weapon = 0,
        Armor = 1,
        Valuable = 2,
        Consumable = 3
    }

    public enum TargetType
    {
        Self = 0, // Buffs, heals yourself
        SingleEnemy = 1, // Single-target attacks, debuffs
        AllEnemies = 2, // AoE attacks, mass debuff
        SingleAlly = 3,
        AllAllies = 4
    }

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

    public static class SkillKeys
    {
        public const string CATEGORY = "SkillCategory";
        public const string TARGET = "TargetType";
        public const string POWER = "Power";
        public const string LEVEL = "Level";
        public const string COST = "Cost";
        public const string COOLDOWN = "Cooldown";
        public const string DAMAGE = "DamageType";
        public const string STAT = "StatEffected";
        public const string EFFECT = "SupportEffect";
        public const string DURATION = "Duration";
    }

    public enum SkillType
    {
        MartialSkill = 0,
        MagicSkill = 1,
        SupportSkill = 2,
        UltimateSkill = 3,
        BossSkill = 4
    }

    public enum SupportEffectType
    {
        Boost = 0,
        Reduce = 1
    }

    public enum DamageType
    {
        Martial = 0,
        Magical = 1,
        Hybrid = 2
    }

    public enum SkillCategory
    {
        Basic = 0,
        Support = 1,
        Ultimate = 2
    }

    public enum MonsterBehaviorType
    {
        Default = 0,
        Berserker = 1,
        Offensive = 2,
        Defensive = 3,
        Cautious = 4,
        Cunning = 5,
        Guardian = 6,
        Assassin = 7,
        Disruptor = 8,
        Commander = 9,
        Tactician = 10,
        Boss = 11
    }

    public enum ThreatLevel
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Elite = 3,
        Boss = 4
    }

    public enum ArmorType
    {
        Head = 0,
        Chest = 1,
        Arms = 2,
        Legs = 3
    }

    public enum ConsumableType
    {
        Health = 0,
        Durability = 1,
        Resource = 2
    }

    public enum ElementType
    {
        Fire = 0,
        Lightning = 1,
        Ice = 2,
        Nature = 3,
        Radiance = 4,
        Abyssal = 5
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

    public enum ComponentType
    {
        Core = 0,
        Essence = 1,
        MonsterPart = 2
    }

    public enum StatusRecordType
    {
        Skill = 0,
        ElementalStatus = 1,
        ElementalDamage = 2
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

    public enum MythosType
    {
        Primordial = 0, // (Original fantasy)

        // Africa
        Sunborn = 1, // (Ancient Egyptian)
        Wildborn = 6, // (Kenyan - Maasai-inspired)
        Thunderborn = 12, // (Yoruba - West African)
        Goldenveil = 13, // (Akan - Ghanaian)
        Lionheart = 14, // (Ethiopian)
        Ancestorbound = 15, // (Zulu - Southern African)
        Dunesworn = 16, // (Amazigh - North African)

        // Middle East
        Firstborn = 2, // (Mesopotamian - Sumerian, Akkadian, Babylonian)
        Embercrowned = 17, // (Ancient Persian)
        Sandweaver = 18, // (Arabian folklore)
        Cedarborn = 19, // (Canaanite and Phoenician)

        // Asia
        Spiritbound = 7, // (Japanese)
        Jadeborn = 20, // (Chinese)
        Lotusbound = 21, // (Indian - Hindu epic and Puranic traditions)
        Moonweaver = 22, // (Korean)
        Skyborne = 23, // (Mongolian)
        Cloudwalker = 24, // (Tibetan)
        Serpentveil = 25, // (Thai)
        Stormweaver = 26, // (Filipino)
        Shadowisle = 27, // (Indonesian - Javanese and Balinese)
        Dragonveil = 28, // (Vietnamese)

        // Americas
        Obsidian = 3, // (Aztec - Mexica)
        Starweaver = 29, // (Maya)
        Sunforged = 30, // (Inca and Andean traditions)
        Dreamwoven = 31, // (Anishinaabe - Great Lakes)
        Earthbound = 32, // (Hopi)
        Riverborn = 33, // (Tupi-Guarani)
        Mistwalker = 34, // (Haida - Pacific Northwest)

        // Oceania
        Tideborn = 35, // (Maori)
        Wavebound = 36, // (Native Hawaiian)
        Reefwalker = 37, // (Samoan)
        Dreambound = 38, // (Australian Aboriginal - selected traditions)

        // Europe
        Olympian = 4, // (Ancient Greek)
        Imperial = 5, // (Ancient Roman)
        Frostbound = 8, // (Russian - East Slavic)
        Ironwood = 9, // (Polish - West Slavic)
        Runeborn = 10, // (Norse)
        Otherworld = 11, // (Celtic - Irish and Welsh)
        Amberborn = 39 // (Baltic - Lithuanian and Latvian)
    }
    
    public enum CreatureFamily
    {
        Unclassified = 0,
        Beast = 1,
        Undead = 2,
        Construct = 3,
        Aberration = 4,
        Spirit = 5,
        Monstrosity = 6,
        Humanoid = 7,
        Giant = 8,
        Dragon = 9,
        Elemental = 10,
        Celestial = 11,
        Fiend = 12,
        Plant = 13,
        Ooze = 14,
        Fey = 15,
        Arthropod  = 16
    }
}