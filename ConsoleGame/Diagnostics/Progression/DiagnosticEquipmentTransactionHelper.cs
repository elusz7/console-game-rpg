using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Models;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentInvestmentHelper;

namespace ConsoleGame.Diagnostics.Progression;

public sealed record EquipmentPurchaseResult(bool Purchased, decimal GrossSpend, decimal SaleRevenue, bool DisplacedSold)
{
    public decimal NetSpend => GrossSpend - SaleRevenue;
}

public static class DiagnosticEquipmentTransactionHelper
{
    // Only an unequipped, actually owned item may be liquidated. The production Sell method
    // handles attached rune consumption; never synthesize a refund or recreate a sold rune.
    public static decimal SellUnequipped(Player player, Item item, CombatEnduranceStats stats, bool traceCombat, bool spareWeapon = false)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(item);
        if (!ReferenceEquals(item.Inventory, player.Inventory) || !player.Inventory.Items.Any(i => ReferenceEquals(i, item)) ||
            item is IEquippable e && (e.IsEquipped() || player.Equipment.Any(x => ReferenceEquals(x, e))))
            throw new InvalidOperationException("Cannot sell an item that is not owned and unequipped.");
        var price = item.GetSellPrice();
        if (price < 0M) throw new InvalidOperationException("Negative equipment sale price.");
        var before = player.AvailableGold();
        var runed = item is IEquippable { EquippedRune: not null };
        player.Sell(item);
        var revenue = player.AvailableGold() - before;
        if (revenue != price || player.Inventory.Items.Any(i => ReferenceEquals(i, item)))
            throw new InvalidOperationException("Equipment sale did not reconcile.");
        stats.Income += revenue;
        stats.SaleRevenue += revenue;
        if (runed) stats.RunesSold++;
        if (spareWeapon && item is Weapon)
        {
            stats.EquipmentFocusedSpareWeaponSales++;
            stats.EquipmentFocusedSpareWeaponRevenue += revenue;
        }
        if (traceCombat) Console.WriteLine($"EQUIPMENT FOCUSED SELL: {item.Name}, durability {item.Durability}, revenue {revenue:F2}, rune sold {runed}");
        return revenue;
    }

    // Buy first using actual gross affordability and capacity; equip and verify before selling
    // displaced gear. No credit, speculative sales, sell-first rollback or paid stock refresh.
    public static EquipmentPurchaseResult TryPurchase(Player player, Floor floor, EquipmentInvestmentCandidate candidate,
        EquipmentInvestmentContext context, CombatPolicy policy, AdaptiveProgressionOptions options, int targetDurability,
        CombatEnduranceStats stats, List<Item> visitStock, bool traceCombat) =>
        TryPurchase(player, floor, candidate, context, policy, options, targetDurability, stats, visitStock, traceCombat, null);

    internal static EquipmentPurchaseResult TryPurchase(Player player, Floor floor, EquipmentInvestmentCandidate candidate,
        EquipmentInvestmentContext context, CombatPolicy policy, AdaptiveProgressionOptions options, int targetDurability,
        CombatEnduranceStats stats, List<Item> visitStock, bool traceCombat, DiagnosticMerchantInvestmentContext? investments)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.InvestmentType != EquipmentInvestmentType.Purchase) throw new ArgumentException("A purchase candidate is required.", nameof(candidate));
        var item = candidate.Item;
        var rejected = new EquipmentPurchaseResult(false, 0M, 0M, false);
        if (!visitStock.Any(i => ReferenceEquals(i, item))) return rejected;
        // Reject a stale quote, invalid ownership or changed slot before spending anything.
        visitStock.Remove(item);
        var previous = player.Equipment.OfType<Item>().FirstOrDefault(i => (i is Weapon or Armor) && GetSlot(i) == GetSlot(item));
        if (!ReferenceEquals(previous, candidate.DisplacedItem) || !floor.Merchant.GetMerchantItems().Any(i => ReferenceEquals(i, item)) ||
            !ReferenceEquals(player.Inventory.Player, player) || !IsUsable(player, item) || item.Inventory != null || item.Monster != null || item is not IEquippable equippable || equippable.IsEquipped() ||
            item.GetBuyPrice() != candidate.GrossCost || candidate.GrossCost < 0M || item.Weight < 0M ||
            item.Weight > player.Inventory.Capacity - player.Inventory.GetCarryingWeight())
        {
            stats.RejectedPurchases++;
            return rejected;
        }
        if (candidate.GrossCost > player.AvailableGold())
        {
            stats.UnaffordablePurchases++;
            return rejected;
        }
        var gold = player.AvailableGold();
        try { player.Buy(item); }
        catch (ItemPurchaseException)
        {
            if (player.AvailableGold() != gold || item.Inventory != null || player.Inventory.Items.Any(i => ReferenceEquals(i, item)))
                throw new InvalidOperationException("Rejected equipment purchase changed inventory or gold.");
            stats.RejectedPurchases++;
            return rejected;
        }
        var spent = gold - player.AvailableGold();
        if (spent != candidate.GrossCost || !ReferenceEquals(item.Inventory, player.Inventory) || !player.Inventory.Items.Any(i => ReferenceEquals(i, item)))
            throw new InvalidOperationException("Equipment purchase did not reconcile.");

        // The committed buy changes the equipment inventory. Discard hypothetical results
        // before restock, equipping or displaced-item sale; rejected buys retain valid quotes.
        investments?.Invalidate();

        // A committed purchase must be removed from stock even if equipping later triggers a
        // production curse/death. Such exceptions propagate; the old item is never sold on that path.
        DiagnosticMerchantHelper.RecordPurchase(item, stats);
        stats.Equipment += spent;
        stats.EquipmentInvestmentPurchases++;
        if (previous != null)
        {
            stats.EquipmentInvestmentReplacements++;
            stats.EquipmentReplacementGrossSpend += spent;
        }
        floor.Merchant.RemoveMerchantItem(item);
        using (DiagnosticProfiler.Measure(ProfileArea.MerchantRestock))
            DiagnosticMerchantHelper.RestockPurchasedItem(floor, item);
        player.Equip(item);
        if (!equippable.IsEquipped() || !player.Equipment.Any(e => ReferenceEquals(e, equippable)))
            throw new InvalidOperationException("Purchased equipment did not become equipped; previous item was not sold.");
        DiagnosticAdaptiveMerchantHelper.RecordPurchaseGain(item, previous, stats);
        if (previous != null && IsUsable(player, previous))
        {
            if (item is Weapon w && previous is Weapon old && GetWeaponScore(w) > GetWeaponScore(old)) stats.WeaponUpgrades++;
            if (item is Armor a && previous is Armor oldArmor && GetArmorScore(a) > GetArmorScore(oldArmor)) stats.ArmorUpgrades++;
        }

        decimal sale = 0M;
        var sold = false;
        if (previous != null && candidate.SellDisplaced && !ShouldRetainDisplacedEquipment(player, previous, item, context, policy, options, targetDurability))
        {
            sale = SellUnequipped(player, previous, stats, traceCombat);
            sold = true;
            stats.EquipmentInvestmentReplacementSales++;
            stats.EquipmentReplacementSaleRevenue += sale;
        }
        if (traceCombat) Console.WriteLine($"EQUIPMENT FOCUSED PURCHASE: {item.Name}, gross {spent:F2}, actual sale {sale:F2}, net {spent - sale:F2}, projected sale {candidate.ExpectedSaleRevenue:F2}");
        return new EquipmentPurchaseResult(true, spent, sale, sold);
    }
}
