using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Items;

public class Consumable(IRandomProvider random) : Item(random)
{
    public Consumable() : this(new RandomProvider())
    {
    }

    public const int MAX_USES = 3;

    public int Power { get; set; }
    public ConsumableType ConsumableType { get; set; }

    public override void Use()
    {
        throw new InvalidTargetException("You need something to use this consumable on.");
    }

    public void UseOn(Item item)
    {
        ValidateDurabilityConsumable(item);

        var previousDurability = item.Durability;

        item.RecoverDurability(Power);

        var recoveredDurability = item.Durability - previousDurability;

        item.Inventory?.Player?.AddActionItem($"{item.Name} has been repaired by {recoveredDurability} durability!");

        Durability--;

        if (Durability == 0)
        {
            item.Inventory?.Player?.AddActionItem($"{Name} has been used up.");
            Inventory?.RemoveItem(this);
        }
    }

    private void ValidateDurabilityConsumable(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (Durability <= 0)
            throw new ItemDurabilityException("This consumable has been used up.");

        if (Power < 0)
            throw new ArgumentOutOfRangeException(nameof(Power), "Consumable power cannot be negative.");

        if (ConsumableType != ConsumableType.Durability)
            throw new InvalidTargetException($"{Name} cannot be used on {item.GetType().Name}.");

        if (item is not Weapon && item is not Armor)
            throw new InvalidTargetException("Only weapons and armor can be repaired.");

        if (item.Durability <= 0)
            throw new ItemDurabilityException("Broken equipment cannot be repaired.");

        if (item.Durability >= MAX_DURABILITY)
            throw new ItemDurabilityException("This item is already at maximum durability.");
    }

    public void UseOn(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        
        if (Durability <= 0)
            throw new ItemDurabilityException("This consumable has been used up.");
        
        if (Power < 0)
            throw new ArgumentOutOfRangeException(nameof(Power), "Consumable power cannot be negative.");
        
        switch (ConsumableType)
        {
            case ConsumableType.Health:
                player.Heal(Power);
                break;
            case ConsumableType.Durability:
                throw new InvalidTargetException("You cannot use this consumable on a player.");
            case ConsumableType.Resource:
            {
                var resourceBefore = player.Archetype.CurrentResource;

                player.RecoverResource(Power);

                var recoveredResource = player.Archetype.CurrentResource - resourceBefore;

                player.AddActionItem(
                    $"You recover {recoveredResource} {player.Archetype.ResourceName}!");

                break;
            }
            default:
                throw new InvalidTargetException($"{Name} cannot be used on {player.GetType().Name}.");
        }

        Durability--;

        if (Durability == 0)
        {
            Inventory?.RemoveItem(this);
            player.AddActionItem($"{Name} has been used up.");
        }
    }

    public override void CalculateValue()
    {
        var baseValue = (decimal)Math.Pow(RequiredLevel, 1.15) * 1.5M;
        var durabilityValue = Durability * 1.5M;
        var powerValue = Power * 1.8M;

        var variance = (decimal)(Random.NextDouble() * 0.2) + 0.9M;

        var calculation = (baseValue + durabilityValue + powerValue) * variance;

        var bonus = Power * 0.5M + Durability * 0.2M + RequiredLevel * 0.5M;

        Value = Math.Round(calculation, 2) + bonus;
    }

    public override void CalculateStatsByLevel()
    {
        Durability = MAX_USES;
        Power = ConsumableType switch
        {
            ConsumableType.Health => Random.Next(RequiredLevel * 3, RequiredLevel * 5),
            ConsumableType.Durability => Random.Next(RequiredLevel, RequiredLevel * 2),
            ConsumableType.Resource => Random.Next(RequiredLevel * 2, RequiredLevel * 4),
            _ => RequiredLevel * 2, // fallback value
        };
    }

    public override void CalculateLevelByStats()
    {
        var estimatedLevel = ConsumableType switch
        {
            ConsumableType.Health => (int)Math.Round(Power / 4M),
            ConsumableType.Durability => (int)Math.Round(Power / 1.5M),
            ConsumableType.Resource => (int)Math.Round(Power / 3M),
            _ => 1
        };

        RequiredLevel = Math.Max(1, estimatedLevel); // Safety cap
    }
    
    public override decimal GetSellPrice()
    {
        var durabilityMultiplier = Math.Clamp(
            Durability / (decimal)MAX_USES,
            0M,
            1M);

        return GoldCalculator.Round(Value * 0.60M * durabilityMultiplier);
    }
    
    public override Consumable Clone()
    {
        var clone = new Consumable(Random);

        CopyTo(clone);

        clone.Power = Power;
        clone.ConsumableType = ConsumableType;

        return clone;
    }
}