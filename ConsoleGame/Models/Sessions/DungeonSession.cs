using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Interfaces;

namespace ConsoleGame.Models.Sessions;

public class DungeonSession(IPlayer player, IDungeon dungeon)
{
    public IPlayer Player { get; } = player ?? throw new ArgumentNullException(nameof(player));
    public IDungeon Dungeon { get; } = dungeon ?? throw new ArgumentNullException(nameof(dungeon));
    public ExplorationStatus Status { get; private set; } = ExplorationStatus.Running;
    public bool IsDungeonCleared => !Dungeon.Monsters.Any(monster => monster.CurrentHealth > 0);
    
    public bool DungeonCompletionNotice { get; private set; }
    public bool HasRested { get; private set; }
    public int RestCount { get; private set; }
    public int MaxRestCount { get; private set; }

    private bool _initialized;

    public void Initialize()
    {
        if (Status != ExplorationStatus.Running)
            throw new InvalidOperationException("Cannot initialize a session that isn't running!");

        if (_initialized)
            throw new InvalidOperationException("The dungeon session has already been initialized.");

        DungeonCompletionNotice = false;
        HasRested = false;
        RestCount = 0;
        MaxRestCount = Dungeon.Rooms.Count / 2;

        _initialized = true;
    }
    
    public bool CanRest()
    {
        return Status == ExplorationStatus.Running &&
               Player.CurrentHealth > 0 &&
               ReferenceEquals(Player.CurrentRoom, Dungeon.GetEntrance()) &&
               !HasRested &&
               RestCount < MaxRestCount;
    }

    public void Rest()
    {
        if (!CanRest())
            throw new InvalidOperationException(
                "Resting is not currently available.");

        Player.CurrentHealth = Player.MaxHealth;
        HasRested = true;
        RestCount++;
    }

    public void ResetRestStatus()
    {
        HasRested = false;
    }

    public void NotifyComplete()
    {
        DungeonCompletionNotice = true;
    }
    
    public void End(ExplorationStatus status)
    {
        Status = status switch
        {
            ExplorationStatus.PlayerDead or ExplorationStatus.Completed or ExplorationStatus.Quit => status,
            _ => throw new ArgumentOutOfRangeException(nameof(status), "Invalid ending status!")
        };
    }
}