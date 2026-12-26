using ConsoleGame.Diagnostics.Models.Results;
using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats.Items;

public sealed class ConsumableUseStats
{
    public readonly Metric Capacity = new(), Deficit = new(), PotentialPct = new();
    public readonly Metric Restored = new(), RestoredPct = new(), WastePct = new();
    public readonly Metric GoldPerUnit = new(), RecoveryRounds = new(), UsesToFill = new();
    public readonly Metric WastedPower = new(), RemainingDeficit = new();

    public int Samples, FullRestores, Wasted, ChargesConsumed, ZeroRestores;
    
    public readonly Metric EfficiencyPct = new();
    public readonly Metric RawPower = new();
    public readonly Metric PreventedByEffects = new(), ExcessPower = new();
    public readonly Metric ApplicablePower = new(), RoundingAdjustment = new(), ChargePrice = new();
    public readonly Metric DeficitRestoredPct = new(), ChargeEquivalentsToFill = new();

    public decimal WeightedEfficiency => RawPower.Sum == 0M ? 0M : Restored.Sum / RawPower.Sum;
    public decimal WeightedWaste => RawPower.Sum == 0M ? 0M : WastedPower.Sum / RawPower.Sum;

    public void Add(ConsumableUseResult result, decimal chargePrice, int recovery = 0)
    {
        result.Validate();

        if (chargePrice < 0)
            throw new ArgumentOutOfRangeException(nameof(chargePrice));

        ArgumentOutOfRangeException.ThrowIfNegative(recovery);

        Samples = checked(Samples + 1);
        ChargesConsumed = checked(ChargesConsumed + result.ChargesConsumed);

        Capacity.Add(result.Capacity);
        Deficit.Add(result.Deficit);
        Restored.Add(result.Restored);
        WastedPower.Add(result.WastedPower);
        RemainingDeficit.Add(result.RemainingDeficit);
        PotentialPct.Add(result.PotentialPercentage);
        RestoredPct.Add(result.RestoredPercentage);
        RawPower.Add(result.Power);
        PreventedByEffects.Add(result.PowerPreventedByEffects);
        ExcessPower.Add(result.ExcessPower);
        ApplicablePower.Add(result.ApplicablePower);
        RoundingAdjustment.Add(result.RoundingAdjustment);
        ChargePrice.Add(chargePrice);

        if (result.Deficit > 0)
            DeficitRestoredPct.Add(result.DeficitRestoredPercentage);

        if (result.Power > 0)
        {
            WastePct.Add(result.WastePercentage);
            EfficiencyPct.Add(result.EfficiencyPercentage);
            var equivalents = (decimal)result.Deficit / result.Power;
            ChargeEquivalentsToFill.Add(equivalents);
            UsesToFill.Add(Math.Ceiling(equivalents));
        }

        if (result.Restored > 0)
            GoldPerUnit.Add(chargePrice / result.Restored);
        else
            ZeroRestores++;

        if (recovery > 0)
            RecoveryRounds.Add((decimal)result.Restored / recovery);

        if (result.FullyRestored)
            FullRestores++;

        if (result.Wasted)
            Wasted++;
    }

