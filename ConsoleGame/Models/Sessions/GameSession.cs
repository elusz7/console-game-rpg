using ConsoleGameEntities.Models.PlayableCharacters;

namespace ConsoleGame.Models.Sessions;

public class GameSession(Player player, Floor currentFloor, bool isCampaign)
{
    public Player Player { get; } = player ?? throw new ArgumentNullException(nameof(player));
    public Floor CurrentFloor { get; private set; } = currentFloor ?? throw new ArgumentNullException(nameof(currentFloor));
    public bool IsCampaign { get; } = isCampaign;
    public ExplorationStatus Status { get; private set; } = ExplorationStatus.Running;

    // A floor is cleared when no monsters on it are still alive.
    public bool IsFloorCleared => !CurrentFloor.Monsters.Any(monster => monster.CurrentHealth > 0);

    public void SetCurrentFloor(Floor floor)
    {
        CurrentFloor = floor ?? throw new ArgumentNullException(nameof(floor));
    }

    public void End(ExplorationStatus status)
    {
        switch (status)
        {
            case ExplorationStatus.PlayerDead:
            case ExplorationStatus.Completed:
            case ExplorationStatus.Quit:
                Status = status;
                break;
            default: throw new ArgumentOutOfRangeException(nameof(status), "Invalid ending status!");
        }
    }
}