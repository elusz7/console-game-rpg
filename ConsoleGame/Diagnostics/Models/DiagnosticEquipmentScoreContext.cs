using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentInvestmentHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

/// <summary>
/// Player/context-local score cache. Refresh before each selection or read-only batch and
/// after an equipment mutation. Candidate values are read live; durability and eligibility
/// are deliberately left to the callers. Never share between players or planning contexts.
/// </summary>
public sealed class DiagnosticEquipmentScoreContext
{
    private const int MaximumEntries = 512;
    private readonly Player _player;
    private readonly EquipmentInvestmentContext _context;
    private EquippedArmorState[]? _armor;
    private decimal _defenseBonus, _resistanceBonus;
    private readonly Dictionary<ArmorType, SlotState> _slots = new();
    private readonly Dictionary<WeaponKey, decimal> _weapons = new();

    private readonly record struct EquippedArmorState(ArmorType Slot, ArmorProjection Projection);
    private readonly record struct ArmorKey(int Defense, int Resistance, int RunePower, ElementType? Element);
    private readonly record struct WeaponKey(decimal Bonus, int Attack, int RunePower, ElementType? Element, DamageType Type);

    private sealed class SlotState(ArmorProjection[] without, decimal defense, decimal resistance,
        Dictionary<ElementType, int> powers, decimal[] standard, decimal[] elemental)
    {
        public ArmorProjection[] Without { get; } = without;
        public decimal Defense { get; } = defense;
        public decimal Resistance { get; } = resistance;
        public Dictionary<ElementType, int> Powers { get; } = powers;
        public decimal[] Standard { get; } = standard;
        public decimal[] Elemental { get; } = elemental;
        public Dictionary<ArmorKey, decimal> Scores { get; } = new();
    }

