using ConsoleGame.Exceptions;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;

namespace ConsoleGame.Helpers;

public class RoomNavigationHelper(IIoManager ioManager, IMapManager mapManager) : IRoomNavigationHelper
{
    private readonly IIoManager _ioManager = ioManager ?? throw new ArgumentNullException(nameof(ioManager));
    private readonly IMapManager _mapManager = mapManager ?? throw new ArgumentNullException(nameof(mapManager));

    public void DisplayCurrentRoom(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);

        _mapManager.UpdateCurrentRoom(room);
        _mapManager.DisplayMap();

        _ioManager.OutputManager.WriteLine(
            $"You are now in {room.Name}.",
            ConsoleColor.Cyan);

        _ioManager.OutputManager.WriteLine(
            $"\t{room.Description}",
            ConsoleColor.DarkCyan);
    }

    public void DisplayEntrance(string merchantName)
    {
        _ioManager.OutputManager.WriteLine(
            "\tThere is a water fountain with a patch of moss next to it.",
            ConsoleColor.Cyan);

        _ioManager.OutputManager.WriteLine(
            $"\t{merchantName} is sitting across the fountain, examining something shiny.",
            ConsoleColor.Cyan);
    }

    public bool TryMoveRoom(IPlayer player, Func<string, bool> changeCurrentRoom)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(changeCurrentRoom);

        var currentRoom = player.CurrentRoom
                          ?? throw new InvalidOperationException("Current room is null.");

        var connections = currentRoom.GetConnections();

        if (connections.Count == 0)
        {
            _ioManager.OutputManager.WriteLine(
                "There are no available exits from this room.",
                ConsoleColor.Yellow);

            return false;
        }

        var direction = _ioManager.InputManager.Selector(
            [.. connections.Keys],
            key => $"{key} - {(connections[key].Visited() ? connections[key].Name : "???")}",
            "Select a direction to move");

        if (direction == null)
        {
            _ioManager.OutputManager.WriteLine(
                $"Movement cancelled. You remain in {currentRoom.Name}.",
                ConsoleColor.Yellow);

            return false;
        }

        // Revalidate the selected connection before committing movement.
        var currentConnections = currentRoom.GetConnections();

        if (!ReferenceEquals(player.CurrentRoom, currentRoom) ||
            !connections.TryGetValue(direction, out var selectedRoom) ||
            !currentConnections.TryGetValue(direction, out var destination) ||
            !ReferenceEquals(selectedRoom, destination))
        {
            _ioManager.OutputManager.WriteLine(
                $"The selected direction ({direction}) is no longer available.",
                ConsoleColor.Yellow);

            return false;
        }

        try
        {
            if (!changeCurrentRoom(direction))
            {
                _ioManager.OutputManager.WriteLine(
                    $"Unable to move {direction}. You remain in {currentRoom.Name}.",
                    ConsoleColor.Yellow);

                return false;
            }
        }
        catch (BossRoomMovementException)
        {
            _ioManager.OutputManager.WriteLine(
                "\nA powerful barrier seals the entrance to the boss chamber.",
                ConsoleColor.DarkYellow);

            _ioManager.OutputManager.WriteLine(
                "You must defeat all other monsters in the dungeon before entering.",
                ConsoleColor.Yellow);

            return false;
        }

        return true;
    }

    public void BrowseMap(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);

        _mapManager.TraverseMap(room);

        // Browsing does not change the actual gameplay location.
        _mapManager.UpdateCurrentRoom(room);
        _mapManager.DisplayMap();

        _ioManager.OutputManager.WriteLine(
            $"You are in {room.Name}.", ConsoleColor.Cyan);

        _ioManager.OutputManager.WriteLine(
            $"\t{room.Description}", ConsoleColor.DarkCyan);
    }
}