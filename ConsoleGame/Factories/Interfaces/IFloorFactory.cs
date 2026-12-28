using ConsoleGame.Models;
using ConsoleGameEntities.Helpers;

namespace ConsoleGame.Factories.Interfaces;

public interface IFloorFactory
{
    Floor CreateFloor(int level, bool campaign, bool randomMap, MonsterScalingProfile profile);
}