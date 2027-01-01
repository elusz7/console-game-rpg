using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Models.Dungeons;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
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
            ? roomTemplates
                .Where(room => room is not BossRoom)
                .Select(room => room.Clone())
                .ToList()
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
            .Where(room => room is not BossRoom)
            .Select(room => room.Clone())
            .ToList();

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
    
    public List<Room> GenerateDungeonMap(DungeonSize size, MythosType? mythos = null, CreatureFamily? family = null)
    {
        if (!Enum.IsDefined(size))
            throw new ArgumentOutOfRangeException(nameof(size));
        
        if (mythos.HasValue && !Enum.IsDefined(mythos.Value))
            throw new ArgumentOutOfRangeException(nameof(mythos));

        if (family.HasValue && !Enum.IsDefined(family.Value))
            throw new ArgumentOutOfRangeException(nameof(family));

        if (mythos == null && family == null)
            throw new InvalidDungeonConfigurationException("Either mythos or creature family must be provided!");

        var totalRoomCount = (int)size + 1;

        _logger.LogDebug(
            "Generating dungeon map. Dungeon size: {DungeonSize}, Requested rooms: {RequestedRoomCount}",
            size, totalRoomCount);

        var roomTemplates = _roomDao.GetAllRooms();

        _logger.LogDebug(
            "Retrieved {RoomTemplateCount} room templates for dungeon generation.",
            roomTemplates.Count);

        var rooms = roomTemplates
            .Where(room => room is not BossRoom)
            .Select(room => room.Clone())
            .ToList();

        var entrance = rooms.FirstOrDefault(room =>
                           room.Name.Equals("Entrance", StringComparison.OrdinalIgnoreCase))
                       ?? throw new InvalidOperationException("Cannot generate a dungeon map without an entrance.");

        var dungeonRooms = _mapHelper.CreateDungeonMap(totalRoomCount, entrance, rooms);

        _logger.LogDebug(
            "Completed dungeon map generation. Dungeon size: {DungeonSize}, Room count: {RoomCount}",
            size, dungeonRooms.Count);
        
        var selectedBossRoom = _mapHelper.GetRandomFurthestSingleLinkedRoomFromEntrance(dungeonRooms)
                               ?? _mapHelper.SelectRandomRoomFurthestFromEntrance(dungeonRooms);
        var bossRoom = GetBossRoom(mythos, family);

        var updatedDungeonRooms = PlaceBossRoom(dungeonRooms, selectedBossRoom, bossRoom);
        
        _logger.LogDebug(
            "Placed boss room {BossRoomName} at location previously occupied by {OriginalRoomName}. Mythos: {Mythos}, Family: {Family}, Connections: {ConnectionCount}",
            bossRoom.Name, selectedBossRoom.Name, bossRoom.Mythos, bossRoom.Family, bossRoom.GetConnections().Count);

        return updatedDungeonRooms;
    }

    private BossRoom GetBossRoom(MythosType? mythos, CreatureFamily? family)
    {
        if (mythos.HasValue && !Enum.IsDefined(mythos.Value))
            throw new ArgumentOutOfRangeException(nameof(mythos));

        if (family.HasValue && !Enum.IsDefined(family.Value))
            throw new ArgumentOutOfRangeException(nameof(family));

        if (mythos == null && family == null)
            throw new InvalidDungeonConfigurationException("Either mythos or creature family must be provided!");

        var bossRoom = _roomDao.FindBossRoom(mythos, family);

        if (bossRoom == null)
        {
            bossRoom = CreateBossRoom(mythos, family);
            _roomDao.AddRoom(bossRoom);
        }

        return bossRoom.Clone();
    }

    private static BossRoom CreateBossRoom(MythosType? mythos, CreatureFamily? family)
    {
        if (mythos.HasValue && !Enum.IsDefined(mythos.Value))
            throw new ArgumentOutOfRangeException(nameof(mythos));

        if (family.HasValue && !Enum.IsDefined(family.Value))
            throw new ArgumentOutOfRangeException(nameof(family));

        if (mythos == null && family == null)
            throw new InvalidDungeonConfigurationException("Either mythos or creature family must be provided!");

        var theme = mythos?.ToString() ?? family!.Value.ToString();

        if (mythos.HasValue && family.HasValue)
            theme = $"{mythos.Value} {family.Value}";

        return new BossRoom($"{theme} Chamber", $"A chamber containing a powerful {theme} creature.")
        {
            Mythos = mythos,
            Family = family
        };
    }

    private List<Room> PlaceBossRoom(List<Room> originalRooms, Room selectedBossRoom, BossRoom bossRoom)
    {
        ArgumentNullException.ThrowIfNull(originalRooms);
        ArgumentNullException.ThrowIfNull(selectedBossRoom);
        ArgumentNullException.ThrowIfNull(bossRoom);

        var index = originalRooms.FindIndex(room => ReferenceEquals(room, selectedBossRoom));

        if (index < 0)
            throw new InvalidOperationException("The selected boss room location does not belong to the dungeon.");

        if (originalRooms.Any(room => ReferenceEquals(room, bossRoom)))
            throw new InvalidOperationException("The replacement boss room already belongs to the dungeon.");

        RelocateConnections(selectedBossRoom, bossRoom);

        originalRooms[index] = bossRoom;

        return originalRooms;
    }

    private void RelocateConnections(Room originalRoom, BossRoom newRoom)
    {
        ArgumentNullException.ThrowIfNull(originalRoom);
        ArgumentNullException.ThrowIfNull(newRoom);

        if (ReferenceEquals(originalRoom, newRoom))
            throw new InvalidOperationException("A room cannot replace itself.");

        if (newRoom.GetConnections().Count > 0)
            throw new InvalidOperationException("The replacement boss room must be disconnected.");

        var connections = originalRoom.GetConnections();

        // Validate every connection before modifying the graph.
        foreach (var (direction, neighbor) in connections)
        {
            var reverseDirection = _mapHelper.GetReverseDirection(direction);

            if (!ReferenceEquals(_mapHelper.GetNeighbor(neighbor, reverseDirection), originalRoom))
                throw new InvalidOperationException("Cannot relocate a non-reciprocal room connection.");
        }

        foreach (var (direction, neighbor) in connections)
        {
            _mapHelper.UnlinkDirection(originalRoom, neighbor, direction);
            _mapHelper.LinkRooms(newRoom, neighbor, direction);
        }
    }
}