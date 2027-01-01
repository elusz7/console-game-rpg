using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;

namespace ConsoleGame.Services.Interfaces;

public interface IRoomNavigationService
{
    bool ChangeCurrentRoom(GameSession session, string direction);

    bool ChangeCurrentRoom(DungeonSession session, string direction);

    void CleanUpDeadMonsters(GameSession session);
    void CleanUpDeadMonsters(DungeonSession session);
}