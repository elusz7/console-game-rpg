using ConsoleGame.Models;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;

namespace ConsoleGame.Services;

public static class RoomNavigationService
{
    // Moves the player to a connected room in the requested direction.
    public static bool ChangeCurrentRoom(GameSession session, string direction)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(direction);

        // Resolve the destination before modifying anything.
        var room = GetRoom(session, direction);

        // Remove monsters whose loot collection is complete.
        CleanUpDeadMonsters(session);

        // Commit movement last.
        session.Player.CurrentRoom = room;

        return true;
    }

    // Finds the room connected to the player's current room
    // in the given direction.
    private static Room GetRoom(GameSession session, string direction)
    {
        var connections =
            session.Player.CurrentRoom?.GetConnections();

        if (connections == null ||
            !connections.TryGetValue(direction, out var room))
        {
            throw new InvalidOperationException(
                $"No room found in direction: {direction}");
        }

        return room;
    }

    // Removes defeated monsters whose applicable rewards
    // have all been processed from the current room and floor.
    public static void CleanUpDeadMonsters(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var currentRoom = session.Player.CurrentRoom;

        if (currentRoom == null)
            return;

        var monstersToRemove = currentRoom.Monsters
            .Where(monster =>
                monster.CurrentHealth <= 0 &&
                monster is
                {
                    IngredientsLooted: true,
                    TreasureLooted: true
                } &&
                (monster is not BossMonster boss ||
                 boss.GoldLooted))
            .ToHashSet(ReferenceEqualityComparer.Instance);

        if (monstersToRemove.Count == 0)
            return;

        currentRoom.Monsters.RemoveAll(
            monstersToRemove.Contains);

        session.CurrentFloor.Monsters.RemoveAll(
            monstersToRemove.Contains);
    }
}