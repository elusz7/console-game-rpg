using ConsoleGame.Exceptions;
using ConsoleGame.Helpers.DungeonHelpers;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Models.Dungeons;

public class Dungeon(IRandomProvider randomProvider) : IDungeon
{
    private readonly IRandomProvider _randomProvider =
        randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    public Dungeon() : this(new RandomProvider())
    {
    }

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
            throw new InvalidDungeonConfigurationException("Either mythos or creature family must be provided!");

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
        var bossRoom = assignableRooms.OfType<BossRoom>().Single();

        assignments.Add((bosses.Single(), bossRoom));
        assignableRooms.Remove(bossRoom);

        // Phase 2: Reserve separate rooms for elites.
        int randomIndex;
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

        if (Rooms.Count(r => r is BossRoom) != 1)
            throw new InvalidOperationException("Dungeon must contain exactly one Boss room.");
        
        if (Rooms.Any(r => r is BossRoom && IsEntrance(r)))
            throw new InvalidOperationException("The entrance cannot be a boss room.");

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

    private static void ValidateMonsterRoomAssignment(int bossCount, int eliteCount, int regularMonsterCount,
        int roomCount)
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

    public void AssignItemsToMonsters(List<Item> loot)
    {
        ArgumentNullException.ThrowIfNull(loot);

        var bosses = Monsters.OfType<BossMonster>().ToList();
        var elites = Monsters.OfType<EliteMonster>().ToList();

        var regularMonsters = Monsters
            .Where(monster => monster is not BossMonster && monster is not EliteMonster)
            .ToList();

        var bossRewards = loot
            .Where(item => item is Weapon or Armor)
            .ToList();

        var consumables = loot
            .OfType<Consumable>()
            .ToList();

        var valuables = loot
            .OfType<Valuable>()
            .ToList();

        // Validate the complete assignment before modifying any monsters.
        if (bosses.Count != 1)
            throw new InvalidOperationException("Dungeon must contain exactly one boss monster.");

        if (bossRewards.Count > 1)
            throw new InvalidOperationException("Dungeon cannot contain multiple boss rewards.");

        if (loot.Count != bossRewards.Count + consumables.Count + valuables.Count)
            throw new InvalidOperationException("Dungeon contains unsupported loot types.");

        if (consumables.Any(item => item.ConsumableType != ConsumableType.Health))
            throw new InvalidOperationException("Dungeon consumable loot must restore health.");

        if (loot.Distinct<Item>(ReferenceEqualityComparer.Instance).Count() != loot.Count)
            throw new InvalidOperationException("Dungeon loot contains duplicate item instances.");

        if (Monsters.Any(monster => monster.Treasure != null))
            throw new InvalidOperationException("Dungeon monsters must not have existing treasure before assignment.");

        if (consumables.Count > elites.Count)
            throw new InvalidOperationException("Not enough elite monsters for consumable assignment.");

        if (valuables.Count > regularMonsters.Count)
            throw new InvalidOperationException("Not enough regular monsters for valuable assignment.");

        // Assign the boss reward.
        if (bossRewards.Count == 1)
            bosses.Single().SetLoot(bossRewards.Single());

        // Assign healing consumables to random elites.
        AssignRandomLoot(elites, consumables);

        // Assign valuables to random regular monsters.
        AssignRandomLoot(regularMonsters, valuables);
    }

    private void AssignRandomLoot<TMonster, TItem>(
        List<TMonster> monsters, List<TItem> items)
        where TMonster : Monster
        where TItem : Item
    {
        var availableMonsters = monsters.ToList();

        foreach (var item in items)
        {
            var index = _randomProvider.Next(availableMonsters.Count);

            var monster = availableMonsters[index];

            monster.SetLoot(item);

            availableMonsters.RemoveAt(index);
        }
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