using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
namespace ConsoleGame.Models.Interfaces;

public interface IDungeon
{
    int Level { get; set; }
    DungeonSize Size { get; set; }
    DungeonBalance Balance { get; set; }
    MythosType? Mythos { get; set; }
    CreatureFamily? Family { get; set; }

    List<Room> Rooms { get; set; }
    List<Monster> Monsters { get; set; }

    Merchant Merchant { get; set; }
    
    void SetParameters(int level, DungeonSize size, DungeonBalance balance,
        MythosType? mythos = null, CreatureFamily? family = null);

    Room GetEntrance();
    void AssignMonstersToRooms();
    void AssignItemsToMonsters(List<Item> loot);
}