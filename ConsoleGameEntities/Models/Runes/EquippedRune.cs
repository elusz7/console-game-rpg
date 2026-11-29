using ConsoleGameEntities.Exceptions.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Items;

namespace ConsoleGameEntities.Models.Runes;

public class EquippedRune
{
    public int Id { get; init; }
    public int InventoryId { get; init; }
    public int RuneId { get; init; }
    public int Tier { get; set; }
    
    public int? ArmorId { get; init; }
    public virtual Armor? Armor { get; set; }

    public int? WeaponId { get; init; }
    public virtual Weapon? Weapon { get; set; }
    public virtual InventoryRune InventoryRune { get; init; } = null!;

    public int GetElementalPower()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Tier);
        ArgumentOutOfRangeException.ThrowIfNegative(InventoryRune.Rune.Power);

        return checked(InventoryRune.Rune.Use(Tier));
    }
    
    public bool ApplyStatusEffect()
    {
        return ApplyStatusEffect(Random.Shared.NextDouble());
    }

    internal bool ApplyStatusEffect(double roll)
    {
        if (double.IsNaN(roll) || roll is < 0.0 or >= 1.0)
            throw new ArgumentOutOfRangeException(nameof(roll));

        var chance = InventoryRune.Rune.Rarity switch
        {
            RarityLevel.Common => 1.0,
            RarityLevel.Uncommon => 3.0,
            RarityLevel.Rare => 8.0,
            RarityLevel.Epic => 12.0,
            RarityLevel.Legendary => 20.0,
            RarityLevel.Mythic => 35.0,
            _ => throw new RuneException("Invalid Rune Rarity")
        };

        return roll < chance / 100.0;
    }

    public int GetStatusEffectPower()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Tier);

        var rarity = InventoryRune.Rune.Rarity;

        if (!Enum.IsDefined(rarity))
            throw new RuneException("Invalid Rune Rarity");

        return checked((int)rarity + Tier);
    }
    
    public (int dotDamage, ElementDamageType dotDamageType) GetDoTDamage()
    {
        var elementalDamage = GetElementalPower();

        var dotDamage = Math.Max(1, (int)(((long)elementalDamage + 1) / 2));

        var dotType = GetElementDotType(InventoryRune.Rune.Element);

        return (dotDamage, dotType);
    }

    public ElementalStatusEffectType GetElementalStatusEffect()
    {
        return GetStatusEffectType(InventoryRune.Rune.Element);
    }
    
    public decimal GetSaleValue()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Tier);
        ArgumentNullException.ThrowIfNull(InventoryRune);
        ArgumentNullException.ThrowIfNull(InventoryRune.Rune);

        var rune = InventoryRune.Rune;

        if (!Enum.IsDefined(rune.Rarity))
            throw new RuneException("Invalid rune rarity.");

        ArgumentOutOfRangeException.ThrowIfNegative(rune.Power);

        return checked(
            rune.Power *
            (decimal)Tier *
            ((int)rune.Rarity + 1) *
            2M);
    }
}