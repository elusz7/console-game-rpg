using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Interfaces.ItemAttributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Items;

public class Weapon(IRandomProvider random) : Item(random), IEquippable, IEnchantable, ICursable
{
    public Weapon() : this(new RandomProvider())
    {
    }

    private bool Cursed { get; set; }
    private bool Equipped { get; set; }
    public virtual int AttackPower { get; set; }
    public virtual DamageType DamageType { get; set; }

    public virtual decimal GetPurificationPrice() => GoldCalculator.Round(Value * 0.50M);
    public virtual decimal GetEnchantmentPrice() => GoldCalculator.Round(Value);
    
    public virtual void Curse() => Cursed = true;
    public virtual void TargetCursed() => Cursed = false;
    public virtual bool IsCursed() => Cursed;
    public virtual void Equip() => Equipped = true;
    public virtual void Unequip() => Equipped = false;
    public virtual bool IsEquipped() => Equipped;
    
    public virtual EquippedRune? EquippedRune { get; private set; }

    public virtual void Enchant()
    {
        if (Inventory == null)
            throw new ItemEnchantmentException("Item is not in an inventory.");

        var price = GetEnchantmentPrice();

        if (Inventory.Gold < price)
            throw new ItemEnchantmentException(
                $"You are short by {price - Inventory.Gold} gold.");

        var newGold = checked(Inventory.Gold - price);

        double failureChance = Math.Min(0.02 * RequiredLevel, 0.6);

        if (Random.NextDouble() < failureChance)
        {
            Inventory.Gold = newGold;
            throw new ItemEnchantmentException("Enchantment attempt failed.");
        }

        // Calculate the new stats without changing the weapon.
        var newLevel = checked(RequiredLevel + 1);

        var newStatMax = Random.Next(
            checked(newLevel * 3),
            checked(newLevel * 6 + 1));

        var newStatMin = (int)Math.Max(
            1,
            Math.Floor(newStatMax * 0.33));

        var attackIncrease = Random.Next(newStatMin, newStatMax);

        var newAttackPower = checked(AttackPower + attackIncrease);

        // Calculate the new value without changing the weapon.
        var newValue = CalculateWeaponValue(newLevel, newAttackPower);

        // All calculations succeeded. Apply the changes.
        RequiredLevel = newLevel;
        AttackPower = newAttackPower;
        Value = newValue;
        Inventory.Gold = newGold;
    }

    public virtual void Purify()
    {
        if (!Cursed)
            throw new ItemPurificationException("Item is not cursed.");

        if (Inventory == null)
            throw new ItemPurificationException("Item is not in an inventory.");

        var price = GetPurificationPrice();

        if (Inventory.Gold < price)
            throw new ItemPurificationException($"You are short by {price - Inventory.Gold} gold.");

        Inventory.Gold -= price;
        Cursed = false;
    }

    public override void CalculateValue()
    {
        Value = CalculateWeaponValue(RequiredLevel, AttackPower);
    }

    private decimal CalculateWeaponValue(int requiredLevel, int attackPower)
    {
        var baseValue = (decimal)Math.Pow(requiredLevel, 1.15) * 1.5M;

        var normalizedDurability = Durability / (decimal)MAX_DURABILITY * 5.5M;
        var durabilityValue = normalizedDurability * 1.5M;

        var attackValue = attackPower * 1.2M;

        var variance = (decimal)(Random.NextDouble() * 0.2) + 0.9M;

        var calculation = (baseValue + durabilityValue + attackValue) * variance;

        var bonus = attackPower * 0.5M + normalizedDurability * 0.2M + requiredLevel * 0.5M;

        return Math.Round(calculation, 2) + bonus;
    }

    public override void CalculateStatsByLevel()
    {
        var minimum = checked(RequiredLevel * 6);
        var maximum = checked(RequiredLevel * 9);

        AttackPower = Random.Next(minimum, maximum);
        Durability = MAX_DURABILITY;
    }

    public override void CalculateLevelByStats()
    {
        var estimatedLevel = (int)Math.Round(AttackPower / 7.5M);

        RequiredLevel = Math.Max(1, estimatedLevel); // Safety cap
    }
    
    public override decimal GetSellPrice()
    {
        const decimal minimumResaleMultiplier = 0.35M;
        const decimal maximumResaleMultiplier = 0.75M;
        const decimal referenceDurability = MAX_DURABILITY;

        var durabilityRatio = Math.Clamp(
            Durability / referenceDurability,
            0M,
            1M);

        var resaleMultiplier =
            minimumResaleMultiplier +
            (maximumResaleMultiplier -
             minimumResaleMultiplier) * durabilityRatio;

        var itemValue = Value * resaleMultiplier;

        var runeValue = (EquippedRune?.GetSaleValue() ?? 0M) * 0.75M;

        return GoldCalculator.Round(itemValue + runeValue);
    }

    public int GetEquippedRuneElementalPower()
    {
        if (EquippedRune == null)
            return 0;

        return EquippedRune.GetElementalPower();
    }

    public virtual bool ApplyEquippedRuneStatusEffect()
    {
        if (EquippedRune == null)
            return false;

        return EquippedRune.ApplyStatusEffect(Random.NextDouble());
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

    public void EquipRune(EquippedRune rune)
    {
        ArgumentNullException.ThrowIfNull(rune);

        if (EquippedRune != null)
            throw new EquippedRuneException("You can only equip one rune on a weapon!");
        
        if (rune.InventoryRune.Rune is not WeaponRune)
            throw new EquippedRuneException("You can only equip a weapon rune on a weapon!");
        
        EquippedRune = rune;
    }

    public EquippedRune? RemoveRune()
    {
        var returnRune = EquippedRune;

        EquippedRune = null;

        return returnRune;
    }

    public EquippedRune ReplaceRune(EquippedRune rune)
    {
        ArgumentNullException.ThrowIfNull(rune);

        if (rune.InventoryRune.Rune is not WeaponRune)
            throw new EquippedRuneException("You can only equip a weapon rune on a weapon!");

        if (EquippedRune is null)
            throw new EquippedRuneException("There is no rune to replace!");

        var previousRune = EquippedRune;
        EquippedRune = rune;

        return previousRune;
    }
    
    public bool RuneEquipped() => EquippedRune is not null;
    
    public override Weapon Clone()
    {
        var clone = new Weapon(Random);

        CopyTo(clone);

        clone.AttackPower = AttackPower;
        clone.DamageType = DamageType;
        clone.Cursed = Cursed;

        return clone;
    }
}