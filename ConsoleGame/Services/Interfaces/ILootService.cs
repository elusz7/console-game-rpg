using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Interfaces;

namespace ConsoleGame.Services.Interfaces;

public interface ILootService
{
    void LootMonster(GameSession session, IMonster monster, bool collectTreasure = true);

    void LootMonster(DungeonSession session, IMonster monster, bool collectTreasure = true);
    void CollectRemainingRewards(GameSession session);
    void CollectRemainingRewards(DungeonSession session);
}