using ConsoleGame.Models.Interfaces;
using ConsoleGameEntities.Interfaces;

namespace ConsoleGame.Models;

public class DungeonSession(IPlayer player, IDungeon dungeon)
{
    public IPlayer Player { get; } = player ?? throw new ArgumentNullException(nameof(player));
    public IDungeon Dungeon { get; } = dungeon ?? throw new ArgumentNullException(nameof(dungeon));
}