using static ConsoleGame.Diagnostics.Combat.DiagnosticRuneEffectHelper;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class ArmorRuneStats
{
    public readonly Metric Raw = new(), Incoming = new();
    public readonly Metric PreventedOne = new(), PreventedFour = new();
    public readonly Metric AdditionalPrevention = new();

    public readonly Metric ElementalIncoming = new();
    public readonly Metric ElementalPreventedOne = new(), ElementalPreventedFour = new();

    public readonly Metric MatchedIncoming = new();
    public readonly Metric MatchedPreventedOne = new(), MatchedPreventedFour = new();

    public readonly Metric RemainingOne = new(), RemainingFour = new();

    public int IncomingHits, Matched;
    public int FullyPreventedOne, FullyPreventedFour;

    public int Count => Incoming.Count;

    public void Add(int power, ArmorRuneEffect effect)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(power);

        Raw.Add(power);
        Incoming.Add(effect.Incoming);

        PreventedOne.Add(effect.PreventedOne);
        PreventedFour.Add(effect.PreventedFour);
        AdditionalPrevention.Add(effect.AdditionalPrevention);

        RemainingOne.Add(effect.RemainingOne);
        RemainingFour.Add(effect.RemainingFour);

        if (!effect.ElementalAttack)
            return;

        IncomingHits++;

        ElementalIncoming.Add(effect.Incoming);
        ElementalPreventedOne.Add(effect.PreventedOne);
        ElementalPreventedFour.Add(effect.PreventedFour);

        if (!effect.Matched)
            return;

        Matched++;

        MatchedIncoming.Add(effect.Incoming);
        MatchedPreventedOne.Add(effect.PreventedOne);
        MatchedPreventedFour.Add(effect.PreventedFour);

        if (effect.FullyPreventedOne)
            FullyPreventedOne++;

        if (effect.FullyPreventedFour)
            FullyPreventedFour++;
    }

    public void Validate(int expectedSamples)
    {
        if (Count != expectedSamples)
            throw new InvalidOperationException("Armor rune samples do not reconcile.");

        Metric[] required =
        [
            Raw, PreventedOne, PreventedFour,
            AdditionalPrevention, RemainingOne, RemainingFour
        ];

        if (required.Any(m => m.Count != Count))
            throw new InvalidOperationException("Required armor rune observations do not reconcile.");

        if (IncomingHits < 0 || IncomingHits > Count || Matched < 0 || Matched > IncomingHits)
            throw new InvalidOperationException("Armor rune matching observations do not reconcile.");

        Metric[] elemental =
        [
            ElementalIncoming,
            ElementalPreventedOne,
            ElementalPreventedFour
        ];

        if (elemental.Any(m => m.Count != IncomingHits))
            throw new InvalidOperationException("Elemental attack observations do not reconcile.");

        Metric[] matching =
        [
            MatchedIncoming,
            MatchedPreventedOne,
            MatchedPreventedFour
        ];

        if (matching.Any(m => m.Count != Matched))
            throw new InvalidOperationException("Matching elemental attack observations do not reconcile.");

        if (FullyPreventedOne < 0 || FullyPreventedOne > FullyPreventedFour ||
            FullyPreventedFour > Matched)
            throw new InvalidOperationException("Fully prevented elemental attack counts do not reconcile.");

        if (Incoming.Sum != ElementalIncoming.Sum)
            throw new InvalidOperationException("Incoming elemental damage does not reconcile.");

        if (PreventedOne.Sum != ElementalPreventedOne.Sum ||
            PreventedOne.Sum != MatchedPreventedOne.Sum ||
            PreventedFour.Sum != ElementalPreventedFour.Sum ||
            PreventedFour.Sum != MatchedPreventedFour.Sum)
            throw new InvalidOperationException("Armor rune mitigation populations do not reconcile.");

        if (AdditionalPrevention.Sum != PreventedFour.Sum - PreventedOne.Sum)
            throw new InvalidOperationException("Additional armor rune mitigation does not reconcile.");

        if (Incoming.Sum != RemainingOne.Sum + PreventedOne.Sum ||
            Incoming.Sum != RemainingFour.Sum + PreventedFour.Sum)
            throw new InvalidOperationException("Elemental damage conservation failed.");

        if (PreventedOne.Sum > PreventedFour.Sum ||
            PreventedFour.Sum > MatchedIncoming.Sum ||
            MatchedIncoming.Sum > Incoming.Sum)
            throw new InvalidOperationException("Armor rune mitigation exceeds incoming damage.");

        if (Count == 0) return;

        if (Raw.Minimum < 0 || Incoming.Minimum < 0 ||
            PreventedOne.Minimum < 0 || PreventedFour.Minimum < 0 ||
            AdditionalPrevention.Minimum < 0 ||
            RemainingOne.Minimum < 0 || RemainingFour.Minimum < 0)
            throw new InvalidOperationException("Negative armor rune measurements recorded.");

        if (Raw.Minimum != Raw.Maximum)
            throw new InvalidOperationException("Armor rune power changed within a fixed definition and tier.");
    }
}