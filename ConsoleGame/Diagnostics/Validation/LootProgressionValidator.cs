using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class LootProgressionValidator
{
    public static void ValidateLevel(int level, int iterations, LootProgressionStats stats,
        IEnumerable<string> profiles, IEnumerable<DamageType> weaponTypes, IEnumerable<ArmorType> armorSlots)
    {
        ArgumentNullException.ThrowIfNull(stats);

        stats.Validate(iterations);

        var expectedUpgrades = profiles.SelectMany(profile =>
                weaponTypes.Select(type => $"{profile}/{type}")
                    .Concat(armorSlots.Select(slot => $"{profile}/{slot}")))
            .ToHashSet();

        if (!expectedUpgrades.SetEquals(stats.Upgrades.Keys))
            throw new InvalidOperationException($"Level {level}: equipment opportunity rows do not reconcile.");

        var expectedConsumables = Enum.GetValues<ConsumableType>().ToHashSet();

        if (!expectedConsumables.SetEquals(stats.Supplies.Keys))
            throw new InvalidOperationException($"Level {level}: consumable loot categories do not reconcile.");
    }
    
    public static void ValidateGeneratedLoot(List<Item> loot, int level, int monsterCount)
    {
        ArgumentNullException.ThrowIfNull(loot);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monsterCount);

        if (loot.Count > monsterCount)
            throw new InvalidOperationException($"Level {level}: generated loot exceeds the monster count.");

        if (loot.Distinct(ReferenceEqualityComparer.Instance).Count() != loot.Count)
            throw new InvalidOperationException($"Level {level}: generated loot contains duplicate item references.");

        foreach (var item in loot)
        {
            if (item is not (Weapon or Armor or Consumable or Valuable))
                throw new InvalidOperationException($"Level {level}: unsupported loot item type.");

            if (item.RequiredLevel <= 0 || item.RequiredLevel > level)
                throw new InvalidOperationException($"Level {level}: invalid loot item tier for {item.Name}.");

            if (item.Value < 0 || item.GetSellPrice() < 0)
                throw new InvalidOperationException($"Level {level}: negative loot value for {item.Name}.");

            if (item is Consumable consumable && (consumable.Power < 0 || consumable.Durability <= 0))
                throw new InvalidOperationException($"Level {level}: invalid loot consumable {item.Name}.");
        }
    }
}