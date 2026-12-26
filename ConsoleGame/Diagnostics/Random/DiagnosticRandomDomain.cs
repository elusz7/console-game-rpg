namespace ConsoleGame.Diagnostics.Random;

// These numeric identifiers are part of seed version 2. Never renumber or reuse them.
public enum DiagnosticRandomDomain
{
    Scenario = 1,
    Simulation = 2,
    PlayerInitialization = 10,
    PlayerLevelUp = 11,
    StarterPack = 12,
    StarterRuneSelection = 13,
    FloorGeneration = 20,
    MapGeneration = 21,
    MonsterGeneration = 22,
    MonsterPlacement = 23,
    TreasureGeneration = 24,
    MerchantInitialStock = 25,
    MerchantRestock = 26,
    MonsterReward = 30,
    IngredientDrop = 31,
    GoldReward = 32,
    OpponentGeneration = 40,
    EncounterSelection = 41,
    Combat = 42,
    SupplementalFloorGeneration = 43,
    WeaponSelection = 50,
    ArmorSelection = 51,
    RuneSelection = 52,
    SupplySelection = 53,
    ItemStatRoll = 54,
    Enchantment = 55,
    SkillTargetGeneration = 60
}