    public DiagnosticEquipmentScoreContext(Player player, EquipmentInvestmentContext context)
    {
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    internal void Validate(Player player, EquipmentInvestmentContext context)
    {
        if (!ReferenceEquals(_player, player) || !ReferenceEquals(_context, context))
            throw new ArgumentException("Equipment score context belongs to a different player or planning context.");
    }

    /// <summary>Refresh the live usable armor snapshot. Ordinary wear does not affect a score
    /// until it changes usability, rune power, or another captured combat statistic.</summary>
    public void Refresh()
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.EquipmentScoreStateBuild);
        var next = GetEquippedArmor(_player).Select(a => new EquippedArmorState(a.ArmorType, Project(a) with { Durability = 0 })).ToArray();
        var defense = _player.Archetype.DefenseBonus;
        var resistance = _player.Archetype.ResistanceBonus;
        if (_armor != null && _defenseBonus == defense && _resistanceBonus == resistance && _armor.SequenceEqual(next)) return;
        if (_slots.Count > 0)
        {
            _slots.Clear();
            DiagnosticProfiler.Add(ProfileCount.ArmorScoreCacheInvalidations);
        }
        _armor = next;
        _defenseBonus = defense;
        _resistanceBonus = resistance;
    }

    public decimal GetWeaponScore(Weapon candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var bonus = GetIntrinsicWeaponAttackBonus(_player.Archetype, candidate.DamageType);
        var key = new WeaponKey(bonus, candidate.AttackPower, candidate.GetEquippedRuneElementalPower(),
            candidate.EquippedRune?.InventoryRune.Rune.Element, candidate.DamageType);
        if (_weapons.TryGetValue(key, out var score))
        {
            DiagnosticProfiler.Add(ProfileCount.WeaponScoreCacheHits);
            return score;
        }
        DiagnosticProfiler.Add(ProfileCount.WeaponScoreCacheMisses);
        using var profile = DiagnosticProfiler.Measure(ProfileArea.WeaponScore);
        var weapon = Project(candidate);
        score = _context.Samples.Sum(s => s.Weight * Outgoing(_player, weapon, s)) / _context.TotalWeight;
        if (_weapons.Count >= MaximumEntries)
        {
            _weapons.Clear();
            DiagnosticProfiler.Add(ProfileCount.EquipmentScoreCapacityResets);
        }
        _weapons.Add(key, score);
        return score;
    }

    public decimal GetArmorScore(Armor candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (_armor == null) Refresh();
        if (!_slots.TryGetValue(candidate.ArmorType, out var state))
        {
            state = BuildSlot(candidate.ArmorType);
            _slots.Add(candidate.ArmorType, state);
        }
        var key = new ArmorKey(candidate.DefensePower, candidate.Resistance, candidate.GetEquippedRuneElementalPower(),
            candidate.EquippedRune?.InventoryRune.Rune.Element);
        if (state.Scores.TryGetValue(key, out var score))
        {
            DiagnosticProfiler.Add(ProfileCount.ArmorScoreCacheHits);
            return score;
        }
        DiagnosticProfiler.Add(ProfileCount.ArmorScoreCacheMisses);
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ArmorScore);
        var including = state.Without.Append(Project(candidate)).ToArray();
        var (d1, r1) = EffectiveMitigation(_player, including);
        var reuseStandard = d1 == state.Defense && r1 == state.Resistance;
        var reuseElemental = key.RunePower == 0 || !key.Element.HasValue;
        var powers = state.Powers;
        if (!reuseElemental && key.Element.HasValue && powers.ContainsKey(key.Element.Value))
        {
            powers = new Dictionary<ElementType, int>(powers);
            powers[key.Element.Value] = checked(powers[key.Element.Value] + key.RunePower);
        }
        else reuseElemental = true;
        decimal weightedGain = 0M;
        for (var i = 0; i < _context.Samples.Count; i++)
        {
            var sample = _context.Samples[i];
            var standard = reuseStandard ? state.Standard[i] : GetRoundedStandardIncoming(sample, d1, r1);
            var elemental = reuseElemental ? state.Elemental[i] : GetRoundedElementalIncoming(sample, powers);
            // Match Incoming(without) - Incoming(including), including decimal operation order.
            var before = sample.EnemyElementalDamage <= 0M ? state.Standard[i] : state.Standard[i] + state.Elemental[i];
            var after = sample.EnemyElementalDamage <= 0M ? standard : standard + elemental;
            weightedGain += sample.Weight * (before - after);
        }
        DiagnosticProfiler.Add(ProfileCount.ArmorScoreSamplesComputed, _context.Samples.Count);
        DiagnosticProfiler.Add(ProfileCount.ArmorScoreBaselineSamplesReused, _context.Samples.Count);
        score = weightedGain / _context.TotalWeight + 0.01M * (d1 - state.Defense + r1 - state.Resistance);
        if (state.Scores.Count >= MaximumEntries)
        {
            state.Scores.Clear();
            DiagnosticProfiler.Add(ProfileCount.EquipmentScoreCapacityResets);
        }
        state.Scores.Add(key, score);
        return score;
    }

    private SlotState BuildSlot(ArmorType slot)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ArmorScoreSlotBuild);
        var without = _armor!.Where(a => a.Slot != slot).Select(a => a.Projection).ToArray();
        var (defense, resistance) = EffectiveMitigation(_player, without);
        var powers = BuildElementalRunePowers(without);
        var standard = new decimal[_context.Samples.Count];
        var elemental = new decimal[standard.Length];
        for (var i = 0; i < standard.Length; i++)
        {
            var sample = _context.Samples[i];
            standard[i] = GetRoundedStandardIncoming(sample, defense, resistance);
            elemental[i] = GetRoundedElementalIncoming(sample, powers);
        }
        DiagnosticProfiler.Add(ProfileCount.ArmorScoreBaselineSamplesComputed, standard.Length);
        return new SlotState(without, defense, resistance, powers, standard, elemental);
    }
}
