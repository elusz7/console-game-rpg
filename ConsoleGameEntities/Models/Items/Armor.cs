using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Runes;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Runes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Items;

public class Armor(IRandomProvider random) : Item(random), IEquippable, IEnchantable, IReforgable, ICursable
{
    public Armor() : this(new RandomProvider())
    {
    }

    private bool Cursed { get; set; }
    private bool Equipped { get; set; }

    public int DefensePower { get; set; }
    public int Resistance { get; set; }
    public ArmorType ArmorType { get; set; }

    public decimal GetPurificationPrice() => GoldCalculator.Round(Value * 0.50M);
    public decimal GetReforgePrice() => GoldCalculator.Round(Value * 0.33M);
    public decimal GetEnchantmentPrice() => GoldCalculator.Round(Value);

    public void Curse() => Cursed = true;
    public void TargetCursed() => Cursed = false;
    public bool IsCursed() => Cursed;
    public void Equip() => Equipped = true;
    public void Unequip() => Equipped = false;
    public bool IsEquipped() => Equipped;

    public virtual EquippedRune? EquippedRune { get; private set; }

    public void Reforge()
    {
        if (Inventory == null)
            throw new ItemReforgeException("Item is not in an inventory.");

        var price = GetReforgePrice();

        if (Inventory.Gold < price)
            throw new ItemReforgeException(
                $"You are short by {price - Inventory.Gold} gold.");

        var totalPower = checked(DefensePower + Resistance);

        if (totalPower <= 0)
            throw new ItemReforgeException("Reforge failed. No gold taken. No changes made.");

        var newGold = checked(Inventory.Gold - price);

        var failureChance = Math.Min(0.01 * RequiredLevel, 0.6);

        if (Random.NextDouble() < failureChance)
        {
            Inventory.Gold = newGold;
            throw new ItemReforgeException("Reforge attempt failed.");
        }

        var newDefensePower = Random.Next(0, checked(totalPower + 1));
        var newResistance = totalPower - newDefensePower;

        if (newDefensePower == DefensePower && newResistance == Resistance)
            throw new ItemReforgeException("Reforge failed. No gold taken. No changes made.");

        DefensePower = newDefensePower;
        Resistance = newResistance;
        Inventory.Gold = newGold;
    }

    public void Enchant()
    {
        if (Inventory == null)
            throw new ItemEnchantmentException("Item is not in an inventory.");

        var price = GetEnchantmentPrice();

        if (Inventory.Gold < price)
            throw new ItemEnchantmentException(
                $"You are short by {price - Inventory.Gold} gold.");

        var newGold = checked(Inventory.Gold - price);

        var failureChance = Math.Min(0.02 * RequiredLevel, 0.6);

        if (Random.NextDouble() < failureChance)
        {
            Inventory.Gold = newGold;
            throw new ItemEnchantmentException("Enchantment attempt failed.");
        }

        // Calculate new stats without modifying the armor.
        var newLevel = checked(RequiredLevel + 1);

        var newStats = Math.Max(
            2,
            Random.Next(
                newLevel,
                checked(newLevel * 2 + 1)));

        var defenseIncrease = Random.Next(1, newStats);
        var resistanceIncrease = newStats - defenseIncrease;

        var newDefensePower = checked(DefensePower + defenseIncrease);
        var newResistance = checked(Resistance + resistanceIncrease);

        // Preserve the existing base.Item valuation behavior.
        var newValue = CalculateArmorValue(newLevel, newDefensePower, newResistance);

        // All calculations succeeded. Apply the changes.
        RequiredLevel = newLevel;
        DefensePower = newDefensePower;
        Resistance = newResistance;
        Value = newValue;
        Inventory.Gold = newGold;
    }

    public void Purify()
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
        Value = CalculateArmorValue(RequiredLevel, DefensePower, Resistance);
    }

    private decimal CalculateArmorValue(int requiredLevel, int defensePower, int resistance)
    {
        var baseValue = (decimal)Math.Pow(requiredLevel, 1.15) * 1.5M;
        var normalizedDurability = Durability / (decimal)MAX_DURABILITY * 5.5M;
        var durabilityValue = normalizedDurability * 1.5M;
        var armorValue = defensePower * 0.5M + resistance * 0.5M;

        var variance = (decimal)(Random.NextDouble() * 0.2) + 0.9M;

        var calculation = (baseValue + durabilityValue + armorValue) * variance;

        var bonus = defensePower * 0.3M
                    + resistance * 0.3M
                    + normalizedDurability * 0.2M
                    + requiredLevel * 0.5M;

        return Math.Round(calculation, 2) + bonus;
    }

    public override void CalculateStatsByLevel()
    {
        var minimum = checked(RequiredLevel * 5);
        var maximum = checked(RequiredLevel * 8);

        var total = Random.Next(minimum, maximum);
        var defense = Random.Next(0, checked(total + 1));
        var resistance = total - defense;

        Durability = MAX_DURABILITY;
        DefensePower = defense;
        Resistance = resistance;
    }

    public override void CalculateLevelByStats()
    {
        var total = (long)DefensePower + Resistance;

        var estimatedLevel = (int)Math.Round(total / 6.5M);

        RequiredLevel = Math.Max(1, estimatedLevel);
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

    public virtual int GetEquippedRuneElementalPower()
    {
        if (EquippedRune == null)
            return 0;

        return EquippedRune.GetElementalPower();
    }

    public void EquipRune(EquippedRune rune)
    {
        ArgumentNullException.ThrowIfNull(rune);

        if (EquippedRune != null)
            throw new EquippedRuneException("You can only equip one rune on a piece of armor!");

        if (rune.InventoryRune.Rune is not ArmorRune)
            throw new EquippedRuneException("You can only equip an armor rune on a piece of armor!");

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

        if (rune.InventoryRune.Rune is not ArmorRune)
            throw new EquippedRuneException("You can only equip an armor rune on a piece of armor!");

        if (EquippedRune is null)
            throw new EquippedRuneException("There is no rune to replace!");

        var previousRune = EquippedRune;
        EquippedRune = rune;

        return previousRune;
    }

    public bool RuneEquipped() => EquippedRune is not null;

    public override Armor Clone()
    {
        var clone = new Armor(Random);

        CopyTo(clone);

        clone.DefensePower = DefensePower;
        clone.Resistance = Resistance;
        clone.ArmorType = ArmorType;
        clone.Cursed = Cursed;

        return clone;
    }
}