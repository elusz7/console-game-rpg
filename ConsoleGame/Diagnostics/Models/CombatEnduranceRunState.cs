using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Models;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;

namespace ConsoleGame.Diagnostics.Models;

public sealed class CombatEnduranceRunState(Player player, CombatPolicy combatPolicy, AdventureMode adventureMode, EquipmentProgressionPolicy progressionPolicy = EquipmentProgressionPolicy.Benchmark, AdaptiveProgressionOptions? options = null, bool reportProgressionDetails = false)
{
    public Player Player { get; } = player;
    public DiagnosticWorldSeedContext? World { get; init; }
    public DiagnosticWorldFingerprintHelper? WorldFingerprints { get; init; }

    public decimal ScalingWeight { get; init; }

    internal bool UsesArchetypeScaling => ScalingWeight != 0M;

    // Scoped only to a merchant visit or benchmark enchantment. Helpers retain their
    // existing signatures, including callers outside the endurance diagnostic.
    private static readonly AsyncLocal<CombatEnduranceRunState?> Active = new();
    internal static CombatEnduranceRunState? Current => Active.Value;
    internal IDisposable? ActivateShared()
    {
        if (World == null) return null;
        var previous = Active.Value;
        Active.Value = this;
        return new RestoreActive(previous);
    }

    private sealed class RestoreActive(CombatEnduranceRunState? previous) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            Active.Value = previous;
            _disposed = true;
        }
    }

    private readonly Dictionary<Monster, int> _monsterIndices = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Room, int> _roomIndices = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Item, int[]> _itemOrigins = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Item, int> _enchantmentAttempts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(int Category, string Name), int> _restockAttempts = new();

    internal IDisposable? BeginEvent(DiagnosticRandomDomain domain, params int[] key) => World?.BeginEvent(domain, key);

    internal int MonsterIndex(Monster monster) => _monsterIndices[monster];
    internal int RoomIndex(Room room) => _roomIndices[room];

    internal bool CanShareMonsterRewards => !UsesArchetypeScaling;


internal void ObserveGeneratedFloor(Floor floor)
{
    if (World == null) return;

    ArgumentNullException.ThrowIfNull(floor);

    if (ScalingWeight is < 0M or > 1M)
        throw new InvalidOperationException("Invalid endurance scaling weight.");

    if (floor.Level != FloorLevel)
        throw new InvalidOperationException("Generated floor identity mismatch.");

    for (var i = 0; i < floor.Rooms.Count; i++)
        _roomIndices.Add(floor.Rooms[i], i);

    for (var i = 0; i < floor.Monsters.Count; i++)
    {
        var monster = floor.Monsters[i];

        _monsterIndices.Add(monster, i);

        if (monster.Treasure is { } treasure)
            RegisterItem(treasure, 1, FloorLevel, i);
    }

    var stock = floor.Merchant.GetMerchantItems();

    for (var i = 0; i < stock.Count; i++)
        RegisterItem(stock[i], 2, FloorLevel, i);

    var fingerprints = WorldFingerprints
        ?? throw new InvalidOperationException("Missing endurance world fingerprint recorder.");

    var floorSeed = DiagnosticSeedGenerator.GenerateEvent(World.Scenario, DiagnosticRandomDomain.FloorGeneration, FloorLevel);

    var completeFloor = DescribeGeneratedFloor(floor);

    var completeStock = new
    {
        SourceFloorSeed = floorSeed,
        Stock = stock.Select(DescribeItem).ToArray()
    };

    if (!UsesArchetypeScaling)
    {
        fingerprints.Record(DiagnosticRandomDomain.FloorGeneration, completeFloor, FloorLevel);

        fingerprints.Record(DiagnosticRandomDomain.MerchantInitialStock, completeStock, FloorLevel);

        return;
    }

    if (AdventureMode == AdventureMode.Campaign)
    {
        fingerprints.Record(DiagnosticRandomDomain.FloorGeneration, new
        {
            SourceFloorSeed = floorSeed,
            Mode = AdventureMode,
            Identity = DescribeCampaignFloorIdentity(floor)
        }, FloorLevel);
    }
    else
    {
        // Adventure population selection depends on scaled monster statistics.
        // Validate common generation inputs without requiring identical outputs.
        fingerprints.Record(DiagnosticRandomDomain.FloorGeneration, new
        {
            SourceFloorSeed = floorSeed,
            Mode = AdventureMode,
            floor.Level,
            RandomMap = true
        }, FloorLevel);
    }

    fingerprints.RecordArchetypeSpecific(DiagnosticRandomDomain.FloorGeneration,
        completeFloor, Player.ArchetypeId, ScalingWeight, FloorLevel);

    // Initial stock is generated within the production floor-generation scope.
    // Earlier scaling-dependent random consumption can affect the resulting stock.
    fingerprints.Record(DiagnosticRandomDomain.MerchantInitialStock, new
    {
        SourceFloorSeed = floorSeed,
        Mode = AdventureMode,
        floor.Level
    }, FloorLevel);

    fingerprints.RecordArchetypeSpecific(DiagnosticRandomDomain.MerchantInitialStock,
        completeStock, Player.ArchetypeId, ScalingWeight, FloorLevel);
}

private object DescribeGeneratedFloor(Floor floor) => new
{
    floor.Level,
    floor.IsBossOnlyFloor,

    Rooms = floor.Rooms.Select(DescribeRoom).ToArray(),

