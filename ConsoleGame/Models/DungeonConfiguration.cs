using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Models;

public sealed record DungeonConfiguration(
    int Level,
    MythosType? Mythos,
    CreatureFamily? Family,
    DungeonSize Size,
    DungeonBalance Balance);