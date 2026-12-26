using ConsoleGameEntities.Models.Items;

namespace ConsoleGame.Diagnostics.Sampling;

public static class DiagnosticItemHelper
{
    public static Consumable CopyConsumable(Consumable source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return new Consumable
        {
            Name = source.Name,
            Description = source.Description,
            ItemType = source.ItemType,
            RequiredLevel = source.RequiredLevel,
            Weight = source.Weight,
            ConsumableType = source.ConsumableType,
            Power = source.Power,
            Durability = source.Durability,
            Value = source.Value,
            IsCore = false
        };
    }

    public static Consumable GenerateConsumable(Consumable template)
    {
        var consumable = CopyConsumable(template);

        consumable.CalculateStatsByLevel();
        consumable.CalculateValue();

        if (consumable.Durability <= 0 || consumable.Power < 0)
            throw new InvalidOperationException($"Invalid generated consumable: {consumable.Name}.");

        return consumable;
    }

    public static List<T> HighestTier<T>(IEnumerable<T> source) where T : Item
    {
        ArgumentNullException.ThrowIfNull(source);

        var items = source.ToList();

        if (items.Count == 0)
            return items;

        var highest = items.Max(i => i.RequiredLevel);

        return items.Where(i => i.RequiredLevel == highest).ToList();
    }

    public static T? PickItem<T>(IEnumerable<T> source, System.Random random, bool highest = false) where T : Item
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(random);

        var items = source.OrderBy(i => i.RequiredLevel).ThenBy(i => i.Id).ToList();

        if (highest)
            items = HighestTier(items);

        return items.Count == 0 ? null : items[random.Next(items.Count)];
    }
    
    public static Weapon CopyWeapon(Weapon source)
{
    ArgumentNullException.ThrowIfNull(source);

    return new Weapon
    {
        Name = source.Name,
        Description = source.Description,
        RequiredLevel = source.RequiredLevel,
        Weight = source.Weight,
        ItemType = source.ItemType,
        DamageType = source.DamageType,
        AttackPower = source.AttackPower,
        Durability = source.Durability,
        Value = source.Value,
        IsCore = false
    };
}

public static Armor CopyArmor(Armor source)
{
    ArgumentNullException.ThrowIfNull(source);

    return new Armor
    {
        Name = source.Name,
        Description = source.Description,
        RequiredLevel = source.RequiredLevel,
        Weight = source.Weight,
        ItemType = source.ItemType,
        ArmorType = source.ArmorType,
        DefensePower = source.DefensePower,
        Resistance = source.Resistance,
        Durability = source.Durability,
        Value = source.Value,
        IsCore = false
    };
}

public static Weapon GenerateWeapon(Weapon template)
{
    var weapon = CopyWeapon(template);

    weapon.CalculateStatsByLevel();
    weapon.CalculateValue();

    return weapon;
}

public static Armor GenerateArmor(Armor template)
{
    var armor = CopyArmor(template);

    armor.CalculateStatsByLevel();
    armor.CalculateValue();

    return armor;
}

public static Item GenerateItem(Item template)
{
    ArgumentNullException.ThrowIfNull(template);

    return template switch
    {
        Weapon weapon => GenerateWeapon(weapon),
        Armor armor => GenerateArmor(armor),
        Consumable consumable => GenerateConsumable(consumable),
        _ => throw new ArgumentException("Unsupported diagnostic item type.", nameof(template))
    };
}

public static string GroupName(Item item)
{
    return item switch
    {
        Weapon weapon => weapon.DamageType.ToString(),
        Armor armor => armor.ArmorType.ToString(),
        Consumable consumable => consumable.ConsumableType.ToString(),
        _ => item.ItemType.ToString()
    };
}

public static string DescribeTiers<T>(IEnumerable<T> items) where T : Item
{
    return string.Join(",", items.GroupBy(i => i.RequiredLevel)
        .OrderBy(g => g.Key)
        .Select(g => $"{g.Key}({g.Count()})"));
}
}