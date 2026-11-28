using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGameEntities.Models.Entities;
using ConsoleGame.Managers.Interfaces;

namespace ConsoleGame.Helpers.CrudHelpers;

public class RoomConnectionManagement(
    IInputManager inputManager,
    IOutputManager outputManager,
    IRoomDao roomDao,
    IMapHelper mapHelper)
{
    private readonly IInputManager _inputManager = inputManager;
    private readonly IOutputManager _outputManager = outputManager;
    private readonly IRoomDao _roomDao = roomDao;
    private readonly IMapHelper _mapHelper = mapHelper;

    private sealed record NeighborLinkChoice(Room From, Room To, string Direction);

    public void Menu()
    {
        _outputManager.Clear();
        while (true)
        {
            _outputManager.WriteLine("Room Connection Management Menu", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Change Room Location"
                                     + "\n2. Connect Room to Entrance"
                                     + "\n3. Add Connection Between Unlinked Neighbors"
                                     + "\n4. Remove Connections"
                                     + "\n5. Return to Room Menu");

            var choice = _inputManager.ReadMenuKey(5);

            switch (choice)
            {
                case 1:
                    ChangeRoomPlacement();
                    break;
                case 2:
                    ChangeRoomPlacement(true);
                    break;
                case 3:
                    LinkNeighbors();
                    break;
                case 4:
                    RemoveConnections();
                    break;
                case 5:
                    _outputManager.Clear();
                    return;
                default:
                    _outputManager.WriteLine("\nInvalid choice. Please try again.\n");
                    break;
            }
        }
    }

    private void ChangeRoomPlacement(bool disconnect = false)
    {
        int connections = disconnect ? 0 : 4;
        do
        {
            List<Room> rooms = _roomDao.GetAllRoomsMaxConnections(connections);

            if (rooms.Count == 0)
            {
                _outputManager.WriteLine("\nNo rooms available!\n", ConsoleColor.Red);
                return;
            }

            var room = _inputManager.Selector(
                rooms,
                r => r.Name,
                "Select the room you wish to change the placement of: ",
                colorSelector: r => r.Id == 1 ? ConsoleColor.Red : ConsoleColor.White);

            if (room == null)
            {
                _outputManager.WriteLine("\nRoom placement cancelled. Returning to menu.", ConsoleColor.Red);
                break;
            }

            MoveRoom(room);
        } while (_inputManager.LoopAgain("move"));

        _outputManager.WriteLine();
    }

    private void MoveRoom(Room roomToMove)
    {
        if (roomToMove.Id == 1)
        {
            _outputManager.WriteLine(
                "\nThe entrance cannot be moved.\n",
                ConsoleColor.Red);
            return;
        }

        var availableRooms = _mapHelper.GetAvailableDirections2(_roomDao.GetAllRooms(), roomToMove);

        if (availableRooms.Count == 0)
        {
            _outputManager.WriteLine("\nNo valid rooms to place this room next to.\n", ConsoleColor.Red);
            return;
        }

        var roomToAddOnto = _inputManager.Selector(
            availableRooms.Keys.ToList(),
            r => $"{r.Name} [{string.Join(", ", availableRooms[r])}]",
            "Select the room you wish to add this room to: ",
            colorSelector: _ => ConsoleColor.White);

        if (roomToAddOnto == null)
        {
            _outputManager.WriteLine("\nRoom placement cancelled. Returning to menu.", ConsoleColor.Red);
            return;
        }

        var directions = availableRooms[roomToAddOnto];

        _outputManager.WriteLine(
            $"\nYou selected {roomToAddOnto.Name}. Available directions: {string.Join(", ", directions)}",
            ConsoleColor.Green);

        var directionToAddOnto = directions.Count == 1
            ? directions[0]
            : _inputManager.Selector(directions, d => d, "Select the direction to add onto");

        if (directionToAddOnto == null)
        {
            _outputManager.WriteLine("\nRoom placement cancelled. Returning to menu.", ConsoleColor.Red);
            return;
        }

        var rooms = _roomDao.GetAllRooms();
        var entrance = rooms.First(r => r.Id == 1);

        var disconnectedRooms = _mapHelper.FindRoomsDisconnectedByMove(
            entrance, roomToMove, roomToAddOnto, directionToAddOnto, rooms);

        if (disconnectedRooms.Count > 0)
        {
            _outputManager.WriteLine(
                "\nWARNING: Moving this room will disconnect the following rooms from the entrance:",
                ConsoleColor.Yellow);

            foreach (var disconnectedRoom in disconnectedRooms)
            {
                _outputManager.WriteLine($"- {disconnectedRoom.Name}", ConsoleColor.Yellow);
            }

            _outputManager.WriteLine(
                "\nTheir existing connections will be preserved.",
                ConsoleColor.Yellow);
        }

        string confirm = _inputManager.ReadString(
            $"\nAre you sure you want to move {roomToMove.Name} to the {directionToAddOnto} of {roomToAddOnto.Name}? (y/n): ",
            ["y", "n"]);

        if (confirm == "n")
        {
            _outputManager.WriteLine("\nRoom change placement cancelled.\n", ConsoleColor.Red);
            return;
        }

        // Capture old neighbors so their changed connections are persisted.
        var affectedRooms = new[]
            {
                roomToMove.North,
                roomToMove.South,
                roomToMove.East,
                roomToMove.West,
                roomToMove,
                roomToAddOnto
            }
            .Where(r => r != null)
            .Cast<Room>()
            .Distinct()
            .ToList();

        // Perform the move.
        _mapHelper.UnlinkRoom(roomToMove);
        _mapHelper.LinkRooms(roomToAddOnto, roomToMove, directionToAddOnto);

        // Persist all rooms whose connections may have changed.
        _roomDao.UpdateAllRooms(affectedRooms);

        _outputManager.WriteLine(
            $"\n{roomToMove.Name} successfully moved!\n",
            ConsoleColor.Green);
    }


    private void LinkNeighbors()
    {
        do
        {
            var unlinkedNeighbors = _mapHelper.FindUnlinkedNeighbors(
                _roomDao.GetAllRooms());

            _outputManager.WriteLine();

            if (unlinkedNeighbors.Count == 0)
            {
                _outputManager.WriteLine(
                    "\nNo unlinked neighbors found.",
                    ConsoleColor.Yellow);
                break;
            }

            // Convert the strongly typed dictionary into selectable options.
            var choices = unlinkedNeighbors
                .Select(entry => new NeighborLinkChoice(
                    entry.Key.From,
                    entry.Value,
                    entry.Key.Direction))
                .ToList();

            var selected = _inputManager.Selector(
                choices,
                choice =>
                    $"{choice.To.Name} is {choice.Direction} of {choice.From.Name}",
                "Select the rooms you wish to link");

            if (selected == null)
            {
                _outputManager.WriteLine(
                    "\nLinking cancelled.",
                    ConsoleColor.Red);
                break;
            }

            var from = selected.From;
            var to = selected.To;
            var direction = selected.Direction;

            var confirm = _inputManager.ReadString(
                $"\nConfirm linking {to.Name} to the {direction} of {from.Name} (y/n): ",
                ["y", "n"]);

            if (!string.Equals(
                    confirm, "y", StringComparison.OrdinalIgnoreCase))
            {
                _outputManager.WriteLine(
                    "\nLinking cancelled.",
                    ConsoleColor.Red);
                break;
            }

            // LinkRooms validates both directional slots
            // before changing either room.
            _mapHelper.LinkRooms(from, to, direction);

            // Persist both sides of the connection.
            _roomDao.UpdateAllRooms([from, to]);

            _outputManager.WriteLine(
                $"\n{from.Name} and {to.Name} have been successfully linked!\n",
                ConsoleColor.Green);
        } while (_inputManager.LoopAgain("link"));

        _outputManager.WriteLine();
    }


    private void RemoveConnections()
    {
        do
        {
            var rooms = _roomDao.GetAllRoomsMaxConnections(0);
            if (rooms.Count == 0)
            {
                _outputManager.WriteLine("\nNo rooms available with all connections intact.", ConsoleColor.Yellow);
                break;
            }

            var baseRoom = _inputManager.Selector(
                rooms,
                r => r.Name,
                "Select the room you wish to remove a connection from: ",
                colorSelector: _ => ConsoleColor.White);

            if (baseRoom == null)
            {
                _outputManager.WriteLine("\nConnection Removal Cancelled.", ConsoleColor.Red);
                continue;
            }

            var directions = new Dictionary<string, Room>();
            if (baseRoom.North != null) directions.Add("North", baseRoom.North);
            if (baseRoom.South != null) directions.Add("South", baseRoom.South);
            if (baseRoom.East != null) directions.Add("East", baseRoom.East);
            if (baseRoom.West != null) directions.Add("West", baseRoom.West);

            if (directions.Count == 0)
            {
                _outputManager.WriteLine($"\n{baseRoom.Name} has no connections to remove.", ConsoleColor.Yellow);
                continue;
            }

            var direction = _inputManager.Selector(
                directions.Keys.ToList(),
                r => $"{r} - {directions[r].Name}",
                "Select the room you wish to remove a connection to: ",
                colorSelector: _ => ConsoleColor.White);

            if (direction == null)
            {
                _outputManager.WriteLine("\nConnection Removal Cancelled.", ConsoleColor.Red);
                continue;
            }

            var connectionToRemove = directions[direction];

            var confirm = _inputManager.ReadString(
                    $"\nConfirm removal of link between {baseRoom.Name} and {connectionToRemove.Name} (y/n): ",
                    ["y", "n"])
                .ToLowerInvariant();

            if (confirm == "n")
            {
                _outputManager.WriteLine("\nConnection Removal Cancelled.", ConsoleColor.Red);
                continue;
            }

            _mapHelper.UnlinkDirection(baseRoom, connectionToRemove, direction);
            _roomDao.UpdateRoom(baseRoom);
            _roomDao.UpdateRoom(connectionToRemove);

            _outputManager.Clear();

            var disconnectedRooms = _mapHelper.CheckForDisconnectedRooms(_roomDao.GetAllRooms());
            if (disconnectedRooms.Count > 0)
            {
                _outputManager.WriteLine($"{disconnectedRooms.Count} do not have a path to the entrance.",
                    ConsoleColor.DarkYellow);
                _roomDao.UpdateAllRooms(disconnectedRooms);
            }

            _outputManager.WriteLine(
                $"\n{baseRoom.Name} and {connectionToRemove.Name} have been successfully disconnected!\n",
                ConsoleColor.Green);
        } while (_inputManager.LoopAgain("disconnect"));

        _outputManager.WriteLine();
    }
}