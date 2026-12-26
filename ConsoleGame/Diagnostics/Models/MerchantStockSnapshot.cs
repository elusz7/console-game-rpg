using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

public sealed class MerchantStockSnapshot
{
    public IReadOnlyList<Item> Items { get; }

    public IReadOnlyList<Weapon> Weapons { get; }
    public IReadOnlyList<Armor> Armor { get; }
    public IReadOnlyList<Consumable> Consumables { get; }

    public int Count => Items.Count;

    public decimal TotalPrice => Items.Sum(i => i.GetBuyPrice());

    public int ArmorSlots => Armor.Select(a => a.ArmorType).Distinct().Count();

    public int ConsumableTypes => Consumables.Select(c => c.ConsumableType).Distinct().Count();

    public bool AllArmorSlots => ArmorSlots == Enum.GetValues<ArmorType>().Length;

    public bool AllConsumableTypes => ConsumableTypes == Enum.GetValues<ConsumableType>().Length;

    public bool DuplicateNames =>
        Items.Select(i => i.Name).Distinct(StringComparer.Ordinal).Count() < Count;

    public MerchantStockSnapshot(IEnumerable<Item> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        Items = items.ToList().AsReadOnly();

        Weapons = Items.OfType<Weapon>().ToList().AsReadOnly();
        Armor = Items.OfType<Armor>().ToList().AsReadOnly();
        Consumables = Items.OfType<Consumable>().ToList().AsReadOnly();

        if (Items.Distinct(ReferenceEqualityComparer.Instance).Count() != Count)
            throw new InvalidOperationException("Merchant stock contains duplicate item references.");
    }

    public List<Item> Matching(MerchantNeed need)
    {
        ArgumentNullException.ThrowIfNull(need);

        return Items.Where(need.Matches).ToList();
    }

    public List<Consumable> ConsumablesOfType(ConsumableType type)
    {
        return Consumables.Where(c => c.ConsumableType == type).ToList();
    }

    public List<Armor> ArmorOfType(ArmorType slot)
    {
        return Armor.Where(a => a.ArmorType == slot).ToList();
    }
}