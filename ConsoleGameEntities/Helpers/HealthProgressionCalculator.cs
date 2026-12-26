namespace ConsoleGameEntities.Helpers;

public static class HealthProgressionCalculator
{
    public static int CalculateInitialHealth(int healthBase)
    {
        ValidateHealthBase(healthBase);

        return checked((int)Math.Round(healthBase * 1.5) + 10);
    }

    public static decimal CalculateExpectedHealthIncrease(int healthBase)
    {
        ValidateHealthBase(healthBase);

        return (healthBase + 2M) / 2M;
    }

    public static int CalculateExpectedMaxHealth(int healthBase, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        var initialHealth = CalculateInitialHealth(healthBase);
        var expectedGrowth = CalculateExpectedHealthIncrease(healthBase);

        return checked((int)Math.Round(initialHealth + (level - 1) * expectedGrowth));
    }

    public static void ValidateHealthBase(int healthBase)
    {
        if (healthBase is < 2 or int.MaxValue)
            throw new InvalidOperationException("Archetype HealthBase must be between 2 and int.MaxValue - 1.");
    }
}