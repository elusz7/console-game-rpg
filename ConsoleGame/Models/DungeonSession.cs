using ConsoleGame.Models.Interfaces;
using ConsoleGameEntities.Interfaces;

namespace ConsoleGame.Models;

public class DungeonSession(IPlayer player, IDungeon dungeon)
{
    public IPlayer Player { get; } = player ?? throw new ArgumentNullException(nameof(player));
    public IDungeon Dungeon { get; } = dungeon ?? throw new ArgumentNullException(nameof(dungeon));
    public AdventureStatus Status { get; private set; } = AdventureStatus.Running;
    public bool IsDungeonCleared => !Dungeon.Monsters.Any(monster => monster.CurrentHealth > 0);
    
    public void End(AdventureStatus status)
    {
        Status = status switch
        {
            AdventureStatus.PlayerDead or AdventureStatus.Completed or AdventureStatus.Quit => status,
            _ => throw new ArgumentOutOfRangeException(nameof(status), "Invalid ending status!")
        };
    }
}