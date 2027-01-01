using ConsoleGame.Helpers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;

namespace ConsoleGame.Helpers;

public sealed record RoomMapState(int Id, string Name, string Description, bool IsCore,
    int? NorthId, int? SouthId, int? EastId, int? WestId)
{
    public static RoomMapState[] Capture(IEnumerable<Room> rooms) =>
        rooms.OrderBy(r => r.Id).Select(r => new RoomMapState(r.Id, r.Name, r.Description, r.IsCore,
            r.NorthId, r.SouthId, r.EastId, r.WestId)).ToArray();
}

public static class RoomAdministrationRules
{
    private static readonly string[] Directions = ["North", "South", "East", "West"];

    public static bool IsEntrance(Room room) =>
        room.Id == 1 || string.Equals(room.Name, "Entrance", StringComparison.OrdinalIgnoreCase);

    public static Room Entrance(List<Room> rooms) =>
        rooms.SingleOrDefault(r => r.Id == 1 && string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException("The configured Entrance (ID: 1) is missing.");

    public static string Label(Room room) => $"{room.Name} (ID: {room.Id})" +
        (IsEntrance(room) ? " [Entrance: cannot edit, move or delete]" : room.IsCore ? " [Core: cannot delete]" : "");

    public static void ValidateDefinition(string name, string description)
    {
        if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.Length > Room.MaxNameLength)
            throw new InvalidOperationException($"Room name must contain 1 to {Room.MaxNameLength} characters without surrounding whitespace.");
        ValidateDescription(description);
    }

    public static void ValidateDescription(string description)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new InvalidOperationException("Room description cannot be empty.");
    }

    public static Dictionary<Room, List<string>> Placements(IMapHelper map, List<Room> rooms, Room? moving = null)
    {
        var entrance = Entrance(rooms);
        var grid = map.GetRoomGrid(entrance);
        var result = new Dictionary<Room, List<string>>();

        if (moving == null)
        {
            // The map helper expects the root to be first.
            return map.GetAvailableDirections2([entrance, .. rooms.Where(r => r != entrance)]);
        }

        if (IsEntrance(moving))
            throw new InvalidOperationException("The entrance cannot be moved.");

        foreach (var parent in grid.Values.Where(r => r != moving))
        {
            foreach (var direction in Directions)
            {
                var occupant = map.GetNeighbor(parent, direction);
                if (occupant != null && occupant != moving)
                    continue;
                if (occupant == moving && moving.GetConnections().Count == 1)
                    continue; // Already in this position.

                try
                {
                    map.FindRoomsDisconnectedByMove(entrance, moving, parent, direction, rooms);
                }
                catch (InvalidOperationException)
                {
                    continue; // Occupied position or parent would become unreachable.
                }

                if (!result.TryGetValue(parent, out var available))
                    result[parent] = available = [];
                available.Add(direction);
            }
        }

        return result;
    }

    public sealed record LinkChoice(Room From, Room To, string Direction);

    public static List<LinkChoice> UnlinkedNeighbors(IMapHelper map, List<Room> rooms)
    {
        var grid = map.GetRoomGrid(Entrance(rooms));
        var result = new List<LinkChoice>();

        foreach (var (position, room) in grid)
        {
            // East and South enumerate each physical pair exactly once.
            foreach (var direction in new[] { "East", "South" })
            {
                var (dx, dy) = map.GetDirectionOffset(direction);
                if (grid.TryGetValue((position.x + dx, position.y + dy), out var other) &&
                    map.GetNeighbor(room, direction) == null &&
                    map.GetNeighbor(other, map.GetReverseDirection(direction)) == null)
                    result.Add(new LinkChoice(room, other, direction));
            }
        }

        return result;
    }

    public static List<Room> DisconnectedByRemoval(List<Room> rooms, Room? removedRoom = null,
        Room? from = null, Room? to = null)
    {
        var entrance = Entrance(rooms);
        var before = Reachable(false);
        var after = Reachable(true);
        return rooms.Where(r => r != removedRoom && before.Contains(r) && !after.Contains(r)).ToList();

        HashSet<Room> Reachable(bool simulate)
        {
            var visited = new HashSet<Room>();
            var pending = new Queue<Room>();
            pending.Enqueue(entrance);
            while (pending.TryDequeue(out var room))
            {
                if ((simulate && room == removedRoom) || !visited.Add(room))
                    continue;
                foreach (var neighbor in room.GetConnections().Values)
                {
                    if (simulate && ((room == from && neighbor == to) || (room == to && neighbor == from)))
                        continue;
                    pending.Enqueue(neighbor);
                }
            }
            return visited;
        }
    }

    public static void ValidateReciprocalGraph(IMapHelper map, List<Room> rooms)
    {
        var remaining = rooms.ToHashSet();
        while (remaining.Count > 0)
        {
            var grid = map.GetRoomGrid(remaining.First());
            foreach (var room in grid.Values)
            {
                if (!rooms.Contains(room))
                    throw new InvalidOperationException("A room connection points outside the stored map.");
                remaining.Remove(room);
            }
        }
    }
}
