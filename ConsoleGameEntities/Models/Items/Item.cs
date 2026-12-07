using System.ComponentModel.DataAnnotations.Schema;
using System.Text;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Items;

public class Item(IRandomProvider random) : IItem
{
    private readonly IRandomProvider _random = random ?? throw new ArgumentNullException(nameof(random));

    public Item() : this(new RandomProvider())
    {
    }

    public int Id { get; set; }
    public string Name { get; set; }
    public decimal Value { get; set; }
    public string Description { get; set; }
    public int Durability { get; set; }
    public decimal Weight { get; set; }
    public int RequiredLevel { get; set; }
    public string ItemType { get; set; }
    public bool IsCore { get; set; }

    public int? InventoryId { get; set; }
    public virtual Inventory? Inventory { get; set; }
    public int? MonsterId { get; set; }
    public virtual Monster? Monster { get; set; }
    
    public const int MaxDurability = 50;

    public virtual void Use()
    {
        if (Durability <= 0)
            throw new ItemDurabilityException("This item is broken and can't be used");

        Durability--;

        if (Durability == 0)
            throw new ItemDurabilityException("This item is broken and can't be used");
    }

    public virtual void RecoverDurability(int power)
    {
        if (power < 0)
            throw new ArgumentOutOfRangeException(nameof(power));

        if (Durability <= 0)
            throw new ItemDurabilityException("This item is broken and cannot be repaired.");

        Durability = (int)Math.Min(MaxDurability, (long)Durability + power);
    }

    public virtual void CalculateValue()
    {
        var baseValue = (decimal)Math.Pow(RequiredLevel, 1.15) * 1.5M;
        var durabilityValue = Durability * 1.5M;

        var variance = (decimal)(_random.NextDouble() * 0.2) + 0.9M;

        var calculation = (baseValue + durabilityValue) * variance;

        Value = Math.Round(calculation, 2);
    }

    public virtual void CalculateStatsByLevel()
    {
        Durability = MaxDurability;
    }

    public virtual void CalculateLevelByStats()
    {
        var durabilityValue = Durability * 1.5M;
        var estimatedBaseValue = Value - durabilityValue;

        if (estimatedBaseValue <= 0)
        {
            RequiredLevel = 1;
            return;
        }

        var rawLevelEstimate = (decimal)Math.Pow((double)(estimatedBaseValue / 1.5M), 1.0 / 1.15);

        RequiredLevel = Math.Max(1, (int)Math.Round(rawLevelEstimate));
    }

    public virtual decimal GetBuyPrice() => GoldCalculator.Round(Value);
    public virtual decimal GetSellPrice() => GoldCalculator.Round(Value * 0.60M);
}