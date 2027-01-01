using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.Helpers.CrudHelpers;

public class RoomManagement(IInputManager inputManager, IOutputManager outputManager, IRoomDao roomDao, IMapHelper mapHelper)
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
            _outputManager.WriteLine("\n=== Room Management ===", ConsoleColor.Cyan);
            _outputManager.WriteLine("1. Create Room\n2. Edit Room Description\n3. Delete Room\n0. Back");

            switch (_inputManager.ReadMenuChoice(3, allowBack: true))
            {
                case 1: CreateRoom(); break;
                case 2: EditRoomDescription(); break;
                case 3: DeleteRoom(); break;
                case 0: _outputManager.Clear(); return;
            }
        }
    }

    private void CreateRoom()
    {
        try
        {
            var rooms = _roomDao.GetRoomsForAdministration();
            var placements = RoomAdministrationRules.Placements(_mapHelper, rooms);
            if (placements.Count == 0)
            {
                _outputManager.WriteLine("No available room placements.", ConsoleColor.Yellow);
                return;
            }

            var parent = _inputManager.Selector(placements.Keys.ToList(),
                r => $"{RoomAdministrationRules.Label(r)} [{string.Join(", ", placements[r])}]",
                "Select the room to add onto");
            if (parent == null) { Cancel("Room creation"); return; }

            var directions = placements[parent];
            var direction = directions.Count == 1 ? directions[0] :
                _inputManager.Selector(directions, d => d, "Select the direction for the new room");
            if (direction == null) { Cancel("Room creation"); return; }

            _outputManager.WriteLine("Room names cannot be changed after creation.", ConsoleColor.Yellow);
            string name;
            while (true)
            {
                var input = _inputManager.ReadOptionalString("Enter room name", null);
                if (input == null) { Cancel("Room creation"); return; }
                name = input.Trim();

                if (name.Length == 0 || name.Length > Room.MaxNameLength)
                {
                    _outputManager.WriteLine($"Room name must contain 1 to {Room.MaxNameLength} characters.", ConsoleColor.Red);
                    continue;
                }
                if (_roomDao.RoomExists(name))
                {
                    _outputManager.WriteLine("A room with that name already exists.", ConsoleColor.Red);
                    continue;
                }
                break;
            }

            var description = ReadDescription("Enter room description");
            if (description == null) { Cancel("Room creation"); return; }

            _outputManager.WriteLine($"{name} - {description}");
            _outputManager.WriteLine($"Location: {direction} of {RoomAdministrationRules.Label(parent)}");

            if (!_inputManager.ConfirmAction($"creation of room [{name}]"))
            {
                Cancel("Room creation");
                return;
            }

            _roomDao.CreateConnectedRoom(name, description, parent.Id, direction, RoomMapState.Capture(rooms));
            _outputManager.WriteLine($"Room [{name}] created successfully.", ConsoleColor.Green);
        }
        catch (InvalidOperationException ex) { Failed("Room creation", ex); }
        catch (DbUpdateException ex) { Failed("Room creation", ex); }
    }

    private void EditRoomDescription()
    {
        try
        {
            _outputManager.WriteLine("The Entrance (ID: 1) cannot be edited.", ConsoleColor.Yellow);
            var rooms = _roomDao.GetRoomsForAdministration().Where(r => !RoomAdministrationRules.IsEntrance(r)).ToList();
            if (rooms.Count == 0)
            {
                _outputManager.WriteLine("No rooms available to edit.", ConsoleColor.Yellow);
                return;
            }

            var room = _inputManager.Selector(rooms, RoomAdministrationRules.Label, "Select room to edit");
            if (room == null) { Cancel("Room editing"); return; }
            if (RoomAdministrationRules.IsEntrance(room))
                throw new InvalidOperationException("The entrance cannot be edited.");

            _outputManager.WriteLine($"Current description: {room.Description}");
            var description = ReadDescription("Enter new room description");
            if (description == null) { Cancel("Room editing"); return; }
            if (description == room.Description)
            {
                _outputManager.WriteLine("No changes to save.", ConsoleColor.Yellow);
                return;
            }

            _outputManager.WriteLine($"New description: {description}");
            if (!_inputManager.ConfirmAction($"saving changes to room [{room.Name}] (ID: {room.Id})"))
            {
                Cancel("Room editing");
                return;
            }

            _roomDao.UpdateRoomDescription(room.Id, room.Description, description);
            _outputManager.WriteLine($"Room [{room.Name}] updated successfully.", ConsoleColor.Green);
        }
        catch (InvalidOperationException ex) { Failed("Room update", ex); }
        catch (DbUpdateException ex) { Failed("Room update", ex); }
    }

    private void DeleteRoom()
    {
        try
        {
            _outputManager.WriteLine("Core rooms and the Entrance (ID: 1) cannot be deleted.", ConsoleColor.Yellow);
            var rooms = _roomDao.GetRoomsForAdministration();
            var eligible = rooms.Where(r => !r.IsCore && !RoomAdministrationRules.IsEntrance(r)).ToList();
            if (eligible.Count == 0)
            {
                _outputManager.WriteLine("No rooms available to delete.", ConsoleColor.Yellow);
                return;
            }

            var room = _inputManager.Selector(eligible, RoomAdministrationRules.Label, "Select room to delete");
            if (room == null) { Cancel("Room deletion"); return; }
            if (room.IsCore || RoomAdministrationRules.IsEntrance(room))
                throw new InvalidOperationException("Core rooms and the entrance cannot be deleted.");

            var disconnected = RoomAdministrationRules.DisconnectedByRemoval(rooms, removedRoom: room);
            _outputManager.WriteLine("Deleting this room removes its connections and clears player and monster room assignments. Players and monsters are not deleted.", ConsoleColor.Yellow);
            if (disconnected.Count > 0)
                _outputManager.WriteLine($"Rooms that will lose their path to the entrance: {string.Join(", ", disconnected.Select(RoomAdministrationRules.Label))}. Their surviving connections will be preserved.", ConsoleColor.Yellow);

            if (!_inputManager.ConfirmAction($"deletion of room [{room.Name}] (ID: {room.Id})"))
            {
                Cancel("Room deletion");
                return;
            }

            _roomDao.DeleteRoomForAdministration(room.Id, RoomMapState.Capture(rooms));
            _outputManager.WriteLine($"Room [{room.Name}] deleted successfully.", ConsoleColor.Green);
        }
        catch (InvalidOperationException ex) { Failed("Room deletion", ex); }
        catch (DbUpdateException ex) { Failed("Room deletion", ex); }
    }

    private string? ReadDescription(string prompt)
    {
        while (true)
        {
            var description = _inputManager.ReadOptionalString(prompt, null);
            if (description == null)
                return null;
            if (!string.IsNullOrWhiteSpace(description))
                return description.Trim();
            _outputManager.WriteLine("Room description cannot be empty.", ConsoleColor.Red);
        }
    }

    private void Cancel(string action) => _outputManager.WriteLine($"{action} cancelled.", ConsoleColor.Yellow);
    private void Failed(string action, Exception exception) => _outputManager.WriteLine($"{action} failed: {exception.Message}", ConsoleColor.Red);
}
