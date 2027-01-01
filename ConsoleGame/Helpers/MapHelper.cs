using ConsoleGame.Helpers.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;

namespace ConsoleGame.Helpers;

public class MapHelper(IRandomProvider randomProvider) : IMapHelper
{
    private readonly IRandomProvider _randomProvider =
        randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private const string North = "North";
    private const string South = "South";
    private const string East = "East";
    private const string West = "West";

    private static readonly string[] Directions =
    [
        North,
        South,
        East,
        West
    ];

    private sealed record RoomPosition(Room Room, int X, int Y);

    private sealed record PlannedConnection(Room From, Room To, string Direction);

    public List<Room> CreateCampaignMap(int totalRoomsAllowed, Room entrance, List<Room> availableRooms)
    {
        ArgumentNullException.ThrowIfNull(entrance);
        ArgumentNullException.ThrowIfNull(availableRooms);

        // Work with a copy so map generation does not mutate
        // the caller's collection.
        var shuffledRooms = availableRooms
            .Where(r => !ReferenceEquals(r, entrance))
            .Distinct<Room>(ReferenceEqualityComparer.Instance)
            .ToList();

        List<Room> allCandidates =
        [
            entrance,
            .. shuffledRooms
        ];

        // Procedural maps must begin with disconnected rooms.
        // MapFactory supplies cloned rooms for this purpose.
        if (allCandidates.Any(r =>
                r.North != null ||
                r.South != null ||
                r.East != null ||
                r.West != null))
        {
            throw new InvalidOperationException(
                "Procedural map generation requires disconnected rooms.");
        }

        Shuffle(shuffledRooms);

        var connectedRooms = new List<Room> { entrance };
        var frontier = new List<Room> { entrance };

        var plannedConnections = new List<PlannedConnection>();

        var roomCoordinates = new Dictionary<Room, (int x, int y)>
        {
            [entrance] = (0, 0)
        };

        var placedGrid = new Dictionary<(int x, int y), Room>
        {
            [(0, 0)] = entrance
        };

        var nextRoomIndex = 0;
        var targetCount =
            Math.Min(Math.Max(1, totalRoomsAllowed),
                allCandidates.Count); //in case less rooms available than maximum asked for

        var directions = Directions;

        // PHASE 1: Plan room placement.
        // No Room properties are modified here.
        while (connectedRooms.Count < targetCount && frontier.Count > 0 && nextRoomIndex < shuffledRooms.Count)
        {
            var frontierIndex = _randomProvider.Next(frontier.Count);
            var current = frontier[frontierIndex];

            frontier.RemoveAt(frontierIndex);

            var availableDirections = directions
                .Where(direction =>
                {
                    var (dx, dy) = GetDirectionOffset(direction);
                    var (x, y) = roomCoordinates[current];

                    return !placedGrid.ContainsKey((x + dx, y + dy));
                })
                .OrderBy(_ => _randomProvider.Next())
                .ToList();

            foreach (var direction in availableDirections)
            {
                if (nextRoomIndex >= shuffledRooms.Count ||
                    connectedRooms.Count >= targetCount)
                {
                    break;
                }

                var (dx, dy) = GetDirectionOffset(direction);
                var (x, y) = roomCoordinates[current];
                var newCoords = (x + dx, y + dy);

                if (placedGrid.ContainsKey(newCoords))
                    continue;

                var newRoom = shuffledRooms[nextRoomIndex++];

                plannedConnections.Add(
                    new PlannedConnection(current, newRoom, direction));

                connectedRooms.Add(newRoom);
                frontier.Add(newRoom);

                placedGrid[newCoords] = newRoom;
                roomCoordinates[newRoom] = newCoords;
            }
        }

        // PHASE 2: Plan optional connections between
        // neighboring rooms without modifying the graph.
        PlanNeighborConnections(placedGrid, plannedConnections);

        // PHASE 3: Validate and commit the entire map.
        CommitPlannedConnections(connectedRooms, plannedConnections);

        return connectedRooms;
    }

