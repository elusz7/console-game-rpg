using System.Text;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Items;

public class Weapon : Item, IEquippable, IEnchantable, ICursable
{
    private readonly IRandomProvider _random;

    public Weapon() : this(new RandomProvider())
    {
    }

    public Weapon(IRandomProvider random)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    private bool Cursed { get; set; }
    private bool Equipped { get; set; }
    public virtual int AttackPower { get; set; }
    public virtual DamageType DamageType { get; set; }

    public virtual decimal GetPurificationPrice() => Value * 0.5M;
    public virtual decimal GetEnchantmentPrice() => Value * 1.5M;
    public virtual void Curse() => Cursed = true;
    public virtual void TargetCursed() => Cursed = false;
    public virtual bool IsCursed() => Cursed;
    public virtual void Equip() => Equipped = true;
    public virtual void Unequip() => Equipped = false;
    public virtual bool IsEquipped() => Equipped;
    
    public virtual EquippedRune? EquippedRune { get; set; }

    public virtual void Enchant()
    {
        if (Inventory == null)
            throw new ItemEnchantmentException("Item is not in an inventory.");

        var price = (int)Math.Floor(Value * 1.5M);

        if (Inventory.Gold < price)
            throw new ItemEnchantmentException($"You are short by {price - Inventory.Gold} gold.");

        double failureChance = Math.Min(0.02 * RequiredLevel, 0.6);
        if (_random.NextDouble() < failureChance)
        {
            Inventory.Gold -= price;
            throw new ItemEnchantmentException("Enchantment attempt failed.");
        }

        RequiredLevel++;

        var newStatMax = _random.Next(RequiredLevel * 3, RequiredLevel * 6 + 1);
        var newStatMin = (int)Math.Max(1, Math.Floor(newStatMax * 0.33));
        var newAttackPower = _random.Next(newStatMin, newStatMax);

        AttackPower += newAttackPower;

        CalculateValue();

        Inventory.Gold -= price;
    }

    public virtual void Purify()
    {
        if (!Cursed)
            throw new ItemPurificationException("Item is not cursed.");

        if (Inventory == null)
            throw new ItemPurificationException("Item is not in an inventory.");

        var price = (int)Math.Floor(Value * 0.5M);

        if (Inventory.Gold < price)
            throw new ItemPurificationException($"You are short by {price - Inventory.Gold} gold.");

        Inventory.Gold -= price;
        Cursed = false;
    }

    public override void CalculateValue()
    {
        var baseValue = (decimal)Math.Pow(RequiredLevel, 1.15) * 1.5M;
        var durabilityValue = Durability * 1.5M;
        var attackValue = AttackPower * 1.2M;

        var variance = (decimal)(_random.NextDouble() * 0.2) + 0.9M;

        var calculation = (baseValue + durabilityValue + attackValue) * variance;

        Value = Math.Round(calculation, 2);
    }

    public override void CalculateStatsByLevel()
    {
        Durability = _random.Next(3, 9);

        AttackPower = _random.Next(RequiredLevel * 6, RequiredLevel * 9);
    }

    public override void CalculateLevelByStats()
    {
        var estimatedLevel = (int)Math.Round(AttackPower / 7.5M);

        RequiredLevel = Math.Max(1, estimatedLevel); // Safety cap
    }

    public int GetEquippedRuneElementalPower()
    {
        if (EquippedRune == null)
            return 0;

        return EquippedRune.GetElementalAttack();
    }

    public virtual bool ApplyEquippedRuneStatusEffect()
    {
        if (EquippedRune == null)
            return false;

        return EquippedRune.ApplyStatusEffect();
    }

    public ElementalStatusEffectType GetEquippedRuneElementalStatusEffect()
    {
        if (EquippedRune == null)
            throw new EquipmentException("No Rune is Equipped");
        
        return EquippedRune.GetElementalStatusEffect();
    }

    public int GetEquippedRuneStatusEffectPower()
    {
        if (EquippedRune == null)
            throw new EquipmentException("No Rune is Equipped");
        
        return EquippedRune.GetStatusEffectPower();
    }

    public WeaponRune GetEquippedRune()
    {
        if (EquippedRune == null)
            throw new EquipmentException("No Rune is Equipped");

        return (WeaponRune)EquippedRune.InventoryRune.Rune;
    }

    public (int dotDamage, ElementDamageType dotDamageType) GetEquippedRuneDoT()
    {
        if (EquippedRune == null)
            throw new EquipmentException("No rune is equipped");

        return EquippedRune.GetDoTDamage();
    }
}