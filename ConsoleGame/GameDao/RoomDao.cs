using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGameEntities.Data;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.EntityFrameworkCore;

namespace ConsoleGame.GameDao;

public partial class RoomDao(GameContext context, IMapHelper? mapHelper = null) : IRoomDao
{
    private readonly GameContext _context = context ?? throw new ArgumentNullException(nameof(context));
    private readonly IMapHelper _administrationMap = mapHelper ?? new MapHelper(new ConsoleGame.Models.RandomProvider());

    public void AddRoom(Room room)
    {
        _context.Rooms.Add(room);
        _context.SaveChanges();
    }

    public void UpdateRoom(Room room)
    {
        _context.Rooms.Update(room);
        _context.SaveChanges();
    }

    public void UpdateAllRooms(List<Room> rooms)
    {
        foreach (var room in rooms)
        {
            _context.Rooms.Update(room);
        }

        _context.SaveChanges();
    }

    public List<Room> DeleteRoom(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(room.Id);

        // Load the complete persisted graph; do not depend on lazy loading or a detached room.
        var rooms = _context.Rooms.ToList();
        var dbRoom = rooms.SingleOrDefault(r => r.Id == room.Id)
                     ?? throw new InvalidOperationException($"Room {room.Id} could not be found.");

        if (dbRoom.IsCore || IsEntrance(dbRoom))
            throw new InvalidOperationException("Core game rooms cannot be deleted.");

        try
        {
            // Remove every incoming link, including malformed one-way connections.
            ClearConnectionsTo(rooms, new HashSet<int> { dbRoom.Id });
            rooms.Remove(dbRoom);

            // Preserve the map-management rule: unreachable rooms are disconnected.
            var disconnectedRooms = new List<Room>();
            var entrance = rooms.FirstOrDefault(IsEntrance);
            if (entrance != null)
            {
                var byId = rooms.ToDictionary(r => r.Id);
                var reachable = new HashSet<int>();
                var pending = new Queue<Room>();
                pending.Enqueue(entrance);

                while (pending.TryDequeue(out var current))
                {
                    if (!reachable.Add(current.Id))
                        continue;

                    foreach (var neighborId in new[] { current.NorthId, current.SouthId, current.EastId, current.WestId })
                    {
                        if (neighborId is int id && byId.TryGetValue(id, out var neighbor) && !reachable.Contains(id))
                            pending.Enqueue(neighbor);
                    }
                }

                disconnectedRooms = rooms.Where(r => !reachable.Contains(r.Id)).ToList();
                ClearConnectionsTo(rooms, disconnectedRooms.Select(r => r.Id).ToHashSet());
                foreach (var disconnected in disconnectedRooms)
                    ClearAllConnections(disconnected);
            }

            ClearAllConnections(dbRoom);
            _context.ChangeTracker.DetectChanges();
            _context.Rooms.Remove(dbRoom);

            // EF commits the connection updates, dependent set-null actions, and deletion together.
            _context.SaveChanges();
            return disconnectedRooms;
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    private static bool IsEntrance(Room room) => room.Name.Equals("Entrance", StringComparison.OrdinalIgnoreCase);

    private static void ClearConnectionsTo(IEnumerable<Room> rooms, HashSet<int> targetIds)
    {
        foreach (var room in rooms)
        {
            if (room.NorthId is int north && targetIds.Contains(north))
            {
                room.North = null;
                room.NorthId = null;
            }
            if (room.SouthId is int south && targetIds.Contains(south))
            {
                room.South = null;
                room.SouthId = null;
            }
            if (room.EastId is int east && targetIds.Contains(east))
            {
                room.East = null;
                room.EastId = null;
            }
            if (room.WestId is int west && targetIds.Contains(west))
            {
                room.West = null;
                room.WestId = null;
            }
        }
    }

    private static void ClearAllConnections(Room room)
    {
        room.North = null;
        room.NorthId = null;
        room.South = null;
        room.SouthId = null;
        room.East = null;
        room.EastId = null;
        room.West = null;
        room.WestId = null;
    }

    public List<Room> GetAllRooms()
    {
        return [.._context.Rooms
            .Include(r => r.Monsters)
            ];
    }

    public Room? FindRoomByName(string name)
    {
        return _context.Rooms.FirstOrDefault(r => EF.Functions.Like(r.Name, $"%{name}%"));
    }
    
    public BossRoom? FindBossRoom(MythosType? mythos, CreatureFamily? family)
    {
        if (mythos.HasValue && !Enum.IsDefined(mythos.Value))
            throw new ArgumentOutOfRangeException(nameof(mythos));

        if (family.HasValue && !Enum.IsDefined(family.Value))
            throw new ArgumentOutOfRangeException(nameof(family));

        if (mythos == null && family == null)
            throw new ArgumentException("Either mythos or creature family must be provided.");

        return _context.Rooms
            .OfType<BossRoom>()
            .AsNoTracking()
            .SingleOrDefault(room => room.Mythos == mythos && room.Family == family);
    }

    public bool RoomExists(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var normalizedName = name.ToUpperInvariant();
        return _context.Rooms.Any(r => r.Name.ToUpper() == normalizedName);
    }

    public Room GetEntrance()
    {
        return GetRoomsForAdministration()
                   .SingleOrDefault(r => r.Id == 1 &&
                                         string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase))
               ?? throw new InvalidOperationException("Entrance room not found.");
    }

    public List<Room> GetAllEditableRooms()
    {
        return [.._context.Rooms.Where(r => r.Id != 1)];
    }

    public List<Room> GetAllDeletableRooms()
    {
        return [.._context.Rooms.Where(r => !r.IsCore && r.Name.ToUpper() != "ENTRANCE")];
    }

    public List<Room> GetAllRoomsMaxConnections(int maxConnections)
    {
        var editableRooms = GetAllEditableRooms();

        return
        [
            .. editableRooms.Where(r =>
            {
                var connections = 0;

                if (r.NorthId != null) connections++;
                if (r.SouthId != null) connections++;
                if (r.EastId != null) connections++;
                if (r.WestId != null) connections++;

                return connections <= maxConnections;
            })
        ];
    }
}