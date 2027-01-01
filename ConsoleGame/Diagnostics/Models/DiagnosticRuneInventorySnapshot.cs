using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

/// <summary>Scalar availability snapshot; rebuild after rune inventory mutations.</summary>
internal sealed class DiagnosticRuneInventorySnapshot
{
    private readonly record struct Availability(long Tier1, long Tier2, long Tier3)
    {
        public Availability Add(int tier, long value) => tier switch
        {
            1 => this with { Tier1 = checked(Tier1 + value) },
            2 => this with { Tier2 = checked(Tier2 + value) },
            3 => this with { Tier3 = checked(Tier3 + value) },
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };
        public long Through(int tier) => tier < 1 ? 0 : tier == 1 ? Tier1 : tier == 2 ? checked(Tier1 + Tier2) : checked(Tier1 + Tier2 + Tier3);
    }
    private readonly Dictionary<int, Availability> _available = new();
    private readonly Dictionary<(ElementType Element, string RuneType), RarityLevel>? _highestOwnedRarity;
    private readonly Dictionary<(int RuneId, ElementType Element, string RuneType), (int HighestEquippedTier, long AvailableEquivalent)>? _specialized;

    public DiagnosticRuneInventorySnapshot(IEnumerable<InventoryRune> runes) : this(runes, includeSpecialization: true) { }

    internal DiagnosticRuneInventorySnapshot(IEnumerable<InventoryRune> runes, bool includeSpecialization)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.RuneInventorySnapshotBuild, allocations: true);
        ArgumentNullException.ThrowIfNull(runes);
        DiagnosticProfiler.Add(ProfileCount.RuneInventorySnapshots);
        if (includeSpecialization)
        {
            _highestOwnedRarity = new();
            _specialized = new();
        }
        foreach (var entry in runes)
        {
            var available = entry.GetNumberOfUnequippedCopies();
            var equivalent = (long)available * GetTierEquivalent(entry.Tier);
            _available[entry.RuneId] = _available.GetValueOrDefault(entry.RuneId).Add(entry.Tier, equivalent);
            if (entry.Quantity <= 0 || _highestOwnedRarity == null || _specialized == null) continue;
            // Adaptive availability only needs the scalar ID and quantities, not the EF navigation.
            var rune = entry.Rune;
            var type = (rune.Element, rune.RuneType);
            if (!_highestOwnedRarity.TryGetValue(type, out var rarity) || rarity < rune.Rarity)
                _highestOwnedRarity[type] = rune.Rarity;
            var key = (entry.RuneId, rune.Element, rune.RuneType);
            var previous = _specialized.GetValueOrDefault(key);
            _specialized[key] = (entry.Quantity > available ? Math.Max(previous.HighestEquippedTier, entry.Tier) : previous.HighestEquippedTier,
                checked(previous.AvailableEquivalent + equivalent));
        }
    }

    public bool OwnsHigherRarity(Rune rune) => (_highestOwnedRarity ?? throw new InvalidOperationException("Specialization was not captured.")).TryGetValue((rune.Element, rune.RuneType), out var rarity) && rarity > rune.Rarity;
    public (int HighestEquippedTier, long AvailableEquivalent) GetSpecializedAvailability(Rune rune) => (_specialized ?? throw new InvalidOperationException("Specialization was not captured.")).GetValueOrDefault((rune.Id, rune.Element, rune.RuneType));
    public long GetAvailableEquivalentCopies(int runeId, int targetTier) => _available.GetValueOrDefault(runeId).Through(targetTier);

    internal static int GetTierEquivalent(int tier) => tier switch
    {
        1 => 1, 2 => 3, 3 => 9, _ => throw new ArgumentOutOfRangeException(nameof(tier))
    };
}
