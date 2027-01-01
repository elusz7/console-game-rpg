using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentInvestmentHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

/// <summary>Single read-only candidate batch. Discard before any player, equipment, inventory or planning mutation.</summary>
public sealed class DiagnosticLoadoutAssessmentContext
{
    private readonly Player _player;
    private readonly EquipmentInvestmentContext _context;
    private readonly int _targetDurability;
    private DiagnosticEquipmentScoreContext? _scoreContext;
    internal DiagnosticEquipmentScoreContext ScoreContext => _scoreContext ??= new DiagnosticEquipmentScoreContext(_player, _context);
    private Loadout? _baselineLoadout;
    private EquipmentCombatProjection? _baseline;
    private OffensiveSample[]? _baselineOffense;
    private decimal[]? _baselineStandard;
    private decimal[]? _baselineElemental;
    private readonly Dictionary<Item, Dictionary<(int Attack, int Defense, int Resistance), EquipmentCombatProjection>> _enchantments = new(ReferenceEqualityComparer.Instance);
    private readonly record struct OffensiveSample(decimal Hit, decimal Turns, decimal EnemyActions);

    public DiagnosticLoadoutAssessmentContext(Player player, EquipmentInvestmentContext investmentContext, int targetDurability)
    {
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _context = investmentContext ?? throw new ArgumentNullException(nameof(investmentContext));
        _targetDurability = targetDurability;
    }

    internal void Validate(Player player, EquipmentInvestmentContext context, int targetDurability)
    {
        if (!ReferenceEquals(_player, player) || !ReferenceEquals(_context, context) || _targetDurability != targetDurability)
            throw new ArgumentException("Assessment context belongs to a different investment batch.");
    }

    public EquipmentCombatProjection GetBaseline()
    {
        if (_baseline != null)
        {
            DiagnosticProfiler.Add(ProfileCount.BaselineAssessmentCacheHits);
            return _baseline;
        }
        DiagnosticProfiler.Add(ProfileCount.BaselineAssessmentCacheMisses);
        using var profile = DiagnosticProfiler.Measure(ProfileArea.BaselineAssessment);
        using var build = DiagnosticProfiler.Measure(ProfileArea.LoadoutAssessmentContextBuild, allocations: true);
        _baselineLoadout = Capture(_player);
        _baseline = AssessProjection(_baselineLoadout, false, false, false, false);
        return _baseline;
    }

    public EquipmentCombatProjection ProjectEnchantment(Item item, EnchantmentGainOutcome gain)
    {
        var baseline = _baseline ?? GetBaseline();
        if (gain.TotalGain == 0) return baseline;
        if (!_enchantments.TryGetValue(item, out var projections))
            _enchantments.Add(item, projections = new());
        var key = (gain.AttackGain, gain.DefenseGain, gain.ResistanceGain);
        if (projections.TryGetValue(key, out var result))
        {
            DiagnosticProfiler.Add(ProfileCount.LoadoutProjectionCacheHits);
            return result;
        }
        DiagnosticProfiler.Add(ProfileCount.LoadoutProjectionCacheMisses);
        var original = _baselineLoadout!;
        var weapon = original.Weapon;
        var armor = original.Armor;
        var weaponChanged = weapon != null && ReferenceEquals(weapon.Item, item) && gain.AttackGain != 0;
        if (weaponChanged && weapon != null) weapon = weapon with { Attack = checked(weapon.Attack + gain.AttackGain) };
        var armorChanged = armor.Any(a => ReferenceEquals(a.Item, item)) && (gain.DefenseGain != 0 || gain.ResistanceGain != 0);
        if (armorChanged)
        {
            var projected = new ArmorProjection[armor.Count];
            for (var i = 0; i < projected.Length; i++)
            {
                var a = armor[i];
                projected[i] = ReferenceEquals(a.Item, item) ? a with { Defense = checked(a.Defense + gain.DefenseGain), Resistance = checked(a.Resistance + gain.ResistanceGain) } : a;
            }
            armor = projected;
        }
        result = AssessProjection(new Loadout(weapon, armor, original.BackupDurability), !weaponChanged, !armorChanged, true, true);
        projections.Add(key, result);
        return result;
    }

    public void ReleaseEnchantmentProjections(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        _enchantments.Remove(item);
    }

    public EquipmentCombatProjection ProjectReplacement(Item replacement, Item? removeFromInventory)
    {
        _ = _baseline ?? GetBaseline();
        // Keep original replacement capture semantics, including compatible backup exclusion and armor slot ordering.
        var projected = Capture(_player, replacement, removeFromInventory);
        var original = _baselineLoadout!;
        var reuseOffense = replacement is Armor;
        var reuseDefense = replacement is Weapon;
        var reuseElemental = reuseDefense || Elements.All(element => TotalRunePower(original.Armor, element) == TotalRunePower(projected.Armor, element));
        return AssessProjection(projected, reuseOffense, reuseDefense, reuseElemental, false);
    }

