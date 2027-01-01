using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.Helpers.CrudHelpers;

public class RoomConnectionManagement(IInputManager inputManager, IOutputManager outputManager, IRoomDao roomDao, IMapHelper mapHelper)
{
    private readonly IInputManager _inputManager = inputManager ?? throw new ArgumentNullException(nameof(inputManager));
    private readonly IOutputManager _outputManager = outputManager ?? throw new ArgumentNullException(nameof(outputManager));
    private readonly IRoomDao _roomDao = roomDao ?? throw new ArgumentNullException(nameof(roomDao));
    private readonly IMapHelper _mapHelper = mapHelper ?? throw new ArgumentNullException(nameof(mapHelper));

    public void Menu()
    {
        _outputManager.Clear();

        while (true)
        {
            _outputManager.WriteLine("\n=== Room Connection Management ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Move Room\n2. Reconnect Unreachable Room\n3. Link Adjacent Rooms\n4. Remove Connection\n0. Back");

            switch (_inputManager.ReadMenuChoice(4, allowBack: true))
            {
                case 1: Run("Room movement", () => MoveRoom(false)); break;
                case 2: Run("Room reconnection", () => MoveRoom(true)); break;
                case 3: Run("Room linking", LinkNeighbors); break;
                case 4: Run("Connection removal", RemoveConnection); break;
                case 0: _outputManager.Clear(); return;
            }
        }
    }

    private void MoveRoom(bool unreachableOnly)
    {
        _outputManager.WriteLine("The Entrance (ID: 1) cannot be moved.", ConsoleColor.Yellow);
        var rooms = _roomDao.GetRoomsForAdministration();
        var entrance = RoomAdministrationRules.Entrance(rooms);
        RoomAdministrationRules.ValidateReciprocalGraph(_mapHelper, rooms);

        var unreachable = _mapHelper.FindUnconnectedRooms(entrance, rooms).ToHashSet();
        var candidates = rooms.Where(r => !RoomAdministrationRules.IsEntrance(r) &&
            (unreachableOnly ? unreachable.Contains(r) : !unreachable.Contains(r))).ToList();

        if (candidates.Count == 0)
        {
            _outputManager.WriteLine("No eligible rooms to move.", ConsoleColor.Yellow);
            return;
        }

        var room = _inputManager.Selector(candidates, RoomAdministrationRules.Label, "Select room to move");
        if (room == null) { Cancel(); return; }
        if (RoomAdministrationRules.IsEntrance(room))
            throw new InvalidOperationException("The entrance cannot be moved.");

        var placements = RoomAdministrationRules.Placements(_mapHelper, rooms, room);
        if (placements.Count == 0)
        {
            _outputManager.WriteLine("No valid room placements are available.", ConsoleColor.Yellow);
            return;
        }

        var parent = _inputManager.Selector(placements.Keys.ToList(),
            r => $"{RoomAdministrationRules.Label(r)} [{string.Join(", ", placements[r])}]",
            "Select the new parent room");
        if (parent == null) { Cancel(); return; }

        var directions = placements[parent];
        var direction = directions.Count == 1 ? directions[0] :
            _inputManager.Selector(directions, d => d, "Select the new direction");
        if (direction == null) { Cancel(); return; }

        _outputManager.WriteLine("Moving the selected room replaces all of its current connections with the selected connection.", ConsoleColor.Yellow);
        WarnDisconnected(_mapHelper.FindRoomsDisconnectedByMove(entrance, room, parent, direction, rooms));

        if (!_inputManager.ConfirmAction($"moving [{room.Name}] (ID: {room.Id}) to the {direction} of [{parent.Name}] (ID: {parent.Id})"))
        {
            Cancel();
            return;
        }

        _roomDao.MoveRoom(room.Id, parent.Id, direction, RoomMapState.Capture(rooms));
        _outputManager.WriteLine($"Room [{room.Name}] moved successfully.", ConsoleColor.Green);
    }

    private void LinkNeighbors()
    {
        var rooms = _roomDao.GetRoomsForAdministration();
        var choices = RoomAdministrationRules.UnlinkedNeighbors(_mapHelper, rooms);
        if (choices.Count == 0)
        {
            _outputManager.WriteLine("No unlinked neighboring rooms are available.", ConsoleColor.Yellow);
            return;
        }

        var choice = _inputManager.Selector(choices,
            c => $"{RoomAdministrationRules.Label(c.To)} is {c.Direction} of {RoomAdministrationRules.Label(c.From)}",
            "Select rooms to link");
        if (choice == null) { Cancel(); return; }

        if (!_inputManager.ConfirmAction($"linking [{choice.From.Name}] (ID: {choice.From.Id}) to [{choice.To.Name}] (ID: {choice.To.Id})"))
        {
            Cancel();
            return;
        }

        _roomDao.LinkRooms(choice.From.Id, choice.To.Id, choice.Direction, RoomMapState.Capture(rooms));
        _outputManager.WriteLine("Rooms linked successfully.", ConsoleColor.Green);
    }

    private void RemoveConnection()
    {
        var rooms = _roomDao.GetRoomsForAdministration();
        RoomAdministrationRules.Entrance(rooms);

        var candidates = rooms.Where(r => r.GetConnections().Count > 0).ToList();
        if (candidates.Count == 0)
        {
            _outputManager.WriteLine("No room connections are available to remove.", ConsoleColor.Yellow);
            return;
        }

        var room = _inputManager.Selector(candidates, RoomAdministrationRules.Label, "Select room to remove a connection from");
        if (room == null) { Cancel(); return; }

        var connections = room.GetConnections();
        var direction = _inputManager.Selector(connections.Keys.ToList(),
            d => $"{d}: {RoomAdministrationRules.Label(connections[d])}", "Select connection to remove");
        if (direction == null) { Cancel(); return; }

        var neighbor = connections[direction];
        if (_mapHelper.GetNeighbor(neighbor, _mapHelper.GetReverseDirection(direction)) != room)
            throw new InvalidOperationException("The connection is not reciprocal.");

        WarnDisconnected(RoomAdministrationRules.DisconnectedByRemoval(rooms, from: room, to: neighbor));

        if (!_inputManager.ConfirmAction($"removing the connection between [{room.Name}] (ID: {room.Id}) and [{neighbor.Name}] (ID: {neighbor.Id})"))
        {
            Cancel();
            return;
        }

        _roomDao.UnlinkRooms(room.Id, neighbor.Id, direction, RoomMapState.Capture(rooms));
        _outputManager.WriteLine("Room connection removed successfully.", ConsoleColor.Green);
    }

    private void WarnDisconnected(List<Room> rooms)
    {
        if (rooms.Count > 0)
            _outputManager.WriteLine($"Rooms that will lose their path to the entrance: {string.Join(", ", rooms.Select(RoomAdministrationRules.Label))}. Their surviving connections will be preserved.", ConsoleColor.Yellow);
    }

    private void Run(string action, Action operation)
    {
        try { operation(); }
        catch (InvalidOperationException ex) { _outputManager.WriteLine($"{action} failed: {ex.Message}", ConsoleColor.Red); }
        catch (DbUpdateException ex) { _outputManager.WriteLine($"{action} failed: {ex.Message}", ConsoleColor.Red); }
    }

    private void Cancel() => _outputManager.WriteLine("Room connection operation cancelled.", ConsoleColor.Yellow);
}
