using ConsoleGame.Exceptions;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Models;

public class Dungeon(IRandomProvider randomProvider) : IDungeon
{
    private readonly IRandomProvider _randomProvider = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    public Dungeon() : this(new RandomProvider()) { }

    private const int MaximumMonstersPerRoom = 3;

    public int Level { get; set; }
    public DungeonSize Size { get; set; }
    public DungeonBalance Balance { get; set; }
    public MythosType? Mythos { get; set; }
    public CreatureFamily? Family { get; set; }

    public List<Room> Rooms { get; set; } = [];
    public List<Monster> Monsters { get; set; } = [];

    public Merchant Merchant { get; set; } = null!;

    public void SetParameters(int level, DungeonSize size, DungeonBalance balance,
        MythosType? mythos = null, CreatureFamily? family = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, DungeonRules.MinimumLevel);

        if (!Enum.IsDefined(size))
            throw new ArgumentOutOfRangeException(nameof(size));

        if (!Enum.IsDefined(balance))
            throw new ArgumentOutOfRangeException(nameof(balance));

        if (mythos.HasValue && !Enum.IsDefined(mythos.Value))
            throw new ArgumentOutOfRangeException(nameof(mythos));

        if (family.HasValue && !Enum.IsDefined(family.Value))
            throw new ArgumentOutOfRangeException(nameof(family));

        if (mythos == null && family == null)
            throw new InvalidDungeonConfiguration("Either mythos or creature family must be provided!");

        Level = level;
        Size = size;
        Mythos = mythos;
        Family = family;
        Balance = balance;
    }

    public Room GetEntrance()
    {
        return Rooms.SingleOrDefault(IsEntrance)
            ?? throw new InvalidOperationException("Dungeon is missing an entrance.");
    }

    public void AssignMonstersToRooms()
    {
        ValidateAssignmentState();

        var bosses = Monsters.OfType<BossMonster>().ToList();
        var elites = Monsters.OfType<EliteMonster>().ToList();
        var regularMonsters = Monsters
            .Where(m => m is not BossMonster && m is not EliteMonster)
            .ToList();

        var assignableRooms = Rooms
            .Where(r => !IsEntrance(r))
            .ToList();

        ValidateMonsterRoomAssignment(bosses.Count, elites.Count, regularMonsters.Count, assignableRooms.Count);

        var assignments = new List<(Monster Monster, Room Room)>();

        // Phase 1: Reserve an exclusive room for the boss.
        var randomIndex = _randomProvider.Next(0, assignableRooms.Count);
        var bossRoom = assignableRooms[randomIndex];

        assignments.Add((bosses.Single(), bossRoom));
        assignableRooms.RemoveAt(randomIndex);

        // Phase 2: Reserve separate rooms for elites.
        var eliteRooms = new List<Room>();

        foreach (var elite in elites)
        {
            randomIndex = _randomProvider.Next(0, assignableRooms.Count);
            var eliteRoom = assignableRooms[randomIndex];

            assignments.Add((elite, eliteRoom));

            eliteRooms.Add(eliteRoom);
            assignableRooms.RemoveAt(randomIndex);
        }

        // Regular monsters may share rooms with elites.
        assignableRooms.AddRange(eliteRooms);

        var roomOccupancy = assignableRooms.ToDictionary<Room, Room, int>(
            room => room, _ => 0, ReferenceEqualityComparer.Instance);

        foreach (var eliteRoom in eliteRooms)
        {
            roomOccupancy[eliteRoom] = 1;
        }

        // Phase 3: Plan regular monster placement.
        foreach (var monster in regularMonsters)
        {
            randomIndex = _randomProvider.Next(0, assignableRooms.Count);
            var monsterRoom = assignableRooms[randomIndex];

            assignments.Add((monster, monsterRoom));

            roomOccupancy[monsterRoom]++;

            if (roomOccupancy[monsterRoom] >= MaximumMonstersPerRoom)
                assignableRooms.RemoveAt(randomIndex);
        }

        // Phase 4: Commit all planned assignments.
        foreach (var (monster, room) in assignments)
        {
            monster.Room = room;
            room.Monsters.Add(monster);
        }
    }

    private void ValidateAssignmentState()
    {
        if (Rooms.Count == 0)
            throw new InvalidOperationException("Dungeon must contain rooms.");

        if (Rooms.Count(IsEntrance) != 1)
            throw new InvalidOperationException("Dungeon must contain exactly one Entrance room.");

        if (Rooms.Distinct<Room>(ReferenceEqualityComparer.Instance).Count() != Rooms.Count)
            throw new InvalidOperationException("Dungeon contains duplicate room instances.");

        if (Monsters.Count == 0)
            throw new InvalidOperationException("Dungeon must contain monsters.");

        if (Monsters.Distinct<Monster>(ReferenceEqualityComparer.Instance).Count() != Monsters.Count)
            throw new InvalidOperationException("Dungeon contains duplicate monster instances.");

        if (Rooms.Any(r => r.Monsters.Count > 0))
            throw new InvalidOperationException("Dungeon rooms must be empty before monster assignment.");

        if (Monsters.Any(m => m.Room != null))
            throw new InvalidOperationException("Dungeon monsters must be unassigned before room assignment.");
    }

    private static void ValidateMonsterRoomAssignment(int bossCount, int eliteCount, int regularMonsterCount, int roomCount)
    {
        if (bossCount != 1)
            throw new InvalidOperationException("Dungeon must contain exactly one boss monster.");

        if (eliteCount == 0)
            throw new InvalidOperationException("Dungeon must contain at least one elite monster.");

        if (regularMonsterCount == 0)
            throw new InvalidOperationException("Dungeon must contain at least one regular monster.");

        if (roomCount < 2)
            throw new InvalidOperationException("Dungeon requires at least two combat rooms.");

        var remainingRoomCount = roomCount - bossCount;

        if (eliteCount > remainingRoomCount)
            throw new InvalidOperationException("Not enough rooms for exclusive elite monster placement.");

        var regularMonsterCapacity = remainingRoomCount * (long)MaximumMonstersPerRoom - eliteCount;

        if (regularMonsterCount > regularMonsterCapacity)
        {
            throw new InvalidOperationException(
                $"Not enough room capacity for regular monsters. Monsters: {regularMonsterCount}, Capacity: {regularMonsterCapacity}.");
        }
    }

    private static bool IsEntrance(Room room)
    {
        return string.Equals(room.Name, "Entrance", StringComparison.OrdinalIgnoreCase);
    }
}

public enum DungeonSize
{
    Small = 10,
    Medium = 20,
    Large = 30
}

public enum DungeonBalance
{
    Balanced,
    Overrun
}