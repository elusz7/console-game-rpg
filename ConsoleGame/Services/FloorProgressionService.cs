using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Services;

public class FloorProgressionService(IFloorFactory floorFactory, ILootService lootService, ILogger<FloorProgressionService> logger,
    IMonsterScalingProfileService monsterScalingProfileService)
{
    private readonly IFloorFactory _floorFactory = floorFactory ?? throw new ArgumentNullException(nameof(floorFactory));
    private readonly ILootService _lootService = lootService ?? throw new ArgumentNullException(nameof(lootService));
    private readonly ILogger<FloorProgressionService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly IMonsterScalingProfileService _monsterScalingProfileService =
        monsterScalingProfileService ?? throw new ArgumentNullException(nameof(monsterScalingProfileService));

    public void AdvanceToNextFloor(GameSession session, bool generateRandomMap)
    {
        ArgumentNullException.ThrowIfNull(session);

        var player = session.Player;
        var currentFloor = session.CurrentFloor;

        _logger.LogDebug("Attempting floor advancement for player {PlayerName}. Current floor: {FloorLevel}, Campaign: {Campaign}, Random map: {RandomMap}", player.Name, currentFloor.Level, session.IsCampaign, generateRandomMap);

        if (session.Status != ExplorationStatus.Running)
        {
            _logger.LogDebug("Floor advancement rejected for player {PlayerName}: Session status {SessionStatus} is not running.", player.Name, session.Status);
            throw new InvalidOperationException("The adventure is no longer running.");
        }

        if (player.CurrentHealth <= 0)
        {
            _logger.LogDebug("Floor advancement rejected for player {PlayerName}: Player is defeated. Current health: {CurrentHealth}", player.Name, player.CurrentHealth);
            throw new InvalidOperationException("A defeated player cannot advance.");
        }

        if (!session.IsFloorCleared)
        {
            _logger.LogDebug("Floor advancement rejected for player {PlayerName}: Floor {FloorLevel} is not cleared.", player.Name, currentFloor.Level);
            throw new InvalidOperationException("All monsters must be defeated before advancing.");
        }

        if (!ReferenceEquals(player.CurrentRoom, currentFloor.GetEntrance()))
        {
            _logger.LogDebug("Floor advancement rejected for player {PlayerName}: Player has not returned to the entrance. Current room: {RoomName}", player.Name, player.CurrentRoom?.Name);
            throw new InvalidOperationException("You must return to the entrance before advancing.");
        }

        // Complete the campaign without generating floor 21.
        if (session.IsCampaign && currentFloor.Level >= 20)
        {
            _logger.LogDebug("Final campaign floor cleared by player {PlayerName}. Collecting remaining rewards before campaign completion.", player.Name);

            CollectRemainingRewards(session);

            session.End(ExplorationStatus.Completed);

            _logger.LogInformation("Player {PlayerName} completed the campaign on floor {FloorLevel}. Player level: {PlayerLevel}", player.Name, currentFloor.Level, player.Level);

            return;
        }

        // Prepare and validate the next floor.
        var nextLevel = checked(player.Level + 1);

        var profile = _monsterScalingProfileService.CreateProfileAtLevel(player, nextLevel);

        _logger.LogDebug("Preparing floor {NextFloorLevel} for player {PlayerName}. Current floor: {CurrentFloorLevel}", nextLevel, player.Name, currentFloor.Level);

        _logger.LogDebug("Monster scaling profile for floor {NextFloorLevel}. Base damage: {BaseDamage}, Expected maximum health: {MaxHealth}", nextLevel, profile.BaseDamage, profile.MaxHealth);

        var nextFloor = _floorFactory.CreateFloor(nextLevel, session.IsCampaign, generateRandomMap, profile);

        var entrance = nextFloor.GetEntrance();
        entrance.Visit();

        _logger.LogDebug("Prepared floor {NextFloorLevel} for player {PlayerName}. Entrance: {RoomName}", nextFloor.Level, player.Name, entrance.Name);

        nextFloor.Merchant.HasMetMerchant = currentFloor.Merchant.HasMetMerchant;
        nextFloor.Merchant.HasReceivedStarterPack = currentFloor.Merchant.HasReceivedStarterPack;

        _logger.LogDebug("Transferred merchant state to floor {NextFloorLevel}. Has met merchant: {HasMetMerchant}, Has received starter pack: {HasReceivedStarterPack}", nextFloor.Level, nextFloor.Merchant.HasMetMerchant, nextFloor.Merchant.HasReceivedStarterPack);

        CollectRemainingRewards(session);

        var previousPlayerLevel = player.Level;

        // Commit progression.
        player.LevelUp();

        session.Player.CurrentRoom = entrance;
        session.SetCurrentFloor(nextFloor);

        _logger.LogInformation("Player {PlayerName} advanced from floor {PreviousFloorLevel} to floor {CurrentFloorLevel}. Player level: {PreviousPlayerLevel} -> {CurrentPlayerLevel}", player.Name, currentFloor.Level, nextFloor.Level, previousPlayerLevel, player.Level);
    }

    private void CollectRemainingRewards(GameSession session)
    {
        var monsters = session.CurrentFloor.Monsters.ToList();

        _logger.LogDebug("Collecting remaining rewards for player {PlayerName} on floor {FloorLevel}. Monsters to process: {MonsterCount}", session.Player.Name, session.CurrentFloor.Level, monsters.Count);

        foreach (var monster in monsters)
        {
            _lootService.LootMonster(session, monster, false);
        }

        _logger.LogDebug("Completed remaining reward collection for player {PlayerName} on floor {FloorLevel}. Monsters processed: {MonsterCount}", session.Player.Name, session.CurrentFloor.Level, monsters.Count);
    }
}