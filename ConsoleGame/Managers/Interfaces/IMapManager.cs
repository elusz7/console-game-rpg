using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;

namespace ConsoleGame.Managers.Interfaces;

public interface IMapManager
{
    void DisplayMap();
    void UpdateCurrentRoom(Room currentRoom);
    void TraverseMap(Room currentRoom);
}