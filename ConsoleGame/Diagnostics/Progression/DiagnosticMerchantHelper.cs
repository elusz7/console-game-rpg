using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Models;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticRecoveryHelper;
using static ConsoleGame.Diagnostics.Reporting.CombatEnduranceReporter;

namespace ConsoleGame.Diagnostics.Progression;

public static class DiagnosticMerchantHelper
{
    public static void Shop(Player p, Floor floor, CombatPolicy policy, CombatEnduranceStats s, bool traceCombat, bool reportProgressionDetails = false)
    {
        s.MerchantVisits++;

        EquipBest(p, s);

        // Sell valuables and spare equipment; keep the best currently equipped pieces.
        foreach (var item in p.Inventory.Items.Where(i => i is Valuable ||
                                                          (i is Weapon w && !w.IsEquipped()) ||
                                                          (i is Armor a && !a.IsEquipped())).ToList())
        {
            var before = p.AvailableGold();
            var hasRune = item is IEquippable { EquippedRune: not null };

            p.Sell(item);

            s.Income += p.AvailableGold() - before;
            if (reportProgressionDetails) s.SaleRevenue += p.AvailableGold() - before;

            if (!hasRune)
            {
                continue;
            }

            s.RunesSold++;

            if (traceCombat)
                Console.WriteLine($"RUNE SOLD WITH EQUIPMENT: {item.Name}");
        }

        // Purchase from real stock only. No paid refresh or infinite restock loop.
        List<Item> list = [.. floor.Merchant.GetMerchantItems()];
        if (reportProgressionDetails) DiagnosticAdaptiveMerchantHelper.RecordStockOpportunities(p, list, s);
        foreach (var item in list.OrderBy(i => i switch
                 {
                     Consumable { ConsumableType: ConsumableType.Health } => 0,
                     Weapon => 1,
                     Armor => 2,
                     Consumable { ConsumableType: ConsumableType.Durability } => 3,
                     Consumable { ConsumableType: ConsumableType.Resource } => 4,
                     _ => 5
                 }))
        {
            var want = item switch
            {
                Consumable c => ShouldBuyConsumable(p, c, policy),

                Weapon w => Compatible(p, w) &&
                            (!p.Equipment.OfType<Weapon>().Any() ||
                             GetWeaponScore(w) > p.Equipment.OfType<Weapon>().Max(GetWeaponScore)),

                Armor a => a.Durability > 0 && a.RequiredLevel <= p.Level &&
                           !p.Equipment.OfType<Armor>().Any(x => x.ArmorType == a.ArmorType &&
                                                                 GetArmorScore(x) >= GetArmorScore(a)),

                _ => false
            };

            if (!want) continue;

            if (item.GetBuyPrice() > p.AvailableGold())
            {
                s.UnaffordablePurchases++;
                continue;
            }

            Item? previous = item switch
            {
                Weapon => p.Equipment.OfType<Weapon>().FirstOrDefault(),
                Armor a => p.Equipment.OfType<Armor>().FirstOrDefault(e => e.ArmorType == a.ArmorType),
                _ => null
            };
            var before = p.AvailableGold();

            try
            {
                p.Buy(item);
            }
            catch (ItemPurchaseException)
            {
                s.RejectedPurchases++;
                continue;
            }

            RecordPurchase(item, s);
            if (reportProgressionDetails) DiagnosticAdaptiveMerchantHelper.RecordPurchaseGain(item, previous, s);

            if (item is Consumable)
                s.Supplies += before - p.AvailableGold();
            else
                s.Equipment += before - p.AvailableGold();

            floor.Merchant.RemoveMerchantItem(item);
            RestockPurchasedItem(floor, item);

            EquipBest(p, s);
        }

        if (reportProgressionDetails) s.UnspentGoldAtVisitEnd += p.AvailableGold();
        ClearActions(p, [], traceCombat);
    }

    internal static void RestockPurchasedItem(Floor floor, Item item)
    {
        var state = CombatEnduranceRunState.Current;
        if (state == null) floor.Merchant.RestockPurchasedItem(item, floor.Level);
        else state.Restock(floor, item);
    }

    internal static bool ShouldBuyConsumable(Player p, Consumable c, CombatPolicy policy)
    {
        if (c.Power <= 0 || c.Durability <= 0) return false;
        var charges = Charges(p, c.ConsumableType);
        return c.ConsumableType switch
        {
            ConsumableType.Health => charges < 6,
            ConsumableType.Durability => charges < 3 &&
                                         p.Equipment.OfType<Item>().Any(i => i.Durability is > 0 and <= 25),
            ConsumableType.Resource => policy == CombatPolicy.Skills && p.Level >= 3 && charges < 3,
            _ => false
        };
    }

    internal static void RecordPurchase(Item item, CombatEnduranceStats s)
    {
        switch (item)
        {
            case Weapon:
                s.WeaponPurchases++;
                break;

            case Armor:
                s.ArmorPurchases++;
                break;

            case Consumable { ConsumableType: ConsumableType.Health }:
                s.HealthPurchases++;
                break;

            case Consumable { ConsumableType: ConsumableType.Durability }:
                s.RepairPurchases++;
                break;

            case Consumable { ConsumableType: ConsumableType.Resource }:
                s.ResourcePurchases++;
                break;
        }
    }
}