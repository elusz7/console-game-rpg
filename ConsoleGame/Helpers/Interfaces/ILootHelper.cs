using ConsoleGame.Models;

namespace ConsoleGame.Helpers.Interfaces;

public interface ILootHelper
{
    void Examine(GameSession session);
    void Examine(DungeonSession session);
    void CollectRemainingRewards(GameSession session);

    void CollectRemainingRewards(DungeonSession session);
}