using ConsoleGame.Models;
using ConsoleGameEntities.Models.Entities;

namespace ConsoleGame.Services;

public class RoomNavigationService
{
    // Moves the player to a connected room in the requested direction.
    public bool ChangeCurrentRoom(GameSession session, string direction)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(direction);

        // Resolve the destination before modifying anything.
        var room = GetRoom(session, direction);

        // Refresh merchant inventory before changing the room.
        if (ReferenceEquals(
                session.Player.CurrentRoom,
                session.CurrentFloor.GetEntrance()))
        {
            session.CurrentFloor.UpdateMerchantItems();
        }

        // Remove monsters whose loot collection is complete.
        CleanUpDeadMonsters(session);

        // Commit movement last.
        session.Player.CurrentRoom = room;

        return true;
    }

    // Finds the room connected to the player's current room in the given direction.
    private static Room GetRoom(GameSession session, string direction)
    {
        var connections = session.Player.CurrentRoom?.GetConnections();

        if (connections == null || !connections.TryGetValue(direction, out var room))
        {
            throw new InvalidOperationException(
                $"No room found in direction: {direction}");
        }

        return room!;
    }

    // Removes monsters without treasure from both the current room and the floor.
    public static void CleanUpDeadMonsters(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var currentRoom = session.Player.CurrentRoom;

        if (currentRoom == null)
            return;

        var monstersToRemove = currentRoom.Monsters
            .Where(monster =>
                monster.CurrentHealth <= 0 &&
                monster is { IngredientsLooted: true, TreasureLooted: true })
            .ToHashSet();

        if (monstersToRemove.Count == 0)
            return;

        currentRoom.Monsters.RemoveAll(
            monstersToRemove.Contains);

        session.CurrentFloor.Monsters.RemoveAll(
            monstersToRemove.Contains);
    }
}