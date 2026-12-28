using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

/// <summary>
/// Marginal armor rune utility for one adaptive progression operation. Combat samples
/// are immutable; equipment references are live. Invalidate after any equipped rune
/// changes, and create a new context when the equipment collection or samples change.
/// </summary>
public sealed class DiagnosticRuneUtilityContext
{
    private static readonly ElementType[] Elements = Enum.GetValues<ElementType>();
    private readonly Armor[] _armor;
    private readonly EquipmentInvestmentContext _context;
    private readonly decimal _totalWeight;
    private readonly Dictionary<Armor, ArmorState> _states = new(ReferenceEqualityComparer.Instance);

    public DiagnosticRuneUtilityContext(IEnumerable<IEquippable> equipment, EquipmentInvestmentContext context)
    {
        ArgumentNullException.ThrowIfNull(equipment);
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _armor = equipment.OfType<Armor>().ToArray();
        _totalWeight = _context.TotalWeight;
    }

    // The utility depends on element and effective power, not recipe identity, rarity,
    // or the number of available copies. Candidate eligibility/ranking remains outside.
    private sealed class ArmorState(ElementType? currentElement, int currentPower, Dictionary<ElementType, int> otherPower)
    {
        public ElementType? CurrentElement { get; } = currentElement;
        public int CurrentPower { get; } = currentPower;
        public Dictionary<ElementType, int> OtherPower { get; } = otherPower;
        public Dictionary<(ElementType Element, int Power), decimal> Utilities { get; } = new();
    }

    private readonly record struct ElementChange(ElementType Element, int Before, int After)
    {
        public decimal Gain(decimal damage) => Before == After ? 0M :
            (decimal)DiagnosticEquipmentInvestmentHelper.GetRoundedPlayerElementalDamage(damage, Before) -
            DiagnosticEquipmentInvestmentHelper.GetRoundedPlayerElementalDamage(damage, After);
    }

    public void Invalidate()
    {
        if (_states.Count == 0) return;
        _states.Clear();
        DiagnosticProfiler.Add(ProfileCount.RuneUtilityCacheInvalidations);
    }

    public decimal GetMarginalArmorUtility(Armor item, Rune rune, int tier)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(rune);
        return GetMarginalArmorUtilityForPower(item, rune.Element, rune.Use(tier));
    }

    // Callers that already calculated effective power need not calculate it again.
    internal decimal GetMarginalArmorUtilityForPower(Armor item, ElementType element, int power)
    {
        if (!_states.TryGetValue(item, out var state))
        {
            state = Capture(item);
            _states.Add(item, state);
        }

        var key = (element, power);
        if (state.Utilities.TryGetValue(key, out var cached))
        {
            DiagnosticProfiler.Add(ProfileCount.RuneUtilityCacheHits);
            return cached;
        }

        DiagnosticProfiler.Add(ProfileCount.RuneUtilityCacheMisses);
        using var profileRuneMarginalUtility = DiagnosticProfiler.Measure(ProfileArea.RuneMarginalUtility);
        var utility = Calculate(state, element, power);
        state.Utilities.Add(key, utility);
        return utility;
    }

    private ArmorState Capture(Armor item)
    {
        using var profileRuneUtilityStateBuild = DiagnosticProfiler.Measure(ProfileArea.RuneUtilityStateBuild, allocations: true);
        var otherPower = new Dictionary<ElementType, int>();
        // Match the original eligible armor collection and reference-based exclusion.
        foreach (var other in _armor)
        {
            if (ReferenceEquals(other, item) || other.EquippedRune is not { } equipped) continue;
            var element = equipped.InventoryRune.Rune.Element;
            otherPower[element] = checked(otherPower.GetValueOrDefault(element) + other.GetEquippedRuneElementalPower());
        }

        var current = item.EquippedRune;
        return new ArmorState(current?.InventoryRune.Rune.Element, current?.GetElementalPower() ?? 0, otherPower);
    }

    private decimal Calculate(ArmorState state, ElementType element, int power)
    {
        var existing = state.OtherPower.GetValueOrDefault(element);
        var sameElement = state.CurrentElement == element;
        var added = new ElementChange(element, existing + (sameElement ? state.CurrentPower : 0), existing + power);
        ElementChange? removed = null;
        if (!sameElement && state.CurrentElement is { } oldElement)
        {
            var oldExisting = state.OtherPower.GetValueOrDefault(oldElement);
            removed = new ElementChange(oldElement, oldExisting + state.CurrentPower, oldExisting);
        }

        decimal weightedGain = 0M;
        // Preserve sample order, per-element integer rounding, uniform affinity averaging,
        // decimal weighting and final division. Unchanged elements contribute exactly zero.
        var samples = _context.Samples;
        for (var index = 0; index < samples.Count; index++)
        {
            var sample = samples[index];
            decimal gain = 0M;
            if (sample.EnemyElementalDamage > 0M)
            {
                if (sample.EnemyElement is { } knownElement)
                {
                    if (knownElement == added.Element) gain = added.Gain(sample.EnemyElementalDamage);
                    else if (removed is { } old && knownElement == old.Element) gain = old.Gain(sample.EnemyElementalDamage);
                }
                else
                {
                    // Keep averaging across ALL affinities (including zero-gain affinities).
                    // Each gain is a difference of integers, so skipping zero terms is exact.
                    decimal sum = 0M;
                    foreach (var affinity in Elements)
                    {
                        if (affinity == added.Element) sum += added.Gain(sample.EnemyElementalDamage);
                        else if (removed is { } old && affinity == old.Element) sum += old.Gain(sample.EnemyElementalDamage);
                    }
                    gain = sum / Elements.Length;
                }
            }
            weightedGain += sample.Weight * gain;
        }

        var result = weightedGain / _totalWeight;
        // Identical future-use tie break; do not change eligibility or ranking semantics.
        return result == 0M ? 0.001M * (power - state.CurrentPower) : result;
    }
}
