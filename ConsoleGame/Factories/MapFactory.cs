using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Dungeons;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;

namespace ConsoleGame.Factories;

public class MapFactory(IRoomDao roomDao, IMapHelper mapHelper, ILogger<MapFactory> logger) : IMapFactory
{
    private readonly IRoomDao _roomDao = roomDao ?? throw new ArgumentNullException(nameof(roomDao));
    private readonly IMapHelper _mapHelper = mapHelper ?? throw new ArgumentNullException(nameof(mapHelper));
    private readonly ILogger<MapFactory> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public List<Room> GenerateMap(int level, bool campaign, bool randomMap)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        var proceduralMap = campaign || randomMap;

        _logger.LogDebug("Generating map for floor {FloorLevel}. Campaign: {Campaign}, Random map: {RandomMap}, Procedural: {ProceduralMap}", level, campaign, randomMap, proceduralMap);

        var roomTemplates = _roomDao.GetAllRooms();

        _logger.LogDebug("Retrieved {RoomTemplateCount} room templates for floor {FloorLevel}.", roomTemplates.Count, level);

        // All gameplay rooms must be independent of
        // the original database room templates.
        var rooms = proceduralMap
            ? roomTemplates.Select(room => room.Clone()).ToList()
            : CloneConfiguredMap(roomTemplates);

        var entrance = rooms.FirstOrDefault(room =>
                           room.Name.Equals("Entrance", StringComparison.OrdinalIgnoreCase))
                       ?? throw new InvalidOperationException("Cannot generate a map without an entrance");

        _logger.LogDebug("Identified entrance {RoomName} for floor {FloorLevel}.", entrance.Name, level);

        if (proceduralMap)
        {
            var totalRoomsAllowed = (int)Math.Min(level * 3L, rooms.Count) + 2;

            _logger.LogDebug("Generating procedural map for floor {FloorLevel} with a room limit of {RoomLimit}.", level, totalRoomsAllowed);

            rooms = _mapHelper.CreateCampaignMap(totalRoomsAllowed, entrance, rooms);
        }
        else
        {
            var unconnectedRooms = _mapHelper.FindUnconnectedRooms(entrance, rooms);

            var removedRoomCount = rooms.RemoveAll(unconnectedRooms.Contains);

            _logger.LogDebug("Removed {RemovedRoomCount} unconnected rooms from configured map for floor {FloorLevel}.", removedRoomCount, level);
        }

        _logger.LogDebug("Completed {MapType} map generation for floor {FloorLevel} with {RoomCount} rooms.", proceduralMap ? "procedural" : "configured", level, rooms.Count);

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
    
    public List<Room> GenerateDungeonMap(DungeonSize size)
    {
        if (!Enum.IsDefined(size))
            throw new ArgumentOutOfRangeException(nameof(size));

        var totalRoomCount = (int)size + 1;

        _logger.LogDebug(
            "Generating dungeon map. Dungeon size: {DungeonSize}, Requested rooms: {RequestedRoomCount}",
            size, totalRoomCount);

        var roomTemplates = _roomDao.GetAllRooms();

        _logger.LogDebug(
            "Retrieved {RoomTemplateCount} room templates for dungeon generation.",
            roomTemplates.Count);

        var rooms = roomTemplates.Select(room => room.Clone()).ToList();

        var entrance = rooms.FirstOrDefault(room =>
                           room.Name.Equals("Entrance", StringComparison.OrdinalIgnoreCase))
                       ?? throw new InvalidOperationException("Cannot generate a dungeon map without an entrance.");

        var dungeonRooms = _mapHelper.CreateDungeonMap(totalRoomCount, entrance, rooms);

        _logger.LogDebug(
            "Completed dungeon map generation. Dungeon size: {DungeonSize}, Room count: {RoomCount}",
            size, dungeonRooms.Count);

        return dungeonRooms;
    }
}