namespace ConsoleGame.Diagnostics.Models.Results;

public readonly record struct ConsumableUseResult(
    int Capacity,
    int Before,
    int After,
    int Power,
    int ChargesConsumed,
    decimal PowerPreventedByEffects = 0M)
{
    private const decimal ValidationTolerance = 0.000001M;

    public decimal RoundingAdjustment { get; init; }

    public decimal? Overhealing { get; init; }

    // Actual restoration
    public int Deficit => Capacity - Before;
    public int Restored => After - Before;
    public int RemainingDeficit => Capacity - After;

    // Restoration power accounting
    public decimal RequestedPower => Power;

    public decimal EffectivePower => RequestedPower - PowerPreventedByEffects;

    public decimal ExcessPower => Overhealing ?? EffectivePower - Restored + RoundingAdjustment;

    public decimal ApplicablePower => EffectivePower - ExcessPower;

    public decimal WastedPower => PowerPreventedByEffects + ExcessPower;

    // Restoration outcomes
    public bool FullyRestored => After == Capacity;
    public bool Wasted => WastedPower > 0M;
    public bool Prevented => PowerPreventedByEffects > 0M;
    public bool Overhealed => ExcessPower > 0M;
    public bool WasRounded => RoundingAdjustment != 0M;

    // Restoration percentages
    public decimal PotentialPercentage => Percentage(RequestedPower, Capacity);

    public decimal RestoredPercentage => Percentage(Restored, Capacity);

    public decimal DeficitRestoredPercentage => Percentage(Restored, Deficit);

    public decimal WastePercentage => Percentage(WastedPower, RequestedPower);

    public decimal EfficiencyPercentage => Percentage(Restored, RequestedPower);

    public decimal PreventionPercentage => Percentage(PowerPreventedByEffects, RequestedPower);

    public decimal ExcessPercentage => Percentage(ExcessPower, RequestedPower);

    public decimal ApplicablePowerPercentage => Percentage(ApplicablePower, RequestedPower);

    public decimal RoundingPercentage => Percentage(RoundingAdjustment, RequestedPower);

    public void Validate()
    {
        ValidateRestorationState();
        ValidatePowerAccounting();
        ValidateChargeConsumption();
    }

    private void ValidateRestorationState()
    {
        if (Capacity <= 0)
            throw new InvalidOperationException("Invalid restoration capacity.");

        if (Before < 0 || Before > Capacity || After < 0 || After > Capacity)
            throw new InvalidOperationException("Invalid restoration state.");

        if (Restored < 0 || Restored > Deficit)
            throw new InvalidOperationException("Invalid restored power.");
    }

    private void ValidatePowerAccounting()
    {
        if (RequestedPower < 0M)
            throw new InvalidOperationException("Negative requested restoration power.");

        if (PowerPreventedByEffects < 0M || PowerPreventedByEffects > RequestedPower)
            throw new InvalidOperationException("Invalid power prevented by effects.");

        if (ExcessPower < 0M || ExcessPower > EffectivePower + ValidationTolerance)
            throw new InvalidOperationException("Invalid excess restoration power.");

        if (WastedPower < 0M || WastedPower > RequestedPower + ValidationTolerance)
            throw new InvalidOperationException("Invalid wasted restoration power.");

        if (ApplicablePower < -ValidationTolerance || ApplicablePower > Deficit + ValidationTolerance)
            throw new InvalidOperationException("Invalid applicable restoration power.");

        if (Math.Abs(RoundingAdjustment) > 0.5M + ValidationTolerance)
            throw new InvalidOperationException("Invalid restoration rounding adjustment.");

        if (Math.Abs(ApplicablePower + RoundingAdjustment - Restored) > ValidationTolerance)
            throw new InvalidOperationException("Restoration power conservation failed.");

        if (Restored > RequestedPower + ValidationTolerance)
            throw new InvalidOperationException("Restored power exceeds requested consumable power.");
    }

    private void ValidateChargeConsumption()
    {
        if (ChargesConsumed != 1)
            throw new InvalidOperationException("Expected exactly one consumable charge to be consumed.");
    }

    private static decimal Percentage(decimal numerator, decimal denominator)
        => denominator > 0M ? 100M * numerator / denominator : 0M;
}