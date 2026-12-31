using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGame.Helpers.Interfaces;

public interface ICombatHelper
{
    void CombatRunner(IPlayer player, List<Monster> monsters);
}