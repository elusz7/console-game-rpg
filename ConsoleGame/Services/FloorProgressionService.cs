using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes.Recipes;

namespace ConsoleGame.Services;

public class FloorProgressionService(IFloorFactory floorFactory, ILootService lootService)
{
    // Factory used to generate the next floor.
    private readonly IFloorFactory _floorFactory =
        floorFactory ?? throw new ArgumentNullException(nameof(floorFactory));
    
    private readonly ILootService _lootService =  lootService ?? throw new ArgumentNullException(nameof(lootService));

    
    public void AdvanceToNextFloor(
        GameSession session,
        bool generateRandomMap)
    {
        ArgumentNullException.ThrowIfNull(session);

        var player = session.Player;
        var currentFloor = session.CurrentFloor;

        var merchant = currentFloor.HasMetMerchant;
        var starterPack = currentFloor.HasReceivedStarterPack;

        // Calculate the next level without changing the player.
        var nextLevel = checked(player.Level + 1);

        // Generate and validate the next floor first.
        var nextFloor = _floorFactory.CreateFloor(
            nextLevel,
            session.IsCampaign,
            generateRandomMap);

        var entrance = nextFloor.GetEntrance();

        // Prepare the new floor without changing the session.
        nextFloor.HasMetMerchant = merchant;
        nextFloor.HasReceivedStarterPack = starterPack;

        // Collect remaining loot while still on the old floor.
        // If this fails, the player has NOT leveled up.
        foreach (var monster in currentFloor.Monsters.ToList())
        {
            _lootService.LootMonster(session, monster);
        }

        // Looting succeeded. Award the level exactly once.
        player.LevelUp();

        // Commit the transition.
        player.CurrentRoom = entrance;
        session.SetCurrentFloor(nextFloor);
    }

}