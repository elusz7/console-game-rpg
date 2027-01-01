using System.Data;
using ConsoleGame.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.GameDao;

public partial class RoomDao
{
    public List<Room> GetRoomsForAdministration()
    {
        // Read actual database values, independent of tracked or lazy-loaded objects.
        var rooms = _context.Rooms.AsNoTracking().OrderBy(r => r.Id)
            .Select(r => new Room
            {
                Id = r.Id, Name = r.Name, Description = r.Description, IsCore = r.IsCore,
                NorthId = r.NorthId, SouthId = r.SouthId, EastId = r.EastId, WestId = r.WestId
            }).ToList();
        var byId = rooms.ToDictionary(r => r.Id);
        Room? Resolve(int? id) => id.HasValue ? byId[id.Value] : null;

        foreach (var room in rooms)
        {
            room.North = Resolve(room.NorthId);
            room.South = Resolve(room.SouthId);
            room.East = Resolve(room.EastId);
            room.West = Resolve(room.WestId);
        }

        return rooms;
    }

    public void CreateConnectedRoom(string name, string description, int parentId, string direction, IReadOnlyList<RoomMapState> expected)
    {
        WriteAdministration(expected, rooms =>
        {
            RoomAdministrationRules.ValidateDefinition(name, description);
            if (rooms.Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("A room with that name already exists.");

            var parent = RequireRoom(rooms, parentId);
            var placements = RoomAdministrationRules.Placements(_administrationMap, rooms);
            RequirePlacement(placements, parent, direction);

            var room = new Room(name, description);
            _administrationMap.LinkRooms(parent, room, direction);
            _context.Rooms.Add(room);
        });
    }

    public void UpdateRoomDescription(int roomId, string expectedDescription, string description)
    {
        WriteAdministration(null, rooms =>
        {
            var room = RequireRoom(rooms, roomId);
            if (RoomAdministrationRules.IsEntrance(room))
                throw new InvalidOperationException("The entrance cannot be edited.");
            if (room.Description != expectedDescription)
                throw new InvalidOperationException("The room description has changed. Please select it again.");
            RoomAdministrationRules.ValidateDescription(description);
            room.Description = description;
        });
    }

    public void DeleteRoomForAdministration(int roomId, IReadOnlyList<RoomMapState> expected)
    {
        WriteAdministration(expected, rooms =>
        {
            var room = RequireRoom(rooms, roomId);
            RoomAdministrationRules.Entrance(rooms);
            if (room.IsCore || RoomAdministrationRules.IsEntrance(room))
                throw new InvalidOperationException("Core rooms and the entrance cannot be deleted.");

            // Clear only connections to the deleted room, including malformed incoming links.
            // Leave every surviving connection in the map intact.
            ClearConnectionsTo(rooms, [room.Id]);
            ClearAllConnections(room);
            _context.ChangeTracker.DetectChanges();
            _context.Rooms.Remove(room);
        });
    }

    public void MoveRoom(int roomId, int parentId, string direction, IReadOnlyList<RoomMapState> expected)
    {
        WriteAdministration(expected, rooms =>
        {
            var room = RequireRoom(rooms, roomId);
            var parent = RequireRoom(rooms, parentId);
            RoomAdministrationRules.ValidateReciprocalGraph(_administrationMap, rooms);
            var placements = RoomAdministrationRules.Placements(_administrationMap, rooms, room);
            RequirePlacement(placements, parent, direction);

            _administrationMap.UnlinkRoom(room);
            _administrationMap.LinkRooms(parent, room, direction);
            RoomAdministrationRules.ValidateReciprocalGraph(_administrationMap, rooms);
        });
    }

    public void LinkRooms(int fromId, int toId, string direction, IReadOnlyList<RoomMapState> expected)
    {
        WriteAdministration(expected, rooms =>
        {
            var from = RequireRoom(rooms, fromId);
            var to = RequireRoom(rooms, toId);
            var choices = RoomAdministrationRules.UnlinkedNeighbors(_administrationMap, rooms);
            if (!choices.Any(c => (c.From == from && c.To == to && c.Direction == direction) ||
                (c.From == to && c.To == from && _administrationMap.GetReverseDirection(c.Direction) == direction)))
                throw new InvalidOperationException("The rooms are no longer eligible to be linked.");

            _administrationMap.LinkRooms(from, to, direction);
        });
    }

    public void UnlinkRooms(int fromId, int toId, string direction, IReadOnlyList<RoomMapState> expected)
    {
        WriteAdministration(expected, rooms =>
        {
            RoomAdministrationRules.Entrance(rooms);
            var from = RequireRoom(rooms, fromId);
            var to = RequireRoom(rooms, toId);
            _administrationMap.UnlinkDirection(from, to, direction);
        });
    }

    private void WriteAdministration(IReadOnlyList<RoomMapState>? expected, Action<List<Room>> operation)
    {
        _context.ChangeTracker.DetectChanges();
        if (_context.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Room administration requires a clean persistence checkpoint.");

        // Do not take a stale tracked entity as the source of truth.
        _context.ChangeTracker.Clear();
        using var transaction = _context.Database.BeginTransaction(IsolationLevel.Serializable);
        try
        {
            var rooms = _context.Rooms.OrderBy(r => r.Id).ToList();
            // Tracking materialization performs relationship fixup for the complete room graph.
            if (expected != null && !RoomMapState.Capture(rooms).SequenceEqual(expected))
                throw new InvalidOperationException("The room map has changed. Please select the operation again.");

            operation(rooms);
            _context.SaveChanges();
            transaction.Commit();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }

        // A subsequent administration/gameplay read should start from the committed graph.
        _context.ChangeTracker.Clear();
    }

    private static Room RequireRoom(List<Room> rooms, int id) =>
        rooms.SingleOrDefault(r => r.Id == id) ?? throw new InvalidOperationException($"Room {id} could not be found.");

    private static void RequirePlacement(Dictionary<Room, List<string>> placements, Room parent, string direction)
    {
        if (!placements.TryGetValue(parent, out var directions) || !directions.Contains(direction))
            throw new InvalidOperationException("The selected room placement is no longer available.");
    }
}
