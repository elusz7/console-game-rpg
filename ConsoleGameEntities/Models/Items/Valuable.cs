using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;

namespace ConsoleGameEntities.Models.Items;

public class Valuable(IRandomProvider random) : Item(random)
{
    private readonly IRandomProvider _random = random ?? throw new ArgumentNullException(nameof(random));

    private const decimal BasePrice = 5M;
    private const decimal LevelMultiplier = 4M;
    private const double LevelExponent = 1.2;

    public Valuable() : this(new RandomProvider())
    {
    }

    public override void Use() =>
        throw new InvalidOperationException("A valuable cannot be used.");

    public override void RecoverDurability(int power) => throw new InvalidOperationException("A valuable's durability cannot be recovered");

    public override decimal GetSellPrice() => Value;

    public override void CalculateStatsByLevel()
    {
        Durability = RequiredLevel % 2 + 1;
    }

    public override void CalculateValue()
    {
        var level = Math.Max(1, RequiredLevel);

        var baseValue = BasePrice
                        + LevelMultiplier
                        * (decimal)Math.Pow(level, LevelExponent);

        var variance =
            (decimal)(_random.NextDouble() * 0.5) + 0.75M;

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
}