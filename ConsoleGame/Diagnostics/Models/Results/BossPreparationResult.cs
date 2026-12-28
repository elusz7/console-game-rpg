namespace ConsoleGame.Diagnostics.Models.Results;

public sealed record BossPreparationResult(
    BossPreparationSnapshot Entry,
    EncounterOutcome Outcome,
    HealthSupplySnapshot ExitHealthSupplies,
    int EndingPlayerHealth,
    int EndingBossHealth,
    int HealthChargesConsumed,
    long HealthRestoredByConsumables,
    decimal HealthPowerWasted,
    decimal HealthPowerPreventedByEffects,
    decimal HealthPowerLostToOverhealing,
    decimal HealthPowerRequested,
    decimal HealthRoundingAdjustment)
{
    private const decimal ValidationTolerance = 0.000001M;

    public decimal HealthPowerConsumed => HealthPowerRequested;

    public decimal HealthPowerAfterPrevention =>
        HealthPowerRequested - HealthPowerPreventedByEffects;

    public decimal HealthPowerApplicable =>
        HealthPowerAfterPrevention - HealthPowerLostToOverhealing;

    public decimal HealthRestoredPerCharge => HealthChargesConsumed > 0
        ? (decimal)HealthRestoredByConsumables / HealthChargesConsumed
        : 0M;

    public decimal HealthPowerPerCharge => HealthChargesConsumed > 0
        ? HealthPowerConsumed / HealthChargesConsumed
        : 0M;

    public decimal HealthWastePerCharge => HealthChargesConsumed > 0
        ? HealthPowerWasted / HealthChargesConsumed
        : 0M;

    public decimal HealingEfficiency => HealthPowerConsumed > 0M
        ? 100M * HealthRestoredByConsumables / HealthPowerConsumed
        : 0M;

    public decimal HealingPreventionPercentage => HealthPowerConsumed > 0M
        ? 100M * HealthPowerPreventedByEffects / HealthPowerConsumed
        : 0M;

    public decimal OverhealingPercentage => HealthPowerConsumed > 0M
        ? 100M * HealthPowerLostToOverhealing / HealthPowerConsumed
        : 0M;

    public decimal HealingWastePercentage => HealthPowerConsumed > 0M
        ? 100M * HealthPowerWasted / HealthPowerConsumed
        : 0M;

    public bool HasRemainingHealthSupplies => ExitHealthSupplies.Charges > 0;

    public decimal EndingPlayerHealthPercentage => Entry.Player.MaxHealth > 0
        ? 100M * Math.Max(0, EndingPlayerHealth) / Entry.Player.MaxHealth
        : 0M;

    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Entry);
        ArgumentNullException.ThrowIfNull(ExitHealthSupplies);

        if (!Enum.IsDefined(Outcome))
            throw new InvalidOperationException("Invalid boss preparation encounter outcome.");

        ValidateHealing();
        ValidateOutcome();
    }

    private void ValidateHealing()
    {
        if (HealthChargesConsumed < 0 ||
            HealthRestoredByConsumables < 0 ||
            HealthPowerRequested < 0M ||
            HealthPowerWasted < 0M ||
            HealthPowerPreventedByEffects < 0M ||
            HealthPowerLostToOverhealing < 0M)
        {
            throw new InvalidOperationException("Negative boss preparation healing observations.");
        }

        if (Math.Abs(HealthPowerWasted - HealthPowerPreventedByEffects - HealthPowerLostToOverhealing) > ValidationTolerance)
            throw new InvalidOperationException("Boss preparation healing waste does not reconcile.");

        if (HealthPowerWasted > HealthPowerRequested + ValidationTolerance)
            throw new InvalidOperationException("Boss preparation healing waste exceeds requested power.");

        if (HealthPowerApplicable < -ValidationTolerance)
            throw new InvalidOperationException("Negative applicable boss preparation healing power.");

        if (Math.Abs(HealthPowerApplicable + HealthRoundingAdjustment - HealthRestoredByConsumables) > ValidationTolerance)
            throw new InvalidOperationException("Boss preparation healing conservation failed.");

        if (HealthChargesConsumed == 0 &&
            (HealthRestoredByConsumables != 0 ||
             HealthPowerRequested != 0M ||
             HealthPowerWasted != 0M ||
             HealthPowerPreventedByEffects != 0M ||
             HealthPowerLostToOverhealing != 0M ||
             HealthRoundingAdjustment != 0M))
        {
            throw new InvalidOperationException("Boss preparation consumable healing recorded without consumed charges.");
        }
    }

    private void ValidateOutcome()
    {
        if (Outcome == EncounterOutcome.Victory && EndingBossHealth > 0)
            throw new InvalidOperationException("Boss preparation victory recorded with a surviving boss.");

        if (Outcome == EncounterOutcome.Death && EndingPlayerHealth > 0)
            throw new InvalidOperationException("Boss preparation death recorded with a surviving player.");

        if (Outcome == EncounterOutcome.Victory && EndingPlayerHealth <= 0)
            throw new InvalidOperationException("Boss preparation victory recorded with a defeated player.");
    }
}