    private static int TotalRunePower(IReadOnlyList<ArmorProjection> armor, ElementType element)
    {
        var sum = 0;
        foreach (var a in armor)
            if (a.Element == element) sum = checked(sum + a.RunePower);
        return sum;
    }

    private OffensiveSample[] BuildOffense(WeaponProjection? weapon)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.OffensiveProjection);
        var result = new OffensiveSample[_context.Samples.Count];
        DiagnosticProfiler.Add(ProfileCount.OffensiveSamplesComputed, result.Length);
        for (var i = 0; i < result.Length; i++)
        {
            var sample = _context.Samples[i];
            var hit = Outgoing(_player, weapon, sample);
            var fractional = hit <= 0M ? 100M : Math.Clamp(sample.EnemyHealth / hit, 1M, 100M);
            var turns = 0.65M * Math.Ceiling(fractional) + 0.35M * fractional;
            result[i] = new OffensiveSample(hit, turns, Math.Max(0M, turns - 1M + sample.EnemyActsFirstProbability));
        }
        return result;
    }

    private decimal[] BuildStandard(decimal defense, decimal resistance)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.DefensiveProjection);
        var result = new decimal[_context.Samples.Count];
        DiagnosticProfiler.Add(ProfileCount.DefensiveSamplesComputed, result.Length);
        for (var i = 0; i < result.Length; i++)
        {
            var sample = _context.Samples[i];
            result[i] = GetRoundedStandardIncoming(sample, defense, resistance);
        }
        return result;
    }

    private decimal[] BuildElemental(IReadOnlyList<ArmorProjection> armor)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.ElementalMitigationProjection);
        var powers = BuildElementalRunePowers(armor);
        var result = new decimal[_context.Samples.Count];
        DiagnosticProfiler.Add(ProfileCount.ElementalSamplesComputed, result.Length);
        for (var i = 0; i < result.Length; i++)
        {
            var sample = _context.Samples[i];
            result[i] = GetRoundedElementalIncoming(sample, powers);
        }
        return result;
    }

    private EquipmentCombatProjection AssessProjection(Loadout loadout, bool reuseOffense, bool reuseDefense, bool reuseElemental, bool reuseDurability)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.LoadoutAssessment);
        var count = _context.Samples.Count;
        DiagnosticProfiler.Add(ProfileCount.ContextSamples, count);
        var (defense, resistance) = reuseDefense ? (_baseline!.EffectiveDefense, _baseline.EffectiveResistance) : EffectiveMitigation(_player, loadout.Armor);
        var offense = reuseOffense ? _baselineOffense! : BuildOffense(loadout.Weapon);
        var standard = reuseDefense ? _baselineStandard! : BuildStandard(defense, resistance);
        var elemental = reuseElemental ? _baselineElemental! : BuildElemental(loadout.Armor);
        if (reuseOffense) DiagnosticProfiler.Add(ProfileCount.OffensiveSamplesReused, count);
        if (reuseDefense) DiagnosticProfiler.Add(ProfileCount.DefensiveSamplesReused, count);
        if (reuseElemental) DiagnosticProfiler.Add(ProfileCount.ElementalSamplesReused, count);
        if (_baseline == null)
        {
            _baselineOffense = offense;
            _baselineStandard = standard;
            _baselineElemental = elemental;
        }
        using var aggregation = DiagnosticProfiler.Measure(ProfileArea.ProjectionAggregation);
        decimal damage = 0M, rounds = 0M, healthLoss = 0M, worstLoss = 0M;
        for (var i = 0; i < count; i++)
        {
            var sample = _context.Samples[i];
            var outgoing = offense[i];
            var incoming = sample.EnemyElementalDamage <= 0M ? standard[i] : standard[i] + elemental[i];
            var loss = outgoing.EnemyActions * incoming;
            damage += outgoing.Hit * sample.Weight;
            rounds += outgoing.Turns * sample.Weight;
            healthLoss += loss * sample.Weight;
            if (sample.IsImmediate || !_context.HasImmediateSamples) worstLoss = Math.Max(worstLoss, loss);
        }
        var primary = loadout.Weapon?.Durability ?? 0;
        decimal durability;
        if (reuseDurability) durability = _baseline!.DurabilityUtility;
        else
        {
            var carried = (long)primary + loadout.BackupDurability;
            var coverage = Math.Min(1M, carried / (decimal)Math.Max(1, _targetDurability));
            var armorDurability = loadout.Armor.Sum(a => (decimal)a.Durability) / (ArmorSlotCount * Item.MAX_DURABILITY);
            durability = 0.60M * coverage + 0.25M * primary / Item.MAX_DURABILITY + 0.15M * armorDurability;
        }
        var weight = _context.TotalWeight;
        return new EquipmentCombatProjection(damage / weight, rounds / weight, healthLoss / weight, worstLoss, defense, resistance, primary, loadout.BackupDurability, durability);
    }
}
