using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;

namespace ConsoleGameEntities.Models.Items;

public class Valuable(IRandomProvider random) : Item(random)
{
    public Valuable() : this(new RandomProvider())
    {
    }

    public override void Use() =>
        throw new InvalidOperationException("A valuable cannot be used."); //A valuable cannot be used

    public override void RecoverDurability(int power) =>
        throw new InvalidOperationException("A valuable's durability cannot be recovered");

    public override decimal GetSellPrice() => Value; // values sell for full price

    public override void CalculateStatsByLevel()
    {
        Durability = RequiredLevel % 2 + 1;
    }
}