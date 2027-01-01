using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Models.Dungeons;

public sealed record DungeonConfiguration(
    int Level,
    MythosType? Mythos,
    CreatureFamily? Family,
    DungeonSize Size,
    DungeonBalance Balance);