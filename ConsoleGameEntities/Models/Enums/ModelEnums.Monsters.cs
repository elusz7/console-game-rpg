namespace ConsoleGameEntities.Models.Enums;

public partial class ModelEnums
{
    public enum ThreatLevel
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Elite = 3,
        Boss = 4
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