using ConsoleGame.Models;
using ConsoleGameEntities.Helpers;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Factories.Interfaces;

public interface IDungeonFactory
{
    Dungeon CreateDungeon(
        int level,
        DungeonSize size,
        DungeonBalance balance,
        MonsterScalingProfile profile,
        ArchetypeType archetypeType,
        MythosType? mythos = null,
        CreatureFamily? family = null);

    List<MythosType> GetEligibleDungeonMythos(int level);
    List<CreatureFamily> GetEligibleDungeonFamilies(int level);
}