    public List<Room> CreateDungeonMap(int roomCount, Room entrance, List<Room> availableRooms)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(roomCount, 2);
        ArgumentNullException.ThrowIfNull(entrance);
        ArgumentNullException.ThrowIfNull(availableRooms);

        var availableRoomCount = availableRooms
            .Where(r => !ReferenceEquals(r, entrance))
            .Distinct<Room>(ReferenceEqualityComparer.Instance)
            .Count() + 1;

        if (availableRoomCount < roomCount)
            throw new InvalidOperationException(
                $"Insufficient rooms for dungeon generation. Required: {roomCount}, Available: {availableRoomCount}.");

        var rooms = CreateCampaignMap(roomCount, entrance, availableRooms);

        if (rooms.Count != roomCount)
            throw new InvalidOperationException(
                $"Dungeon map generation produced an incorrect number of rooms. Expected: {roomCount}, Actual: {rooms.Count}.");

        return rooms;
    }

    // Fisher-Yates shuffle helper method
    private void Shuffle<T>(List<T> list)
    {
        int n = list.Count;
        while (n > 1)
        {
            n--;
            int k = _randomProvider.Next(n + 1);
            (list[k], list[n]) = (list[n], list[k]);
        }
    }

    private void PlanNeighborConnections(
        Dictionary<(int x, int y), Room> placedGrid,
        List<PlannedConnection> plannedConnections)
    {
        // Track directional slots already reserved by planned links.
        var occupied = new HashSet<(Room Room, string Direction)>();

        foreach (var connection in plannedConnections)
        {
            occupied.Add((connection.From, connection.Direction));
            occupied.Add((
                connection.To,
                GetReverseDirection(connection.Direction)));
        }

        var candidates = new List<PlannedConnection>();

        foreach (var (position, room) in placedGrid)
        {
            // Checking only East and South prevents each
            // adjacent pair from appearing twice.
            foreach (var direction in new[] { East, South })
            {
                var (dx, dy) = GetDirectionOffset(direction);
                var neighborPosition =
                    (position.x + dx, position.y + dy);

                if (!placedGrid.TryGetValue(
                        neighborPosition, out var neighbor))
                {
                    continue;
                }

                var reverse = GetReverseDirection(direction);

                // Both directional slots must be available.
                if (occupied.Contains((room, direction)) ||
                    occupied.Contains((neighbor, reverse)))
                {
                    continue;
                }

                candidates.Add(
                    new PlannedConnection(room, neighbor, direction));
            }
        }

        if (candidates.Count == 0)
            return;

        // Preserve the original approximate 1-in-3 rule.
        var rawCount = candidates.Count / 3.0;

        var connectionCount = Math.Max(
            1,
            (int)Math.Round(
                rawCount + _randomProvider.NextDouble() - 0.5));

        connectionCount = Math.Min(connectionCount, candidates.Count);

        for (var i = 0; i < connectionCount; i++)
        {
            var index = _randomProvider.Next(candidates.Count);
            var connection = candidates[index];

            plannedConnections.Add(connection);

            occupied.Add((connection.From, connection.Direction));
            occupied.Add((
                connection.To,
                GetReverseDirection(connection.Direction)));

            candidates.RemoveAt(index);

            // A newly reserved slot could invalidate another candidate.
            candidates.RemoveAll(c =>
                occupied.Contains((c.From, c.Direction)) ||
                occupied.Contains((
                    c.To,
                    GetReverseDirection(c.Direction))));

            if (candidates.Count == 0)
                break;
        }
    }


    private void CommitPlannedConnections(
        List<Room> rooms,
        List<PlannedConnection> plannedConnections)
    {
        ValidatePlannedConnections(rooms, plannedConnections);

        try
        {
            foreach (var connection in plannedConnections)
            {
                LinkRooms(
                    connection.From,
                    connection.To,
                    connection.Direction);
            }
        }
        catch
        {
            ResetRoomConnections(rooms);
            throw;
        }
    }


    private void ValidatePlannedConnections(
        List<Room> rooms,
        List<PlannedConnection> plannedConnections)
    {
        var roomSet = rooms.ToHashSet<Room>(
            ReferenceEqualityComparer.Instance);

        var occupied = new HashSet<(Room Room, string Direction)>();

        foreach (var connection in plannedConnections)
        {
            if (!roomSet.Contains(connection.From) ||
                !roomSet.Contains(connection.To))
            {
                throw new InvalidOperationException(
                    "A planned connection references a room outside the map.");
            }

            ValidatePlannedConnection(connection, occupied);
        }

        if (rooms.Any(r =>
                r.North != null ||
                r.South != null ||
                r.East != null ||
                r.West != null))
        {
            throw new InvalidOperationException(
                "Cannot commit a map onto already connected rooms.");
        }
    }

    private void ValidatePlannedConnection(
        PlannedConnection connection,
        HashSet<(Room Room, string Direction)> occupied)
    {
        if (ReferenceEquals(connection.From, connection.To))
        {
            throw new InvalidOperationException(
                "A room cannot connect to itself.");
        }

        var reverse = GetReverseDirection(connection.Direction);

        if (string.IsNullOrEmpty(reverse))
        {
            throw new ArgumentException(
                $"Invalid planned direction: {connection.Direction}");
        }

        var fromSlot = (connection.From, connection.Direction);
        var toSlot = (connection.To, reverse);

        if (occupied.Contains(fromSlot) || occupied.Contains(toSlot))
        {
            throw new InvalidOperationException("Multiple connections occupy the same directional slot.");
        }

        occupied.Add(fromSlot);
        occupied.Add(toSlot);
    }

    private static void ResetRoomConnections(IEnumerable<Room> rooms)
    {
        foreach (var room in rooms)
        {
            room.North = null;
            room.South = null;
            room.East = null;
            room.West = null;
        }
    }

    public void UnlinkRoom(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);

        if (room.North != null &&
            ReferenceEquals(room.North.South, room))
        {
            room.North.South = null;
        }

        if (room.South != null &&
            ReferenceEquals(room.South.North, room))
        {
            room.South.North = null;
        }

        if (room.East != null &&
            ReferenceEquals(room.East.West, room))
        {
            room.East.West = null;
        }

        if (room.West != null &&
            ReferenceEquals(room.West.East, room))
        {
            room.West.East = null;
        }

        room.North = null;
        room.South = null;
        room.East = null;
        room.West = null;
    }

    public void UnlinkDirection(Room from, Room to, string direction)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        var reverseDirection = GetReverseDirection(direction);

        if (string.IsNullOrEmpty(reverseDirection))
        {
            throw new ArgumentException(
                $"Invalid direction: {direction}",
                nameof(direction));
        }

        // Both sides must reference each other.
        if (!ReferenceEquals(GetNeighbor(from, direction), to) ||
            !ReferenceEquals(GetNeighbor(to, reverseDirection), from))
        {
            throw new InvalidOperationException(
                "The specified rooms are not connected in that direction.");
        }

        switch (direction)
        {
            case North:
                from.North = null;
                to.South = null;
                break;

            case South:
                from.South = null;
                to.North = null;
                break;

            case East:
                from.East = null;
                to.West = null;
                break;

            case West:
                from.West = null;
                to.East = null;
                break;
        }
    }

    public void LinkRooms(Room from, Room to, string direction)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        if (ReferenceEquals(from, to))
            throw new InvalidOperationException(
                "A room cannot be connected to itself.");

        var reverseDirection = GetReverseDirection(direction);

        if (string.IsNullOrEmpty(reverseDirection))
            throw new ArgumentException(
                $"Invalid direction: {direction}",
                nameof(direction));

        // Validate both sides before modifying either room.
        var existingFrom = GetNeighbor(from, direction);
        var existingTo = GetNeighbor(to, reverseDirection);

        if (existingFrom != null &&
            !ReferenceEquals(existingFrom, to))
        {
            throw new InvalidOperationException(
                $"The {direction} connection from {from.Name} is already occupied.");
        }

        if (existingTo != null &&
            !ReferenceEquals(existingTo, from))
        {
            throw new InvalidOperationException(
                $"The {reverseDirection} connection from {to.Name} is already occupied.");
        }

        // Valid new connections and existing reciprocal links are permitted.
        switch (direction)
        {
            case North:
                from.North = to;
                to.South = from;
                break;

            case South:
                from.South = to;
                to.North = from;
                break;

            case East:
                from.East = to;
                to.West = from;
                break;

            case West:
                from.West = to;
                to.East = from;
                break;
        }
    }

    public List<string> GetAvailableDirectionsForRoom(Room room, List<Room> connectedRooms)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(connectedRooms);

        if (connectedRooms.Count == 0)
            return [];

        // Invalid map structures should propagate their exceptions.
        var grid = GetRoomGrid(connectedRooms[0]);

        // A room not reachable from the entrance is not eligible.
        var roomPosition = grid.FirstOrDefault(kvp =>
            ReferenceEquals(kvp.Value, room));

        if (roomPosition.Value == null)
            return [];

        var (x, y) = roomPosition.Key;

        return Directions
            .Where(direction =>
            {
                if (GetNeighbor(room, direction) != null)
                    return false;

                if (HasReverseConflict(room, direction, connectedRooms))
                    return false;

                var (dx, dy) = GetDirectionOffset(direction);

                return !grid.ContainsKey((x + dx, y + dy));
            })
            .ToList();
    }

    public Dictionary<(int x, int y), Room> GetRoomGrid(Room rootRoom)
    {
        ArgumentNullException.ThrowIfNull(rootRoom);

        var grid = new Dictionary<(int x, int y), Room>();

        var coordinates = new Dictionary<Room, (int x, int y)>(
            ReferenceEqualityComparer.Instance);

        var queue = new Queue<RoomPosition>();

        coordinates[rootRoom] = (0, 0);
        queue.Enqueue(new RoomPosition(rootRoom, 0, 0));

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var position = (current.X, current.Y);

            if (grid.TryGetValue(position, out var existingRoom) &&
                !ReferenceEquals(existingRoom, current.Room))
            {
                throw new InvalidOperationException(
                    "Multiple rooms occupy the same grid coordinates.");
            }

            grid[position] = current.Room;

            foreach (var direction in Directions)
            {
                QueueNeighbor(
                    current,
                    direction,
                    coordinates,
                    queue);
            }
        }

        return grid;
    }

    private void QueueNeighbor(
        RoomPosition current,
        string direction,
        Dictionary<Room, (int x, int y)> coordinates,
        Queue<RoomPosition> queue)
    {
        var neighbor = GetNeighbor(current.Room, direction);

        if (neighbor == null)
            return;

        var reverseDirection = GetReverseDirection(direction);

        if (!ReferenceEquals(
                GetNeighbor(neighbor, reverseDirection),
                current.Room))
        {
            throw new InvalidOperationException(
                "The map contains a non-reciprocal room connection.");
        }

        var (dx, dy) = GetDirectionOffset(direction);

        var neighborCoords = (
            current.X + dx,
            current.Y + dy);

        if (coordinates.TryGetValue(neighbor, out var existingCoords))
        {
            if (existingCoords != neighborCoords)
            {
                throw new InvalidOperationException(
                    "A room has conflicting grid coordinates.");
            }

            return;
        }

        coordinates[neighbor] = neighborCoords;

        queue.Enqueue(new RoomPosition(
            neighbor,
            neighborCoords.Item1,
            neighborCoords.Item2));
    }

    public (int x, int y) FindRoomCoordinates(Room room, Dictionary<(int x, int y), Room> grid)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(grid);

        var match = grid.FirstOrDefault(kvp => ReferenceEquals(kvp.Value, room));

        if (match.Value == null)
        {
            throw new InvalidOperationException(
                "Room not found in grid.");
        }

        return match.Key;
    }

    public (int dx, int dy) GetDirectionOffset(string direction)
    {
        return direction switch
        {
            North => (0, -1),
            South => (0, 1),
            East => (1, 0),
            West => (-1, 0),
            _ => (0, 0)
        };
    }

    public bool HasReverseConflict(Room baseRoom, string direction, List<Room> rooms)
    {
        ArgumentNullException.ThrowIfNull(baseRoom);
        ArgumentNullException.ThrowIfNull(direction);
        ArgumentNullException.ThrowIfNull(rooms);

        return rooms.Any(r => direction switch
        {
            North => r.South == baseRoom,
            South => r.North == baseRoom,
            East => r.West == baseRoom,
            West => r.East == baseRoom,
            _ => false
        });
    }

    public Room? GetNeighbor(Room room, string direction)
    {
        return direction switch
        {
            North => room.North,
            South => room.South,
            East => room.East,
            West => room.West,
            _ => null
        };
    }

    public string GetReverseDirection(string direction)
    {
        return direction switch
        {
            North => South,
            South => North,
            East => West,
            West => East,
            _ => ""
        };
    }

    public Dictionary<Room, List<string>> GetAvailableDirections2(List<Room> rooms, Room? editingRoom = null)
    {
        ArgumentNullException.ThrowIfNull(rooms);

        var availableRooms = new Dictionary<Room, List<string>>();

        foreach (var room in rooms.Where(r => !ReferenceEquals(r, editingRoom)))
        {
            var availableDirections = GetAvailableDirectionsForRoom(room, rooms);

            if (availableDirections.Count > 0)
                availableRooms.Add(room, availableDirections);
        }

        return availableRooms;
    }

    public List<Room> FindRoomsDisconnectedByMove(Room entrance, Room roomToMove, Room newParent, string direction,
        List<Room> rooms)
    {
        ValidateRoomMove(entrance, roomToMove, newParent, direction, rooms);

        // New: validate the proposed location.
        ValidateMovePlacement(entrance, roomToMove, newParent, direction);

        var reachableBefore = GetReachableRooms(entrance);
        var reachableAfter = GetReachableRoomsAfterMove(entrance, roomToMove, newParent);

        return rooms
            .Where(room => reachableBefore.Contains(room) && !reachableAfter.Contains(room))
            .ToList();
    }

    private void ValidateRoomMove(Room entrance, Room roomToMove, Room newParent, string direction, List<Room> rooms)
    {
        ArgumentNullException.ThrowIfNull(entrance);
        ArgumentNullException.ThrowIfNull(roomToMove);
        ArgumentNullException.ThrowIfNull(newParent);
        ArgumentNullException.ThrowIfNull(rooms);

        if (!Directions.Contains(direction))
        {
            throw new ArgumentException("Invalid direction.", nameof(direction));
        }

        if (ReferenceEquals(roomToMove, entrance))
        {
            throw new ArgumentException("The entrance cannot be moved.", nameof(roomToMove));
        }

        if (ReferenceEquals(roomToMove, newParent))
        {
            throw new InvalidOperationException("A room cannot be moved next to itself.");
        }

        if (!rooms.Contains(entrance, ReferenceEqualityComparer.Instance) ||
            !rooms.Contains(roomToMove, ReferenceEqualityComparer.Instance) ||
            !rooms.Contains(newParent, ReferenceEqualityComparer.Instance))
        {
            throw new ArgumentException("All rooms must belong to the supplied room collection.");
        }

        var existingConnection = GetNeighbor(newParent, direction);

        if (existingConnection != null && !ReferenceEquals(existingConnection, roomToMove))
        {
            throw new InvalidOperationException("The selected direction is already occupied.");
        }
    }

    private HashSet<Room> GetReachableRoomsAfterMove(Room entrance, Room roomToMove, Room newParent)
    {
        var visited = new HashSet<Room>(ReferenceEqualityComparer.Instance);

        var queue = new Queue<Room>();
        queue.Enqueue(entrance);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            if (!visited.Add(current))
                continue;

            foreach (var neighbor in GetNeighborsAfterMove(current, roomToMove, newParent))
            {
                queue.Enqueue(neighbor);
            }
        }

        return visited;
    }

    private IEnumerable<Room> GetNeighborsAfterMove(Room current, Room roomToMove, Room newParent)
    {
        // All original connections on the moved room disappear.
        if (ReferenceEquals(current, roomToMove))
        {
            yield return newParent;
            yield break;
        }

        // Other rooms lose their old connection to the moved room.
        foreach (var direction in Directions)
        {
            var neighbor = GetNeighbor(current, direction);

            if (neighbor != null && !ReferenceEquals(neighbor, roomToMove))
            {
                yield return neighbor;
            }
        }

        // The new connection is established in both directions.
        if (ReferenceEquals(current, newParent))
        {
            yield return roomToMove;
        }
    }

    public Dictionary<(Room From, string Direction), Room> FindUnlinkedNeighbors(List<Room> rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);

        var allowedRooms = rooms.ToHashSet<Room>(ReferenceEqualityComparer.Instance);

        var entrance = rooms.First(r => r.Name == "Entrance");
        var grid = GetRoomGrid(entrance);

        var unlinkedNeighbors = new Dictionary<(Room From, string Direction), Room>();

        foreach (var (position, room) in grid)
        {
            if (!allowedRooms.Contains(room))
                continue;

            foreach (var direction in Directions.Where(d => GetNeighbor(room, d) == null))
            {
                AddUnlinkedNeighbor(room, position, direction, grid, allowedRooms, unlinkedNeighbors);
            }
        }

        return unlinkedNeighbors;
    }

    private void AddUnlinkedNeighbor(
        Room room, (int x, int y) position, string direction,
        Dictionary<(int x, int y), Room> grid, HashSet<Room> allowedRooms,
        Dictionary<(Room From, string Direction), Room> unlinkedNeighbors)
    {
        var (dx, dy) = GetDirectionOffset(direction);

        var targetCoords = (
            position.x + dx,
            position.y + dy);

        if (!grid.TryGetValue(targetCoords, out var neighbor))
            return;

        if (!allowedRooms.Contains(neighbor))
            return;

        var reverseDirection = GetReverseDirection(direction);

        if (GetNeighbor(neighbor, reverseDirection) != null)
            return;

        // Avoid recording both directions of the same missing link.
        if (unlinkedNeighbors.ContainsKey((neighbor, reverseDirection)))
            return;

        unlinkedNeighbors[(room, direction)] = neighbor;
    }

    //Find All Rooms That Are Connected to the Entrance
    private static HashSet<Room> GetReachableRooms(Room entrance)
    {
        var visited = new HashSet<Room>();
        var queue = new Queue<Room>();

        queue.Enqueue(entrance);

        while (queue.Count > 0)
        {
            var room = queue.Dequeue();

            if (!visited.Add(room))
                continue;

            if (room.North != null) queue.Enqueue(room.North);
            if (room.South != null) queue.Enqueue(room.South);
            if (room.East != null) queue.Enqueue(room.East);
            if (room.West != null) queue.Enqueue(room.West);
        }

        return visited;
    }

    //Find All Rooms That Aren't Connected to the root room
    public List<Room> FindUnconnectedRooms(Room rootRoom, List<Room> rooms)
    {
        ArgumentNullException.ThrowIfNull(rootRoom);
        ArgumentNullException.ThrowIfNull(rooms);

        var reachableRooms = GetReachableRooms(rootRoom);

        return rooms
            .Where(room => !reachableRooms.Contains(room))
            .ToList();
    }

    //Find all rooms that aren't connected to the entrance and remove any connections they might still have
    public List<Room> CheckForDisconnectedRooms(List<Room> rooms)
    {
        ArgumentNullException.ThrowIfNull(rooms);

        var entrance = rooms.First(r => r.Name == "Entrance");

        var disconnectedRooms = FindUnconnectedRooms(entrance, rooms);

        foreach (var room in disconnectedRooms)
        {
            UnlinkRoom(room);
        }

        return disconnectedRooms;
    }

    private void ValidateMovePlacement(
        Room entrance,
        Room roomToMove,
        Room newParent,
        string direction)
    {
        // Build a grid with the moved room temporarily excluded.
        // No real room connections are modified.
        var grid = new Dictionary<(int x, int y), Room>();

        var coordinates = new Dictionary<Room, (int x, int y)>(
            ReferenceEqualityComparer.Instance);

        var queue = new Queue<RoomPosition>();

        coordinates[entrance] = (0, 0);
        queue.Enqueue(new RoomPosition(entrance, 0, 0));

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var position = (current.X, current.Y);

            if (grid.TryGetValue(position, out var occupant) &&
                !ReferenceEquals(occupant, current.Room))
            {
                throw new InvalidOperationException(
                    "The map contains overlapping rooms.");
            }

            grid[position] = current.Room;

            foreach (var currentDirection in Directions)
            {
                var neighbor = GetNeighbor(
                    current.Room, currentDirection);

                // Simulate UnlinkRoom(roomToMove).
                if (neighbor == null ||
                    ReferenceEquals(neighbor, roomToMove))
                {
                    continue;
                }

                var reverse = GetReverseDirection(currentDirection);

                if (!ReferenceEquals(
                        GetNeighbor(neighbor, reverse),
                        current.Room))
                {
                    throw new InvalidOperationException(
                        "The map contains a non-reciprocal connection.");
                }

                var (dx, dy) =
                    GetDirectionOffset(currentDirection);

                var neighborPosition = (
                    current.X + dx,
                    current.Y + dy);

                if (coordinates.TryGetValue(
                        neighbor, out var existingPosition))
                {
                    if (existingPosition != neighborPosition)
                    {
                        throw new InvalidOperationException(
                            "The map contains conflicting room coordinates.");
                    }

                    continue;
                }

                coordinates[neighbor] = neighborPosition;

                queue.Enqueue(new RoomPosition(
                    neighbor,
                    neighborPosition.Item1,
                    neighborPosition.Item2));
            }
        }

        if (!coordinates.TryGetValue(
                newParent, out var parentPosition))
        {
            throw new InvalidOperationException(
                "The new parent must remain reachable from the entrance.");
        }

        var (offsetX, offsetY) = GetDirectionOffset(direction);

        var targetPosition = (
            parentPosition.x + offsetX,
            parentPosition.y + offsetY);

        if (coordinates.Any(entry =>
                entry.Value == targetPosition))
        {
            throw new InvalidOperationException(
                "The proposed room position is already occupied.");
        }
    }

    public Room? GetRandomFurthestSingleLinkedRoomFromEntrance(List<Room> allRooms)
    {
        return SelectRandomFurthestRoom(allRooms, room => room.GetConnections().Count == 1);
    }

    public Room SelectRandomRoomFurthestFromEntrance(List<Room> allRooms)
    {
        return SelectRandomFurthestRoom(allRooms, _ => true)
               ?? throw new InvalidOperationException("No reachable non-entrance rooms are available.");
    }

    private Room? SelectRandomFurthestRoom(List<Room> allRooms, Func<Room, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(allRooms);
        ArgumentNullException.ThrowIfNull(predicate);

        var entrance = allRooms.Single(r =>
            string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase));
        var distances = GetRoomDistancesFromEntrance(entrance);

        var candidates = allRooms
            .Where(room => !ReferenceEquals(room, entrance))
            .Where(distances.ContainsKey)
            .Where(predicate)
            .Distinct<Room>(ReferenceEqualityComparer.Instance)
            .ToList();

        if (candidates.Count == 0)
            return null;

        var maxDistance = candidates.Max(room => distances[room]);
        var furthestCandidates = candidates.Where(room => distances[room] == maxDistance).ToList();

        return furthestCandidates[_randomProvider.Next(furthestCandidates.Count)];
    }

    private Dictionary<Room, int> GetRoomDistancesFromEntrance(Room entrance)
    {
        ArgumentNullException.ThrowIfNull(entrance);

        var distances = new Dictionary<Room, int>(ReferenceEqualityComparer.Instance)
        {
            [entrance] = 0
        };

        var queue = new Queue<Room>();
        queue.Enqueue(entrance);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            foreach (var direction in Directions)
            {
                var neighbor = GetNeighbor(current, direction);

                if (neighbor == null || distances.ContainsKey(neighbor))
                    continue;

                distances[neighbor] = distances[current] + 1;
                queue.Enqueue(neighbor);
            }
        }

        return distances;
    }
}