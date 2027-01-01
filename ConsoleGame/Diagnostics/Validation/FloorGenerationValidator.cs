using ConsoleGame.Models;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticFloorGraphHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class FloorGenerationValidator
{
    public static Room ValidateFloor(Floor floor, int level, bool campaign, bool randomMap, int templateCount)
    {
        void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        Require(floor.Level == level, "Incorrect floor level.");
        var rooms = new HashSet<Room>(floor.Rooms, ReferenceEqualityComparer.Instance);
        Require(rooms.Count == floor.Rooms.Count, "Duplicate room instance.");
        Require(rooms.Count >= 2 && rooms.Count <= templateCount, "Invalid room count.");
        if (campaign || randomMap)
            Require(rooms.Count <= Math.Min(templateCount, Math.Min(level * 3L, templateCount) + 2), "Procedural room limit exceeded.");
        var entrances = floor.Rooms.Where(r => string.Equals(r.Name, "Entrance", StringComparison.OrdinalIgnoreCase)).ToList();
        Require(entrances.Count == 1 && entrances[0].Name == "Entrance", "Expected exactly one production-compatible Entrance.");
        var entrance = entrances[0];
        Require(entrance.Monsters.Count == 0, "Entrance contains monsters.");
        Require(floor.Rooms.Where(r => r.Id > 0).Select(r => r.Id).Distinct().Count() == floor.Rooms.Count(r => r.Id > 0), "Duplicate persisted room identity.");
        foreach (var room in rooms)
        {
            var neighbors = new HashSet<Room>(ReferenceEqualityComparer.Instance);
            foreach (var (direction, next) in room.GetConnections())
            {
                Require(rooms.Contains(next) && !ReferenceEquals(room, next), $"Invalid connection: {room.Name}/{direction}.");
                Require(neighbors.Add(next), $"Multiple directions to same neighbor: {room.Name}.");
                Require(next.GetConnections().TryGetValue(Reverse(direction), out var back) && ReferenceEquals(back, room), $"Nonreciprocal connection: {room.Name}/{direction}.");
            }
            if (!campaign && !randomMap)
                Require(room.NorthId == room.North?.Id && room.SouthId == room.South?.Id && room.EastId == room.East?.Id && room.WestId == room.West?.Id, $"Configured connection IDs disagree: {room.Name}.");
        }
        Require(Distances(entrance).Count == rooms.Count, "Unreachable rooms.");
        Require(Coordinates(entrance).Count == rooms.Count, "Incomplete coordinate graph.");
        var monsters = new HashSet<Monster>(floor.Monsters, ReferenceEqualityComparer.Instance);
        Require(monsters.Count > 0 && monsters.Count == floor.Monsters.Count, "Empty or duplicate monster population.");
        var assigned = new HashSet<Monster>(ReferenceEqualityComparer.Instance);
        foreach (var room in rooms)
        {
            Require(!room.Monsters.Any(m => m is BossMonster or EliteMonster) || room.Monsters.Count == 1, $"Boss/elite not isolated: {room.Name}.");
            foreach (var monster in room.Monsters)
            {
                Require(monsters.Contains(monster) && assigned.Add(monster), "Unknown or multiply assigned monster.");
                Require(ReferenceEquals(monster.Room, room), "Monster room reference mismatch.");
                Require(monster.Level == level && monster.CurrentHealth > 0 && monster.CurrentHealth <= monster.MaxHealth, "Invalid opening monster state.");
                Require(Enum.IsDefined(monster.ThreatLevel), "Invalid monster threat.");
                Require((monster is BossMonster) == (monster.ThreatLevel == ThreatLevel.Boss) && (monster is EliteMonster) == (monster.ThreatLevel == ThreatLevel.Elite), "Monster runtime type and threat disagree.");
                Require(!monster.IngredientsLooted && !monster.TreasureLooted, "New monster already looted.");
                if (monster is BossMonster boss) Require(boss.CurrentPhase == 1 && !boss.GoldLooted, "Invalid opening boss state.");
            }
        }
        Require(assigned.SetEquals(monsters), "Unassigned monsters.");
        var bosses = floor.Monsters.Count(m => m is BossMonster);
        Require(bosses == (campaign && level is 10 or 15 or 20 ? 1 : 0), "Unexpected boss population.");
        Require(floor.IsBossOnlyFloor == (bosses == 1 && monsters.Count == 1), "Incorrect boss-only flag.");
        if (campaign && level == 10) Require(floor.IsBossOnlyFloor, "Level 10 is not boss-only.");
        var loot = new HashSet<Item>(floor.Loot, ReferenceEqualityComparer.Instance);
        Require(loot.Count == floor.Loot.Count, "Duplicate loot instance.");
        var treasure = new HashSet<Item>(ReferenceEqualityComparer.Instance);
        foreach (var monster in monsters)
            if (monster.Treasure is { } item)
                Require(loot.Contains(item) && treasure.Add(item) && ReferenceEquals(item.Monster, monster), "Unknown, multiply assigned or mismatched treasure.");
        Require(treasure.SetEquals(loot), "Unassigned loot.");
        var stock = new HashSet<Item>(ReferenceEqualityComparer.Instance);
        foreach (var item in floor.Merchant.GetMerchantItems())
            Require(stock.Add(item) && !loot.Contains(item), "Duplicate merchant instance or shared loot/stock instance.");
        Require(!floor.Merchant.HasMetMerchant && !floor.Merchant.HasReceivedStarterPack, "New floor already has merchant history.");
        return entrance;
    }
}
