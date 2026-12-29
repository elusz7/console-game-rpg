using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Services;

public class RoomNavigationService(ILogger<RoomNavigationService> logger) : IRoomNavigationService
{
    private readonly ILogger<RoomNavigationService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    // Moves the player to a connected room in the requested direction.
    public bool ChangeCurrentRoom(GameSession session, string direction)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(direction);

        var previousRoom = session.Player.CurrentRoom;

        _logger.LogDebug(
            "Player {PlayerName} requested room navigation on floor {FloorLevel}. Current room: {CurrentRoomName}, Direction: {Direction}",
            session.Player.Name, session.CurrentFloor.Level, previousRoom?.Name, direction);

        var room = GetRoom(session.Player, direction);

        CleanUpDeadMonsters(session);

        room.Visit();
        session.Player.CurrentRoom = room;

        _logger.LogDebug(
            "Player {PlayerName} moved from room {PreviousRoomName} to room {CurrentRoomName} on floor {FloorLevel}. Direction: {Direction}",
            session.Player.Name, previousRoom?.Name, room.Name, session.CurrentFloor.Level, direction);

        return true;
    }
    
    public bool ChangeCurrentRoom(DungeonSession session, string direction)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(direction);

        var previousRoom = session.Player.CurrentRoom;

        _logger.LogDebug(
            "Player {PlayerName} requested room navigation in dungeon {DungeonLevel}. Current room: {CurrentRoomName}, Direction: {Direction}",
            session.Player.Name, session.Dungeon.Level, previousRoom?.Name, direction);

        var room = GetRoom(session.Player, direction);

        room.Visit();
        session.Player.CurrentRoom = room;
        
        _logger.LogDebug(
            "Player {PlayerName} moved from room {PreviousRoomName} to room {CurrentRoomName} in dungeon {DungeonLevel}. Direction: {Direction}",
            session.Player.Name, previousRoom?.Name, room.Name, session.Dungeon.Level, direction);

        return true;
    }

    // Finds the room connected to the player's current room
    // in the given direction.
    private Room GetRoom(IPlayer player, string direction)
    {
        var currentRoom = player.CurrentRoom;
        var connections = currentRoom?.GetConnections();

        if (connections == null || !connections.TryGetValue(direction, out var room))
        {
            _logger.LogDebug(
                "Room navigation rejected for player {PlayerName}. No room found in direction {Direction} from room {RoomName}.",
                player.Name, direction, currentRoom?.Name);

            throw new InvalidOperationException($"No room found in direction: {direction}");
        }

        _logger.LogTrace(
            "Resolved room navigation destination for player {PlayerName}. Current room: {CurrentRoomName}, Destination room: {DestinationRoomName}, Direction: {Direction}",
            player.Name, currentRoom?.Name, room.Name, direction);

        return room;
    }

    // Removes defeated monsters whose applicable rewards
    // have all been processed from the current room and floor.
    public void CleanUpDeadMonsters(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var currentRoom = session.Player.CurrentRoom;

        if (currentRoom == null)
        {
            _logger.LogTrace("Skipping dead monster cleanup for player {PlayerName}: Player has no current room.", session.Player.Name);

            return;
        }

        _logger.LogTrace("Starting dead monster cleanup on floor {FloorLevel} in room {RoomName}. Monsters present: {MonsterCount}", session.CurrentFloor.Level, currentRoom.Name, currentRoom.Monsters.Count);

        var monstersToRemove = currentRoom.Monsters
            .Where(monster =>
                monster.CurrentHealth <= 0 &&
                monster is
                {
                    IngredientsLooted: true,
                    TreasureLooted: true
                } &&
                (monster is not BossMonster boss || boss.GoldLooted))
            .ToHashSet(ReferenceEqualityComparer.Instance);

        if (monstersToRemove.Count == 0)
        {
            _logger.LogTrace("No defeated monsters eligible for cleanup in room {RoomName} on floor {FloorLevel}.", currentRoom.Name, session.CurrentFloor.Level);

            return;
        }

        var roomRemovalCount = currentRoom.Monsters.RemoveAll(monstersToRemove.Contains);
        var floorRemovalCount = session.CurrentFloor.Monsters.RemoveAll(monstersToRemove.Contains);

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            foreach (var monster in monstersToRemove.OfType<IMonster>())
            {
                _logger.LogTrace("Cleaned up fully looted monster {MonsterName} from room {RoomName} on floor {FloorLevel}.", monster.Name, currentRoom.Name, session.CurrentFloor.Level);
            }
        }

        _logger.LogDebug("Completed dead monster cleanup in room {RoomName} on floor {FloorLevel}. Unique monsters removed: {MonsterCount}, Room removals: {RoomRemovalCount}, Floor removals: {FloorRemovalCount}", currentRoom.Name, session.CurrentFloor.Level, monstersToRemove.Count, roomRemovalCount, floorRemovalCount);
    }
}