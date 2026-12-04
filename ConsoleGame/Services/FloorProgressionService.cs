using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;

namespace ConsoleGame.Services;

public class FloorProgressionService(IFloorFactory floorFactory, ILootService lootService)
{
    // Factory used to generate the next floor.
    private readonly IFloorFactory _floorFactory =
        floorFactory ?? throw new ArgumentNullException(nameof(floorFactory));
    
    private readonly ILootService _lootService =  lootService ?? throw new ArgumentNullException(nameof(lootService));
    
    public void AdvanceToNextFloor(GameSession session, bool generateRandomMap)
    {
        ArgumentNullException.ThrowIfNull(session);

        var player = session.Player;
        var currentFloor = session.CurrentFloor;

        if (session.Status != AdventureStatus.Running)
            throw new InvalidOperationException("The adventure is no longer running.");

        if (player.CurrentHealth <= 0)
            throw new InvalidOperationException("A defeated player cannot advance.");

        if (!session.IsFloorCleared)
            throw new InvalidOperationException("All monsters must be defeated before advancing.");

        if (!ReferenceEquals(player.CurrentRoom, currentFloor.GetEntrance()))
        {
            throw new InvalidOperationException("You must return to the entrance before advancing.");
        }

        // Complete the campaign without generating floor 21.
        if (session.IsCampaign && currentFloor.Level >= 20)
        {
            CollectRemainingRewards(session);

            session.End(AdventureStatus.Completed);
            return;
        }

        // Prepare and validate the next floor.
        var nextLevel = checked(player.Level + 1);

        var nextFloor = _floorFactory.CreateFloor(nextLevel, session.IsCampaign, generateRandomMap);

        var entrance = nextFloor.GetEntrance();

        nextFloor.HasMetMerchant =
            currentFloor.HasMetMerchant;

        nextFloor.HasReceivedStarterPack =
            currentFloor.HasReceivedStarterPack;

        CollectRemainingRewards(session);

        // Commit progression.
        player.LevelUp();

        player.CurrentRoom = entrance;
        session.SetCurrentFloor(nextFloor);
    }
    
    private void CollectRemainingRewards(GameSession session)
    {
        foreach (var monster in session.CurrentFloor.Monsters.ToList())
        {
            _lootService.LootMonster(session, monster, false);
        }
    }
}