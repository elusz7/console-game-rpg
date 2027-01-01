using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;

namespace ConsoleGame.Helpers.Interfaces;

public interface IMerchantHelper
{
    public void Meeting(Floor floor, IPlayer player);
    public void Meeting(IDungeon dungeon, IPlayer player);
}