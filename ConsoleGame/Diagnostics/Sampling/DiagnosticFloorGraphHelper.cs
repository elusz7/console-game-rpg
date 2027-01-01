using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;

namespace ConsoleGame.Diagnostics.Sampling;

public static class DiagnosticFloorGraphHelper
{
    public static (int X, int Y) Offset(string direction) => direction switch
    {
        "North" => (0, -1), "South" => (0, 1), "East" => (1, 0), "West" => (-1, 0),
        _ => throw new InvalidOperationException($"Unknown direction {direction}.")
    };

    public static string Reverse(string direction) => direction switch
    {
        "North" => "South", "South" => "North", "East" => "West", "West" => "East",
        _ => throw new InvalidOperationException($"Unknown direction {direction}.")
    };

    public static Dictionary<Room, int> Distances(Room start, Func<Room, bool>? canEnter = null)
    {
        var distances = new Dictionary<Room, int>(ReferenceEqualityComparer.Instance) { [start] = 0 };
        var queue = new Queue<Room>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var room))
        {
            foreach (var next in room.GetConnections().Values)
            {
                if (distances.ContainsKey(next) || (canEnter != null && !canEnter(next))) continue;
                distances.Add(next, distances[room] + 1);
                queue.Enqueue(next);
            }
        }
        return distances;
    }

    public static Dictionary<Room, (int X, int Y)> Coordinates(Room entrance)
    {
        var coordinates = new Dictionary<Room, (int X, int Y)>(ReferenceEqualityComparer.Instance) { [entrance] = (0, 0) };
        var occupied = new HashSet<(int, int)> { (0, 0) };
        var queue = new Queue<Room>();
        queue.Enqueue(entrance);
        while (queue.TryDequeue(out var room))
        {
            foreach (var (direction, next) in room.GetConnections())
            {
                var offset = Offset(direction);
                var position = (coordinates[room].X + offset.X, coordinates[room].Y + offset.Y);
                if (coordinates.TryGetValue(next, out var previous))
                {
                    if (previous != position) throw new InvalidOperationException($"Conflicting coordinates for {next.Name}.");
                    continue;
                }
                if (!occupied.Add(position)) throw new InvalidOperationException($"Overlapping room coordinates at {next.Name}.");
                coordinates.Add(next, position);
                queue.Enqueue(next);
            }
        }
        return coordinates;
    }
}
