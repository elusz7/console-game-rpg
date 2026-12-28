namespace ConsoleGameEntities.Helpers;

public static class IngredientDropCalculator
{
    private const double IngredientDropLevelDivisor = 3.0;

    public readonly record struct IngredientDropResult(double EffectiveChance, double Roll)
    {
        public double RollPercentage => Roll * 100;
        public bool Successful => RollPercentage < EffectiveChance;
    }

    public static double CalculateDropChance(double baseDropRate, int monsterLevel)
    {
        if (!double.IsFinite(baseDropRate) || baseDropRate is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(baseDropRate));

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monsterLevel);

        return Math.Clamp(baseDropRate + monsterLevel / IngredientDropLevelDivisor, 0, 100);
    }

    public static IngredientDropResult EvaluateDrop(double baseDropRate, int monsterLevel, double roll)
    {
        if (!double.IsFinite(roll) || roll is < 0 or >= 1)
            throw new ArgumentOutOfRangeException(nameof(roll));

        var chance = CalculateDropChance(baseDropRate, monsterLevel);

        return new IngredientDropResult(chance, roll);
    }

    public static bool IsSuccessfulDrop(double baseDropRate, int monsterLevel, double roll)
    {
        return EvaluateDrop(baseDropRate, monsterLevel, roll).Successful;
    }
}