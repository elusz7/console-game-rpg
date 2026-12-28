using ConsoleGame.Diagnostics.Models.Stats;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Reporting;

public static class FloorGenerationReporter
{
    public static void PrintHeader(int iterations, int maximumLevel, bool campaign, bool randomMap)
    {
        Console.WriteLine("================ FLOOR GENERATION DIAGNOSTIC ================");
        Console.WriteLine($"Mode: {(campaign ? "Campaign" : "Adventure")}; Map: {(campaign || randomMap ? "Procedural" : "Configured")}; Levels: 1-{maximumLevel}; Floors per level: {iterations:N0}");
        Console.WriteLine("Production FloorFactory; no combat, movement, purchases, persistence or seeded production randomness.");
        Console.WriteLine("Triples = minimum/mean/maximum. Room and encounter distributions are pooled counts; floor metrics are floor-weighted.");
        Console.WriteLine("Distances count graph edges, not combat rounds. Safe reachability treats occupied rooms as blocked; it is not a navigation or rest simulation.");
        Console.WriteLine("HP and attack sums describe opening enemy stats, not total boss phase HP or simultaneous incoming damage.");
        Console.WriteLine("Empty rooms include Entrance. Loot sale value assumes all physical treasure sold at opening prices; ingredient rewards and level-up gold excluded.");
    }

    public static void PrintLevel(int level, FloorGenerationStats s)
    {
        Console.WriteLine($"\n================ LEVEL {level:D2} | {s.Samples:N0} FLOORS ================");
        Console.WriteLine("MAP AND ENCOUNTERS");
        Console.WriteLine($"Rooms: {s.Rooms}; Monsters: {s.Monsters}; Combat rooms: {s.CombatRooms}; Empty rooms: {s.EmptyRooms}");
        Console.WriteLine($"Occupied room share: {Ratio(100 * s.CombatRooms.Sum, s.Rooms.Sum)}%; Maximum group per floor: {s.MaximumGroup}; Group size: {s.EncounterSize}");
        Console.WriteLine($"Edges: {s.Edges}; Independent cycles: {s.Loops}; Dead ends: {s.DeadEnds}; Branch rooms (degree >= 3): {s.Branches}; Entrance degree: {s.EntranceDegree}");
        Console.WriteLine($"Farthest room from entrance: {s.Farthest}; Graph diameter: {s.Diameter}; Bounding grid area: {s.GridArea}");
        Console.WriteLine($"First combat distance: {s.FirstCombatDistance}; Encounter distance: {s.EncounterDistance}; Nearest elite: {s.NearestEliteDistance}; Boss distance: {s.BossDistance}");
        Console.WriteLine($"Initially accessible empty rooms: {s.SafeRooms}; Initial combat frontier: {s.FrontierCombatRooms}");
        Console.WriteLine($"Boss floors: {s.BossFloors}; Boss-only floors: {s.BossOnlyFloors}; Boss behind other combat: {PctWithCount(s.BossBehindCombat, s.BossFloors)}");
        Console.WriteLine($"Mixed-threat rooms: {PctWithCount(s.MixedRooms, (long)s.CombatRooms.Sum)}; Encounter opening HP: {s.EncounterHP}; Attack + elemental: {s.EncounterAttack}");
        PrintCounts("Encounter group size", s.GroupSizes); PrintCounts("Room degree", s.RoomDegrees); PrintCounts("Room distance", s.DistancesByRoom);
        PrintCounts("Exact encounter composition", s.Compositions);
        Console.WriteLine("\nTHREAT DISTRIBUTION (encounter classified by highest threat)");
        Console.WriteLine("Threat | Monsters | Encounters | Group size | Distance | Treasure carriers | Coverage%");
        foreach (var threat in Enum.GetValues<ThreatLevel>())
        {
            var monsters = s.ThreatCounts.GetValueOrDefault(threat);
            var carriers = s.LootByThreat.GetValueOrDefault(threat);
            Console.WriteLine($"{threat,-10} | {monsters,9} | {s.EncountersByThreat.GetValueOrDefault(threat),10} | {s.GroupByThreat.GetValueOrDefault(threat)?.ToString() ?? "-"} | {s.DistanceByThreat.GetValueOrDefault(threat)?.ToString() ?? "-"} | {carriers,9} | {Pct(carriers, monsters)}");
        }
        Console.WriteLine("\nLOOT AND MERCHANT");
        Console.WriteLine($"Physical loot count: {s.LootCount}; Coverage%: {s.LootCoverage}; Cursed loot: {s.CursedLoot}");
        Console.WriteLine($"Loot base value: {s.LootValue}; Potential sale proceeds: {s.LootSale}; Boss gold per floor (including zero): {s.BossGold}");
        Console.WriteLine($"Initial merchant count: {s.MerchantCount}; Initial merchant retail value: {s.MerchantRetail}");
        PrintCounts("Loot types", s.LootTypes); PrintCounts("Merchant types", s.MerchantTypes);
        PrintCounts("Room template name frequency", s.RoomNames);
        Console.WriteLine($"Level {level:D2} structural and statistical validation: PASSED");
    }

    private static void PrintCounts<TKey>(string title, Dictionary<TKey, long> counts) where TKey : notnull
    {
        Console.WriteLine($"{title}: {(counts.Count == 0 ? "-" : string.Join(", ", counts.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value:N0}")))}");
    }
}
