using ConsoleGameEntities.Models.Entities;

namespace ConsoleGame.Models;

public class GameSession(Player player, Floor currentFloor, bool isCampaign)
{
    public Player Player { get; } = player ?? throw new ArgumentNullException(nameof(player));
    public Floor CurrentFloor { get; private set; } = currentFloor ?? throw new ArgumentNullException(nameof(currentFloor));
    public bool IsCampaign { get; } = isCampaign;
    public AdventureStatus Status { get; private set; } = AdventureStatus.Running;

    // A floor is cleared when no monsters on it are still alive.
    public bool IsFloorCleared =>
        !CurrentFloor.Monsters.Any(monster => monster.CurrentHealth > 0);

    public void SetCurrentFloor(Floor floor)
    {
        CurrentFloor = floor ?? throw new ArgumentNullException(nameof(floor));
    }
    
    public void End(AdventureStatus status)
    {
        switch (status)
        {
            case AdventureStatus.PlayerDead:
            case AdventureStatus.Completed:
            case AdventureStatus.Quit:
                Status = status;
                break;
            default: throw new ArgumentOutOfRangeException(nameof(status), "Invalid ending status!");
        }
    }
}

public enum AdventureStatus
{
    NotStarted,
    Running,
    PlayerDead,
    Completed,
    Quit
}