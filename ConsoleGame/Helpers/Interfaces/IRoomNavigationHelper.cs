using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;

namespace ConsoleGame.Helpers.Interfaces;

public interface IRoomNavigationHelper
{
    void DisplayCurrentRoom(Room room);

    void DisplayEntrance(string merchantName);

    bool TryMoveRoom(IPlayer player, Func<string, bool> changeCurrentRoom);
    void BrowseMap(Room room);
}