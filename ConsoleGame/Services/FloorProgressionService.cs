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

    // Returns the items successfully collected so AdventureService can display them.
    public void AdvanceToNextFloor(GameSession session, bool generateRandomMap)
    {
        //Ensure that session exists
        ArgumentNullException.ThrowIfNull(session);

        // Keep a reference to the current player and floor.
        var player = session.Player;
        var currentFloor = session.CurrentFloor;

        // Remember whether the player has already met the merchant.
        // This progress carries over to the next floor.
        bool merchant = currentFloor.HasMetMerchant;

        // Level up the player before generating the next floor.
        player.LevelUp();

        // Collect any treasure remaining on the current floor.
        foreach (var monster in currentFloor.Monsters.ToList())
        {
            _lootService.LootMonster(session, monster);
        }

        // Generate the next floor using the player's updated level.
        var nextFloor = _floorFactory.CreateFloor(
            player.Level,
            session.IsCampaign,
            generateRandomMap);

        // Update the session through its controlled state-changing method.
        session.SetCurrentFloor(nextFloor);

        // Preserve merchant progress between floors.
        nextFloor.HasMetMerchant = merchant;

        // Place the player at the entrance of the new floor.
        player.CurrentRoom = nextFloor.GetEntrance();
    }
}