using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;

namespace ConsoleGameEntities.Models.Items;

public class Valuable(IRandomProvider random) : Item(random)
{
    private const decimal BasePrice = 5M;
    private const decimal LevelMultiplier = 4M;
    private const double LevelExponent = 1.2;

    private const decimal MinimumVariance = 0.75M;
    private const decimal VarianceRange = 0.50M;

    public Valuable() : this(new RandomProvider())
    {
    }

    public override void Use() =>
        throw new InvalidOperationException("A valuable cannot be used.");

    public override void RecoverDurability(int power) => throw new InvalidOperationException("A valuable's durability cannot be recovered");

    public override decimal GetSellPrice() => GoldCalculator.Round(Value);

    public override void CalculateStatsByLevel()
    {
        Durability = RequiredLevel % 2 + 1;
    }

    private static decimal CalculateBaseValue(int level)
    {
        return BasePrice +
               LevelMultiplier *
               (decimal)Math.Pow(
                   Math.Max(1, level),
                   LevelExponent);
    }

    public static decimal CalculateMinimumValue(int level)
    {
        return Math.Round(CalculateBaseValue(level) * MinimumVariance, 2);
    }

    public override void CalculateValue()
    {
        var baseValue = CalculateBaseValue(RequiredLevel);

        var variance = (decimal)Random.NextDouble() * VarianceRange + MinimumVariance;

        Value = Math.Round(baseValue * variance, 2);
    }

    public override void CalculateLevelByStats()
    {
        var estimatedBaseValue = Value - BasePrice;

        if (estimatedBaseValue <= 0)
        {
            RequiredLevel = 1;
            return;
        }

        var estimatedLevel = Math.Pow(
            (double)(estimatedBaseValue / LevelMultiplier),
            1.0 / LevelExponent);

        RequiredLevel = Math.Max(
            1, (int)Math.Round(estimatedLevel));
    }

    public override Valuable Clone()
    {
        var clone = new Valuable(Random);

        CopyTo(clone);

        return clone;
    }
}