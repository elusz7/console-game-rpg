using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Models.Rooms;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Factories.Interfaces;

public interface IMapFactory
{
    List<Room> GenerateMap(int level, bool campaign, bool randomMap);
    List<Room> GenerateDungeonMap(DungeonSize size, MythosType? mythos = null, CreatureFamily? family = null);
}