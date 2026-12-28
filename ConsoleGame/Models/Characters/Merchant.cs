using ConsoleGame.Factories.Interfaces;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
namespace ConsoleGame.Models.Characters;

public class Merchant(IItemFactory itemFactory)
{
    private readonly IItemFactory _itemFactory = itemFactory ?? throw new ArgumentNullException(nameof(itemFactory));
    
    public bool HasMetMerchant { get; set; }
    public bool HasReceivedStarterPack { get; set; }

    private List<Item> MerchantItems { get; set; } = [];

    private const int MaximumStockRefreshPrice = 1000;
    private int? _stockRefreshPrice;

    public int StockRefreshPrice(int level)
    {
        return _stockRefreshPrice ?? (int)Math.Min(5L + level * 2L, MaximumStockRefreshPrice);
    }

    public const string MerchantName = "Senmothis";
    
    public string GetMerchantName()
    {
        return HasMetMerchant ? MerchantName : "A Mysterious Stranger";
    }

    public IReadOnlyList<Item> GetMerchantItems()
    {
        return MerchantItems;
    }

    public void RemoveMerchantItem(Item item)
    {
        MerchantItems.Remove(item);
    }

    public void UpdateMerchantItems(int level)
    {
        MerchantItems = _itemFactory.CreateMerchantItems(level);
    }

    public void RefreshMerchantStock(int level)
    {
        // Generate replacement stock before modifying the current shop.
        var newItems = _itemFactory.CreateMerchantItems(level);

        // Double the refresh price without exceeding the maximum.
        var nextPrice = Math.Min(
            StockRefreshPrice(level) * 2,
            MaximumStockRefreshPrice);

        // Commit changes.
        MerchantItems = newItems;
        _stockRefreshPrice = nextPrice;
    }

    public void RestockPurchasedItem(Item purchasedItem, int level)
    {
        var replacement = _itemFactory.TargetedStockRefresh(purchasedItem, level);

        if (replacement != null)
            MerchantItems.Add(replacement);
    }

    public List<Item> GetMerchantGifts(ArchetypeType type, int level)
    {
        return _itemFactory.GetMerchantGifts(type, level);
    }
}