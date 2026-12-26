using ConsoleGameEntities.Models.Items;

namespace ConsoleGame.Diagnostics.Models;

public sealed record MerchantNeed(string Name, Func<Item, bool> Matches)
{
    public int HighestTier(IEnumerable<Item> pool)
    {
        return pool.Where(Matches).Select(i => i.RequiredLevel).DefaultIfEmpty(0).Max();
    }

    public bool IsDesired(Item item, int highestTier)
    {
        return Matches(item) && (item is Consumable || item.RequiredLevel == highestTier);
    }
}