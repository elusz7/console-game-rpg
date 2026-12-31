using ConsoleGame.Models;

namespace ConsoleGame.Helpers.Interfaces;

public interface IMenuHelper
{
    List<(string Label, MenuOptions Action)> GetMenuOptions(DungeonSession session);
}