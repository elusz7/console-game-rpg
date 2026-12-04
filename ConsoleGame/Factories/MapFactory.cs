using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGameEntities.Models.Entities;

namespace ConsoleGame.Factories;

public class MapFactory(
    IRoomDao roomDao,
    IMapHelper mapHelper) : IMapFactory
{
    private readonly IRoomDao _roomDao =
        roomDao ?? throw new ArgumentNullException(nameof(roomDao));

    private readonly IMapHelper _mapHelper =
        mapHelper ?? throw new ArgumentNullException(nameof(mapHelper));

    public List<Room> GenerateMap(
        int level,
        bool campaign,
        bool randomMap)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        var roomTemplates = _roomDao.GetAllRooms();

        var proceduralMap = campaign || randomMap;

        // All gameplay rooms must be independent of
        // the original database room templates.
        var rooms = proceduralMap
            ? roomTemplates.Select(room => room.Clone()).ToList()
            : CloneConfiguredMap(roomTemplates);

        var entrance = rooms.FirstOrDefault(room =>
            room.Name.Equals("Entrance", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("Cannot generate a map without an entrance");

        if (proceduralMap)
        {
            var totalRoomsAllowed = (int)Math.Min(level * 3L, rooms.Count) + 2;

            rooms = _mapHelper.CreateCampaignMap(totalRoomsAllowed, entrance, rooms);
        }
        else
        {
            var unconnectedRooms =
                _mapHelper.FindUnconnectedRooms(entrance, rooms);

            rooms.RemoveAll(unconnectedRooms.Contains);
        }

        return rooms;
    }

    private static List<Room> CloneConfiguredMap(List<Room> roomTemplates)
    {
        // Phase 1: Clone all room instances without
        // directional connections or runtime monsters.
        var clonedRooms = roomTemplates
            .Select(room => room.Clone()).ToList();

        // Associate each original room with its clone.
        var clonesByReference = new Dictionary<Room, Room>(ReferenceEqualityComparer.Instance);

        for (var index = 0; index < roomTemplates.Count; index++)
        {
            clonesByReference.Add(roomTemplates[index], clonedRooms[index]);
        }

        // Persisted rooms can also be resolved using their IDs.
        var clonesById = clonedRooms
            .Where(room => room.Id > 0).ToDictionary(room => room.Id);

        // Resolve connections exclusively to cloned rooms.
        Room? ResolveConnection(
            Room? originalConnection,
            int? connectionId)
        {
            if (originalConnection != null &&
                clonesByReference.TryGetValue(originalConnection, out var clone))
            {
                return clone;
            }

            var targetId = connectionId ?? originalConnection?.Id;

            if (targetId.HasValue && 
                clonesById.TryGetValue(targetId.Value, out var cloneById))
            {
                return cloneById;
            }

            return null;
        }

        // Phase 2: Rebuild the configured directional graph.
        foreach (var originalRoom in roomTemplates)
        {
            var clone = clonesByReference[originalRoom];

            clone.North = ResolveConnection(originalRoom.North, originalRoom.NorthId);
            clone.South = ResolveConnection(originalRoom.South, originalRoom.SouthId);
            clone.East = ResolveConnection(originalRoom.East, originalRoom.EastId);
            clone.West = ResolveConnection(originalRoom.West, originalRoom.WestId);

            // Keep foreign keys consistent with the
            // reconstructed directional relationships.
            clone.NorthId = clone.North?.Id;
            clone.SouthId = clone.South?.Id;
            clone.EastId = clone.East?.Id;
            clone.WestId = clone.West?.Id;
        }

        return clonedRooms;
    }
}