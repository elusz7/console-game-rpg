using ConsoleGame.Exceptions;
using ConsoleGame.Models;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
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

        if (room is BossRoom &&
            session.Dungeon.Monsters.Any(monster =>
                monster is not BossMonster && monster.CurrentHealth > 0))
        {
            _logger.LogDebug(
                "Boss room entry denied for player {PlayerName} in dungeon {DungeonLevel}. Living non-boss monsters remain.",
                session.Player.Name, session.Dungeon.Level);

            throw new BossRoomMovementException();
        }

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

    // Removes fully looted, defeated monsters from the current room and floor.
    public void CleanUpDeadMonsters(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        CleanUpDeadMonsters(
            session.Player,
            session.CurrentFloor.Level,
            "floor",
            monsters => session.CurrentFloor.Monsters.RemoveAll(monsters.Contains));
    }

    // Removes fully looted, defeated monsters from the current room and dungeon.
    public void CleanUpDeadMonsters(DungeonSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        CleanUpDeadMonsters(
            session.Player,
            session.Dungeon.Level,
            "dungeon",
            monsters => session.Dungeon.Monsters.RemoveAll(monsters.Contains));
    }

// Shared monster cleanup logic for all exploration modes.
    private void CleanUpDeadMonsters(
        IPlayer player,
        int explorationLevel,
        string explorationType,
        Func<HashSet<IMonster>, int> removeFromExploration)
    {
        var currentRoom = player.CurrentRoom;

        if (currentRoom == null)
        {
            _logger.LogTrace(
                "Skipping dead monster cleanup for player {PlayerName}: Player has no current room.",
                player.Name);

            return;
        }

        _logger.LogTrace(
            "Starting dead monster cleanup in {ExplorationType} {ExplorationLevel} in room {RoomName}. Monsters present: {MonsterCount}",
            explorationType, explorationLevel, currentRoom.Name, currentRoom.Monsters.Count);

        var monstersToRemove = currentRoom.Monsters
            .Where(monster =>
                monster.CurrentHealth <= 0 &&
                monster is
                {
                    IngredientsLooted: true,
                    TreasureLooted: true
                } &&
                (monster is not BossMonster boss || boss.GoldLooted))
            .ToHashSet<IMonster>(ReferenceEqualityComparer.Instance);

        if (monstersToRemove.Count == 0)
        {
            _logger.LogTrace(
                "No defeated monsters eligible for cleanup in room {RoomName} in {ExplorationType} {ExplorationLevel}.",
                currentRoom.Name, explorationType, explorationLevel);

            return;
        }

        var roomRemovalCount = currentRoom.Monsters.RemoveAll(monstersToRemove.Contains);
        var explorationRemovalCount = removeFromExploration(monstersToRemove);

        if (_logger.IsEnabled(LogLevel.Trace))
        {
            foreach (var monster in monstersToRemove)
            {
                _logger.LogTrace(
                    "Cleaned up fully looted monster {MonsterName} from room {RoomName} in {ExplorationType} {ExplorationLevel}.",
                    monster.Name, currentRoom.Name, explorationType, explorationLevel);
            }
        }

        _logger.LogDebug(
            "Completed dead monster cleanup in room {RoomName} in {ExplorationType} {ExplorationLevel}. Unique monsters removed: {MonsterCount}, Room removals: {RoomRemovalCount}, Exploration removals: {ExplorationRemovalCount}",
            currentRoom.Name, explorationType, explorationLevel,
            monstersToRemove.Count, roomRemovalCount, explorationRemovalCount);
    }
}