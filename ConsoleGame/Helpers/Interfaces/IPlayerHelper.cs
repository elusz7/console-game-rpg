using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Interfaces;

namespace ConsoleGame.Helpers.Interfaces;

public interface IPlayerHelper
{
    IPlayer? InitializePlayer(bool campaign);
    IPlayer? InitializeDungeonPlayer();
    void SavePlayer(IPlayer player);
    void SaveDungeonCompletion(DungeonSession session);
}