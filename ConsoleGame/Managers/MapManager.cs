using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;

namespace ConsoleGame.Managers;

public class MapManager(IOutputManager outputManager, IInputManager inputManager) : IMapManager
{
    private const int RoomNameLength = 5;
    private const int CellWidth = 8;

    // An odd-sized grid provides equal visibility in every direction.
    private const int GridRows = 9;
    private const int GridCols = 9;

    private const int CenterRow = GridRows / 2;
    private const int CenterCol = GridCols / 2;

    private const string NavigationControls = "Arrow keys to browse. Press 0 or Esc to return.";

    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));

    private Room? _currentRoom;

    public void UpdateCurrentRoom(Room currentRoom)
    {
        ArgumentNullException.ThrowIfNull(currentRoom);

        _currentRoom = currentRoom;
    }

    public void DisplayMap()
    {
        if (_currentRoom == null)
        {
            _outputManager.WriteLine("No current room is available to display.", ConsoleColor.Yellow);
            _outputManager.Display();
            return;
        }

        RenderMap(_currentRoom);
        _outputManager.Display();
    }

    private void RenderMap(Room focusRoom, bool browsing = false)
    {
        var roomGrid = new Room?[GridRows, GridCols];
        var connectionGrid = new string?[GridRows, GridCols];

        var positions = PlaceRooms(focusRoom, roomGrid);

        PlaceConnections(positions, connectionGrid);

        // Determine the smallest display area containing all visible rooms.
        var minRow = positions.Values.Min(position => position.Row);
        var maxRow = positions.Values.Max(position => position.Row);
        var minCol = positions.Values.Min(position => position.Col);
        var maxCol = positions.Values.Max(position => position.Col);

        _outputManager.WriteLine();

        for (var row = minRow; row <= maxRow; row++)
        {
            for (var col = minCol; col <= maxCol; col++)
            {
                var room = roomGrid[row, col];

                if (room != null)
                {
                    // Room identity, not its displayed name, determines highlighting.
                    var isCurrentRoom = ReferenceEquals(room, focusRoom);
                    var label = FormatRoom(room, isCurrentRoom);

                    _outputManager.Write(label, isCurrentRoom ? ConsoleColor.Green : ConsoleColor.White);
                }
                else
                {
                    var connection = connectionGrid[row, col] ?? string.Empty;

                    _outputManager.Write(connection.PadRight(CellWidth));
                }
            }

            _outputManager.WriteLine();
        }

        _outputManager.WriteLine();

        var legend = browsing ? "Viewed room" : "Current room";
        var visibleName = GetVisibleRoomName(focusRoom);

        _outputManager.WriteLine($"* {legend}: {visibleName}", ConsoleColor.Green);
    }

    private static Dictionary<Room, (int Row, int Col)> PlaceRooms(Room focusRoom, Room?[,] roomGrid)
    {
        var positions = new Dictionary<Room, (int Row, int Col)>(ReferenceEqualityComparer.Instance);
        var pending = new Queue<Room>();

        positions.Add(focusRoom, (CenterRow, CenterCol));
        roomGrid[CenterRow, CenterCol] = focusRoom;

        pending.Enqueue(focusRoom);

        while (pending.TryDequeue(out var room))
        {
            var position = positions[room];

            foreach (var (neighbor, rowOffset, colOffset) in GetNeighbors(room))
            {
                if (neighbor == null || positions.ContainsKey(neighbor))
                    continue;

                var row = position.Row + rowOffset;
                var col = position.Col + colOffset;

                if (!IsInsideGrid(row, col))
                    continue;

                // Do not overwrite a room occupying the same display position.
                if (roomGrid[row, col] != null)
                    continue;

                roomGrid[row, col] = neighbor;
                positions.Add(neighbor, (row, col));

                pending.Enqueue(neighbor);
            }
        }

        return positions;
    }

    private static void PlaceConnections(
        Dictionary<Room, (int Row, int Col)> positions, string?[,] connectionGrid)
    {
        foreach (var (room, position) in positions)
        {
            foreach (var (neighbor, rowOffset, colOffset) in GetNeighbors(room))
            {
                if (neighbor == null || !positions.TryGetValue(neighbor, out var neighborPosition))
                    continue;

                var expectedPosition = (
                    Row: position.Row + rowOffset,
                    Col: position.Col + colOffset);

                // Draw only connections between rooms displayed at compatible positions.
                if (neighborPosition != expectedPosition)
                    continue;

                var connectionRow = position.Row + rowOffset / 2;
                var connectionCol = position.Col + colOffset / 2;

                connectionGrid[connectionRow, connectionCol] = rowOffset != 0
                    ? "   |    "
                    : "  ----  ";
            }
        }
    }

    private static IEnumerable<(Room? Neighbor, int RowOffset, int ColOffset)> GetNeighbors(Room room)
    {
        yield return (room.North, -2, 0);
        yield return (room.South, 2, 0);
        yield return (room.East, 0, 2);
        yield return (room.West, 0, -2);
    }

    private static bool IsInsideGrid(int row, int col)
    {
        return row >= 0 && row < GridRows &&
               col >= 0 && col < GridCols;
    }

    private static string GetRoomName(Room room)
    {
        return string.IsNullOrWhiteSpace(room.Name)
            ? "(unnamed room)"
            : room.Name;
    }

    private static string FormatRoom(Room room, bool isCurrentRoom)
    {
        var name = GetVisibleRoomName(room);

        var abbreviatedName = name.Length > RoomNameLength
            ? name[..RoomNameLength]
            : name.PadRight(RoomNameLength);

        return $"[{abbreviatedName}]{(isCurrentRoom ? "*" : " ")}";
    }

    public void TraverseMap(Room currentRoom)
    {
        ArgumentNullException.ThrowIfNull(currentRoom);

        // Map browsing uses an independent cursor.
        // It must not modify the gameplay map's current room.
        var viewedRoom = currentRoom;

        DisplayBrowseMap(viewedRoom);

        while (true)
        {
            var key = _inputManager.ReadKey();

            if (key.Key == ConsoleKey.Escape || key.KeyChar == '0')
            {
                _outputManager.Clear();
                return;
            }

            (Room? Destination, string? Direction) movement = key.Key switch
            {
                ConsoleKey.UpArrow => (viewedRoom.North, "North"),
                ConsoleKey.DownArrow => (viewedRoom.South, "South"),
                ConsoleKey.LeftArrow => (viewedRoom.West, "West"),
                ConsoleKey.RightArrow => (viewedRoom.East, "East"),
                _ => (null, null)
            };

            if (movement.Direction == null)
            {
                _outputManager.WriteLine($"Invalid map navigation input. {NavigationControls}", ConsoleColor.Yellow);
                _outputManager.Display();
                continue;
            }

            if (movement.Destination == null)
            {
                _outputManager.WriteLine($"No room to the {movement.Direction}.", ConsoleColor.Yellow);
                _outputManager.Display();
                continue;
            }

            viewedRoom = movement.Destination;

            DisplayBrowseMap(viewedRoom);
        }
    }

    private void DisplayBrowseMap(Room viewedRoom)
    {
        _outputManager.Clear();

        RenderMap(viewedRoom, browsing: true);

        _outputManager.WriteLine($"\n{NavigationControls}", ConsoleColor.Cyan);
        _outputManager.Display();
    }
    
    private static string GetVisibleRoomName(Room room)
    {
        return room.Visited() ? GetRoomName(room) : "?";
    }
}