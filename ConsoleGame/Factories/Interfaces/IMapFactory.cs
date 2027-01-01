using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;

namespace ConsoleGame.Factories.Interfaces;

public interface IMapFactory
{
    List<Room> GenerateMap(int level, bool campaign, bool randomMap);
    List<Room> GenerateDungeonMap(DungeonSize size);
}