    Monsters = floor.Monsters.Select(monster => new
    {
        Opponent = DiagnosticSharedBattleScenario.DescribeOpponent(monster),
        Treasure = DescribeItem(monster.Treasure)
    }).ToArray(),

    Loot = floor.Loot.Select(DescribeItem).ToArray()
};



private object DescribeCampaignFloorIdentity(Floor floor) => new
{
    floor.Level,
    floor.IsBossOnlyFloor,

    Rooms = floor.Rooms.Select(DescribeRoom).ToArray(),

    Monsters = floor.Monsters.Select(DiagnosticSharedBattleScenario.DescribeOpponentIdentity).ToArray()
};



private object DescribeRoom(Room room) => new
{
    room.Id,
    room.Name,
    room.Description,

    North = ConnectionIndex(room.North),
    South = ConnectionIndex(room.South),
    East = ConnectionIndex(room.East),
    West = ConnectionIndex(room.West),

    Monsters = room.Monsters.Select(MonsterIndex).ToArray()
};



    private int? ConnectionIndex(Room? room) => room == null ? null : RoomIndex(room);

    internal static object? DescribeItem(Item? item) => item == null ? null : new
    {
        item.Name, item.Description, item.ItemType, item.RequiredLevel, item.Durability, item.Value, item.Weight,
        Weapon = item is Weapon w ? new { w.AttackPower, w.DamageType, Cursed = w.IsCursed() } : null,
        Armor = item is Armor a ? new { a.DefensePower, a.Resistance, a.ArmorType, Cursed = a.IsCursed() } : null,
        Consumable = item is Consumable c ? new { c.Power, c.ConsumableType } : null
    };

    internal void RegisterItem(Item item, params int[] origin)
    {
        if (World == null) return;
        _itemOrigins.Add(item, origin);
    }

    // The production restock excludes the purchased template name, so the name
    // must be part of the event identity as well as the actual eligibility category.
    internal void Restock(Floor floor, Item purchased)
    {
        if (World == null) { floor.Merchant.RestockPurchasedItem(purchased, floor.Level); return; }
        if (floor.Level != FloorLevel) throw new InvalidOperationException("Merchant floor identity mismatch.");
        var category = purchased switch
        {
            Weapon w => 100 + (int)w.DamageType,
            Armor => 200,
            Consumable c => 300 + (int)c.ConsumableType,
            _ => 400
        };
        var identity = (category, purchased.Name);
        var attempt = _restockAttempts.GetValueOrDefault(identity);
        _restockAttempts[identity] = checked(attempt + 1);
        int[] key = [FloorLevel, category, attempt, .. purchased.Name.Select(ch => (int)ch)];
        var count = floor.Merchant.GetMerchantItems().Count;
        using (BeginEvent(DiagnosticRandomDomain.MerchantRestock, key)) floor.Merchant.RestockPurchasedItem(purchased, floor.Level);
        var stock = floor.Merchant.GetMerchantItems();
        if (stock.Count != count && stock.Count != count + 1) throw new InvalidOperationException("Unexpected targeted restock mutation.");
        var replacement = stock.Count == count + 1 ? stock[^1] : null;
        if (replacement != null) RegisterItem(replacement, [3, .. key]);
        WorldFingerprints!.Record(DiagnosticRandomDomain.MerchantRestock, DescribeItem(replacement), key);
    }

    internal IDisposable? BeginEnchantment(Item item)
    {
        if (World == null) return null;
        if (!_itemOrigins.TryGetValue(item, out var origin)) throw new InvalidOperationException("Shared enchantment item has no generation identity.");
        var attempt = _enchantmentAttempts.GetValueOrDefault(item);
        _enchantmentAttempts[item] = checked(attempt + 1);
        // An item's origin is independent of the order other items are enchanted.
        return BeginEvent(DiagnosticRandomDomain.Enchantment, [FloorLevel, attempt, .. origin]);
    }

    public CombatPolicy CombatPolicy { get; } = combatPolicy;
    public AdventureMode AdventureMode { get; } = adventureMode;

    public EquipmentProgressionPolicy ProgressionPolicy { get; } = progressionPolicy;
    public AdaptiveProgressionOptions Options { get; } = options ?? new();

    public bool ReportProgressionDetails { get; } = reportProgressionDetails || progressionPolicy == EquipmentProgressionPolicy.Adaptive;

    public Dictionary<Item, int> PreviousFloorEquipment { get; } = new(ReferenceEqualityComparer.Instance);

    public int FloorLevel { get; private set; }
    public bool EnchantmentAttempted { get; set; }

    public RuneProgressionState? RuneProgression { get; set; }

    public HashSet<Weapon> EnchantedWeapons { get; } = new(ReferenceEqualityComparer.Instance);

    public void BeginFloor(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        FloorLevel = level;
        _monsterIndices.Clear();
        _roomIndices.Clear();
        _restockAttempts.Clear();
        // Retain origins and attempt counts for items carried across floors only.
        if (World != null)
        {
            var owned = Player.Inventory.Items.ToHashSet(ReferenceEqualityComparer.Instance);
            foreach (var item in _itemOrigins.Keys.Where(item => !owned.Contains(item)).ToArray())
            {
                _itemOrigins.Remove(item);
                _enchantmentAttempts.Remove(item);
            }
        }
        EnchantmentAttempted = false;

        RuneProgression?.CraftedThisFloor = false;
    }
}