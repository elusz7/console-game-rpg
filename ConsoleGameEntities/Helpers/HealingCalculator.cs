namespace ConsoleGameEntities.Helpers;

public static class HealingCalculator
{
    public readonly record struct HealingResult(
        decimal Requested,
        decimal PreventedByEffects,
        decimal Overhealing,
        int Restored)
    {
        public decimal EffectivePower => Requested - PreventedByEffects;

        public decimal WastedPower => PreventedByEffects + Overhealing;

        public decimal RoundingAdjustment => Restored - (EffectivePower - Overhealing);
    }

    public static HealingResult CalculateHealing(decimal requested, decimal healingReduction, int currentHealth, int maximumHealth)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(requested);
        ArgumentOutOfRangeException.ThrowIfNegative(healingReduction);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumHealth);

        var prevented = Math.Min(requested, healingReduction);
        var effective = requested - prevented;

        var deficit = Math.Max(0L, (long)maximumHealth - currentHealth);

        var applicableHealing = Math.Min(effective, deficit);
        var overhealing = effective - applicableHealing;

        var roundedHealing = Math.Round(applicableHealing, MidpointRounding.AwayFromZero);
        var restored = (int)Math.Min(int.MaxValue, roundedHealing);

        return new HealingResult(requested, prevented, overhealing, restored);
    }
}