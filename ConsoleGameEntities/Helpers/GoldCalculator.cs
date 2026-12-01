namespace ConsoleGameEntities.Helpers;

public static class GoldCalculator
{
    public static decimal Round(decimal amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);

        return Math.Round(
            amount,
            2,
            MidpointRounding.AwayFromZero);
    }
}