using ConsoleGame.Models;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticFloorGraphHelper;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;
using Money = ConsoleGame.Diagnostics.Models.DiagnosticDecimalMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class FloorGenerationStats
{
    public readonly Metric Rooms = new(), Monsters = new(), CombatRooms = new(), EmptyRooms = new(), MaximumGroup = new();
    public readonly Metric Edges = new(), Loops = new(), DeadEnds = new(), Branches = new(), EntranceDegree = new(), Farthest = new(), Diameter = new(), GridArea = new();
    public readonly Metric FirstCombatDistance = new(), BossDistance = new(), NearestEliteDistance = new(), SafeRooms = new(), FrontierCombatRooms = new();
    public readonly Metric EncounterSize = new(), EncounterDistance = new(), EncounterHP = new(), EncounterAttack = new(), LootCount = new(), LootCoverage = new(), MerchantCount = new();
    public readonly Money LootValue = new(), LootSale = new(), BossGold = new(), MerchantRetail = new();
    public readonly Dictionary<int, long> GroupSizes = new(), DistancesByRoom = new(), RoomDegrees = new();
    public readonly Dictionary<string, long> Compositions = new(), RoomNames = new(), LootTypes = new(), MerchantTypes = new();
    public readonly Dictionary<ThreatLevel, long> ThreatCounts = new(), LootByThreat = new(), EncountersByThreat = new();
    public readonly Dictionary<ThreatLevel, Metric> DistanceByThreat = new(), GroupByThreat = new();
    public int Samples => Rooms.Count;
    public int BossFloors, BossOnlyFloors, MixedRooms, BossBehindCombat, CursedLoot;

    public void Add(Floor floor, Room entrance)
    {
        var distances = Distances(entrance);
        var coordinates = Coordinates(entrance);
        var safe = Distances(entrance, r => r.Monsters.Count == 0);
        var frontier = new HashSet<Room>(ReferenceEqualityComparer.Instance);
        foreach (var room in safe.Keys)
            foreach (var neighbor in room.GetConnections().Values.Where(r => r.Monsters.Count > 0)) frontier.Add(neighbor);
        var occupied = floor.Rooms.Where(r => r.Monsters.Count > 0).ToList();
        var degrees = floor.Rooms.Select(r => r.GetConnections().Count).ToList();
        var edges = degrees.Sum() / 2;
        Rooms.Add(floor.Rooms.Count); Monsters.Add(floor.Monsters.Count); CombatRooms.Add(occupied.Count);
        EmptyRooms.Add(floor.Rooms.Count - occupied.Count); MaximumGroup.Add(occupied.Max(r => r.Monsters.Count));
        Edges.Add(edges); Loops.Add(edges - floor.Rooms.Count + 1); DeadEnds.Add(degrees.Count(d => d == 1));
        Branches.Add(degrees.Count(d => d >= 3)); EntranceDegree.Add(entrance.GetConnections().Count);
        Farthest.Add(distances.Values.Max()); Diameter.Add(floor.Rooms.Max(r => Distances(r).Values.Max()));
        GridArea.Add((long)(coordinates.Values.Max(p => p.X) - coordinates.Values.Min(p => p.X) + 1) * (coordinates.Values.Max(p => p.Y) - coordinates.Values.Min(p => p.Y) + 1));
        SafeRooms.Add(safe.Count); FrontierCombatRooms.Add(frontier.Count);
        FirstCombatDistance.Add(occupied.Min(r => distances[r]));
        var elites = occupied.Where(r => r.Monsters.Any(m => m is EliteMonster)).ToList();
        if (elites.Count > 0) NearestEliteDistance.Add(elites.Min(r => distances[r]));
        var boss = floor.Monsters.OfType<BossMonster>().SingleOrDefault();
        if (boss != null)
        {
            BossFloors++; BossDistance.Add(distances[boss.Room!]);
            if (!frontier.Contains(boss.Room!)) BossBehindCombat++;
        }
        if (floor.IsBossOnlyFloor) BossOnlyFloors++;
        BossGold.Add(boss?.CalculateGoldReward(floor.IsBossOnlyFloor) ?? 0m);
        foreach (var room in floor.Rooms)
        {
            Increment(RoomNames, room.Name); Increment(RoomDegrees, room.GetConnections().Count); Increment(DistancesByRoom, distances[room]);
            if (room.Monsters.Count == 0) continue;
            var threat = room.Monsters.Max(m => m.ThreatLevel);
            var size = room.Monsters.Count;
            var composition = string.Join("+", room.Monsters.GroupBy(m => m.ThreatLevel).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"));
            if (room.Monsters.Select(m => m.ThreatLevel).Distinct().Count() > 1) MixedRooms++;
            Increment(GroupSizes, size); Increment(Compositions, composition); Increment(EncountersByThreat, threat);
            Get(DistanceByThreat, threat).Add(distances[room]); Get(GroupByThreat, threat).Add(size);
            EncounterSize.Add(size); EncounterDistance.Add(distances[room]);
            EncounterHP.Add(room.Monsters.Sum(m => (long)m.MaxHealth));
            EncounterAttack.Add(room.Monsters.Sum(m => (long)m.AttackPower + (m.ElementalPower ?? 0)));
        }
        foreach (var monster in floor.Monsters)
        {
            Increment(ThreatCounts, monster.ThreatLevel);
            if (monster.Treasure != null) Increment(LootByThreat, monster.ThreatLevel);
        }
        LootCount.Add(floor.Loot.Count); LootCoverage.Add(100.0M * floor.Loot.Count / floor.Monsters.Count);
        LootValue.Add(floor.Loot.Sum(i => i.Value)); LootSale.Add(floor.Loot.Sum(i => i.GetSellPrice()));
        foreach (var item in floor.Loot) Increment(LootTypes, item.GetType().Name);
        CursedLoot += floor.Loot.Count(i => i is Weapon w && w.IsCursed() || i is Armor a && a.IsCursed());
        var stock = floor.Merchant.GetMerchantItems();
        MerchantCount.Add(stock.Count); MerchantRetail.Add(stock.Sum(i => i.GetBuyPrice()));
        foreach (var item in stock) Increment(MerchantTypes, item.GetType().Name);
    }

    public void Validate(int iterations)
    {
        Metric[] floorMetrics = [Rooms, Monsters, CombatRooms, EmptyRooms, MaximumGroup, Edges, Loops, DeadEnds, Branches, EntranceDegree, Farthest, Diameter, GridArea, FirstCombatDistance, SafeRooms, FrontierCombatRooms, LootCount, LootCoverage, MerchantCount];
        if (floorMetrics.Any(m => m.Count != iterations) || LootValue.Count != iterations || LootSale.Count != iterations || BossGold.Count != iterations || MerchantRetail.Count != iterations)
            throw new InvalidOperationException("Floor sample counts do not reconcile.");
        if (Rooms.Sum != CombatRooms.Sum + EmptyRooms.Sum || Rooms.Sum != RoomNames.Values.Sum() || Rooms.Sum != RoomDegrees.Values.Sum() || Rooms.Sum != DistancesByRoom.Values.Sum())
            throw new InvalidOperationException("Room counts do not reconcile.");
        if (Edges.Sum != Rooms.Sum - Samples + Loops.Sum || 2 * Edges.Sum != RoomDegrees.Sum(p => (long)p.Key * p.Value))
            throw new InvalidOperationException("Graph edge counts do not reconcile.");
        if (Monsters.Sum != ThreatCounts.Values.Sum() || Monsters.Sum != GroupSizes.Sum(p => (long)p.Key * p.Value) || Monsters.Sum != EncounterSize.Sum)
            throw new InvalidOperationException("Monster counts do not reconcile.");
        if (CombatRooms.Sum != GroupSizes.Values.Sum() || CombatRooms.Sum != Compositions.Values.Sum() || CombatRooms.Sum != EncountersByThreat.Values.Sum() || CombatRooms.Sum != EncounterSize.Count || EncounterDistance.Count != EncounterSize.Count || EncounterHP.Count != EncounterSize.Count || EncounterAttack.Count != EncounterSize.Count)
            throw new InvalidOperationException("Encounter counts do not reconcile.");
        foreach (var (threat, count) in EncountersByThreat)
            if (DistanceByThreat[threat].Count != count || GroupByThreat[threat].Count != count) throw new InvalidOperationException("Threat encounter samples do not reconcile.");
        if (LootCount.Sum != LootByThreat.Values.Sum() || LootCount.Sum != LootTypes.Values.Sum() || MerchantCount.Sum != MerchantTypes.Values.Sum() || CursedLoot > LootCount.Sum)
            throw new InvalidOperationException("Loot/merchant counts do not reconcile.");
        if (BossDistance.Count != BossFloors || BossFloors != ThreatCounts.GetValueOrDefault(ThreatLevel.Boss) || BossOnlyFloors > BossFloors || BossBehindCombat > BossFloors || MixedRooms > CombatRooms.Sum)
            throw new InvalidOperationException("Conditional floor counts do not reconcile.");
        if (SafeRooms.Minimum < 1 || FirstCombatDistance.Minimum < 1 || Loops.Minimum < 0 || LootCoverage.Maximum > 100 || FrontierCombatRooms.Minimum < 1)
            throw new InvalidOperationException("Invalid floor metrics.");
    }
}
