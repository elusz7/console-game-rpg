using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Sampling;

public static class DiagnosticMerchantSamplingHelper
{
    public static List<MerchantNeed> CreateNeeds()
    {
        var needs = new List<MerchantNeed>
        {
            new("Martial weapon", i => i is Weapon w && Compatible(w, DamageType.Martial)),
            new("Magical weapon", i => i is Weapon w && Compatible(w, DamageType.Magical))
        };

        needs.AddRange(Enum.GetValues<ArmorType>()
            .Select(slot => new MerchantNeed($"Armor {slot}", i => i is Armor a && a.ArmorType == slot)));

        needs.AddRange(Enum.GetValues<ConsumableType>()
            .Select(type => new MerchantNeed($"Consumable {type}", i => i is Consumable c && c.ConsumableType == type)));

        return needs;
    }

    public static Floor NewFloor(IItemFactory factory, IRandomProvider random, int level)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        
        var floor = new Floor(random, new Merchant(factory)) { Level = level };

        floor.Merchant.UpdateMerchantItems(floor.Level);

        return floor;
    }

    public static MerchantRestockResult PurchaseAndRestock(Floor floor, Item purchased)
    {
        ArgumentNullException.ThrowIfNull(floor);
        ArgumentNullException.ThrowIfNull(purchased);

        if (!floor.Merchant.GetMerchantItems().Any(i => ReferenceEquals(i, purchased)))
            throw new InvalidOperationException("Purchased item is not present in merchant stock.");

        floor.Merchant.RemoveMerchantItem(purchased);

        var remaining = floor.Merchant.GetMerchantItems().ToList();

        if (remaining.Any(i => ReferenceEquals(i, purchased)))
            throw new InvalidOperationException("Purchased item was not removed from merchant stock.");

        floor.Merchant.RestockPurchasedItem(purchased, floor.Level);

        var current = floor.Merchant.GetMerchantItems().ToList();

        var replacements = current
            .Where(i => !remaining.Any(old => ReferenceEquals(old, i)))
            .ToList();

        if (replacements.Count > 1)
            throw new InvalidOperationException("Targeted restock generated multiple replacement items.");

        if (remaining.Any(old => !current.Any(i => ReferenceEquals(old, i))))
            throw new InvalidOperationException("Targeted restock removed unrelated merchant stock.");

        var replacement = replacements.SingleOrDefault();

        if (ReferenceEquals(replacement, purchased))
            throw new InvalidOperationException("Targeted restock reused the purchased item instance.");

        var duplicate = replacement != null &&
            remaining.Any(i => string.Equals(i.Name, replacement.Name, StringComparison.Ordinal));

        return new MerchantRestockResult(purchased, replacement, duplicate);
    }

    public static (List<List<Item>> Offers, List<int> Fees) SampleRefreshSequence(Floor floor, int maximumRefreshes)
    {
        ArgumentNullException.ThrowIfNull(floor);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumRefreshes);

        var offers = new List<List<Item>> { floor.Merchant.GetMerchantItems().ToList() };
        var fees = new List<int>();

        for (var r = 0; r < maximumRefreshes; r++)
        {
            var fee = floor.Merchant.StockRefreshPrice(floor.Level);

            ArgumentOutOfRangeException.ThrowIfNegative(fee);

            fees.Add(fee);

            floor.Merchant.RefreshMerchantStock(floor.Level);

            offers.Add([.. floor.Merchant.GetMerchantItems()]);
        }

        return (offers, fees);
    }

    public static MerchantSearchResult Search(IReadOnlyList<List<Item>> offers, IReadOnlyList<int> fees,
        Func<Item, bool> desired, decimal budget)
    {
        ArgumentNullException.ThrowIfNull(offers);
        ArgumentNullException.ThrowIfNull(fees);
        ArgumentNullException.ThrowIfNull(desired);
        ArgumentOutOfRangeException.ThrowIfNegative(budget);

        if (offers.Count != fees.Count + 1)
            throw new ArgumentException("Expected one initial offer followed by one offer per refresh.");

        if (fees.Any(f => f < 0))
            throw new ArgumentException("Refresh fees cannot be negative.", nameof(fees));

        decimal spend = 0;
        var used = 0;
        var saw = false;

        for (var r = 0; r < offers.Count; r++)
        {
            var items = offers[r].Where(desired).ToList();

            saw |= items.Count > 0;

            var affordable = items
                .Where(i => i.GetBuyPrice() <= budget - spend)
                .OrderBy(i => i.GetBuyPrice())
                .FirstOrDefault();

            if (affordable != null)
            {
                var result = new MerchantSearchResult(
                    MerchantSearchOutcome.Found,
                    budget,
                    spend,
                    affordable.GetBuyPrice(),
                    used);

                result.Validate();

                return result;
            }

            if (r >= fees.Count || fees[r] > budget - spend)
                break;

            spend += fees[r];
            used++;
        }

        var outcome = saw ? MerchantSearchOutcome.Unaffordable : MerchantSearchOutcome.Missing;
        var failed = new MerchantSearchResult(outcome, budget, spend, null, used);

        failed.Validate();

        return failed;
    }

    public static bool[] GetCumulativeAvailability(IReadOnlyList<List<Item>> offers, Func<Item, bool> desired)
    {
        ArgumentNullException.ThrowIfNull(offers);
        ArgumentNullException.ThrowIfNull(desired);

        var seen = new bool[offers.Count];
        var found = false;

        for (var r = 0; r < offers.Count; r++)
        {
            found |= offers[r].Any(desired);
            seen[r] = found;
        }

        return seen;
    }

    public static MerchantPurchaseChainResult PurchaseChain(Floor floor, ConsumableType type, int purchaseLimit)
    {
        ArgumentNullException.ThrowIfNull(floor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(purchaseLimit);

        var count = 0;
        long charges = 0, power = 0;
        decimal spend = 0;

        while (count < purchaseLimit)
        {
            var item = floor.Merchant.GetMerchantItems()
                .OfType<Consumable>()
                .Where(c => c.ConsumableType == type)
                .OrderBy(c => c.GetBuyPrice())
                .FirstOrDefault();

            if (item == null)
                break;

            count++;

            charges += item.Durability;
            power += PotentialPower(item);
            spend += item.GetBuyPrice();

            PurchaseAndRestock(floor, item);
        }

        var result = new MerchantPurchaseChainResult(count, charges, power, spend, purchaseLimit);

        result.Validate();

        return result;
    }
}