    public void Merge(ConsumableUseStats other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(this, other)) throw new ArgumentException("Cannot merge consumable observations into themselves.", nameof(other));
        other.Validate();
        var metrics = Metrics;
        var incoming = other.Metrics;
        for (var i = 0; i < metrics.Length; i++) metrics[i].Merge(incoming[i]);
        checked
        {
            Samples += other.Samples;
            FullRestores += other.FullRestores;
            Wasted += other.Wasted;
            ChargesConsumed += other.ChargesConsumed;
            ZeroRestores += other.ZeroRestores;
        }
    }

    private Metric[] Metrics => [Capacity, Deficit, PotentialPct, Restored, RestoredPct, WastePct,
        GoldPerUnit, RecoveryRounds, UsesToFill, WastedPower, RemainingDeficit, EfficiencyPct, RawPower,
        PreventedByEffects, ExcessPower, ApplicablePower, RoundingAdjustment, ChargePrice,
        DeficitRestoredPct, ChargeEquivalentsToFill];

    public void Validate()
    {
        Metric[] required =
        [
            Capacity, Deficit, Restored, WastedPower,
            RemainingDeficit, PotentialPct, RestoredPct,
            RawPower, PreventedByEffects, ExcessPower, ApplicablePower, ChargePrice
        ];

        if (Samples < 0 || required.Any(m => m.Count != Samples || m.Minimum < 0M) || RoundingAdjustment.Count != Samples)
            throw new InvalidOperationException("Consumable restoration observations do not reconcile.");

        if (ChargesConsumed != Samples)
            throw new InvalidOperationException("Consumed charges do not reconcile.");

        if (WastePct.Count > Samples || UsesToFill.Count != WastePct.Count ||
            RecoveryRounds.Count > Samples || DeficitRestoredPct.Count > Samples ||
            ChargeEquivalentsToFill.Count != UsesToFill.Count)
            throw new InvalidOperationException("Conditional restoration observations do not reconcile.");

        if (FullRestores < 0 || FullRestores > Samples ||
            Wasted < 0 || Wasted > Samples ||
            ZeroRestores < 0 || ZeroRestores > Samples)
            throw new InvalidOperationException("Invalid restoration counters.");

        if (GoldPerUnit.Count + (long)ZeroRestores != Samples)
            throw new InvalidOperationException("Gold efficiency observations do not reconcile.");

        if (Math.Abs(Deficit.Sum - Restored.Sum - RemainingDeficit.Sum) > 0.000001M)
            throw new InvalidOperationException("Restoration deficit conservation failed.");

        if (Samples == 0) return;

        if (Restored.Minimum < 0 || RemainingDeficit.Minimum < 0 || WastedPower.Minimum < 0)
            throw new InvalidOperationException("Negative restoration measurements recorded.");

        if (RestoredPct.Minimum < 0 || RestoredPct.Maximum > 100)
            throw new InvalidOperationException("Invalid restored capacity percentage.");

        if (WastePct.Count > 0 && (WastePct.Minimum < 0 || WastePct.Maximum > 100))
            throw new InvalidOperationException("Invalid wasted restoration percentage.");
        
        if (EfficiencyPct.Count != WastePct.Count)
            throw new InvalidOperationException("Consumable efficiency observations do not reconcile.");

        if (Math.Abs(RawPower.Sum + RoundingAdjustment.Sum - Restored.Sum - WastedPower.Sum) > 0.000001M)
            throw new InvalidOperationException("Consumable power conservation failed.");

        if (Math.Abs(WastedPower.Sum - PreventedByEffects.Sum - ExcessPower.Sum) > 0.000001M)
            throw new InvalidOperationException("Consumable waste conservation failed.");

        if (Math.Abs(RawPower.Sum - WastedPower.Sum - ApplicablePower.Sum) > 0.000001M ||
            Math.Abs(ApplicablePower.Sum + RoundingAdjustment.Sum - Restored.Sum) > 0.000001M ||
            RoundingAdjustment.Minimum < -0.5M || RoundingAdjustment.Maximum > 0.5M)
            throw new InvalidOperationException("Consumable applicable power or rounding accounting failed.");

        if (Capacity.Minimum <= 0M || DeficitRestoredPct.Minimum < 0M || DeficitRestoredPct.Maximum > 100M ||
            EfficiencyPct.Minimum < 0M || EfficiencyPct.Maximum > 100M || RecoveryRounds.Minimum < 0M ||
            ChargeEquivalentsToFill.Minimum < 0M || UsesToFill.Minimum < 0M)
            throw new InvalidOperationException("Invalid conditional restoration measurements.");

        if (UsesToFill.Minimum != decimal.Truncate(UsesToFill.Minimum) ||
            UsesToFill.Maximum != decimal.Truncate(UsesToFill.Maximum) || UsesToFill.Sum != decimal.Truncate(UsesToFill.Sum))
            throw new InvalidOperationException("Theoretical charge counts must be integral.");
    }
}